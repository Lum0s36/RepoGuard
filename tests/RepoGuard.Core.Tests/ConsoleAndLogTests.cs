using RepoGuard.Core.Cli;
using RepoGuard.Core.Logging;
using RepoGuard.Core.Models;
using RepoGuard.Core.Settings;

namespace RepoGuard.Core.Tests;

[Collection("Log")]
public class ConsoleAndLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "repoguard-log-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Log.Shutdown();
        Log.ConsoleEnabled = true;
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public void Parses_console_flags_and_positional_url()
    {
        var o = CliOptions.Parse(["--console", "https://github.com/a/b", "--mode", "fork", "-y", "--install-tools", "--wat"]);

        Assert.True(o.Console);
        Assert.Equal("https://github.com/a/b", o.Url);
        Assert.Equal(RepoMode.ForkAndClone, o.Mode);
        Assert.True(o.Yes);
        Assert.True(o.InstallTools);
        Assert.Equal(["--wat"], o.Unknown);
    }

    [Fact]
    public void No_arguments_means_ui_mode()
    {
        var o = CliOptions.Parse([]);

        Assert.False(o.Console);
        Assert.Null(o.Url);
        Assert.Null(o.Mode);
    }

    [Fact]
    public async Task Help_prints_usage_and_exits_ok()
    {
        var output = new StringWriter();
        var host = new ConsoleHost(new SettingsService(_dir), CliOptions.Parse(["--help"]), new StringReader(""), output);

        var code = await host.RunAsync(CancellationToken.None);

        Assert.Equal(ConsoleHost.Ok, code);
        Assert.Contains("--console", output.ToString());
    }

    [Fact]
    public async Task Invalid_url_fails_after_prompting()
    {
        Log.ConsoleEnabled = false;
        var existing = Directory.CreateDirectory(Path.Combine(_dir, "src")).FullName;
        var settings = new SettingsService(_dir);
        settings.Current.SourcesFolder = existing;
        var output = new StringWriter();
        var host = new ConsoleHost(settings, CliOptions.Parse(["--console"]), new StringReader("nope\nstill nope\nx\n"), output);

        var code = await host.RunAsync(CancellationToken.None);

        Assert.Equal(ConsoleHost.Failed, code);
        Assert.Contains("Not a valid GitHub repository URL.", output.ToString());
    }

    [Fact]
    public void Verbose_switch_filters_live_without_new_file()
    {
        Log.ConsoleEnabled = false;
        Log.Initialize(_dir, verbose: true);
        var path = Log.FilePath!;

        Log.Verbose("T", "first-verbose");
        Log.VerboseEnabled = false;
        Log.Verbose("T", "hidden-verbose");
        Log.Info("T", "info-line");
        Log.VerboseEnabled = true;
        Log.Verbose("T", "second-verbose");

        Assert.Equal(path, Log.FilePath);
        Assert.Single(Directory.GetFiles(_dir));
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var text = new StreamReader(stream).ReadToEnd();
        Assert.Contains("first-verbose", text);
        Assert.DoesNotContain("hidden-verbose", text);
        Assert.Contains("info-line", text);
        Assert.Contains("second-verbose", text);
    }
}
