using System.Text.Json;

namespace DeskBuddy.Bridge;

public sealed record CodexEvent(string Kind, string Session, string? Turn, string? Model, string? Tool, bool Failed = false)
{
    public static readonly string[] Events =
        ["SessionStart", "SessionEnd", "UserPromptSubmit", "PreToolUse", "PostToolUse",
         "PermissionRequest", "Stop", "Interrupt", "PreCompact", "PostCompact"];

    public bool IsValid => Events.Contains(Kind) && SafeToken(Session, 100) &&
        (Turn is null || SafeToken(Turn, 100)) &&
        (Model is null || SafeToken(Model, 100)) &&
        (Tool is null || SafeToken(Tool, 150));

    private static bool SafeToken(string? value, int limit) =>
        value is { Length: > 0 } && value.Length <= limit &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' or ':');

    public static CodexEvent? FromHook(JsonElement input)
    {
        var session = Read(input, "session_id");
        var kind = Read(input, "hook_event_name");
        var turn = Read(input, "turn_id");
        var model = Read(input, "model");
        var tool = Read(input, "tool_name");
        if (kind is null || session is null)
            return null;

        var eventTool = kind == "PreToolUse" && tool is "Bash" or "PowerShell"
            ? ShellActivity(input, tool) : tool;
        var result = new CodexEvent(kind, session,
            SafeToken(turn, 100) ? turn : null,
            SafeToken(model, 100) ? model : null,
            SafeToken(eventTool, 150) ? eventTool : null, kind == "PostToolUse" && ToolFailed(input, tool));
        return result.IsValid ? result : null;
    }

    private static string ShellActivity(JsonElement input, string tool)
    {
        if (!input.TryGetProperty("tool_input", out var args) || args.ValueKind != JsonValueKind.Object)
            return tool;
        var command = Read(args, "command") ?? Read(args, "cmd");
        if (string.IsNullOrWhiteSpace(command))
            return tool;
        var head = command.TrimStart().Split([' ', '\r', '\n', '\t'], 2)[0].ToLowerInvariant();
        return head switch
        {
            "rg" or "rg.exe" or "grep" or "select-string" => "Grep",
            "cat" or "head" or "tail" or "get-content" => "Read",
            _ => tool,
        };
    }

    private static bool ToolFailed(JsonElement input, string? tool)
    {
        if (!input.TryGetProperty("tool_response", out var response))
            return false;
        if (response.ValueKind == JsonValueKind.Object)
            return (response.TryGetProperty("isError", out var error) && error.ValueKind == JsonValueKind.True) ||
                   (response.TryGetProperty("exit_code", out var code) && code.ValueKind == JsonValueKind.Number &&
                    code.TryGetInt32(out var exit) && exit != 0);
        var text = response.ValueKind == JsonValueKind.String ? response.GetString() : null;
        return tool == "Bash" && text is not null &&
            text.Split('\n', 8).Take(7).Any(line => line.StartsWith("Process exited with code ", StringComparison.Ordinal) &&
                int.TryParse(line["Process exited with code ".Length..].Trim(), out var exitCode) && exitCode != 0);
    }

    private static string? Read(JsonElement input, string key) =>
        input.ValueKind == JsonValueKind.Object && input.TryGetProperty(key, out var value)
        && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
