namespace DeepSigma.Plugins.Abstraction;

public interface IPlugin
{
    public Guid Id { get; init; }
    public string Name { get; init; }
    public string Description { get; init; }
    public string Author { get; init; }

    public Exception? Execute();
}
