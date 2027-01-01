[← DeepSigma.Plugins](../README.md) | [Next: Unloading plugins →](02-Unloading-Plugins.md)

# Writing a plugin

This page is for plugin authors. It assumes you have built [your first plugin](../README.md#your-first-plugin), and uses the two exporters from the [demo](../README.md#try-the-demo) as examples: [CsvExporter.cs](../samples/DeepSigma.Plugins.DemoCsvPlugin/CsvExporter.cs) and [JsonExporter.cs](../samples/DeepSigma.Plugins.DemoJsonPlugin/JsonExporter.cs).

- [The parts of a plugin](#the-parts-of-a-plugin)
- [Constructors and services](#constructors-and-services)
- [Using NuGet packages](#using-nuget-packages)
- [Reading files that ship with the plugin](#reading-files-that-ship-with-the-plugin)
- [Long work and cleaning up](#long-work-and-cleaning-up)
- [Testing and debugging](#testing-and-debugging)
- [Releasing a new version](#releasing-a-new-version)
- [Checklist](#checklist)

## The parts of a plugin

Here is a complete plugin for an application that defines an `IReportExporter` contract:

```csharp
using System.Globalization;
using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.DemoContracts;

namespace DeepSigma.Plugins.DemoCsvPlugin;

public class CsvExporter : Plugin, IReportExporter
{
    public CsvExporter()
    {
        Id = new Guid("3a0f7c1e-52d4-4d0e-9a53-6f0c8b1d2e33");
        Name = "CSV exporter";
        Description = "Exports a report as comma-separated values.";
        Author = "DeepSigma LLC";
    }

    public string Format => "csv";

    public string Export(Report report) => string.Join(Environment.NewLine,
        report.Lines
            .Select(line => string.Create(CultureInfo.InvariantCulture, $"{line.Item},{line.Amount}"))
            .Prepend("Item,Amount"));
}
```

| Part | Why |
| --- | --- |
| `Plugin` | How the plugin is found and identified. A class that only implements `IReportExporter` is not loaded |
| `IReportExporter` | What the application uses the plugin for. Implement [`IExecutablePlugin`](../src/DeepSigma.Plugins.Abstractions/IExecutablePlugin.cs) instead if it should run the plugin, or both |
| `Id` | Identifies the plugin for good, even if its name changes. Generate one with `[guid]::NewGuid()` in PowerShell, and keep it. A plugin without an `Id` and a `Name` is not loaded; `Description` and `Author` are optional |

The project references the abstractions and the DLL that contains the application's contract. One DLL can contain several plugins: every public or internal class that implements `IPlugin` is used.

## Constructors and services

Which constructor you need depends on how the application loads plugins:

| The application uses | The plugin needs |
| --- | --- |
| No dependency injection | A constructor without parameters |
| Dependency injection | Any constructor whose parameters the application has registered |

If you do not know, provide both. Dependency injection then uses the constructor with the most parameters it can supply. `JsonExporter` does this to log when it can:

```csharp
private readonly ILogger<JsonExporter>? _logger;

public JsonExporter()
{
    Id = new Guid("91d6e2b8-0c47-4f6a-b1a5-2e7d3c9f4a44");
    Name = "JSON exporter";
    Description = "Exports a report as JSON.";
    Author = "DeepSigma LLC";
}

public JsonExporter(ILogger<JsonExporter> logger) : this()
{
    _logger = logger;
}
```

The second constructor calls the first with `: this()`. Without that, the plugin would have no ID or name when it is created with a logger, and would not be loaded.

Keep constructors quick, because every plugin is created when the application loads it, even if it is never used.

## Using NuGet packages

Add packages as in any other project, and make sure the project file has `EnableDynamicLoading`:

```xml
<PropertyGroup>
  <EnableDynamicLoading>true</EnableDynamicLoading>
</PropertyGroup>
```

Without it, a class library's build output leaves out the packages' DLLs, and the plugin fails to load with `Could not load file or assembly`. This plugin uses the package `Humanizer.Core`:

```csharp
using DeepSigma.Plugins.Abstractions;
using Humanizer;

public class NumberSpeller : Plugin, IExecutablePlugin
{
    public NumberSpeller()
    {
        Id = new Guid("e4b1d7a0-93c5-4c8e-8a2f-7b6d5e4c3a55");
        Name = "Number speller";
        Description = "Writes a number in words.";
        Author = "You";
    }

    public Task ExecuteAsync(CancellationToken ct = default)
    {
        Console.WriteLine(42.ToWords());
        return Task.CompletedTask;
    }
}

// forty-two
```

Your plugin gets the version it was built with, even if the application or another plugin uses a different version of the same package.

The exception is a type that you **exchange with the application**, such as a package's class that you ask for in the constructor. Both sides must then use the application's copy, so the application has to [list it as a shared contract](../README.md#why-the-contract-must-be-listed).

## Reading files that ship with the plugin

To ship a file, such as a template, include it in the build output:

```xml
<ItemGroup>
  <None Include="greeting.txt" CopyToOutputDirectory="PreserveNewest" />
</ItemGroup>
```

Look for it next to the plugin's own DLL. `AppContext.BaseDirectory` and relative paths point to the application instead:

```csharp
using DeepSigma.Plugins.Abstractions;

public class TemplateGreeter : Plugin, IExecutablePlugin
{
    public TemplateGreeter()
    {
        Id = new Guid("5c9e8f7a-1b2d-4e3f-a6c7-8d9e0f1a2b66");
        Name = "Template greeter";
        Description = "Prints the greeting from a file.";
        Author = "You";
    }

    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        string folder = Path.GetDirectoryName(typeof(TemplateGreeter).Assembly.Location)!;
        Console.WriteLine(await File.ReadAllTextAsync(Path.Combine(folder, "greeting.txt"), ct));
    }
}
```

Only read from there. With [hot reload](03-Hot-Reload.md), that folder is a temporary copy, so anything you write to it is lost.

## Long work and cleaning up

An application can stop a plugin in two ways: by cancelling the token it passed to `ExecuteAsync`, or by removing the plugin, which disposes it. This plugin handles both:

```csharp
using DeepSigma.Plugins.Abstractions;

public class Heartbeat : Plugin, IExecutablePlugin, IDisposable
{
    private readonly PeriodicTimer _timer = new(TimeSpan.FromSeconds(1));

    public Heartbeat()
    {
        Id = new Guid("7f6e5d4c-3b2a-4190-8f7e-6d5c4b3a2977");
        Name = "Heartbeat";
        Description = "Shows that the application is still running.";
        Author = "You";
    }

    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        while (await _timer.WaitForNextTickAsync(ct))
            Console.WriteLine("Still running");
    }

    public void Dispose() => _timer.Dispose();
}
```

- **If the token is cancelled**, `WaitForNextTickAsync` throws an `OperationCanceledException`. Let it through, as it tells the application that the plugin stopped early.
- **If the plugin is disposed** while it runs, the timer returns `false` and the loop ends. A plugin that ignored this could keep running after it was removed, and could not [leave memory](02-Unloading-Plugins.md).

Implement `IDisposable` or `IAsyncDisposable` if the plugin holds anything that must be released, such as a timer, a file or a connection. Make it safe to call twice, because a container can dispose a plugin more than once if it also implements a shared contract.

For other errors, throw an exception. The application receives it, and `ExecuteAllAsync` carries on with the next plugin.

## Testing and debugging

A plugin is an ordinary class, so most tests can create it directly, without a plugins folder. In a test project that references the plugin's project:

```csharp
using DeepSigma.Plugins.DemoContracts;
using DeepSigma.Plugins.DemoCsvPlugin;
using Xunit;

public class CsvExporterTests
{
    [Fact]
    public void Export_WritesOneLinePerItem()
    {
        var report = new Report("Test", [new("Coffee", 12.50m)]);

        string csv = new CsvExporter().Export(report);

        Assert.Equal(["Item,Amount", "Coffee,12.50"], csv.Split(Environment.NewLine));
    }
}
```

This kind of test does not show whether the plugin **loads**, which depends on its dependencies and its constructor. Check it once with a real `PluginManager`, by loading the DLL from the build output and looking at the result's `Failures`.

To debug a plugin inside its application, build it in the `Debug` configuration and copy the `.pdb` file along with the DLL, as `CopyToApp` in [your first plugin](../README.md#3-send-it-to-the-plugins-folder) does. Start the application with the debugger, or attach to it while it runs, and set breakpoints in the plugin's code. With [hot reload](03-Hot-Reload.md), you can change and rebuild the plugin without restarting the application.

## Releasing a new version

Raise the version in the project file each time. When there are several versions in the plugins folder, the newest one is used, and two builds with the same version cannot be told apart:

```xml
<PropertyGroup>
  <Version>1.1.0</Version>
</PropertyGroup>
```

Then publish it, and give users the whole `publish` folder:

```powershell
dotnet publish -c Release -o publish
```

Keep the `Id` and the assembly name the same between versions. They are how an application recognizes that it is the same plugin.

## Checklist

- The DLL's name matches the application's pattern, usually `*Plugin.dll`.
- `Id` is fixed, and unique to this plugin.
- Every constructor sets at least `Id` and `Name`. The compiler does not check this, but a plugin without them is not loaded.
- Constructors are quick, and the real work happens later.
- `EnableDynamicLoading` is on if the plugin uses packages.
- Long work stops when the token is cancelled or the plugin is disposed.
- Disposing it twice is safe.
- It can be used from several threads at once, unless you know that the application does not do that.
- The version is higher than the last release.
