using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Loading;

namespace DeepSigma.Plugins;

/// <summary>
/// Ways to use the active plugins of any plugin manager.
/// </summary>
public static class PluginManagerExtensions
{
    /// <summary>
    /// Gets the active plugins that implement a contract, such as an interface defined by the application.
    /// </summary>
    /// <typeparam name="T">The contract. Its assembly must be shared with the plugins; see
    /// <see cref="PluginLoadOptions.SharedContracts"/>.</typeparam>
    /// <exception cref="InvalidOperationException">A plugin implements the contract, but it was not shared.</exception>
    public static IReadOnlyList<T> GetPlugins<T>(this IPluginManager manager) where T : class =>
        PluginContracts.Select<T>(manager.ActivePlugins);

    /// <summary>
    /// Runs every active <see cref="IExecutablePlugin"/>, one at a time and in the order they were loaded. A plugin that throws does not stop the others.
    /// Other plugins are left out.
    /// </summary>
    /// <param name="manager">The manager whose plugins to run.</param>
    /// <param name="ct">A token that stops the run. It is also passed to each plugin.</param>
    /// <returns>The outcome of each plugin that was run.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static async Task<IReadOnlyList<PluginExecutionResult>> ExecuteAllAsync(this IPluginManager manager, CancellationToken ct = default)
    {
        List<PluginExecutionResult> results = [];
        foreach (IExecutablePlugin plugin in manager.GetPlugins<IExecutablePlugin>())
        {
            ct.ThrowIfCancellationRequested();
            Exception? error = null;
            try
            {
                await plugin.ExecuteAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                error = ex;
            }

            results.Add(new PluginExecutionResult(plugin.Id, plugin.Name, error));
        }

        return results;
    }
}
