namespace DeepSigma.Plugins.Loading;

/// <summary>
/// Temporary copies of plugin folders. Windows locks a DLL while it is loaded, so running a plugin from a copy leaves the
/// original free to be rebuilt.
/// </summary>
/// <remarks>Each instance has its own folder, marked by a file that it holds open. If the application crashes, the file is
/// released, and the next instance to start deletes the folder.</remarks>
internal sealed class PluginCopies : IDisposable
{
    private const string FolderPrefix = "DeepSigma.Plugins-";
    private const string InUseFile = "in-use";

    private readonly string _root;
    private readonly FileStream _inUse;
    private int _count;

    internal PluginCopies()
    {
        DeleteAbandoned();
        _root = Directory.CreateTempSubdirectory(FolderPrefix).FullName;
        _inUse = OpenInUseFile(_root, FileMode.CreateNew);
    }

    /// <summary>Copies the folder that contains a plugin assembly, and returns the path of the copied assembly.</summary>
    internal string Copy(string pluginPath)
    {
        string source = Path.GetDirectoryName(pluginPath)!;
        string target = Path.Combine(_root, (++_count).ToString());

        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        return Path.Combine(target, Path.GetFileName(pluginPath));
    }

    /// <summary>Deletes a copy made by <see cref="Copy"/>, as far as possible.</summary>
    internal static void Delete(string copiedPluginPath) => TryDelete(Path.GetDirectoryName(copiedPluginPath)!);

    /// <summary>Deletes every copy. Anything still locked is left for a later instance to delete.</summary>
    public void Dispose()
    {
        _inUse.Dispose();
        TryDeleteRoot(_root);
    }

    /// <summary>Stops using the folder but leaves it in place, because plugins in it are still in memory.</summary>
    internal void Abandon() => _inUse.Dispose();

    private static void DeleteAbandoned()
    {
        foreach (string root in Directory.GetDirectories(Path.GetTempPath(), FolderPrefix + "*"))
        {
            try
            {
                OpenInUseFile(root, FileMode.Open).Dispose(); // fails if another instance is using the folder
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            TryDeleteRoot(root);
        }
    }

    private static FileStream OpenInUseFile(string root, FileMode mode) =>
        new(Path.Combine(root, InUseFile), mode, FileAccess.ReadWrite, FileShare.None);

    private static void TryDeleteRoot(string root)
    {
        // The copies go first. If one cannot be deleted, the in-use file stays, so the folder is still recognized later.
        if (Directory.GetDirectories(root).All(TryDelete))
            TryDelete(root);
    }

    private static bool TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
