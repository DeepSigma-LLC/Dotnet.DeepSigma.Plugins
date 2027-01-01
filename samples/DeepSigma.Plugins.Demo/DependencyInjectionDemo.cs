using DeepSigma.Plugins.DemoContracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DeepSigma.Plugins.Demo;

/// <summary>Has plugins injected into an application class, and the application's logger injected into a plugin.</summary>
internal static class DependencyInjectionDemo
{
    internal static async Task RunAsync()
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddLogging(builder => builder.AddConsole())
            .AddPlugins(DemoData.PluginsFolder, DemoData.PluginPattern, new PluginRegistrationOptions
            {
                SharedContracts = [typeof(IReportExporter)]
            })
            .AddSingleton<ReportService>()
            .BuildServiceProvider();

        var reports = services.GetRequiredService<ReportService>();
        Console.WriteLine($"Available formats: {string.Join(", ", reports.Formats)}");
        Console.WriteLine(reports.Export("json", DemoData.Report));
    }

    /// <summary>An ordinary application class. It does not know that the exporters are plugins.</summary>
    private sealed class ReportService(IEnumerable<IReportExporter> exporters)
    {
        internal IEnumerable<string> Formats => exporters.Select(e => e.Format);

        internal string Export(string format, Report report) => exporters.First(e => e.Format == format).Export(report);
    }
}
