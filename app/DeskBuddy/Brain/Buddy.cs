using DeskBuddy.Bridge;

namespace DeskBuddy.Brain;

public sealed class Buddy
{
    private sealed class Session
    {
        public string? Model;
        public string? Turn;
        public bool Finished;
        public bool Working;
        public bool Compacting;
        public bool Waiting;
        public string? Attention;
        public Mood Activity = Mood.Typing;
        public DateTimeOffset Seen;
        public DateTimeOffset? Started;
    }

    private readonly Dictionary<string, Session> sessions = new();
    private readonly TimeProvider time;
    private Session? latest;
    private Session? followed;
    private Mood? reaction;
    private DateTimeOffset reactionUntil;
    private bool manualReaction;
    private int lastWaiting;
    private bool desktopAway;
    private bool batteryLow;
    private DateTimeOffset nextIdleEvent;
    private bool lowUsage;
    private Settings? options;

    public Buddy(TimeProvider? time = null)
    {
        this.time = time ?? TimeProvider.System;
        nextIdleEvent = this.time.GetUtcNow().AddSeconds(35);
    }

    public Mood Mood { get; private set; } = Mood.Idle;
    public string? Model { get; private set; }
    public DateTimeOffset? LastCodexSignal { get; private set; }
    public int WaitingCount => sessions.Values.Count(s => s.Waiting);
    public int WorkingCount => sessions.Values.Count(s => s.Working || s.Compacting);
    public int OtherWaitingCount => WaitingCount - (followed?.Waiting == true ? 1 : 0);
    public bool IsDesktopAway => desktopAway;
    public bool NeedsAnswer { get; private set; }
    public event Action? Changed;

    public void Apply(CodexEvent e)
    {
        var now = time.GetUtcNow();
        LastCodexSignal = now;
        if (e.Kind == "SessionEnd")
        {
            Forget(e.Session);
            Refresh(now);
            return;
        }

        if (!sessions.TryGetValue(e.Session, out var s))
        {
            if (sessions.Count >= 128)
            {
                var oldestIdle = sessions.Where(pair => !pair.Value.Working && !pair.Value.Compacting && !pair.Value.Waiting)
                    .OrderBy(pair => pair.Value.Seen).Select(pair => pair.Key).FirstOrDefault();
                if (oldestIdle is null)
                    return;
                Forget(oldestIdle);
            }
            sessions[e.Session] = s = new Session();
        }

        if (e.Kind != "UserPromptSubmit" && e.Turn is { } turn && s.Turn is { } current && turn != current)
            return;
        if (s.Finished && e.Turn is not null && e.Turn == s.Turn && e.Kind != "UserPromptSubmit")
            return;

        s.Model = e.Model ?? s.Model;
        s.Seen = now;
        latest = s;
        switch (e.Kind)
        {
            case "UserPromptSubmit":
                s.Turn = e.Turn;
                s.Finished = false;
                s.Working = true;
                s.Started = now;
                s.Compacting = false;
                s.Waiting = false;
                s.Activity = Mood.Typing;
                if (followed == s || followed is null)
                    reaction = null;
                break;
            case "PreToolUse":
                s.Turn ??= e.Turn;
                s.Working = true;
                s.Waiting = e.Tool is "request_user_input" || e.Tool?.EndsWith("__request_user_input", StringComparison.Ordinal) == true;
                s.Attention = s.Waiting ? "question" : null;
                s.Activity = Moods.OfTool(e.Tool) ?? Mood.Typing;
                break;
            case "PostToolUse":
                s.Waiting = false;
                s.Activity = Mood.Typing;
                if (e.Failed && followed == s && options?.Focus != true)
                    React(Mood.Oops, now, 2);
                break;
            case "PermissionRequest":
                s.Turn ??= e.Turn;
                s.Working = true;
                s.Waiting = true;
                s.Attention = "permission";
                break;
            case "PreCompact":
                s.Compacting = true;
                break;
            case "PostCompact":
                s.Compacting = false;
                break;
            case "Stop":
            case "Interrupt":
                if (e.Kind == "Stop" && s.Working && followed == s)
                {
                    var length = s.Started is { } started ? now - started : TimeSpan.Zero;
                    var finish = length >= TimeSpan.FromMinutes(1) ? Mood.Smug
                        : length >= TimeSpan.FromSeconds(8) && Random.Shared.Next(5) == 0 ? Mood.Dance : Mood.Happy;
                    React(finish, now);
                }
                s.Working = false;
                s.Compacting = false;
                s.Waiting = false;
                s.Finished = true;
                break;
        }

        Refresh(now);
    }

