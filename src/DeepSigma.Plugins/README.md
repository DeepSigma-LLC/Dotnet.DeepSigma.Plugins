# DeepSigma.Plugins

Add features to a .NET application by dropping DLLs into a folder, without rebuilding the application.

- Load plugins with or without dependency injection
- Use them through your own interfaces, such as an `IExporter`
- Let each plugin bring its own packages, even in different versions
- Unload plugins, or update them automatically when files change

This package is for the **application**. Plugins only need the smaller `DeepSigma.Plugins.Abstractions` package.

## Load and run plugins

Put each plugin in its own folder inside a `plugins` folder next to the application, then:

```csharp
using DeepSigma.Plugins;

string folder = Path.Combine(AppContext.BaseDirectory, "plugins");

await using var manager = new PluginManager();
var loaded = await manager.LoadAllAsync(folder, "*Plugin.dll");

foreach (var failure in loaded.Failures)
    Console.WriteLine($"Could not load {failure.Path}: {failure.Exception.Message}");

foreach (var result in await manager.ExecuteAllAsync())
    Console.WriteLine($"{result.PluginName}: {(result.Succeeded ? "ok" : result.Exception!.Message)}");
```

## Choose how to load them

| You want | Use |
| --- | --- |
| No dependency injection | `new PluginManager()` |
| Plugins injected into your classes | `services.AddPlugins(folder, "*Plugin.dll")` |
| To load and unload plugins while the application runs | `services.AddPluginManager()` |
| Plugins that update when their files change | `PluginManagerHotReload` and its `WatchAsync` |

**Only load plugins you trust.** A plugin can do anything your application can do.

## Learn more

- [Getting started, and everything about loading plugins](https://github.com/DeepSigma-LLC/Dotnet.DeepSigma.Plugins#readme)
- [Writing a plugin](https://github.com/DeepSigma-LLC/Dotnet.DeepSigma.Plugins/blob/main/docs/01-Writing-a-Plugin.md)
- [Unloading plugins](https://github.com/DeepSigma-LLC/Dotnet.DeepSigma.Plugins/blob/main/docs/02-Unloading-Plugins.md)
- [Hot reload](https://github.com/DeepSigma-LLC/Dotnet.DeepSigma.Plugins/blob/main/docs/03-Hot-Reload.md)
