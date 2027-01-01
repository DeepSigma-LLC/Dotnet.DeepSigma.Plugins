using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Loading;
using DeepSigma.Plugins.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;

namespace DeepSigma.Plugins;

/// <summary>
/// Loads plugins and keeps track of the active ones. Works with or without dependency injection.
/// </summary>
/// <param name="serviceProvider">Supplies constructor arguments for plugins, and logging. Without it, plugins need a
/// parameterless constructor.</param>
/// <remarks>Plugins stay loaded until the manager is disposed, unless they are loaded with
/// <see cref="PluginLoadOptions.IsUnloadable"/>, which allows <see cref="UnloadAsync"/>.</remarks>
public sealed class PluginManager(IServiceProvider? serviceProvider = null) : IPluginManager, IAsyncDisposable
{
    private readonly IServiceProvider? _serviceProvider = serviceProvider;
    private readonly ILogger<PluginManager>? _logger = serviceProvider?.GetService<ILogger<PluginManager>>();
    private readonly ConcurrentDictionary<string, LoadedPluginGroup> _plugins = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _disposed;

    /// <inheritdoc/>
    /// <remarks>The returned list is a snapshot of the active plugins.</remarks>
    public IReadOnlyList<IPlugin> ActivePlugins => _plugins.Values.SelectMany(x => x.Plugins).ToList();

    /// <summary>
    /// Loads every plugin assembly found beneath a folder.
    /// </summary>
    /// <remarks>If the folder has several versions of an assembly, the newest is loaded and the others are reported as
    /// duplicates. An assembly that is already active is never replaced, even by a newer version. A failure does not stop
    /// the others. If the folder does not exist, a warning is logged and nothing is loaded.</remarks>
    /// <param name="pluginsRootPath">The root folder containing plugin assemblies.</param>
    /// <param name="searchPattern">The search pattern used to identify plugin assembly files. Example: "*Plugin.dll"</param>
    /// <param name="options">Options for the loaded plugins, or null for the defaults.</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <returns>What was loaded, skipped and failed.</returns>
    public Task<PluginLoadResult> LoadAllAsync(string pluginsRootPath, string searchPattern, PluginLoadOptions? options = null, CancellationToken ct = default)
    {
        if (!Directory.Exists(pluginsRootPath))
            _logger?.LogWarning("Plugin folder {Folder} does not exist; no plugins were loaded from it.", pluginsRootPath);

        return LoadAllAsync(PluginAssembly.FindPaths(pluginsRootPath, searchPattern), options, ct);
    }

