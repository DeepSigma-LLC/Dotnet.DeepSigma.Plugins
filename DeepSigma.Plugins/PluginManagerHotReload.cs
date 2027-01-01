using DeepSigma.Plugins.Abstraction;
using DeepSigma.Plugins.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace DeepSigma.Plugins;

public sealed class PluginManagerHotReload : IPluginManager, IDisposable
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<PluginManagerHotReload> _logger;
    private readonly ConcurrentDictionary<string, LoadedPluginGroup> _loadedGroups = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _reloadLock = new();

    public PluginManagerHotReload(IServiceProvider serviceProvider, ILogger<PluginManagerHotReload> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public IReadOnlyList<IPlugin> ActivePlugins => _loadedGroups.Values.SelectMany(g => g.Plugins).ToList();

    /// <summary>
    /// Loads all plugin assemblies found beneath the specified plugins root path.
    /// </summary>
    /// <remarks>No action is taken if the specified directory does not exist.</remarks>
    /// <param name="pluginsRootPath">The root directory containing plugin assemblies.</param>
    public void LoadAll(string pluginsRootPath, string searchPattern)
    {
        if (!Directory.Exists(pluginsRootPath))
            return;

        string[] pluginPaths = Directory.GetFiles(pluginsRootPath, searchPattern, SearchOption.AllDirectories);
        foreach (string path in pluginPaths)
        {
            ReloadPlugin(path);
        }
    }

    /// <summary>
    /// Reloads the plugin assembly at the specified path.
    /// </summary>
    /// <remarks>Unloads an existing version, waits for it to unload, and loads the assembly again if the file
    /// exists.</remarks>
    /// <param name="pluginPath">The path of the plugin assembly to reload.</param>
    public void ReloadPlugin(string pluginPath)
    {
        string fullPath = Path.GetFullPath(pluginPath);

        lock (_reloadLock)
        {
            // 1. Unload the previous version if it already exists
            WeakReference? oldContextRef = UnloadInternal(fullPath);
            if (oldContextRef is not null)
            {
                WaitForUnload(oldContextRef, fullPath);
            }

            // 2. Load the new assembly and instantiate all IPlugin types
            if (File.Exists(fullPath))
            {
                LoadedPluginGroup group = LoadGroup(fullPath);
                _loadedGroups[fullPath] = group;
                _logger.LogInformation("Loaded {Count} plugin(s) from {File}", group.Plugins.Count, Path.GetFileName(fullPath));
            }
        }
    }

    /// <summary>
    /// Loads a plugin assembly and creates a plugin group.
    /// </summary>
    /// <remarks>Discovers concrete types that implement <see cref="IPlugin"/> and creates instances using the
    /// configured service provider.</remarks>
    /// <param name="fullPath">The full path of the assembly to load.</param>
    /// <returns>The loaded plugin group containing the assembly load context and discovered plugins.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private LoadedPluginGroup LoadGroup(string fullPath)
    {
        var loadContext = new PluginLoadContext(fullPath, isUnloadable: true);
        Assembly assembly = loadContext.LoadFromAssemblyPath(fullPath);

        var plugins = assembly.GetTypes()
            .Where(t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract)
            .Select(t => (IPlugin)ActivatorUtilities.CreateInstance(_serviceProvider, t))
            .ToList();

        return new LoadedPluginGroup(plugins[0].GetType().FullName!, fullPath, plugins, null, loadContext);
    }

    /// <summary>
    /// Unloads the plugin group loaded from the specified full path.
    /// </summary>
    /// <remarks>Plugins that implement IDisposable are disposed before the load context is
    /// unloaded.</remarks>
    /// <param name="fullPath">The full path that identifies the loaded plugin group.</param>
    /// <returns>A weak reference that tracks the unloaded load context, or null if no plugin group is loaded from the specified
    /// path.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference?> UnloadInternalAsync(string fullPath)
    {
        if (!_loadedGroups.TryRemove(fullPath, out var group))
            return null;

        var weakRef = group.TrackUnload(); // must come before DisposeAsync clears the context
        await group.DisposeAsync();
        return weakRef;
    }



    /// <summary>
    /// Waits for a weakly referenced plugin context to become unreachable.
    /// </summary>
    /// <remarks>Performs garbage collection and waits for pending finalizers for up to ten attempts. Logs a
    /// warning when the reference remains alive.</remarks>
    /// <param name="weakRef">The weak reference to the plugin context.</param>
    /// <param name="path">The plugin file path used in unload diagnostics.</param>
    private void WaitForUnload(WeakReference weakRef, string path)
    {
        for (int i = 0; weakRef.IsAlive && i < 10; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        if (weakRef.IsAlive)
        {
            _logger.LogWarning("Plugin context for {File} is still alive; check for lingering static references.", Path.GetFileName(path));
        }
    }

    /// <summary>
    ///Unloads all loaded plugin groups.
    /// </summary>
    public void Dispose()
    {
        lock (_reloadLock)
        {
            foreach (string path in _loadedGroups.Keys.ToList())
            {
                WeakReference? weakRef = UnloadInternal(path);
                if (weakRef is not null)
                {
                    WaitForUnload(weakRef, path);
                }
            }
        }
    }
}