namespace DeepSigma.Plugins.Model;

/// <summary>
/// Describes what happened to each plugin assembly in a load operation.
/// </summary>
/// <param name="LoadedPaths">The full paths of the assemblies whose plugins are now active.</param>
/// <param name="DuplicatePaths">The full paths of the assemblies skipped because another version or copy of the same assembly is active.</param>
/// <param name="Failures">The assemblies that could not be loaded, and why.</param>
public sealed record PluginLoadResult(
    IReadOnlyList<string> LoadedPaths,
    IReadOnlyList<string> DuplicatePaths,
    IReadOnlyList<PluginLoadFailure> Failures);

/// <summary>
/// A plugin assembly that could not be loaded.
/// </summary>
/// <param name="Path">The path of the assembly.</param>
/// <param name="Exception">The error that stopped it from loading.</param>
public sealed record PluginLoadFailure(string Path, Exception Exception);
