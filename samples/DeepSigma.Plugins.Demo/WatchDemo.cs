using DeepSigma.Plugins.DemoContracts;

namespace DeepSigma.Plugins.Demo;

/// <summary>Keeps the plugins matched to the plugins folder, and exports the report again after each change.</summary>
internal static class WatchDemo
{
    internal static async Task RunAsync()
    {
        await using var manager = new PluginManagerHotReload(options: new PluginLoadOptions
        {
            SharedContracts = [typeof(IReportExporter)]
        });
        await using PluginFolderWatcher watcher = await manager.WatchAsync(
            DemoData.PluginsFolder, DemoData.PluginPattern, change => ShowChange(manager, change));

        Console.WriteLine($"""

            Watching {DemoData.PluginsFolder}

            While this is running, try:
              - Delete the CsvPlugin folder in there, then put it back by building the demo in another terminal:
                  dotnet build samples/DeepSigma.Plugins.Demo
              - Change what CsvExporter.cs returns, then build the demo again

            Press Enter to stop.
            """);
        Console.ReadLine();
    }

    private static void ShowChange(PluginManagerHotReload manager, PluginFolderChange change)
    {
        foreach (string path in change.LoadedPaths)
            Console.WriteLine($"Loaded {Path.GetFileName(path)}");

        foreach (string path in change.RemovedPaths)
            Console.WriteLine($"Removed {Path.GetFileName(path)}");

        foreach (PluginLoadFailure failure in change.Failures)
            Console.WriteLine($"Could not load {failure.Path}: {failure.Exception.Message}");

        // Asks for the plugins again every time, and does not keep them, so that old versions can be unloaded.
        foreach (IReportExporter exporter in manager.GetPlugins<IReportExporter>())
            Console.WriteLine($"--- {exporter.Format} ---{Environment.NewLine}{exporter.Export(DemoData.Report)}");
    }
}
