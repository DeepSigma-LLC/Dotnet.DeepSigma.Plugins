using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Loading;
using DeepSigma.Plugins.Model;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace DeepSigma.Plugins;

public sealed class PluginManagerHotReload : IPluginManager, IAsyncDisposable
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<PluginManagerHotReload> _logger;
    private readonly ConcurrentDictionary<string, LoadedPluginGroup> _loadedGroups = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _reloadLock = new(1, 1);
    private readonly SharedAssemblies _shared;
    private bool _disposed;

    /// <param name="serviceProvider">Supplies constructor arguments for plugins.</param>
    /// <param name="logger">Receives load and unload messages.</param>
    /// <param name="options">Supplies the shared contracts. Hot reloaded plugins are always unloadable, whatever this says.</param>
    public PluginManagerHotReload(IServiceProvider serviceProvider, ILogger<PluginManagerHotReload> logger, PluginLoadOptions? options = null)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        _shared = SharedAssemblies.For(options?.SharedContracts);
    }

    /// <inheritdoc/>
    public IReadOnlyList<IPlugin> ActivePlugins => _loadedGroups.Values.SelectMany(g => g.Plugins).ToList();

    /// <summary>
    /// Loads all plugin assemblies found beneath the specified plugins root path.
    /// </summary>
    /// <remarks>If the folder has several versions of an assembly, the newest is loaded and the others are reported as
    /// duplicates. An assembly that is already active is never replaced, even by a newer version. A failure does not stop
    /// the others. If the folder does not exist, a warning is logged and nothing is loaded.</remarks>
    /// <param name="pluginsRootPath">The root directory containing plugin assemblies.</param>
    /// <param name="searchPattern">The search pattern used to identify plugin assembly files. Example: "*Plugin.dll"</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <returns>What was loaded, skipped and failed.</returns>
    public async Task<PluginLoadResult> LoadAllAsync(string pluginsRootPath, string searchPattern, CancellationToken ct = default)
    {
        if (!Directory.Exists(pluginsRootPath))
            _logger.LogWarning("Plugin folder {Folder} does not exist; no plugins were loaded from it.", pluginsRootPath);

        List<string> loaded = [];
        List<string> duplicates = [];
        List<PluginLoadFailure> failures = [];

        foreach (string path in PluginAssembly.FindPaths(pluginsRootPath, searchPattern))
        {
            try
            {
                bool added = await ReloadPluginAsync(path, ct);
                (added ? loaded : duplicates).Add(Path.GetFullPath(path));
            }
            catch (Exception ex) when (!_disposed && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
            {
                _logger.LogError(ex, "Failed to load plugin {Path}", path);
                failures.Add(new PluginLoadFailure(path, ex));
            }
        }

        return new PluginLoadResult(loaded, duplicates, failures);
    }

    /// <summary>
    /// Reloads the plugin assembly at the specified path.
    /// </summary>
    /// <remarks>Unloads an existing version, waits for it to unload, and loads the assembly again if the file
    /// exists.</remarks>
    /// <param name="pluginPath">The path of the plugin assembly to reload.</param>
    /// <param name="ct">A token that cancels waiting for another reload to finish. A reload that has started runs to completion.</param>
    /// <returns>True if the plugins were loaded; false if the file no longer exists or the same plugins are loaded from another path.</returns>
    public async Task<bool> ReloadPluginAsync(string pluginPath, CancellationToken ct = default)
    {
        string fullPath = Path.GetFullPath(pluginPath);

        await _reloadLock.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            // 1. Unload the previous version if it already exists
            await UnloadInternalAsync(fullPath);

            // 2. Load the new assembly and instantiate all IPlugin types
            if (!File.Exists(fullPath))
                return false;

            LoadedPluginGroup? group = await LoadGroupAsync(fullPath);
            if (group is null)
            {
                _logger.LogWarning("Skipped {Path}; the same plugins are already loaded from another path.", fullPath);
                return false;
            }

            _loadedGroups[fullPath] = group;
            _logger.LogInformation("Loaded {Count} plugin(s) from {File}", group.Plugins.Count, Path.GetFileName(fullPath));
            return true;
        }
        finally
        {
            _reloadLock.Release();
        }
    }

    /// <summary>
    /// Opens a plugin assembly and creates its plugins, unless the same plugins are loaded from another path.
    /// </summary>
    /// <param name="fullPath">The full path of the assembly to load.</param>
    /// <returns>The loaded plugin group, or null if it is a duplicate.</returns>
    private async Task<LoadedPluginGroup?> LoadGroupAsync(string fullPath)
    {
        PluginAssembly assembly = PluginAssembly.Open(fullPath, isUnloadable: true, _shared);

        if (assembly.PluginTypes.Count > 0
            && _loadedGroups.Values.Any(g => string.Equals(g.Name, assembly.Name, StringComparison.OrdinalIgnoreCase)))
        {
            assembly.Unload();
            return null;
        }

        return await PluginActivator.CreateGroupAsync(assembly, _serviceProvider);
    }

    /// <summary>
    /// Disposes and unloads the plugin group loaded from the specified full path, if there is one.
    /// </summary>
    /// <remarks>Logs a warning if the plugins remain in memory.</remarks>
    private async Task UnloadInternalAsync(string fullPath)
    {
        if (!_loadedGroups.TryRemove(fullPath, out LoadedPluginGroup? group))
            return;

        (WeakReference context, _) = await PluginUnloader.DisposeAsync(group, _logger);
        if (!await PluginUnloader.WaitForUnloadAsync(context))
            _logger.LogWarning("Plugins from {Path} are still in memory; something still references them.", fullPath);
    }

    /// <summary>
    /// Unloads all loaded plugin groups.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _reloadLock.WaitAsync();
        try
        {
            if (_disposed) return;
            _disposed = true;

            foreach (string path in _loadedGroups.Keys.ToList())
                await UnloadInternalAsync(path);
        }
        finally
        {
            _reloadLock.Release();
        }
    }
}