using DeepSigma.Plugins.Loading;
using Microsoft.Extensions.Logging;
using System.Reflection;

namespace DeepSigma.Plugins;

/// <summary>
/// Keeps the active plugins of a <see cref="PluginManagerHotReload"/> the same as the contents of a folder. Created by
/// <see cref="PluginManagerHotReload.WatchAsync"/>.
/// </summary>
/// <remarks>File system events can be lost, repeated or vague, so they are only used as a hint to look at the folder again.
/// Disposing this stops watching, but leaves the plugins active.</remarks>
public sealed class PluginFolderWatcher : IAsyncDisposable
{
    /// <summary>How long the folder must be quiet before it is read, as one build or copy causes many events.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(500);

    /// <summary>The longest to wait for quiet, in case something keeps writing to the folder.</summary>
    private static readonly TimeSpan MaxSettleTime = TimeSpan.FromSeconds(5);

    /// <summary>How often to read the folder when there are no events, in case some were lost.</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    /// <summary>How many times to try a file that is in use, which usually means it is still being copied.</summary>
    private const int MaxAttempts = 10;

    private readonly PluginManagerHotReload _manager;
    private readonly string _folder;
    private readonly string _searchPattern;
    private readonly Action<PluginFolderChange>? _onChange;
    private readonly ILogger? _logger;

    private readonly SemaphoreSlim _changed = new(0);
    private readonly CancellationTokenSource _stop = new();
    private FileSystemWatcher? _events;
    private volatile bool _areEventsBroken;
    private Task _loop = Task.CompletedTask;

    // Only used by one SynchronizeAsync call at a time.
    private readonly Dictionary<string, LoadedFile> _loaded = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _rejected = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _attempts = new(StringComparer.OrdinalIgnoreCase);
    private bool _isStarted;
    private bool _hasReadFailed;

    internal PluginFolderWatcher(PluginManagerHotReload manager, string folder, string searchPattern, Action<PluginFolderChange>? onChange, ILogger? logger)
    {
        _manager = manager;
        _folder = folder;
        _searchPattern = searchPattern;
        _onChange = onChange;
        _logger = logger;
    }

    /// <summary>What a file contained when it was loaded.</summary>
    private sealed record LoadedFile(string Contents, AssemblyName? Identity);

    /// <summary>Loads the plugins in the folder, then starts watching it.</summary>
    internal Task StartAsync(CancellationToken ct) => Task.Run(async () =>
    {
        ListenForEvents(); // before the first read, so that no change is missed in between
        await SynchronizeAsync(ct);
        _isStarted = true;
        _loop = Task.Run(() => WatchAsync(_stop.Token), CancellationToken.None);
    }, ct);

