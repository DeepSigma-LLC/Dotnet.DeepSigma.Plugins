using DeepSigma.Plugins.Abstraction;
using Xunit;

namespace DeepSigma.Plugins.Test;

internal static class DemoPluginAssert
{
    internal const string LoggerPluginCategory = "DeepSigma.Plugins.DemoPlugin.SamplePluginLogger";

    /// <summary>Checks that both demo plugins were created once, fully initialized, and run without error.</summary>
    internal static void BothLoaded(IEnumerable<IPlugin> plugins)
    {
        List<IPlugin> loaded = [.. plugins];

        Assert.Equal(["Example Plugin", "Sample Plugin Logger"], loaded.Select(p => p.Name).Order());
        Assert.All(loaded, plugin =>
        {
            Assert.NotEqual(Guid.Empty, plugin.Id);
            Assert.Null(plugin.Execute());
        });
    }
}
