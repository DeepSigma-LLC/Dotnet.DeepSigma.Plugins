
using DeepSigma.Plugins;
using DeepSigma.Plugins.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

Console.WriteLine("Starting app...");

///////////////////////////////////
/// Standard plugin loading example
//////////////////////////////////

PluginManager pluginManager = new(); // ServiceProvider is optional, but allows for dependency injection in plugins
string path = Path.Combine(AppContext.BaseDirectory, "plugins");
await pluginManager.LoadAllAsync(path, "*Plugin.dll");
foreach (var plugin in pluginManager.GetPlugins<IExecutablePlugin>().Where(p => p.Name.Contains("Plugin")))
{
    await plugin.ExecuteAsync();
}

///////////////////////////////////
/// Standard plugin loading example with dependency injection using extension method AddPlugins
///////////////////////////////////

//string pluginsDirectory = Path.Combine(AppContext.BaseDirectory, "plugins");
//IServiceProvider services = new ServiceCollection()
//    .AddLogging(builder => builder.AddConsole())
//    .AddPlugins(pluginsDirectory, "*Plugin.dll")
//    .BuildServiceProvider();

//IReadOnlyList<IExecutablePlugin> plugins = services.GetPlugins<IExecutablePlugin>();
//if (plugins.Count == 0)
//{
//    throw new InvalidOperationException($"No plugins were found in '{pluginsDirectory}'.");
//}

//foreach (IExecutablePlugin plugin in plugins)
//{
//    await plugin.ExecuteAsync();
//}

//////////////////////////////
/// Hot reload example (uncomment to use)
//////////////////////////////

//await using ServiceProvider services = new ServiceCollection()
//    .AddLogging(builder => builder.AddConsole())
//    .AddSingleton<PluginManagerHotReload>()
//    .BuildServiceProvider();

//string pluginsRoot = Path.Combine(AppContext.BaseDirectory, "plugins");
//var manager = services.GetRequiredService<PluginManagerHotReload>();

//// 1. Initial load of all plugins
//await manager.LoadAllAsync(pluginsRoot, "*Plugin.dll");

//// ExecuteAllAsync does not leave a variable holding a plugin, which would keep the old version in memory after a reload.
//await manager.ExecuteAllAsync();

//// 2. Watch all subfolders for individual plugin rebuilds
//using var watcher = new FileSystemWatcher(pluginsRoot, "*Plugin.dll")
//{
//    IncludeSubdirectories = true,
//    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
//    EnableRaisingEvents = true
//};

//// One build raises several events for a file, so reload only once they stop.
//Dictionary<string, CancellationTokenSource> pending = [];
//watcher.Changed += async (_, e) =>
//{
//    if (pending.TryGetValue(e.FullPath, out CancellationTokenSource? earlier))
//        earlier.Cancel();

//    CancellationTokenSource current = pending[e.FullPath] = new();
//    try
//    {
//        await Task.Delay(500, current.Token);
//        await manager.ReloadPluginAsync(e.FullPath);
//        await manager.ExecuteAllAsync();
//    }
//    catch (OperationCanceledException)
//    {
//        // A newer event replaced this one.
//    }
//    catch (Exception ex)
//    {
//        Console.WriteLine($"Reload failed, so the previous version is still active: {ex.Message}");
//    }
//};

//Console.WriteLine("PluginManager running. Press Enter to exit.");
//Console.ReadLine();


Console.WriteLine("Press Enter to exit.");
Console.ReadLine();