using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Texts in other languages. The files themselves are checked by tools/texts, without the game.</summary>
internal static class TranslationTests
{
    private const string Quality = "eskimodev.quality";
    private static HashSet<string>? _names;

    internal static void Register()
    {
        TestCommands.Register("language", "language <code>: shows the game in another language, such as ru, de or zh-Hans, until it closes. \"pretend\" puts every translated text in brackets, and \"shots\" then lists the others.", Switch);
        Test("the game's language is followed", Follows);
        Test("numbers pick the right form", Forms);
        Test("the changing parts of a text", Parts);
        Test("dates", Dates);
        Test("a mistake in a file", Mistakes);
        Test("the menu has no text that was forgotten", Menu);
        Test("a report stays English in the log", Log);
    }

    private static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.Register($"translations: {name}", Quality, () => Restored(run));
    private static void Test(string name, Action run) => Test(name, () => { run(); return Enumerable.Empty<Wait>(); });

    private static IEnumerable<Wait> Restored(Func<IEnumerable<Wait>> run)
    {
        var (language, game) = (Translations.Language, LocalizationSettings.SelectedLocale);
        try { foreach (var wait in run()) yield return wait; }
        finally
        {
            ModMenu.Close();
            // Not through the game's own settings, because those are shared with the game the player plays.
            if (LocalizationSettings.SelectedLocale != game) LocalizationSettings.SelectedLocale = game;
            Translations.Language = language;
        }
    }

    private static IEnumerable<Wait> Switch(string[] words)
    {
        var code = words.FirstOrDefault() ?? "en";
        if (code == "pretend") { Translations.Language = Translations.Pretend; yield break; }
        if (Translations.Language == Translations.Pretend) Translations.Language = "en";
        foreach (var wait in Choose(code)) yield return wait;
        TestCommands.Print($"the game is in {Translations.Language}");
    }

    internal static IEnumerable<Wait> Choose(string code)
    {
        var locales = LocalizationSettings.AvailableLocales.Locales;
        for (var i = 0; i < locales.Count; i++)
            if (locales[i].Identifier.Code.StartsWith(code, StringComparison.OrdinalIgnoreCase))
            {
                LocalizationSettings.SelectedLocale = locales[i];
                yield return Wait.Until(() => Translations.Language == locales[i].Identifier.Code, $"the language to become {code}", 5f);
                yield return Wait.Pause(0.5f); // The game changes its own texts a little later.
                yield break;
            }
        TestCommands.Fail($"the game has no language {code}");
    }

    private static string In(string language, Func<string> text)
    {
        Translations.Language = language;
        return text();
    }

    private static IEnumerable<Wait> Follows()
    {
        var words = Translations.Of(Quality);
        foreach (var wait in Choose("en")) yield return wait;
        Same("Ask me", words.Text("Ask me"), "the text in English");
        foreach (var wait in Choose("ru")) yield return wait;
        Same("Спросить меня", words.Text("Ask me"), "the text in Russian");
        Same("   Спросить меня", words.Text("   Ask me"), "the text with spaces in front");
        Same("Nobody wrote this", words.Text("Nobody wrote this"), "a text that isn't in the file");
        Same("Закрыть", words.Text("Close"), "a text of the library, asked for by another mod");
        Same("Германия", Translations.Country("Germany"), "a country");
        Same("Nowhere", Translations.Country("Nowhere"), "a country the game doesn't know");
        ModMenu.Open();
        yield return Wait.Pause(0.1f);
        var shown = Overlay.Root.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToList();
        Check(shown.Contains("Закрыть", StringComparer.CurrentCultureIgnoreCase), $"the menu isn't in Russian: {string.Join(" | ", shown)}");
        ModMenu.Close();
    }

    private static void Forms()
    {
        var words = Translations.Of(Quality);
        string Days(int days) => words.Count(days, "1 day", $"{days} days");
        Same("1 day, 2 days", In("en", () => $"{Days(1)}, {Days(2)}"), "days in English");
        Same("1 день, 2 дня, 5 дней, 11 дней, 21 день, 22 дня, 112 дней", In("ru-RU", () => string.Join(", ", new[] { 1, 2, 5, 11, 21, 22, 112 }.Select(Days))), "days in Russian");
        int[] Of(string language, params int[] numbers)
        {
            Translations.Language = language;
            return numbers.Select(n => Translations.Form(n)).ToArray();
        }
        void Is(string expected, string language, params int[] numbers) => Same(expected, string.Join(" ", Of(language, numbers)), $"the forms in {language}");
        Is("1 0 1 1", "de-DE", 0, 1, 2, 21);
        Is("0 0 1", "fr-FR", 0, 1, 2);
        Is("0 0 0", "ja-JP", 0, 1, 2);
        Is("2 0 1 2 2 1 2", "pl-PL", 0, 1, 2, 5, 21, 22, 12);
        Is("2 0 1 2 2 2", "sk-SK", 0, 1, 4, 5, 21, 22);
        Is("3 0 1 2 2 3 0 3", "sl-SI", 0, 1, 2, 3, 4, 5, 101, 111);
        Is("1 0 1 1 2 1", "ro-RO", 0, 1, 2, 19, 20, 101);
        Is("2 0 1 2 0 2", "hr-HR", 0, 1, 3, 5, 21, 11);
    }

