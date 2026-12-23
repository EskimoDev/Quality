// Collects every text in T(...) and Mark(...) from a mod's source, brings its translations/*.po files up to date and checks them.
//
//   dotnet run --project tools/texts -- <source folder>            update the files, then check them
//   dotnet run --project tools/texts -- <source folder> --check    only check, and fail if a file isn't up to date
//   dotnet run --project tools/texts -- <source folder> --new ru   also start a new language
//
// Exits with 1 if something is wrong. A text that isn't translated yet is no mistake, it stays English in the game.
using System.Text;
using System.Text.RegularExpressions;

Console.OutputEncoding = Encoding.UTF8;
var folders = args.TakeWhile(a => !a.StartsWith("--")).ToList();
var onlyCheck = args.Contains("--check");
var added = args.SkipWhile(a => a != "--new").Skip(1).ToList();
if (folders.Count == 0) { Console.WriteLine("Give the folder with the mod's source."); return 1; }

var problems = 0;
foreach (var folder in folders)
{
    var texts = Source.Collect(folder, Problem);
    var files = Path.Combine(folder, "translations");
    Directory.CreateDirectory(files);
    var name = Path.GetFileName(Path.GetFullPath(folder).TrimEnd('/', '\\'));
    Console.WriteLine($"{name}: {texts.Count} texts, {texts.Sum(t => Regex.Matches(t.Many ?? t.Id, @"\w+").Count)} words");
    foreach (var code in added.Concat(Directory.GetFiles(files, "*.po").Select(f => Path.GetFileNameWithoutExtension(f))).Distinct().Order())
    {
        if (!Language.All.TryGetValue(code, out var language)) { Problem($"{code}.po: the game has no language with this name. It has {string.Join(", ", Language.All.Keys)}."); continue; }
        var path = Path.Combine(files, code + ".po");
        var before = File.Exists(path) ? File.ReadAllText(path).ReplaceLineEndings("\n") : "";
        var known = Po.Read(before, line => Problem($"{name}/{code}.po, line {line}: this line can't be read. Is a quote missing?"));
        var after = Po.Write(name, code, language, texts, known);
        if (after != before)
        {
            if (onlyCheck) Problem($"{name}/{code}.po isn't up to date. Run this tool without --check.");
            else File.WriteAllText(path, after);
        }
        var missing = texts.Count(t => !known.ContainsKey(t.Id));
        foreach (var text in texts)
            if (known.TryGetValue(text.Id, out var forms))
                foreach (var mistake in Check.Text(text, forms, code, language)) Problem($"{name}/{code}.po: {mistake}\n    {Short(text.Id)}\n    {Short(string.Join(" | ", forms))}");
        foreach (var mistake in Check.Together(texts, known)) Problem($"{name}/{code}.po: {mistake}");
        Console.WriteLine($"  {code}: {texts.Count - missing} translated, {missing} missing");
    }
}
Console.WriteLine(problems == 0 ? "No mistakes." : $"{problems} mistakes.");
return problems == 0 ? 0 : 1;

void Problem(string text)
{
    problems++;
    Console.WriteLine("  ! " + text);
}

static string Short(string text) => (text.Length > 160 ? text[..160] + "..." : text).Replace("\n", "\\n");

/// <param name="Many">The text for other numbers than 1, or null if the text doesn't depend on a number.</param>
/// <param name="Hints">What a translator should know: where it is shown and what the numbers in braces are.</param>
record Text(string Id, string? Many, List<string> Hints, SortedSet<string> Files);

/// <param name="Forms">How many forms a number takes, in the order of Translations.Form in QualityLib.</param>
record Language(string Name, int Forms, string Rule)
{
    private const string One = "nplurals=2; plural=(n != 1);", None = "nplurals=1; plural=0;";
    private const string Slavic = "nplurals=3; plural=(n%10==1 && n%100!=11 ? 0 : n%10>=2 && n%10<=4 && (n%100<12 || n%100>14) ? 1 : 2);";

