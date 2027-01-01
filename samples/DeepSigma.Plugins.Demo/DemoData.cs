using DeepSigma.Plugins.DemoContracts;

namespace DeepSigma.Plugins.Demo;

internal static class DemoData
{
    /// <summary>The build copies each demo plugin to its own folder in here.</summary>
    internal static string PluginsFolder { get; } = Path.Combine(AppContext.BaseDirectory, "plugins");

    internal const string PluginPattern = "*Plugin.dll";

    internal static Report Report { get; } = new("Office expenses", [new("Coffee", 12.50m), new("Paper", 8.99m)]);
}
