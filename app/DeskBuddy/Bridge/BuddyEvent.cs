namespace DeskBuddy.Bridge;

/// <summary>
/// One thing that happened in a Claude Code session, as the desk-buddy mod sends it
/// (docs/PLAN.md, "Bridge protocol").
/// </summary>
public sealed class BuddyEvent
{
    /// <summary>The session's id; every event names one.</summary>
    public string Session { get; set; } = "";

    /// <summary>
    /// hello, turn.start, tool, tool.done, attention, turn.done, compact, measure,
    /// model, ping, bye.
    /// </summary>
    public string Kind { get; set; } = "";

    /// <summary>The project folder's name.</summary>
    public string? Project { get; set; }

    public string? Model { get; set; }

    public string? Tool { get; set; }

    public string? File { get; set; }

    public string? Cmd { get; set; }

    public string? Site { get; set; }

    /// <summary>
    /// turn.done: answer, aborted or error. attention: ask (a permission prompt),
    /// question, card (the app's question card). compact: start or done.
    /// </summary>
    public string? Reason { get; set; }

    /// <summary>turn.done: how long the turn ran.</summary>
    public double? DurationMs { get; set; }

    /// <summary>measure: percent used per rate-limit window (five_hour, seven_day).</summary>
    public Dictionary<string, double>? Limits { get; set; }

    /// <summary>measure: percent of the context window filled.</summary>
    public double? Context { get; set; }
}
