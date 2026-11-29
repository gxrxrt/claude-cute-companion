using System.Runtime.InteropServices;
using System.Diagnostics;
using Avalonia;

namespace DeskBuddy;

internal static partial class DesktopActivity
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size; public uint Tick; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte Ac;
        public byte Flag;
        public byte Battery;
        public byte Reserved;
        public uint Lifetime;
        public uint FullLifetime;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLastInputInfo(ref LastInput info);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out PowerStatus status);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect { public int Left, Top, Right, Bottom; }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out WindowRect rect);

    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint window, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out uint value, uint size);

    private static uint previousProcess;
    private static bool previousIsCodex;

    public static (nint Candidate, bool OwnWindow) Foreground()
    {
        var window = GetForegroundWindow();
        if (window == 0 || GetWindowThreadProcessId(window, out var pid) == 0)
            return default;
        if (pid == Environment.ProcessId)
            return (0, true);
        if (pid != previousProcess)
        {
            previousProcess = pid;
            previousIsCodex = false;
            try
            {
                using var process = Process.GetProcessById((int)pid);
                previousIsCodex = process.ProcessName.Equals("Codex", StringComparison.OrdinalIgnoreCase) ||
                    process.ProcessName.Equals("ChatGPT", StringComparison.OrdinalIgnoreCase);
            }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
        }
        if (!previousIsCodex)
            return default;
        var root = GetAncestor(window, 3); // GA_ROOTOWNER
        return (root == 0 ? window : root, false);
    }

    public static PixelRect? Bounds(nint window)
    {
        if (window == 0 || !IsWindowVisible(window) || IsIconic(window) ||
            (DwmGetWindowAttribute(window, 14, out var cloaked, sizeof(uint)) == 0 && cloaked != 0) ||
            !GetWindowRect(window, out var r) || r.Right - r.Left <= 300 || r.Bottom - r.Top <= 240)
            return null;
        return new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    public static TimeSpan IdleTime()
    {
        var input = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref input)
            ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - input.Tick)) : TimeSpan.Zero;
    }

    public static bool LowBattery() => GetSystemPowerStatus(out var status) &&
        status.Ac == 0 && status.Battery <= 15;
}
