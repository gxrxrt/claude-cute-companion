using System.Text.Json;

namespace DeskBuddy;

/// <summary>What she remembers between runs, in %APPDATA%\desk-buddy\settings.json.</summary>
public sealed class Settings
{
    /// <summary>Where her window stood, in screen pixels; null puts her above the taskbar.</summary>
    public int? X { get; set; }

    public int? Y { get; set; }

    /// <summary>How tall she is drawn, in device-independent pixels.</summary>
    public double Height { get; set; } = 200;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Folder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "desk-buddy");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Settings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a read-only profile: she just forgets
        }
    }
}
