namespace DeepSigma.Plugins.Test;

/// <summary>
/// A temporary plugins root for one test, filled with copies of the demo plugin or deliberately bad files.
/// </summary>
internal sealed class PluginFolder : IDisposable
{
    internal const string SearchPattern = "*Plugin.dll";
    private const string DemoPluginFile = "DeepSigma.Plugins.DemoPlugin.dll";
    private const string TestPluginFile = "DeepSigma.Plugins.TestPlugin.dll";
    private static readonly string PluginSources = Path.Combine(AppContext.BaseDirectory, "TestPlugins");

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
    internal static string OriginalDemoPlugin { get; } = Path.Combine(PluginSources, "DemoPlugin", DemoPluginFile);

    /// <summary>The test plugin as built, for overwriting a copy.</summary>
    internal static string OriginalTestPlugin { get; } = Path.Combine(PluginSources, "TestPlugin", TestPluginFile);

    /// <summary>Copies the demo plugin and its dependencies into a subfolder and returns the plugin's path.</summary>
    internal string AddDemoPlugin(string folder = "Demo") => AddPlugin(OriginalDemoPlugin, folder);

    /// <summary>Copies the test plugin, which needs the services registered by its tests, and returns its path.</summary>
    internal string AddTestPlugin(string folder = "Test") => AddPlugin(OriginalTestPlugin, folder);

    /// <summary>Generates a plugin assembly with the given name, version and plugin classes, and returns its path.</summary>
    internal string AddGeneratedPlugin(string folder, string assemblyName, string version, params string[] pluginClasses)
    {
        string path = Path.Combine(Directory.CreateDirectory(Path.Combine(Root, folder)).FullName, assemblyName + ".dll");
        GeneratedPlugin.Save(path, assemblyName, Version.Parse(version), pluginClasses);
        return path;
    }

    private string AddPlugin(string original, string folder)
    {
        string directory = Directory.CreateDirectory(Path.Combine(Root, folder)).FullName;
        foreach (string file in Directory.GetFiles(Path.GetDirectoryName(original)!))
            File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));

        return Path.Combine(directory, Path.GetFileName(original));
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
