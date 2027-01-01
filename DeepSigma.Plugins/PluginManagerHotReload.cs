using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Loading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DeepSigma.Plugins;

/// <summary>
/// Loads plugins that can be rebuilt and reloaded while the application is running. Works with or without dependency
/// injection.
/// </summary>
/// <remarks>Plugins run from a temporary copy of their folder, so the original files are never locked. A plugin that
/// writes files next to its own assembly writes them to the copy, which is deleted when the plugin is unloaded.</remarks>
public sealed class PluginManagerHotReload : IPluginManager, IAsyncDisposable
{
    private readonly IServiceProvider? _serviceProvider;
    private readonly ILogger<PluginManagerHotReload>? _logger;
    private readonly ActivePluginGroups _groups = new();
    private readonly SemaphoreSlim _reloadLock = new(1, 1);
    private readonly SharedAssemblies _shared;
    private readonly List<PluginFolderWatcher> _watchers = [];
    private PluginCopies? _copies;
    private bool _isAnyStillReferenced;
    private volatile bool _disposed;

    /// <param name="serviceProvider">Supplies constructor arguments for plugins, and logging. Without it, plugins need a
    /// parameterless constructor.</param>
    /// <param name="options">Supplies the shared contracts. Hot reloaded plugins are always unloadable, whatever this says.</param>
    public PluginManagerHotReload(IServiceProvider? serviceProvider = null, PluginLoadOptions? options = null)
    {
        _serviceProvider = serviceProvider;
        _logger = serviceProvider?.GetService<ILogger<PluginManagerHotReload>>();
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
        new PluginBatch(path => ReloadAsync(path, canReplace: null, ct), () => _disposed, _logger).LoadFolderAsync(pluginsRootPath, searchPattern, ct);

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
        Task.Run(() => ReloadAsync(pluginPath, canReplace: null, ct), ct); // copying and loading block, so keep them off the caller's thread

    /// <summary>
    /// Loads the plugins in a folder, then keeps them up to date as files are added, changed and deleted.
    /// </summary>
    /// <remarks>
    /// <para>If the folder has several versions of an assembly, the newest that can be loaded is active. Unlike with
    /// <see cref="LoadAllAsync"/>, a newer version takes over from an active one, and if it is deleted, the older one comes
    /// back. Plugins loaded from outside the folder are not affected.</para>
    /// <para>Plugins can be replaced or removed at any time, even while they are running. Get them from the manager each
    /// time they are needed, and do not keep them.</para>
    /// </remarks>
    /// <param name="pluginsRootPath">The folder to watch. Each plugin should have its own folder inside it.</param>
    /// <param name="searchPattern">The search pattern used to identify plugin assembly files. Example: "*Plugin.dll"</param>
    /// <param name="onChange">Called after plugins are loaded or removed or fail to load, including for the first load. It
    /// is called from a background thread, one change at a time.</param>
    /// <param name="ct">A token that cancels the first load. To stop watching, dispose the result.</param>
    /// <returns>The watcher, once the plugins that are already in the folder are loaded. It stops when it or the manager is
    /// disposed.</returns>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public async Task<PluginFolderWatcher> WatchAsync(string pluginsRootPath, string searchPattern, Action<PluginFolderChange>? onChange = null, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        string folder = Path.GetFullPath(pluginsRootPath);
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException($"Plugin folder not found at path: {folder}");

        var watcher = new PluginFolderWatcher(this, folder, searchPattern, onChange, _logger);
        lock (_watchers)
            _watchers.Add(watcher);

        try
        {
            await watcher.StartAsync(ct);
            return watcher;
        }
        catch
        {
            await watcher.DisposeAsync();
            throw;
        }
    }

    internal bool IsDisposed => _disposed;

    internal bool IsActive(string fullPath) => _groups.FindByPath(fullPath) is not null;

    /// <param name="pluginPath">The path of the plugin assembly to load or reload.</param>
    /// <param name="canReplace">Decides whether another version, active from the given path, may be replaced. Null means
    /// never.</param>
    /// <param name="ct">A token that cancels waiting for another reload to finish.</param>
    internal async Task<bool> ReloadAsync(string pluginPath, Func<string, bool>? canReplace, CancellationToken ct)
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

            LoadedPluginGroup? newGroup = await LoadGroupAsync(fullPath, oldGroup, canReplace);
            if (newGroup is null)
            {
                _logger?.LogWarning("Skipped {Path}; another version of the assembly is active from a different path.", fullPath);
                return false;
            }

            _logger?.LogInformation("Loaded {Count} plugin(s) from {File}", newGroup.Plugins.Count, Path.GetFileName(fullPath));
            // Usually one group at most, but a file can change into another version of an assembly active from elsewhere.
            List<LoadedPluginGroup> replaced = [.. new[] { oldGroup, _groups.FindByName(newGroup.Name) }.OfType<LoadedPluginGroup>().Distinct()];
            _groups.Replace(replaced, newGroup);
            foreach (LoadedPluginGroup group in replaced)
                await UnloadAsync(group);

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
    /// <param name="canReplace">Decides whether another version, active from the given path, may be replaced.</param>
    /// <returns>The loaded plugin group, or null if another version is active and may not be replaced.</returns>
    private async Task<LoadedPluginGroup?> LoadGroupAsync(string fullPath, LoadedPluginGroup? oldGroup, Func<string, bool>? canReplace)
    {
        _copies ??= new PluginCopies();
        string copiedPath = _copies.Copy(fullPath);
        try
        {
            PluginAssembly assembly = PluginAssembly.Open(fullPath, isUnloadable: true, _shared, copiedPath);

            LoadedPluginGroup? active = _groups.FindByName(assembly.Name);
            if (assembly.PluginTypes.Count > 0 && active is not null && active != oldGroup && canReplace?.Invoke(active.AssemblyPath) != true)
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
    /// Stops watching folders and unloads all loaded plugin groups.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        PluginFolderWatcher[] watchers;
        lock (_watchers)
            watchers = [.. _watchers];
        foreach (PluginFolderWatcher watcher in watchers)
            await watcher.DisposeAsync();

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