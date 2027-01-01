using System.Runtime.CompilerServices;
using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DeepSigma.Plugins.Test.Tests;

/// <summary>
/// Tests which assembly is used when several have the same name. Version 2 adds a class that comes first, which must not
/// make it look like a different plugin.
/// </summary>
public sealed class PluginVersions_Tests : IDisposable
{
    private readonly PluginFolder _folder = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task LoadAllAsync_TwoVersionsInFolder_KeepsNewest()
    {
        (string v1, string v2) = AddTwoVersions();
        await using var manager = new PluginManager();

        PluginLoadResult result = await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        Assert.Equal(["Archive 2.0", "Report 2.0"], Names(manager));
        Assert.Equal([v2], result.LoadedPaths);
        Assert.Equal([v1], result.DuplicatePaths);
        Assert.Empty(result.Failures);
    }

    [Fact]
    public async Task LoadAllAsync_ComparesVersionsAsNumbers()
    {
        _folder.AddGeneratedPlugin("v10", "ReportPlugin", "10.0", "Report");
        _folder.AddGeneratedPlugin("v9", "ReportPlugin", "9.0", "Report");
        await using var manager = new PluginManager();

        await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        Assert.Equal(["Report 10.0"], Names(manager));
    }

    [Fact]
    public async Task LoadAllAsync_ExplicitPaths_KeepsFirstGiven()
    {
        (string v1, string v2) = AddTwoVersions();
        await using var manager = new PluginManager();

        PluginLoadResult result = await manager.LoadAllAsync([v1, v2], ct: Ct);

        Assert.Equal(["Report 1.0"], Names(manager));
        Assert.Equal([v2], result.DuplicatePaths);
    }

    [Fact]
    public async Task LoadAsync_OlderVersionActive_IsNotReplacedUntilUnloaded()
    {
        (string v1, string v2) = AddTwoVersions();
        var options = new PluginLoadOptions { IsUnloadable = true };
        await using var manager = new PluginManager();
        Assert.True(await manager.LoadAsync(v1, options, Ct));

        Assert.False(await manager.LoadAsync(v2, options, Ct));
        Assert.Equal(["Report 1.0"], Names(manager));

        await manager.UnloadAsync(v1);
        Assert.True(await manager.LoadAsync(v2, options, Ct));
        Assert.Equal(["Archive 2.0", "Report 2.0"], Names(manager));
    }

    [Fact]
    public async Task LoadAllAsync_SameClassInDifferentAssemblies_LoadsBoth()
    {
        _folder.AddGeneratedPlugin("A", "AlphaPlugin", "1.0", "Report");
        _folder.AddGeneratedPlugin("B", "BetaPlugin", "2.0", "Report");
        await using var manager = new PluginManager();

        await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, ct: Ct);

        Assert.Equal(["Report 1.0", "Report 2.0"], Names(manager));
    }

    [Fact]
    public async Task AddPlugins_TwoVersionsInFolder_RegistersNewest()
    {
        AddTwoVersions();

        await using ServiceProvider services = new ServiceCollection()
            .AddPlugins(_folder.Root, PluginFolder.SearchPattern)
            .BuildServiceProvider();

        Assert.Equal(["Archive 2.0", "Report 2.0"], services.GetPlugins<IPlugin>().Select(p => p.Name).Order());
    }

    [Fact]
    public async Task HotReload_TwoVersionsInFolder_KeepsNewest()
    {
        (string v1, _) = AddTwoVersions();
        await using ServiceProvider services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var manager = new PluginManagerHotReload(services, services.GetRequiredService<ILogger<PluginManagerHotReload>>());

        PluginLoadResult result = await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);

        Assert.Equal(["Archive 2.0", "Report 2.0"], Names(manager));
        Assert.Equal([v1], result.DuplicatePaths);
    }

    private (string V1, string V2) AddTwoVersions() => (
        _folder.AddGeneratedPlugin("v1", "ReportPlugin", "1.0", "Report"),
        _folder.AddGeneratedPlugin("v2", "ReportPlugin", "2.0", "Archive", "Report"));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<string> Names(IPluginManager manager) => [.. manager.ActivePlugins.Select(p => p.Name).Order()];
}
