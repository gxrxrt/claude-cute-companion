using DeskBuddy.Bridge;

namespace DeskBuddy.Brain;

/// <summary>
/// Her mind: what every Claude session is doing, and from that what she does and
/// says. Fed events from the bridge and a tick every 600 ms; everything runs on the
/// UI thread.
/// </summary>
public sealed class Buddy
{
    private sealed class Session
    {
        public required string Id;
        public string Project = "";
        public string? Model;
        public bool IsRunning;
        public Mood? Busy;
        // A permission prompt, a question, or the app's question card waits for you.
        public string? Waiting;
        public DateTime SeenAt;
        public DateTime StartedAt;
        public bool HadError;
        public TalkContext Context = new();
    }

    // Quiet this long and she dozes off.
    private static readonly TimeSpan SleepAfter = TimeSpan.FromMinutes(5);
    // A session that sends nothing (not even its 30 s ping) this long has gone.
    private static readonly TimeSpan Gone = TimeSpan.FromMinutes(3);
    private static readonly (Mood Mood, double Seconds)[] Fidgets =
        [(Mood.Yawn, 2.5), (Mood.Stretch, 2.5), (Mood.Sip, 5), (Mood.Look, 4)];

    private readonly Dictionary<string, Session> sessions = new();
    private readonly Random random = new();
    private Session? focus;
    private Mood? held;
    private DateTime heldUntil;
    private DateTime quietSince = DateTime.Now;
    private DateTime nextFidget = DateTime.Now.AddSeconds(20);
    private DateTime nextChatter = DateTime.Now.AddSeconds(40);
    private double? energyLeft;
    private double? contextFill;

    /// <summary>Below this percent left of a rate-limit window she is tired; 0 never.</summary>
    public double TiredAt { get; set; } = 20;

    public Mood Mood { get; private set; } = Mood.Idle;

    public string Line { get; private set; } = "";

    /// <summary>The line should stay up until the mood changes (she waits for you).</summary>
    public bool IsLineSticky => Mood == Mood.Attention;

    /// <summary>Projects whose session waits for you, oldest first.</summary>
    public IReadOnlyList<string> Waiting =>
        sessions.Values.Where(s => s.Waiting is not null).OrderBy(s => s.SeenAt).Select(s => s.Project).ToList();

    public int SessionCount => sessions.Count;

    /// <summary>Her mood or line changed: redraw, and show the line.</summary>
    public event Action? Changed;

    public void Apply(BuddyEvent e)
    {
        var now = DateTime.Now;
        if (e.Kind == "bye")
        {
            if (sessions.Remove(e.Session, out var gone) && focus == gone)
                focus = null;
            Resolve(now, fresh: false);
            return;
        }

        if (!sessions.TryGetValue(e.Session, out var s))
            sessions[e.Session] = s = new Session { Id = e.Session, StartedAt = now };
        s.SeenAt = now;
        if (!string.IsNullOrEmpty(e.Project))
            s.Project = e.Project;
        if (!string.IsNullOrEmpty(e.Model))
            s.Model = e.Model;

        var fresh = false;
        switch (e.Kind)
        {
            case "turn.start":
                s.IsRunning = true;
                s.Busy = null;
                s.Waiting = null;
                s.HadError = false;
                s.StartedAt = now;
                focus = s;
                quietSince = now;
                // asleep, she startles awake first
                if (Mood == Mood.Sleep)
                    Hold(Mood.Wake, 1.8, now);
                fresh = true;
                break;
            case "tool":
                s.Busy = Moods.OfTool(e.Tool);
                s.Context = s.Context with { File = e.File, Cmd = e.Cmd, Site = e.Site };
                focus = s;
                quietSince = now;
                fresh = s.Busy is not null;
                break;
            case "tool.done":
                s.Busy = null;
                // a permission or a question was answered: the tool ran
                if (s.Waiting is "ask" or "question")
                    s.Waiting = null;
                if (e.Reason == "error")
                {
                    s.HadError = true;
                    Hold(Mood.Oops, 1.5, now);
                }
                break;
            case "attention":
                s.Waiting = e.Reason ?? "ask";
                quietSince = now;
                fresh = true;
                break;
            case "turn.done":
                s.IsRunning = false;
                s.Busy = null;
                if (s.Waiting is "ask" or "question")
                    s.Waiting = null;
                quietSince = now;
                if (e.Reason == "answer")
                {
                    var tookLong = (e.DurationMs ?? (now - s.StartedAt).TotalMilliseconds) >= 60_000;
                    Hold(tookLong ? Mood.Smug : !s.HadError ? Mood.Dance : Mood.Happy, 4, now);
                }
                else if (e.Reason != "aborted")
                {
                    Hold(Mood.Oops, 4, now);
                }
                fresh = true;
                break;
            case "compact":
                if (e.Reason == "done")
                    held = held == Mood.Compact ? null : held;
                else
                    Hold(Mood.Compact, 60, now);
                fresh = true;
                break;
            case "measure":
                if (e.Limits is { Count: > 0 } limits)
                    energyLeft = Math.Max(0, 100 - limits.Values.Max());
                if (e.Context is { } c)
                    contextFill = c;
                break;
        }

        Resolve(now, fresh);
    }

