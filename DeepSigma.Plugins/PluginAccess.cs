
using DeepSigma.Plugins.Abstraction;
using DeepSigma.Plugins.Loading;
using Microsoft.Extensions.DependencyInjection;

namespace DeepSigma.Plugins;

/// <summary>
/// Provides easy access to registered plugin services.
/// </summary>
/// <remarks>Retrieves plugins through the supplied service provider.</remarks>
public static class PluginAccess
{
    public static IEnumerable<IPlugin> GetAllPlugins(IServiceProvider serviceProvider) => serviceProvider.GetServices<IPlugin>();

    /// <summary>
    /// Gets the registered plugins that implement a contract, such as an interface defined by the application.
    /// </summary>
    /// <exception cref="InvalidOperationException">A plugin implements the contract, but it was not passed to AddPlugins
    /// as a shared contract.</exception>
    public static IReadOnlyList<T> GetPlugins<T>(IServiceProvider serviceProvider) where T : class =>
        PluginContracts.Select<T>(serviceProvider.GetServices<IPlugin>());

    public static IPlugin? GetFirstOrDefault(IServiceProvider serviceProvider, Func<IPlugin, bool> selector) => serviceProvider.GetServices<IPlugin>().Where(selector).FirstOrDefault();
}
