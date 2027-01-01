namespace DeepSigma.Plugins.Model;

/// <summary>
/// The outcome of running one plugin.
/// </summary>
/// <remarks>An exception can keep an unloadable plugin in memory, so let go of failed results before unloading.</remarks>
/// <param name="PluginId">The plugin's ID.</param>
/// <param name="PluginName">The plugin's name.</param>
/// <param name="Exception">The error the plugin threw, or null if it succeeded.</param>
public sealed record PluginExecutionResult(Guid PluginId, string PluginName, Exception? Exception)
{
    /// <summary>Whether the plugin ran without an error.</summary>
    public bool Succeeded => Exception is null;
}
