using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using DeepSigma.Plugins.Abstraction;
using DeepSigma.Plugins.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DeepSigma.Plugins.Test.Tests;

/// <remarks>Plugins can only unload once nothing references them, so these tests look at plugins inside separate
/// methods and never hold one across an await, unless holding it is the point.</remarks>
public sealed class PluginManagerUnload_Tests : IAsyncLifetime
{
    private static readonly PluginLoadOptions Unloadable = new() { IsUnloadable = true };

    private readonly PluginFolder _folder = new();
    private readonly RecordingLoggerProvider _logs = new();
    private readonly ConcurrentQueue<string> _events = new();
    private readonly HashSet<string> _switches = [];
    private readonly ServiceProvider _services;
    private readonly PluginManager _manager;

    public PluginManagerUnload_Tests()
    {
        _services = _logs.CreateServices()
            .AddSingleton(_events)
            .AddSingleton<IReadOnlySet<string>>(_switches)
            .AddScoped<Stream>(_ => new MemoryStream())
            .AddKeyedSingleton("greeting", "Hello")
            .AddPluginManager()
            .BuildServiceProvider(validateScopes: true);
        _manager = _services.GetRequiredService<PluginManager>();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public async Task UnloadAsync_WithHostServices_UnloadsAndReleasesFile()
    {
        string path = _folder.AddTestPlugin();
        await _manager.LoadAllAsync([path], Unloadable, Ct);
        ExecuteTestPlugins();

        PluginUnloadResult result = await _manager.UnloadAsync(path);

        Assert.Equal(PluginUnloadStatus.Unloaded, result.Status);
        Assert.Empty(result.DisposeErrors);
        Assert.Empty(_manager.ActivePlugins);
        Assert.Equal(["stream open: True", "scope has its own stream: True", "disposed"], _events);
        Assert.Contains(_logs.Entries, e => e.Message == "Options value is 42");
        Assert.Contains(_logs.Entries, e => e.Message == "Logged from a plugin scope");
        File.Copy(PluginFolder.OriginalTestPlugin, path, overwrite: true);
    }

    [Fact]
    public async Task UnloadAsync_WithoutServiceProvider_Unloads()
    {
        string path = _folder.AddDemoPlugin();
        await using var manager = new PluginManager();
        await manager.LoadAllAsync([path], Unloadable, Ct);

        PluginUnloadResult result = await manager.UnloadAsync(path);

        Assert.Equal(PluginUnloadStatus.Unloaded, result.Status);
    }

    [Fact]
    public async Task UnloadAsync_ThenLoad_LoadsAgain()
    {
        string path = _folder.AddDemoPlugin();

        for (int i = 0; i < 3; i++)
        {
            Assert.True(_manager.Load(path, Unloadable));
            AssertDemoPluginsLoaded();
            Assert.Equal(PluginUnloadStatus.Unloaded, (await _manager.UnloadAsync(path)).Status);
        }
    }

    [Fact]
    public async Task UnloadAsync_ByDefault_LeavesPluginsActive()
    {
        string path = _folder.AddDemoPlugin();
        await _manager.LoadAllAsync([path], ct: Ct);

        PluginUnloadResult result = await _manager.UnloadAsync(path);

        Assert.Equal(PluginUnloadStatus.NotUnloadable, result.Status);
        AssertDemoPluginsLoaded();
    }

    [Fact]
    public async Task UnloadAsync_NothingLoadedFromPath_ReturnsNotFound()
    {
        PluginUnloadResult result = await _manager.UnloadAsync(Path.Combine(_folder.Root, "Missing.dll"));

        Assert.Equal(PluginUnloadStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task UnloadAsync_ApplicationHoldsPlugin_ReportsStillReferenced()
    {
        string path = _folder.AddDemoPlugin();
        await _manager.LoadAllAsync([path], Unloadable, Ct);
        IPlugin held = _manager.ActivePlugins[0];

        PluginUnloadResult result = await _manager.UnloadAsync(path);

        Assert.Equal(PluginUnloadStatus.StillReferenced, result.Status);
        Assert.Empty(_manager.ActivePlugins);
        Assert.Single(_logs.Entries, e => e.Level == LogLevel.Warning);
        GC.KeepAlive(held);
    }

    [Fact]
    public async Task UnloadAsync_PluginFailsToDispose_ReportsErrorAndUnloads()
    {
        string path = _folder.AddTestPlugin();
        _switches.Add("ThrowInDispose");
        await _manager.LoadAllAsync([path], Unloadable, Ct);

        PluginUnloadResult result = await _manager.UnloadAsync(path);

        Assert.Equal(PluginUnloadStatus.Unloaded, result.Status);
        Assert.Equal(["Dispose failed on purpose."], result.DisposeErrors);
        Assert.Single(_logs.Entries, e => e.Level == LogLevel.Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoadAllAsync_ConstructorThrows_DisposesPluginsAlreadyCreated(bool isUnloadable)
    {
        string path = _folder.AddTestPlugin();
        _switches.Add("ThrowInConstructor");

        PluginLoadResult result = await _manager.LoadAllAsync([path], new PluginLoadOptions { IsUnloadable = isUnloadable }, Ct);

        Assert.Equal("Constructor failed on purpose.", Assert.Single(result.Failures).Exception.Message);
        Assert.Empty(_manager.ActivePlugins);
        Assert.Equal(["stream open: True", "disposed"], _events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisposeAsync_DisposesPluginsAndRejectsFurtherLoads(bool isUnloadable)
    {
        string path = _folder.AddTestPlugin();
        await _manager.LoadAllAsync([path], new PluginLoadOptions { IsUnloadable = isUnloadable }, Ct);

        await _manager.DisposeAsync();
        await _manager.DisposeAsync(); // safe to call twice

        Assert.Empty(_manager.ActivePlugins);
        Assert.Single(_events, "disposed");
        Assert.Throws<ObjectDisposedException>(() => _manager.Load(path));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => _manager.LoadAllAsync([path], ct: Ct));
    }

    [Fact]
    public void AddPluginManager_RegistersOneSharedManager()
    {
        Assert.Same(_manager, _services.GetRequiredService<IPluginManager>());
        Assert.Empty(_manager.ActivePlugins);
    }

    [Fact]
    public async Task AddPluginManager_ContainerDisposed_DisposesPlugins()
    {
        await _manager.LoadAllAsync([_folder.AddTestPlugin()], ct: Ct);

        await _services.DisposeAsync();

        Assert.Single(_events, "disposed");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ExecuteTestPlugins()
    {
        Assert.Equal(2, _manager.ActivePlugins.Count);
        Assert.All(_manager.ActivePlugins, p => Assert.Null(p.Execute()));
        Assert.Contains(_manager.ActivePlugins, p => p.Description == "Hello");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AssertDemoPluginsLoaded() => DemoPluginAssert.BothLoaded(_manager.ActivePlugins);
}