    internal static readonly SortedDictionary<string, Language> All = new(StringComparer.Ordinal)
    {
        ["de"] = new("German", 2, One), ["es"] = new("Spanish", 2, One), ["fr"] = new("French", 2, "nplurals=2; plural=(n > 1);"),
        ["hr"] = new("Croatian", 3, Slavic), ["hu"] = new("Hungarian", 2, One), ["it"] = new("Italian", 2, One), ["ja"] = new("Japanese", 1, None),
        ["kk"] = new("Kazakh", 2, One), ["ko"] = new("Korean", 1, None), ["nl"] = new("Dutch", 2, One),
        ["pl"] = new("Polish", 3, "nplurals=3; plural=(n==1 ? 0 : n%10>=2 && n%10<=4 && (n%100<12 || n%100>14) ? 1 : 2);"),
        ["pt-BR"] = new("Brazilian Portuguese", 2, "nplurals=2; plural=(n > 1);"),
        ["ro"] = new("Romanian", 3, "nplurals=3; plural=(n==1 ? 0 : (n==0 || (n%100>0 && n%100<20)) ? 1 : 2);"),
        ["ru"] = new("Russian", 3, Slavic), ["sk"] = new("Slovak", 3, "nplurals=3; plural=(n==1 ? 0 : n>=2 && n<=4 ? 1 : 2);"),
        ["sl"] = new("Slovenian", 4, "nplurals=4; plural=(n%100==1 ? 0 : n%100==2 ? 1 : n%100==3 || n%100==4 ? 2 : 3);"),
        ["sv"] = new("Swedish", 2, One), ["tr"] = new("Turkish", 2, One), ["uk"] = new("Ukrainian", 3, Slavic), ["zh-Hans"] = new("Simplified Chinese", 1, None),
    };
}

static class Check
{
    private static readonly Regex Part = new(@"(?<!\{)\{(\d+)\}"), Tag = new("<[^<>]+>");

    internal static IEnumerable<string> Text(Text text, string[] forms, string code, Language language)
    {
        var wanted = text.Many == null ? 1 : language.Forms;
        if (forms.Length != wanted) yield return $"needs {wanted} forms and has {forms.Length}";
        var english = text.Many ?? text.Id;
        var parts = Parts(english);
        for (var i = 0; i < forms.Length; i++)
        {
            var (form, at) = (forms[i], forms.Length > 1 ? $" in form {i}" : "");
            // Where the first form is only for the number 1, it may say "a day" without the number.
            var optional = text.Many != null && i == 0 && code is not ("ru" or "uk" or "hr" or "sl") ? parts.Except(Parts(text.Id)).ToHashSet() : new();
            if (text.Many != null && i == 0 && Parts(text.Id).Count == parts.Count) optional.Clear();
            var here = Parts(form);
            foreach (var part in parts.Except(here).Except(text.Many != null && optional.Count > 0 ? Counted(text, parts) : optional)) yield return $"{{{part}}} is missing{at}";
            foreach (var part in here.Except(parts)) yield return $"{{{part}}} isn't in the English text{at}";
            if (Regex.Replace(form, @"\{\{|\}\}|\{\d+\}", "").IndexOfAny(new[] { '{', '}' }) >= 0) yield return $"a brace is left over{at}";
            if (form != form.Trim()) yield return $"starts or ends with a space{at}";
            if (form.Count(c => c == '\n') != english.Count(c => c == '\n')) yield return $"has another number of line breaks (\\n){at}";
            if (!Tag.Matches(form).Select(m => m.Value).Order().SequenceEqual(Tag.Matches(english).Select(m => m.Value).Order())) yield return $"the <tags> differ{at}";
            if (form.Contains("  ") && !english.Contains("  ")) yield return $"has two spaces in a row{at}";
        }
    }

    /// <summary>The number that decides the form: the part the text for 1 does without.</summary>
    private static IEnumerable<int> Counted(Text text, HashSet<int> parts) => parts.Count > Parts(text.Id).Count ? parts : Enumerable.Empty<int>();

    /// <summary>The menu looks a text up again when it shows it. That goes wrong if a translation is the same as another English text.</summary>
    internal static IEnumerable<string> Together(List<Text> texts, Dictionary<string, string[]> known)
    {
        foreach (var text in texts)
            if (known.TryGetValue(text.Id, out var forms) && forms.Length == 1 && forms[0] != text.Id && known.TryGetValue(forms[0], out var other) && other[0] != forms[0])
                yield return $"\"{text.Id}\" becomes \"{forms[0]}\", which is also an English text and would become \"{other[0]}\"";
    }

    private static HashSet<int> Parts(string text) => Part.Matches(text).Select(m => int.Parse(m.Groups[1].Value)).ToHashSet();
}
