namespace DeepSigma.Plugins.Abstractions;

/// <summary>
/// A plugin that can be loaded into an application. Every plugin implements this, so that it can be found and identified.
/// </summary>
/// <remarks>What a plugin does comes from the other interfaces it implements: <see cref="IExecutablePlugin"/> if the
/// application should run it, or contracts defined by the application.</remarks>
public interface IPlugin
{
    /// <summary>
    /// Identifies the plugin. It must be the same every time the plugin is created, so use a fixed value and not
    /// <see cref="Guid.NewGuid"/>. A plugin with an empty ID is not loaded.
    /// </summary>
    Guid Id { get; }

    /// <summary>The plugin's display name. A plugin without one is not loaded.</summary>
    string Name { get; }

    /// <summary>What the plugin does.</summary>
    string Description { get; }

    /// <summary>Who wrote the plugin.</summary>
    string Author { get; }
}
