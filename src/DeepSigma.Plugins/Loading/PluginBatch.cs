using Microsoft.Extensions.Logging;

namespace DeepSigma.Plugins.Loading;

/// <summary>
/// Loads many plugin assemblies and collects what happened to each.
/// </summary>
/// <remarks>Finding and opening assemblies and running plugin constructors are blocking work, so it all happens off the
/// caller's thread.</remarks>
/// <param name="load">Loads one assembly. Returns false if it is a duplicate.</param>
/// <param name="isDisposed">Whether the manager has been disposed, which ends the batch with an exception.</param>
/// <param name="logger">Receives failures, if there is a logger.</param>
internal sealed class PluginBatch(Func<string, Task<bool>> load, Func<bool> isDisposed, ILogger? logger)
{
    internal Task<PluginLoadResult> LoadFolderAsync(string pluginsRootPath, string searchPattern, CancellationToken ct) => Task.Run(() =>
    {
        if (!Directory.Exists(pluginsRootPath))
            logger?.LogWarning("Plugin folder {Folder} does not exist; no plugins were loaded from it.", pluginsRootPath);

        return LoadEachAsync(PluginAssembly.FindPaths(pluginsRootPath, searchPattern), ct);
    }, ct);

    internal Task<PluginLoadResult> LoadPathsAsync(IEnumerable<string> paths, CancellationToken ct) =>
        Task.Run(() => LoadEachAsync(paths, ct), ct);

    private async Task<PluginLoadResult> LoadEachAsync(IEnumerable<string> paths, CancellationToken ct)
    {
        List<string> loaded = [];
        List<string> duplicates = [];
        List<PluginLoadFailure> failures = [];

        foreach (string path in paths)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                (await load(path) ? loaded : duplicates).Add(Path.GetFullPath(path));
            }
            catch (Exception ex) when (!isDisposed() && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
            {
                logger?.LogError(ex, "Failed to load plugin {Path}", path);
                failures.Add(new PluginLoadFailure(path, ex));
            }
        }

        return new PluginLoadResult(loaded, duplicates, failures);
    }
}
