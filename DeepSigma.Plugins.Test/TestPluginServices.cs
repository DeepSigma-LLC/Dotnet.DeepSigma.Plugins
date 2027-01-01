using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;

namespace DeepSigma.Plugins.Test;

internal static class TestPluginServices
{
    /// <summary>Registers the services the test plugin needs.</summary>
    /// <param name="events">Receives what the plugins report.</param>
    /// <param name="switches">Makes the plugins misbehave: ThrowInConstructor, ThrowInExecute or ThrowInDispose.</param>
    internal static IServiceCollection AddTestPluginServices(this IServiceCollection services, ConcurrentQueue<string> events, IReadOnlySet<string> switches) =>
        services
            .AddSingleton(events)
            .AddSingleton(switches)
            .AddScoped<Stream>(_ => new MemoryStream())
            .AddKeyedSingleton("greeting", "Hello");
}
