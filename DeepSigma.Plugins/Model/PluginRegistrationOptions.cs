namespace DeepSigma.Plugins.Model;

/// <summary>
/// Options that control how plugins are registered with a dependency injection container.
/// </summary>
/// <remarks>There is no unloadable option: a container holds its plugins for its whole life. Use a
/// <see cref="PluginManager"/> for plugins that can be unloaded.</remarks>
public sealed record PluginRegistrationOptions
{
    /// <summary>
    /// The application's own interfaces or base classes that plugins implement, such as <c>typeof(IExporter)</c>.
    /// </summary>
    /// <remarks>Plugins use the host's copy of these, as described for <see cref="PluginLoadOptions.SharedContracts"/>.
    /// Each plugin is also registered under every contract it implements, so a constructor can ask for
    /// <c>IEnumerable&lt;IExporter&gt;</c>.</remarks>
    public IReadOnlyCollection<Type> SharedContracts { get; init; } = [];
}
