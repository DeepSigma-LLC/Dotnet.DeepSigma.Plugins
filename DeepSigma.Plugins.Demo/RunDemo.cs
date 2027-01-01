namespace DeepSigma.Plugins.Demo;

/// <summary>Runs the plugins that do a job of their own, and reports how each one went.</summary>
internal static class RunDemo
{
    internal static async Task RunAsync()
    {
        await using var manager = new PluginManager();
        await manager.LoadAllAsync(DemoData.PluginsFolder, DemoData.PluginPattern);

        // The exporters are loaded too, but cannot be run, so they are left out.
        foreach (PluginExecutionResult result in await manager.ExecuteAllAsync())
            Console.WriteLine($"{result.PluginName}: {(result.Succeeded ? "ok" : result.Exception!.Message)}");
    }
}
