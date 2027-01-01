namespace DeepSigma.Plugins.Model;

/// <summary>
/// The outcome of unloading a plugin assembly.
/// </summary>
/// <param name="Status">What happened to the assembly.</param>
/// <param name="DisposeErrors">The message of each error thrown while disposing the plugins. These do not stop the unload.</param>
public sealed record PluginUnloadResult(PluginUnloadStatus Status, IReadOnlyList<string> DisposeErrors);

/// <summary>
/// What happened when a plugin assembly was asked to unload.
/// </summary>
public enum PluginUnloadStatus
{
    /// <summary>The plugins were disposed and have left memory.</summary>
    Unloaded,

    /// <summary>The plugins were disposed and are no longer active, but something still references them, so they remain
    /// in memory. Common causes are a plugin held by the application, static state, and JSON serialization of the
    /// plugin's own types.</summary>
    StillReferenced,

    /// <summary>The plugins were not loaded as unloadable. They are unchanged and still active.</summary>
    NotUnloadable,

    /// <summary>No active plugins were loaded from the path.</summary>
    NotFound,
}
