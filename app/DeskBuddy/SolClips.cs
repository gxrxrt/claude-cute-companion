using DeskBuddy.Brain;

namespace DeskBuddy;

public readonly record struct SpriteFrame(Pose Pose, int Milliseconds, string? Accent = null);

public sealed record SpriteClip(bool Loop, params SpriteFrame[] Frames);

/// <summary>Sol's artwork and timing for the Opus reactions.</summary>
public static class SolClips
{
    public static SpriteClip Blink { get; } = new(false, new SpriteFrame(Pose.Blink, 110));
    public static SpriteClip BlinkPreview { get; } = new(false, new SpriteFrame(Pose.Blink, 7900));
    public static SpriteClip Stretch { get; } = new(false,
        new SpriteFrame(Pose.Stand, 100), new(Pose.StretchIn, 190), new(Pose.StretchMid, 160),
        new(Pose.Stretch, 850), new(Pose.StretchMid, 180), new(Pose.StretchIn, 190), new(Pose.Stand, 120));

    private static readonly IReadOnlyDictionary<Mood, SpriteClip> Clips = new Dictionary<Mood, SpriteClip>
    {
        [Mood.Writing] = new(true, new SpriteFrame(Pose.Work, 470, "✎"), new(Pose.Work, 410)),
        [Mood.Attention] = Cycle(Pose.Attention, "!", 550, 850),
        [Mood.Happy] = Cycle(Pose.Happy, "✦", 370, 310),
        [Mood.Oops] = new(false, new SpriteFrame(Pose.Oops, 480, "💧"), new(Pose.Oops, 800)),
        [Mood.Reading] = new(true, new SpriteFrame(Pose.Reading, 1550), new(Pose.ReadingAlt, 550)),
        [Mood.Searching] = Cycle(Pose.Search, "?", 450, 850),
        [Mood.Terminal] = Pair(Pose.Terminal, Pose.TerminalAlt, 470),
        [Mood.Web] = new(true, new SpriteFrame(Pose.Work, 650, "🌐"), new(Pose.Work, 640, "🌍")),
        [Mood.Agent] = new(true, new SpriteFrame(Pose.Agent, 420, "·"), new(Pose.Agent, 420, "··"), new(Pose.Agent, 600, "···")),
        [Mood.Compact] = Cycle(Pose.Compact, "↧", 440, 420),
        [Mood.Sleep] = new(true, new SpriteFrame(Pose.Sleep, 850, "z"), new(Pose.Sleep, 850, "z Z"), new(Pose.Sleep, 1450)),
        [Mood.Wake] = new(false, new SpriteFrame(Pose.Sleep, 180), new(Pose.Wake, 930), new(Pose.Stand, 350)),
        [Mood.Yawn] = new(false, new SpriteFrame(Pose.Yawn, 680), new(Pose.Stand, 130)),
        [Mood.Stretch] = Stretch,
        [Mood.Tea] = new(false, new SpriteFrame(Pose.Tea, 750), new(Pose.Sip, 1250), new(Pose.Tea, 600)),
        [Mood.Look] = new(false, new SpriteFrame(Pose.LookLeft, 700), new(Pose.LookRight, 860), new(Pose.Stand, 140)),
        [Mood.Smug] = Cycle(Pose.Smug, "✦", 720, 460),
        [Mood.Dance] = new(true, new SpriteFrame(Pose.DanceLeft, 360, "♪"), new(Pose.DanceRight, 360, "♫")),
    };

    public static SpriteClip? For(Mood mood) => Clips.GetValueOrDefault(mood);

    public static bool Types(Mood mood) => mood is Mood.Typing or Mood.Writing or Mood.Web;

    private static SpriteClip Pair(Pose first, Pose second, int ms) =>
        new(true, new SpriteFrame(first, ms), new SpriteFrame(second, ms));

    private static SpriteClip Cycle(Pose pose, string symbol, int on, int off) =>
        new(true, new SpriteFrame(pose, on, symbol), new SpriteFrame(pose, off));
}
