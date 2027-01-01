using DeepSigma.Plugins.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DeepSigma.Plugins.Test.Tests;

public sealed class PluginServiceCollectionExtensions_Tests : IDisposable
{
    private readonly PluginFolder _folder = new();
    private readonly RecordingLoggerProvider _logs = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task AddPlugins_RegistersEveryPluginWithHostServices()
    {
        _folder.AddDemoPlugin();

        await using ServiceProvider services = _logs.CreateServices()
            .AddPlugins(_folder.Root, PluginFolder.SearchPattern)
            .BuildServiceProvider();

        DemoPluginAssert.BothLoaded(services.GetServices<IPlugin>());
        Assert.Contains(_logs.Entries, e => e.Category == DemoPluginAssert.LoggerPluginCategory);
    }

    [Fact]
    public async Task AddPlugins_WhenOptionalServiceIsNotRegistered_StillResolvesPlugins()
    {
        _folder.AddDemoPlugin();

        await using ServiceProvider services = new ServiceCollection()
            .AddPlugins(_folder.Root, PluginFolder.SearchPattern)
            .BuildServiceProvider();

        DemoPluginAssert.BothLoaded(services.GetServices<IPlugin>());
    }

    [Fact]
    public void AddPlugins_ByDefault_RegistersPluginsAsSingletons()
    {
        _folder.AddDemoPlugin();

        IServiceCollection services = new ServiceCollection().AddPlugins(_folder.Root, PluginFolder.SearchPattern);

        Assert.Equal(2, services.Count);
        Assert.All(services, d => Assert.Equal(ServiceLifetime.Singleton, d.Lifetime));
    }

    [Fact]
    public async Task AddPlugins_RelativeFolder_RegistersPlugins()
    {
        _folder.AddDemoPlugin();

        await using ServiceProvider services = new ServiceCollection()
            .AddPlugins(Path.GetRelativePath(Environment.CurrentDirectory, _folder.Root), PluginFolder.SearchPattern)
            .BuildServiceProvider();

        DemoPluginAssert.BothLoaded(services.GetServices<IPlugin>());
    }

    [Fact]
    public async Task AddPlugins_SamePluginInTwoFolders_RegistersOneCopy()
    {
        _folder.AddDemoPlugin("A");
        string second = _folder.AddDemoPlugin("B");

        await using ServiceProvider services = new ServiceCollection()
            .AddPlugins(_folder.Root, PluginFolder.SearchPattern)
            .AddPlugin(second)
            .BuildServiceProvider();

        DemoPluginAssert.BothLoaded(services.GetServices<IPlugin>());
    }

    [Fact]
    public void AddPlugins_CorruptAssembly_Throws()
    {
        _folder.AddCorruptPlugin();

        Assert.Throws<BadImageFormatException>(
            () => new ServiceCollection().AddPlugins(_folder.Root, PluginFolder.SearchPattern));
    }

    [Fact]
    public void AddPlugins_AssemblyWithoutPlugins_RegistersNothing()
    {
        _folder.AddAssemblyWithoutPlugins();

        Assert.Empty(new ServiceCollection().AddPlugins(_folder.Root, PluginFolder.SearchPattern));
    }

    [Fact]
    public async Task AddPlugins_PluginWithoutId_ThrowsWhenRequested()
    {
        GeneratedPlugin.Save(Path.Combine(_folder.Root, "ReportPlugin.dll"), "ReportPlugin", new Version(1, 0), ["Report"], Guid.Empty);

        await using ServiceProvider services = new ServiceCollection()
            .AddPlugins(_folder.Root, PluginFolder.SearchPattern)
            .BuildServiceProvider();

        var error = Assert.Throws<InvalidOperationException>(() => services.GetPlugins<IPlugin>());
        Assert.Contains("has no Id", error.Message);
    }

    [Fact]
    public void AddPlugins_MissingFolder_RegistersNothing()
    {
        IServiceCollection services = new ServiceCollection()
            .AddPlugins(Path.Combine(_folder.Root, "Missing"), PluginFolder.SearchPattern);

        Assert.Empty(services);
    }

    [Fact]
    public async Task AddPlugin_RegistersEveryPluginInAssembly()
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddPlugin(_folder.AddDemoPlugin())
            .BuildServiceProvider();

        DemoPluginAssert.BothLoaded(services.GetServices<IPlugin>());
    }

    [Fact]
    public void AddPlugin_MissingFile_RegistersNothing()
    {
        IServiceCollection services = new ServiceCollection().AddPlugin(Path.Combine(_folder.Root, "Missing.dll"));

        Assert.Empty(services);
    }

    [Fact]
    public async Task AddPluginRequired_RegistersEveryPluginInAssembly()
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddPluginRequired(_folder.AddDemoPlugin())
            .BuildServiceProvider();

        DemoPluginAssert.BothLoaded(services.GetServices<IPlugin>());
    }

    [Fact]
    public void AddPluginRequired_MissingFile_Throws()
    {
        Assert.Throws<FileNotFoundException>(
            () => new ServiceCollection().AddPluginRequired(Path.Combine(_folder.Root, "Missing.dll")));
    }

    [Fact]
    public async Task GetPlugins_IPlugin_ReturnsEveryRegisteredPlugin()
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddPlugin(_folder.AddDemoPlugin())
            .BuildServiceProvider();

        DemoPluginAssert.BothLoaded(services.GetPlugins<IPlugin>());
    }

    [Fact]
    public async Task AddPluginManagerHotReload_WithoutLogging_LoadsPlugins()
    {
        await using ServiceProvider services = new ServiceCollection().AddPluginManagerHotReload().BuildServiceProvider();
        var manager = services.GetRequiredService<PluginManagerHotReload>();

        Assert.True(await manager.ReloadPluginAsync(_folder.AddDemoPlugin(), TestContext.Current.CancellationToken));

        DemoPluginAssert.BothLoaded(manager.ActivePlugins);
    }
}
