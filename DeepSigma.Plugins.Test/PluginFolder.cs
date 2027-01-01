namespace DeepSigma.Plugins.Test;

/// <summary>
/// A temporary plugins root for one test, filled with copies of the demo plugin or deliberately bad files.
/// </summary>
internal sealed class PluginFolder : IDisposable
{
    internal const string SearchPattern = "*Plugin.dll";
    private const string DemoPluginFile = "DeepSigma.Plugins.DemoPlugin.dll";
    private static readonly string DemoPluginSource = Path.Combine(AppContext.BaseDirectory, "TestPlugins", "DemoPlugin");

    private static readonly string AllRoots = Path.Combine(AppContext.BaseDirectory, "TestRuns");

    static PluginFolder()
    {
        // Windows keeps loaded DLLs locked until their context unloads, so clear what earlier runs left behind.
        if (!Directory.Exists(AllRoots)) return;
        foreach (string directory in Directory.GetDirectories(AllRoots))
            TryDelete(directory);
    }

    internal string Root { get; } = Directory.CreateDirectory(Path.Combine(AllRoots, Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>The demo plugin as built, for restoring or overwriting a copy.</summary>
    internal static string OriginalDemoPlugin { get; } = Path.Combine(DemoPluginSource, DemoPluginFile);

    /// <summary>Copies the demo plugin and its dependencies into a subfolder and returns the plugin's path.</summary>
    internal string AddDemoPlugin(string folder = "Demo")
    {
        string directory = Directory.CreateDirectory(Path.Combine(Root, folder)).FullName;
        foreach (string file in Directory.GetFiles(DemoPluginSource))
            File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));

        return Path.Combine(directory, DemoPluginFile);
    }

    /// <summary>Adds a file that matches the search pattern but is not a valid assembly.</summary>
    internal string AddCorruptPlugin(string folder = "Corrupt")
    {
        string path = Path.Combine(Directory.CreateDirectory(Path.Combine(Root, folder)).FullName, "CorruptPlugin.dll");
        File.WriteAllText(path, "This is not an assembly.");
        return path;
    }

    /// <summary>Adds a valid assembly that contains no concrete plugins.</summary>
    internal string AddAssemblyWithoutPlugins(string folder = "Empty")
    {
        string path = Path.Combine(Directory.CreateDirectory(Path.Combine(Root, folder)).FullName, "EmptyPlugin.dll");
        File.Copy(typeof(PluginManager).Assembly.Location, path);
        return path;
    }

    public void Dispose() => TryDelete(Root);

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still locked by a loaded plugin; the next run removes it.
        }
    }
}