    /// <summary>
    /// Stops watching the folder, after finishing any change that is in progress. The plugins stay active.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _events?.Dispose();
        await _loop;
    }

    private async Task WatchAsync(CancellationToken stop)
    {
        try
        {
            while (true)
            {
                bool isRetry = _attempts.Count > 0;
                if (await _changed.WaitAsync(isRetry ? SettleTime : PollInterval, stop))
                    await WaitUntilQuietAsync(stop);

                if (_areEventsBroken)
                    ListenForEvents();

                // Not cancelled by stop: a change that has started is finished.
                await SynchronizeAsync(CancellationToken.None);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException) when (_manager.IsDisposed)
        {
        }
    }

    private async Task WaitUntilQuietAsync(CancellationToken stop)
    {
        long started = Environment.TickCount64;
        while (await _changed.WaitAsync(SettleTime, stop))
        {
            if (Environment.TickCount64 - started > MaxSettleTime.TotalMilliseconds)
                return;
        }
    }

    private void ListenForEvents()
    {
        _events?.Dispose();
        _events = null;
        _areEventsBroken = true;
        if (!Directory.Exists(_folder))
            return; // polling notices if it comes back

        var events = new FileSystemWatcher(_folder)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        events.Changed += (_, _) => SignalChange();
        events.Created += (_, _) => SignalChange();
        events.Deleted += (_, _) => SignalChange();
        events.Renamed += (_, _) => SignalChange();
        events.Error += (_, _) =>
        {
            _areEventsBroken = true;
            SignalChange();
        };

        _areEventsBroken = false;
        _events = events;
        try
        {
            events.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _areEventsBroken = true; // the folder went away again
        }
    }

    private void SignalChange()
    {
        if (_changed.CurrentCount == 0)
            _changed.Release();
    }

    /// <summary>
    /// Reads the folder, and adds, reloads and removes plugins to match it.
    /// </summary>
    private async Task SynchronizeAsync(CancellationToken ct)
    {
        List<string> loaded = [];
        List<PluginLoadFailure> failures = [];
        List<string> activeBefore = [.. _loaded.Keys.Where(_manager.IsActive)];

        try
        {
            IReadOnlyList<IReadOnlyList<string>> assemblies = PluginAssembly.FindVersions(_folder, _searchPattern, GetLoadedIdentity);
            foreach (IReadOnlyList<string> versions in assemblies)
                await UseNewestAsync(versions, loaded, failures, ct);

            await RemoveMissingAsync(assemblies.SelectMany(v => v).ToHashSet(StringComparer.OrdinalIgnoreCase), ct);
            _hasReadFailed = false;
        }
        catch (Exception ex) when (_isStarted && !_manager.IsDisposed)
        {
            // Files can disappear while the folder is being read. Try again soon, but only once, and after that when
            // something changes or at the next poll.
            _logger?.LogWarning(ex, "Could not read plugin folder {Folder}; it will be read again.", _folder);
            if (!_hasReadFailed)
                SignalChange();

            _hasReadFailed = true;
        }

        List<string> removed = [.. activeBefore.Where(path => !_manager.IsActive(path))];
        if (loaded.Count + removed.Count + failures.Count > 0)
            Report(new PluginFolderChange(loaded, removed, failures));
    }

    /// <summary>Makes the newest version that can be loaded the active one.</summary>
    private async Task UseNewestAsync(IReadOnlyList<string> versions, List<string> loaded, List<PluginLoadFailure> failures, CancellationToken ct)
    {
        foreach (string path in versions)
        {
            string contents = DescribeContents(path);
            bool isActive = _manager.IsActive(path);
            if (isActive && _loaded.GetValueOrDefault(path)?.Contents == contents)
                return;

            if (_rejected.GetValueOrDefault(path) != contents)
            {
                try
                {
                    AssemblyName? identity = PluginAssembly.ReadIdentity(path);
                    if (await _manager.ReloadAsync(path, canReplace: _loaded.ContainsKey, ct))
                    {
                        _loaded[path] = new LoadedFile(contents, identity);
                        _rejected.Remove(path);
                        _attempts.Remove(path);
                        loaded.Add(path);
                        return;
                    }
                }
                catch (Exception ex) when (!_manager.IsDisposed && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
                {
                    if (IsFileInUse(ex) && _attempts.GetValueOrDefault(path) < MaxAttempts)
                    {
                        _attempts[path] = _attempts.GetValueOrDefault(path) + 1;
                        return; // wait for this version instead of falling back to an older one
                    }

                    _logger?.LogError(ex, "Failed to load plugin {Path}", path);
                    failures.Add(new PluginLoadFailure(path, ex));
                }

                // Do not try again until the files change.
                _rejected[path] = contents;
                _attempts.Remove(path);
            }

            if (isActive)
                return; // what was loaded from this path before is still active, and newer than the remaining versions
        }
    }

    private async Task RemoveMissingAsync(HashSet<string> present, CancellationToken ct)
    {
        foreach (string path in _loaded.Keys.Where(path => !present.Contains(path)).ToList())
        {
            if (_manager.IsActive(path))
                await _manager.ReloadAsync(path, canReplace: null, ct); // unloads it, as the file is gone

            _loaded.Remove(path);
        }

        foreach (string path in _rejected.Keys.Concat(_attempts.Keys).Where(path => !present.Contains(path)).ToList())
        {
            _rejected.Remove(path);
            _attempts.Remove(path);
        }
    }

    private void Report(PluginFolderChange change)
    {
        try
        {
            _onChange?.Invoke(change);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "The callback for changes in plugin folder {Folder} failed.", _folder);
        }
    }

    /// <summary>A file that is being overwritten cannot be read, so its place is kept by what was loaded from it.</summary>
    private AssemblyName? GetLoadedIdentity(string path) => _manager.IsActive(path) ? _loaded.GetValueOrDefault(path)?.Identity : null;

    /// <summary>Describes every file in a plugin's folder, as a change to a dependency must reload the plugin too.</summary>
    private static string DescribeContents(string pluginPath) => string.Join('\n', new DirectoryInfo(Path.GetDirectoryName(pluginPath)!)
        .EnumerateFiles("*", SearchOption.AllDirectories)
        .Select(file => $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}")
        .Order(StringComparer.Ordinal));

    private static bool IsFileInUse(Exception ex) =>
        ex is UnauthorizedAccessException or (IOException and not FileNotFoundException and not FileLoadException);
}