    public void Pet()
    {
        Interact(Mood.Pet);
    }

    public void Interact(Mood activity)
    {
        var now = time.GetUtcNow();
        React(activity, now, manual: true);
        Refresh(now);
    }

    public void Configure(Settings settings)
    {
        options = settings;
        Refresh(time.GetUtcNow());
    }

    public void UpdateUsage(Usage? usage)
    {
        lowUsage = usage is not null && options is { } s && usage.IsLow(s.FiveHourThreshold, s.WeekThreshold);
        Refresh(time.GetUtcNow());
    }

    public void ObserveDesktop(TimeSpan idle, bool lowBattery)
    {
        var now = time.GetUtcNow();
        var away = idle >= TimeSpan.FromMinutes(5);
        if (desktopAway && !away)
        {
            if (options is { Ambient: true, Focus: false })
                React(Mood.Wake, now);
        }
        desktopAway = away;
        if (options is { ReactToPower: true, Focus: false } && !batteryLow && lowBattery)
            React(Mood.Battery, now, 5);
        batteryLow = lowBattery;
    }

    private void React(Mood mood, DateTimeOffset now, int seconds = 3, bool manual = false)
    {
        reaction = mood;
        reactionUntil = now.AddSeconds(seconds);
        manualReaction = manual;
    }

    public void Tick()
    {
        var now = time.GetUtcNow();
        foreach (var (id, s) in sessions)
        {
            var expiry = s.Waiting ? TimeSpan.FromHours(2) : TimeSpan.FromMinutes(30);
            if (now - s.Seen > expiry)
                Forget(id);
        }
        if (options is { Ambient: true, Focus: false } && now >= nextIdleEvent && !desktopAway &&
            Mood == Mood.Idle && WaitingCount == 0 && WorkingCount == 0)
        {
            var actions = new[] { Mood.Tea, Mood.Stretch, Mood.Reading, Mood.Note, Mood.Yawn, Mood.Look };
            React(actions[Random.Shared.Next(actions.Length)], now, 4);
            nextIdleEvent = now.AddSeconds(Random.Shared.Next(55, 115));
        }
        Refresh(now);
    }

    private void Refresh(DateTimeOffset now)
    {
        if (followed is null || !IsActive(followed))
            followed = sessions.Values.Where(s => s.Waiting).MaxBy(s => s.Seen)
                ?? sessions.Values.Where(IsActive).MaxBy(s => s.Seen)
                ?? followed ?? latest;
        var active = followed is { } s && IsActive(s) ? s : null;
        var model = followed?.Model;
        var brief = reaction is { } held && now < reactionUntil && (manualReaction || options?.Focus != true)
            ? held : (Mood?)null;
        var mood = active?.Waiting == true ? Mood.Attention
            : brief == Mood.Oops ? Mood.Oops
            : (active?.Compacting == true ? Mood.Compact : active?.Activity)
            ?? brief ?? (options?.SleepWhenIdle != false && desktopAway
                ? Mood.Sleep : lowUsage && options is { ReadUsage: true } ? Mood.Tired : Mood.Idle);
        var count = WaitingCount;
        var question = active?.Waiting == true && active.Attention == "question";
        if (mood == Mood && model == Model && count == lastWaiting && question == NeedsAnswer)
            return;
        Mood = mood;
        Model = model;
        lastWaiting = count;
        NeedsAnswer = question;
        Changed?.Invoke();
    }

    private static bool IsActive(Session s) => s.Working || s.Compacting || s.Waiting;

    private void Forget(string id)
    {
        if (!sessions.Remove(id, out var removed))
            return;
        if (removed == followed) followed = null;
        if (removed == latest) latest = null;
    }
}
