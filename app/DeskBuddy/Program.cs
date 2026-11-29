using Avalonia;
using Avalonia.Controls;
using DeskBuddy.Bridge;

namespace DeskBuddy;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--agent-buddy-hook"])
        {
            CodexPipe.ForwardHook().GetAwaiter().GetResult();
            return 0;
        }

        if (args is ["--connect-codex"] or ["--enable-startup"])
        {
            try
            {
                if (args[0] == "--connect-codex")
                    HookRegistration.SetInstalled(true);
                else
                    Startup.SetEnabled(true);
                return 0;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or System.Text.Json.JsonException or InvalidOperationException)
            {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
        }

        // One of her on the desktop: a second start just leaves.
        using var single = new Mutex(initiallyOwned: true, @"Local\agent-buddy", out var isFirst);
        if (!isFirst)
            return 0;

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
