using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Loading;
using Microsoft.Extensions.Logging;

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
    private readonly ActivePluginGroups _groups = new();
    private readonly SemaphoreSlim _reloadLock = new(1, 1);
    private readonly SharedAssemblies _shared;
    private PluginCopies? _copies;
    private bool _isAnyStillReferenced;
    private volatile bool _disposed;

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
    public IReadOnlyList<IPlugin> ActivePlugins => _groups.Plugins;

    /// <summary>
    /// Loads all plugin assemblies found beneath the specified plugins root path.
    /// </summary>
    /// <remarks>If the folder has several versions of an assembly, the newest is loaded and the others are reported as
    /// duplicates. An assembly that is already active from the same path is reloaded, but one from a different path is
    /// never replaced, even by a newer version. A failure does not stop the others. If the folder does not exist, a warning is logged and nothing is loaded.</remarks>
    /// <param name="pluginsRootPath">The root directory containing plugin assemblies.</param>
    /// <param name="searchPattern">The search pattern used to identify plugin assembly files. Example: "*Plugin.dll"</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <returns>What was loaded, skipped and failed.</returns>
    public Task<PluginLoadResult> LoadAllAsync(string pluginsRootPath, string searchPattern, CancellationToken ct = default) =>
        new PluginBatch(path => ReloadCoreAsync(path, ct), () => _disposed, _logger).LoadFolderAsync(pluginsRootPath, searchPattern, ct);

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
    public Task<bool> ReloadPluginAsync(string pluginPath, CancellationToken ct = default) =>
        Task.Run(() => ReloadCoreAsync(pluginPath, ct), ct); // copying and loading block, so keep them off the caller's thread

    private async Task<bool> ReloadCoreAsync(string pluginPath, CancellationToken ct)
    {
        string fullPath = Path.GetFullPath(pluginPath);

        await _reloadLock.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            LoadedPluginGroup? oldGroup = _groups.FindByPath(fullPath);

            if (!File.Exists(fullPath))
            {
                if (oldGroup is not null)
                {
                    _groups.Remove(oldGroup);
                    await UnloadAsync(oldGroup);
                }

                return false;
            }

            LoadedPluginGroup? newGroup = await LoadGroupAsync(fullPath, oldGroup);
            if (newGroup is null)
            {
                _logger.LogWarning("Skipped {Path}; another version of the assembly is active from a different path.", fullPath);
                return false;
            }

            _logger.LogInformation("Loaded {Count} plugin(s) from {File}", newGroup.Plugins.Count, Path.GetFileName(fullPath));
            if (oldGroup is null)
            {
                _groups.TryAdd(newGroup);
            }
            else
            {
                _groups.Replace(oldGroup, newGroup);
                await UnloadAsync(oldGroup);
            }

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
    /// <param name="oldGroup">The version that is active from the same path, if there is one.</param>
    /// <returns>The loaded plugin group, or null if the assembly is already active from a different path.</returns>
    private async Task<LoadedPluginGroup?> LoadGroupAsync(string fullPath, LoadedPluginGroup? oldGroup)
    {
        _copies ??= new PluginCopies();
        string copiedPath = _copies.Copy(fullPath);
        try
        {
            PluginAssembly assembly = PluginAssembly.Open(fullPath, isUnloadable: true, _shared, copiedPath);

            LoadedPluginGroup? active = _groups.FindByName(assembly.Name);
            if (assembly.PluginTypes.Count > 0 && active is not null && active != oldGroup)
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

    /// <summary>
    /// Disposes and unloads a plugin group that is no longer active, and deletes its copy.
    /// </summary>
    /// <remarks>If the plugins remain in memory, their copy is kept, as they may still need it.</remarks>
    private async Task UnloadAsync(LoadedPluginGroup group)
    {
        PluginUnloadResult result = await PluginUnloader.UnloadAsync(group, _logger);
        if (result.Status == PluginUnloadStatus.Unloaded)
            PluginCopies.Delete(group.CopiedPath!);
        else
            _isAnyStillReferenced = true;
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

            foreach (LoadedPluginGroup group in _groups.Snapshot())
            {
                _groups.Remove(group);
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