    /// <summary>
    /// Loads the plugin assemblies at the specified paths.
    /// </summary>
    /// <remarks>Assemblies load in the order given, and the first copy of a duplicate wins. A failure does not stop the
    /// others.</remarks>
    /// <param name="paths">The absolute or relative paths of the plugin assemblies.</param>
    /// <param name="options">Options for the loaded plugins, or null for the defaults.</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <returns>What was loaded, skipped and failed.</returns>
    public Task<PluginLoadResult> LoadAllAsync(IEnumerable<string> paths, PluginLoadOptions? options = null, CancellationToken ct = default)
    {
        // Opening assemblies and running plugin constructors is blocking work, so keep it off the caller's thread.
        return Task.Run(async () =>
        {
            SharedAssemblies shared = SharedAssemblies.For(options?.SharedContracts);
            List<string> loaded = [];
            List<string> duplicates = [];
            List<PluginLoadFailure> failures = [];

            foreach (string path in paths)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    bool added = await LoadCoreAsync(path, options, shared, ct);
                    (added ? loaded : duplicates).Add(Path.GetFullPath(path));
                }
                catch (Exception ex) when (!_disposed && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
                {
                    _logger?.LogError(ex, "Failed to load plugin {Path}", path);
                    failures.Add(new PluginLoadFailure(path, ex));
                }
            }

            return new PluginLoadResult(loaded, duplicates, failures);
        }, ct);
    }

    /// <summary>
    /// Loads a single plugin assembly.
    /// </summary>
    /// <remarks>Unlike LoadAllAsync, this throws if the assembly cannot be loaded or contains no plugins.</remarks>
    /// <param name="pluginPath">The absolute or relative path of the plugin assembly.</param>
    /// <param name="options">Options for the loaded plugins, or null for the defaults.</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <returns>True if the plugins were loaded; false if any version of the assembly is already active.</returns>
    public Task<bool> LoadAsync(string pluginPath, PluginLoadOptions? options = null, CancellationToken ct = default) =>
        Task.Run(() => LoadCoreAsync(pluginPath, options, SharedAssemblies.For(options?.SharedContracts), ct), ct);

    /// <summary>
    /// Disposes the plugins loaded from an assembly and unloads it, if it was loaded as unloadable.
    /// </summary>
    /// <remarks>.NET can only release the plugins once nothing references them, so the application must let go of any it
    /// is holding. This waits briefly and reports whether they really left memory.</remarks>
    /// <param name="pluginPath">The absolute or relative path the plugin assembly was loaded from.</param>
    /// <returns>What happened to the assembly.</returns>
    public async Task<PluginUnloadResult> UnloadAsync(string pluginPath)
    {
        string fullPath = Path.GetFullPath(pluginPath);
        LoadedPluginGroup? group = _plugins.Values.FirstOrDefault(
            g => string.Equals(g.AssemblyPath, fullPath, StringComparison.OrdinalIgnoreCase));

        if (group is null)
            return new PluginUnloadResult(PluginUnloadStatus.NotFound, []);

        if (!group.IsUnloadable)
            return new PluginUnloadResult(PluginUnloadStatus.NotUnloadable, []);

        if (!_plugins.TryRemove(KeyValuePair.Create(group.Name, group)))
            return new PluginUnloadResult(PluginUnloadStatus.NotFound, []); // another call is already unloading it

        (WeakReference context, IReadOnlyList<string> errors) = await PluginUnloader.DisposeAsync(group, _logger);
        if (await PluginUnloader.WaitForUnloadAsync(context))
            return new PluginUnloadResult(PluginUnloadStatus.Unloaded, errors);

        _logger?.LogWarning("Plugins from {Path} are still in memory; something still references them.", fullPath);
        return new PluginUnloadResult(PluginUnloadStatus.StillReferenced, errors);
    }

    /// <summary>
    /// Disposes every plugin, and unloads those loaded as unloadable. Errors are logged and do not stop the others.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        _disposed = true; // set first, so a load in progress cleans up after itself

        foreach (string name in _plugins.Keys)
        {
            if (_plugins.TryRemove(name, out LoadedPluginGroup? group))
                await PluginUnloader.DisposeAsync(group, _logger);
        }
    }

    private async Task<bool> LoadCoreAsync(string path, PluginLoadOptions? options, SharedAssemblies shared, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        PluginAssembly assembly = PluginAssembly.Open(path, options?.IsUnloadable ?? false, shared);

        // Checked before creating instances, so a duplicate's constructors never run.
        if (assembly.PluginTypes.Count > 0 && _plugins.ContainsKey(assembly.Name))
        {
            assembly.Unload();
            return false;
        }

        LoadedPluginGroup group = await PluginActivator.CreateGroupAsync(assembly, _serviceProvider, ct);
        if (_plugins.TryAdd(group.Name, group))
        {
            if (!_disposed)
                return true;

            // The manager was disposed during this load, and may have missed the new group.
            if (_plugins.TryRemove(KeyValuePair.Create(group.Name, group)))
                await PluginUnloader.DisposeAsync(group, _logger);

            throw new ObjectDisposedException(nameof(PluginManager));
        }

        await group.DisposeAsync(); // another call loaded the same plugins first
        return false;
    }
}
