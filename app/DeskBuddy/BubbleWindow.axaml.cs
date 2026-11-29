using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace DeskBuddy;

/// <summary>
/// Her speech bubble: a window of its own above her head, shown only while she
/// talks, so her own window stays as small as she is. A click dismisses it.
/// </summary>
public partial class BubbleWindow : Window
{
    private readonly DispatcherTimer hideTimer = new();
    private Window? owner;
    private double headOffset;

    public BubbleWindow()
    {
        InitializeComponent();
        hideTimer.Tick += (_, _) =>
        {
            hideTimer.Stop();
            Hide();
        };
        PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                Hide();
        };
        Resized += (_, _) => Follow();
    }

    /// <summary>
    /// Says <paramref name="line"/> over <paramref name="pet"/>; sticky lines stay
    /// until replaced, others fade after a few seconds. A badge counts the sessions
    /// waiting for you.
    /// </summary>
    public void Say(Window pet, string line, bool sticky, int waiting, IBrush accent, double headOffset)
    {
        owner = pet;
        this.headOffset = headOffset;
        Text.Text = line;
        Badge.IsVisible = waiting > 1;
        Badge.Background = accent;
        BadgeText.Text = waiting.ToString();
        if (!IsVisible)
            Show();
        Follow();
        hideTimer.Stop();
        if (!sticky)
        {
            // longer lines stay longer
            hideTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(2.5 + line.Length * 0.08, 3.5, 8));
            hideTimer.Start();
        }
    }

    public void Quiet()
    {
        hideTimer.Stop();
        Hide();
    }

    /// <summary>Above her head, centered, kept on her screen.</summary>
    public void Follow()
    {
        if (owner is null || !IsVisible)
            return;
        var me = PixelSize.FromSize(ClientSize, RenderScaling);
        var pet = PixelSize.FromSize(owner.ClientSize, owner.RenderScaling);
        var x = owner.Position.X + pet.Width / 2 - me.Width / 2;
        // her window has a little air above her head
        var y = owner.Position.Y - me.Height + (int)((16 + headOffset) * owner.RenderScaling);
        if (Screens.ScreenFromWindow(owner)?.WorkingArea is { } area)
        {
            x = Math.Clamp(x, area.X, Math.Max(area.X, area.Right - me.Width));
            if (y < area.Y)
                y = Math.Min(area.Bottom - me.Height, owner.Position.Y + pet.Height);
        }
        Position = new PixelPoint(x, y);
    }
}
