using DeepSigma.Plugins.Model;
using Microsoft.Extensions.Logging;

namespace DeepSigma.Plugins.Loading;

/// <summary>
/// Disposes loaded plugins and checks whether they really left memory.
/// </summary>
internal static class PluginUnloader
{
    private const int MaxAttempts = 10;

    /// <summary>
    /// Disposes a group and starts unloading its assembly, if it is unloadable. Errors are logged and returned.
    /// </summary>
    /// <returns>A reference for <see cref="WaitForUnloadAsync"/>, and the message of each disposal error. Messages are
    /// returned instead of exceptions because an exception can keep the plugin's code in memory.</returns>
    internal static async Task<(WeakReference Context, IReadOnlyList<string> Errors)> DisposeAsync(LoadedPluginGroup group, ILogger? logger)
    {
        WeakReference context = group.TrackUnload(); // must come before DisposeAsync clears the context
        try
        {
            await group.DisposeAsync();
            return (context, []);
        }
        catch (AggregateException ex)
        {
            logger?.LogError(ex, "Errors while disposing plugins from {Path}", group.AssemblyPath);
            return (context, [.. ex.InnerExceptions.Select(e => e.Message)]);
        }
    }

    /// <summary>
    /// Waits for an unloading assembly to leave memory and release its files.
    /// </summary>
    /// <returns>True if it did; false if something still references the plugins.</returns>
    /// <remarks>Always runs on another thread, so the caller's stack frames cannot keep the plugins alive.</remarks>
    internal static Task<bool> WaitForUnloadAsync(WeakReference context) => Task.Run(async () =>
    {
        for (int attempt = 0; context.IsAlive && attempt < MaxAttempts; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(20);

            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        if (context.IsAlive)
            return false;

        // The plugins are gone, but .NET may not have released their files yet. That takes one more collection, and matters
        // because callers go on to replace or delete the files.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        return true;
    });
}
