using DeepSigma.Plugins.Abstraction;
using System.Reflection;

namespace DeepSigma.Plugins.Loading;

/// <summary>
/// A plugin assembly opened in its own load context, with the plugin types found inside it.
/// </summary>
/// <remarks>This is the only place that finds and opens plugin assemblies. It never creates plugin instances;
/// see <see cref="PluginActivator"/>.</remarks>
internal sealed class PluginAssembly
{
    private PluginAssembly(string path, PluginLoadContext loadContext, IReadOnlyList<Type> pluginTypes)
    {
        Path = path;
        LoadContext = loadContext;
        PluginTypes = pluginTypes;
    }

    /// <summary>The full path of the assembly.</summary>
    internal string Path { get; }

    internal PluginLoadContext LoadContext { get; }

    /// <summary>The concrete plugin types in the assembly. Empty if it contains none.</summary>
    internal IReadOnlyList<Type> PluginTypes { get; }

    /// <summary>
    /// Identifies the plugins in this assembly. Two assemblies with the same name are duplicates, wherever they are on disk.
    /// </summary>
    internal string Name => PluginTypes.Count > 0
        ? PluginTypes[0].FullName!
        : throw new InvalidOperationException($"No IPlugin implementations found in '{Path}'.");

    /// <summary>
    /// Finds plugin assemblies beneath a folder, in a stable order. Returns nothing if the folder does not exist.
    /// </summary>
    internal static IReadOnlyList<string> FindPaths(string pluginsRootPath, string searchPattern)
    {
        if (!Directory.Exists(pluginsRootPath))
            return [];

        return [.. Directory.GetFiles(pluginsRootPath, searchPattern, SearchOption.AllDirectories)
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Opens the assembly at an absolute or relative path and finds its plugin types.
    /// </summary>
    internal static PluginAssembly Open(string path, bool isUnloadable, SharedAssemblies shared)
    {
        string fullPath = System.IO.Path.GetFullPath(path); // LoadFromAssemblyPath requires an absolute path
        var loadContext = new PluginLoadContext(fullPath, isUnloadable, shared);

        try
        {
            Assembly assembly = loadContext.LoadFromAssemblyPath(fullPath);
            return new PluginAssembly(fullPath, loadContext, [.. assembly.GetTypes().Where(IsPluginType)]);
        }
        catch
        {
            Unload(loadContext);
            throw;
        }
    }

    /// <summary>Unloads the assembly if it was opened as unloadable; otherwise does nothing.</summary>
    internal void Unload() => Unload(LoadContext);

    private static void Unload(PluginLoadContext loadContext)
    {
        if (loadContext.IsCollectible)
            loadContext.Unload();
    }

    private static bool IsPluginType(Type type) =>
        typeof(IPlugin).IsAssignableFrom(type)
        && type is { IsAbstract: false, IsInterface: false, ContainsGenericParameters: false };
}
