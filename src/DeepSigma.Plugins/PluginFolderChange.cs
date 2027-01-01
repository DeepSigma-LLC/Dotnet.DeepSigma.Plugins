namespace DeepSigma.Plugins;

/// <summary>
/// Describes how the active plugins changed after something changed in a watched folder.
/// </summary>
/// <param name="LoadedPaths">The full paths of the assemblies that were added, or reloaded because they changed.</param>
/// <param name="RemovedPaths">The full paths of the assemblies that are no longer active, because they were deleted or
/// another version took over.</param>
/// <param name="Failures">The assemblies that could not be loaded, and why. Each is reported once, until it changes.</param>
public sealed record PluginFolderChange(
    IReadOnlyList<string> LoadedPaths,
    IReadOnlyList<string> RemovedPaths,
    IReadOnlyList<PluginLoadFailure> Failures);
