using DeepSigma.Plugins.Loading;
using System.Reflection;
using System.Runtime.Loader;

namespace DeepSigma.Plugins;

/// <summary>
/// Custom plugin load context used to resolve package dependencies at runtime.
/// This is necessary because the plugin assembly may have dependencies that are not available in the default load context.
/// This custom implementation uses the AssemblyDependencyResolver to locate and load the plugin's dependencies from the plugin's directory.
/// </summary>
public sealed class PluginLoadContext : AssemblyLoadContext
{
    /// <summary>
    /// Resolves the dependencies required by the plugin assembly. It enables the plugin to load its own dependencies from its own directory, rather than relying on the default load context.
    /// </summary>
    private readonly AssemblyDependencyResolver _resolver;
    private readonly SharedAssemblies _shared;

    public PluginLoadContext(string pluginPath, bool isUnloadable = false) : this(pluginPath, isUnloadable, SharedAssemblies.Default)
    {
    }

    internal PluginLoadContext(string pluginPath, bool isUnloadable, SharedAssemblies shared) : base(isCollectible: isUnloadable)
    {
        _resolver = new AssemblyDependencyResolver(pluginPath);
        _shared = shared;
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // Use the host's copy of the contract assemblies, so that plugin interface types match.
        if (_shared.Find(assemblyName) is { } sharedAssembly)
            return sharedAssembly;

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
