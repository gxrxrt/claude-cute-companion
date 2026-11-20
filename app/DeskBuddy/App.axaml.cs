using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using DeskBuddy.Bridge;
using DeskBuddy.Brain;

namespace DeskBuddy;

public partial class App : Application
{
    private PetWindow? pet;
    private BridgeServer? bridge;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(600) };

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = Settings.Load();
            var buddy = new Buddy();
            pet = new PetWindow(settings, buddy);
            pet.Show();

            // Claude Code sessions talk to her through the mod.
            try
            {
                bridge = BridgeServer.Start();
                bridge.Received += e => Dispatcher.UIThread.Post(() => buddy.Apply(e));
            }
            catch (InvalidOperationException)
            {
                // every port taken: she still lives, just without news
            }

            clock.Tick += (_, _) => buddy.Tick();
            clock.Start();

            var show = new NativeMenuItem("Показать");
            show.Click += (_, _) => pet.Reappear();
            var quit = new NativeMenuItem("Выход");
            quit.Click += (_, _) => Quit(desktop);

            var tray = new TrayIcon
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://DeskBuddy/Assets/placeholder.png"))),
                ToolTipText = bridge is null ? "desk-buddy" : $"desk-buddy · порт {bridge.Port}",
                Menu = new NativeMenu { Items = { show, new NativeMenuItemSeparator(), quit } },
            };
            tray.Clicked += (_, _) => pet.Reappear();
            TrayIcon.SetIcons(this, new TrayIcons { tray });

            pet.QuitRequested += (_, _) => Quit(desktop);
            desktop.Exit += (_, _) => bridge?.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void Quit(IClassicDesktopStyleApplicationLifetime desktop)
    {
        pet?.Remember();
        bridge?.Dispose();
        bridge = null;
        desktop.Shutdown();
    }
}
