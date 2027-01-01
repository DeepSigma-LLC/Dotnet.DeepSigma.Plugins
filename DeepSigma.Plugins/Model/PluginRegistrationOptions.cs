using Microsoft.Extensions.DependencyInjection;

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

    /// <summary>
    /// How long the container keeps each copy of a plugin. The default is <see cref="ServiceLifetime.Singleton"/>: one
    /// copy, shared by the whole application.
    /// </summary>
    /// <remarks>
    /// <para>Use <see cref="ServiceLifetime.Scoped"/> for plugins that need scoped services, such as a database context;
    /// a singleton plugin cannot use those safely. Use <see cref="ServiceLifetime.Transient"/> for a new copy every
    /// time.</para>
    /// <para>Singleton and scoped plugins are the same object whether requested as <c>IPlugin</c> or as a shared
    /// contract. The container disposes a plugin once for each of those it was requested as, so a disposable plugin that
    /// implements a shared contract must allow being disposed more than once.</para>
    /// </remarks>
    public ServiceLifetime Lifetime { get; init; } = ServiceLifetime.Singleton;
}
