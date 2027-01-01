namespace DeepSigma.Plugins.Model;

/// <summary>
/// Options that control how a plugin manager loads plugins.
/// </summary>
public sealed record PluginLoadOptions
{
    /// <summary>
    /// Whether the loaded plugins can be unloaded while the application is running. The default is false.
    /// </summary>
    public bool IsUnloadable { get; init; }
}
