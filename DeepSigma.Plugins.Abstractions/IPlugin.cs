namespace DeepSigma.Plugins.Abstractions;

/// <summary>
/// A plugin that can be loaded into an application.
/// </summary>
public interface IPlugin
{
    /// <summary>
    /// Identifies the plugin. It must be the same every time the plugin is created, so use a fixed value and not
    /// <see cref="Guid.NewGuid"/>.
    /// </summary>
    Guid Id { get; }

    /// <summary>The plugin's display name.</summary>
    string Name { get; }

    /// <summary>What the plugin does.</summary>
    string Description { get; }

    /// <summary>Who wrote the plugin.</summary>
    string Author { get; }

    /// <summary>
    /// Runs the plugin. Errors are thrown; use ExecuteAllAsync on a plugin manager to keep one plugin's error from
    /// stopping the others.
    /// </summary>
    /// <param name="ct">A token that asks the plugin to stop.</param>
    Task ExecuteAsync(CancellationToken ct = default);
}
