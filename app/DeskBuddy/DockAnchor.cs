namespace DeskBuddy;

public sealed class DockAnchor
{
    private nint candidate;
    private TimeSpan since;
    private TimeSpan? lostAt;

    public nint Window { get; private set; }

    public nint Observe(nint next, bool ownWindow, bool attachedWindowVisible, TimeSpan now)
    {
        if (!attachedWindowVisible)
            Window = 0;
        if (next != candidate)
        {
            candidate = next;
            since = now;
        }

        if (ownWindow || next != 0 && next == Window)
            lostAt = null;
        else if (candidate != 0 && now - since >= TimeSpan.FromMilliseconds(350))
        {
            Window = candidate;
            lostAt = null;
        }
        else if (Window != 0)
        {
            lostAt ??= now;
            if (now - lostAt >= TimeSpan.FromMilliseconds(700))
                Window = 0;
        }
        return Window;
    }

    public void Clear()
    {
        Window = candidate = 0;
        lostAt = null;
    }
}
