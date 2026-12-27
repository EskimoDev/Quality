using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;

namespace QualityLib.TestTools;

/// <summary>
/// Takes a picture of every page: the mod menu, windows, pages made with ModPages and the game's pages that Quality adds to. It only looks.
/// Settings, the style and the page that was open are put back.
/// </summary>
internal static class Shots
{
    /// <summary>A page to take pictures of. Open runs until it is on screen.</summary>
    private sealed record Subject(string Name, Func<IEnumerable<Wait>> Open, Action? Close = null);
    internal sealed record Picture(string Page, string File, IReadOnlyList<string> Warnings);

    private const string Quality = "eskimodev.quality";
    private const int Most = 8; // The game's lists can have thousands of rows.

    internal static readonly string Folder = Path.Combine(Paths.BepInExRootPath, "shots");

    /// <summary>The pictures of the last run, in order. The warnings are about the whole page, and are with its first picture.</summary>
    internal static readonly List<Picture> Taken = new();

    internal static void Register()
    {
        TestCommands.Register("fits", "fits: lists every text on screen that is cut off.", _ => { PrintWhatDoesNotFit(); return Enumerable.Empty<Wait>(); });
        TestCommands.Register("shots",
        "shots [em26|system|both] [filter]: saves a picture of every page of the menu, of mods and of Quality in BepInEx/shots, and warns about text that doesn't fit, rows that overlap and errors. The filter is part of a page's name, such as menu: or home.", Run);
    }

    internal static void PrintWhatDoesNotFit()
    {
        foreach (var text in new[] { Overlay.Root, MainWindows._instance.transform }.SelectMany(r => r.GetComponentsInChildren<TMP_Text>()).Where(t => t.isActiveAndEnabled && t.color.a > 0.05f))
        {
            if (!Fits(text)) TestCommands.Print($"cut off: {Short(text.text)} [{text.transform.parent?.name}, {text.rectTransform.rect.width:0} wide]");
            if (TranslationTests.MissingLetters(text) is { Length: > 0 } letters) TestCommands.Print($"no letters {letters}: {Short(text.text)}");
        }
    }

