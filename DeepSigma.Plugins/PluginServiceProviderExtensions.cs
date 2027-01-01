using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.Loading;
using Microsoft.Extensions.DependencyInjection;

namespace DeepSigma.Plugins;

/// <summary>
/// Ways to get plugins registered with AddPlugins or AddPlugin.
/// </summary>
public static class PluginServiceProviderExtensions
{
    /// <summary>
    /// Gets the registered plugins that implement a contract, such as an interface defined by the application. Use
    /// <see cref="IPlugin"/> to get them all.
    /// </summary>
    /// <remarks>Asking the container for the contract directly also works, but this explains what is wrong if the contract
    /// was not shared, where the container would just return nothing.</remarks>
    /// <exception cref="InvalidOperationException">A plugin implements the contract, but it was not shared. See
    /// <see cref="Model.PluginRegistrationOptions.SharedContracts"/>.</exception>
    public static IReadOnlyList<T> GetPlugins<T>(this IServiceProvider services) where T : class =>
        PluginContracts.Select<T>(services.GetServices<IPlugin>());
}
