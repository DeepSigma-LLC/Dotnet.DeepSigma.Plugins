using DeepSigma.Plugins.Abstractions;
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
        var group = new LoadedPluginGroup(assembly.Name, assembly.Path, assembly.LoadContext);
        try
        {
            if (assembly.PluginTypes.Count == 0)
                throw new InvalidOperationException($"No IPlugin implementations found in '{assembly.Path}'.");

            group.Scope = CreateScope(assembly, services);
            IServiceProvider? pluginServices = group.Scope?.ServiceProvider ?? services;

            foreach (Type type in assembly.PluginTypes)
            {
                ct.ThrowIfCancellationRequested();
                group.Add(Create(type, pluginServices));
            }

            return group;
        }
        catch
        {
            try
            {
                await group.DisposeAsync().ConfigureAwait(false);
            }
            catch (AggregateException)
            {
                // Keep the original error: a plugin that also fails to dispose must not hide it.
            }

            throw;
        }
    }

    private static IServiceScope? CreateScope(PluginAssembly assembly, IServiceProvider? services)
    {
        if (services is not null && assembly.LoadContext.IsCollectible)
            return new PluginServices(services, assembly.LoadContext);

        return services?.GetService<IServiceScopeFactory>()?.CreateAsyncScope(); // custom providers may not support scopes
    }
}
