using DeepSigma.Plugins.Abstractions;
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
    public async Task LoadAllAsync_SamePluginInTwoFolders_KeepsFirstByPath()
    {
        string second = _folder.AddDemoPlugin("B");
        string first = _folder.AddDemoPlugin("A");
        var manager = new PluginManager();

        PluginLoadResult result = await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
        Assert.Equal([first], result.LoadedPaths);
        Assert.Equal([second], result.DuplicatePaths);
        Assert.Empty(result.Failures);
    }

    [Fact]
    public async Task LoadAllAsync_MissingFolder_LogsWarningAndLoadsNothing()
    {
        await using ServiceProvider services = _logs.CreateServices().BuildServiceProvider();
        var manager = new PluginManager(services);

        PluginLoadResult result = await manager.LoadAllAsync(Path.Combine(_folder.Root, "Missing"), PluginFolder.SearchPattern, ct: Ct);

        Assert.Empty(manager.ActivePlugins);
        Assert.Empty(result.Failures);
        Assert.Single(_logs.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task LoadAllAsync_WithoutLogger_ReturnsFailures()
    {
        string corrupt = _folder.AddCorruptPlugin();
        string demo = _folder.AddDemoPlugin();
        var manager = new PluginManager();

        PluginLoadResult result = await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        Assert.Equal([demo], result.LoadedPaths);
        PluginLoadFailure failure = Assert.Single(result.Failures);
        Assert.Equal(corrupt, failure.Path);
        Assert.IsType<BadImageFormatException>(failure.Exception);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task LoadAllAsync_PluginsAreUnloadableOnlyWhenChosen(bool? isUnloadable, bool expected)
    {
        string path = _folder.AddDemoPlugin();
        var manager = new PluginManager();
        PluginLoadOptions? options = isUnloadable is null ? null : new PluginLoadOptions { IsUnloadable = isUnloadable.Value };

        await manager.LoadAllAsync([path], options, Ct);

        Assert.All(manager.ActivePlugins, p => Assert.Equal(expected, p.GetType().IsCollectible));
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
    public async Task ActivePlugins_KeepsLoadOrder()
    {
        string[] names = ["A", "B", "C", "D", "E"];
        foreach (string name in names.Reverse())
            _folder.AddGeneratedPlugin(name, name + "Plugin", "1.0", name);
        await using var manager = new PluginManager();

        await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        Assert.Equal(names.Select(n => n + " 1.0"), manager.ActivePlugins.Select(p => p.Name));
    }

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000000", "Report", "has no Id")]
    [InlineData("11111111-1111-1111-1111-111111111111", " ", "has no Name")]
    public async Task LoadAllAsync_PluginWithoutIdOrName_IsReportedAsFailure(string id, string name, string expected)
    {
        string path = Path.Combine(_folder.Root, "ReportPlugin.dll");
        GeneratedPlugin.Save(path, "ReportPlugin", new Version(1, 0), ["Report"], new Guid(id), name);
        await using var manager = new PluginManager();

        PluginLoadResult result = await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        Assert.Empty(manager.ActivePlugins);
        string message = Assert.Single(result.Failures).Exception.Message;
        Assert.Contains("Generated.Report", message);
        Assert.Contains(expected, message);
    }

    [Fact]
    public async Task LoadAsync_MissingFile_ThrowsFileNotFound()
    {
        string missing = Path.Combine(_folder.Root, "Missing.dll");
        await using var manager = new PluginManager();

        var error = await Assert.ThrowsAsync<FileNotFoundException>(() => manager.LoadAsync(missing, ct: Ct));

        Assert.Equal(missing, error.FileName);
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
    public async Task LoadAsync_AbsolutePath_LoadsEveryPluginInAssembly()
    {
        var manager = new PluginManager();

        await manager.LoadAsync(_folder.AddDemoPlugin(), ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }

    [Fact]
    public async Task LoadAsync_SamePluginTwice_ReturnsFalseAndKeepsOneCopy()
    {
        var manager = new PluginManager();

        Assert.True(await manager.LoadAsync(_folder.AddDemoPlugin("A"), ct: Ct));
        Assert.False(await manager.LoadAsync(_folder.AddDemoPlugin("B"), ct: Ct));

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }

    [Fact]
    public async Task LoadAsync_BadAssembly_Throws()
    {
        var manager = new PluginManager();

        await Assert.ThrowsAsync<BadImageFormatException>(() => manager.LoadAsync(_folder.AddCorruptPlugin(), ct: Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => manager.LoadAsync(_folder.AddAssemblyWithoutPlugins(), ct: Ct));
    }

    [Fact]
    public async Task LoadAsync_WithServiceProvider_InjectsHostServices()
    {
        await using ServiceProvider services = _logs.CreateServices().BuildServiceProvider();
        var manager = new PluginManager(services);

        await manager.LoadAsync(_folder.AddDemoPlugin(), ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
        Assert.Contains(_logs.Entries, e => e.Category == DemoPluginAssert.LoggerPluginCategory);
    }

    [Fact]
    public async Task LoadAsync_RelativePath_LoadsPlugins()
    {
        string relativePath = Path.GetRelativePath(Environment.CurrentDirectory, PluginFolder.OriginalDemoPlugin);
        var manager = new PluginManager();

        await manager.LoadAsync(relativePath, ct: Ct);

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }
}
