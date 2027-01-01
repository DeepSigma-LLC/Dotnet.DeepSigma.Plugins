
using DeepSigma.Plugins.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DeepSigma.Plugins.DemoPlugin;

public class SamplePluginLogger : Plugin, IExecutablePlugin
{
    private readonly ILogger<SamplePluginLogger>? _logger;

    // Used when the plugin is created without a service provider.
    public SamplePluginLogger() : this(null)
    {
    }

    // Used when the plugin is created through dependency injection.
    [ActivatorUtilitiesConstructor]
    public SamplePluginLogger(ILogger<SamplePluginLogger>? logger = null)
    {
        _logger = logger;
        Id = new Guid("c2a4f6d8-7e13-4b69-8f20-1d3e5a7b9c22");
        Name = "Sample Plugin Logger";
        Description = "This is another example plugin for demonstration purposes.";
        Author = "DeepSigma LLC";
    }

    public Task ExecuteAsync(CancellationToken ct = default)
    {
        _logger?.LogInformation("Wow!!! Executing the Sample Plugin 2...");
        return Task.CompletedTask;
    }
}