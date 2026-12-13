using System.Runtime.InteropServices;

namespace ScreenKey.Windows.Core.Protection;

/// <summary>User-initiated shutdown only — never called automatically by the lock.</summary>
public static class SystemShutdown
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ExitWindowsEx(uint uFlags, uint dwReason);

    private const uint EwxShutdown = 0x00000001;
    private const uint EwxForceIfHung = 0x00000010;

    public static bool TryShutdown()
    {
        try
        {
            // Prefer initiating via shutdown.exe so the normal Windows UI path is used.
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = "/s /t 0",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = System.Diagnostics.Process.Start(psi);
            return p is not null;
        }
        catch
        {
            return ExitWindowsEx(EwxShutdown | EwxForceIfHung, 0);
        }
    }
}
