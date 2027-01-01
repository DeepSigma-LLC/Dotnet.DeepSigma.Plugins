# DeepSigma.Plugins.Abstractions

What you need to **write a plugin** for an application that uses [DeepSigma.Plugins](https://github.com/DeepSigma-LLC/Dotnet.DeepSigma.Plugins). A plugin is a separately built DLL that the application finds and uses while it runs.

This package is small and has no dependencies. If you are building the application that loads plugins, use the `DeepSigma.Plugins` package instead, which includes this one.

## A plugin

Create a class library whose name ends in `Plugin`, add this package, and turn on `EnableDynamicLoading` in the project file, so that any packages the plugin uses are included in its build output:

```xml
<PropertyGroup>
  <EnableDynamicLoading>true</EnableDynamicLoading>
</PropertyGroup>
```

```csharp
using DeepSigma.Plugins.Abstractions;

public class Hello : Plugin, IExecutablePlugin
{
    public Hello()
    {
        Id = new Guid("7d9f0c52-2b0e-4b53-9a53-3c1f6f0a1e10"); // generate your own once, then never change it
        Name = "Hello";
    }

    public Task ExecuteAsync(CancellationToken ct = default)
    {
        Console.WriteLine("Hello from a plugin!");
        return Task.CompletedTask;
    }
}
```

Build it, and copy everything in the output folder to the plugin's own folder inside the application's plugins folder.

## What is in this package

| Type | Use it for |
| --- | --- |
| `IPlugin` | Every plugin. It gives the plugin an ID, a name, a description and an author |
| `Plugin` | A base class that implements `IPlugin`, so that you only set those values |
| `IExecutablePlugin` | Plugins that the application should run |

Plugins can also implement interfaces that the application defines, such as an `IExporter`. Those come from the application's own library, not from this package.

## Learn more

- [Writing a plugin](https://github.com/DeepSigma-LLC/Dotnet.DeepSigma.Plugins/blob/main/docs/01-Writing-a-Plugin.md): constructors, packages, files, long-running work, testing and releasing
- [DeepSigma.Plugins](https://github.com/DeepSigma-LLC/Dotnet.DeepSigma.Plugins): loading plugins in an application
