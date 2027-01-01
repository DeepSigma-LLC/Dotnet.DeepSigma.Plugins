using DeepSigma.Plugins.Abstractions;

namespace DeepSigma.Plugins.Loading;

/// <summary>
/// The plugin groups a manager has active, in the order they were loaded. Safe to use from several threads.
/// </summary>
internal sealed class ActivePluginGroups
{
    private readonly Lock _lock = new();
    private readonly List<LoadedPluginGroup> _groups = [];

    internal IReadOnlyList<IPlugin> Plugins => [.. Snapshot().SelectMany(g => g.Plugins)];

    internal IReadOnlyList<LoadedPluginGroup> Snapshot()
    {
        lock (_lock)
            return [.. _groups];
    }

    internal LoadedPluginGroup? FindByName(string name) => Find(g => g.Name, name);

    internal LoadedPluginGroup? FindByPath(string fullPath) => Find(g => g.AssemblyPath, fullPath);

    /// <summary>Adds a group, unless one with the same name is active.</summary>
    internal bool TryAdd(LoadedPluginGroup group)
    {
        lock (_lock)
        {
            if (FindByName(group.Name) is not null)
                return false;

            _groups.Add(group);
            return true;
        }
    }

    /// <summary>Adds a group in the place of those it replaces, so that the order does not change.</summary>
    internal void Replace(IReadOnlyList<LoadedPluginGroup> replaced, LoadedPluginGroup group)
    {
        lock (_lock)
        {
            int index = replaced.Count > 0 ? _groups.IndexOf(replaced[0]) : _groups.Count;
            _groups.Insert(index, group);
            _groups.RemoveAll(replaced.Contains);
        }
    }

    /// <summary>Removes a group. Returns false if another thread already did.</summary>
    internal bool Remove(LoadedPluginGroup group)
    {
        lock (_lock)
            return _groups.Remove(group);
    }

    private LoadedPluginGroup? Find(Func<LoadedPluginGroup, string> property, string value)
    {
        lock (_lock)
            return _groups.Find(g => string.Equals(property(g), value, StringComparison.OrdinalIgnoreCase));
    }
}
