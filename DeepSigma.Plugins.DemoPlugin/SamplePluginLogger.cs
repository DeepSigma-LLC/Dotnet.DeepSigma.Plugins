
using DeepSigma.Plugins.Abstraction;
using Microsoft.Extensions.Logging;

namespace DeepSigma.Plugins.DemoPlugin;

public class SamplePluginLogger : Plugin
{
    private readonly ILogger<SamplePluginLogger>? _logger;

    public SamplePluginLogger(ILogger<SamplePluginLogger>? logger = null)
    {
        _logger = logger;
    }

    public SamplePluginLogger()
    {
        Id = Guid.NewGuid();
        Name = "Sample Plugin Logger";
        Description = "This is another example plugin for demonstration purposes.";
        Author = "DeepSigma LLC";
    }

    protected override void OnExecute()
    {
        //_logger?.LogInformation("Wow!!! Executing the Sample Plugin 2...");
    }
}