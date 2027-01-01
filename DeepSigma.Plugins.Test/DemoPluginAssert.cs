using DeepSigma.Plugins.Abstractions;
using Xunit;

namespace DeepSigma.Plugins.Test;

internal static class DemoPluginAssert
{
    internal const string LoggerPluginCategory = "DeepSigma.Plugins.DemoPlugin.SamplePluginLogger";

    /// <summary>Checks that both demo plugins were created once, with their fixed IDs, and run without error.</summary>
    internal static void BothLoaded(IEnumerable<IPlugin> plugins)
    {
        List<IPlugin> loaded = [.. plugins];

        Assert.Equal(["Example Plugin", "Sample Plugin Logger"], loaded.Select(p => p.Name).Order());
        Assert.Contains(loaded, p => p.Id == new Guid("5b0f5a0e-3c55-4c0b-9d5c-0c8f0d6f7a11"));
        Assert.Contains(loaded, p => p.Id == new Guid("c2a4f6d8-7e13-4b69-8f20-1d3e5a7b9c22"));

        // The demo plugins finish synchronously. Not awaiting keeps this callable from the unload tests, where an async
        // method could hold on to a plugin.
        Assert.All(loaded, plugin => Assert.True(Assert.IsAssignableFrom<IExecutablePlugin>(plugin).ExecuteAsync().IsCompletedSuccessfully));
    }
}
