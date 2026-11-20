using Avalonia;
using Avalonia.Controls;

namespace DeskBuddy;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // One of her on the desktop: a second start just leaves.
        using var single = new Mutex(initiallyOwned: true, @"Local\desk-buddy", out var isFirst);
        if (!isFirst)
            return 0;

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
