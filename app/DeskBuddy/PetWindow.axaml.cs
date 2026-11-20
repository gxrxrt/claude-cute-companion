using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using DeskBuddy.Brain;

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
    private readonly ScaleTransform scale = new();
    private readonly RotateTransform tilt = new();
    private readonly TranslateTransform shift = new();
    private TimeSpan? startedAt;
    private TimeSpan now;
    // When the last hop began; null while she stands.
    private TimeSpan? hopAt;
    private Mood mood = Mood.Idle;
    private TimeSpan moodAt;

    public event EventHandler? QuitRequested;

    public PetWindow() : this(new Settings(), new Buddy())
    {
    }

    public PetWindow(Settings settings, Buddy buddy)
    {
        this.settings = settings;
        this.buddy = buddy;
        InitializeComponent();
        Body.Height = settings.Height;
        Body.RenderTransform = new TransformGroup { Children = { scale, tilt, shift } };
        Opened += (_, _) =>
        {
            // Placed once the window has its size from her picture.
            Dispatcher.UIThread.Post(PlaceAtStart, DispatcherPriority.Loaded);
            RequestAnimationFrame(Tick);
        };
        PositionChanged += (_, _) => bubble.Follow();
        PointerPressed += OnPointerPressed;
        buddy.Changed += OnBuddyChanged;
    }

    private void OnBuddyChanged()
    {
        if (buddy.Mood != mood)
        {
            mood = buddy.Mood;
            moodAt = now;
            if (mood is Mood.Happy or Mood.Dance or Mood.Attention or Mood.Wake or Mood.Pet)
                hopAt = now;
        }

        if (IsVisible)
            bubble.Say(this, buddy.Line, buddy.IsLineSticky, buddy.Waiting.Count);
    }

    // Saved place if it is still on a screen, else bottom right above the taskbar.
    private void PlaceAtStart()
    {
        var screens = Screens.All;
        if (settings.X is int x && settings.Y is int y &&
            screens.Any(s => s.WorkingArea.Contains(new PixelPoint(x + 20, y + 20))))
        {
            Position = new PixelPoint(x, y);
            return;
        }

        var area = (Screens.Primary ?? screens.FirstOrDefault())?.WorkingArea;
        if (area is not { } a)
            return;
        var size = PixelSize.FromSize(ClientSize, RenderScaling);
        Position = new PixelPoint(a.Right - size.Width - 24, a.Bottom - size.Height);
    }

    private void Tick(TimeSpan time)
    {
        startedAt ??= time;
        now = time - startedAt.Value;
        Animate((now - moodAt).TotalSeconds, now.TotalSeconds);
        RequestAnimationFrame(Tick);
    }

    /// <summary>
    /// Her motion for the mood: <paramref name="m"/> seconds into the mood,
    /// <paramref name="t"/> seconds since she started.
    /// </summary>
    private void Animate(double m, double t)
    {
        var h = settings.Height;
        double sx = 1, sy = 1, angle = 0, x = 0, y = 0;

        // Breathing, under everything: slower and deeper asleep or tired.
        var slow = mood is Mood.Sleep or Mood.Tired;
        var b = Math.Sin(t * Math.PI * 2 / (slow ? 5.0 : 3.4));
        sy += (slow ? 0.022 : 0.014) * b;
        sx -= (slow ? 0.010 : 0.006) * b;

        switch (mood)
        {
            case Mood.Typing or Mood.Writing or Mood.Terminal or Mood.Agent:
                // busy little bob
                y -= Math.Abs(Math.Sin(t * Math.PI * 2 * 2.2)) * h * 0.012;
                break;
            case Mood.Reading or Mood.Searching or Mood.Web or Mood.Look:
                // head tilts side to side, slowly
                angle = Math.Sin(t * Math.PI * 2 / 2.6) * 2.5;
                break;
            case Mood.Attention:
                // a hop every 1.4 s and a wiggle
                if (hopAt is null && m % 1.4 < 0.05)
                    hopAt = now;
                angle = Math.Sin(t * Math.PI * 2 * 1.6) * 3;
                break;
            case Mood.Dance:
                x = Math.Sin(t * Math.PI * 2 * 1.2) * h * 0.04;
                angle = Math.Sin(t * Math.PI * 2 * 1.2) * 6;
                if (hopAt is null && m % 0.8 < 0.05)
                    hopAt = now;
                break;
            case Mood.Happy or Mood.Smug:
                angle = Math.Sin(t * Math.PI * 2 * 0.8) * 3;
                break;
            case Mood.Oops:
                // a startled shake, settling
                x = Math.Sin(m * Math.PI * 2 * 9) * h * 0.02 * Math.Max(0, 1 - m / 0.7);
                break;
            case Mood.Wake:
                x = Math.Sin(m * Math.PI * 2 * 7) * h * 0.015 * Math.Max(0, 1 - m / 0.6);
                break;
            case Mood.Compact:
                // squashing the pages down
                var squash = (Math.Sin(t * Math.PI * 2 * 1.5) + 1) / 2;
                sy *= 1 - 0.06 * squash;
                sx *= 1 + 0.04 * squash;
                break;
            case Mood.Sleep:
                angle = 5;
                break;
            case Mood.Tired:
                sy *= 0.97;
                angle = 2;
                break;
            case Mood.Stretch:
                sy *= 1 + 0.04 * Math.Sin(Math.Min(1, m / 2.5) * Math.PI);
                break;
            case Mood.Yawn:
                sy *= 1 + 0.02 * Math.Sin(Math.Min(1, m / 2.5) * Math.PI);
                break;
            case Mood.Pet:
                angle = Math.Sin(t * Math.PI * 2 * 2.5) * 4;
                break;
        }

        // A hop: up and back down in 0.45 s, a little squash on landing.
        if (hopAt is { } began)
        {
            var p = (now - began).TotalSeconds / 0.45;
            if (p >= 1)
            {
                hopAt = null;
            }
            else
            {
                y -= Math.Sin(p * Math.PI) * h * 0.09;
                if (p > 0.85)
                    sy *= 0.96;
            }
        }

        scale.ScaleX = sx;
        scale.ScaleY = sy;
        tilt.Angle = angle;
        shift.X = x;
        shift.Y = y;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        // The system drags the window until the button comes up; she did not
        // move, so it was a click: she hops and purrs.
        var before = Position;
        BeginMoveDrag(e);
        if (Position == before)
        {
            hopAt ??= now;
            buddy.Pet();
        }
        else
        {
            Remember();
        }
    }

    /// <summary>Back on screen and in front, from the tray.</summary>
    public void Reappear()
    {
        Show();
        Topmost = false;
        Topmost = true;
        hopAt = now;
    }

    public void Remember()
    {
        settings.X = Position.X;
        settings.Y = Position.Y;
        settings.Height = Body.Height;
        settings.Save();
    }

    private void Resize(double factor)
    {
        // Keep her feet where they were.
        var bottom = Position.Y + PixelSize.FromSize(ClientSize, RenderScaling).Height;
        Body.Height = Math.Clamp(Math.Round(Body.Height * factor), 120, 640);
        settings.Height = Body.Height;
        Dispatcher.UIThread.Post(() =>
        {
            var height = PixelSize.FromSize(ClientSize, RenderScaling).Height;
            Position = new PixelPoint(Position.X, bottom - height);
            Remember();
        }, DispatcherPriority.Background);
    }

    protected override void OnClosed(EventArgs e)
    {
        bubble.Close();
        base.OnClosed(e);
    }

    private void OnSmaller(object? sender, RoutedEventArgs e) => Resize(1 / 1.25);

    private void OnBigger(object? sender, RoutedEventArgs e) => Resize(1.25);

    private void OnQuit(object? sender, RoutedEventArgs e) => QuitRequested?.Invoke(this, EventArgs.Empty);
}
