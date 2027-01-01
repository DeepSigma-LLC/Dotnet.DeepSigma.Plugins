using System.Collections.Concurrent;
using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Model;
using DeepSigma.Plugins.TestContracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DeepSigma.Plugins.Test.Tests;

/// <summary>Tests how long the container keeps plugins added with AddPlugins.</summary>
public sealed class PluginLifetime_Tests : IDisposable
{
    private readonly PluginFolder _folder = new();
    private readonly ConcurrentQueue<string> _events = new();

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData(null, true, true)]
    [InlineData(ServiceLifetime.Singleton, true, true)]
    [InlineData(ServiceLifetime.Scoped, true, false)]
    [InlineData(ServiceLifetime.Transient, false, false)]
    public async Task AddPlugins_SharesCopiesAccordingToLifetime(ServiceLifetime? lifetime, bool sameWithinScope, bool sameAcrossScopes)
    {
        _folder.AddDemoPlugin();
        PluginRegistrationOptions? options = lifetime is null ? null : new PluginRegistrationOptions { Lifetime = lifetime.Value };
        await using ServiceProvider services = new ServiceCollection()
            .AddPlugins(_folder.Root, PluginFolder.SearchPattern, options)
            .BuildServiceProvider(validateScopes: true);
        await using AsyncServiceScope scope1 = services.CreateAsyncScope();
        await using AsyncServiceScope scope2 = services.CreateAsyncScope();

        IPlugin first = scope1.ServiceProvider.GetPlugins<IPlugin>()[0];

        Assert.Equal(sameWithinScope, ReferenceEquals(first, scope1.ServiceProvider.GetPlugins<IPlugin>()[0]));
        Assert.Equal(sameAcrossScopes, ReferenceEquals(first, scope2.ServiceProvider.GetPlugins<IPlugin>()[0]));
    }

    [Theory]
    [InlineData(ServiceLifetime.Singleton, true)]
    [InlineData(ServiceLifetime.Scoped, true)]
    [InlineData(ServiceLifetime.Transient, false)]
    public async Task AddPlugins_SharedContract_IsSameCopyAsIPlugin(ServiceLifetime lifetime, bool expected)
    {
        await using ServiceProvider services = BuildWithTestPlugin(lifetime, validateScopes: false);
        await using AsyncServiceScope scope = services.CreateAsyncScope();

        IGreeter asContract = Assert.Single(scope.ServiceProvider.GetServices<IGreeter>());
        IGreeter asPlugin = Assert.Single(scope.ServiceProvider.GetPlugins<IGreeter>()); // found through IPlugin

        Assert.Equal(expected, ReferenceEquals(asContract, asPlugin));
    }

    [Fact]
    public async Task AddPlugins_Singleton_IsDisposedOnceWithContainer()
    {
        ServiceProvider services = BuildWithTestPlugin(ServiceLifetime.Singleton, validateScopes: false);
        for (int i = 0; i < 3; i++)
            services.GetPlugins<IPlugin>();

        await services.DisposeAsync();

        Assert.Single(_events, "disposed");
    }

    [Fact]
    public async Task AddPlugins_Scoped_CanUseScopedServicesAndIsDisposedWithScope()
    {
        await using ServiceProvider services = BuildWithTestPlugin(ServiceLifetime.Scoped, validateScopes: true);

        await using (AsyncServiceScope scope = services.CreateAsyncScope())
        {
            Assert.Equal(3, scope.ServiceProvider.GetPlugins<IPlugin>().Count);
            Assert.DoesNotContain("disposed", _events);
        }

        Assert.Single(_events, "disposed");
    }

    [Fact]
    public async Task AddPlugins_SingletonNeedingScopedService_IsRejectedByScopeValidation()
    {
        await using ServiceProvider services = BuildWithTestPlugin(ServiceLifetime.Singleton, validateScopes: true);

        Assert.Throws<InvalidOperationException>(() => services.GetPlugins<IPlugin>());
    }

    private ServiceProvider BuildWithTestPlugin(ServiceLifetime lifetime, bool validateScopes)
    {
        _folder.AddTestPlugin();
        var options = new PluginRegistrationOptions { SharedContracts = [typeof(IGreeter)], Lifetime = lifetime };
        return new ServiceCollection()
            .AddLogging()
            .AddTestPluginServices(_events, new HashSet<string>())
            .AddPlugins(_folder.Root, PluginFolder.SearchPattern, options)
            .BuildServiceProvider(validateScopes);
    }
}
