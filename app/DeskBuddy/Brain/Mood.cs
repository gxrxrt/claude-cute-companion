namespace DeskBuddy.Brain;

public enum Mood
{
    Idle,
    Typing,
    Attention,
    Happy,
    Oops,
    // what Claude is busy with, by tool
    Reading,
    Searching,
    Writing,
    Terminal,
    Web,
    Agent,
    Compact,
    // life between turns
    Sleep,
    Wake,
    Yawn,
    Stretch,
    Sip,
    Look,
    // a good finish: smug after a long turn, a dance when nothing failed
    Smug,
    Dance,
    // petted
    Pet,
    // the limits run low
    Tired,
}

public static class Moods
{
    /// <summary>Moods with nothing going on: she wanders between these.</summary>
    public static bool IsCalm(Mood m) =>
        m is Mood.Idle or Mood.Sleep or Mood.Wake or Mood.Yawn or Mood.Stretch or Mood.Sip or Mood.Look or Mood.Tired;

    /// <summary>What a Claude tool looks like on her; null for a tool that shows nothing.</summary>
    public static Mood? OfTool(string? tool) => tool switch
    {
        "Read" or "NotebookRead" => Mood.Reading,
        "Grep" or "Glob" or "LS" or "ToolSearch" => Mood.Searching,
        "Edit" or "MultiEdit" or "Write" or "NotebookEdit" => Mood.Writing,
        "Bash" or "PowerShell" or "Monitor" => Mood.Terminal,
        "WebSearch" or "WebFetch" => Mood.Web,
        "Agent" or "Task" => Mood.Agent,
        { } t when t.Contains("browser", StringComparison.OrdinalIgnoreCase) ||
                   t.Contains("chrome", StringComparison.OrdinalIgnoreCase) => Mood.Web,
        _ => null,
    };
}
