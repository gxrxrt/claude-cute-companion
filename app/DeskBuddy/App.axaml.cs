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
    private enum Demo { Reactions, Idle, Tired }
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            Start(desktop);
        base.OnFrameworkInitializationCompleted();
    }

    private static void Start(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var settings = Settings.Load();
        var buddy = new Buddy();
        buddy.Configure(settings);
        var pet = new PetWindow(settings, buddy);
        var stop = new CancellationTokenSource();
        var token = stop.Token;
        _ = CodexPipe.Listen(e => Dispatcher.UIThread.Post(() => buddy.Apply(e)), token);
        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        var usageClock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        SettingsWindow? preferences = null;
        ControlWindow? panel = null;
        Usage? usage = null;
        var fetching = false;
        CancellationTokenSource? previewRun = null;
        var usageStatus = settings.ReadUsage ? "Ожидаю данные Codex." : "Чтение лимитов выключено.";

        void SetUsageStatus(string status)
        {
            usageStatus = status;
            preferences?.ShowUsage(status);
            panel?.ShowUsage(status);
        }

        async void RefreshUsage()
        {
            if (fetching)
                return;
            fetching = true;
            SetUsageStatus("Обновляю лимиты…");
            try
            {
                usage = await CodexUsage.Read(token);
                if (token.IsCancellationRequested)
                    return;
                buddy.UpdateUsage(usage);
                SetUsageStatus(usage is null ? "Лимиты недоступны для этой сессии." : FormatUsage(usage));
            }
            catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception
                or System.Text.Json.JsonException or OperationCanceledException or UnauthorizedAccessException)
            {
                if (!token.IsCancellationRequested)
                {
                    usage = null;
                    buddy.UpdateUsage(null);
                    SetUsageStatus("Лимиты недоступны. Проверь вход в локальный Codex CLI.");
                }
            }
            finally { fetching = false; }
        }

        void SaveSettings()
        {
            buddy.Configure(settings);
            buddy.UpdateUsage(usage);
            pet.ApplySettings();
            pet.Remember();
            panel?.Update();
            if (settings.ReadUsage)
                usageClock.Start();
            else
            {
                usageClock.Stop();
                SetUsageStatus(usage is null ? "Чтение лимитов выключено." : FormatUsage(usage));
            }
        }

        void OpenSettings()
        {
            if (preferences is not null)
            {
                preferences.Activate();
                return;
            }
            preferences = new SettingsWindow(settings, buddy, SaveSettings,
                () => Preview(Demo.Reactions), () => Preview(Demo.Idle),
                RefreshUsage, () => Preview(Demo.Tired));
            preferences.ShowUsage(usageStatus);
            preferences.Closed += (_, _) => preferences = null;
            preferences.Show();
        }

        void OpenPanel()
        {
            if (panel is not null)
            {
                panel.Update();
                panel.Activate();
                return;
            }
            panel = new ControlWindow(settings, buddy, pet, OpenSettings, SaveSettings);
            panel.ShowUsage(usageStatus);
            panel.Closed += (_, _) => panel = null;
            panel.Show();
        }

        void ShowPreviewPose(Mood? mood)
        {
            pet.SetPreview(mood);
            preferences?.ShowPreviewPose(mood);
        }

        void Preview(Demo demo)
        {
            Mood[] steps = demo switch
            {
                Demo.Tired => [Mood.Tired],
                Demo.Idle => [Mood.Idle, Mood.Look, Mood.Yawn, Mood.Stretch, Mood.Tea, Mood.Note, Mood.Idle],
                _ => [Mood.Typing, Mood.Terminal, Mood.Reading, Mood.Searching, Mood.Agent, Mood.Compact, Mood.Attention,
                    Mood.Happy, Mood.Smug, Mood.Dance, Mood.Oops, Mood.Pet, Mood.Sleep, Mood.Wake],
            };
            PlayPreview(steps.Select(mood => (mood, demo == Demo.Tired ? 5000
                : mood is Mood.Idle or Mood.Yawn or Mood.Stretch ? 2200 : 1450)));
        }

        void PreviewEmotion(Mood mood) => PlayPreview([(mood, mood switch
        {
            Mood.Idle => 12000,
            Mood.Blink => 8000,
            _ => 3000,
        })]);

        async void PlayPreview(IEnumerable<(Mood Mood, int Milliseconds)> steps)
        {
            previewRun?.Cancel();
            using var playback = CancellationTokenSource.CreateLinkedTokenSource(token);
            previewRun = playback;
            pet.Reappear();
            try
            {
                foreach (var (mood, duration) in steps)
                {
                    ShowPreviewPose(mood);
                    await Task.Delay(duration, playback.Token);
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (ReferenceEquals(previewRun, playback))
                {
                    previewRun = null;
                    if (!token.IsCancellationRequested)
                        ShowPreviewPose(null);
                }
            }
        }

        void Quit()
        {
            pet.Remember();
            desktop.Shutdown();
        }

        var open = new NativeMenuItem("Панель Agent Buddy");
        open.Click += (_, _) => OpenPanel();
        var visibility = new NativeMenuItem("Показать / скрыть");
        visibility.Click += (_, _) =>
        {
            if (pet.IsVisible) pet.HidePet();
            else pet.Reappear();
            panel?.Update();
        };
        var configure = new NativeMenuItem("Настройки");
        configure.Click += (_, _) => OpenSettings();
        var emotionMenu = new NativeMenu();
        foreach (var (label, emotion) in Moods.PreviewMenu)
        {
            var menuItem = new NativeMenuItem(label);
            menuItem.Click += (_, _) => PreviewEmotion(emotion);
            emotionMenu.Items.Add(menuItem);
        }
        var emotions = new NativeMenuItem("Эмоции") { Menu = emotionMenu };
        var quit = new NativeMenuItem("Выход");
        quit.Click += (_, _) => Quit();
        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://DeskBuddy/Assets/icon.png"))),
            ToolTipText = "Agent Buddy",
            Menu = new NativeMenu { Items = { open, visibility, emotions, configure, new NativeMenuItemSeparator(), quit } },
        };
        tray.Clicked += (_, _) => OpenPanel();
        TrayIcon.SetIcons(Current!, new TrayIcons { tray });
        pet.SettingsRequested += (_, _) => OpenSettings();
        pet.PanelRequested += (_, _) => OpenPanel();
        pet.EmotionRequested += PreviewEmotion;
        pet.QuitRequested += (_, _) => Quit();
        desktop.Exit += (_, _) =>
        {
            clock.Stop();
            usageClock.Stop();
            stop.Cancel();
            stop.Dispose();
        };

        var batteryCounter = 14;
        var lowBattery = false;
        clock.Tick += (_, _) =>
        {
            if (++batteryCounter == 15)
            {
                lowBattery = DesktopActivity.LowBattery();
                batteryCounter = 0;
            }
            buddy.ObserveDesktop(DesktopActivity.IdleTime(), lowBattery);
            buddy.Tick();
        };
        usageClock.Tick += (_, _) => RefreshUsage();
        clock.Start();
        pet.Show();
        if (desktop.Args?.Contains("--settings") == true)
            OpenSettings();
        else if (desktop.Args?.Contains("--autostart") != true)
            OpenPanel();
        if (settings.ReadUsage)
        {
            usageClock.Start();
            RefreshUsage();
        }
    }

    private static string FormatUsage(Usage usage) =>
        $"5 часов: {Remaining(usage.FiveHours)}   ·   Неделя: {Remaining(usage.Week)}";

    private static string Remaining(UsageWindow? window)
    {
        if (window is null)
            return "—";
        var reset = window.Resets is { } ts ? $" до {ts.ToLocalTime():dd.MM HH:mm}" : "";
        return $"{window.Left:0}%{reset}";
    }
}