    private static IEnumerable<Wait> Run(string[] words)
    {
        MenuStyle[]? styles = words.FirstOrDefault()?.ToLowerInvariant() switch
        {
            "em26" => new[] { MenuStyle.EM26 },
            "system" => new[] { MenuStyle.System },
            "both" => new[] { MenuStyle.EM26, MenuStyle.System },
            _ => null,
        };
        var filter = string.Join(' ', styles == null ? words : words[1..]);
        if (!InCareer || !GameEvents.IsCareerOpen || GamePages.IsCovered()) TestCommands.Fail("open a career first, with none of the game's windows in front of it");
        ModMenu.Close();
        var subjects = Subjects().Where(s => s.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        if (subjects.Count == 0) TestCommands.Fail($"no page has \"{filter}\" in its name. There are: {string.Join("; ", Subjects().Select(s => s.Name))}");

        Directory.CreateDirectory(Folder);
        foreach (var old in Directory.GetFiles(Folder, "shot-*.png")) File.Delete(old);
        Taken.Clear();
        Errors.Take(); // From before the first page.
        var (style, start) = (Look.Style, GamePages.Current);
        var missed = new List<string>();
        UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1; // The tests draw only one frame in six.
        try
        {
            foreach (var look in styles ?? new[] { style })
            {
                Look.Style = look;
                foreach (var subject in subjects)
                {
                    // One page that doesn't open must not take the others away.
                    var steps = new Steps(() => Take(subject, look));
                    while (!steps.Advance()) yield return Wait.Pause(0f);
                    if ((steps.Failure ?? steps.Skipped) is not { } reason) continue;
                    missed.Add(subject.Name);
                    TestCommands.Print($"no complete pictures of {subject.Name}, {look}: {string.Join("; ", Errors.Take().Prepend(reason))}");
                }
            }
        }
        finally
        {
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = Runner.TestName == null ? 1 : 6;
            Look.Style = style;
            // A page about one player or tournament can't be opened by name alone.
            var back = start != null && (GamePages.Names.ContainsKey(start) || ModPages.All.Any(p => p.Name == start && p.Button != null)) ? start : "home";
            if (GamePages.IsOpen && GamePages.Current != back) MainWindows._instance.SwitchWindows(back);
        }
        TestCommands.Print($"{Taken.Count} pictures in {Path.GetFileName(Paths.BepInExRootPath)}/{Path.GetFileName(Folder)}, {Taken.Count(p => p.Warnings.Count > 0)} pages with warnings");
        if (missed.Count > 0) TestCommands.Fail($"no complete pictures of {string.Join("; ", missed.Distinct())}");
    }

    private static List<Subject> Subjects()
    {
        var all = new List<Subject>();
        foreach (var mod in ModMenu.Pages)
            foreach (var page in mod.SubPages.Prepend(mod))
            {
                if (page.Rows.Count == 0 && page.SubPages.Count > 0) continue; // Opening it goes straight to its first sub-page.
                all.Add(new(NameOf(page), () => Opened(() => ModMenu.Open(page), () => MenuWindow.Current?.Page == page)));
            }

        var hasQuality = OtherMods.IsLoaded(Quality);
        var (match, skip) = (GlobalValues.CurrentMatch, Skips.Last);
        void CloseMatch()
        {
            if (PopupCreator.Instance._debugMatch.gameObject.activeInHierarchy) PopupCreator.Instance._debugMatch.Close();
            GlobalValues.CurrentMatch = match;
        }
        if (hasQuality)
        {
            all.Add(new("Window: Contracts", () => Opened(() => PressRow("Contracts", "Offer renewals to players and staff"), () => IsWindow("Contracts"))));
            all.Add(new("Window: Welcome to Quality", () => Opened(() => PressRow("Skip day", "Answer the simplest prompts for me"), () => IsWindow("Welcome to Quality"))));
            all.Add(new("Window: Your skip", () => Opened(() =>
            {
                Skips.Last ??= ExampleSkip();
                PressRow("Skip day", "Last skip");
            }, () => IsWindow("Your skip")), () => Skips.Last = skip));
            all.Add(new("Window: Match report", () => OpenMatch(report: true), CloseMatch));
        }

        all.Add(new("Window: Your progress is not saved", () => Opened(() => HarmonyLib.AccessTools.Method(typeof(Autosaves), "Ask").Invoke(null, null), () => IsWindow("Your progress is not saved"))));

        all.Add(new("Window: Send feedback", () => Opened(() =>
        {
            ModMenu.Open(ModMenu.Pages.First(Feedback.IsFor));
            Overlay.Root.GetComponentsInChildren<Button>().First(b => b.name == "Feedback").onClick.Invoke();
        }, () => MenuWindow.Current?.FeedbackWindow != null)));

        foreach (var page in ModPages.All)
            all.Add(new($"Page: {page.Name}", () => Opened(() => { if (page.Button == null) page.Open(BuiltInCommands.Player()); else page.Open(); }, () => GamePages.Current == page.Name)));

        if (HomePanels.All.Count > 0) all.Add(GamePage("home"));
        if (hasQuality)
        {
            all.Add(GamePage("squad"));
            all.Add(GamePage("staffsquad"));
            all.Add(new("Game: Statistics", OpenStatistics));
            foreach (var tab in new[] { "Overview", "Players", "Teams", "Compare" }) all.Add(new($"Statistics: {tab}", () => OpenStatisticsTab(tab)));
            all.Add(new("Statistics: of a player", OpenPlayerStatistics));
            all.Add(new("Game: Player", OpenPlayer));
            all.Add(new("Game: Tournament statistics", OpenTournament));
        }
        all.Add(GamePage("settings"));
        if (MatchPanels.All.Count > 0) all.Add(new("Game: Window before a match", () => OpenMatch(report: false), CloseMatch));
        return all;
    }

    internal static string NameOf(MenuPage page) => page.Parent == null ? $"Menu: {page.Title}" : $"Menu: {page.Parent.Title}, {page.Title}";

    private static Subject GamePage(string name) =>
        new($"Game: {GamePages.Names[name]}", () => Opened(() => MainWindows._instance.SwitchWindows(name), () => GamePages.Current == name));

    private static IEnumerable<Wait> Opened(Action open, Func<bool> isOpen)
    {
        open();
        yield return Wait.Until(isOpen, "the page to open", 5f);
    }

    private static bool IsWindow(string title) => MenuWindow.Current?.Page is { IsWindow: true } page && page.Title == title;

    /// <summary>Presses a button on one of Quality's pages, also while its row is hidden.</summary>
    private static void PressRow(string subPage, string label)
    {
        var rows = ModMenu.Pages.Find(p => p.ModId == Quality)?.SubPages.Find(p => p.Title == subPage)?.Rows;
        var button = rows?.OfType<ButtonRow>().FirstOrDefault(r => r.Label == label) ?? throw new TestFailed($"Quality has no button \"{label}\" on {subPage}");
        button.OnClick();
    }

    private static T Current<T>() where T : Windows => MainWindows._instance._currentWindow?.TryCast<T>()!;

    private static IEnumerable<Wait> OpenStatistics()
    {
        MainWindows._instance.SwitchWindows("statistic");
        yield return Wait.Until(() => Current<StatisticWindow>() != null, "the statistics", 5f);
        yield return Wait.Pause(0.5f);
        Current<StatisticWindow>().ShowPlayers();
    }

    private static IEnumerable<Wait> OpenStatisticsTab(string tab)
    {
        GamePages.Open("home");
        yield return Wait.Pause(0.5f);
        GamePages.Open("statistic");
        var name = $"Tab {Translations.Of(Quality).Text(tab)}";
        Button? Find() => MainWindows._instance._currentWindow.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name);
        yield return Wait.Until(() => Find() != null && !Statistics.IsReading, $"the tab {tab}", 30f);
        yield return Wait.Pause(0.5f);
        Find()!.onClick.Invoke();
        yield return Wait.Pause(0.5f);
    }

