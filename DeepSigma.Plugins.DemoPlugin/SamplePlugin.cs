using DeepSigma.Plugins.Abstractions;

namespace DeepSigma.Plugins.DemoPlugin;

public class ExamplePlugin : Plugin, IExecutablePlugin
{
    public ExamplePlugin()
    {
        Id = new Guid("5b0f5a0e-3c55-4c0b-9d5c-0c8f0d6f7a11");
        Name = "Example Plugin";
        Description = "This is an example plugin for demonstration purposes.";
        Author = "DeepSigma LLC";
    }

    public Task ExecuteAsync(CancellationToken ct = default)
    {
        Console.WriteLine("Executing the Example Plugin...");
        return Task.CompletedTask;
    }
    
}