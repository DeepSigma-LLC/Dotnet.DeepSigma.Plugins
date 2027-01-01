using System.Globalization;
using DeepSigma.Plugins.Abstractions;
using DeepSigma.Plugins.DemoContracts;

namespace DeepSigma.Plugins.DemoCsvPlugin;

/// <summary>The simplest kind of plugin: no services, and a constructor without parameters.</summary>
public class CsvExporter : Plugin, IReportExporter
{
    public CsvExporter()
    {
        Id = new Guid("3a0f7c1e-52d4-4d0e-9a53-6f0c8b1d2e33");
        Name = "CSV exporter";
        Description = "Exports a report as comma-separated values.";
        Author = "DeepSigma LLC";
    }

    public string Format => "csv";

    public string Export(Report report) => string.Join(Environment.NewLine,
        report.Lines
            .Select(line => string.Create(CultureInfo.InvariantCulture, $"{line.Item},{line.Amount}"))
            .Prepend("Item,Amount"));
}
