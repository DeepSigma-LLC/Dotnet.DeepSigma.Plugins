namespace DeepSigma.Plugins.DemoContracts;

/// <summary>
/// The demo application's own contract: a plugin that turns a report into text in some format.
/// </summary>
public interface IReportExporter
{
    /// <summary>The name of the format, such as "csv".</summary>
    string Format { get; }

    string Export(Report report);
}

public sealed record Report(string Title, IReadOnlyList<ReportLine> Lines);

public sealed record ReportLine(string Item, decimal Amount);
