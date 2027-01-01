
using DeepSigma.Plugins.Abstraction;
using Microsoft.Extensions.DependencyInjection;

namespace DeepSigma.Plugins;

/// <summary>
/// Provides easy access to registered plugin services.
/// </summary>
/// <remarks>Retrieves plugins through the supplied service provider.</remarks>
public static class PluginAccess
{
    public static IEnumerable<IPlugin> GetAllPlugins(IServiceProvider serviceProvider) => serviceProvider.GetServices<IPlugin>();
    public static IPlugin? GetFirstOrDefault(IServiceProvider serviceProvider, Func<IPlugin, bool> selector) => serviceProvider.GetServices<IPlugin>().Where(selector).FirstOrDefault();
}
