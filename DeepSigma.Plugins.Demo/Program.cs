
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
//    .AddPluginManagerHotReload()
//    .BuildServiceProvider();

//string pluginsRoot = Path.Combine(AppContext.BaseDirectory, "plugins");
//var manager = services.GetRequiredService<PluginManagerHotReload>();

//// Loads the plugins, then adds, reloads and removes them as the folder changes. This is called after each change.
//await using PluginFolderWatcher watcher = await manager.WatchAsync(pluginsRoot, "*Plugin.dll", async change =>
//{
//    foreach (string removed in change.RemovedPaths)
//        Console.WriteLine($"Removed {Path.GetFileName(removed)}");

//    foreach (PluginLoadFailure failure in change.Failures)
//        Console.WriteLine($"Could not load {Path.GetFileName(failure.Path)}: {failure.Exception.Message}");

//    await manager.ExecuteAllAsync();
//});

//Console.WriteLine("PluginManager running. Press Enter to exit.");
//Console.ReadLine();


Console.WriteLine("Press Enter to exit.");
Console.ReadLine();