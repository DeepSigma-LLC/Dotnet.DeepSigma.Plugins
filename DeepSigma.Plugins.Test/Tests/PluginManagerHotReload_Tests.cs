using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DeepSigma.Plugins.Test.Tests;

public sealed class PluginManagerHotReload_Tests : IAsyncLifetime
{
    private readonly PluginFolder _folder = new();
    private readonly RecordingLoggerProvider _logs = new();
    private readonly ServiceProvider _services;
    private readonly PluginManagerHotReload _manager;

    public PluginManagerHotReload_Tests()
    {
        _services = _logs.CreateServices().AddSingleton<PluginManagerHotReload>().BuildServiceProvider();
        _manager = _services.GetRequiredService<PluginManagerHotReload>();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync(); // also disposes the manager
        _folder.Dispose();
    }

    [Fact]
    public async Task LoadAllAsync_LoadsPluginsWithHostServices()
    {
        _folder.AddDemoPlugin();

        await _manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);

        DemoPluginAssert.BothLoaded(_manager.ActivePlugins);
        Assert.Contains(_logs.Entries, e => e.Category == DemoPluginAssert.LoggerPluginCategory);
    }

    [Fact]
    public async Task LoadAllAsync_MissingFolder_LoadsNothing()
    {
        await _manager.LoadAllAsync(Path.Combine(_folder.Root, "Missing"), PluginFolder.SearchPattern, Ct);

        Assert.Empty(_manager.ActivePlugins);
    }

    [Fact]
    public async Task ReloadPluginAsync_ReplacesPluginInstances()
    {
        string path = _folder.AddDemoPlugin();
        await _manager.ReloadPluginAsync(path, Ct);
        IReadOnlyList<IPlugin> before = _manager.ActivePlugins;

        await _manager.ReloadPluginAsync(path, Ct);

        DemoPluginAssert.BothLoaded(_manager.ActivePlugins);
        Assert.Empty(before.Intersect(_manager.ActivePlugins));
    }

    [Fact]
    public async Task ReloadPluginAsync_ConcurrentCalls_LeaveOneCopy()
    {
        string path = _folder.AddDemoPlugin();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => _manager.ReloadPluginAsync(path, Ct), Ct)));

        DemoPluginAssert.BothLoaded(_manager.ActivePlugins);
    }

    [Fact]
    public async Task ReloadPluginAsync_CancelledToken_Throws()
    {
        string path = _folder.AddDemoPlugin();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _manager.ReloadPluginAsync(path, new CancellationToken(canceled: true)));

        Assert.Empty(_manager.ActivePlugins);
    }

    [Fact]
    public async Task LoadAllAsync_SamePluginInTwoFolders_KeepsFirstByPath()
    {
        string second = _folder.AddDemoPlugin("B");
        string first = _folder.AddDemoPlugin("A");

        PluginLoadResult result = await _manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);

        DemoPluginAssert.BothLoaded(_manager.ActivePlugins);
        Assert.Equal([first], result.LoadedPaths);
        Assert.Equal([second], result.DuplicatePaths);
    }

    [Fact]
    public async Task ReloadPluginAsync_WithoutContainer_UnloadsOldVersion()
    {
        string path = _folder.AddDemoPlugin();
        await using var manager = new PluginManagerHotReload(
            new EmptyServiceProvider(), _services.GetRequiredService<ILogger<PluginManagerHotReload>>());

        await manager.ReloadPluginAsync(path, Ct);
        await manager.ReloadPluginAsync(path, Ct);

        Assert.DoesNotContain(_logs.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task DisposeAsync_UnloadsPluginsAndRejectsFurtherReloads()
    {
        string path = _folder.AddDemoPlugin();
        await _manager.ReloadPluginAsync(path, Ct);

        await _manager.DisposeAsync();
        await _manager.DisposeAsync(); // safe to call twice

        Assert.Empty(_manager.ActivePlugins);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => _manager.ReloadPluginAsync(path, Ct));
    }

    [Fact]
    public async Task LoadAllAsync_BadAssemblies_DoNotStopOthers()
    {
        _folder.AddCorruptPlugin();
        _folder.AddAssemblyWithoutPlugins();
        string demo = _folder.AddDemoPlugin("Z");

        PluginLoadResult result = await _manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);

        DemoPluginAssert.BothLoaded(_manager.ActivePlugins);
        Assert.Equal([demo], result.LoadedPaths);
        Assert.Equal(2, result.Failures.Count);
    }

    [Fact(Skip = "Known issue: a loaded plugin DLL stays locked on Windows, so it cannot be rebuilt.")]
    public async Task ReloadPluginAsync_LoadedPluginFile_CanBeOverwritten()
    {
        string path = _folder.AddDemoPlugin();
        await _manager.ReloadPluginAsync(path, Ct);

        File.Copy(PluginFolder.OriginalDemoPlugin, path, overwrite: true);
        await _manager.ReloadPluginAsync(path, Ct);

        DemoPluginAssert.BothLoaded(_manager.ActivePlugins);
    }

    [Fact]
    public async Task ReloadPluginAsync_WithServiceProvider_UnloadsOldVersion()
    {
        string path = _folder.AddDemoPlugin();

        await _manager.ReloadPluginAsync(path, Ct);
        await _manager.ReloadPluginAsync(path, Ct);

        Assert.DoesNotContain(_logs.Entries, e => e.Level == LogLevel.Warning);
    }

    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