    private static IEnumerable<Wait> OpenPlayerStatistics()
    {
        GamePages.Open("home");
        yield return Wait.Pause(0.5f);
        GamePages.OpenPlayerStatistics(BuiltInCommands.Player());
        yield return Wait.Pause(1f);
        yield return Wait.Until(() => !Statistics.IsReading, "the statistics", 30f);
        yield return Wait.Pause(0.5f);
    }

    private static IEnumerable<Wait> OpenPlayer()
    {
        GamePages.OpenPlayer(BuiltInCommands.Player());
        yield return Wait.Until(() => Current<global::Player>() != null && Active<Button>().Any(b => b.name == "Statistic" && b.IsInteractable()), "the player's page", 5f);
        Press("Statistic"); // Quality's rating is on this tab.
    }

    private static IEnumerable<Wait> OpenTournament()
    {
        GamePages.OpenTournament(PlayedTournament());
        yield return Wait.Until(() => Current<TournamentWindow>() != null, "the tournament", 5f);
        yield return Wait.Pause(0.5f);
        Current<TournamentWindow>().ShowStatistics();
        yield return Wait.Pause(0.5f);
        Current<TournamentWindow>()._statistics.ShowPlayers();
    }

    private static DataTournament PlayedTournament()
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        return Ratings.Tournaments(today.AddMonths(-6), today).LastOrDefault(t => t.PlayersStats is { Count: > 0 })
            ?? throw new TestFailed("nobody has played in a tournament yet. Move on a few days first");
    }

    /// <summary>The window before a match, for a match that only exists here. The game never gets to play it.</summary>
    private static IEnumerable<Wait> OpenMatch(bool report)
    {
        var rival = DataTeams.ERSTable().Snapshot().First(t => !DataTeam.IsOwnedByUser(t) && t.GetMainSquadPlayers().Count >= 5);
        var match = new DataMatch
        {
            Id = "quality-shots", Team1Id = GlobalValues.TeamId, Team2Id = rival.Id, TournamentId = PlayedTournament().Id, SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, Date = GlobalValues.CurrentDate,
        };
        if (OtherMods.IsLoaded(Quality))
        {
            // Put back when this page is done.
            Tests.Set(Quality, "MatchReport", true);
            Tests.Set(Quality, "OpenMatchReport", false);
            Tests.Set(Quality, "WhyThisWinChance", true);
        }
        GlobalValues.CurrentMatch = match;
        var window = PopupCreator.Instance._debugMatch;
        window.Init();
        yield return Wait.Until(() => window.gameObject.activeInHierarchy, "the window before a match", 5f);
        if (!report) yield break;
        yield return Wait.Until(() => MatchReportTests.ReportButton() != null, "the Report button", 5f);
        MatchReportTests.ReportButton()!.onClick.Invoke();
        yield return Wait.Until(() => MatchReportTests.IsReportOpen, "the report", 5f);
    }

    /// <summary>For a career without a skip yet.</summary>
    private static SkipReport ExampleSkip()
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        return new SkipReport
        {
            From = today.AddDays(-7), To = today,
            Done = new[] { new JournalEntry(today.AddDays(-3), Plugin.Id, "An example of something done for you") },
            Budgets = new Dictionary<BudgetType, (int Before, int After)> { [BudgetType.TRANSFER] = (100000, 125000), [BudgetType.OPERATIONAL] = (50000, 42000) },
        };
    }

    private static IEnumerable<Wait> Take(Subject subject, MenuStyle style)
    {
        using var settings = new Tests.Settings();
        foreach (var file in ModMenu.Pages.SelectMany(p => p.SubPages.Prepend(p)).SelectMany(p => p.Files).Distinct().ToList()) settings.Remember(file);
        var warnings = new List<string>();
        var files = new List<string>();
        try
        {
            foreach (var wait in subject.Open()) yield return wait;
            foreach (var wait in Settled(warnings)) yield return wait;

            var lists = Lists().Select(l => (List: l, Before: l.verticalNormalizedPosition, Step: ViewOf(l) * 0.9f / (l.content.rect.height - ViewOf(l)))).ToList();
            var needed = lists.Count == 0 ? 1 : lists.Max(l => 1 + Mathf.CeilToInt(1f / l.Step - 0.01f));
            for (var part = 0; part < Math.Min(needed, Most); part++)
            {
                if (lists.Count > 0)
                {
                    foreach (var (list, _, step) in lists) if (list != null) list.verticalNormalizedPosition = Mathf.Max(0f, 1f - part * step);
                    foreach (var wait in Settled(warnings)) yield return wait;
                }
                var name = Regex.Replace(subject.Name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
                var file = Path.Combine(Folder, $"shot-{Taken.Count + files.Count + 1:000}-{style.ToString().ToLowerInvariant()}-{name}{(needed > 1 ? $"-{part + 1}" : "")}.png");
                foreach (var wait in Capture(file)) yield return wait;
                files.Add(file);
            }
            if (needed > Most) warnings.Add($"it needs {needed} pictures, and only the first {Most} were taken");
            warnings.AddRange(Problems());
            foreach (var (list, before, _) in lists) if (list != null) list.verticalNormalizedPosition = before;
        }
        finally
        {
            ModMenu.Close();
            subject.Close?.Invoke();
        }
        yield return Wait.Pause(0f);
        warnings.AddRange(Errors.Take().Select(e => $"error in the log: {e}"));

        for (var i = 0; i < files.Count; i++)
        {
            var found = i == 0 ? warnings.Distinct().ToList() : new List<string>();
            Taken.Add(new(subject.Name, files[i], found));
            TestCommands.Print($"{Path.GetFileName(files[i])}: {subject.Name}{(files.Count > 1 ? $", part {i + 1} of {files.Count}" : "")}{(found.Count > 0 ? $". WARNING: {string.Join("; ", found)}" : "")}");
        }
    }

    /// <summary>What the picture is about. The game keeps other pages running out of sight.</summary>
    private static Transform Shown() => ModMenu.IsOpen ? Overlay.Root
        : PopupCreator.Instance._debugMatch is { } match && match.gameObject.activeInHierarchy ? match._holderCg.transform
        : MainWindows._instance._currentWindow.transform;

    private static float ViewOf(ScrollRect list) => (list.viewport != null ? list.viewport : list.GetComponent<RectTransform>()).rect.height;

    /// <summary>The lists that are longer than what is on screen. The menu's list of pages stays where it is, and so do the ones before a match.</summary>
    private static List<ScrollRect> Lists()
    {
        if (!ModMenu.IsOpen && GamePages.IsCovered() || MenuWindow.Current?.FeedbackWindow != null) return new(); // Nothing scrolls behind that window.
        var lists = Shown().GetComponentsInChildren<ScrollRect>().Where(l => l.vertical && l.content != null && ViewOf(l) > 1f);
        if (ModMenu.IsOpen) lists = lists.OrderByDescending(l => l.GetComponent<RectTransform>().rect.width).Take(1);
        return lists.Where(l => l.content.rect.height > ViewOf(l) + 2f).ToList();
    }

    /// <summary>Waits until nothing on screen has changed for a moment.</summary>
    private static IEnumerable<Wait> Settled(List<string> warnings)
    {
        var (last, same) = (0, 0);
        for (var tries = 0; tries < 30; tries++)
        {
            yield return Wait.Pause(0.1f);
            var now = Fingerprint();
            same = now == last ? same + 1 : 0;
            last = now;
            if (same == 3) yield break;
        }
        warnings.Add("something was still moving after 3 seconds");
    }

    private static int Fingerprint()
    {
        var hash = new HashCode();
        foreach (var root in new[] { Overlay.Root, Shown() }.Distinct())
        {
            foreach (var part in root.GetComponentsInChildren<Graphic>())
            {
                var (at, color) = (part.transform.position, part.canvasRenderer.GetColor());
                hash.Add(((int)Math.Round(at.x * 10f), (int)Math.Round(at.y * 10f), (int)(color.a * 50f)));
            }
            foreach (var group in root.GetComponentsInChildren<CanvasGroup>()) hash.Add((int)(group.alpha * 50f));
            foreach (var image in root.GetComponentsInChildren<Image>()) hash.Add(image.sprite is { } sprite ? sprite.Pointer : IntPtr.Zero);
            foreach (var text in root.GetComponentsInChildren<TMP_Text>()) hash.Add(text.text);
        }
        return hash.ToHashCode();
    }

    /// <summary>Text that doesn't fit and rows that overlap, in everything mods have drawn on this page. The game's own parts are left out.</summary>
    private static List<string> Problems()
    {
        var roots = new List<Transform> { Overlay.Root };
        if (!ModMenu.IsOpen)
        {
            var shown = Shown();
            if (ModPages.All.Any(p => p.Name == GamePages.Current) && !GamePages.IsCovered()) roots.Add(shown);
            else if (GamePages.Current is "statistic" && !GamePages.IsCovered()) roots.Add(shown);
            else roots.AddRange(shown.GetComponentsInChildren<RectTransform>().Where(r => r.name is "QualityPanel" or "QualityMatchPanel"));
        }
        var found = new List<string>();
        foreach (var root in roots)
        {
            foreach (var text in root.GetComponentsInChildren<TMP_Text>())
            {
                if (!Fits(text)) found.Add($"text {(text.overflowMode == TextOverflowModes.Overflow ? "runs over its box" : "is cut off")}: \"{Short(text.text)}\"");
                if (TranslationTests.MissingLetters(text) is { Length: > 0 } letters) found.Add($"the font has no {letters}: \"{Short(text.text)}\"");
            }
            foreach (var box in root.GetComponentsInChildren<RectTransform>().Where(r => r.name is "Content" or "Panel" or "QualityMatchPanel")) found.AddRange(Overlaps(box));
        }
        found = found.Distinct().ToList();
        if (Translations.Language == Translations.Pretend) return found.Concat(TranslationTests.Untranslated(roots).Select(t => $"not translated: \"{Short(t)}\"")).ToList();
        const int most = 10;
        return found.Count <= most ? found : found.Take(most).Append($"and {found.Count - most} more like these").ToList();
    }

    /// <summary>Whether every letter is drawn. TextMeshPro can leave out a whole line that is higher than its box, and the text is still in the object.</summary>
    internal static bool IsWhole(TMP_Text text)
    {
        text.ForceMeshUpdate(true, false);
        var info = text.textInfo;
        var seen = 0;
        for (var i = 0; i < info.characterCount; i++) if (info.characterInfo[i].isVisible) seen++;
        return seen >= Regex.Replace(text.text, @"<[^>]+>|\s", "").Length;
    }

    /// <summary>Whether a word goes on in the next line. After a hyphen it may.</summary>
    internal static bool BreaksWord(TMP_Text text)
    {
        text.ForceMeshUpdate(true, false);
        var info = text.textInfo;
        for (var i = 1; i < info.characterCount; i++)
        {
            var (last, next) = (info.characterInfo[i - 1], info.characterInfo[i]);
            if (last.isVisible && next.isVisible && last.lineNumber != next.lineNumber && last.character is not ('-' or '–')) return true;
        }
        return false;
    }

    internal static bool Fits(TMP_Text text)
    {
        // A text box scrolls. Text that sizes itself only gets so small.
        if (text.enableAutoSizing && !string.IsNullOrWhiteSpace(text.text)) return text.overflowMode != TextOverflowModes.Ellipsis || !text.isTextTruncated;
        if (string.IsNullOrWhiteSpace(text.text) || text.GetComponentInParent<TMP_InputField>() != null) return true;
        var box = text.rectTransform.rect;
        if (box.width < 1f) return false;
        if (text.textWrappingMode is TextWrappingModes.NoWrap or TextWrappingModes.PreserveWhitespaceNoWrap) return text.GetPreferredValues(text.text, 10000f, 0f).x <= box.width + 1f;
        // A single line may be a little taller than its box, because the space above and below the letters counts too.
        var height = text.GetPreferredValues(text.text, box.width, 0f).y;
        return height <= box.height + 2f || height < text.fontSize * 1.8f;
    }

    private static IEnumerable<string> Overlaps(RectTransform box)
    {
        var rows = new List<(RectTransform Row, float Left, float Right, float Bottom, float Top)>();
        for (var i = 0; i < box.childCount; i++)
        {
            if (box.GetChild(i).TryCast<RectTransform>() is not { } row || !row.gameObject.activeSelf || row.name == "Rule") continue;
            if (row.GetComponent<TMP_Text>() is { } text && string.IsNullOrWhiteSpace(text.text)) continue;
            var (at, size) = (row.localPosition, row.rect);
            if (size.width > 1f && size.height > 1f) rows.Add((row, at.x + size.xMin, at.x + size.xMax, at.y + size.yMin, at.y + size.yMax));
        }
        const float slack = 2f;
        for (var i = 0; i < rows.Count; i++)
            for (var j = i + 1; j < rows.Count; j++)
            {
                var (a, b) = (rows[i], rows[j]);
                if (Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) > slack && Math.Min(a.Top, b.Top) - Math.Max(a.Bottom, b.Bottom) > slack)
                    yield return $"rows overlap: \"{Label(a.Row)}\" and \"{Label(b.Row)}\"";
            }
    }

    private static string Label(RectTransform row) => Short(row.GetComponentsInChildren<TMP_Text>().Select(t => t.text).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? row.name);

    private static string Short(string text)
    {
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length <= 60 ? text : text[..60] + "...";
    }
}