    private static void Parts()
    {
        var words = Translations.Of(Quality);
        var (team, amount) = ("{0} & {Co}", 1234567);
        Same("Added $1,234,567 to {0} & {Co}.", In("en", () => words.Text($"Added ${amount:N0} to {team}.")), "the text in English");
        Same("Добавлено $1,234,567 в бюджет «{0} & {Co}».", In("ru-RU", () => words.Text($"Added ${amount:N0} to {team}.")), "the text in Russian");
        Same("0.85 85% -1,000", In("de-DE", () => words.Text($"{0.85:0.00} {0.85:P0} {-1000:N0}")), "numbers, which the game writes in one way everywhere");
    }

    private static void Dates()
    {
        var words = Translations.Of(Quality);
        var day = new DateTime(2027, 1, 5);
        Same("5 January 2027, January 2027", In("en", () => words.Text($"{day:d MMMM yyyy}, {day:MMMM yyyy}")), "dates in English");
        Same("5 января 2027, январь 2027", In("ru-RU", () => words.Text($"{day:d MMMM yyyy}, {day:MMMM yyyy}")), "dates in Russian");
    }

    private static void Mistakes()
    {
        var wrong = new List<int>();
        var texts = PoFile.Read(new[]
        {
            "msgid \"\"", "msgstr \"\"", "\"Language: de\\n\"", "",
            "# A comment", "msgid \"One\"", "msgstr \"Eins\"", "",
            "msgid \"Two\"", "msgstr \"Zwei", "",
            "msgid \"Three\"", "msgstr \"\"", "",
            "msgid \"Four \\\"4\\\"\"", "msgstr \"\"", "\"Vier\\n\"", "\"\\\"4\\\"\"", "",
            "msgid \"1 day\"", "msgid_plural \"{0} days\"", "msgstr[0] \"{0} Tag\"", "msgstr[1] \"{0} Tage\"",
        }, wrong.Add);
        Same("10", string.Join(", ", wrong), "the lines that can't be read");
        Same("1 day|Four \"4\"|One", string.Join("|", texts.Keys.OrderBy(k => k, StringComparer.Ordinal)), "the texts that were read");
        Same("Vier\n\"4\"", texts["Four \"4\""][0], "a text over several lines");
        Same("{0} Tag|{0} Tage", string.Join("|", texts["1 day"]), "the forms of a number");
    }

    private static IEnumerable<Wait> Menu()
    {
        Translations.Language = Translations.Pretend;
        var forgotten = new List<string>();
        foreach (var page in ModMenu.Pages.SelectMany(p => p.SubPages.Prepend(p)).Where(p => p.ModId is Quality or QualityLib.Plugin.Id && p.Rows.Count > 0).ToList())
        {
            // With everything switched on, so that rows behind an option count as well.
            foreach (var setting in page.Settings.Where(s => s.SettingType == typeof(bool))) Set(page.ModId, $"{setting.Definition.Section}:{setting.Definition.Key}", true);
            ModMenu.Open(page);
            yield return Wait.Pause(0.05f);
            forgotten.AddRange(Untranslated(new[] { Overlay.Root }).Select(t => $"{page.Title}: {t}"));
        }
        Check(forgotten.Count == 0, $"not translated: {string.Join(" | ", forgotten.Distinct())}");
    }

    private static void Log()
    {
        Translations.Language = "ru-RU";
        var goals = 3;
        var text = Translations.Of(Quality).Count(goals, "Completed 1 sponsor goal.", $"Completed {goals} sponsor goals.");
        Same("Выполнены 3 цели спонсоров.", text, "the text on screen");
        Same("Completed 3 sponsor goals.", Translations.EnglishOf(text), "the text in the log");
        Same("Something else", Translations.EnglishOf("Something else"), "a text that wasn't translated");
    }

    /// <summary>Texts without the brackets of the made-up language. Names of people, teams and the like are left out.</summary>
    internal static List<string> Untranslated(IEnumerable<Transform> roots)
    {
        _names ??= DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().SelectMany(p => new[] { p.Nick, p.Name, p.Surname, $"{p.Name} {p.Surname}", p.Country })
            .Concat(DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot().SelectMany(t => new[] { t.Name, t.Nick, t.Country })).Concat(Invitations.Scheduled.Select(t => t.Name))
            .Concat(new[] { "Quality", "QualityLib", "EM26", "X" }).Concat(ModMenu.Pages.Select(p => p.Title)).Where(n => !string.IsNullOrEmpty(n)).Select(n => n.Trim().ToLowerInvariant()).ToHashSet();
        return roots.SelectMany(r => r.GetComponentsInChildren<TMP_Text>()).Where(t => t.GetComponentInParent<TMP_InputField>() == null)
            .Select(t => Regex.Replace(t.text, "<[^>]+>", "").Trim()).Where(t => t.Any(char.IsLetter) && !t.Contains('[') && !Regex.IsMatch(t, @"^F\d+$") && !_names.Contains(t.ToLowerInvariant()))
            .Distinct().ToList();
    }

    /// <summary>Letters that would show up as an empty box.</summary>
    internal static string MissingLetters(TMP_Text text) => text.font == null ? "" :
        string.Concat(text.text.Where(c => c > ' ' && !char.IsSurrogate(c)).Distinct().Where(c => !text.font.HasCharacter(c, true, true)));
}
