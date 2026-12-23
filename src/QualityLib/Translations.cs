using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using BepInEx.Unity.IL2CPP;

namespace QualityLib;

/// <summary>
/// A mod's texts in the language the player chose in the game. Write English in your code, and put the other languages in a folder
/// "translations" next to your DLL, one file for each, such as de.po. A text that isn't in there stays English.
/// <code>
/// private static readonly Translations Words = Translations.Of(Id);
/// Messages.Show(Words.Text($"{player.Nick} is player of the match."));
/// </code>
/// The game picks its language after the mods have loaded. So what you ask for while your mod loads is English, and menu rows, page names and
/// buttons are looked up again each time they are shown.
/// </summary>
public sealed class Translations
{
    /// <summary>A made-up language for tests: it puts every text it is asked for in brackets, so one that was forgotten stands out.</summary>
    internal const string Pretend = "qps";

    private static readonly Dictionary<string, Translations> All = new();
    private static readonly Translations Library = Of(Plugin.Id);
    private static string _language = "en";
    private static bool _isChosen;
    private static int _ticks;
    [ThreadStatic] private static (string Text, Func<string> English) _last;

    private readonly string _modId;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Phrase> _early = new();
    private (string Language, Dictionary<string, string[]>? Texts) _loaded = ("en", null);

    private Translations(string modId) => _modId = modId;

    /// <summary>The texts of this mod. Its files are only read once a text is needed in another language than English.</summary>
    public static Translations Of(string modId)
    {
        lock (All) return All.TryGetValue(modId, out var known) ? known : All[modId] = new(modId);
    }

    /// <summary>The language the game is in, such as "de-DE" or "zh-Hans". English until the game has started.</summary>
    public static string Language
    {
        get => _language;
        internal set
        {
            if (value == _language) return;
            (_language, Culture) = (value, CultureOf(value));
            foreach (var handler in Changed?.GetInvocationList() ?? Array.Empty<Delegate>()) Ui.Safely("the new language", (Action)handler);
        }
    }

    /// <summary>Writes numbers and dates the way the game does: numbers as in English everywhere, and the names of months in the player's language.</summary>
    public static CultureInfo Culture { get; private set; } = CultureOf("en");

    /// <summary>Raised when the player picks another language. Only needed for a text you keep on screen yourself.</summary>
    public static event Action? Changed;

    /// <summary>The text in the player's language.</summary>
    public string Text(string english)
    {
        if (Find(english) is { } found) return Said(found.Before + found.Forms[0] + found.After, () => english);
        // Made while the mod loaded, with its changing parts already in it.
        return !IsEnglish && _early.TryGetValue(english, out var phrase) ? Text(phrase, phrase.Parts.Select(Text).ToList()) : english;
    }

    /// <inheritdoc cref="Text(string)"/>
    /// <param name="english">A text with changing parts, such as $"{name} won". A translation can put the parts in another order.</param>
    public string Text(Phrase english)
    {
        if (!_isChosen) _early[english.English] = english;
        return Text(english, english.Parts);
    }

    private string Text(Phrase english, IReadOnlyList<string> parts) =>
        Find(english.Key) is { } found && Fill(found.Forms[0], parts) is { } text ? Said(found.Before + text + found.After, () => english.English) : english.English;

    /// <summary>
    /// A text that depends on a number: <c>Count(days, "1 day", $"{days} days")</c>. Some languages have up to four forms. They all get the
    /// changing parts of the second text.
    /// </summary>
    public string Count(long number, string one, string many) => Count(number, one, one, many, null);

    /// <inheritdoc cref="Count(long, string, string)"/>
    public string Count(long number, string one, Phrase many) => Count(number, one, one, many.English, many.Parts);

    /// <inheritdoc cref="Count(long, string, string)"/>
    public string Count(long number, Phrase one, Phrase many) => Count(number, one.Key, one.English, many.English, many.Parts);

    private string Count(long number, string key, string one, string many, IReadOnlyList<string>? parts)
    {
        var english = number == 1 ? one : many;
        return Find(key) is { } found && Fill(found.Forms[Math.Min(Form(number), found.Forms.Length - 1)], parts) is { } text
            ? Said(found.Before + text + found.After, () => english) : english;
    }

    private static string Said(string text, Func<string> english)
    {
        _last = (text, english);
        return text;
    }

    /// <summary>The English of a text that was only just looked up, for the log. Anything else comes back as it is.</summary>
    internal static string EnglishOf(string text) => ReferenceEquals(_last.Text, text) ? _last.English() : text;

    internal static bool IsEnglish => _language.StartsWith("en", StringComparison.Ordinal);

