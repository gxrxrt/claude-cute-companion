namespace DeskBuddy.Brain;

public enum Mood
{
    Idle,
    Typing,
    Attention,
    Happy,
    Reading,
    Searching,
    Writing,
    Note,
    Terminal,
    Web,
    Agent,
    Compact,
    Sleep,
    Pet,
    Tea,
    Stretch,
    Yawn,
    Oops,
    Tired,
    Wake,
    Battery,
    Blink,
    Look,
    Smug,
    Dance,
}

public static class Moods
{
    public static readonly (string Name, Mood Mood)[] PreviewMenu =
    [
        ("Стойка", Mood.Idle), ("Моргание (стоп-кадр)", Mood.Blink), ("За ноутбуком", Mood.Typing),
        ("Правка кода", Mood.Writing), ("Терминал", Mood.Terminal), ("Чтение", Mood.Reading),
        ("Поиск", Mood.Searching), ("Интернет", Mood.Web), ("Помощник", Mood.Agent),
        ("Сжатие контекста", Mood.Compact), ("Нужно внимание", Mood.Attention),
        ("Готово", Mood.Happy), ("Ошибка", Mood.Oops), ("Заметки", Mood.Note), ("Чай", Mood.Tea),
        ("Зевок", Mood.Yawn), ("Потягивание", Mood.Stretch), ("Поглаживание", Mood.Pet),
        ("Сон", Mood.Sleep), ("Пробуждение", Mood.Wake), ("Усталость", Mood.Tired),
        ("Низкий заряд ПК", Mood.Battery),
        ("Осматривается", Mood.Look), ("Гордится", Mood.Smug), ("Танцует", Mood.Dance),
    ];

    /// <summary>Maps a Codex tool to an activity, if it has a distinct reaction.</summary>
    public static Mood? OfTool(string? tool) => tool switch
    {
        "Read" or "NotebookRead" => Mood.Reading,
        "Grep" or "Glob" or "LS" or "ToolSearch" => Mood.Searching,
        "Edit" or "MultiEdit" or "Write" or "NotebookEdit" or "apply_patch" => Mood.Writing,
        "Bash" or "PowerShell" or "Monitor" => Mood.Terminal,
        "WebSearch" or "WebFetch" => Mood.Web,
        "Agent" or "Task" or "spawn_agent" => Mood.Agent,
        { } t when t.Contains("browser", StringComparison.OrdinalIgnoreCase) ||
                   t.Contains("chrome", StringComparison.OrdinalIgnoreCase) => Mood.Web,
        _ => null,
    };
}
