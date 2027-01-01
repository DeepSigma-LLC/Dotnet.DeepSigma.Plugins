using DeepSigma.Plugins.Demo;

string command = args.FirstOrDefault() ?? "export";

switch (command)
{
    case "export":
        await ExportDemo.RunAsync();
        break;
    case "di":
        await DependencyInjectionDemo.RunAsync();
        break;
    case "watch":
        await WatchDemo.RunAsync();
        break;
    default:
        Console.WriteLine($"Unknown command: {command}");
        break;
}

if (args.Length == 0 || command is not ("export" or "di" or "watch"))
{
    Console.WriteLine("""

        Commands:
          export   Export a report with every exporter plugin (the default)
          di       Use dependency injection for the application and its plugins
          watch    Add, update and remove plugins while the demo is running
        """);
}
