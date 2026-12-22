using System.Runtime.InteropServices;
using System.Text;
using BeastHub.Core;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace BeastHub.Infrastructure;

public sealed class ActiveApplicationService : IActiveApplicationService
{
    private const uint QueryLimitedInformation = 0x1000;

    public string? GetForegroundExecutable()
    {
        nint window = GetForegroundWindow();
        if (window == 0 || GetWindowThreadProcessId(window, out uint pid) == 0 ||
            pid == 0 || pid == Environment.ProcessId) return null;

        using var handle = OpenProcess(QueryLimitedInformation, false, pid);
        if (handle.IsInvalid) return null;
        // Most applications fit in a short buffer. Retry only on a long path.
        return Query(handle, 512) ?? (Marshal.GetLastPInvokeError() == 122 ? Query(handle, 32768) : null);
    }

    private static string? Query(SafeProcessHandle handle, int size)
    {
        var buffer = new StringBuilder(size);
        return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint pid);

    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder name, ref int size);
}

public static class WindowsStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "BeastHub";
    private static string Command => $"\"{Environment.ProcessPath ?? throw new InvalidOperationException()}\"";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return string.Equals(key?.GetValue(AppName) as string, Command, StringComparison.OrdinalIgnoreCase);
    }

    public static void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            key.SetValue(AppName, Command, RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(AppName, throwOnMissingValue: false);
        }
    }
}
