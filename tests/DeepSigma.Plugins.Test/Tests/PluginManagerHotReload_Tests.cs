using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using DeepSigma.Plugins.Abstractions;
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
        _services = _logs.CreateServices().AddPluginManagerHotReload().BuildServiceProvider();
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
        _folder.AddTestPlugin();

        await _manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);

        TestPluginAssert.AllLoaded(_manager.ActivePlugins);
        Assert.Contains(_logs.Entries, e => e.Category == TestPluginAssert.LoggerPluginCategory);
    }

    [Fact]
    public async Task LoadAllAsync_WithoutServiceProvider_LoadsAndReloadsPlugins()
    {
        string path = _folder.AddTestPlugin();
        await using var manager = new PluginManagerHotReload();

        await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);
        Assert.True(await manager.ReloadPluginAsync(path, Ct));

        TestPluginAssert.AllLoaded(manager.ActivePlugins);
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
        string path = _folder.AddTestPlugin();
        await _manager.ReloadPluginAsync(path, Ct);
        IReadOnlyList<IPlugin> before = _manager.ActivePlugins;

        await _manager.ReloadPluginAsync(path, Ct);

        TestPluginAssert.AllLoaded(_manager.ActivePlugins);
        Assert.Empty(before.Intersect(_manager.ActivePlugins));
    }

    [Fact]
    public async Task ReloadPluginAsync_ConcurrentCalls_LeaveOneCopy()
    {
        string path = _folder.AddTestPlugin();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => _manager.ReloadPluginAsync(path, Ct), Ct)));

        TestPluginAssert.AllLoaded(_manager.ActivePlugins);
    }

    [Fact]
    public async Task ReloadPluginAsync_CancelledToken_Throws()
    {
        string path = _folder.AddTestPlugin();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _manager.ReloadPluginAsync(path, new CancellationToken(canceled: true)));

        Assert.Empty(_manager.ActivePlugins);
    }

    [Fact]
    public async Task LoadAllAsync_SamePluginInTwoFolders_KeepsFirstByPath()
    {
        string second = _folder.AddTestPlugin("B");
        string first = _folder.AddTestPlugin("A");

        PluginLoadResult result = await _manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);

        TestPluginAssert.AllLoaded(_manager.ActivePlugins);
        Assert.Equal([first], result.LoadedPaths);
        Assert.Equal([second], result.DuplicatePaths);
    }

    [Fact]
    public async Task ReloadPluginAsync_WithoutContainer_UnloadsOldVersion()
    {
        string path = _folder.AddGeneratedPlugin("Report", "ReportPlugin", "1.0", "Report");
        await using var manager = new PluginManagerHotReload(
            new LoggerOnlyServiceProvider(_services.GetRequiredService<ILogger<PluginManagerHotReload>>()));

        await manager.ReloadPluginAsync(path, Ct);
        await manager.ReloadPluginAsync(path, Ct);

        Assert.DoesNotContain(_logs.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task ReloadPluginAsync_NewVersionIsBroken_KeepsOldVersionUntilFixed()
    {
        string path = _folder.AddGeneratedPlugin("Report", "ReportPlugin", "1.0", "Report");
        await _manager.ReloadPluginAsync(path, Ct);

        await File.WriteAllTextAsync(path, "This is not an assembly.", Ct);
        await Assert.ThrowsAsync<BadImageFormatException>(() => _manager.ReloadPluginAsync(path, Ct));
        Assert.Equal(["Report 1.0"], Names());

        GeneratedPlugin.Save(path, "ReportPlugin", new Version(2, 0), ["Report"]);
        Assert.True(await _manager.ReloadPluginAsync(path, Ct));
        Assert.Equal(["Report 2.0"], Names());
    }

    [Fact]
    public async Task ReloadPluginAsync_NewConstructorThrows_KeepsOldVersion()
    {
        var events = new ConcurrentQueue<string>();
        var switches = new HashSet<string>();
        await using ServiceProvider services = _logs.CreateServices()
            .AddTestPluginServices(events, switches)
            .AddPluginManagerHotReload()
            .BuildServiceProvider();
        var manager = services.GetRequiredService<PluginManagerHotReload>();
        string path = _folder.AddTestPlugin();
        await manager.ReloadPluginAsync(path, Ct);

        switches.Add("ThrowInConstructor");
        await Assert.ThrowsAsync<InvalidOperationException>(() => manager.ReloadPluginAsync(path, Ct));

        Assert.Equal(3, manager.ActivePlugins.Count);
        Assert.Single(events, "disposed"); // only the new copy that failed
    }

    [Fact]
    public async Task ReloadPluginAsync_KeepsPluginOrder()
    {
        string first = _folder.AddGeneratedPlugin("A", "APlugin", "1.0", "A");
        _folder.AddGeneratedPlugin("B", "BPlugin", "1.0", "B");
        await _manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);

        GeneratedPlugin.Save(first, "APlugin", new Version(2, 0), ["A"]);
        await _manager.ReloadPluginAsync(first, Ct);

        Assert.Equal(["A 2.0", "B 1.0"], Names());
    }

    [Fact]
    public async Task ReloadPluginAsync_FileDeleted_UnloadsPlugins()
    {
        string path = _folder.AddTestPlugin();
        await _manager.ReloadPluginAsync(path, Ct);

        File.Delete(path);

        Assert.False(await _manager.ReloadPluginAsync(path, Ct));
        Assert.Empty(_manager.ActivePlugins);
    }

    [Fact]
    public async Task TemporaryCopies_AreDeletedAfterReloadAndDispose()
    {
        string path = _folder.AddTestPlugin();
        await _manager.ReloadPluginAsync(path, Ct);
        string first = CopiedFolder();

        await _manager.ReloadPluginAsync(path, Ct);
        string second = CopiedFolder();
        Assert.NotEqual(first, second);
        Assert.False(Directory.Exists(first));
        Assert.True(Directory.Exists(second));

        await _manager.DisposeAsync();
        // Another test run may be looking at the folder at this moment, and then deletes it instead.
        string root = Path.GetDirectoryName(second)!;
        for (int i = 0; Directory.Exists(root) && i < 100; i++)
            await Task.Delay(20, Ct);

        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task TemporaryCopies_LeftByCrash_AreDeletedButThoseInUseAreKept()
    {
        // Other tests, and other test runs, clean up the same temp folder at the same time. So the folder in use is held from
        // the moment it can be recognized, and the abandoned one may be deleted by someone else.
        string abandoned = CreateCopiesFolder();
        File.WriteAllText(Path.Combine(abandoned, "in-use"), "");
        string inUse = CreateCopiesFolder();
        using (new FileStream(Path.Combine(inUse, "in-use"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            await _manager.ReloadPluginAsync(_folder.AddTestPlugin(), Ct);

            for (int i = 0; Directory.Exists(abandoned) && i < 100; i++)
                await Task.Delay(20, Ct);

            Assert.False(Directory.Exists(abandoned));
            Assert.True(File.Exists(Path.Combine(inUse, "1", "Plugin.dll")));
            Directory.Delete(Path.Combine(inUse, "1"), recursive: true);
        }

        try
        {
            Directory.Delete(inUse, recursive: true);
        }
        catch (IOException)
        {
            // Someone else is already deleting it, now that it is no longer in use.
        }

        static string CreateCopiesFolder()
        {
            string root = Directory.CreateTempSubdirectory("DeepSigma.Plugins-").FullName;
            Directory.CreateDirectory(Path.Combine(root, "1"));
            File.WriteAllText(Path.Combine(root, "1", "Plugin.dll"), "");
            return root;
        }
    }

    [Fact]
    public async Task DisposeAsync_UnloadsPluginsAndRejectsFurtherReloads()
    {
        string path = _folder.AddTestPlugin();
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
        string good = _folder.AddTestPlugin("Z");

        PluginLoadResult result = await _manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);

        TestPluginAssert.AllLoaded(_manager.ActivePlugins);
        Assert.Equal([good], result.LoadedPaths);
        Assert.Equal(2, result.Failures.Count);
    }

    [Fact]
    public async Task ReloadPluginAsync_LoadedPluginFile_CanBeOverwritten()
    {
        string path = _folder.AddTestPlugin();
        await _manager.ReloadPluginAsync(path, Ct);

        File.Copy(PluginFolder.OriginalTestPlugin, path, overwrite: true);
        await _manager.ReloadPluginAsync(path, Ct);

        TestPluginAssert.AllLoaded(_manager.ActivePlugins);
    }

    [Fact]
    public async Task ReloadPluginAsync_WithServiceProvider_UnloadsOldVersion()
    {
        string path = _folder.AddTestPlugin();

        await _manager.ReloadPluginAsync(path, Ct);
        await _manager.ReloadPluginAsync(path, Ct);

        Assert.DoesNotContain(_logs.Entries, e => e.Level == LogLevel.Warning);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private List<string> Names() => [.. _manager.ActivePlugins.Select(p => p.Name)];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private string CopiedFolder() => Path.GetDirectoryName(_manager.ActivePlugins[0].GetType().Assembly.Location)!;

    private sealed class LoggerOnlyServiceProvider(ILogger<PluginManagerHotReload> logger) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(ILogger<PluginManagerHotReload>) ? logger : null;
    }
}
