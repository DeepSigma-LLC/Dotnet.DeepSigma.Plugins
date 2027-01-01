using DeepSigma.Plugins.Abstractions;
using System.Reflection;

namespace DeepSigma.Plugins.Loading;

/// <summary>
/// A plugin assembly opened in its own load context, with the plugin types found inside it.
/// </summary>
/// <remarks>This is the only place that finds and opens plugin assemblies. It never creates plugin instances;
/// see <see cref="PluginActivator"/>.</remarks>
internal sealed class PluginAssembly
{
    private PluginAssembly(string name, string path, PluginLoadContext loadContext, IReadOnlyList<Type> pluginTypes)
    {
        Name = name;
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
    /// The assembly's own name, which a renamed or copied file keeps. Two assemblies with the same name are treated as
    /// versions of the same plugins, so only one of them can be active.
    /// </summary>
    internal string Name { get; }

    /// <summary>
    /// Finds plugin assemblies beneath a folder. Returns nothing if the folder does not exist.
    /// </summary>
    /// <remarks>Assemblies are in path order, except that versions of the same assembly are together with the newest
    /// first. Loading them in this order and skipping duplicates therefore keeps the newest.</remarks>
    internal static IReadOnlyList<string> FindPaths(string pluginsRootPath, string searchPattern)
    {
        if (!Directory.Exists(pluginsRootPath))
            return [];

        return [.. Directory.GetFiles(pluginsRootPath, searchPattern, SearchOption.AllDirectories)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(path => (Path: path, Identity: ReadIdentity(path)))
            .GroupBy(file => file.Identity?.Name ?? file.Path, StringComparer.OrdinalIgnoreCase)
            .SelectMany(versions => versions.OrderByDescending(file => file.Identity?.Version))
            .Select(file => file.Path)];
    }

    /// <summary>Reads an assembly's name and version without loading it, or null if the file is not a readable assembly.</summary>
    private static AssemblyName? ReadIdentity(string path)
    {
        try
        {
            return AssemblyName.GetAssemblyName(path);
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException)
        {
            return null; // opening it will fail too, and report why
        }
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
            return new PluginAssembly(assembly.GetName().Name!, fullPath, loadContext, [.. assembly.GetTypes().Where(IsPluginType)]);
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
