
namespace DeepSigma.Plugins.Abstractions;

/// <summary>
/// Manages the plugins loaded and active within the application.   
/// </summary>
public interface IPluginManager
{
    /// <summary>
    /// Gets the currently active plugins.
    /// </summary>
    public IReadOnlyList<IPlugin> ActivePlugins { get; }
}
