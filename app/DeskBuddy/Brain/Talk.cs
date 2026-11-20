using System.Text.RegularExpressions;

namespace DeskBuddy.Brain;

/// <summary>What is going on, for the {…} holes in a line.</summary>
public sealed record TalkContext(
    string? File = null,
    string? Cmd = null,
    string? Site = null,
    string? Project = null,
    double? Left = null,
    double? Ctx = null,
    bool IsNight = false);

/// <summary>
/// What she says: a line per mood, picked at random from a pool, with what is going
/// on filled in. The same pools as the mod's hooks/talk.ts.
/// </summary>
public static partial class Talk
{
    private static readonly Dictionary<Mood, string[]> Ru = new()
    {
        [Mood.Idle] = ["отдыхаю", "жду тебя~", "что дальше, шеф?", "тишина… подозрительно", "ты там живой?", "болтаю ногами"],
        [Mood.Typing] = ["печатаю…", "думаю…", "щас-щас…", "колдую…", "шуршу клавишами"],
        [Mood.Attention] = ["{project}: нужно твоё слово", "эй, посмотри сюда!", "ау! тут вопрос", "без тебя никак"],
        [Mood.Happy] = ["готово!", "та-дам!", "сделано ✨", "принимай работу"],
        [Mood.Oops] = ["ой…", "упс", "так и задумано. наверное", "это не я"],
        [Mood.Reading] = ["читаю {file}…", "листаю {file}", "хм, {file}…", "вчитываюсь в {file}", "читаю…"],
        [Mood.Searching] = ["ищу…", "роюсь в коде…", "где же оно…", "ищейка на следе"],
        [Mood.Writing] = ["правлю {file}…", "пишу в {file}", "не смотри, я стесняюсь", "пишу код…"],
        [Mood.Terminal] = ["колдую: {cmd}", "$ {cmd}…", "терминал, не подведи", "колдую в терминале…"],
        [Mood.Web] = ["лезу на {site}", "смотрю {site}", "гуглю…", "в интернетах…"],
        [Mood.Agent] = ["позвала помощницу", "делегирую!", "зову подмогу"],
        [Mood.Compact] = ["утрамбовываю контекст…", "сжимаю память…"],
        [Mood.Sleep] = ["z z z", "хрр…", "сплю, не будить"],
        [Mood.Wake] = ["а? я не сплю!", "я тут! я не спала!"],
        [Mood.Yawn] = ["зеваю…", "ааа-уф"],
        [Mood.Stretch] = ["потягиваюсь~", "хрусь"],
        [Mood.Sip] = ["чаёк", "пью чай"],
        [Mood.Look] = ["осматриваюсь", "что тут у нас…"],
        [Mood.Smug] = ["хе, изи", "даже не вспотела"],
        [Mood.Dance] = ["с первого раза!", "ни одной ошибки!"],
        [Mood.Pet] = ["мур~", "хи-хи", "ещё!", "щекотно!"],
        [Mood.Tired] = ["устала… лимита {left}%", "батарейка садится", "сил почти нет", "экономлю силы"],
    };

    private const string Night = "поздно уже, иди спать…";
    private const string Full = "голова пухнет ({ctx}%)";

    /// <summary>A line for the mood; <paramref name="rand"/> in [0, 1).</summary>
    public static string LineFor(Mood mood, TalkContext c, double rand)
    {
        if (mood == Mood.Idle && c.IsNight)
            return Night;
        var pool = Ru.TryGetValue(mood, out var p) ? p : Ru[Mood.Idle];

        var filled = pool.Select(line => (line, text: Fill(line, c))).Where(x => x.text is not null).ToList();
        var specific = filled.Where(x => x.line.Contains('{')).Select(x => x.text!).ToList();
        if (mood is Mood.Typing or Mood.Compact && c.Ctx >= 85)
            specific.Add(Fill(Full, c)!);
        if (filled.Count == 0)
            return pool[^1];
        // a line about what is going on, when there is one, wins half the time
        if (specific.Count > 0 && rand < 0.5)
            return specific[(int)(rand / 0.5 * specific.Count)];
        return filled[(int)(rand * filled.Count)].text!;
    }

    private static string? Fill(string line, TalkContext c)
    {
        var ok = true;
        var text = Hole().Replace(line, m =>
        {
            string? value = m.Groups[1].Value switch
            {
                "file" => c.File,
                "cmd" => c.Cmd,
                "site" => c.Site,
                "project" => c.Project,
                "left" => c.Left is { } l ? Math.Round(l).ToString() : null,
                "ctx" => c.Ctx is { } x ? Math.Round(x).ToString() : null,
                _ => null,
            };
            if (string.IsNullOrEmpty(value))
                ok = false;
            return value ?? "";
        });
        return ok ? text : null;
    }

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Hole();
}
