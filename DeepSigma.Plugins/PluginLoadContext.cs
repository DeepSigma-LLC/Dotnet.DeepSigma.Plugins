using DeepSigma.Plugins.Abstraction;
using System.Reflection;
using System.Runtime.Loader;

namespace DeepSigma.Plugins;

/// <summary>
/// Custom plugin load context used to resolve package dependencies at runtime.
/// This is necessary because the plugin assembly may have dependencies that are not available in the default load context.
/// This custom implementation uses the AssemblyDependencyResolver to locate and load the plugin's dependencies from the plugin's directory.
/// </summary>
public sealed class PluginLoadContext(string pluginPath, bool isUnloadable = false) : AssemblyLoadContext(isCollectible: isUnloadable)
{
    /// <summary>
    /// Resolves the dependencies required by the plugin assembly. It enables the plugin to load its own dependencies from its own directory, rather than relying on the default load context.
    /// </summary>
    private readonly AssemblyDependencyResolver _resolver = new(pluginPath);

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // Share the plugin contract assembly with the host so plugin interface types match.
        if (assemblyName.Name == typeof(IPlugin).Assembly.GetName().Name)
            return null;

        string? assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        return assemblyPath != null ? LoadFromAssemblyPath(assemblyPath) : null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        // Resolves native C/C++ libraries if a NuGet package uses them
        string? libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return libraryPath != null ? LoadUnmanagedDllFromPath(libraryPath) : IntPtr.Zero;
    }
}
