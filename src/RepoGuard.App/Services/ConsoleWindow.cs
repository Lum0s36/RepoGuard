using System.Runtime.InteropServices;

namespace RepoGuard.App.Services;

public static class ConsoleWindow
{
    private const int SwHide = 0;
    private const int SwShow = 5;

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    public static void SetVisible(bool visible)
    {
        var handle = GetConsoleWindow();
        if (handle != IntPtr.Zero)
        {
            ShowWindow(handle, visible ? SwShow : SwHide);
        }
    }
}
