using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Xunit;

namespace DeepSigma.Plugins.Test.Tests;

public sealed class PluginFolderWatcher_Tests : IAsyncLifetime
{
    private readonly PluginFolder _folder = new();
    private readonly PluginFolder _elsewhere = new();
    private readonly PluginManagerHotReload _manager = new();
    private readonly ConcurrentQueue<PluginFolderChange> _changes = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _manager.DisposeAsync();
        _folder.Dispose();
        _elsewhere.Dispose();
    }

    [Fact]
    public async Task Watch_AddChangeAndDelete_KeepsPluginsUpToDate()
    {
        string a = _folder.AddGeneratedPlugin("A", "APlugin", "1.0", "A");
        await WatchAsync();
        Assert.Equal(["A 1.0"], Names()); // loaded before WatchAsync returns
        Assert.Equal([a], Assert.Single(_changes).LoadedPaths);

        string b = _folder.AddGeneratedPlugin("B", "BPlugin", "1.0", "B");
        await WaitForAsync("A 1.0", "B 1.0");

        GeneratedPlugin.Save(a, "APlugin", new Version(1, 1), ["A"]);
        await WaitForAsync("A 1.1", "B 1.0");

        File.Delete(a);
        await WaitForAsync("B 1.0");

        Directory.Delete(Path.GetDirectoryName(b)!, recursive: true);
        await WaitForAsync();
        await WaitForRemovedAsync(a, b);
        Assert.Empty(_changes.SelectMany(c => c.Failures));
    }

    [Fact]
    public async Task Watch_FolderMovedAway_RemovesPlugin()
    {
        string path = _folder.AddGeneratedPlugin("A", "APlugin", "1.0", "A");
        await WatchAsync();

        Directory.Move(Path.GetDirectoryName(path)!, Path.Combine(_elsewhere.Root, "A"));

        await WaitForAsync();
    }

    [Fact]
    public async Task Watch_NewerVersionInNewFolder_TakesOverUntilDeleted()
    {
        string v1 = _folder.AddGeneratedPlugin("v1", "ReportPlugin", "1.0", "Report");
        await WatchAsync();

        string v2 = _folder.AddGeneratedPlugin("v2", "ReportPlugin", "2.0", "Archive", "Report");
        await WaitForAsync("Archive 2.0", "Report 2.0");
        await WaitForRemovedAsync(v1);

        Directory.Delete(Path.GetDirectoryName(v2)!, recursive: true);
        await WaitForAsync("Report 1.0");
        await WaitForRemovedAsync(v1, v2);
    }

    [Fact]
    public async Task Watch_OlderVersionAdded_IsIgnored()
    {
        _folder.AddGeneratedPlugin("v2", "ReportPlugin", "2.0", "Report");
        await WatchAsync();

        _folder.AddGeneratedPlugin("v1", "ReportPlugin", "1.0", "Report");
        _folder.AddGeneratedPlugin("B", "BPlugin", "1.0", "B"); // shows when the folder has been read

        await WaitForAsync("Report 2.0", "B 1.0");
    }

    [Fact]
    public async Task Watch_BrokenVersion_KeepsWorkingOneAndReportsOnce()
    {
        _folder.AddGeneratedPlugin("v1", "ReportPlugin", "1.0", "Report");
        string v2 = _folder.AddGeneratedPlugin("v2", "ReportPlugin", "2.0", "Report");
        await WatchAsync();

        // Overwriting the active version with a broken one must not bring back the older one.
        await File.WriteAllTextAsync(v2, "This is not an assembly.", Ct);
        await EventuallyAsync(() => _changes.Any(c => c.Failures.Count > 0));
        Assert.Equal(["Report 2.0"], Names());

        _folder.AddGeneratedPlugin("B", "BPlugin", "1.0", "B");
        await WaitForAsync("Report 2.0", "B 1.0");
        Assert.Equal(v2, Assert.Single(_changes.SelectMany(c => c.Failures)).Path);

        GeneratedPlugin.Save(v2, "ReportPlugin", new Version(2, 1), ["Report"]);
        await WaitForAsync("Report 2.1", "B 1.0");
    }

    [Fact]
    public async Task Watch_DependencyChanges_ReloadsPlugin()
    {
        string path = _folder.AddGeneratedPlugin("A", "APlugin", "1.0", "A");
        await WatchAsync();

        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(path)!, "Dependency.dll"), "new", Ct);

        await EventuallyAsync(() => _changes.Count == 2);
        Assert.Equal([path], _changes.Last().LoadedPaths);
    }

    [Fact]
    public async Task Watch_FileStillBeingCopied_WaitsForIt()
    {
        await WatchAsync();
        string path = _folder.AddGeneratedPlugin("A", "APlugin", "1.0", "A");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await Task.Delay(1500, Ct);

        await WaitForAsync("A 1.0");
        Assert.Empty(_changes.SelectMany(c => c.Failures));
    }

    [Fact]
    public async Task Watch_SameAssemblyLoadedFromElsewhere_IsNotReplaced()
    {
        string outside = _elsewhere.AddGeneratedPlugin("v1", "ReportPlugin", "1.0", "Report");
        await _manager.ReloadPluginAsync(outside, Ct);

        _folder.AddGeneratedPlugin("v2", "ReportPlugin", "2.0", "Report");
        await WatchAsync();

        Assert.Equal(["Report 1.0"], Names());
    }

    [Fact]
    public async Task Watch_CallbackThrows_KeepsWatching()
    {
        await using PluginFolderWatcher watcher = await _manager.WatchAsync(
            _folder.Root, PluginFolder.SearchPattern, _ => throw new InvalidOperationException("Callback failed on purpose."), Ct);

        _folder.AddGeneratedPlugin("A", "APlugin", "1.0", "A");
        await WaitForAsync("A 1.0");
        _folder.AddGeneratedPlugin("B", "BPlugin", "1.0", "B");
        await WaitForAsync("A 1.0", "B 1.0");
    }

    [Fact]
    public async Task DisposeAsync_Watcher_StopsWatchingButKeepsPlugins()
    {
        _folder.AddGeneratedPlugin("A", "APlugin", "1.0", "A");
        PluginFolderWatcher watcher = await WatchAsync();

        await watcher.DisposeAsync();
        await watcher.DisposeAsync(); // safe to call twice
        _folder.AddGeneratedPlugin("B", "BPlugin", "1.0", "B");
        await Task.Delay(1500, Ct);

        Assert.Equal(["A 1.0"], Names());
    }

    [Fact]
    public async Task DisposeAsync_Manager_StopsWatcher()
    {
        _folder.AddGeneratedPlugin("A", "APlugin", "1.0", "A");
        await WatchAsync();

        await _manager.DisposeAsync();
        _folder.AddGeneratedPlugin("B", "BPlugin", "1.0", "B");
        await Task.Delay(1000, Ct);

        Assert.Empty(Names());
        Assert.Single(_changes);
        await Assert.ThrowsAsync<ObjectDisposedException>(WatchAsync);
    }

    [Fact]
    public async Task Watch_MissingFolder_Throws()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => _manager.WatchAsync(Path.Combine(_folder.Root, "Missing"), PluginFolder.SearchPattern, ct: Ct));
    }

    private Task<PluginFolderWatcher> WatchAsync() => _manager.WatchAsync(_folder.Root, PluginFolder.SearchPattern, _changes.Enqueue, Ct);

    /// <summary>Waits until exactly these plugins are active.</summary>
    private Task WaitForAsync(params string[] expected) => EventuallyAsync(() => Names().SequenceEqual(expected));

    /// <summary>Waits until exactly these paths have been reported as removed. The report comes after the old version has
    /// unloaded, which is later than the new one becomes active.</summary>
    private Task WaitForRemovedAsync(params string[] expected) =>
        EventuallyAsync(() => _changes.SelectMany(c => c.RemovedPaths).SequenceEqual(expected));

    private async Task EventuallyAsync(Func<bool> condition)
    {
        for (int i = 0; !condition(); i++)
        {
            Assert.True(i < 400, $"Timed out. Active: {string.Join(", ", Names())}. Failures: {string.Join(", ", _changes.SelectMany(c => c.Failures).Select(f => f.Exception.Message))}");
            await Task.Delay(50, Ct);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private List<string> Names() => [.. _manager.ActivePlugins.Select(p => p.Name)];
}
