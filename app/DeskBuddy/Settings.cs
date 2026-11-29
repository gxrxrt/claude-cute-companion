using System.Text.Json;

namespace DeskBuddy;

public sealed class Settings
{
    public const double FullSize = 320;
    public const double MaxScalePercent = 300;
    public const double MinScalePercent = 35;
    public int? X { get; set; }
    public int? Y { get; set; }
    public double Height { get; set; } = 192;
    public string Skin { get; set; } = "auto";
    public string DefaultSkin { get; set; } = "sol";
    public string Speech { get; set; } = "attention";
    public bool Topmost { get; set; } = true;
    public bool ReducedMotion { get; set; }
    public bool DockToCodex { get; set; }
    public bool Ambient { get; set; } = true;
    public bool SleepWhenIdle { get; set; } = true;
    public bool Focus { get; set; }
    public bool ReactToPower { get; set; } = true;
    public bool ReadUsage { get; set; }
    public int FiveHourThreshold { get; set; } = 20;
    public int WeekThreshold { get; set; } = 20;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AgentBuddy");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "desk-buddy", "settings.json");
            var path = File.Exists(FilePath) ? FilePath : old;
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new Settings();
            settings.Height = Math.Clamp(settings.Height, FullSize * MinScalePercent / 100,
                FullSize * MaxScalePercent / 100);
            return settings;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Settings();
        }
    }

    public void Save()
    {
        var temporary = FilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, Json));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The current session can still use the in-memory settings.
        }
    }
}
