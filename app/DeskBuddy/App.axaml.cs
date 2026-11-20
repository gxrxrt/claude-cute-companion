using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;

namespace DeskBuddy;

public partial class App : Application
{
    private PetWindow? pet;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = Settings.Load();
            pet = new PetWindow(settings);
            pet.Show();

            var show = new NativeMenuItem("Показать");
            show.Click += (_, _) => pet.Reappear();
            var quit = new NativeMenuItem("Выход");
            quit.Click += (_, _) => Quit(desktop);

            var tray = new TrayIcon
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://DeskBuddy/Assets/placeholder.png"))),
                ToolTipText = "desk-buddy",
                Menu = new NativeMenu { Items = { show, new NativeMenuItemSeparator(), quit } },
            };
            tray.Clicked += (_, _) => pet.Reappear();
            TrayIcon.SetIcons(this, new TrayIcons { tray });

            pet.QuitRequested += (_, _) => Quit(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void Quit(IClassicDesktopStyleApplicationLifetime desktop)
    {
        pet?.Remember();
        desktop.Shutdown();
    }
}
