using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace QualityLib;

/// <summary>
/// A text for bug reports, on QualityLib's own page in the menu. The player sees it first and copies it with a button. It is never sent or
/// saved anywhere. Everything private is taken out of the whole text at the end, whichever part it came from.
/// </summary>
internal static class ProblemReport
{
    private const string QualityId = "eskimodev.quality", Hidden = "...", GameFolder = "[game folder]";
    private const int MostErrors = 30, LongestLine = 400;
    private const RegexOptions AnyCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex ErrorLine = new(@"^\[(?:Error|Fatal)\s*:");

    // A name with a space in it doesn't end a path, so a path runs to its file type, or else to a quote or the end of the line.
    private const string RestOfPath = @"[\\/]*(?:[^\\/:*?""<>|\r\n]+[\\/]+)*(?:[^\\/:*?""<>|\r\n']*?\.[A-Z]\w{0,7}(?!\w)|[^\\/:*?""<>|\r\n']*)";
    private static readonly Regex[] Private =
    {
        new(@"(?<![\p{L}\p{N}])[A-Z]:[\\/]" + RestOfPath, AnyCase),
        new(@"(?<![\w\\/:\].])\\\\(?=[^\\/\s])" + RestOfPath, AnyCase), // Another computer on the network.
        new(@"(?<![\w\\\].])/(?=(?:home|users|mnt|media|run|var|tmp|root)/)" + RestOfPath, AnyCase), // Under Linux.
        new(@"[\w!#$%&()@^{}-]{1,8}~\d+(?:\.\w{1,3})?", AnyCase), // Short names, such as SOMEBO~1.
        new(@"(?<!\d)76561(?=19)\d{12}(?!\d)|STEAM_\d:\d:\d+|U:1:\d+", AnyCase), // Steam ids.
    };

    private static readonly MenuPage Window = ModMenu.Window(Plugin.Id, Mark("Problem report"));

    internal static readonly MenuPage Page = new MenuPage(Plugin.Id, "QualityLib", null)
        .Note(Mark("The library behind Quality and other mods that use this menu."))
        .Header(Mark("Problems"))
        .Button(Mark("Copy a problem report"), Mark("Show"), Open, Mark("Something to paste when you report a bug. You see it first, and nothing is sent anywhere."));

    private static void Open()
    {
        string text;
        try { text = Create(Log(), PrivateNames(), Paths.GameRootPath); }
        catch (Exception e)
        {
            // Without the names there is no telling what is private, so there is no report either.
            Plugin.Logger.LogError($"Could not make a problem report: {e}");
            text = T("The report could not be made. The log has the details.");
        }

        var copied = false;
        Window.Clear().Note(T("This is everything in the report. Names and folders are replaced by \"...\", but read it once before you post it."));
        foreach (var part in text.Split("\n\n")) Window.PlainText(part);
        Window.WindowAction(T("Copy"), () => { GUIUtility.systemCopyBuffer = text; copied = true; }, () => true)
            .Status(() => copied ? T("Copied. You can paste it now.") : "");
        ModMenu.Open(Window);
    }

    /// <param name="names">Everything to leave out: of the player, the computer and the careers.</param>
    internal static string Create(IEnumerable<string> log, IEnumerable<string> names, string gameFolder)
    {
        var parts = new List<string>();
        Add("Versions", () => new[] { $"Game {GameCheck.Version}, tested on {GameCheck.TestedOn}", $"Loader: BepInEx {LoaderVersion}", $"QualityLib {Plugin.Version}" });
        Add("Mods", Mods);
        Add("Parts that are off", () => GameCheck.Reasons);
        Add("Game functions changed by more than one mod", () => Hooks.Changed());
        Add("Quality's settings that aren't on their default", ChangedSettings);
        Add($"Last errors in the log, at most {MostErrors}", () => LastErrors(log));

        var lines = Clean(string.Join("\n\n", parts), names, gameFolder).Split('\n');
        return string.Join("\n", lines.Select(l => l.Length > LongestLine ? l[..LongestLine] + Hidden : l));

        // One part that can't be read must not take the others away.
        void Add(string title, Func<IEnumerable<string>> read)
        {
            List<string> found;
            try { found = read().Select(l => l.ReplaceLineEndings(" ")).ToList(); }
            catch (Exception e) { found = new() { $"Could not be read: {e.Message.ReplaceLineEndings(" ")}" }; }
            parts.Add($"{title}\n{string.Join("\n", found.DefaultIfEmpty("None").Select(l => "- " + l))}");
        }
    }

