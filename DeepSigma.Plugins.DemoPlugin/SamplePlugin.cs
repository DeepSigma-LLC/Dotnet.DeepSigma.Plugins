using DeepSigma.Plugins.Abstraction;

namespace DeepSigma.Plugins.DemoPlugin;

public class ExamplePlugin : Plugin
{
    public ExamplePlugin()
    {
        Id = Guid.NewGuid();
        Name = "Example Plugin";
        Description = "This is an example plugin for demonstration purposes.";
        Author = "DeepSigma LLC";
    }

    protected override void OnExecute()
    {
        Console.WriteLine("Executing the Example Plugin...");
    }
    
}