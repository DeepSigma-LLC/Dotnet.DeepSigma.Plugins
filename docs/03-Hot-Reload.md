[← DeepSigma.Plugins](../README.md) | [Previous: Unloading plugins](02-Unloading-Plugins.md)

# Hot reload

**Hot reload** updates plugins while the application runs, without restarting it. It is useful when developing plugins, and for applications where plugins are added and removed by copying files. Windows locks a DLL while it is loaded, so `PluginManagerHotReload` runs each plugin from a temporary copy and leaves the original free to be rebuilt or deleted.

## Watching a folder

`WatchAsync` loads the plugins in a folder, then keeps them matched to what is in it:

```csharp
using DeepSigma.Plugins;

string folder = Path.Combine(AppContext.BaseDirectory, "plugins");

await using var manager = new PluginManagerHotReload();
await using var watcher = await manager.WatchAsync(folder, "*Plugin.dll", change =>
{
    foreach (string path in change.LoadedPaths)
        Console.WriteLine($"Loaded {Path.GetFileName(path)}");

    foreach (string path in change.RemovedPaths)
        Console.WriteLine($"Removed {Path.GetFileName(path)}");

    foreach (PluginLoadFailure failure in change.Failures)
        Console.WriteLine($"Could not load {failure.Path}: {failure.Exception.Message}");
});

Console.WriteLine("Watching. Press Enter to stop.");
Console.ReadLine();

// Loaded HelloPlugin.dll
// Watching. Press Enter to stop.
```

| When you | The application |
| --- | --- |
| Add a plugin's folder | Loads the plugin |
| Rebuild a plugin, or change any file in its folder | Reloads it |
| Delete a plugin's DLL or folder, or move it away | Removes it |
| Add a newer version in another folder | Switches to it, and back to the older one if the newer is deleted |
| Add a version that cannot be loaded | Reports the failure, and keeps the version that works |

To see it work, run `dotnet run --project samples/DeepSigma.Plugins.Demo -- watch` from the repository folder, and follow what it suggests. The code is in [WatchDemo.cs](../samples/DeepSigma.Plugins.Demo/WatchDemo.cs).

Changes are picked up about half a second after the last file is written, so that a build or a copy counts as one change. Give each plugin its own folder inside the watched one: a DLL placed directly in the watched folder is reloaded when anything in there changes.

The newest version takes over only in a watched folder. Everywhere else, [an active plugin is never replaced](../README.md#which-dlls-are-loaded) by one from another path.

### Plugins can disappear while you use them

A watched plugin can be replaced or removed at any moment, including while it is running. It is then disposed, even if it has not finished.

- **In the application**, call `GetPlugins<T>()` each time you need a plugin. If you keep one, you go on using an old copy that has been disposed, and it cannot leave memory.
- **In a plugin** that does long work, expect to be disposed partway through, and stop cleanly.

## Reloading when you choose

To decide for yourself when to reload, leave out the watcher and call `ReloadPluginAsync`. This example also uses dependency injection, which works with `WatchAsync` too:

```csharp
using DeepSigma.Plugins;
using Microsoft.Extensions.DependencyInjection;

string folder = Path.Combine(AppContext.BaseDirectory, "plugins");
string path = Path.Combine(folder, "HelloPlugin", "HelloPlugin.dll");

await using var provider = new ServiceCollection()
    .AddLogging()
    .AddPluginManagerHotReload()
    .BuildServiceProvider();

var manager = provider.GetRequiredService<PluginManagerHotReload>();
await manager.LoadAllAsync(folder, "*Plugin.dll");

// ... rebuild the plugin, then:
await manager.ReloadPluginAsync(path);
```

If the plugin's file no longer exists, `ReloadPluginAsync` removes the plugin. To use your own contracts, pass `new PluginLoadOptions { SharedContracts = [typeof(IExporter)] }` to `AddPluginManagerHotReload`, or to the constructor as `new PluginManagerHotReload(options: ...)`.

## Using hot reload only in development

Copying and reloading are useful while you build plugins, but a released application rarely needs them. Both managers implement `IPluginManager`, so only the startup code has to know which one is used:

```csharp
using DeepSigma.Plugins;
using Microsoft.Extensions.DependencyInjection;
using MyApp.Contracts;

string folder = Path.Combine(AppContext.BaseDirectory, "plugins");
bool isDevelopment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") == "Development";
var options = new PluginLoadOptions { SharedContracts = [typeof(IExporter)] };

var services = new ServiceCollection();
services.AddLogging();
if (isDevelopment)
    services.AddPluginManagerHotReload(options);
else
    services.AddPluginManager(options);

await using var provider = services.BuildServiceProvider();

// The rest of the application does not need to know which manager this is.
var manager = provider.GetRequiredService<IPluginManager>();
await manager.LoadAllAsync(folder, "*Plugin.dll");
Console.WriteLine(manager.GetPlugins<IExporter>().Count);

// 1
```

## What happens during a reload

The new version is loaded before the old one is removed. If it cannot be loaded, the old version stays active, and the failure is thrown by `ReloadPluginAsync` or reported by the watcher. This has some consequences:

- **Both versions exist for a moment.** A plugin that takes something exclusive in its constructor, such as a network port, will fail to reload because the old version still has it. Take it when the plugin runs instead.
- **Files written next to the plugin's DLL are lost**, because they go into the temporary copy.
- **The old version must be able to unload.** If something still refers to it, it stays in memory after each reload, and a warning is logged. See [why unloading can fail](02-Unloading-Plugins.md#why-unloading-can-fail). The [limits with dependency injection](02-Unloading-Plugins.md#limits-with-dependency-injection) apply here too.
