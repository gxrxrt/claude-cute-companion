using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace DeskBuddy;

/// <summary>
/// Her window: no frame, transparent, over every other window. She breathes,
/// hops when clicked, and goes where she is dragged.
/// </summary>
public partial class PetWindow : Window
{
    private readonly Settings settings;
    private readonly ScaleTransform breath = new();
    private readonly TranslateTransform hop = new();
    private TimeSpan? startedAt;
    private TimeSpan now;
    // When the last hop began; null while she stands.
    private TimeSpan? hopAt;

    public event EventHandler? QuitRequested;

    public PetWindow() : this(new Settings())
    {
    }

    public PetWindow(Settings settings)
    {
        this.settings = settings;
        InitializeComponent();
        Body.Height = settings.Height;
        Body.RenderTransform = new TransformGroup { Children = { breath, hop } };
        Opened += (_, _) =>
        {
            // Placed once the window has its size from her picture.
            Avalonia.Threading.Dispatcher.UIThread.Post(PlaceAtStart, Avalonia.Threading.DispatcherPriority.Loaded);
            RequestAnimationFrame(Tick);
        };
        PointerPressed += OnPointerPressed;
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
        var t = now.TotalSeconds;

        // Breathing: a slow rise of the chest, wider as she breathes out.
        var b = Math.Sin(t * Math.PI * 2 / 3.4);
        breath.ScaleY = 1 + 0.014 * b;
        breath.ScaleX = 1 - 0.006 * b;

        // A hop: up and back down in 0.45 s, a little squash on landing.
        if (hopAt is { } began)
        {
            var p = (now - began).TotalSeconds / 0.45;
            if (p >= 1)
            {
                hopAt = null;
                hop.Y = 0;
            }
            else
            {
                hop.Y = -Math.Sin(p * Math.PI) * settings.Height * 0.09;
                if (p > 0.85)
                    breath.ScaleY *= 0.96;
            }
        }

        RequestAnimationFrame(Tick);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        // The system drags the window until the button comes up; she did not
        // move, so it was a click: she hops.
        var before = Position;
        BeginMoveDrag(e);
        if (Position == before)
            hopAt ??= now;
        else
            Remember();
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
        var bottom = Position.Y + PixelSize.FromSize(Bounds.Size, RenderScaling).Height;
        Body.Height = Math.Clamp(Math.Round(Body.Height * factor), 96, 480);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var height = PixelSize.FromSize(Bounds.Size, RenderScaling).Height;
            Position = new PixelPoint(Position.X, bottom - height);
            Remember();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void OnSmaller(object? sender, RoutedEventArgs e) => Resize(1 / 1.25);

    private void OnBigger(object? sender, RoutedEventArgs e) => Resize(1.25);

    private void OnQuit(object? sender, RoutedEventArgs e) => QuitRequested?.Invoke(this, EventArgs.Empty);
}
