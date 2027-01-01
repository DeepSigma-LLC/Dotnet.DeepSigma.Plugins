using DeepSigma.Plugins.Abstraction;
using Microsoft.Extensions.DependencyInjection;

namespace DeepSigma.Plugins.Model;

internal sealed class LoadedPluginGroup(
    string name,
    string assemblyPath,
    IReadOnlyList<IPlugin> plugins,
    IServiceScope? scope,
    PluginLoadContext loadContext) : IAsyncDisposable
{
    private IReadOnlyList<IPlugin>? _plugins = plugins;
    private IServiceScope? _scope = scope;
    private PluginLoadContext? _loadContext = loadContext;
    private int _disposed;
    public string Name { get; } = name;
    public string AssemblyPath { get; } = assemblyPath;

    /// <summary>The group's plugins. Empty once disposed, so a caller listing active plugins during an unload is safe.</summary>
    public IReadOnlyList<IPlugin> Plugins => _plugins ?? [];

    public bool IsUnloadable => _loadContext is { IsCollectible: true };

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;

        List<Exception> errors = [];

        foreach (var plugin in _plugins ?? [])
            await TryDisposeAsync(plugin, errors);

        await TryDisposeAsync(_scope, errors);

        var context = _loadContext;
        _plugins = null;
        _scope = null;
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