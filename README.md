# DeepSigma.Plugins

Add features to a .NET application by dropping DLLs into a folder, without rebuilding the application.

- [What is a plugin?](#what-is-a-plugin)
- [Try the demo](#try-the-demo)
- [Your first plugin](#your-first-plugin)
- [Installing the packages](#installing-the-packages)
- [Plugins that do your own kind of work](#plugins-that-do-your-own-kind-of-work)
- [Writing your own plugins](#writing-your-own-plugins)
- [Choosing how to load plugins](#choosing-how-to-load-plugins)
- [Which DLLs are loaded](#which-dlls-are-loaded)
- [Unloading and hot reload](#unloading-and-hot-reload)
- [Security](#security)
- [Troubleshooting](#troubleshooting)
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

## Try the demo

The demo is a small application that exports a report. It knows nothing about CSV or JSON: each format is a plugin. You need the .NET 11 SDK.

```powershell
git clone https://github.com/DeepSigma-LLC/Dotnet.DeepSigma.Plugins.git
cd Dotnet.DeepSigma.Plugins
dotnet run --project samples/DeepSigma.Plugins.Demo -- export
```

```
--- csv ---
Item,Amount
Coffee,12.50
Paper,8.99
--- json ---
{"Title":"Office expenses","Lines":[{"Item":"Coffee","Amount":12.50},{"Item":"Paper","Amount":8.99}]}
```

| Command | Shows | Code |
| --- | --- | --- |
| `export` | Plugins used through the application's own interface | [ExportDemo.cs](samples/DeepSigma.Plugins.Demo/ExportDemo.cs) |
| `di` | Dependency injection, in the application and in a plugin | [DependencyInjectionDemo.cs](samples/DeepSigma.Plugins.Demo/DependencyInjectionDemo.cs) |
| `watch` | Plugins added, updated and removed while the demo runs | [WatchDemo.cs](samples/DeepSigma.Plugins.Demo/WatchDemo.cs) |

## Your first plugin

These steps create a plugin and an application inside your clone of this repository, so you do not need the packages. For your own projects, see [Installing the packages](#installing-the-packages).

### 1. Create the projects

Run this in the repository folder:

```powershell
dotnet new classlib -n HelloPlugin
dotnet add HelloPlugin reference src/DeepSigma.Plugins.Abstractions
dotnet new console -n MyApp
dotnet add MyApp reference src/DeepSigma.Plugins
```

A plugin only needs the small `DeepSigma.Plugins.Abstractions` project. The application needs `DeepSigma.Plugins`. The application does **not** reference the plugin: it will find it in a folder.

### 2. Write the plugin

Delete `HelloPlugin/Class1.cs`, and add `HelloPlugin/Hello.cs`:

```csharp
using DeepSigma.Plugins.Abstractions;

namespace HelloPlugin;

public class Hello : Plugin, IExecutablePlugin
{
    public Hello()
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

- `Plugin` is a base class that holds the plugin's details. Every plugin must have an `Id` and a `Name`, so an application can list its plugins or remember which ones are turned off.
- `IExecutablePlugin` means the application can run the plugin. Leave it off if the plugin does something else, as in the [next section](#plugins-that-do-your-own-kind-of-work).

### 3. Send it to the plugins folder

Each plugin goes in its own folder, next to the application:

```
MyApp/bin/Debug/net11.0/
├── MyApp.exe
└── plugins/
    └── HelloPlugin/
        ├── HelloPlugin.dll
        ├── HelloPlugin.deps.json
        └── ...
```

To have every build of the plugin copied there, replace `HelloPlugin/HelloPlugin.csproj` with this:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <EnableDynamicLoading>true</EnableDynamicLoading>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\src\DeepSigma.Plugins.Abstractions\DeepSigma.Plugins.Abstractions.csproj" />
  </ItemGroup>

  <Target Name="CopyToApp" AfterTargets="Build">
    <ItemGroup>
      <PluginFile Include="$(OutDir)**\*" />
    </ItemGroup>
    <Copy SourceFiles="@(PluginFile)" DestinationFolder="..\MyApp\$(OutDir)plugins\$(MSBuildProjectName)\%(RecursiveDir)" />
  </Target>

</Project>
```

- `EnableDynamicLoading` copies any NuGet packages the plugin uses into its build output, so that they travel with it.
- `CopyToApp` copies that output to the application. The `.deps.json` file in it lists the plugin's dependencies, and is how they are found.

### 4. Load and run it

Replace `MyApp/Program.cs` with:

```csharp
using DeepSigma.Plugins;

string folder = Path.Combine(AppContext.BaseDirectory, "plugins");

await using var manager = new PluginManager();
var loaded = await manager.LoadAllAsync(folder, "*Plugin.dll");

if (loaded.LoadedPaths.Count == 0)
    Console.WriteLine($"No plugins were loaded from {folder}");

foreach (var failure in loaded.Failures)
    Console.WriteLine($"Could not load {failure.Path}: {failure.Exception.Message}");

foreach (var result in await manager.ExecuteAllAsync())
    Console.WriteLine($"{result.PluginName}: {(result.Succeeded ? "ok" : result.Exception!.Message)}");

// Hello from a plugin!
// Hello: ok
```

Then build the plugin and run the application:

```powershell
dotnet build HelloPlugin
dotnet run --project MyApp
```

`"*Plugin.dll"` is the pattern for the plugins' file names, which is why the project is called `HelloPlugin`. Plugins run one at a time, in the order they were loaded, and one bad plugin does not stop the others: a DLL that cannot be loaded is listed in `Failures`, and a plugin that throws while running is reported in its own result.

If it does not work, see [Troubleshooting](#troubleshooting).

## Installing the packages

The packages are on the DeepSigma-LLC package feed on GitHub (`https://nuget.pkg.github.com/DeepSigma-LLC/index.json`). Add that feed as a package source, with a GitHub token that is allowed to read packages. Then, in the application's project:

```powershell
dotnet add package DeepSigma.Plugins
```

And in each plugin's project:

```powershell
dotnet add package DeepSigma.Plugins.Abstractions
```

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

## Writing your own plugins

[Writing a plugin](docs/01-Writing-a-Plugin.md) is a guide for plugin authors. It covers constructors, NuGet packages, files that ship with a plugin, long-running work, cleaning up, testing, debugging and releasing new versions, and ends with a checklist.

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

`AddPluginManager` also accepts `PluginLoadOptions`, which the manager then uses whenever you do not pass any. Classes that only load and use plugins can ask for `IPluginManager`, which also works with [hot reload](docs/03-Hot-Reload.md#using-hot-reload-only-in-development).

## Which DLLs are loaded

`LoadAllAsync` and `AddPlugins` search the folder and everything beneath it for files that match the pattern, then use every class in them that implements `IPlugin`. If the folder does not exist, nothing is loaded.

Two DLLs with the same **assembly name** (the name the DLL was built with, even if the file was renamed) are treated as versions of the same plugin, and only one is used:

- **When loading a folder**, the newest version wins. If that version fails to load, a manager reports the failure and uses the next newest.
- **When loading a list of paths**, the first one in the list wins.
- **A plugin that is already active is never replaced**, even by a newer version. [Unload it](docs/02-Unloading-Plugins.md) first.

A manager lists the DLLs it skipped in the result's `DuplicatePaths`. Versions come from the `<Version>` in the plugin's project file, so raise it with each release.

## Unloading and hot reload

By default, plugins stay loaded until the application closes. You only need these pages if that is not enough:

- [Unloading plugins](docs/02-Unloading-Plugins.md): remove or replace a plugin while the application runs, and why that sometimes fails.
- [Hot reload](docs/03-Hot-Reload.md): add, update and remove plugins by changing the files in a folder, without restarting the application.

## Security

**A plugin can do anything your application can do**, including reading its files, using its network access and seeing its secrets. A load context keeps DLL versions apart. It is not a sandbox, and .NET does not provide one inside a process.

Only load plugins you trust, and make sure only trusted people can write to the plugins folder. To run code you do not trust, use a separate process or container with limited permissions.

## Troubleshooting

Start with the `Failures` in the result of `LoadAllAsync`, which say why a DLL could not be loaded.

| What you see | Likely cause |
| --- | --- |
| Nothing is loaded, and there are no failures | The folder is not where the application looks, or the DLL's name does not match the pattern |
| `No parameterless constructor defined` | The plugin's constructor needs services. Use one of the [DI options](#choosing-how-to-load-plugins), or add a constructor without parameters |
| `Unable to resolve service for type ...` | The application has not registered that service. If it has, and the type comes from a NuGet package or from your own project, [list it as a shared contract](#why-the-contract-must-be-listed) |
| `Plugin ... has no Id` or `... has no Name` | One of the plugin's [constructors](docs/01-Writing-a-Plugin.md#constructors-and-services) does not set it |
| `... implements ... from its own copy of ...` | The contract is not in `SharedContracts` |
| `Could not load file or assembly ...` | One of the plugin's dependencies is missing. [Set `EnableDynamicLoading`](docs/01-Writing-a-Plugin.md#using-nuget-packages), and copy the whole output folder, not only the DLL |
| The plugin is in `DuplicatePaths` | [Another version](#which-dlls-are-loaded) of it is active |
| The plugin cannot be rebuilt while the application runs | Windows locks loaded DLLs. Use [hot reload](docs/03-Hot-Reload.md) |
| `UnloadAsync` returns `StillReferenced` | See [why unloading can fail](docs/02-Unloading-Plugins.md#why-unloading-can-fail) |

## Working on this repository

| Folder | Contains |
| --- | --- |
| [src](src) | The library: `DeepSigma.Plugins` for applications, and `DeepSigma.Plugins.Abstractions` for plugins |
| [samples](samples) | The [demo](#try-the-demo), its contract and its two plugins |
| [tests](tests) | The tests, with a plugin and a contract of their own |
| [docs](docs) | The guides that this page links to |

To run the tests, from the repository folder:

```powershell
dotnet test
```

Licensed under the [MIT License](LICENSE).
