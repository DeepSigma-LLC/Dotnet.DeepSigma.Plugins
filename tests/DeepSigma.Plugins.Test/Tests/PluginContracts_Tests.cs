using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.TestContracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DeepSigma.Plugins.Test.Tests;

/// <summary>Tests using plugins through an application's own contract, and running them together.</summary>
public sealed class PluginContracts_Tests : IAsyncLifetime
{
    private readonly PluginFolder _folder = new();
    private readonly HashSet<string> _switches = [];
    private readonly ServiceProvider _services;
    private readonly PluginManager _manager;
    private readonly string _path;

    public PluginContracts_Tests()
    {
        _path = _folder.AddTestPlugin();
        _services = CreateServices().AddPluginManager().BuildServiceProvider();
        _manager = _services.GetRequiredService<PluginManager>();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        _folder.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetPlugins_SharedContract_ReturnsUsablePlugins(bool isUnloadable)
    {
        await _manager.LoadAllAsync([_path], new PluginLoadOptions { IsUnloadable = isUnloadable, SharedContracts = [typeof(IGreeter)] }, Ct);

        AssertGreets(_manager);

        PluginUnloadStatus expected = isUnloadable ? PluginUnloadStatus.Unloaded : PluginUnloadStatus.NotUnloadable;
        Assert.Equal(expected, (await _manager.UnloadAsync(_path)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IPluginManager_LoadsWithRegisteredOptions_WhicheverManagerIsUsed(bool useHotReload)
    {
        var options = new PluginLoadOptions { SharedContracts = [typeof(IGreeter)] };
        IServiceCollection registrations = CreateServices();
        if (useHotReload)
            registrations.AddPluginManagerHotReload(options);
        else
            registrations.AddPluginManager(options);
        await using ServiceProvider services = registrations.BuildServiceProvider();
        var manager = services.GetRequiredService<IPluginManager>();

        PluginLoadResult result = await manager.LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);

        Assert.Equal([_path], result.LoadedPaths);
        Assert.IsType(useHotReload ? typeof(PluginManagerHotReload) : typeof(PluginManager), manager);
        AssertGreets(manager);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoadAllAsync_SlowPlugin_DoesNotBlockCaller(bool useHotReload)
    {
        using var gate = new ManualResetEventSlim();
        IServiceCollection registrations = CreateServices().AddScoped<Stream>(_ =>
        {
            gate.Wait(TimeSpan.FromSeconds(5)); // the plugin's constructor waits here
            return new MemoryStream();
        });
        await using ServiceProvider services = useHotReload
            ? registrations.AddPluginManagerHotReload().BuildServiceProvider()
            : registrations.AddPluginManager().BuildServiceProvider();

        Task<PluginLoadResult> loading = services.GetRequiredService<IPluginManager>().LoadAllAsync(_folder.Root, PluginFolder.SearchPattern, Ct);
        bool wasStillLoading = !loading.IsCompleted;
        gate.Set();

        Assert.True(wasStillLoading);
        Assert.Single((await loading).LoadedPaths);
    }

    [Fact]
    public async Task GetPlugins_ContractNotShared_ThrowsWithAdvice()
    {
        await _manager.LoadAllAsync([_path], ct: Ct);

        var error = Assert.Throws<InvalidOperationException>(() => _manager.GetPlugins<IGreeter>());

        Assert.Contains("typeof(IGreeter)", error.Message);
    }

    [Fact]
    public async Task GetPlugins_NoPluginImplementsContract_ReturnsNothing()
    {
        await _manager.LoadAllAsync([_folder.AddGeneratedPlugin("Generated", "ReportPlugin", "1.0", "Report")], ct: Ct);

        Assert.Empty(_manager.GetPlugins<IGreeter>());
    }

    [Fact]
    public async Task AddPlugins_SharedContract_CanBeRequestedOrInjected()
    {
        var options = new PluginRegistrationOptions
        {
            SharedContracts = [typeof(IGreeter), typeof(IPlugin)],
            Lifetime = ServiceLifetime.Scoped
        };
        await using ServiceProvider services = CreateServices()
            .AddPlugins(_folder.Root, PluginFolder.SearchPattern, options)
            .AddTransient<Reception>()
            .BuildServiceProvider();
        await using AsyncServiceScope scope = services.CreateAsyncScope();

        Assert.Equal("Hello, Ada", Assert.Single(scope.ServiceProvider.GetPlugins<IGreeter>()).Greet("Ada"));
        Assert.Equal("Hello, Ada", Assert.Single(scope.ServiceProvider.GetRequiredService<Reception>().Greeters).Greet("Ada"));
        Assert.Equal(3, scope.ServiceProvider.GetPlugins<IPlugin>().Count); // listing IPlugin does not register it twice
    }

    [Fact]
    public async Task AddPlugins_ContractNotShared_GetPluginsThrowsWithAdvice()
    {
        await using ServiceProvider services = CreateServices()
            .AddPlugins(_folder.Root, PluginFolder.SearchPattern)
            .BuildServiceProvider();
        await using AsyncServiceScope scope = services.CreateAsyncScope();

        var error = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetPlugins<IGreeter>());

        Assert.Contains("typeof(IGreeter)", error.Message);
    }

    [Fact]
    public async Task HotReload_SharedContract_ReturnsUsablePlugins()
    {
        await using ServiceProvider services = CreateServices()
            .AddPluginManagerHotReload(new PluginLoadOptions { SharedContracts = [typeof(IGreeter)] })
            .BuildServiceProvider();
        var manager = services.GetRequiredService<PluginManagerHotReload>();

        await manager.ReloadPluginAsync(_path, Ct);

        AssertGreets(manager);
        Assert.Same(manager, services.GetRequiredService<IPluginManager>());
    }

    [Fact]
    public async Task ExecuteAllAsync_OnePluginThrows_RunsTheOtherExecutablePlugins()
    {
        _switches.Add("ThrowInExecute");
        await _manager.LoadAllAsync([_path], ct: Ct);

        IReadOnlyList<PluginExecutionResult> results = await _manager.ExecuteAllAsync(Ct);

        // The greeter is active but cannot be run, so it has no result.
        Assert.Equal(3, _manager.ActivePlugins.Count);
        Assert.Equal(["Failing Plugin", "Services Plugin"], results.Select(r => r.PluginName).Order());
        PluginExecutionResult failure = Assert.Single(results, r => !r.Succeeded);
        Assert.Equal("Services Plugin", failure.PluginName);
        Assert.Equal("Execute failed on purpose.", failure.Exception?.Message);
    }

    [Fact]
    public async Task ExecuteAllAsync_NoExecutablePlugins_ReturnsNothing()
    {
        await _manager.LoadAllAsync([_folder.AddGeneratedPlugin("Generated", "ReportPlugin", "1.0", "Report")], ct: Ct);

        Assert.Single(_manager.ActivePlugins);
        Assert.Empty(await _manager.ExecuteAllAsync(Ct));
    }

    [Fact]
    public async Task ExecuteAllAsync_CancelledToken_Throws()
    {
        await _manager.LoadAllAsync([_path], ct: Ct);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _manager.ExecuteAllAsync(new CancellationToken(canceled: true)));
    }

    private IServiceCollection CreateServices() =>
        new ServiceCollection().AddLogging().AddTestPluginServices(new ConcurrentQueue<string>(), _switches);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AssertGreets(IPluginManager manager) =>
        Assert.Equal("Hello, Ada", Assert.Single(manager.GetPlugins<IGreeter>()).Greet("Ada"));

    /// <summary>An application class that is given every greeter.</summary>
    private sealed class Reception(IEnumerable<IGreeter> greeters)
    {
        public IReadOnlyList<IGreeter> Greeters { get; } = [.. greeters];
    }
}
