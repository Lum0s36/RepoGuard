using System.Windows;

namespace RepoGuard.App.Services;

public interface IUserDialogs
{
    bool Confirm(string title, string text);
}

public sealed class WpfUserDialogs : IUserDialogs
{
    public bool Confirm(string title, string text) =>
        MessageBox.Show(text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
}
