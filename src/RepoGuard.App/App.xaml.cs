using System.Windows;
using System.Windows.Threading;
using RepoGuard.App.ViewModels;
using RepoGuard.Core.Git;
using RepoGuard.Core.Logging;
using RepoGuard.Core.Settings;

namespace RepoGuard.App;

public partial class App : Application
{
    private readonly ISettingsService _settings;
    private MainViewModel? _viewModel;
    private bool _uiReady;

    public App() : this(new SettingsService())
    {
    }

    public App(ISettingsService settings)
    {
        _settings = settings;
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    public Exception? StartupFailure { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            ClonedRepo.CleanupStale();
            if (!_settings.Current.ShowDevConsole)
            {
                Services.ConsoleWindow.SetVisible(false);
            }

            _viewModel = new MainViewModel(_settings);
            var window = new MainWindow(_viewModel);
            window.ContentRendered += (_, _) =>
            {
                _uiReady = true;
                Log.Info("UI", "Main window rendered.");
            };
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _viewModel?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (!_uiReady)
        {
            Fail(e.Exception);
            return;
        }

        Log.Error("UI", "Unhandled UI exception", e.Exception);
        MessageBox.Show($"Unexpected error (details are in the session log):\n{e.Exception.Message}",
            "RepoGuard", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private void Fail(Exception ex)
    {
        StartupFailure ??= ex;
        Shutdown(1);
    }
}
