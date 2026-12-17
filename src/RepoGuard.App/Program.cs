using System.IO;
using RepoGuard.Core.Cli;
using RepoGuard.Core.Logging;
using RepoGuard.Core.Settings;

namespace RepoGuard.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var options = CliOptions.Parse(args);
        var settings = new SettingsService();
        Log.Initialize(AppPaths.Logs, settings.Current.VerboseLogging);
        Log.Info("Program", $"RepoGuard started. Session log: {Log.FilePath ?? "(none)"}");

        try
        {
            if (options.Console)
            {
                return RunConsole(settings, options);
            }

            var failure = RunUi(settings);
            if (failure is null)
            {
                return 0;
            }

            Log.Error("Program", "The UI failed to start.", failure);
            Console.Out.WriteLine($"The UI failed to start: {failure.GetType().Name}: {failure.Message}");
            Console.Out.Write("Run in console mode? [y/N] ");
            var answer = Console.In.ReadLine()?.Trim().ToLowerInvariant();
            return answer is "y" or "yes" or "j" or "ja"
                ? RunConsole(settings, options with { Console = true })
                : 1;
        }
        finally
        {
            Log.Info("Program", "RepoGuard exiting.");
            Log.Shutdown();
        }
    }

    private static int RunConsole(ISettingsService settings, CliOptions options)
    {
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        var host = new ConsoleHost(settings, options, Console.In, Console.Out);
        return host.RunAsync(cts.Token).GetAwaiter().GetResult();
    }

    private static Exception? RunUi(ISettingsService settings)
    {
        try
        {
            var app = new App(settings);
            app.InitializeComponent();
            app.Run();
            return app.StartupFailure;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ex;
        }
    }
}
