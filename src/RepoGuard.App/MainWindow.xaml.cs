using System.Windows;
using RepoGuard.App.ViewModels;

namespace RepoGuard.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        TokenBox.Password = viewModel.Settings.GitHubToken;
        TokenBox.PasswordChanged += (_, _) => viewModel.Settings.GitHubToken = TokenBox.Password;
    }
}
