
using DeepSigma.Plugins.Abstraction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DeepSigma.Plugins.DemoPlugin;

public class SamplePluginLogger : Plugin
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
        Id = Guid.NewGuid();
        Name = "Sample Plugin Logger";
        Description = "This is another example plugin for demonstration purposes.";
        Author = "DeepSigma LLC";
    }

    protected override void OnExecute()
    {
        _logger?.LogInformation("Wow!!! Executing the Sample Plugin 2...");
    }
}