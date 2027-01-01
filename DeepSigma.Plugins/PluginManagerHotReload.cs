using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Loading;
using DeepSigma.Plugins.Model;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace DeepSigma.Plugins;

/// <summary>
/// Loads plugins that can be rebuilt and reloaded while the application is running.
/// </summary>
/// <remarks>Plugins run from a temporary copy of their folder, so the original files are never locked. A plugin that
/// writes files next to its own assembly writes them to the copy, which is deleted when the plugin is unloaded.</remarks>
public sealed class PluginManagerHotReload : IPluginManager, IAsyncDisposable
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<PluginManagerHotReload> _logger;
    private readonly ConcurrentDictionary<string, LoadedPluginGroup> _loadedGroups = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _reloadLock = new(1, 1);
    private readonly SharedAssemblies _shared;
    private PluginCopies? _copies;
    private bool _isAnyStillReferenced;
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
    /// <remarks>The new version is loaded before the old one is disposed, so both exist briefly. If the new version cannot
    /// be loaded, this throws and the old one stays active. If the file no longer exists, the old version is
    /// unloaded.</remarks>
    /// <param name="pluginPath">The path of the plugin assembly to reload.</param>
    /// <param name="ct">A token that cancels waiting for another reload to finish. A reload that has started runs to completion.</param>
    /// <returns>True if the plugins were loaded; false if the file no longer exists or another version of the assembly is
    /// active from a different path.</returns>
    public async Task<bool> ReloadPluginAsync(string pluginPath, CancellationToken ct = default)
    {
        string fullPath = Path.GetFullPath(pluginPath);

        await _reloadLock.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            _loadedGroups.TryGetValue(fullPath, out LoadedPluginGroup? oldGroup);

            if (!File.Exists(fullPath))
            {
                _loadedGroups.TryRemove(fullPath, out _);
                await UnloadAsync(oldGroup);
                return false;
            }

            LoadedPluginGroup? newGroup = await LoadGroupAsync(fullPath);
            if (newGroup is null)
            {
                _logger.LogWarning("Skipped {Path}; another version of the assembly is active from a different path.", fullPath);
                return false;
            }

            _loadedGroups[fullPath] = newGroup;
            _logger.LogInformation("Loaded {Count} plugin(s) from {File}", newGroup.Plugins.Count, Path.GetFileName(fullPath));
            await UnloadAsync(oldGroup);
            return true;
        }
        finally
        {
            _reloadLock.Release();
        }
    }

    /// <summary>
    /// Copies a plugin assembly, opens the copy and creates its plugins.
    /// </summary>
    /// <param name="fullPath">The full path of the original assembly.</param>
    /// <returns>The loaded plugin group, or null if the assembly is already active from a different path.</returns>
    private async Task<LoadedPluginGroup?> LoadGroupAsync(string fullPath)
    {
        _copies ??= new PluginCopies();
        string copiedPath = _copies.Copy(fullPath);
        try
        {
            PluginAssembly assembly = PluginAssembly.Open(fullPath, isUnloadable: true, _shared, copiedPath);

            if (assembly.PluginTypes.Count > 0 && IsActiveFromAnotherPath(assembly))
            {
                assembly.Unload();
                PluginCopies.Delete(copiedPath);
                return null;
            }

            LoadedPluginGroup group = await PluginActivator.CreateGroupAsync(assembly, _serviceProvider);
            group.CopiedPath = copiedPath;
            return group;
        }
        catch
        {
            PluginCopies.Delete(copiedPath);
            throw;
        }
    }

    private bool IsActiveFromAnotherPath(PluginAssembly assembly) => _loadedGroups.Values.Any(
        g => string.Equals(g.Name, assembly.Name, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(g.AssemblyPath, assembly.Path, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Disposes and unloads a plugin group that is no longer active, and deletes its copy.
    /// </summary>
    /// <remarks>Logs a warning if the plugins remain in memory. Their copy is then kept, as they may still need it.</remarks>
    private async Task UnloadAsync(LoadedPluginGroup? group)
    {
        if (group is null)
            return;

        (WeakReference context, _) = await PluginUnloader.DisposeAsync(group, _logger);
        if (await PluginUnloader.WaitForUnloadAsync(context))
        {
            PluginCopies.Delete(group.CopiedPath!);
            return;
        }

        _isAnyStillReferenced = true;
        _logger.LogWarning("Plugins from {Path} are still in memory; something still references them.", group.AssemblyPath);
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
            {
                _loadedGroups.TryRemove(path, out LoadedPluginGroup? group);
                await UnloadAsync(group);
            }

            if (_isAnyStillReferenced)
                _copies?.Abandon();
            else
                _copies?.Dispose();
        }
        finally
        {
            _reloadLock.Release();
        }
    }
}