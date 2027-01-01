using DeepSigma.Plugins.Abstraction;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace DeepSigma.Plugins;

public static class PluginServiceCollectionExtensions
{
    /// <summary>
    ///Discovers and registers plugin implementations from assemblies in a directory.
    /// </summary>
    /// <remarks>If the plugins root directory does not exist, the service collection is returned
    /// unchanged.</remarks>
    /// <param name="services">The service collection to which plugins are added.</param>
    /// <param name="pluginsRootPath">The root directory containing plugin assemblies.</param>
    /// <param name="searchPattern">The search pattern used to identify plugin assembly files. Example: "*Plugin.dll"</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddPlugins(this IServiceCollection services, string pluginsRootPath, string searchPattern)
    {
        if (!Directory.Exists(pluginsRootPath))
            return services;

        // Find every plugin .dll inside its subfolder
        string[] pluginPaths = Directory.GetFiles(pluginsRootPath, searchPattern, SearchOption.AllDirectories);

        foreach (string pluginPath in pluginPaths)
        {
            var loadContext = new PluginLoadContext(pluginPath);
            Assembly assembly = loadContext.LoadFromAssemblyPath(pluginPath);

            // Discover all IPlugin implementations inside this assembly
            IEnumerable<Type> pluginTypes = assembly.GetTypes()
                .Where(t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);

            foreach (Type type in pluginTypes)
            {
                // Register each plugin type as an IPlugin service with constructor DI support
                services.AddTransient(typeof(IPlugin), sp =>
                    ActivatorUtilities.CreateInstance(sp, type));
            }
        }

        return services;
    }

    public static IServiceCollection AddPlugin(this IServiceCollection services, string pluginPath)
    {
        if (!File.Exists(pluginPath))
            return services;
        
        var loadContext = new PluginLoadContext(pluginPath);
        Assembly assembly = loadContext.LoadFromAssemblyPath(pluginPath);

        // Discover all IPlugin implementations inside this assembly
        IEnumerable<Type> pluginTypes = assembly.GetTypes()
            .Where(t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);

        foreach (Type type in pluginTypes)
        {
            // Register each plugin type as an IPlugin service with constructor DI support
            services.AddTransient(typeof(IPlugin), sp => ActivatorUtilities.CreateInstance(sp, type));
        }

        return services;
    }

    public static IServiceCollection AddPluginRequired(this IServiceCollection services, string pluginPath)
    {
        if (!File.Exists(pluginPath)) throw new FileNotFoundException($"Plugin assembly not found at path: {pluginPath}");
        return services.AddPlugin(pluginPath);
    }
}