    private static string? LoaderVersion => typeof(Paths).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

    // A mod's own text is its name and version.
    private static IEnumerable<string> Mods() => IL2CPPChainloader.Instance.Plugins.Values.OrderBy(m => m.Metadata.GUID, StringComparer.Ordinal)
        .Select(m => $"{m} ({m.Metadata.GUID}){(m.Instance == null ? ", not running" : "")}").Concat(IL2CPPChainloader.Instance.DependencyErrors);

    private static IEnumerable<string> ChangedSettings() =>
        IL2CPPChainloader.Instance.Plugins.TryGetValue(QualityId, out var mod) && mod.Instance is BasePlugin quality
            ? quality.Config.Select(s => s.Value).Where(s => !object.Equals(s.BoxedValue, s.DefaultValue)).Select(s => $"{s.Definition.Section}, {s.Definition.Key}: {s.GetSerializedValue()}")
            : new[] { "Quality isn't running" };

    /// <summary>The last different errors, each once. The number in front says how often it is in the whole log.</summary>
    private static IEnumerable<string> LastErrors(IEnumerable<string> log) => log
        .Select((line, at) => (Text: line.TrimEnd(), At: at)).Where(l => ErrorLine.IsMatch(l.Text)).GroupBy(l => l.Text)
        .OrderBy(same => same.Last().At).TakeLast(MostErrors).Select(same => $"{same.Count()}x {same.Key}");

    private static IEnumerable<string> Log()
    {
        // The loader still has the file open for writing.
        using var file = new FileStream(Path.Combine(Paths.BepInExRootPath, "LogOutput.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(file);
        while (reader.ReadLine() is { } line) yield return line;
    }

    internal static List<string> PrivateNames()
    {
        var names = new List<string?>
        {
            Environment.UserName, Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), // The folder can have an older name.
            Environment.MachineName, Environment.UserDomainName, SystemInfo.deviceName,
        };
        // What the list of saves shows, also of careers that aren't open.
        if (SlotController._slotMetas is { } careers)
            foreach (var career in careers)
                if (career.Value is { } save) names.AddRange(new[] { save.ManagerNick, save.ManagerName, save.ManagerSurname, save.TeamName });
        if (GameEvents.IsCareerOpen)
        {
            names.Add(GlobalValues.DataTeam?.Name);
            names.Add(GlobalValues.DataTeam?.GetAcademyTeam()?.Name);
            // The game keeps the manager as the club's CEO.
            if (DataStaffs.GetMyStaffByRole(StaffRole.CEO) is { } manager) names.AddRange(new[] { manager.Nick, manager.Name, manager.Surname });
        }
        return names.OfType<string>().ToList();
    }

    internal static string Clean(string text, IEnumerable<string> names, string gameFolder)
    {
        // First, because the game's folder can have one of the names in it.
        var folder = string.Join(@"[\\/]+", gameFolder.Split('\\', '/').Where(p => p != "").Select(Regex.Escape));
        text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){folder}(?=[\\/""'<>|),;:\]]|\.?\s*$)", GameFolder, AnyCase | RegexOptions.Multiline);

        // Whole words only: a user called Max must not turn "maximum" into "...imum", which would give the name away. A drive letter is part of a path.
        var hidden = names.Where(n => n.Any(char.IsLetterOrDigit)).OrderByDescending(n => n.Length)
            .Select(n => string.Join(@"(?:[\s._+-]|%20)*", n.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape))).Distinct().ToList();
        if (hidden.Count > 0) text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}])(?:{string.Join("|", hidden)})(?![\p{{L}}\p{{N}}]|:[\\/])", Hidden, AnyCase);

        foreach (var pattern in Private) text = pattern.Replace(text, Hidden);
        return text;
    }
}
