using DeepSigma.Plugins.Abstraction;
using DeepSigma.Plugins.Loading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
    /// <remarks>Assemblies are registered in path order, and the first copy of a duplicate wins. If the plugins root
    /// directory does not exist, the service collection is returned unchanged. An assembly that cannot be loaded
    /// throws.</remarks>
    /// <param name="services">The service collection to which plugins are added.</param>
    /// <param name="pluginsRootPath">The root directory containing plugin assemblies.</param>
    /// <param name="searchPattern">The search pattern used to identify plugin assembly files. Example: "*Plugin.dll"</param>
    /// <param name="sharedContracts">The application's own interfaces or base classes that plugins implement. See
    /// <see cref="Model.PluginLoadOptions.SharedContracts"/>.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddPlugins(this IServiceCollection services, string pluginsRootPath, string searchPattern, params Type[] sharedContracts)
    {
        SharedAssemblies shared = SharedAssemblies.For(sharedContracts);
        foreach (string pluginPath in PluginAssembly.FindPaths(pluginsRootPath, searchPattern))
            Register(services, pluginPath, shared);

        return services;
    }

    /// <summary>
    /// Registers the plugin implementations in an assembly, if the file exists.
    /// </summary>
    /// <param name="services">The service collection to which plugins are added.</param>
    /// <param name="pluginPath">The absolute or relative path of the plugin assembly.</param>
    /// <param name="sharedContracts">The application's own interfaces or base classes that plugins implement. See
    /// <see cref="Model.PluginLoadOptions.SharedContracts"/>.</param>
    /// <returns>The service collection, unchanged if the file does not exist.</returns>
    public static IServiceCollection AddPlugin(this IServiceCollection services, string pluginPath, params Type[] sharedContracts)
    {
        if (File.Exists(pluginPath))
            Register(services, pluginPath, SharedAssemblies.For(sharedContracts));

        return services;
    }

    /// <summary>
    /// Registers the plugin implementations in an assembly that must exist.
    /// </summary>
    /// <param name="services">The service collection to which plugins are added.</param>
    /// <param name="pluginPath">The absolute or relative path of the plugin assembly.</param>
    /// <param name="sharedContracts">The application's own interfaces or base classes that plugins implement. See
    /// <see cref="Model.PluginLoadOptions.SharedContracts"/>.</param>
    /// <returns>The service collection.</returns>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public static IServiceCollection AddPluginRequired(this IServiceCollection services, string pluginPath, params Type[] sharedContracts)
    {
        if (!File.Exists(pluginPath)) throw new FileNotFoundException($"Plugin assembly not found at path: {pluginPath}");
        return services.AddPlugin(pluginPath, sharedContracts);
    }

    /// <summary>
    /// Registers a <see cref="PluginManager"/> that supplies its plugins with this container's services.
    /// </summary>
    /// <remarks>Use this to load plugins while the application runs, or to unload them. Nothing is loaded until the
    /// application calls the manager. The manager disposes its plugins asynchronously, so the container must be disposed
    /// with <c>await using</c> or DisposeAsync; the .NET host already does this.</remarks>
    /// <param name="services">The service collection to which the manager is added.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddPluginManager(this IServiceCollection services)
    {
        services.TryAddSingleton(sp => new PluginManager(sp));
        services.TryAddSingleton<IPluginManager>(sp => sp.GetRequiredService<PluginManager>());
        return services;
    }

    private static void Register(IServiceCollection services, string pluginPath, SharedAssemblies shared)
    {
        PluginAssembly assembly = PluginAssembly.Open(pluginPath, isUnloadable: false, shared);

        if (assembly.PluginTypes.Count == 0 || IsRegistered(services, assembly.Name))
            return;

        foreach (Type type in assembly.PluginTypes)
            services.AddTransient(typeof(IPlugin), new PluginRegistration(assembly.Name, type).Create);
    }

    private static bool IsRegistered(IServiceCollection services, string assemblyName) =>
        services.Any(d => d.ServiceType == typeof(IPlugin)
            && !d.IsKeyedService
            && d.ImplementationFactory?.Target is PluginRegistration registration
            && string.Equals(registration.AssemblyName, assemblyName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Creates a registered plugin, and lets later calls recognize plugins that are already registered.</summary>
    private sealed class PluginRegistration(string assemblyName, Type pluginType)
    {
        internal string AssemblyName { get; } = assemblyName;

        internal object Create(IServiceProvider services) => PluginActivator.Create(pluginType, services);
    }
}
