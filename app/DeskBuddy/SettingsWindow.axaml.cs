using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using DeskBuddy.Bridge;
using DeskBuddy.Brain;

namespace DeskBuddy;

public partial class SettingsWindow : Window
{
    private static readonly string[] SpeechModes = ["attention", "all", "off"];
    private readonly Settings settings;
    private readonly Buddy buddy;
    private readonly Action update;
    private readonly Action preview;
    private readonly Action previewIdle;
    private readonly Action readUsage;
    private readonly Action previewTired;
    private bool connected;
    private Bitmap? bitmap;
    private Skin? displayed;
    private Pose displayedPose;
    private Mood? previewMood;
    private readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public SettingsWindow() : this(new Settings(), new Buddy(), () => { }, () => { }, () => { }, () => { }, () => { }) { }

    public SettingsWindow(Settings settings, Buddy buddy, Action update, Action preview, Action previewIdle,
        Action readUsage, Action previewTired)
    {
        this.settings = settings;
        this.buddy = buddy;
        this.update = update;
        this.preview = preview;
        this.previewIdle = previewIdle;
        this.readUsage = readUsage;
        this.previewTired = previewTired;
        InitializeComponent();

        SkinChoice.ItemsSource = new[] { "По модели Codex" }.Concat(Skins.All.Select(s => s.Name));
        SkinChoice.SelectedIndex = Array.FindIndex(Skins.All, s => s.Id == settings.Skin) + 1;
        Fallback.ItemsSource = Skins.All.Select(s => s.Name);
        Fallback.SelectedIndex = Math.Max(0, Array.FindIndex(Skins.All, s => s.Id == settings.DefaultSkin));
        SizeChoice.Value = 100 * settings.Height / Settings.FullSize;
        SizeLabel.Text = $"{SizeChoice.Value:0}%";
        SpeechChoice.ItemsSource = new[] { "Только разрешения", "Все реакции", "Без сообщений" };
        SpeechChoice.SelectedIndex = Math.Max(0, Array.IndexOf(SpeechModes, settings.Speech));
        AlwaysOnTop.IsChecked = settings.Topmost;
        ReduceMotion.IsChecked = settings.ReducedMotion;
        Dock.IsChecked = settings.DockToCodex;
        Ambient.IsChecked = settings.Ambient;
        SleepWhenIdle.IsChecked = settings.SleepWhenIdle;
        ReactToPower.IsChecked = settings.ReactToPower;
        ReadUsage.IsChecked = settings.ReadUsage;
        FiveHours.Value = settings.FiveHourThreshold;
        Week.Value = settings.WeekThreshold;
        RefreshStartup();
        SkinChoice.SelectionChanged += (_, _) => Apply();
        Fallback.SelectionChanged += (_, _) => Apply();
        SpeechChoice.SelectionChanged += (_, _) => Apply();
        SizeChoice.ValueChanged += (_, _) => Apply();
        AlwaysOnTop.IsCheckedChanged += (_, _) => Apply();
        ReduceMotion.IsCheckedChanged += (_, _) => Apply();
        Dock.IsCheckedChanged += (_, _) => Apply();
        Ambient.IsCheckedChanged += (_, _) => Apply();
        SleepWhenIdle.IsCheckedChanged += (_, _) => Apply();
        ReactToPower.IsCheckedChanged += (_, _) => Apply();
        ReadUsage.IsCheckedChanged += (_, _) =>
        {
            Apply();
            if (settings.ReadUsage)
                readUsage();
        };
        FiveHours.ValueChanged += (_, _) => Apply();
        Week.ValueChanged += (_, _) => Apply();
        AutoStart.IsCheckedChanged += (_, _) => ChangeStartup();
        buddy.Changed += UpdatePreview;
        statusTimer.Tick += (_, _) =>
        {
            if (connected && buddy.LastCodexSignal is not null)
                HookStatus.Text = ConnectionStatus();
        };
        statusTimer.Start();

        UpdatePreview();
        RefreshConnection();
    }

