namespace DeepSigma.Plugins.Abstraction;

public abstract class Plugin : IPlugin
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Author { get; init; }
    public Exception? Execute()
    {
        try
        {
            OnExecute();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    protected abstract void OnExecute();
}