    /// <summary>Spaces and new lines around a text belong to the code, not to the translation.</summary>
    private (string Before, string[] Forms, string After)? Find(string english)
    {
        if (IsEnglish) return null;
        var key = english.Trim();
        if (key.Length == 0) return null;
        var forms = _language == Pretend ? new[] { $"[{key}{new string('~', key.Length / 3)}]" } : Read(key) ?? (this == Library ? null : Library.Read(key));
        if (forms == null) return null;
        var start = english.IndexOf(key[0]);
        return (english[..start], forms, english[(start + key.Length)..]);
    }

    private string[]? Read(string key)
    {
        if (_loaded.Language != _language)
            lock (this)
                if (_loaded.Language != _language) _loaded = (_language, Load(_language));
        return _loaded.Texts?.GetValueOrDefault(key);
    }

    private Dictionary<string, string[]>? Load(string language)
    {
        if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(_modId, out var mod) || Path.GetDirectoryName(mod.Location) is not { } folder) return null;
        foreach (var name in new[] { language, language.Split('-')[0] })
        {
            var file = Path.Combine(folder, "translations", name + ".po");
            if (!File.Exists(file)) continue;
            try
            {
                var texts = PoFile.Read(File.ReadLines(file), line => Plugin.Logger.LogWarning($"{name}.po of {mod.Metadata.Name}: line {line} can't be read, so that text stays English."));
                Plugin.Logger.LogInfo($"{mod.Metadata.Name}: {texts.Count} texts in {name}.");
                return texts;
            }
            catch (Exception e) { Plugin.Logger.LogError($"{name}.po of {mod.Metadata.Name} could not be read: {e.Message}"); }
        }
        return null;
    }

    /// <summary>Puts the changing parts in. Null if the translation asks for one that isn't there.</summary>
    private static string? Fill(string text, IReadOnlyList<string>? parts)
    {
        if (parts == null) return text;
        var filled = new StringBuilder(text.Length + 32);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('{' or '}')) { filled.Append(text[i]); continue; }
            if (i + 1 < text.Length && text[i + 1] == text[i]) { filled.Append(text[i++]); continue; }
            var end = text.IndexOf('}', i);
            if (end < 0 || !int.TryParse(text.AsSpan(i + 1, Math.Max(0, end - i - 1)), NumberStyles.None, CultureInfo.InvariantCulture, out var part) || part >= parts.Count) return null;
            filled.Append(parts[part]);
            i = end;
        }
        return filled.ToString();
    }

    // Translators: the order of a date. d is the day, MMMM the name of the month, MMM its short name, yyyy the year. Other letters go between '...'
    private static readonly string[] Dates = { Mark("d MMMM yyyy"), Mark("d MMM yyyy"), Mark("d MMMM"), Mark("d MMM"), Mark("MMMM yyyy"), Mark("MMM yyyy") };

    /// <summary>A date in the order the player's language has it. The order is a text in the library's own files.</summary>
    internal static string Date(DateTime date, string format)
    {
        try { return date.ToString(Library.Text(format), Culture); }
        catch (FormatException) { return date.ToString(format, Culture); }
    }

    /// <summary>The game's own name for a country, which it stores in English.</summary>
    public static string Country(string english)
    {
        if (IsEnglish || string.IsNullOrEmpty(english)) return english;
        try { return StaticEngine.GetLocalizedTextById("Countries", english, Array.Empty<Il2CppSystem.Object>()) is { Length: > 0 } name && !name.Contains("No translation") ? name : english; }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The game has no name for the country {english}: {e.Message}");
            return english;
        }
    }

    /// <summary>The game only has these in English.</summary>
    internal static string NameOf(StaffRole role) => IsEnglish ? StaffRoleExtension.ToDisplayString(role) : role switch
    {
        StaffRole.Coach => T("Coach"), StaffRole.Physiotherapist => T("Physiotherapist"), StaffRole.Scout => T("Scout"),
        StaffRole.Psychologist => T("Psychologist"), StaffRole.Analyst => T("Analyst"), StaffRole.PrManager => T("PR manager"),
        StaffRole.CFO => T("CFO"), StaffRole.Lawyer => T("Lawyer"), StaffRole.EventManager => T("Event manager"), StaffRole.CEO => T("CEO"),
        _ => StaffRoleExtension.ToDisplayString(role),
    };

    /// <summary>Which form a number takes, in the order the .po files have them.</summary>
    internal static int Form(long number)
    {
        var n = Math.Abs(number);
        var (last, lastTwo) = (n % 10, n % 100);
        var few = last is >= 2 and <= 4 && lastTwo is not (>= 12 and <= 14);
        return _language.Split('-')[0] switch
        {
            "ja" or "ko" or "zh" or Pretend => 0,
            "fr" or "pt" => n > 1 ? 1 : 0,
            "ru" or "uk" or "hr" => last == 1 && lastTwo != 11 ? 0 : few ? 1 : 2,
            "pl" => n == 1 ? 0 : few ? 1 : 2,
            "sk" => n == 1 ? 0 : n is >= 2 and <= 4 ? 1 : 2,
            "sl" => lastTwo switch { 1 => 0, 2 => 1, 3 or 4 => 2, _ => 3 },
            "ro" => n == 1 ? 0 : n == 0 || lastTwo is >= 1 and <= 19 ? 1 : 2,
            _ => n == 1 ? 0 : 1,
        };
    }

    private static CultureInfo CultureOf(string language)
    {
        CultureInfo culture;
        try { culture = (CultureInfo)CultureInfo.GetCultureInfo(language == Pretend ? "en" : language).Clone(); }
        catch (CultureNotFoundException) { culture = (CultureInfo)CultureInfo.InvariantCulture.Clone(); }
        culture.NumberFormat = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        (culture.NumberFormat.PercentPositivePattern, culture.NumberFormat.PercentNegativePattern) = (1, 1); // 85%, without a space.
        return culture;
    }

    /// <summary>The game may change its language at any moment. Looking twice a second costs less than following its loading.</summary>
    internal static void Tick()
    {
        if (_ticks++ % 30 != 0 || _language == Pretend || LanguageSettings._instance is not { IsInitialized: true }) return;
        if (UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale is not { } locale || locale == null) return;
        _isChosen = true;
        Language = locale.Identifier.Code;
    }
}