    /// <summary>Clicked: a short purr.</summary>
    public void Pet()
    {
        var now = DateTime.Now;
        Hold(Mood.Pet, 2.5, now);
        quietSince = now;
        Resolve(now, fresh: true);
    }

    public void Tick()
    {
        var now = DateTime.Now;
        foreach (var gone in sessions.Values.Where(s => now - s.SeenAt > Gone).ToList())
        {
            sessions.Remove(gone.Id);
            if (focus == gone)
                focus = null;
        }

        if (held is not null && now >= heldUntil)
            held = null;

        // Between turns: fidget now and then, doze off after a while.
        if (held is null && !sessions.Values.Any(s => s.IsRunning || s.Waiting is not null))
        {
            if (Mood != Mood.Sleep && now - quietSince > SleepAfter)
            {
                Hold(Mood.Sleep, double.MaxValue / 4, now);
            }
            else if (Mood is Mood.Idle && now >= nextFidget)
            {
                var night = now.Hour < 6;
                var (mood, seconds) = night && random.NextDouble() < 0.6 ? Fidgets[0] : Fidgets[random.Next(Fidgets.Length)];
                Hold(mood, seconds, now);
                nextFidget = now.AddSeconds(seconds + 15 + random.Next(25));
            }
        }

        Resolve(now, fresh: false);
        // a new line now and then while nothing happens
        if ((Mood is Mood.Idle or Mood.Tired) && now >= nextChatter)
        {
            nextChatter = now.AddSeconds(35 + random.Next(30));
            Line = LineOf(Mood, now);
            Changed?.Invoke();
        }
    }

    private void Hold(Mood mood, double seconds, DateTime now)
    {
        held = mood;
        heldUntil = seconds > 1e9 ? DateTime.MaxValue : now.AddSeconds(seconds);
    }

    // What she does now, by priority: someone waits for you; something just
    // happened; Claude is working; she rests.
    private void Resolve(DateTime now, bool fresh)
    {
        Mood next;
        if (sessions.Values.Any(s => s.Waiting is not null))
            next = Mood.Attention;
        else if (held is { } h && (h is not Mood.Sleep || !sessions.Values.Any(s => s.IsRunning)))
            next = h;
        else if (focus is { IsRunning: true } f)
            next = f.Busy ?? Mood.Typing;
        else if (sessions.Values.FirstOrDefault(s => s.IsRunning) is { } other)
            next = other.Busy ?? Mood.Typing;
        else
            next = TiredAt > 0 && energyLeft < TiredAt ? Mood.Tired : Mood.Idle;

        if (held == Mood.Sleep && next != Mood.Sleep)
            held = null;

        if (next != Mood || fresh)
        {
            Mood = next;
            Line = LineOf(next, now);
            Changed?.Invoke();
        }
    }

    private string LineOf(Mood mood, DateTime now)
    {
        var waiting = sessions.Values.Where(s => s.Waiting is not null).OrderBy(s => s.SeenAt).FirstOrDefault();
        var source = mood == Mood.Attention ? waiting : focus;
        var context = (source?.Context ?? new TalkContext()) with
        {
            Project = source?.Project,
            Left = energyLeft,
            Ctx = contextFill,
            IsNight = now.Hour < 6,
        };
        var line = Talk.LineFor(mood, context, random.NextDouble());
        // several sessions: say whose turn it was
        if (sessions.Count > 1 && source is not null && mood is Mood.Smug or Mood.Dance or Mood.Happy or Mood.Oops)
            line = $"{source.Project}: {line}";
        return line;
    }
}
