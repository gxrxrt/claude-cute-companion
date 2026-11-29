using System.Text;
using Microsoft.Win32;

namespace DeskBuddy;

public static class LaunchCommand
{
    private const string HookPrefix = "powershell.exe -NoLogo -NoProfile -NonInteractive -EncodedCommand ";
    private const string HookTag = "# Agent Buddy hook\n";
    public static string Executable => Environment.ProcessPath ?? throw new InvalidOperationException("Путь к приложению недоступен.");

    public static string[] Arguments(string argument) =>
        Path.GetFileNameWithoutExtension(Executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? [Path.Combine(AppContext.BaseDirectory, "DeskBuddy.dll"), argument]
            : [argument];

    public static string ForStartup => Quote(Executable) + " " + string.Join(" ", Arguments("--autostart").Select(Quote));

    public static string ForHook
    {
        get
        {
            var path = Executable.Replace("'", "''");
            var arguments = string.Join(",", Arguments("--agent-buddy-hook").Select(a => "'" + a.Replace("'", "''") + "'"));
            var script = HookTag + "$start = [Diagnostics.ProcessStartInfo]::new('" + path + "'); " +
                "$start.Arguments = ((" + arguments + ") | ForEach-Object { '\"' + $_ + '\"' }) -join ' '; " +
                "$start.UseShellExecute = $false; $start.CreateNoWindow = $true; $start.RedirectStandardInput = $true; " +
                "$child = [Diagnostics.Process]::Start($start); " +
                "try { [Console]::OpenStandardInput().CopyTo($child.StandardInput.BaseStream); " +
                "$child.StandardInput.Close(); $child.WaitForExit() } finally { $child.Dispose() }";
            return HookPrefix + Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        }
    }

    public static bool IsHook(string command)
    {
        if (!command.StartsWith(HookPrefix, StringComparison.Ordinal))
            return false;
        try
        {
            return Encoding.Unicode.GetString(Convert.FromBase64String(command[HookPrefix.Length..]))
                .StartsWith(HookTag, StringComparison.Ordinal);
        }
        catch (FormatException) { return false; }
    }

    private static string Quote(string value) => $"\"{value}\"";
}

public static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Agent Buddy";

    public static bool IsEnabled()
    {
        if (!OperatingSystem.IsWindows())
            return false;
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(Name) is string value && value == LaunchCommand.ForStartup;
    }

    public static void SetEnabled(bool enabled)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
            key.SetValue(Name, LaunchCommand.ForStartup);
        else
            key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
