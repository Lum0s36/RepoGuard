using System.IO;
using Microsoft.Win32;
using RepoGuard.App.Mvvm;
using RepoGuard.App.Services;
using RepoGuard.Core.Settings;

namespace RepoGuard.App.ViewModels;

public sealed class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private string _sourcesFolder;
    private string _visualStudioPath;
    private string _gitHubToken;
    private string _status = "";

    public SettingsViewModel(ISettingsService settings)
    {
        _settings = settings;
        _sourcesFolder = settings.Current.SourcesFolder;
        _visualStudioPath = settings.Current.VisualStudioPath;
        _gitHubToken = TokenProtector.Unprotect(settings.Current.ProtectedGitHubToken);

        if (string.IsNullOrEmpty(_visualStudioPath))
        {
            _visualStudioPath = DetectVisualStudio();
        }

        BrowseSourcesCommand = new RelayCommand(BrowseSources);
        BrowseVisualStudioCommand = new RelayCommand(BrowseVisualStudio);
        SaveCommand = new RelayCommand(Save, () => IsValid);
    }

    public string SourcesFolder
    {
        get => _sourcesFolder;
        set
        {
            if (Set(ref _sourcesFolder, value))
            {
                RaiseValidity();
            }
        }
    }

    public string VisualStudioPath
    {
        get => _visualStudioPath;
        set
        {
            if (Set(ref _visualStudioPath, value))
            {
                RaiseValidity();
            }
        }
    }

    public string GitHubToken
    {
        get => _gitHubToken;
        set => Set(ref _gitHubToken, value);
    }

    public bool ShowDevConsole
    {
        get => _settings.Current.ShowDevConsole;
        set
        {
            if (_settings.Current.ShowDevConsole == value)
            {
                return;
            }

            _settings.Current.ShowDevConsole = value;
            ConsoleWindow.SetVisible(value);
            _settings.Save();
            OnPropertyChanged();
        }
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool IsValid =>
        Directory.Exists(SourcesFolder) &&
        (string.IsNullOrWhiteSpace(VisualStudioPath) || File.Exists(VisualStudioPath));

    public RelayCommand BrowseSourcesCommand { get; }
    public RelayCommand BrowseVisualStudioCommand { get; }
    public RelayCommand SaveCommand { get; }

    private void RaiseValidity()
    {
        OnValidityChanged();
        Status = IsValid ? "" : "Sources folder must exist; Visual Studio path must point to devenv.exe.";
    }

    private void OnValidityChanged() => System.Windows.Input.CommandManager.InvalidateRequerySuggested();

    private void BrowseSources()
    {
        var dialog = new OpenFolderDialog { Title = "Select sources folder" };
        if (dialog.ShowDialog() == true)
        {
            SourcesFolder = dialog.FolderName;
        }
    }

    private void BrowseVisualStudio()
    {
        var dialog = new OpenFileDialog { Title = "Select devenv.exe", Filter = "devenv.exe|devenv.exe" };
        if (dialog.ShowDialog() == true)
        {
            VisualStudioPath = dialog.FileName;
        }
    }

    private void Save()
    {
        _settings.Current.SourcesFolder = SourcesFolder;
        _settings.Current.VisualStudioPath = VisualStudioPath;
        _settings.Current.ProtectedGitHubToken = TokenProtector.Protect(GitHubToken);
        _settings.Save();
        Status = "Saved.";
    }

    private static string DetectVisualStudio()
    {
        var vswhere = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "Microsoft Visual Studio", "Installer", "vswhere.exe");
        if (!File.Exists(vswhere))
        {
            return "";
        }

        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(vswhere, "-latest -property productPath")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = System.Diagnostics.Process.Start(psi);
            var output = process?.StandardOutput.ReadToEnd().Trim() ?? "";
            process?.WaitForExit(5000);
            return File.Exists(output) ? output : "";
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return "";
        }
    }
}
