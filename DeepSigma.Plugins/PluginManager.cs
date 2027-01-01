using DeepSigma.Plugins.Abstraction;
using DeepSigma.Plugins.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Reflection;

namespace DeepSigma.Plugins;

/// <summary>
// Manages loading and registering plugins. Used to load 
/// </summary>
/// <remarks>Plugin instances can be created with dependencies resolved from an optional service
/// provider.</remarks>
public sealed class PluginManager(IServiceProvider? serviceProvider = null) : IPluginManager
{
    private readonly IServiceProvider? _serviceProvider = serviceProvider;
    private readonly ILogger<PluginManager>? _logger = serviceProvider?.GetService<ILogger<PluginManager>>();
    private readonly ConcurrentDictionary<string, LoadedPluginGroup> _plugins = new(StringComparer.OrdinalIgnoreCase);

    ///Gets the currently active plugins.
    /// <remarks>The returned list is a snapshot of the active plugins.</remarks>
    public IReadOnlyList<IPlugin> ActivePlugins => _plugins.Values.SelectMany(x => x.Plugins).ToList();

    /// <summary>
    /// Loads plugins from the specified paths.
    /// </summary>
    /// <remarks>Loading failures are logged and do not stop other plugins from loading. Duplicate plugin
    /// names are discarded.</remarks>
    /// <param name="paths">The paths of the plugins to load.</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <param name="isUnloadable">Indicates whether the loaded plugins can be unloaded.</param>
    /// <returns>A task that represents the asynchronous loading operation.</returns>
    public async Task LoadAllAsync(string pluginsRootPath, string searchPattern, bool isUnloadable = false, CancellationToken ct = default)
    {
        List<string> pluginPaths = Directory.GetFiles(pluginsRootPath, searchPattern, SearchOption.AllDirectories).ToList();
        await LoadAllAsync(pluginPaths, isUnloadable, ct);
    }

    /// <summary>
    /// Loads plugins from the specified paths.
    /// </summary>
    /// <remarks>Loading failures are logged and do not stop other plugins from loading. Duplicate plugin
    /// names are discarded.</remarks>
    /// <param name="paths">The paths of the plugins to load.</param>
    /// <param name="ct">A token that cancels the loading operation.</param>
    /// <param name="isUnloadable">Indicates whether the loaded plugins can be unloaded.</param>
    /// <returns>A task that represents the asynchronous loading operation.</returns>
    public async Task LoadAllAsync(IEnumerable<string> paths, bool isUnloadable = false, CancellationToken ct = default)
    {
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Environment.ProcessorCount,
            CancellationToken = ct
        };

        await Parallel.ForEachAsync(paths, options, async (path, token) =>
        {
            try
            {
                LoadedPluginGroup? loaded = await LoadAsync(path, isUnloadable, token);
                if (loaded is not null && !_plugins.TryAdd(loaded.Name, loaded))
                    await loaded.DisposeAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.LogError(ex, "Failed to load plugin {Path}", path);
            }
        });
    }


    /// <summary>
    /// Loads and creates a plugin instance from an assembly.
    /// </summary>
    /// <param name="path">The absolute or relative path to the plugin assembly.</param>
    /// <param name="ct">A token that can cancel the load operation.</param>
    /// <returns>A task that completes with the loaded plugin and its associated resources.</returns>
    private async Task<LoadedPluginGroup> LoadAsync(string path, bool isUnloadable, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var fullPath = Path.GetFullPath(path); // LoadFromAssemblyPath requires an absolute path
        var context = new PluginLoadContext(fullPath, isUnloadable);
        var plugins = new List<IPlugin>();
        IServiceScope? scope = null;

        try
        {
            var assembly = context.LoadFromAssemblyPath(fullPath);

            var types = assembly.GetTypes()
                .Where(t => typeof(IPlugin).IsAssignableFrom(t)
                            && t is { IsAbstract: false, IsInterface: false })
                .ToList();

            if (types.Count == 0)
                throw new InvalidOperationException($"No IPlugin implementations found in '{fullPath}'.");

            // All plugins in this DLL share one scope, which lives until the group is unloaded.
            scope = _serviceProvider?.CreateAsyncScope();

            foreach (var type in types)
            {
                ct.ThrowIfCancellationRequested();
                IPlugin? plugin = CreatePluginInstance(type, scope?.ServiceProvider);
                if (plugin is null) continue;
                    plugins.Add(plugin);
            }

            return new LoadedPluginGroup(types[0].FullName!, fullPath, plugins, scope, context);
        }
        catch
        {
            try
            {
                foreach (var plugin in plugins)
                    await LoadedPluginGroup.DisposeObjectAsync(plugin);

                await LoadedPluginGroup.DisposeObjectAsync(scope);
            }
            finally
            {
                if (context.IsCollectible)
                    context.Unload();
            }

            throw;
        }
    }

    /// <summary>
    /// Registers a single plugin from the specified absolute path.
    /// </summary>
    /// <param name="pluginPath">The path to the plugin assembly.</param>
    /// <param name="isUnloadable">Indicates whether the plugin can be unloaded.</param>
    public void Load(string pluginPath, bool isUnloadable = false)
    {
        PluginLoadContext loadContext = new(pluginPath, isUnloadable); // Using a custom load context to resolve dependencies
        Assembly pluginAssembly = loadContext.LoadFromAssemblyPath(pluginPath);

        foreach (Type type in pluginAssembly.GetTypes())
        {
            if (typeof(IPlugin).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract)
            {
                var plugin = CreatePluginInstance(type, _serviceProvider);
                _plugins.TryAdd(type.FullName!, new LoadedPluginGroup(type.FullName!, pluginAssembly.GetName().Name!, [plugin!], null, loadContext));
            }
        }
    }

    private static IPlugin? CreatePluginInstance(Type type, IServiceProvider? services = null)
    {
        if (services == null)
        {
            if (Activator.CreateInstance(type) is IPlugin plugin)
            {
                return plugin;
            }
        }
        else
        {
            if (ActivatorUtilities.CreateInstance(services, type) is IPlugin plugin)
            {
                return plugin;
            }
        }
        return default;
    }
}
