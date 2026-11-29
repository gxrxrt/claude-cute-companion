using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using DeskBuddy.Brain;
using DeskBuddy.Bridge;

namespace DeskBuddy;

public partial class ControlWindow : Window
{
    private readonly Settings settings;
    private readonly Buddy buddy;
    private readonly PetWindow pet;
    private readonly Action preferences;
    private readonly Action save;
    private Bitmap? portrait;
    private Skin? displayedSkin;
    private Pose displayedPose;

    public ControlWindow() : this(new Settings(), new Buddy(), new PetWindow(), () => { }, () => { }) { }

    public ControlWindow(Settings settings, Buddy buddy, PetWindow pet, Action preferences, Action save)
    {
        this.settings = settings;
        this.buddy = buddy;
        this.pet = pet;
        this.preferences = preferences;
        this.save = save;
        InitializeComponent();
        buddy.Changed += Update;
        Update();
    }

    public void Update()
    {
        var skin = Skins.Resolve(settings.Skin, buddy.Model, settings.DefaultSkin);
        var pose = skin.PoseFor(buddy.Mood);
        if (skin != displayedSkin || pose != displayedPose)
        {
            Portrait.Source = null;
            portrait?.Dispose();
            Portrait.Source = portrait = skin.Load(pose);
            displayedSkin = skin;
            displayedPose = pose;
        }
        Character.Text = skin.Name;
        Status.Text = buddy.Mood switch
        {
            Mood.Attention when buddy.NeedsAnswer => "Codex ждёт ответа",
            Mood.Attention => "Codex ждёт разрешения",
            Mood.Sleep => "Дремлет",
            Mood.Tired => "Лимит Codex подходит к концу",
            _ when buddy.WorkingCount > 0 => "Codex работает",
            _ => buddy.LastCodexSignal is null ? "Ожидает подключения Codex" : "На рабочем столе",
        };
        if (buddy.OtherWaitingCount > 0)
            Status.Text += $" · Другие запросы: {buddy.OtherWaitingCount}";
        Visibility.Content = pet.IsVisible ? "Скрыть" : "Показать";
        FocusMode.Content = settings.Focus ? "Фокус включён" : "Режим фокуса";
    }

    public void ShowUsage(string status) => Limits.Text = status;

    private void TogglePet(object? sender, RoutedEventArgs e)
    {
        if (pet.IsVisible) pet.HidePet();
        else pet.Reappear();
        Update();
    }

    private void ToggleFocus(object? sender, RoutedEventArgs e)
    {
        settings.Focus = !settings.Focus;
        save();
        Update();
    }

    private void Preferences(object? sender, RoutedEventArgs e) => preferences();

    protected override void OnClosed(EventArgs e)
    {
        buddy.Changed -= Update;
        Portrait.Source = null;
        portrait?.Dispose();
        base.OnClosed(e);
    }
}
