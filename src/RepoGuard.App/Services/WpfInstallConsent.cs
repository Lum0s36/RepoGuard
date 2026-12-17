using System.Text;
using System.Windows;
using RepoGuard.Core.Tools;

namespace RepoGuard.App.Services;

public sealed class WpfInstallConsent : IInstallConsent
{
    public Task<bool> RequestAsync(InstallPlan plan, CancellationToken ct)
    {
        var sb = new StringBuilder("RepoGuard needs the following tools and can install them for you:\n\n");
        foreach (var item in plan.Items)
        {
            sb.AppendLine($"{item.Name} - {item.Purpose}");
            sb.AppendLine($"    {item.Command}");
            sb.AppendLine();
        }

        sb.Append("Install now? Windows may show an administrator prompt. Choose No to skip these checks.");

        var answer = Application.Current.Dispatcher.Invoke(() =>
            MessageBox.Show(sb.ToString(), "Install required tools", MessageBoxButton.YesNo, MessageBoxImage.Question));
        return Task.FromResult(answer == MessageBoxResult.Yes);
    }
}
