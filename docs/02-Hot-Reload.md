[← DeepSigma.Plugins](../README.md) | [Previous: Unloading plugins](01-Unloading-Plugins.md)

# Hot reload

**Hot reload** replaces a plugin with a newly built version while the application runs, which is useful when developing plugins. Windows locks a DLL while it is loaded, so `PluginManagerHotReload` runs each plugin from a temporary copy and leaves the original free to be rebuilt:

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

Your application decides when to reload. The [demo](../DeepSigma.Plugins.Demo/Program.cs) has an example that watches the folder and reloads after each build. To use your own contracts, list them here too: `AddPluginManagerHotReload(new PluginLoadOptions { SharedContracts = [typeof(IExporter)] })`.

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

The new version is loaded before the old one is removed. If it cannot be loaded, `ReloadPluginAsync` throws and the old version stays active. This has some consequences:

- **Both versions exist for a moment.** A plugin that takes something exclusive in its constructor, such as a network port, will fail to reload because the old version still has it. Take it when the plugin runs instead.
- **Files written next to the plugin's DLL are lost**, because they go into the temporary copy.
- **The old version must be able to unload.** If something still refers to it, it stays in memory after each reload, and a warning is logged. See [why unloading can fail](01-Unloading-Plugins.md#why-unloading-can-fail). The [limits with dependency injection](01-Unloading-Plugins.md#limits-with-dependency-injection) apply here too.
