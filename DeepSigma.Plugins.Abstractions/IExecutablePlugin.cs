namespace DeepSigma.Plugins.Abstractions;

/// <summary>
/// A plugin that the application can run, such as a background job. Plugins that only provide an application's own
/// contract do not need this.
/// </summary>
public interface IExecutablePlugin : IPlugin
{
    /// <summary>
    /// Runs the plugin. Errors are thrown; use ExecuteAllAsync on a plugin manager to keep one plugin's error from
    /// stopping the others.
    /// </summary>
    /// <param name="ct">A token that asks the plugin to stop.</param>
    Task ExecuteAsync(CancellationToken ct = default);
}
