using DeepSigma.Plugins.Abstractions;

namespace DeepSigma.Plugins;

/// <summary>
/// Loads plugins and keeps track of the active ones.
/// </summary>
/// <remarks>Code that only needs this does not have to know whether the application uses <see cref="PluginManager"/> or
/// <see cref="PluginManagerHotReload"/>.</remarks>
public interface IPluginManager
{
    /// <summary>
    /// Gets a snapshot of the currently active plugins, in the order they were loaded.
    /// </summary>
    IReadOnlyList<IPlugin> ActivePlugins { get; }

    /// <summary>
    /// Loads every plugin assembly found beneath a folder, using the options the manager was created with.
    /// </summary>
    /// <remarks>If the folder has several versions of an assembly, the newest is loaded and the others are reported as
    /// duplicates. A failure does not stop the others. If the folder does not exist, a warning is logged and nothing is
    /// loaded.</remarks>
    /// <param name="pluginsRootPath">The root folder containing plugin assemblies.</param>
    /// <param name="searchPattern">The search pattern used to identify plugin assembly files. Example: "*Plugin.dll"</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <returns>What was loaded, skipped and failed.</returns>
    Task<PluginLoadResult> LoadAllAsync(string pluginsRootPath, string searchPattern, CancellationToken ct = default);
}
