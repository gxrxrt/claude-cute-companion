using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using DeskBuddy.Brain;
using System.Diagnostics;

namespace DeskBuddy;

/// <summary>
/// Her window: no frame, transparent, over every other window. She breathes, moves
/// the way her mood says, hops when clicked, and goes where she is dragged. Her
/// speech bubble is a window of its own that follows her.
/// </summary>
public partial class PetWindow : Window
{
    private readonly Settings settings;
    private readonly Buddy buddy;
    private readonly BubbleWindow bubble = new();
    private readonly Stopwatch lifetime = Stopwatch.StartNew();
    private readonly DispatcherTimer animation = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly DispatcherTimer dockTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DockAnchor anchor = new();
    private readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly DispatcherTimer frameTimer = new();
    private readonly DispatcherTimer typingTimer = new(DispatcherPriority.Render)
        { Interval = TimeSpan.FromMilliseconds(34) };
    private SpriteClip? clip;
    private Mood? clipMood;
    private int frameIndex;
    private bool idleBlink;
    private TimeSpan? fadeAt;
    private TimeSpan? moveAt;
    private PixelPoint moveFrom;
    private PixelPoint moveTo;
    private PixelPoint? desktopPosition;
    private bool docked;
    private TimeSpan now => lifetime.Elapsed;
    private Skin? skin;
    private readonly Dictionary<Pose, Bitmap> textures = new();
    private Mood? previewMood;
    private Pose pose;
    private TimeSpan poseSince;
    private PixelPoint? dragStart;
    private PixelPoint dragOrigin;
    private bool moved;
    private Mood mood = Mood.Idle;
    private string line = "";
    private bool lastNeededAnswer;

    public event EventHandler? QuitRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? PanelRequested;
    public event Action<Mood>? EmotionRequested;

    public PetWindow() : this(new Settings(), new Buddy())
    {
    }

