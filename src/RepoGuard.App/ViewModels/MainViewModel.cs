using RepoGuard.App.Mvvm;
using RepoGuard.App.Services;
using RepoGuard.Core.Settings;

namespace RepoGuard.App.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    public MainViewModel(ISettingsService settings)
    {
        Scan = new ScanViewModel(settings, new WpfInstallConsent(), new WpfUserDialogs());
        Settings = new SettingsViewModel(settings);
    }

    public ScanViewModel Scan { get; }
    public SettingsViewModel Settings { get; }

    public void Dispose() => Scan.Dispose();
}
