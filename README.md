# DeepSigma.Plugins

Add features to a .NET application by dropping DLLs into a folder, without rebuilding the application.

- [What is a plugin?](#what-is-a-plugin)
- [Your first plugin](#your-first-plugin)
- [Plugins that do your own kind of work](#plugins-that-do-your-own-kind-of-work)
- [Choosing how to load plugins](#choosing-how-to-load-plugins)
- [Which DLLs are loaded](#which-dlls-are-loaded)
- [Unloading and hot reload](#unloading-and-hot-reload)
- [Security](#security)
- [Checklist for plugin authors](#checklist-for-plugin-authors)
- [Working on this repository](#working-on-this-repository)

## What is a plugin?

A browser extension adds a feature to your browser without the browser's makers changing anything. A **plugin** does the same for your own application: it is a separately built DLL that the application finds and uses while it runs.

Without plugins, the application has to know about every feature when it is built:

```csharp
// Adding a format means changing this code, rebuilding and redeploying the application.
IExporter exporter = format switch
{
    "csv" => new CsvExporter(),
    "pdf" => new PdfExporter(),
    _ => throw new NotSupportedException(format)
};
```

With plugins, it only knows the interface, and uses whatever is in the folder:

```csharp
// Adding a format means adding a DLL to the plugins folder.
IExporter exporter = manager.GetPlugins<IExporter>().First(e => e.Format == format);
```

.NET can already load a DLL at runtime, but doing it well is fiddly. Two plugins may need different versions of the same library. An interface can stop matching because the plugin brought its own copy of it. A loaded DLL is locked, and stays in memory. This library handles those problems, so that you only write the plugins and the code that uses them.

## Your first plugin

The packages are not on NuGet yet, so reference the projects in this repository.

### 1. Write the plugin

Create a class library whose name ends in `Plugin`, such as `HelloPlugin`. It only needs the small `DeepSigma.Plugins.Abstractions` project:

```xml
<PropertyGroup>
  <TargetFramework>net11.0</TargetFramework>
  <ImplicitUsings>enable</ImplicitUsings>
  <Nullable>enable</Nullable>
  <EnableDynamicLoading>true</EnableDynamicLoading>
</PropertyGroup>

<ItemGroup>
  <ProjectReference Include="..\DeepSigma.Plugins.Abstractions\DeepSigma.Plugins.Abstractions.csproj" />
</ItemGroup>
```

`EnableDynamicLoading` copies any NuGet packages the plugin uses into its build output, so that they travel with it.

```csharp
using DeepSigma.Plugins.Abstractions;

public class HelloPlugin : Plugin, IExecutablePlugin
{
    public HelloPlugin()
    {
        Id = new Guid("7d9f0c52-2b0e-4b53-9a53-3c1f6f0a1e10"); // generate your own once, then never change it
        Name = "Hello";
        Description = "Says hello.";
        Author = "You";
    }

    public Task ExecuteAsync(CancellationToken ct = default)
    {
        Console.WriteLine("Hello from a plugin!");
        return Task.CompletedTask;
    }
}
```

- `Plugin` is a base class that holds the plugin's details. Every plugin has them, so an application can list its plugins or remember which ones are turned off.
- `IExecutablePlugin` means the application can run the plugin. Leave it off if the plugin does something else, as in the [next section](#plugins-that-do-your-own-kind-of-work).

### 2. Put it in the plugins folder

Build the plugin, and copy everything in its output folder to its own folder next to the application:

```
MyApp/
├── MyApp.exe
└── plugins/
    └── HelloPlugin/
        ├── HelloPlugin.dll
        ├── HelloPlugin.deps.json
        └── ...
```

The `.deps.json` file lists the plugin's dependencies, and is how they are found.

### 3. Load and run it

The application references `DeepSigma.Plugins`:

```csharp
using DeepSigma.Plugins;

string folder = Path.Combine(AppContext.BaseDirectory, "plugins");

await using var manager = new PluginManager();
var loaded = await manager.LoadAllAsync(folder, "*Plugin.dll");

foreach (var failure in loaded.Failures)
    Console.WriteLine($"Could not load {failure.Path}: {failure.Exception.Message}");

foreach (var result in await manager.ExecuteAllAsync())
    Console.WriteLine($"{result.PluginName}: {(result.Succeeded ? "ok" : result.Exception!.Message)}");

// Hello from a plugin!
// Hello: ok
```

Plugins run one at a time, in the order they were loaded, and one bad plugin does not stop the others. A DLL that cannot be loaded is listed in `Failures`, and a plugin that throws while running is reported in its own result.

## Plugins that do your own kind of work

Most applications want plugins to do something specific, such as export a report. Describe that with an interface, called a **contract**, in a class library that both the application and the plugins reference:

```csharp
namespace MyApp.Contracts;

public interface IExporter
{
    string Format { get; }
    string Export(string[] values);
}
```

A plugin implements the contract as well as `Plugin`. It does not need `IExecutablePlugin`:

```csharp
using DeepSigma.Plugins.Abstractions;
using MyApp.Contracts;

public class CsvExporter : Plugin, IExporter
{
    public CsvExporter()
    {
        Id = new Guid("0c7c2a5e-5a64-4a0b-8f2f-51f3b1d7c0aa");
        Name = "CSV exporter";
        Description = "Exports values as one CSV line.";
        Author = "You";
    }

    public string Format => "csv";

    public string Export(string[] values) => string.Join(",", values);
}
```

The application lists the contract when it loads plugins, then asks for the plugins that implement it:

```csharp
using DeepSigma.Plugins;
using MyApp.Contracts;

string folder = Path.Combine(AppContext.BaseDirectory, "plugins");

await using var manager = new PluginManager();
await manager.LoadAllAsync(folder, "*Plugin.dll", new PluginLoadOptions
{
    SharedContracts = [typeof(IExporter)]
});

foreach (IExporter exporter in manager.GetPlugins<IExporter>())
    Console.WriteLine($"{exporter.Format}: {exporter.Export(["a", "b", "c"])}");

// csv: a,b,c
```

### Why the contract must be listed

Each plugin DLL is loaded into its own **assembly load context**, a separate space for loaded DLLs. That is what lets two plugins use different versions of the same library.

It has a catch. The plugin's folder contains its own copy of `MyApp.Contracts.dll`. If the plugin used that copy, .NET would treat its `IExporter` and the application's `IExporter` as two unrelated types, even though the code is identical. It is like two companies that both issue a badge saying "Visitor": the words match, but one company's badge does not open the other's doors.

Listing a contract in `SharedContracts` makes plugins use the application's copy, along with anything that contract's DLL depends on. If you forget, `GetPlugins<T>()` throws an error that says what to add.

The same applies to anything else the application and a plugin pass between them. If a plugin's constructor asks for an application service whose type comes from a NuGet package, such as Newtonsoft.Json's `JsonSerializerSettings`, list that type too. This is not needed for types that are part of .NET, such as `ILogger<T>`.

## Choosing how to load plugins

| You want | Use | Who owns the plugins |
| --- | --- | --- |
| No dependency injection | `new PluginManager()` | The manager |
| Plugins injected into your classes, loaded once at startup | `services.AddPlugins(...)` | The container |
| Dependency injection, with loading or unloading while the application runs | `services.AddPluginManager()` | The manager |

**Dependency injection** (DI) means a class lists what it needs in its constructor, and a container supplies it. With either of the DI options, plugins can ask for the application's services in the same way:

```csharp
using DeepSigma.Plugins.Abstractions;
using Microsoft.Extensions.Logging;

public class GreetingJob : Plugin, IExecutablePlugin
{
    private readonly ILogger<GreetingJob> _logger;

    public GreetingJob(ILogger<GreetingJob> logger)
    {
        _logger = logger;
        Id = new Guid("b8f8a3c4-6f0e-4f0f-9f0a-0d2f8f6b7c31");
        Name = "Greeting job";
        Description = "Logs a greeting.";
        Author = "You";
    }

    public Task ExecuteAsync(CancellationToken ct = default)
    {
        _logger.LogInformation("Hello from a plugin with a logger");
        return Task.CompletedTask;
    }
}
```

Without DI, a plugin needs a constructor with no parameters, so this one could not be loaded by `new PluginManager()`. A plugin can have both kinds of constructor: DI uses the one with the most parameters it can supply.

### `AddPlugins`: inject plugins into your classes

```csharp
using DeepSigma.Plugins;
using Microsoft.Extensions.DependencyInjection;
using MyApp.Contracts;

string folder = Path.Combine(AppContext.BaseDirectory, "plugins");

var services = new ServiceCollection();
services.AddLogging();
services.AddPlugins(folder, "*Plugin.dll", new PluginRegistrationOptions
{
    SharedContracts = [typeof(IExporter)]
});
services.AddSingleton<ReportService>();

await using var provider = services.BuildServiceProvider();
Console.WriteLine(provider.GetRequiredService<ReportService>().Export("csv"));

// 1,2,3

public class ReportService(IEnumerable<IExporter> exporters)
{
    public string Export(string format) => exporters.First(e => e.Format == format).Export(["1", "2", "3"]);
}
```

To get plugins directly from the container, use `provider.GetPlugins<IExporter>()`, or `provider.GetPlugins<IPlugin>()` for all of them.

To add a single DLL, use `AddPlugin(path)` if it is optional, which does nothing when the file is missing, or `AddPluginRequired(path)`, which throws. Unlike a manager, all three methods throw if a DLL is there but cannot be loaded, because they run at startup, before there is a logger to report to.

`Lifetime` in the options decides how long the container keeps each copy of a plugin:

| Lifetime | Copies | Use it when |
| --- | --- | --- |
| `Singleton` (default) | One for the whole application | Most plugins |
| `Scoped` | One per scope, such as a web request | The plugin needs a scoped service, such as a database context |
| `Transient` | A new one every time | Copies must never be shared |

### `AddPluginManager`: load plugins when you choose

This registers one `PluginManager` that gives plugins the application's services. Nothing is loaded until you ask:

```csharp
using DeepSigma.Plugins;
using Microsoft.Extensions.DependencyInjection;

string folder = Path.Combine(AppContext.BaseDirectory, "plugins");

await using var provider = new ServiceCollection()
    .AddLogging()
    .AddPluginManager()
    .BuildServiceProvider();

var manager = provider.GetRequiredService<PluginManager>();
await manager.LoadAllAsync(folder, "*Plugin.dll");
await manager.ExecuteAllAsync();
```

Dispose the container with `await using`, as here, because the manager disposes its plugins asynchronously. The .NET generic host and ASP.NET Core already do this.

`AddPluginManager` also accepts `PluginLoadOptions`, which the manager then uses whenever you do not pass any. Classes that only load and use plugins can ask for `IPluginManager`, which also works with [hot reload](docs/02-Hot-Reload.md#using-hot-reload-only-in-development).

## Which DLLs are loaded

`LoadAllAsync` and `AddPlugins` search the folder and everything beneath it for files that match the pattern, then use every class in them that implements `IPlugin`. If the folder does not exist, nothing is loaded.

Two DLLs with the same **assembly name** (the name the DLL was built with, even if the file was renamed) are treated as versions of the same plugin, and only one is used:

- **When loading a folder**, the newest version wins. If that version fails to load, a manager reports the failure and uses the next newest.
- **When loading a list of paths**, the first one in the list wins.
- **A plugin that is already active is never replaced**, even by a newer version. [Unload it](docs/01-Unloading-Plugins.md) first.

A manager lists the DLLs it skipped in the result's `DuplicatePaths`. Versions come from the `<Version>` in the plugin's project file, so raise it with each release.

## Unloading and hot reload

By default, plugins stay loaded until the application closes. You only need these pages if that is not enough:

- [Unloading plugins](docs/01-Unloading-Plugins.md): remove or replace a plugin while the application runs, and why that sometimes fails.
- [Hot reload](docs/02-Hot-Reload.md): add, update and remove plugins by changing the files in a folder, without restarting the application.

## Security

**A plugin can do anything your application can do**, including reading its files, using its network access and seeing its secrets. A load context keeps DLL versions apart. It is not a sandbox, and .NET does not provide one inside a process.

Only load plugins you trust, and make sure only trusted people can write to the plugins folder. To run code you do not trust, use a separate process or container with limited permissions.

## Checklist for plugin authors

- Use a fixed `Id`. An application may save it, for example to remember that a plugin is turned off.
- Set `Id`, `Name`, `Description` and `Author` in the constructor. The compiler does not check this for plugins, because they are created at runtime.
- Keep the constructor quick, and do the real work later.
- Stop when the `CancellationToken` asks you to.
- Let errors throw. The application decides what to do with them.
- Implement `IDisposable` or `IAsyncDisposable` if the plugin holds something that must be released, and make it safe to call twice. A container may do so if the plugin also implements a shared contract.
- Expect the same copy to be used from several threads, unless you know how the application loads it.

## Working on this repository

| Project | Purpose |
| --- | --- |
| [DeepSigma.Plugins.Abstractions](DeepSigma.Plugins.Abstractions) | What plugins reference: `IPlugin`, `IExecutablePlugin` and `Plugin` |
| [DeepSigma.Plugins](DeepSigma.Plugins) | What applications reference: the managers and the DI extensions |
| [DeepSigma.Plugins.Demo](DeepSigma.Plugins.Demo) | An example application, with [an example plugin](DeepSigma.Plugins.DemoPlugin) |
| [DeepSigma.Plugins.Test](DeepSigma.Plugins.Test) | The tests, which also use the `TestPlugin` and `TestContracts` projects |

You need the .NET 11 SDK. To run the demo and the tests from the repository folder:

```powershell
dotnet run --project DeepSigma.Plugins.Demo
dotnet test
```

Licensed under the [MIT License](LICENSE).
