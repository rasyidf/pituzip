using System.Diagnostics;

using PituZip.CommandLine;

LocalizationService.Current.Register(typeof(Program).Assembly);
if (args.Length == 0 || CommandLineApp.IsCommand(args))
{
    return CommandLineApp.RunInTerminal(args.Length == 0 ? ["help"] : args);
}

// Files, and options such as --compress, are for the app.
string app = Path.Combine(AppContext.BaseDirectory, "PituZip.exe");
if (!File.Exists(app))
{
    Console.Error.WriteLine($"pituzip: {app} is missing.");
    return CommandLineApp.Failed;
}

using Process? process = Process.Start(new ProcessStartInfo(app, args));
return CommandLineApp.Succeeded;