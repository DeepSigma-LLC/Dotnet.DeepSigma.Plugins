namespace DeepSigma.Plugins.Abstractions;

/// <summary>
/// A base class for plugins that holds the plugin's details. Set them in the constructor.
/// </summary>
/// <remarks>A plugin without an <see cref="Id"/> and a <see cref="Name"/> is not loaded.</remarks>
public abstract class Plugin : IPlugin
{
    /// <inheritdoc/>
    public Guid Id { get; init; }

    /// <inheritdoc/>
    public string Name { get; init; } = "";

    /// <inheritdoc/>
    public string Description { get; init; } = "";

    /// <inheritdoc/>
    public string Author { get; init; } = "";
}
