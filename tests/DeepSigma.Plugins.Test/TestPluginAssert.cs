using DeepSigma.Plugins.Abstractions;
using Xunit;

namespace DeepSigma.Plugins.Test;

internal static class TestPluginAssert
{
    /// <summary>The category of the plugin that logs when it is given a logger.</summary>
    internal const string LoggerPluginCategory = "DeepSigma.Plugins.TestPlugin.GreeterPlugin";

    /// <summary>Checks that every plugin in the test plugin assembly was created once, with its fixed ID, and runs without error.</summary>
    internal static void AllLoaded(IEnumerable<IPlugin> plugins)
    {
        List<IPlugin> loaded = [.. plugins.OrderBy(p => p.Name)];

        Assert.Equal(["Failing Plugin", "Greeter Plugin", "Services Plugin"], loaded.Select(p => p.Name));
        Assert.Equal(
            [new Guid("22222222-2222-2222-2222-222222222222"), new Guid("33333333-3333-3333-3333-333333333333"), new Guid("11111111-1111-1111-1111-111111111111")],
            loaded.Select(p => p.Id));

        // The test plugins finish synchronously. Not awaiting keeps this callable from the unload tests, where an async
        // method could hold on to a plugin.
        Assert.All(loaded.OfType<IExecutablePlugin>(), plugin => Assert.True(plugin.ExecuteAsync().IsCompletedSuccessfully));
    }
}
