[← DeepSigma.Plugins](../README.md) | [Previous: Writing a plugin](01-Writing-a-Plugin.md) | [Next: Hot reload →](03-Hot-Reload.md)

# Unloading plugins

By default, plugins stay loaded until the application closes. To be able to remove one sooner, choose that when loading it:

```csharp
using DeepSigma.Plugins;

string path = Path.Combine(AppContext.BaseDirectory, "plugins", "HelloPlugin", "HelloPlugin.dll");

await using var manager = new PluginManager();
await manager.LoadAsync(path, new PluginLoadOptions { IsUnloadable = true });
await manager.ExecuteAllAsync();

PluginUnloadResult result = await manager.UnloadAsync(path);
Console.WriteLine(result.Status);

// Hello from a plugin!
// Unloaded
```

After `Unloaded`, the file is free, so you can replace it and load the new version. To have that done for you when files change, see [Hot reload](03-Hot-Reload.md). Plugins added with `AddPlugins` cannot be unloaded, because the container holds them for as long as it exists.

## Why unloading can fail

.NET cannot force a DLL out of memory. Unloading is **cooperative**: the DLL goes only when nothing refers to anything in it. It is like closing a library at night, where the doors cannot be locked until the last reader leaves. If the plugins are unloadable, `UnloadAsync` disposes them and stops using them, then reports whether they really left:

| Status | Meaning |
| --- | --- |
| `Unloaded` | The plugins have left memory |
| `StillReferenced` | The plugins are no longer active, but something still refers to them, so they remain in memory |
| `NotUnloadable` | They were loaded without `IsUnloadable`, and are still active |
| `NotFound` | Nothing is loaded from that path |

Common causes of `StillReferenced`:

- The application still has a plugin in a variable, field or list.
- The application still has a `Task` that a plugin returned, even if it has finished.
- An application service holds on to something the plugin gave it, such as an event handler.
- The plugin used `System.Text.Json` on its own types. The serializer remembers every type it has seen.
- A package the plugin uses keeps something alive, which is common for packages with native code. A plugin that uses `Microsoft.Data.Sqlite`, for example, works but does not leave memory.

## Limits with dependency injection

An unloadable plugin cannot ask for a generic application service that uses one of its own types, such as `IRepository<MyPluginType>`. `ILogger<T>` and `IOptions<T>` do work, but options have only their default values.
