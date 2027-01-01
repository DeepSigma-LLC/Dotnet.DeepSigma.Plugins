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
    internal static IReadOnlyList<string> FindPaths(string pluginsRootPath, string searchPattern) =>
        [.. FindVersions(pluginsRootPath, searchPattern).SelectMany(versions => versions)];

    /// <summary>
    /// Finds plugin assemblies beneath a folder, grouped into versions of the same assembly with the newest first.
    /// </summary>
    /// <param name="pluginsRootPath">The folder to search.</param>
    /// <param name="searchPattern">The search pattern used to identify plugin assembly files.</param>
    /// <param name="getFallbackIdentity">Identifies a file that cannot be read, if possible.</param>
    internal static IReadOnlyList<IReadOnlyList<string>> FindVersions(string pluginsRootPath, string searchPattern, Func<string, AssemblyName?>? getFallbackIdentity = null)
    {
        if (!Directory.Exists(pluginsRootPath))
            return [];

        return [.. Directory.GetFiles(pluginsRootPath, searchPattern, SearchOption.AllDirectories)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(path => (Path: path, Identity: ReadIdentity(path) ?? getFallbackIdentity?.Invoke(path)))
            .GroupBy(file => file.Identity?.Name ?? file.Path, StringComparer.OrdinalIgnoreCase)
            .Select(versions => versions.OrderByDescending(file => file.Identity?.Version).Select(file => file.Path).ToList())];
    }

    /// <summary>Reads an assembly's name and version without loading it, or null if the file is not a readable assembly.</summary>
    internal static AssemblyName? ReadIdentity(string path)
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
    /// <param name="path">The path that identifies the assembly.</param>
    /// <param name="isUnloadable">Whether the assembly can be unloaded.</param>
    /// <param name="shared">The assemblies to take from the host.</param>
    /// <param name="copiedPath">A copy of the assembly to load in its place, or null to load the original.</param>
    internal static PluginAssembly Open(string path, bool isUnloadable, SharedAssemblies shared, string? copiedPath = null)
    {
        string fullPath = System.IO.Path.GetFullPath(path); // LoadFromAssemblyPath requires an absolute path
        string loadPath = copiedPath ?? fullPath;
        if (!File.Exists(loadPath))
            throw new FileNotFoundException($"Plugin assembly not found at path: {loadPath}", loadPath);

        var loadContext = new PluginLoadContext(loadPath, isUnloadable, shared);

        try
        {
            Assembly assembly = loadContext.LoadFromAssemblyPath(loadPath);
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
