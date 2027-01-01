using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Loading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DeepSigma.Plugins;

/// <summary>
/// Registers plugins with a dependency injection container.
/// </summary>
/// <remarks>The container holds plugins added with AddPlugins or AddPlugin for its whole life, so they cannot be
/// unloaded. Use <see cref="AddPluginManager"/> for plugins that can.</remarks>
public static class PluginServiceCollectionExtensions
{
    /// <summary>
    /// Discovers and registers plugin implementations from assemblies in a directory.
    /// </summary>
    /// <remarks>If the directory has several versions of an assembly, only the newest is registered. An assembly that is
    /// already registered is never replaced. If the plugins root directory does not exist, the service collection is
    /// returned unchanged. An assembly that cannot be loaded throws.</remarks>
    /// <param name="services">The service collection to which plugins are added.</param>
    /// <param name="pluginsRootPath">The root directory containing plugin assemblies.</param>
    /// <param name="searchPattern">The search pattern used to identify plugin assembly files. Example: "*Plugin.dll"</param>
    /// <param name="options">Options for the registered plugins, or null for the defaults.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddPlugins(this IServiceCollection services, string pluginsRootPath, string searchPattern, PluginRegistrationOptions? options = null)
    {
        SharedAssemblies shared = SharedAssemblies.For(options?.SharedContracts);
        foreach (string pluginPath in PluginAssembly.FindPaths(pluginsRootPath, searchPattern))
            Register(services, pluginPath, shared, options);

        return services;
    }

    /// <summary>
    /// Registers the plugin implementations in an optional assembly. Does nothing if the file does not exist.
    /// </summary>
    /// <param name="services">The service collection to which plugins are added.</param>
    /// <param name="pluginPath">The absolute or relative path of the plugin assembly.</param>
    /// <param name="options">Options for the registered plugins, or null for the defaults.</param>
    /// <returns>The service collection, unchanged if the file does not exist.</returns>
    public static IServiceCollection AddPlugin(this IServiceCollection services, string pluginPath, PluginRegistrationOptions? options = null)
    {
        if (File.Exists(pluginPath))
            Register(services, pluginPath, SharedAssemblies.For(options?.SharedContracts), options);

        return services;
    }

    /// <summary>
    /// Registers the plugin implementations in an assembly that must exist.
    /// </summary>
    /// <param name="services">The service collection to which plugins are added.</param>
    /// <param name="pluginPath">The absolute or relative path of the plugin assembly.</param>
    /// <param name="options">Options for the registered plugins, or null for the defaults.</param>
    /// <returns>The service collection.</returns>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public static IServiceCollection AddPluginRequired(this IServiceCollection services, string pluginPath, PluginRegistrationOptions? options = null)
    {
        Register(services, pluginPath, SharedAssemblies.For(options?.SharedContracts), options);
        return services;
    }

    /// <summary>
    /// Registers a <see cref="PluginManager"/> that supplies its plugins with this container's services.
    /// </summary>
    /// <remarks>Use this to load plugins while the application runs, or to unload them. Nothing is loaded until the
    /// application calls the manager. The manager disposes its plugins asynchronously, so the container must be disposed
    /// with <c>await using</c> or DisposeAsync; the .NET host already does this.</remarks>
    /// <param name="services">The service collection to which the manager is added.</param>
    /// <param name="options">The options used when the manager's methods are not given their own, or null for the
    /// defaults.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddPluginManager(this IServiceCollection services, PluginLoadOptions? options = null)
    {
        services.TryAddSingleton(sp => new PluginManager(sp, options));
        services.TryAddSingleton<IPluginManager>(sp => sp.GetRequiredService<PluginManager>());
        return services;
    }

    /// <summary>
    /// Registers a <see cref="PluginManagerHotReload"/> that supplies its plugins with this container's services.
    /// </summary>
    /// <remarks>Use this in place of <see cref="AddPluginManager"/> to rebuild and reload plugins while the application
    /// runs. If both are added, <see cref="IPluginManager"/> is the first one. The container must be disposed
    /// asynchronously, as for <see cref="AddPluginManager"/>.</remarks>
    /// <param name="services">The service collection to which the manager is added.</param>
    /// <param name="options">Supplies the shared contracts, or null for none. Hot reloaded plugins are always unloadable,
    /// whatever this says.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddPluginManagerHotReload(this IServiceCollection services, PluginLoadOptions? options = null)
    {
        services.TryAddSingleton(sp => new PluginManagerHotReload(
            sp,
            sp.GetService<ILogger<PluginManagerHotReload>>() ?? NullLogger<PluginManagerHotReload>.Instance,
            options));
        services.TryAddSingleton<IPluginManager>(sp => sp.GetRequiredService<PluginManagerHotReload>());
        return services;
    }

    private static void Register(IServiceCollection services, string pluginPath, SharedAssemblies shared, PluginRegistrationOptions? options)
    {
        PluginAssembly assembly = PluginAssembly.Open(pluginPath, isUnloadable: false, shared);

        if (assembly.PluginTypes.Count == 0 || IsRegistered(services, assembly.Name))
            return;

        options ??= new PluginRegistrationOptions();
        foreach (Type type in assembly.PluginTypes)
        {
            // Lets the application ask for its own contract, such as IEnumerable<IExporter>.
            List<Type> contracts = [.. options.SharedContracts.Distinct().Where(c => c != typeof(IPlugin) && c.IsAssignableFrom(type))];

            // The container keeps a separate object for each service type, so a plugin with several needs a shared one.
            bool isShared = contracts.Count > 0 && options.Lifetime != ServiceLifetime.Transient;
            var registration = new PluginRegistration(assembly.Name, type, isShared);
            if (isShared)
                services.Add(ServiceDescriptor.DescribeKeyed(typeof(SharedPlugin), registration, registration.CreateShared, options.Lifetime));

            foreach (Type serviceType in contracts.Prepend(typeof(IPlugin)))
                services.Add(ServiceDescriptor.Describe(serviceType, registration.Get, options.Lifetime));
        }
    }

    private static bool IsRegistered(IServiceCollection services, string assemblyName) =>
        services.Any(d => d.ServiceType == typeof(IPlugin)
            && !d.IsKeyedService
            && d.ImplementationFactory?.Target is PluginRegistration registration
            && string.Equals(registration.AssemblyName, assemblyName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Supplies a registered plugin, and lets later calls recognize plugins that are already registered.</summary>
    private sealed class PluginRegistration(string assemblyName, Type pluginType, bool isShared)
    {
        internal string AssemblyName { get; } = assemblyName;

        internal object Get(IServiceProvider services) => isShared
            ? services.GetRequiredKeyedService<SharedPlugin>(this).Plugin
            : PluginActivator.Create(pluginType, services);

        internal object CreateShared(IServiceProvider services, object? key) =>
            new SharedPlugin(PluginActivator.Create(pluginType, services));
    }

    /// <summary>Holds the one plugin returned for several service types. Not disposable, so it adds no extra disposal.</summary>
    private sealed record SharedPlugin(IPlugin Plugin);
}
