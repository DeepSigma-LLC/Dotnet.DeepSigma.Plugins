
using DeepSigma.Plugins;
using DeepSigma.Plugins.Abstraction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

Console.WriteLine("Starting app...");

///////////////////////////////////
/// Standard plugin loading example
//////////////////////////////////

PluginManager pluginManager = new(); // ServiceProvider is optional, but allows for dependency injection in plugins
string path = Path.Combine(AppContext.BaseDirectory, "plugins");
await pluginManager.LoadAllAsync(path, "*Plugin.dll");
foreach (var plugin in pluginManager.ActivePlugins.Where(p => p.Name.Contains("Plugin")))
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

//IPlugin[] plugins = [.. PluginAccess.GetAllPlugins(services)];
//if (plugins.Length == 0)
//{
//    throw new InvalidOperationException($"No plugins were found in '{pluginsDirectory}'.");
//}

//foreach (IPlugin plugin in plugins)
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

//foreach (IPlugin plugin in manager.ActivePlugins)
//{
//    await plugin.ExecuteAsync();
//}

//// 2. Watch all subfolders for individual plugin rebuilds
//using var watcher = new FileSystemWatcher(pluginsRoot, "*Plugin.dll")
//{
//    IncludeSubdirectories = true,
//    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
//    EnableRaisingEvents = true
//};

//watcher.Changed += async (_, e) =>
//{
//    await Task.Delay(500); // Wait for build output to finish writing
//    await manager.ReloadPluginAsync(e.FullPath);

//    foreach (IPlugin plugin in manager.ActivePlugins)
//    {
//        await plugin.ExecuteAsync();
//    }
//};

//Console.WriteLine("PluginManager running. Press Enter to exit.");
//Console.ReadLine();


Console.WriteLine("Press Enter to exit.");
Console.ReadLine();