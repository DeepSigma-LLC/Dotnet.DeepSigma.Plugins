using System.Collections.Concurrent;
using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.TestContracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeepSigma.Plugins.TestPlugin;

// The tests load this assembly from disk and cannot reference its types, so the two sides talk through .NET types
// registered by the test: a queue of events, a set of switches that make the plugins misbehave, and a scoped stream.
// Without those, each plugin falls back to a constructor without parameters, and does nothing.

public sealed class TestPluginOptions
{
    public int Value { get; set; } = 42;
}

/// <summary>Uses each kind of service an unloadable plugin is meant to support, and records its disposal.</summary>
public sealed class ServicesPlugin : Plugin, IExecutablePlugin, IAsyncDisposable
{
    private readonly ConcurrentQueue<string> _events = new();
    private readonly IReadOnlySet<string> _switches = new HashSet<string>();
    private readonly IServiceProvider? _services;
    private readonly IOptions<TestPluginOptions>? _options;
    private readonly ILogger<ServicesPlugin>? _logger;

    public ServicesPlugin()
    {
        Id = new Guid("11111111-1111-1111-1111-111111111111");
        Name = "Services Plugin";
        Author = "DeepSigma LLC";
    }

    public ServicesPlugin(
        ConcurrentQueue<string> events,
        IReadOnlySet<string> switches,
        IServiceProvider services,
        Stream scopedStream,
        [FromKeyedServices("greeting")] string greeting,
        IOptions<TestPluginOptions> options,
        ILogger<ServicesPlugin> logger) : this()
    {
        Description = greeting;
        _events = events;
        _switches = switches;
        _services = services;
        _options = options;
        _logger = logger;
        _events.Enqueue($"stream open: {scopedStream.CanRead}");
    }

    public Task ExecuteAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (_switches.Contains("ThrowInExecute"))
            throw new InvalidOperationException("Execute failed on purpose.");

        if (_services is null)
            return Task.CompletedTask;

        _logger!.LogInformation("Options value is {Value}", _options!.Value.Value);

        using IServiceScope scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ILogger<TestPluginOptions>>().LogInformation("Logged from a plugin scope");
        bool isNewStream = scope.ServiceProvider.GetRequiredService<Stream>() != _services.GetRequiredService<Stream>();
        _events.Enqueue($"scope has its own stream: {isNewStream}");
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _events.Enqueue("disposed");
        return _switches.Contains("ThrowInDispose")
            ? throw new InvalidOperationException("Dispose failed on purpose.")
            : ValueTask.CompletedTask;
    }
}

/// <summary>Created after <see cref="ServicesPlugin"/>, so a failure here must clean that one up.</summary>
public sealed class FailingPlugin : Plugin, IExecutablePlugin
{
    public FailingPlugin(IReadOnlySet<string> switches) : this()
    {
        if (switches.Contains("ThrowInConstructor"))
            throw new InvalidOperationException("Constructor failed on purpose.");
    }

    public FailingPlugin()
    {
        Id = new Guid("22222222-2222-2222-2222-222222222222");
        Name = "Failing Plugin";
        Description = "Fails when the test asks it to.";
        Author = "DeepSigma LLC";
    }

    public Task ExecuteAsync(CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>Implements a contract defined outside the plugin framework, as an application's own plugins would. It cannot be run.</summary>
public sealed class GreeterPlugin : Plugin, IGreeter
{
    public GreeterPlugin()
    {
        Id = new Guid("33333333-3333-3333-3333-333333333333");
        Name = "Greeter Plugin";
        Description = "Greets people.";
        Author = "DeepSigma LLC";
    }

    public GreeterPlugin(ILogger<GreeterPlugin> logger) : this() => logger.LogInformation("Created with a logger");

    public string Greet(string name) => $"Hello, {name}";
}