    private void Apply()
    {
        settings.Skin = SkinChoice.SelectedIndex < 1 ? "auto" : Skins.All[SkinChoice.SelectedIndex - 1].Id;
        settings.DefaultSkin = Skins.All[Math.Max(0, Fallback.SelectedIndex)].Id;
        settings.Height = Settings.FullSize * SizeChoice.Value / 100;
        SizeLabel.Text = $"{SizeChoice.Value:0}%";
        settings.Speech = SpeechModes[Math.Max(0, SpeechChoice.SelectedIndex)];
        settings.Topmost = AlwaysOnTop.IsChecked == true;
        settings.ReducedMotion = ReduceMotion.IsChecked == true;
        settings.DockToCodex = Dock.IsChecked == true;
        settings.Ambient = Ambient.IsChecked == true;
        settings.SleepWhenIdle = SleepWhenIdle.IsChecked == true;
        settings.ReactToPower = ReactToPower.IsChecked == true;
        settings.ReadUsage = ReadUsage.IsChecked == true;
        settings.FiveHourThreshold = (int)(FiveHours.Value ?? 0);
        settings.WeekThreshold = (int)(Week.Value ?? 0);
        update();
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        var auto = settings.Skin == "auto";
        Fallback.IsVisible = FallbackLabel.IsVisible = auto;
        var skin = Skins.Resolve(settings.Skin, buddy.Model, settings.DefaultSkin);
        var pose = skin.PoseFor(previewMood ?? Mood.Idle);
        PreviewName.Text = previewMood switch
        {
            Mood.Typing => "За работой",
            Mood.Terminal => "Терминал",
            Mood.Reading => "Читает",
            Mood.Searching => "Ищет",
            Mood.Agent => "Зовёт помощника",
            Mood.Compact => "Сжимает контекст",
            Mood.Note => "Делает заметки",
            Mood.Blink => "Моргание",
            Mood.Look => "Осматривается",
            Mood.Smug => "Гордится",
            Mood.Dance => "Танцует",
            Mood.Attention => "Нужно внимание",
            Mood.Happy => "Готово",
            Mood.Sleep => "Спит",
            Mood.Yawn => "Зевает",
            Mood.Stretch => "Потягивается",
            Mood.Tired => "Устала",
            _ => skin.Name,
        };
        if (displayed == skin && displayedPose == pose)
            return;
        var old = bitmap;
        Preview.Source = bitmap = skin.Load(pose);
        PreviewName.Foreground = Avalonia.Media.Brushes.DarkSlateGray;
        PreviewCard.BorderBrush = skin.Brush;
        displayed = skin;
        displayedPose = pose;
        old?.Dispose();
    }

    public void ShowPreviewPose(Mood? mood)
    {
        previewMood = mood;
        UpdatePreview();
    }

    private void RefreshConnection(string? message = null)
    {
        try
        {
            connected = HookRegistration.IsInstalled();
            Connect.IsEnabled = true;
            Connect.Content = connected ? "Отключить" : "Подключить";
            HookStatus.Text = message ?? ConnectionStatus();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Connect.Content = "Подключить";
            Connect.IsEnabled = false;
            HookStatus.Text = "Проверь доступ и формат hooks.json, затем открой настройки снова.";
        }
    }

    private string ConnectionStatus()
    {
        if (!connected)
            return "Подключи Codex, чтобы Buddy реагировала на его работу.";
        if (buddy.LastCodexSignal is { } seen)
            return $"Последнее событие Codex в {seen.ToLocalTime():HH:mm:ss}.";
        return "Хуки добавлены. В Codex Desktop открой Настройки → Hooks и подтверди Agent Buddy.";
    }

    private void OnConnect(object? sender, RoutedEventArgs e)
    {
        try
        {
            HookRegistration.SetInstalled(!connected);
            RefreshConnection();
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
        {
            RefreshConnection("Не удалось изменить hooks.json. Проверь доступ и формат файла.");
        }
    }

    private void OnPreview(object? sender, RoutedEventArgs e) => preview();
    private void OnPreviewIdle(object? sender, RoutedEventArgs e) => previewIdle();
    private void OnReadUsage(object? sender, RoutedEventArgs e) => readUsage();
    private void OnTired(object? sender, RoutedEventArgs e) => previewTired();
    public void ShowUsage(string status) => UsageStatus.Text = status;

    private void RefreshStartup()
    {
        try { AutoStart.IsChecked = Startup.IsEnabled(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            AutoStart.IsEnabled = false;
        }
    }

    private void ChangeStartup()
    {
        try
        {
            Startup.SetEnabled(AutoStart.IsChecked == true);
            StartupStatus.IsVisible = false;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            StartupStatus.Text = "Windows не разрешила изменить автозапуск.";
            StartupStatus.IsVisible = true;
            AutoStart.IsEnabled = false;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        buddy.Changed -= UpdatePreview;
        statusTimer.Stop();
        Preview.Source = null;
        bitmap?.Dispose();
        base.OnClosed(e);
    }
}
