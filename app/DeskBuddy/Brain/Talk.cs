namespace DeskBuddy.Brain;

public static class Talk
{
    public static string For(Mood mood, bool question = false)
    {
        string[] choices = mood switch
        {
            Mood.Attention when question => ["У Codex есть вопрос."],
            Mood.Attention => ["Codex ждёт разрешения."],
            Mood.Typing => ["Думаю…", "Собираю мысли.", "Сейчас разберусь."],
            Mood.Searching => ["Ищу зацепку.", "Где-то тут было…"],
            Mood.Reading => ["Ещё одну строчку…", "Сверяюсь с заметками."],
            Mood.Terminal => ["Работаю в терминале…", "Проверяю команду."],
            Mood.Writing => ["Правлю код…", "Секунду, запишу."],
            Mood.Note => ["Записала мысль на потом."],
            Mood.Web => ["Проверяю источники.", "Загляну в документацию."],
            Mood.Agent => ["Позвала подмогу."],
            Mood.Compact => ["Укладываю мысли покомпактнее."],
            Mood.Happy => ["Готово!", "Та-дам!", "Можно смотреть."],
            Mood.Pet => ["♥", "Хи-хи.", "Ещё!"],
            Mood.Tea => ["Чайная пауза.", "Я тут заварила чай."],
            Mood.Stretch => ["Надо размять плечи.", "Потяну-у-усь."],
            Mood.Yawn => ["Уф…", "На секунду прикрыла глаза."],
            Mood.Oops => ["У этого инструмента сбой.", "Ой. Проверю, что случилось."],
            Mood.Tired => ["Лимита осталось немного.", "Присяду, пока есть минутка."],
            Mood.Wake => ["О, ты вернулся!", "Я тут."],
            Mood.Battery => ["На ПК осталось мало заряда."],
            Mood.Look => ["Огляделась.", "Что тут у нас?"],
            Mood.Smug => ["Справилась.", "А я говорила, что получится."],
            Mood.Dance => ["Та-дам!", "Есть!"],
            _ => [],
        };
        return choices.Length == 0 ? "" : choices[Random.Shared.Next(choices.Length)];
    }
}
