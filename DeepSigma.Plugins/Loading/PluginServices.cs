using DeepSigma.Plugins.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Runtime.Loader;

namespace DeepSigma.Plugins.Loading;

/// <summary>
/// The services given to an unloadable plugin assembly: the host's services, plus a small private container for
/// requests that involve the plugin's own types.
/// </summary>
/// <remarks>
/// A container remembers every type it is asked for, such as <c>ILogger&lt;MyPlugin&gt;</c>, for as long as it lives. If
/// the host's container saw the plugin's types, the plugin could never unload. The private container is thrown away
/// with the plugin. It provides logging, through the host's logger factory, and options with their default values.
/// </remarks>
internal sealed class PluginServices : IKeyedServiceProvider, IServiceProviderIsKeyedService, IServiceScopeFactory, IServiceScope, IAsyncDisposable
{
    private readonly AssemblyLoadContext _pluginContext;
    private readonly IServiceProvider _host;
    private readonly IServiceScope? _hostScope;
    private readonly ServiceProvider _private;
    private readonly IServiceScope? _privateScope;

    /// <summary>Creates the services for a plugin assembly, with their own host scope if the host supports scopes.</summary>
    internal PluginServices(IServiceProvider host, AssemblyLoadContext pluginContext)
    {
        _pluginContext = pluginContext;
        _private = CreatePrivateContainer(host);
        _hostScope = host.GetService<IServiceScopeFactory>()?.CreateAsyncScope();
        _host = _hostScope?.ServiceProvider ?? host;
    }

    /// <summary>Creates a scope requested by the plugin. It shares the private container without owning it.</summary>
    private PluginServices(PluginServices parent)
    {
        _pluginContext = parent._pluginContext;
        _private = parent._private;
        _privateScope = _private.CreateAsyncScope();
        _hostScope = parent._host.CreateAsyncScope();
        _host = _hostScope.ServiceProvider;
    }

    public IServiceProvider ServiceProvider => this;

    private IServiceProvider PrivateServices => _privateScope?.ServiceProvider ?? _private;

    public object? GetService(Type serviceType)
    {
        // Hand out this object in place of the host's own provider, or plugins could bypass it.
        if (serviceType == typeof(IServiceProvider)
            || serviceType == typeof(IKeyedServiceProvider)
            || serviceType == typeof(IServiceScopeFactory)
            || serviceType == typeof(IServiceProviderIsService)
            || serviceType == typeof(IServiceProviderIsKeyedService))
        {
            return serviceType == typeof(IServiceProvider) || _host.GetService(serviceType) is not null ? this : null;
        }

        return InvolvesPluginType(serviceType) ? PrivateServices.GetService(serviceType) : _host.GetService(serviceType);
    }

    public object? GetKeyedService(Type serviceType, object? serviceKey) =>
        KeyedServicesFor(serviceType).GetKeyedService(serviceType, serviceKey);

    public object GetRequiredKeyedService(Type serviceType, object? serviceKey) =>
        KeyedServicesFor(serviceType).GetRequiredKeyedService(serviceType, serviceKey);

    public bool IsService(Type serviceType) =>
        (InvolvesPluginType(serviceType) ? PrivateServices : _host)
            .GetService<IServiceProviderIsService>()?.IsService(serviceType) ?? false;

    public bool IsKeyedService(Type serviceType, object? serviceKey) =>
        (InvolvesPluginType(serviceType) ? PrivateServices : _host)
            .GetService<IServiceProviderIsKeyedService>()?.IsKeyedService(serviceType, serviceKey) ?? false;

    public IServiceScope CreateScope() => new PluginServices(this);

    public void Dispose()
    {
        _hostScope?.Dispose();
        _privateScope?.Dispose();
        if (_privateScope is null)
            _private.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        await LoadedPluginGroup.DisposeObjectAsync(_hostScope);
        await LoadedPluginGroup.DisposeObjectAsync(_privateScope);
        if (_privateScope is null)
            await _private.DisposeAsync();
    }

    private static ServiceProvider CreatePrivateContainer(IServiceProvider host)
    {
        var services = new ServiceCollection();
        services.AddOptions();
        // Registered as an instance, so disposing the private container leaves the host's factory alone.
        services.AddSingleton(host.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        return services.BuildServiceProvider();
    }

    private IKeyedServiceProvider KeyedServicesFor(Type serviceType) =>
        (InvolvesPluginType(serviceType) ? PrivateServices : _host) as IKeyedServiceProvider
        ?? throw new InvalidOperationException("The host's service provider does not support keyed services.");

    private bool InvolvesPluginType(Type type)
    {
        if (type.HasElementType)
            return InvolvesPluginType(type.GetElementType()!);

        return AssemblyLoadContext.GetLoadContext(type.Assembly) == _pluginContext
            || type.GetGenericArguments().Any(InvolvesPluginType);
    }
}