/// <summary>A text whose changing parts are kept apart, so a translation can move them. You write it as $"{name} won".</summary>
[InterpolatedStringHandler]
public sealed class Phrase
{
    private readonly StringBuilder _english, _key;
    private readonly List<string> _parts;

    public Phrase(int literalLength, int formattedCount) =>
        (_english, _key, _parts) = (new(literalLength + formattedCount * 12), new(literalLength + formattedCount * 3), new(formattedCount));

    internal string English => _english.ToString();

    /// <summary>What the text is called in the .po files, such as "{0} won".</summary>
    internal string Key => _key.ToString();

    internal IReadOnlyList<string> Parts => _parts;

    public void AppendLiteral(string text)
    {
        _english.Append(text);
        _key.Append(text.Replace("{", "{{").Replace("}", "}}"));
    }

    public void AppendFormatted<T>(T value, string? format = null)
    {
        var part = value switch
        {
            DateTime date when format != null => Translations.Date(date, format),
            IFormattable number => number.ToString(format, Translations.Culture),
            _ => value?.ToString() ?? "",
        };
        _key.Append('{').Append(_parts.Count).Append('}');
        _parts.Add(part);
        _english.Append(part);
    }
}

/// <summary>Reads .po files, the usual format for translations. Many free programs can edit them.</summary>
internal static class PoFile
{
    internal static Dictionary<string, string[]> Read(IEnumerable<string> lines, Action<int> onMistake)
    {
        var texts = new Dictionary<string, string[]>();
        var forms = new SortedDictionary<int, string>();
        string? key = null;
        Action<string> add = _ => { };
        var at = 0;
        var isBroken = false;
        foreach (var raw in lines)
        {
            at++;
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var quote = line.IndexOf('"');
            var word = quote < 0 ? line : line[..quote].TrimEnd();
            if (word == "msgid") Finish();
            if (quote < 0 || Unquote(line[quote..]) is not { } value)
            {
                onMistake(at);
                isBroken = true;
                continue;
            }
            if (word == "msgid") { key = ""; add = more => key += more; }
            else if (word == "msgid_plural") add = _ => { };
            else if (word.StartsWith("msgstr", StringComparison.Ordinal))
            {
                var form = word.Length == 9 && char.IsDigit(word[7]) ? word[7] - '0' : 0;
                forms[form] = "";
                add = more => forms[form] += more;
            }
            else if (word != "") { onMistake(at); isBroken = true; continue; }
            add(value);
        }
        Finish();
        return texts;

        // The first entry, with an empty text, is about the file itself.
        void Finish()
        {
            if (!string.IsNullOrEmpty(key) && !isBroken && forms.Count > 0 && !forms.ContainsValue("")) texts[key] = new List<string>(forms.Values).ToArray();
            (key, isBroken) = (null, false);
            forms.Clear();
        }
    }

    /// <summary>The text between the quotes, or null if they don't match up.</summary>
    private static string? Unquote(string quoted)
    {
        if (quoted.Length < 2 || quoted[^1] != '"') return null;
        var text = new StringBuilder(quoted.Length);
        for (var i = 1; i < quoted.Length - 1; i++)
        {
            if (quoted[i] == '"') return null;
            if (quoted[i] != '\\') { text.Append(quoted[i]); continue; }
            if (++i == quoted.Length - 1) return null;
            text.Append(quoted[i] switch { 'n' => '\n', 't' => '\t', var other => other });
        }
        return text.ToString();
    }
}
