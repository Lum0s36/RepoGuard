using System.Diagnostics;

namespace RepoGuard.Core.Install;

public static class VisualStudioLauncher
{
    public static string Launch(string? devenvPath, string folder, string? solution)
    {
        var target = solution ?? folder;

        if (!string.IsNullOrWhiteSpace(devenvPath) && File.Exists(devenvPath))
        {
            var psi = new ProcessStartInfo(devenvPath) { UseShellExecute = false };
            psi.ArgumentList.Add(target);
            Process.Start(psi);
            return $"Opened {target} in Visual Studio.";
        }

        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        return "Visual Studio path not set; opened the folder in Explorer instead.";
    }
}
