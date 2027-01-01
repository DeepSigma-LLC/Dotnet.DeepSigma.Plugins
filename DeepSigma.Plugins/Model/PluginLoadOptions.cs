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

    /// <summary>
    /// The application's own interfaces or base classes that plugins implement, such as <c>typeof(IExporter)</c>.
    /// </summary>
    /// <remarks>Plugins use the host's copy of the assemblies that define these, and of the assemblies those depend on.
    /// Without this, a plugin that ships its own copy is not recognized. <c>IPlugin</c> is always shared.</remarks>
    public IReadOnlyCollection<Type> SharedContracts { get; init; } = [];
}
