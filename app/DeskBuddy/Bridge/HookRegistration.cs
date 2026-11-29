using System.Text.Json;
using System.Text.Json.Nodes;

namespace DeskBuddy.Bridge;

public static class HookRegistration
{
    private const string Argument = " --agent-buddy-hook";
    private static string Command => LaunchCommand.ForHook;

    private static string PathForHooks()
    {
        var profile = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrWhiteSpace(profile))
            profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        return Path.Combine(profile, "hooks.json");
    }

    public static bool IsInstalled() =>
        Read(PathForHooks())["hooks"] is JsonObject hooks &&
        CodexEvent.Events.All(name => hooks[name] is JsonArray entries &&
            entries.Any(entry => ReadCommand(entry) == Command));

    public static void SetInstalled(bool enabled)
    {
        var path = PathForHooks();
        var original = ReadText(path);
        var document = Parse(original);
        if (document["hooks"] is null)
            document["hooks"] = new JsonObject();
        if (document["hooks"] is not JsonObject hooks)
            throw new JsonException("В hooks.json поле hooks должно быть объектом.");

        foreach (var name in CodexEvent.Events)
        {
            if (hooks[name] is null)
            {
                if (!enabled)
                    continue;
                hooks[name] = new JsonArray();
            }

            if (hooks[name] is not JsonArray entries)
                throw new JsonException($"В hooks.json событие {name} должно быть массивом.");

            for (var i = entries.Count - 1; i >= 0; i--)
                if (IsOurs(entries[i]))
                    entries.RemoveAt(i);

            if (enabled)
                entries.Add(new JsonObject
                {
                    ["hooks"] = new JsonArray(new JsonObject
                    {
                        ["type"] = "command",
                        ["command"] = Command,
                        ["timeout"] = 2,
                    }),
                });
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, document.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            if (ReadText(path) != original)
                throw new IOException("Конфигурация Codex изменилась. Повтори операцию.");
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static JsonObject Read(string path) => Parse(ReadText(path));

    private static JsonObject Parse(string? text) => text is null ? new JsonObject() :
        JsonNode.Parse(text) as JsonObject ?? throw new JsonException("В hooks.json ожидается объект.");

    private static string? ReadText(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static bool IsOurs(JsonNode? node) =>
        ReadCommand(node) is { } text && (LaunchCommand.IsHook(text) ||
            (text.StartsWith("dotnet \"", StringComparison.Ordinal) &&
             text.EndsWith($"DeskBuddy.dll\"{Argument}", StringComparison.OrdinalIgnoreCase)));

    private static string? ReadCommand(JsonNode? node) =>
        node is JsonObject group && group["hooks"] is JsonArray { Count: 1 } handlers &&
        handlers[0] is JsonObject handler && handler["command"] is JsonValue command &&
        command.TryGetValue<string>(out var text) ? text : null;
}
