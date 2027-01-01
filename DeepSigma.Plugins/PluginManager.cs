using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Loading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DeepSigma.Plugins;

/// <summary>
/// Loads plugins and keeps track of the active ones. Works with or without dependency injection.
/// </summary>
/// <param name="serviceProvider">Supplies constructor arguments for plugins, and logging. Without it, plugins need a
/// parameterless constructor.</param>
/// <param name="options">The options used when a method is not given its own, or null for the defaults.</param>
/// <remarks>Plugins stay loaded until the manager is disposed, unless they are loaded with
/// <see cref="PluginLoadOptions.IsUnloadable"/>, which allows <see cref="UnloadAsync"/>.</remarks>
public sealed class PluginManager(IServiceProvider? serviceProvider = null, PluginLoadOptions? options = null) : IPluginManager, IAsyncDisposable
{
    private readonly IServiceProvider? _serviceProvider = serviceProvider;
    private readonly PluginLoadOptions _defaultOptions = options ?? new PluginLoadOptions();
    private readonly ILogger<PluginManager>? _logger = serviceProvider?.GetService<ILogger<PluginManager>>();
    private readonly ActivePluginGroups _groups = new();
    private volatile bool _disposed;

    /// <inheritdoc/>
    public IReadOnlyList<IPlugin> ActivePlugins => _groups.Plugins;

    /// <summary>
    /// Loads every plugin assembly found beneath a folder.
    /// </summary>
    /// <remarks>If the folder has several versions of an assembly, the newest is loaded and the others are reported as
    /// duplicates. An assembly that is already active is never replaced, even by a newer version. A failure does not stop
    /// the others. If the folder does not exist, a warning is logged and nothing is loaded.</remarks>
    /// <param name="pluginsRootPath">The root folder containing plugin assemblies.</param>
    /// <param name="searchPattern">The search pattern used to identify plugin assembly files. Example: "*Plugin.dll"</param>
    /// <param name="options">Options for the loaded plugins, or null for the manager's own.</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <returns>What was loaded, skipped and failed.</returns>
    public Task<PluginLoadResult> LoadAllAsync(string pluginsRootPath, string searchPattern, PluginLoadOptions? options = null, CancellationToken ct = default) =>
        CreateBatch(options, ct).LoadFolderAsync(pluginsRootPath, searchPattern, ct);

    /// <summary>
    /// Loads the plugin assemblies at the specified paths.
    /// </summary>
    /// <remarks>Assemblies load in the order given, and the first copy of a duplicate wins. A failure does not stop the
    /// others.</remarks>
    /// <param name="paths">The absolute or relative paths of the plugin assemblies.</param>
    /// <param name="options">Options for the loaded plugins, or null for the manager's own.</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <returns>What was loaded, skipped and failed.</returns>
    public Task<PluginLoadResult> LoadAllAsync(IEnumerable<string> paths, PluginLoadOptions? options = null, CancellationToken ct = default) =>
        CreateBatch(options, ct).LoadPathsAsync(paths, ct);

    /// <inheritdoc/>
    Task<PluginLoadResult> IPluginManager.LoadAllAsync(string pluginsRootPath, string searchPattern, CancellationToken ct) =>
        LoadAllAsync(pluginsRootPath, searchPattern, options: null, ct);

    /// <summary>
    /// Loads a single plugin assembly.
    /// </summary>
    /// <remarks>Unlike LoadAllAsync, this throws if the assembly cannot be loaded or contains no plugins.</remarks>
    /// <param name="pluginPath">The absolute or relative path of the plugin assembly.</param>
    /// <param name="options">Options for the loaded plugins, or null for the manager's own.</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <returns>True if the plugins were loaded; false if any version of the assembly is already active.</returns>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public Task<bool> LoadAsync(string pluginPath, PluginLoadOptions? options = null, CancellationToken ct = default)
    {
        options ??= _defaultOptions;
        return Task.Run(() => LoadCoreAsync(pluginPath, options.IsUnloadable, SharedAssemblies.For(options.SharedContracts), ct), ct);
    }

    /// <summary>
    /// Disposes the plugins loaded from an assembly and unloads it, if it was loaded as unloadable.
    /// </summary>
    /// <remarks>.NET can only release the plugins once nothing references them, so the application must let go of any it
    /// is holding. This waits briefly and reports whether they really left memory.</remarks>
    /// <param name="pluginPath">The absolute or relative path the plugin assembly was loaded from.</param>
    /// <returns>What happened to the assembly.</returns>
    public async Task<PluginUnloadResult> UnloadAsync(string pluginPath)
    {
        LoadedPluginGroup? group = _groups.FindByPath(Path.GetFullPath(pluginPath));

        if (group is null)
            return new PluginUnloadResult(PluginUnloadStatus.NotFound, []);

        if (!group.IsUnloadable)
            return new PluginUnloadResult(PluginUnloadStatus.NotUnloadable, []);

        if (!_groups.Remove(group))
            return new PluginUnloadResult(PluginUnloadStatus.NotFound, []); // another call is already unloading it

        return await PluginUnloader.UnloadAsync(group, _logger);
    }

    /// <summary>
    /// Disposes every plugin, and unloads those loaded as unloadable. Errors are logged and do not stop the others.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        _disposed = true; // set first, so a load in progress cleans up after itself

        foreach (LoadedPluginGroup group in _groups.Snapshot())
        {
            if (_groups.Remove(group))
                await PluginUnloader.DisposeAsync(group, _logger);
        }
    }

    private PluginBatch CreateBatch(PluginLoadOptions? options, CancellationToken ct)
    {
        options ??= _defaultOptions;
        SharedAssemblies shared = SharedAssemblies.For(options.SharedContracts);
        return new PluginBatch(path => LoadCoreAsync(path, options.IsUnloadable, shared, ct), () => _disposed, _logger);
    }

    private async Task<bool> LoadCoreAsync(string path, bool isUnloadable, SharedAssemblies shared, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        PluginAssembly assembly = PluginAssembly.Open(path, isUnloadable, shared);

        // Checked before creating instances, so a duplicate's constructors never run.
        if (assembly.PluginTypes.Count > 0 && _groups.FindByName(assembly.Name) is not null)
        {
            assembly.Unload();
            return false;
        }

        LoadedPluginGroup group = await PluginActivator.CreateGroupAsync(assembly, _serviceProvider, ct);
        bool isAdded = _groups.TryAdd(group);
        if (isAdded && !_disposed)
            return true;

        // Either another call loaded the same plugins first, or the manager was disposed during this load. In the second
        // case, DisposeAsync may or may not have seen the new group.
        if (!isAdded || _groups.Remove(group))
            await PluginUnloader.DisposeAsync(group, _logger);

        ObjectDisposedException.ThrowIf(_disposed, this);
        return false;
    }
}