    public PetWindow(Settings settings, Buddy buddy)
    {
        this.settings = settings;
        this.buddy = buddy;
        InitializeComponent();
        foreach (var (label, emotion) in Moods.PreviewMenu)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => EmotionRequested?.Invoke(emotion);
            Emotions.Items.Add(item);
        }
        animation.Tick += (_, _) => Tick();
        dockTimer.Tick += (_, _) => UpdateDock();
        frameTimer.Tick += (_, _) => AdvanceIdleClip();
        typingTimer.Tick += (_, _) => Body.SetTypingTime(now.TotalSeconds, clipMood == Mood.Idle, idleBlink);
        settle.Tick += (_, _) =>
        {
            settle.Stop();
            UpdateSkin();
            UpdateBubble();
            UpdateIdleClip();
        };
        Opened += (_, _) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                PlaceAtStart();
                ApplySettings();
            }, DispatcherPriority.Loaded);
        };
        PositionChanged += (_, _) => bubble.Follow();
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += (_, _) => FinishDrag();
        buddy.Changed += OnBuddyChanged;
        ApplySettings();
    }

    private void OnBuddyChanged()
    {
        var next = previewMood ?? buddy.Mood;
        var needsAnswer = previewMood is null && buddy.NeedsAnswer;
        if (next != mood || lastNeededAnswer != needsAnswer)
        {
            mood = next;
            lastNeededAnswer = needsAnswer;
            line = Talk.For(mood, needsAnswer);
        }

        settle.Stop();
        var nextPose = skin?.PoseFor(mood) ?? Pose.Stand;
        if (previewMood is null && pose != nextPose && IsWorkingPose(pose) && IsWorkingPose(nextPose))
        {
            settle.Interval = nextPose == Pose.Work
                ? TimeSpan.FromMilliseconds(Math.Max(180, 600 - (now - poseSince).TotalMilliseconds))
                : TimeSpan.FromMilliseconds(180);
            settle.Start();
        }
        else
            UpdateSkin();
        UpdateAnimation();
        UpdateBubble();
        if (!settle.IsEnabled)
            UpdateIdleClip();
    }

    public void ApplySettings()
    {
        var screen = IsVisible ? Screens.ScreenFromWindow(this) ?? Screens.Primary : null;
        var height = screen is null ? settings.Height : Math.Min(settings.Height, Math.Min(
            screen.WorkingArea.Height / screen.Scaling - 26,
            (screen.WorkingArea.Width / screen.Scaling - 24) / .69));
        height = Math.Max(32, height);
        var sizeChanged = Stage.Height != height;
        var origin = Position;
        var previousHeight = ClientSize.Height;
        Stage.Height = height;
        Stage.Width = height * 0.69;
        Body.Width = PreviousBody.Width = Stage.Width;
        if (IsVisible && sizeChanged)
        {
            var delta = (int)Math.Round((height + 26 - previousHeight) * RenderScaling);
            Position = new PixelPoint(origin.X, origin.Y - delta);
            Dispatcher.UIThread.Post(ClampToScreen, DispatcherPriority.Loaded);
        }
        Topmost = bubble.Topmost = settings.Topmost || docked;
        if (IsVisible && settings.DockToCodex)
            dockTimer.Start();
        else
            dockTimer.Stop();
        UpdateDock();
        StopIdleClip();
        UpdateSkin();
        UpdateAnimation();
        UpdateBubble();
        UpdateIdleClip(restart: true);
    }

    private void UpdateSkin()
    {
        var next = Skins.Resolve(settings.Skin, buddy.Model, settings.DefaultSkin);
        if (next != skin)
        {
            ReleaseTextures();
            skin = next;
        }

        var nextPose = next.Id == "sol" && !settings.ReducedMotion && mood is Mood.Stretch or Mood.Yawn or Mood.Blink
            ? Pose.Stand : next.PoseFor(mood);
        if (clip is not null && clipMood == mood && nextPose == pose)
            return;
        if (nextPose != pose && Body.Source is not null && IsVisible && !settings.ReducedMotion)
        {
            PreviousBody.Source = Body.Source;
            PreviousBody.Height = Body.Height;
            PreviousBody.Opacity = 1;
            Body.Opacity = 0;
            fadeAt = now;
            UpdateAnimation();
        }
        if (pose != nextPose)
            poseSince = now;
        pose = nextPose;
        Body.Source = ReadTexture(pose);
        Body.Height = DrawingHeight(pose);
    }

    private double DrawingHeight(Pose frame)
    {
        var scale = frame switch
        {
            Pose.Work or Pose.Reading or Pose.ReadingAlt or Pose.Writing or
                Pose.Tea or Pose.Sip or Pose.Terminal or Pose.TerminalAlt or Pose.Compact => 0.72,
            Pose.Sleep or Pose.Tired or Pose.Wake => 0.62,
            _ => 1,
        };
        return Stage.Height * scale;
    }

    private Bitmap ReadTexture(Pose frame)
    {
        if (!textures.TryGetValue(frame, out var bitmap))
            textures[frame] = bitmap = skin!.Load(frame);
        return bitmap;
    }

    private void UpdateIdleClip(bool restart = false)
    {
        if (!IsVisible || settings.ReducedMotion || skin?.Id != "sol")
        {
            StopIdleClip();
            return;
        }
        if (!restart && clipMood == mood)
            return;
        StopIdleClip();
        clipMood = mood;
        if (mood == Mood.Idle || SolClips.Types(mood) && pose == Pose.Work)
        {
            typingTimer.Interval = TimeSpan.FromMilliseconds(mood == Mood.Idle ? 32 : 25);
            Body.SetTypingTime(now.TotalSeconds, mood == Mood.Idle);
            typingTimer.Start();
        }
        if (mood == Mood.Idle)
            ScheduleBlink();
        else if (mood == Mood.Blink)
            StartClip(SolClips.BlinkPreview);
        else if (SolClips.For(mood) is { } action)
            StartClip(action);
    }

    private void StartClip(SpriteClip action)
    {
        if (action.Frames[0].Pose == Pose.Blink)
            EndFade();
        clip = action;
        frameIndex = 0;
        DisplayFrame(action.Frames[0]);
    }

    private void AdvanceIdleClip()
    {
        frameTimer.Stop();
        if (clip is null)
        {
            if (clipMood == Mood.Idle)
                StartClip(SolClips.Blink);
            return;
        }
        if (++frameIndex == clip.Frames.Length && clip.Loop)
            frameIndex = 0;
        if (frameIndex < clip.Frames.Length)
        {
            DisplayFrame(clip.Frames[frameIndex]);
            return;
        }
        clip = null;
        AccentMark.IsVisible = false;
        Body.Source = ReadTexture(pose);
        Body.Height = DrawingHeight(pose);
        if (clipMood == Mood.Idle)
        {
            idleBlink = false;
            Body.SetTypingTime(now.TotalSeconds, idle: true);
            typingTimer.Start();
            ScheduleBlink();
        }
    }

    private void DisplayFrame(SpriteFrame frame)
    {
        if (clipMood == Mood.Idle && frame.Pose == Pose.Blink)
        {
            idleBlink = true;
            Body.SetTypingTime(now.TotalSeconds, idle: true, blink: true);
        }
        else if (frame.Pose == Pose.Blink)
        {
            typingTimer.Stop();
            Body.SetTypingTime(null);
        }
        Body.Source = ReadTexture(frame.Pose);
        Body.Height = DrawingHeight(frame.Pose);
        AccentMark.IsVisible = frame.Accent is not null;
        AccentMark.Text = frame.Accent;
        AccentMark.Foreground = skin!.Brush;
        AccentMark.FontSize = Math.Clamp(Stage.Height * .11, 12, 50);
        AccentMark.Margin = new Thickness(0, 0, Stage.Width * .04, Body.Height * .70);
        ArmFrameTimer(frame.Milliseconds);
    }

    private void ScheduleBlink() => ArmFrameTimer(previewMood == Mood.Idle ? 900 : buddy.IsDesktopAway
        ? Random.Shared.Next(6500, 12000) : Random.Shared.Next(3200, 7200));

    private void ArmFrameTimer(int ms)
    {
        frameTimer.Stop();
        frameTimer.Interval = TimeSpan.FromMilliseconds(ms);
        frameTimer.Start();
    }

    private void StopIdleClip()
    {
        frameTimer.Stop();
        clip = null;
        clipMood = null;
        idleBlink = false;
        typingTimer.Stop();
        Body.SetTypingTime(null);
        AccentMark.IsVisible = false;
    }

    private void UpdateBubble()
    {
        var attention = mood == Mood.Attention;
        if (!IsVisible || line.Length == 0 ||
            (previewMood is null && (settings.Speech == "off" ||
                (!attention && (settings.Speech != "all" || settings.Focus)))))
        {
            bubble.Quiet();
            return;
        }

        bubble.Say(this, line, attention, previewMood is null ? buddy.WaitingCount : 0,
            skin!.Brush, Stage.Height - Body.Height);
    }

    public void SetPreview(Mood? mood)
    {
        StopIdleClip();
        previewMood = mood;
        OnBuddyChanged();
    }

    private static bool IsWorkingPose(Pose p) =>
        p is Pose.Work or Pose.Reading or Pose.Search or Pose.Terminal or Pose.Agent or Pose.Compact;

    private void UpdateAnimation()
    {
        if (IsVisible && !settings.ReducedMotion && (fadeAt is not null || moveAt is not null))
            animation.Start();
        else
        {
            animation.Stop();
            EndFade();
            if (moveAt is not null)
            {
                Position = moveTo;
                if (!docked)
                    desktopPosition = null;
            }
            moveAt = null;
        }
    }

    private void EndFade()
    {
        fadeAt = null;
        Body.Opacity = 1;
        PreviousBody.Source = null;
    }

    private void UpdateDock()
    {
        if (!IsVisible || dragStart is not null)
            return;

        var previous = anchor.Window;
        PixelRect? window = null;
        if (settings.DockToCodex)
        {
            var (candidate, ownWindow) = DesktopActivity.Foreground();
            var previousBounds = DesktopActivity.Bounds(previous);
            var candidateBounds = candidate == previous ? previousBounds : DesktopActivity.Bounds(candidate);
            var selected = anchor.Observe(candidateBounds is not null ? candidate : 0,
                ownWindow, previousBounds is not null, now);
            window = selected == previous ? previousBounds : selected == candidate ? candidateBounds : null;
        }
        else
        {
            anchor.Clear();
        }
        if (window is not { } bounds)
        {
            if (docked && desktopPosition is { } home)
            {
                docked = false;
                MoveTo(home);
            }
            ApplyTopmost(settings.Topmost);
            return;
        }

        var changedAnchor = !docked || previous != anchor.Window;
        if (!docked)
            desktopPosition ??= Position;
        docked = true;
        ApplyTopmost(true);
        var center = new PixelPoint(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        var screen = Screens.All.FirstOrDefault(s => s.Bounds.Contains(center));
        var area = screen?.WorkingArea ?? bounds;
        var scaling = screen?.Scaling ?? RenderScaling;
        var size = PixelSize.FromSize(ClientSize, scaling);
        var x = Math.Clamp(bounds.Right - size.Width - 14, area.X, Math.Max(area.X, area.Right - size.Width));
        var y = Math.Clamp(bounds.Y + (bounds.Height - size.Height) / 2, area.Y, Math.Max(area.Y, area.Bottom - size.Height));
        var target = new PixelPoint(x, y);
        if (changedAnchor)
            MoveTo(target);
        else if (moveAt is null && (Math.Abs(Position.X - x) > 3 || Math.Abs(Position.Y - y) > 3))
            Position = target;
    }

    private void ApplyTopmost(bool value)
    {
        if (Topmost != value)
            Topmost = value;
        if (bubble.Topmost != value)
            bubble.Topmost = value;
    }

    private void MoveTo(PixelPoint target)
    {
        if (moveAt is not null && moveTo == target)
            return;
        if (Position == target)
        {
            moveAt = null;
            if (!docked)
                desktopPosition = null;
            return;
        }
        moveFrom = Position;
        moveTo = target;
        moveAt = now;
        UpdateAnimation();
    }

    // Saved place if it is still on a screen, else bottom right above the taskbar.
    private void PlaceAtStart()
    {
        var screens = Screens.All;
        if (settings.X is int x && settings.Y is int y &&
            screens.Any(s => s.WorkingArea.Contains(new PixelPoint(x + 20, y + 20))))
        {
            Position = new PixelPoint(x, y);
            ClampToScreen();
            return;
        }

        var area = (Screens.Primary ?? screens.FirstOrDefault())?.WorkingArea;
        if (area is not { } a)
            return;
        var size = PixelSize.FromSize(ClientSize, RenderScaling);
        Position = new PixelPoint(a.Right - size.Width - 24, a.Bottom - size.Height);
    }

    private void ClampToScreen()
    {
        if (Screens.ScreenFromWindow(this)?.WorkingArea is not { } area)
            return;
        var size = PixelSize.FromSize(ClientSize, RenderScaling);
        Position = new PixelPoint(
            Math.Clamp(Position.X, area.X, Math.Max(area.X, area.Right - size.Width)),
            Math.Clamp(Position.Y, area.Y, Math.Max(area.Y, area.Bottom - size.Height)));
    }

    private void Tick()
    {
        var time = now;
        if (fadeAt is { } start)
        {
            var blend = Ease((time - start).TotalMilliseconds / 190);
            PreviousBody.Opacity = 1 - blend;
            Body.Opacity = blend;
            if (blend >= 1)
                EndFade();
        }
        if (moveAt is { } travel)
        {
            var offset = Ease((time - travel).TotalMilliseconds / 340);
            Position = new PixelPoint(
                (int)Math.Round(moveFrom.X + (moveTo.X - moveFrom.X) * offset),
                (int)Math.Round(moveFrom.Y + (moveTo.Y - moveFrom.Y) * offset));
            if (offset >= 1)
            {
                moveAt = null;
                if (!docked)
                    desktopPosition = null;
            }
        }
        if (fadeAt is null && moveAt is null)
            animation.Stop();
    }

    private static double Ease(double value)
    {
        var t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        if (e.ClickCount == 2)
        {
            PanelRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (docked)
        {
            buddy.Pet();
            return;
        }
        moveAt = null;
        desktopPosition = null;
        dragStart = this.PointToScreen(e.GetPosition(this));
        dragOrigin = Position;
        moved = false;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (dragStart is not { } start)
            return;
        var point = this.PointToScreen(e.GetPosition(this));
        var dx = point.X - start.X;
        var dy = point.Y - start.Y;
        moved |= Math.Abs(dx) + Math.Abs(dy) > 5;
        if (moved)
            Position = new PixelPoint(dragOrigin.X + dx, dragOrigin.Y + dy);
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (dragStart is null || e.InitialPressMouseButton != MouseButton.Left)
            return;
        if (!moved)
            buddy.Pet();
        FinishDrag();
        e.Pointer.Capture(null);
    }

    private void FinishDrag()
    {
        if (dragStart is null)
            return;
        dragStart = null;
        if (!moved)
            return;
        ApplySettings();
        ClampToScreen();
        Remember();
    }

    /// <summary>Back on screen and in front, from the tray.</summary>
    public void Reappear()
    {
        if (!IsVisible)
            Show();
        ApplySettings();
    }

    public void HidePet()
    {
        Remember();
        Hide();
        dockTimer.Stop();
        StopIdleClip();
        UpdateAnimation();
        bubble.Quiet();
    }

    public void Remember()
    {
        var saved = desktopPosition ?? Position;
        settings.X = saved.X;
        settings.Y = saved.Y;
        settings.Save();
    }

    protected override void OnClosed(EventArgs e)
    {
        animation.Stop();
        dockTimer.Stop();
        settle.Stop();
        StopIdleClip();
        buddy.Changed -= OnBuddyChanged;
        bubble.Close();
        ReleaseTextures();
        base.OnClosed(e);
    }

    private void ReleaseTextures()
    {
        StopIdleClip();
        EndFade();
        Body.Source = null;
        foreach (var texture in textures.Values)
            texture.Dispose();
        textures.Clear();
    }

    private void OnSettings(object? sender, RoutedEventArgs e) => SettingsRequested?.Invoke(this, EventArgs.Empty);
    private void OnPanel(object? sender, RoutedEventArgs e) => PanelRequested?.Invoke(this, EventArgs.Empty);
    private void OnHide(object? sender, RoutedEventArgs e) => HidePet();

    private void OnQuit(object? sender, RoutedEventArgs e) => QuitRequested?.Invoke(this, EventArgs.Empty);
}
