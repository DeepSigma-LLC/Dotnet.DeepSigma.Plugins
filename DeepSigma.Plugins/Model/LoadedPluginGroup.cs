using DeepSigma.Plugins.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace DeepSigma.Plugins.Model;

/// <summary>
/// The plugins created from one assembly, with everything that must be cleaned up when they go.
/// </summary>
/// <remarks>It exists before its plugins do, so a failure while creating them is cleaned up by the same
/// <see cref="DisposeAsync"/> as a normal unload.</remarks>
internal sealed class LoadedPluginGroup(string name, string assemblyPath, PluginLoadContext loadContext) : IAsyncDisposable
{
    private List<IPlugin>? _plugins = [];
    private PluginLoadContext? _loadContext = loadContext;
    private int _disposed;

    /// <summary>Identifies the plugins. See <see cref="Loading.PluginAssembly.Name"/>.</summary>
    public string Name { get; } = name;
    public string AssemblyPath { get; } = assemblyPath;

    /// <summary>The group's plugins. Empty once disposed, so a caller listing active plugins during an unload is safe.</summary>
    public IReadOnlyList<IPlugin> Plugins => _plugins ?? [];

    /// <summary>The service scope shared by the plugins, if there is one.</summary>
    internal IServiceScope? Scope { get; set; }

    /// <summary>The temporary copy the plugins were loaded from, or null if they were loaded from the original.</summary>
    internal string? CopiedPath { get; set; }

    public bool IsUnloadable => _loadContext is { IsCollectible: true };

    /// <summary>Adds a plugin. Only for use while the group is being created, before other threads can see it.</summary>
    internal void Add(IPlugin plugin) => _plugins!.Add(plugin);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;

        List<Exception> errors = [];

        foreach (var plugin in _plugins ?? [])
            await TryDisposeAsync(plugin, errors);

        await TryDisposeAsync(Scope, errors);

        var context = _loadContext;
        _plugins = null;
        Scope = null;
        _loadContext = null;

        if (context is { IsCollectible: true })
            context.Unload();

        if (errors.Count > 0)
            throw new AggregateException($"Errors while unloading '{AssemblyPath}'.", errors);
    }

    private static async ValueTask TryDisposeAsync(object? value, List<Exception> errors)
    {
        try
        {
            await DisposeObjectAsync(value);
        }
        catch (Exception ex)
        {
            errors.Add(ex);
        }
    }

    internal static async ValueTask DisposeObjectAsync(object? value)
    {
        if (value is IAsyncDisposable asyncDisposable)
            await asyncDisposable.DisposeAsync();
        else if (value is IDisposable disposable)
            disposable.Dispose();
    }

    internal WeakReference TrackUnload() => new(_loadContext, trackResurrection: true);
}