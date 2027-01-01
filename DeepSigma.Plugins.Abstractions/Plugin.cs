namespace DeepSigma.Plugins.Abstractions;

/// <summary>
/// A base class for plugins that holds the plugin's details. Set them in the constructor.
/// </summary>
public abstract class Plugin : IPlugin
{
    /// <inheritdoc/>
    public required Guid Id { get; init; }

    /// <inheritdoc/>
    public required string Name { get; init; }

    /// <inheritdoc/>
    public required string Description { get; init; }

    /// <inheritdoc/>
    public required string Author { get; init; }

    /// <inheritdoc/>
    public abstract Task ExecuteAsync(CancellationToken ct = default);
}
