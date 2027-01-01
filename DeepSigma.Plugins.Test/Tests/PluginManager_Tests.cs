using DeepSigma.Plugins.Abstraction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DeepSigma.Plugins.Test.Tests;

public sealed class PluginManager_Tests : IDisposable
{
    private readonly PluginFolder _folder = new();
    private readonly RecordingLoggerProvider _logs = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task LoadAllAsync_WithoutServiceProvider_LoadsEveryPluginInAssembly()
    {
        _folder.AddDemoPlugin();
        var manager = new PluginManager();

        await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }

    [Fact]
    public async Task LoadAllAsync_WithServiceProvider_InjectsHostServices()
    {
        _folder.AddDemoPlugin();
        await using ServiceProvider services = _logs.CreateServices().BuildServiceProvider();
        var manager = new PluginManager(services);

        await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
        Assert.Contains(_logs.Entries, e => e.Category == DemoPluginAssert.LoggerPluginCategory);
    }

    [Fact]
    public async Task LoadAllAsync_WhenOptionalServiceIsNotRegistered_StillLoadsPlugins()
    {
        _folder.AddDemoPlugin();
        await using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
        var manager = new PluginManager(services);

        await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }

    [Fact]
    public async Task LoadAllAsync_RelativePath_LoadsPlugins()
    {
        string relativePath = Path.GetRelativePath(Environment.CurrentDirectory, PluginFolder.OriginalDemoPlugin);
        var manager = new PluginManager();

        await manager.LoadAllAsync([relativePath], ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }

    [Fact]
    public async Task LoadAllAsync_SamePluginInTwoFolders_KeepsOneCopy()
    {
        _folder.AddDemoPlugin("First");
        _folder.AddDemoPlugin("Second");
        var manager = new PluginManager();

        await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }

    [Fact]
    public async Task LoadAllAsync_CalledTwice_DoesNotDuplicatePlugins()
    {
        string path = _folder.AddDemoPlugin();
        var manager = new PluginManager();

        await manager.LoadAllAsync([path], ct: Ct);
        await manager.LoadAllAsync([path], ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }

    [Fact]
    public async Task LoadAllAsync_BadAssemblies_AreLoggedAndDoNotStopOthers()
    {
        string corrupt = _folder.AddCorruptPlugin();
        string empty = _folder.AddAssemblyWithoutPlugins();
        _folder.AddDemoPlugin();
        await using ServiceProvider services = _logs.CreateServices().BuildServiceProvider();
        var manager = new PluginManager(services);

        await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
        List<LogEntry> errors = [.. _logs.Entries.Where(e => e.Level == LogLevel.Error)];
        Assert.Equal(2, errors.Count);
        Assert.Contains(errors, e => e.Message.Contains(corrupt));
        Assert.Contains(errors, e => e.Message.Contains(empty));
    }

    [Fact]
    public async Task LoadAllAsync_CancelledToken_Throws()
    {
        string path = _folder.AddDemoPlugin();
        var manager = new PluginManager();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => manager.LoadAllAsync([path], ct: new CancellationToken(canceled: true)));

        Assert.Empty(manager.ActivePlugins);
    }

    [Fact]
    public async Task ActivePlugins_ReturnsSnapshot()
    {
        string path = _folder.AddDemoPlugin();
        var manager = new PluginManager();
        IReadOnlyList<IPlugin> before = manager.ActivePlugins;

        await manager.LoadAllAsync([path], ct: Ct);

        Assert.Empty(before);
        Assert.Equal(2, manager.ActivePlugins.Count);
    }

    [Fact]
    public void Load_AbsolutePath_LoadsEveryPluginInAssembly()
    {
        var manager = new PluginManager();

        manager.Load(_folder.AddDemoPlugin());

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }

    [Fact]
    public async Task Load_WithServiceProvider_InjectsHostServices()
    {
        await using ServiceProvider services = _logs.CreateServices().BuildServiceProvider();
        var manager = new PluginManager(services);

        manager.Load(_folder.AddDemoPlugin());

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
        Assert.Contains(_logs.Entries, e => e.Category == DemoPluginAssert.LoggerPluginCategory);
    }

    [Fact(Skip = "Known issue: Load does not resolve relative paths, unlike LoadAllAsync.")]
    public void Load_RelativePath_LoadsPlugins()
    {
        string relativePath = Path.GetRelativePath(Environment.CurrentDirectory, PluginFolder.OriginalDemoPlugin);
        var manager = new PluginManager();

        manager.Load(relativePath);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }
}
