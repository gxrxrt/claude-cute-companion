using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DeskBuddy.Brain;

namespace DeskBuddy;

public enum Pose
{
    Stand,
    Work,
    Attention,
    Happy,
    Sleep,
    Reading,
    Writing,
    Search,
    Tea,
    Stretch,
    Oops,
    Tired,
    Pet,
    Blink,
    Yawn,
    StretchIn,
    StretchMid,
    Terminal,
    Agent,
    Compact,
    LookLeft,
    LookRight,
    Smug,
    DanceLeft,
    DanceRight,
    TerminalAlt,
    ReadingAlt,
    Sip,
    Wake,
}

public sealed record Skin(string Id, string Name, string File, string Accent, bool HasPoses = false)
{
    public IBrush Brush { get; } = new SolidColorBrush(Color.Parse(Accent));
    public Pose PoseFor(Mood mood) => !HasPoses ? Pose.Stand : mood switch
    {
        Mood.Reading when Id == "sol" => Pose.Reading,
        Mood.Note when Id == "sol" => Pose.Writing,
        Mood.Terminal when Id == "sol" => Pose.Terminal,
        Mood.Agent when Id == "sol" => Pose.Agent,
        Mood.Compact when Id == "sol" => Pose.Compact,
        Mood.Searching when Id == "sol" => Pose.Search,
        Mood.Tea when Id == "sol" => Pose.Tea,
        Mood.Stretch when Id == "sol" => Pose.Stretch,
        Mood.Wake when Id == "sol" => Pose.Wake,
        Mood.Look when Id == "sol" => Pose.LookLeft,
        Mood.Smug when Id == "sol" => Pose.Smug,
        Mood.Dance when Id == "sol" => Pose.DanceLeft,
        Mood.Yawn when Id == "sol" => Pose.Yawn,
        Mood.Blink when Id == "sol" => Pose.Blink,
        Mood.Oops when Id == "sol" => Pose.Oops,
        Mood.Tired or Mood.Battery when Id == "sol" => Pose.Tired,
        Mood.Pet when Id == "sol" => Pose.Pet,
        Mood.Typing or Mood.Terminal or Mood.Writing or Mood.Agent or Mood.Compact
            or Mood.Reading or Mood.Searching or Mood.Web => Pose.Work,
        Mood.Attention => Pose.Attention,
        Mood.Happy or Mood.Smug or Mood.Dance => Pose.Happy,
        Mood.Sleep => Pose.Sleep,
        Mood.Tea or Mood.Tired or Mood.Battery => Pose.Sleep,
        Mood.Note => Pose.Work,
        Mood.Stretch or Mood.Pet or Mood.Wake => Pose.Happy,
        Mood.Oops => Pose.Attention,
        _ => Pose.Stand,
    };

    public Bitmap Load(Pose pose = Pose.Stand)
    {
        var file = pose switch
        {
            Pose.Stand => File,
            Pose.StretchIn => $"{File}-stretch-in",
            Pose.StretchMid => $"{File}-stretch-mid",
            Pose.LookLeft => $"{File}-look-left",
            Pose.LookRight => $"{File}-look-right",
            Pose.DanceLeft => $"{File}-dance-left",
            Pose.DanceRight => $"{File}-dance-right",
            Pose.TerminalAlt => $"{File}-terminal-alt",
            Pose.ReadingAlt => $"{File}-reading-alt",
            _ => $"{File}-{pose.ToString().ToLowerInvariant()}",
        };
        using var stream = AssetLoader.Open(new Uri($"avares://DeskBuddy/Assets/{file}.png"));
        return new Bitmap(stream);
    }
}

public static class Skins
{
    public static readonly Skin[] All =
    [
        new("sol", "Sol", "sol", "#FFD588", HasPoses: true),
        new("astra", "Astra", "astra", "#D7C0FF", HasPoses: true),
        new("luna", "Luna", "luna", "#B4C9FF"),
        new("terra", "Terra", "terra", "#B8DDA7"),
        new("classic", "Кошечка", "stand", "#B4EDA6"),
    ];

    public static Skin Resolve(string selection, string? model, string fallback = "sol")
    {
        if (selection != "auto")
            return All.FirstOrDefault(s => s.Id == selection) ?? All[0];

        var parts = model?.Split(['-', '_', '.', ':'], StringSplitOptions.RemoveEmptyEntries) ?? [];
        return All.FirstOrDefault(s => parts.Contains(s.Id, StringComparer.OrdinalIgnoreCase)) ??
            All.FirstOrDefault(s => s.Id == fallback) ?? All[0];
    }
}
