using DeepSigma.Plugins.Abstraction;
using DeepSigma.Plugins.Model;
using Microsoft.Extensions.DependencyInjection;

namespace DeepSigma.Plugins.Loading;

/// <summary>
/// Creates plugin instances, with or without a service provider.
/// </summary>
internal static class PluginActivator
{
    /// <summary>
    /// Creates a plugin. Constructor arguments come from the service provider; without one, the plugin needs a
    /// parameterless constructor.
    /// </summary>
    internal static IPlugin Create(Type pluginType, IServiceProvider? services) =>
        (IPlugin)(services is null
            ? Activator.CreateInstance(pluginType)!
            : ActivatorUtilities.CreateInstance(services, pluginType));

    /// <summary>
    /// Creates every plugin in an assembly. They share one service scope, which lives until the group is disposed.
    /// </summary>
    /// <remarks>If any plugin cannot be created, the others are disposed and the assembly is unloaded.</remarks>
    internal static async Task<LoadedPluginGroup> CreateGroupAsync(PluginAssembly assembly, IServiceProvider? services, CancellationToken ct = default)
    {
        var plugins = new List<IPlugin>();
        IServiceScope? scope = null;

        try
        {
            string name = assembly.Name;

            if (services is not null && assembly.LoadContext.IsCollectible)
                scope = new PluginServices(services, assembly.LoadContext);
            else
                scope = services?.GetService<IServiceScopeFactory>()?.CreateAsyncScope(); // custom providers may not support scopes

            IServiceProvider? pluginServices = scope?.ServiceProvider ?? services;

            foreach (Type type in assembly.PluginTypes)
            {
                ct.ThrowIfCancellationRequested();
                plugins.Add(Create(type, pluginServices));
            }

            return new LoadedPluginGroup(name, assembly.Path, plugins, scope, assembly.LoadContext);
        }
        catch
        {
            // Keep the original error: a plugin that also fails to dispose must not hide it.
            foreach (IPlugin plugin in plugins)
                await TryDisposeAsync(plugin).ConfigureAwait(false);

            await TryDisposeAsync(scope).ConfigureAwait(false);
            assembly.Unload();
            throw;
        }
    }

    private static async ValueTask TryDisposeAsync(object? value)
    {
        try
        {
            await LoadedPluginGroup.DisposeObjectAsync(value).ConfigureAwait(false);
        }
        catch
        {
        }
    }
}
