using System.Text.Json;
using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.DemoContracts;
using Microsoft.Extensions.Logging;

namespace DeepSigma.Plugins.DemoJsonPlugin;

/// <summary>A plugin that logs if the application uses dependency injection, and works without it too.</summary>
public class JsonExporter : Plugin, IReportExporter
{
    private readonly ILogger<JsonExporter>? _logger;

    /// <summary>Used when the application does not use dependency injection.</summary>
    public JsonExporter()
    {
        Id = new Guid("91d6e2b8-0c47-4f6a-b1a5-2e7d3c9f4a44");
        Name = "JSON exporter";
        Description = "Exports a report as JSON.";
        Author = "DeepSigma LLC";
    }

    /// <summary>Used when it does, and has registered logging.</summary>
    public JsonExporter(ILogger<JsonExporter> logger) : this()
    {
        _logger = logger;
    }

    public string Format => "json";

    public string Export(Report report)
    {
        _logger?.LogInformation("Exporting {Count} lines as JSON", report.Lines.Count);
        return JsonSerializer.Serialize(report);
    }
}
