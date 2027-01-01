using DeepSigma.Plugins.DemoContracts;

namespace DeepSigma.Plugins.Demo;

/// <summary>Uses plugins through the application's own contract, without dependency injection.</summary>
internal static class ExportDemo
{
    internal static async Task RunAsync()
    {
        await using var manager = new PluginManager();

        // Listing the contract makes plugins use the application's copy of it, so that the types match.
        PluginLoadResult result = await manager.LoadAllAsync(DemoData.PluginsFolder, DemoData.PluginPattern, new PluginLoadOptions
        {
            SharedContracts = [typeof(IReportExporter)]
        });

        foreach (PluginLoadFailure failure in result.Failures)
            Console.WriteLine($"Could not load {failure.Path}: {failure.Exception.Message}");

        foreach (IReportExporter exporter in manager.GetPlugins<IReportExporter>())
        {
            Console.WriteLine($"--- {exporter.Format} ---");
            Console.WriteLine(exporter.Export(DemoData.Report));
        }
    }
}
