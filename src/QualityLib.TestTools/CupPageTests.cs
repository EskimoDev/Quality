using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.HallOfFameTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>
/// The pages of the World Cup. A test career is years before the first one, so the core plays it with this career's players on a clock of its
/// own, and the page gets that book. The career's date never changes.
/// </summary>
internal static class CupPageTests
{
    private const string PageName = "eskimodev.quality.world-cup";
    private static readonly (string Caption, string Part)[] Tabs =
        { ("Calendar", "Cup Calendar"), ("Overview", "Cup Overview"), ("Road to the Cup", "Cup Road"), ("Squad", "Cup Squad"), ("Match day", "Cup MatchDay"),
            ("Qualifier", "Cup Qualifier"), ("Groups", "Cup Groups"), ("Knockout", "Cup Knockout") };
    private static Action? _undo; // Of the command.

    internal static void Register()
    {
        TestCommands.Register("cswcstage", "cswcstage december|qualifier|groups|quarters|finished|later|oldquarters|old|real: fills the CSWC page with a Cup played for pictures. The old ones have 16 countries. Don't save.", StageCommand);
        TestCommands.Register("cswcpage", "cswcpage calendar|overview|qualifier|groups|knockout|road|squad [country]|matchday|match: opens a tab of the CSWC page, or its latest match. intl|events|ranking|history: opens a tab of International.", PageCommand);
        Add("the way in and before the draw", WayIn);
        Add("International menu, arrows and past winners", InternationalMenu);
        Add("International is in the menu after the tutorial", AfterTutorial);
        Add("International reads the players once for each event", ReadOnce);
        Add("what comes next and the events on International", WhatComesNext);
        Add("overview of a finished Cup of 16 countries", () => Staged("old", Finished));
        Add("overview while one of 16 countries is on", () => Staged("oldquarters", Playing));
        Add("qualifier after its first day", () => Staged("qualifier", Qualifier));
        Add("groups after two days", () => Staged("groups", Groups));
        Add("knockout while it is on", () => Staged("quarters", Knockout));
        Add("knockout of a finished Cup", () => Staged("finished", Champions));
        Add("road to the Cup", () => Staged("december", Road));
        Add("squad and why others are out", () => Staged("december", Squad));
        Add("locked squad", () => Staged("quarters", LockedSquad));
        Add("choosing between rivals", Standoff);
        Add("ranking and history on International", () => Staged("later", Ranking));

        static void Add(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("world cup page: " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    // What is on the page

    private static Transform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == PageName && r.GetComponent<Button>() == null);
    private static RectTransform[] On(string part) => Page is { } page ? Parts(part, page) : Array.Empty<RectTransform>();
    private static bool Says(Component? part, string text) => Texts(part).Any(t => t.Contains(text));
    private static void Click(RectTransform part) => part.GetComponent<Button>().onClick.Invoke();
    private static string Name(object country) => Translations.Country((string)country);
    private static string Nick(object id) => DataPlayers.Get((string)id)?.Nick ?? throw new TestFailed($"there is no player {id}");
    private static List<object> List(object of, string field) => Rows(of, field).Cast<object>().ToList();
    private static bool Is(object player, params string[] cuts) => cuts.Contains(Field(player, "Cut").ToString());
    private static Button? WayInButton => Active<Button>().FirstOrDefault(b => Caption(b).Equals("CSWC", StringComparison.OrdinalIgnoreCase));

    internal static IEnumerable<Wait> Drawn()
    {
        var page = ModPages.All.Single(p => p.Name == PageName);
        page.Refresh();
        yield return Wait.Pause(0f);
        yield return Wait.Until(() => ModPages.IsShown && GamePages.Current == PageName && !page.Stale && On("Tabs").Length == 1, "the CSWC page", 20f);
        yield return Wait.Pause(0.6f); // A page that has just opened takes no clicks while it fades in.
    }

    internal static IEnumerable<Wait> Open(string caption)
    {
        ModMenu.Close();
        if (GamePages.Current != PageName) ModPages.All.Single(p => p.Name == PageName).Open();
        foreach (var wait in Drawn()) yield return wait;
        Click(On($"Tab {caption}").SingleOrDefault() ?? throw new TestFailed($"there is no tab {caption}"));
        foreach (var wait in Drawn()) yield return wait;
        Same(1, On(Tabs.Single(t => t.Caption == caption).Part).Length, $"the tab {caption} on screen");
    }

    /// <summary>Opens International as the links elsewhere do, and then one of its tabs with a click.</summary>
    internal static IEnumerable<Wait> OpenInternational(string tab)
    {
        ModMenu.Close();
        Ask("International", "Open");
        yield return NationalMatchDayTests.InternationalReady("Overview");
        yield return Wait.Pause(0.6f);
        if (tab == "Overview") yield break;
        foreach (var wait in PressTab(tab)) yield return wait;
    }

    /// <summary>Clicks a tab of International, which is open.</summary>
    internal static IEnumerable<Wait> PressTab(string tab)
    {
        NativeTests.Press(OnInternational($"Tab {tab}").SingleOrDefault() ?? throw new TestFailed($"International has no tab {tab}"));
        yield return NationalMatchDayTests.InternationalReady(tab);
        yield return Wait.Pause(0.3f);
    }

    internal static RectTransform[] OnInternational(string part) =>
        Active<RectTransform>().FirstOrDefault(r => r.name == NationalMatchDayTests.InternationalPage && r.GetComponent<Button>() == null) is { } page ? Parts(part, page) : Array.Empty<RectTransform>();

    /// <summary>A World Cup from its first tab on, as a link elsewhere opens it: at the stage it has reached.</summary>
    private static IEnumerable<Wait> OpenYear(int year)
    {
        ModMenu.Close();
        if (GamePages.Current != PageName) ModPages.All.Single(p => p.Name == PageName).Open();
        foreach (var wait in Drawn()) yield return wait;
        Ask("CupPage", "ShowYear", Choice("CupEvent", "WorldCup"), year);
        foreach (var wait in Drawn()) yield return wait;
    }

    // The made-up clock

    internal static void SwitchOn()
    {
        PlusAnswer.Yes();
        Set(PlusTests.Mod, "QualityPlus", true);
        Set(PlusTests.Mod, "QPWorldCup", true);
        Check(Ask("WorldCup", "get_Book") != null, "the CSWC is still off");
    }

    /// <summary>A Cup as far as a date, with the offered job taken.</summary>
    private static object Played(string stage)
    {
        if (stage is "old" or "oldquarters")
        {
            var old = OldBook();
            for (var day = 2; day <= (stage == "old" ? 8 : 6); day++) Advance(old, January.AddDays(day - 1), true);
            return old;
        }
        var book = Start();
        Check((bool)Call(Field(book, "Current"), "Answer", true, December)!, "there was no job offer to accept");
        if (stage == "december") return book;
        Advance(book, January);
        var last = stage switch { "qualifier" => -2, "groups" => 3, "quarters" => 6, _ => 8 };
        foreach (var day in WideDays.Where(d => d <= last)) Advance(book, OnDay(day), true);
        if (stage == "later") Advance(book, new DateTime(2029, 12, 1));
        return book;
    }

    /// <summary>Puts a book on the page. Run what this returns to put the career's own back.</summary>
    private static Action Put(object book)
    {
        var live = Ask("WorldCup", "get_Book")!;
        var current = AccessTools.Field(live.GetType(), "Current");
        var (before, history) = (current.GetValue(live), List(live, "History"));
        Fill(current.GetValue(book), List(book, "History"));
        return () => Fill(before, history);

        void Fill(object? cup, List<object> past)
        {
            current.SetValue(live, cup);
            var rows = Rows(live, "History");
            rows.Clear();
            foreach (var one in past) rows.Add(one);
            CountAgain();
        }
    }

    /// <summary>The page reads all players only once a day.</summary>
    private static void CountAgain()
    {
        var counted = AccessTools.Field(Of("CupPage"), "_counted");
        counted.SetValue(null, Activator.CreateInstance(counted.FieldType));
        Ask("CupPage", "Refresh");
    }

    private static IEnumerable<Wait> Staged(string stage, Func<object, IEnumerable<Wait>> run)
    {
        SwitchOn();
        var book = Played(stage);
        var undo = Put(book);
        try { foreach (var wait in run(book)) yield return wait; }
        finally { undo(); }
    }

    private static void StageCommand(string[] words)
    {
        Check(InCareer, "open a test career first");
        var stage = words.FirstOrDefault() ?? "";
        Check(stage is "december" or "qualifier" or "groups" or "quarters" or "finished" or "later" or "oldquarters" or "old" or "real",
            "use december, qualifier, groups, quarters, finished, later, oldquarters, old or real");
        _undo?.Invoke();
        _undo = null;
        if (stage == "real") return;
        SwitchOn();
        _undo = Put(Played(stage));
    }

    private static IEnumerable<Wait> PageCommand(string[] words)
    {
        Check(InCareer, "open a test career first");
        if (Ask("WorldCup", "get_Book") == null) SwitchOn();
        CloseMatch();
        var name = words.FirstOrDefault() ?? "";
        if (name is "intl" or "events" or "ranking" or "history")
        {
            foreach (var wait in OpenInternational(name switch { "events" => "Events", "ranking" => "Ranking", "history" => "History", _ => "Overview" })) yield return wait;
            yield return Wait.Pause(1f);
            yield break;
        }
        // A World Cup with a qualifier has a tab for each stage in place of the overview.
        foreach (var wait in Open("Squad")) yield return wait;
        var stages = On("Tab Overview").Length == 0;
        var tab = name switch
        {
            "calendar" => "Calendar", "match" when stages => "Knockout", "overview" when stages => "Qualifier", "overview" or "match" => "Overview", "road" => "Road to the Cup",
            "qualifier" => "Qualifier", "groups" => "Groups", "knockout" => "Knockout", "squad" => "Squad", "matchday" => "Match day",
            _ => throw new TestFailed("use calendar, overview, qualifier, groups, knockout, road, squad, matchday, match, intl, events, ranking or history")
        };
        foreach (var wait in Open(tab)) yield return wait;
        if (name == "squad" && words.Length > 1)
        {
            Ask("CupPage", "ShowSquad", string.Join(" ", words.Skip(1)));
            foreach (var wait in Drawn()) yield return wait;
        }
        if (name == "match")
        {
            Click(On("Cup tie").LastOrDefault() ?? On("Cup game").LastOrDefault() ?? throw new TestFailed("no match was played. Use cswcstage quarters or finished first"));
            yield return Wait.Until(() => Figures().Length > 0, "the match", 5f);
        }
        yield return Wait.Pause(1f); // The pictures load by themselves.
    }

    // The window of a match

    private static RectTransform[] Figures() => Active<RectTransform>().Where(r => r.name == "Cup figures").ToArray();
    private static void CloseMatch() => (AccessTools.Field(Of("CupMatch"), "_open").GetValue(null) as NativeWindow)?.Close();

    /// <summary>The ten lines have the kills and deaths these figures say.</summary>
    private static void CheckFigures(IEnumerable<object> figures, string what)
    {
        var wanted = figures.GroupBy(p => (string)Field(p, "Id")).Select(g => $"{Nick(g.Key)} {g.Sum(p => (int)Field(p, "Maps"))} {g.Sum(p => (int)Field(p, "Kills"))}–{g.Sum(p => (int)Field(p, "Deaths"))}").OrderBy(x => x, StringComparer.Ordinal);
        var shown = Figures().Select(row =>
        {
            var texts = Texts(row).Where(t => t != "").ToArray();
            return $"{texts[0]} {texts[1]} {texts.First(t => t.Contains('–') && t.All(c => c == '–' || char.IsDigit(c)))}";
        }).OrderBy(x => x, StringComparer.Ordinal);
        Same(string.Join(", ", wanted), string.Join(", ", shown), what);
    }

    // The tests

    private static IEnumerable<Wait> InternationalMenu()
    {
        const string name = NationalMatchDayTests.InternationalPage;
        Set(PlusTests.Mod, "HallOfFame", true);
        Set(PlusTests.Mod, "QPWorldCup", false);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var windows = MainWindows._instance;
        var menu = windows._topLogo;
        Button Entry(string id) => menu._allLeftButtons.Single(b => b != null && b.name == id);
        var entry = Entry(name);
        Check(!entry.gameObject.activeSelf, "International shown with the CSWC off");
        try
        {
            CupScreens.International("intl-job");
            yield return Wait.Pause(0.5f);
            Same(Entry("tournaments").transform.GetSiblingIndex() + 1, entry.transform.GetSiblingIndex(), "International after Tournaments");
            Same(entry.transform.GetSiblingIndex() + 1, Entry(PlusTests.Mod + ".hall-of-fame").transform.GetSiblingIndex(), "Hall of fame after International");
            Check(GamePages.Open(name), "the menu entry could not be clicked");
            yield return NationalMatchDayTests.InternationalReady();
            yield return Wait.Pause(0.6f);
            Highlight();
            foreach (var wait in PressTab("Events")) yield return wait;
            Same(1, OnInternational("International Masters").Length, "Masters among the events");
            foreach (var wait in PressTab("History")) yield return wait;
            var winner = OnInternational("Cup past").Single(r => Says(r, "2028"));
            var old = Rows(CupScreens.Book, "History")[0]!;
            Check(Says(winner, Name(Field(old, "Champion"))) && Says(winner, "CSWC"), "wrong winner");
            NativeTests.Press(winner);
            yield return Wait.Until(() => GamePages.Current == PageName && Says(Page, "7 to 10 January 2028"), "the previous CSWC", 10f);
            yield return Wait.Pause(0.6f);
            Lit("on an event's page");
            Check(entry.interactable, "International can't be clicked on an event's page");
            windows.GoBack();
            yield return NationalMatchDayTests.InternationalReady("History");
            yield return Wait.Pause(0.6f);
            Highlight();
            foreach (var wait in PressTab("Overview")) yield return wait;
            windows.GoBack();
            yield return PageReady("home", 0.6f);
            Same("home", GamePages.Current, "Back from International");
            windows.GoForward();
            yield return NationalMatchDayTests.InternationalReady();
            yield return Wait.Pause(0.6f);
            Highlight();
            foreach (var (caption, part) in new[] { ("Open squad", "Cup Squad"), ("Match day", "Cup MatchDay") })
            {
                var link = windows._currentWindow.GetComponentsInChildren<Button>().Single(b => Caption(b) == caption);
                NativeTests.Press(link.GetComponent<RectTransform>());
                yield return Wait.Until(() => GamePages.Current == PageName && On(part).Length == 1, caption, 10f);
                yield return Wait.Pause(0.6f);
                windows.GoBack();
                yield return NationalMatchDayTests.InternationalReady();
                yield return Wait.Pause(0.6f);
            }
            Ask("QualityPlus", "Answer", false);
            Check(!entry.gameObject.activeSelf, "International in a career that declined Plus");
            Ask("QualityPlus", "Answer", true);
            Check(entry.gameObject.activeSelf, "International did not return with Plus");
        }
        finally { CupScreens.Restore(); }

        void Highlight()
        {
            Check(!entry.interactable, "International is not selected");
            Lit("on International");
        }

        void Lit(string where)
        {
            var bar = menu._bgForBtns.rectTransform;
            Check(entry.gameObject.activeInHierarchy && bar.gameObject.activeInHierarchy && (bar.position - entry.transform.position).sqrMagnitude < 0.01f,
                $"International isn't lit on the left {where}");
        }
    }

    /// <summary>The first day after the tutorial opens the book, and nothing else arranges the menu then.</summary>
    private static IEnumerable<Wait> AfterTutorial()
    {
        PlusAnswer.Yes();
        Set(PlusTests.Mod, "QualityPlus", true);
        Set(PlusTests.Mod, "QPWorldCup", false);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var entry = MainWindows._instance._topLogo._allLeftButtons.Single(b => b != null && b.name == NationalMatchDayTests.InternationalPage);
        // As in a career that has just been opened.
        foreach (var name in new[] { "Data", "Recovery" })
        {
            var data = AccessTools.Field(Of("WorldCup"), name).GetValue(null)!;
            AccessTools.Property(data.GetType(), "SaveChanges").SetValue(data, false);
        }
        try
        {
            GlobalValues.IsTutorial = true;
            Set(PlusTests.Mod, "QPWorldCup", true);
            Check(Ask("WorldCup", "get_Book") == null && !entry.gameObject.activeSelf, "International is there during the tutorial, so this proves nothing");
        }
        finally { GlobalValues.IsTutorial = false; }
        CupScreens.Pass();
        Check(Ask("WorldCup", "get_Book") != null, "the CSWC didn't start after the tutorial");
        Check(entry.gameObject.activeSelf, "International is missing after the tutorial");
    }

    private static int _reads;
    private static void CountRead() => _reads++;

    /// <summary>With no event under way and a Masters next, the page needs the countries of both events.</summary>
    private static IEnumerable<Wait> ReadOnce()
    {
        const string name = NationalMatchDayTests.InternationalPage;
        var harmony = new Harmony(Plugin.Id + ".cupreads");
        try
        {
            CupScreens.International("intl-none");
            harmony.Patch(AccessTools.Method(Of("CupSquads"), "Countries"), prefix: new HarmonyMethod(typeof(CupPageTests), nameof(CountRead)));
            CountAgain();
            _reads = 0;
            ModMenu.Close();
            yield return Wait.Until(() => GamePages.Open(name), "International in the menu", 15f);
            yield return NationalMatchDayTests.InternationalReady();
            Same(8, CupScreens.Named("International entrant").Length, "countries in the next Masters");
            Same(2, _reads, "readings of all players for both events");
            var page = ModPages.All.Single(p => p.Name == name);
            for (var i = 0; i < 2; i++)
            {
                page.Refresh();
                yield return Wait.Until(() => !page.Stale, "International to be drawn again", 5f);
            }
            Same(2, _reads, "readings after two more drawings");
            yield return Wait.Pause(0.6f); // A page that has just opened takes no clicks while it fades in.
            foreach (var tab in new[] { "Events", "Ranking", "History", "Overview" })
                foreach (var wait in PressTab(tab)) yield return wait;
            Same(2, _reads, "readings after every tab");
        }
        finally
        {
            harmony.UnpatchSelf();
            CupScreens.Restore();
        }
    }

    /// <summary>On the first day of a CSWC with a job, and then without one before a Masters.</summary>
    private static IEnumerable<Wait> WhatComesNext()
    {
        try
        {
            foreach (var (day, year) in new[] { (new DateTime(2030, 1, 3), 2030), (new DateTime(2030, 1, 4), 2031), (new DateTime(2031, 1, 1), 2031), (new DateTime(2031, 1, 2), 2032) })
                Same(year, (int)Ask("CupBook", "Following", Choice("CupEvent", "JanuaryCup"), day)!, $"the next January Cup on {day:d MMM yyyy}");
            CupScreens.International("intl-job");
            foreach (var wait in OpenInternational("Overview")) yield return wait;
            var steps = OnInternational("International next").Select(r => Texts(r).Where(t => t != "").ToArray()).ToList();
            // Column by column: date, event, stage, and what it means.
            Check(steps.Exists(s => s[1] == "CSWC" && s[2] == "Final" && s[3] is "If you win the semi-final" or "You are out"), $"the final is missing: {Lines(steps)}");
            Check(steps.Exists(s => s[0] == "End of 2030" && s[1] == "Nations Masters" && (s[3].Contains("as of today"))), $"the next Masters is missing: {Lines(steps)}");
            foreach (var wait in PressTab("Events")) yield return wait;
            Same(2, OnInternational("International event").Length, "panels with two events on");
            foreach (var past in List(CupScreens.Book, "History"))
                Check(OnInternational("International last winner").Any(r => Says(r, Name(Field(past, "Champion"))) && Says(r, $"{Field(past, "Year")}")), $"the winner of {Field(past, "Year")} is missing");
            CupScreens.Restore();

            CupScreens.International("intl-none");
            foreach (var wait in OpenInternational("Overview")) yield return wait;
            steps = OnInternational("International next").Select(r => Texts(r).Where(t => t != "").ToArray()).ToList();
            Same("Nations Masters: The best eight of the ranking", $"{steps[0][1]}: {steps[0][3]}", "who gets into a Masters without the small cups");
            NativeTests.Press(OnInternational("International next")[0]);
            yield return Wait.Until(() => GamePages.Current == PageName && On("Cup Overview").Length == 1, "the Masters after a click on its line", 10f);
        }
        finally { CupScreens.Restore(); }

        static string Lines(IEnumerable<string[]> steps) => string.Join(" / ", steps.Select(s => string.Join(" | ", s)));
    }

    private static IEnumerable<Wait> WayIn()
    {
        Set(PlusTests.Mod, "QPWorldCup", false);
        Set(PlusTests.Mod, "TournamentsPage", false); // This is about the rows on the game's own page.
        GamePages.Open("tournaments");
        yield return PageReady("tournaments", 0.5f);
        yield return Wait.Pause(1f);
        var next = (int)Ask("CupBook", "Next", new DateTime(GlobalValues.CurrentDate.Ticks).Date)!;
        foreach (var wait in NationalMatchDayTests.TurnTo(new DateTime(next, 1, 1))) yield return wait;
        Same(0, CupScreens.Named("Cup tournament").Length, "rows while the CSWC is off");
        SwitchOn();
        yield return Wait.Until(() => CupScreens.Named("Cup tournament").Length == 1, "the CSWC among the tournaments", 10f);
        Check(WayInButton == null, "the old button is still at the top of Tournaments");
        CupScreens.Named("Cup tournament").Single().GetComponentsInChildren<Button>().First().onClick.Invoke();
        yield return NationalMatchDayTests.InternationalReady();
        yield return Wait.Pause(0.6f);
        Same(0, CupScreens.Named("International Masters").Length, "Masters while switched off");
        Same(0, CupScreens.Named("Cup accept").Length, "a job before offers arrive");
        NativeTests.Press(CupScreens.Named("International WorldCup").Single());
        yield return Wait.Until(() => GamePages.Current == PageName, "the CSWC page to open", 5f);
        SkipIf(Entered() < 32, "fewer than 32 countries can field five in this career");
        foreach (var wait in Open("Qualifier")) yield return wait;

        Check(Says(Page, $"2 and 3 January {next}") && Says(Page, "As of today"), "the dates of the next qualifier are missing");
        Same(FirstPairs(Entered()), On("Cup fixture").Length, "pairs there would be");
        Same(0, On("Cup qualifier").Length, "matches before the squads lock");
        foreach (var wait in Open("Groups")) yield return wait;
        Same(1, On("Cup no groups").Length, "a word about the draw");
        Same(0, On("Cup place").Length, "groups before the draw");
        foreach (var wait in Open("Knockout")) yield return wait;
        Same(15, On("Cup open tie").Length, "open places in the bracket");

        Set(PlusTests.Mod, "QPWorldCup", false);
        foreach (var _ in Enumerable.Range(0, 3)) yield return Wait.Pause(0f);
        yield return Wait.Until(() => Says(Page, "There is no CSWC in this career now"), "the note on the page", 5f);
        Same(0, On("Tabs").Length, "tabs while it is off");
    }

    private static IEnumerable<Wait> Finished(object book)
    {
        var cup = List(book, "History").Single();
        foreach (var wait in Open("Overview")) yield return wait;
        Same(16, On("Cup place").Length, "countries in the groups");
        Same(24, On("Cup game").Length, "group matches");
        Same(7, On("Cup tie").Length, "knockout matches");
        var champions = On("Cup champions").Single();
        Check(Says(champions, Name(Field(cup, "Champion"))), $"the champions are missing: {string.Join(" | ", Texts(champions))}");
        Check(Says(champions, Nick(Field(cup, "Mvp"))), "the MVP is missing");
        if ((string)Field(cup, "Coach") != "") Check(Says(Page, $"You coach {Name(Field(cup, "Coach"))}"), "your country isn't named");

        // The final is alone in the last column.
        var final = List(cup, "Results").Last();
        NativeTests.Press(On("Cup tie").OrderByDescending(t => t.position.x).First());
        yield return Wait.Until(() => Figures().Length == 10, "the figures of the final", 5f);
        Check(Active<RectTransform>().Any(r => r.name == "Cup whole"), "it doesn't say that the figures are for the whole CSWC");
        CheckFigures(List(cup, "Players").Where(p => Field(p, "Country").Equals(Field(final, "One")) || Field(p, "Country").Equals(Field(final, "Two"))), "figures over the whole CSWC");
        CloseMatch();
    }

    private static IEnumerable<Wait> Playing(object book)
    {
        var results = List(Field(book, "Current"), "Results");
        foreach (var wait in Open("Overview")) yield return wait;
        Same(24, On("Cup game").Length, "group matches");
        Same(4, On("Cup tie").Length, "quarter-finals that were played");
        Same(2, On("Cup fixture").Length, "semi-finals to come");
        Same(0, On("Cup champions").Length, "champions before the final");

        // The first tie from the top is the first in the bracket.
        var match = results.First(m => (int)Field(m, "Day") == 6);
        Check(Says(On("Cup tie")[0], Name(Field(match, "One"))) && Says(On("Cup tie")[0], Name(Field(match, "Two"))), "the bracket isn't in order");
        NativeTests.Press(On("Cup tie")[0]);
        yield return Wait.Until(() => Figures().Length == 10, "the figures of a quarter-final", 5f);
        var maps = List(match, "Maps");
        var score = Active<RectTransform>().Single(r => r.name == "Cup score");
        Check(Says(score, $"{maps.Count(m => (int)Field(m, "A") > (int)Field(m, "B"))} – {maps.Count(m => (int)Field(m, "A") < (int)Field(m, "B"))}"), "the wrong score");
        CheckFigures(maps.SelectMany(m => List(m, "Players")), "figures of all maps");
        Click(Active<RectTransform>().Single(r => r.name == $"Tab {(MapType)(int)Field(maps[1], "Map")}"));
        yield return Wait.Pause(0f);
        yield return Wait.Until(() => Figures().Length == 10, "the figures of one map", 5f);
        CheckFigures(List(maps[1], "Players"), "figures of the second map");
        CloseMatch();
        yield return Wait.Pause(0f);

        var game = On("Cup game")[0];
        Click(game);
        yield return Wait.Until(() => Figures().Length == 10, "the figures of a group match", 5f);
        CloseMatch();
    }

    private static IEnumerable<Wait> Qualifier(object book)
    {
        var cup = Field(book, "Current");
        foreach (var wait in OpenYear(2028)) yield return wait;
        Same(1, On("Cup Qualifier").Length, "the stage it is at");
        var rows = On("Cup qualifier");
        Same(FirstRound(cup), rows.Length, "matches that were played");
        Same(FirstPairs(List(cup, "Field").Count) - rows.Length + 8, On("Cup fixture").Length, "countries without an opponent, and the second round");
        string Of(int seed) => Name(Field(List(cup, "Field").Single(t => (int)Field(t, "Seed") == seed), "Country"));
        Check(Says(rows[0], Of(17)) && Says(rows[0], Of(32)), $"the first match isn't 17 against 32: {string.Join(" | ", Texts(rows[0]))}");
        var winner = Field(List(cup, "Results")[0], "Winner");
        Check(Says(rows[0], "In the CSWC") && Says(rows[0], "Second chance") && Says(rows[0], Name(winner)), "what the first match means is missing");
        Same(8, rows.Count(r => Says(r, "Second chance")), "countries with a second chance");
        NativeTests.Press(rows[0]);
        yield return Wait.Until(() => Figures().Length == 10, "the figures of a qualifier", 5f);
        CheckFigures(List(List(cup, "Results")[0], "Maps").SelectMany(m => List(m, "Players")), "figures of the first match");
        CloseMatch();
        yield return Wait.Pause(0.2f);
        foreach (var tab in new[] { "Road to the Cup", "Calendar" }) // Links beside the tabs.
            foreach (var wait in Open(tab)) yield return wait;
    }

    private static IEnumerable<Wait> Groups(object book)
    {
        var cup = Field(book, "Current");
        foreach (var wait in OpenYear(2028)) yield return wait;
        Same(1, On("Cup Groups").Length, "the stage it is at");
        Same(32, On("Cup place").Length, "countries in the groups");
        Same(32, On("Cup game").Length, "matches of two days");
        Same(16, On("Cup fixture").Length, "matches of the last day");
        foreach (var match in List(cup, "Results").Where(m => (int)Field(m, "Day") == 3 && !(bool)Call(m, "get_IsWalkover")!))
        {
            var (one, two) = ((string)Field(match, "One"), (string)Field(match, "Two"));
            Same($"{Ask("CupOverview", "ScoreOf", match, one)}", string.Join(" – ", $"{Ask("CupOverview", "ScoreOf", match, two)}".Split(" – ").Reverse()), "a score from the other side");
        }
        // Two wins can be caught by one country at most, unless three are level, which the table decides.
        var words = On("Cup place").Select(r => (Row: r, In: Says(r, "Through"), Out: Says(r, "Out"))).ToList();
        Check(words.All(w => !(w.In && w.Out)) && words.Count(w => w.In) <= 16 && words.Count(w => w.Out) <= 16, "too many countries are decided");
        var results = List(cup, "Results").Where(m => (int)Field(m, "Day") >= 2).ToList();
        foreach (var (row, isIn, isOut) in words)
        {
            var team = List(cup, "Field").Single(t => Texts(row).Contains(Name(Field(t, "Country"))));
            var won = results.Count(m => Field(m, "Winner").Equals(Field(team, "Country")));
            Check(!isIn || won == 2, "a country is through without two wins after two days");
            Check(!isOut || won == 0, "a country is out with a win after two days");
        }
        Click(On("Cup game")[0]);
        yield return Wait.Until(() => Figures().Length == 10, "the figures of a group match", 5f);
        CloseMatch();
    }

    private static IEnumerable<Wait> Knockout(object book)
    {
        foreach (var wait in OpenYear(2028)) yield return wait;
        Same(1, On("Cup Knockout").Length, "the stage it is at");
        Same(12, On("Cup tie").Length, "round of 16 and quarter-finals");
        Same(2, On("Cup fixture").Length, "semi-finals to come");
        Same(1, On("Cup open tie").Length, "a final without teams");
        Same(0, On("Cup champions").Length, "champions before the final");
        var match = List(Field(book, "Current"), "Results").First(m => (int)Field(m, "Day") == 5);
        Check(Says(On("Cup tie")[0], Name(Field(match, "One"))) && Says(On("Cup tie")[0], Name(Field(match, "Two"))), "the bracket isn't in order");
        NativeTests.Press(On("Cup tie")[0]);
        yield return Wait.Until(() => Figures().Length == 10, "the figures of the round of 16", 5f);
        CheckFigures(List(match, "Maps").SelectMany(m => List(m, "Players")), "figures of all maps");
        CloseMatch();
    }

    private static IEnumerable<Wait> Champions(object book)
    {
        var cup = List(book, "History").Single();
        foreach (var wait in OpenYear(2028)) yield return wait;
        Same(15, On("Cup tie").Length, "knockout matches");
        var champions = On("Cup champions").Single();
        Check(Says(champions, Name(Field(cup, "Champion"))) && Says(champions, Nick(Field(cup, "Mvp"))), $"champions or MVP missing: {string.Join(" | ", Texts(champions))}");
        foreach (var wait in Open("Groups")) yield return wait;
        Same(48, On("Cup game").Length, "group matches");
        Same(16, On("Cup place").Count(r => Says(r, "Through")), "countries that went through");
        foreach (var wait in Open("Qualifier")) yield return wait;
        Same(FirstRound(cup) + SecondRound(cup), On("Cup qualifier").Length, "matches of the qualifier");
    }

    /// <summary>How many of a country could play together, counted here and not by the page.</summary>
    private static int Playable(object team)
    {
        var (count, clubs) = (0, new Dictionary<string, int>());
        foreach (var player in List(team, "Players").Where(p => !Is(p, "Retired", "Unavailable")))
        {
            var club = (string)Field(player, "Club");
            clubs[club] = clubs.GetValueOrDefault(club) + 1;
            if (club == "" || clubs[club] <= 3) count++;
        }
        return count;
    }

    private static IEnumerable<Wait> Road(object book)
    {
        foreach (var wait in Open("Road to the Cup")) yield return wait;
        var all = ((System.Collections.IList)Ask("CupSquads", "Countries", "", Choice("CupEvent", "WorldCup"), January.Year)!).Cast<object>().ToList();
        var entrants = List(Field(book, "Current"), "Provisional").OrderBy(t => (int)Field(t, "Seed")).ToList();
        var rows = On("Cup in");
        var entered = Entered();
        Same(entered, rows.Length, "countries in the CSWC or its qualifier");
        for (var i = 0; i < entered; i++)
            Check(Texts(rows[i]).Contains($"{i + 1}") && Says(rows[i], Name(Field(entrants[i], "Country"))), $"seed {i + 1} is wrong: {string.Join(" | ", Texts(rows[i]))}");
        Same(all.Count(t => Playable(t) >= 5) - entered, On("Cup out").Length, "countries that can field five but aren't in the qualifier");
        Listed("Cup one short", 4, 4);
        Listed("Cup short", 1, 3);
        Check(Says(On("Cup seeding").Single(), "the next 32 play a qualifier"), "how countries get in is missing");

        void Listed(string part, int from, int to)
        {
            var wanted = all.Where(t => Playable(t) >= from && Playable(t) <= to).Select(t => Name(Field(t, "Country"))).OrderBy(x => x, StringComparer.Ordinal);
            var shown = On(part).Select(r => Texts(r).First(t => t != "")).OrderBy(x => x, StringComparer.Ordinal);
            Same(string.Join(", ", wanted), string.Join(", ", shown), part);
        }
    }

    private static IEnumerable<Wait> Squad(object book)
    {
        var cup = Field(book, "Current");
        var country = (string)Field(cup, "Coach");
        var team = List(cup, "Provisional").Single(t => Field(t, "Country").Equals(country));
        Ask("CupPage", "ShowSquad", country);
        foreach (var wait in Open("Squad")) yield return wait;
        CheckFive(team);
        Check(Says(Page, "Squads lock on 2 January 2028"), "it doesn't say that the squad can change");

        // The best one gets injured, so somebody else takes the place.
        var best = List(team, "Players").First(p => Is(p, "Selected"));
        DataPlayers.Get((string)Field(best, "Id")).PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        CountAgain();
        foreach (var wait in Drawn()) yield return wait;
        Same(5, On("Cup player").Length, "players after the injury");
        Check(!On("Cup player").Any(r => Says(r, Nick(Field(best, "Id")))), "the injured player is still in the five");
        var miss = On("Cup candidate").FirstOrDefault(r => Texts(r).Contains(Nick(Field(best, "Id")))) ?? throw new TestFailed("the injured player isn't among the candidates");
        Check(Says(miss, "Injured") && Says(miss, "Can't be chosen"), $"the wrong reason: {string.Join(" | ", Texts(miss))}");

        // A country that the player doesn't coach.
        Ask("CupPage", "ShowSquad", (string)Field(List(cup, "Provisional").First(t => !Field(t, "Country").Equals(country)), "Country"));
        foreach (var wait in Drawn()) yield return wait;
        Check(Says(Page, "Provisional until 2 January 2028"), "it doesn't say that the squad of another country can change");
        Same(On("Cup miss").Length, On("Cup why").Length, "reasons for those left out");
    }

    private static void CheckFive(object team)
    {
        var wanted = List(team, "Players").Where(p => Is(p, "Selected")).Select(p => Nick(Field(p, "Id"))).ToList();
        var rows = On("Cup player");
        Same(5, rows.Length, "players in the five");
        for (var i = 0; i < 5; i++) Check(Texts(rows[i]).Contains(wanted[i]), $"player {i + 1} should be {wanted[i]}: {string.Join(" | ", Texts(rows[i]))}");
    }

    private static IEnumerable<Wait> LockedSquad(object book)
    {
        var cup = Field(book, "Current");
        var team = List(cup, "Field").First(t => !Field(t, "Country").Equals(Field(cup, "Coach"))); // Ours has a page of its own.
        // Nothing that happens now changes it.
        DataPlayers.Get((string)Field(List(team, "Players").First(p => Is(p, "Selected")), "Id")).PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        CountAgain();
        Ask("CupPage", "ShowSquad", (string)Field(team, "Country"));
        foreach (var wait in Open("Squad")) yield return wait;
        CheckFive(team);
        Check(Says(Page, "Locked for the 2028 CSWC"), "it doesn't say that the squad is locked");
    }

    // Two players who are rivals only in this test. The game has none before QP Personality tells of them.
    private static (string One, string Other) _rivals;
    private static bool AreRivals(string __0, string __1, ref bool __result)
    {
        __result = (__0, __1) == _rivals || (__1, __0) == _rivals;
        return false;
    }

    private static IEnumerable<Wait> Standoff()
    {
        SkipIf(new DateTime(GlobalValues.CurrentDate.Ticks) >= January.AddDays(1), "this career is past the first draw, so its squad can't be changed");
        SwitchOn();
        var strongest = List(Field(Start(), "Current"), "Provisional").OrderByDescending(t => Read<double>(t, "Strength")).First();
        var country = (string)Field(strongest, "Country");
        var two = List(strongest, "Players").Where(p => Is(p, "Selected")).Take(2).Select(p => (string)Field(p, "Id")).ToArray();
        var harmony = new Harmony(Plugin.Id + ".cuprivals");
        Action? undo = null;
        try
        {
            _rivals = (two[0], two[1]);
            harmony.Patch(AccessTools.Method(Of("CupRelationships"), "AreRivals"), prefix: new HarmonyMethod(typeof(CupPageTests), nameof(AreRivals)));
            var book = Start();
            var cup = Field(book, "Current");
            Check((bool)Call(cup, "Choose", country, December)!, $"couldn't coach {country}");
            undo = Put(book);
            Ask("CupPage", "ShowSquad", country);
            foreach (var wait in Open("Squad")) yield return wait;
            // With both in reach, one is in and the other says why not. In place of the first, the other can be chosen, and the same the other way round.
            var isIn = On("Cup player").Any(r => Texts(r).Contains(Nick(two[0]))) ? 0 : 1;
            Check(Says(Candidate(two[1 - isIn]), $"Rival of {Nick(two[isIn])}"), $"the wrong reason: {string.Join(" | ", Texts(Candidate(two[1 - isIn])))}");
            NativeTests.Press(Parts("Cup change", Starter(two[isIn])).Single());
            for (var i = 0; i < 2; i++, isIn = 1 - isIn)
            {
                foreach (var wait in Drawn()) yield return wait;
                Starter(two[isIn]);
                NativeTests.Press(Parts("Cup choose", Candidate(two[1 - isIn])).Single());
                var squad = (List<string>)Field(cup, "Squad");
                Check(squad.Contains(two[1 - isIn]) && !squad.Contains(two[isIn]), "the wrong rival is in the squad");
            }
        }
        finally
        {
            harmony.UnpatchSelf();
            undo?.Invoke();
        }

        static RectTransform Starter(string id) => On("Cup player").FirstOrDefault(r => Texts(r).Contains(Nick(id))) ?? throw new TestFailed($"{Nick(id)} isn't in the five");
        static RectTransform Candidate(string id) => On("Cup candidate").FirstOrDefault(r => Texts(r).Contains(Nick(id))) ?? throw new TestFailed($"{Nick(id)} isn't among the candidates");
    }

    private static IEnumerable<Wait> Ranking(object book)
    {
        var cup = List(book, "History").Single();
        var (champion, coach) = (Name(Field(cup, "Champion")), (string)Field(cup, "Coach"));
        foreach (var wait in Open("Squad")) yield return wait;
        Same(0, On("Tab Ranking and history").Length, "the old tab");
        foreach (var wait in OpenInternational("Ranking")) yield return wait;
        var first = OnInternational("Cup rank").Single(r => Texts(r).Contains(champion));
        var points = (int)Field(List(cup, "Field").Single(t => Field(t, "Country").Equals(Field(cup, "Champion"))), "Points");
        // The points they started with come on top, at most 60.
        Check(Texts(first).Any(t => int.TryParse(t, out var shown) && shown >= points && shown <= points + 60) && Says(first, "Invited"), $"the champions should be invited with {points} to {points + 60} points: {string.Join(" | ", Texts(first))}");
        Same(2, OnInternational("Cup band").Length, "lines between the places of the next CSWC");
        foreach (var wait in PressTab("History")) yield return wait;
        var past = OnInternational("Cup past").Single();
        var final = List(cup, "Results").Last();
        var second = Name(Field(final, Field(final, "One").Equals(Field(final, "Winner")) ? "Two" : "One"));
        Check(Says(past, "2028") && Says(past, champion) && Says(past, second) && Says(past, Nick(Field(cup, "Mvp"))), $"the past CSWC is wrong: {string.Join(" | ", Texts(past))}");
        Same(coach != "" ? 1 : 0, OnInternational("Cup coached").Length, "events you coached");

        var record = OnInternational("Cup record").Select(r => string.Join(" ", Texts(r))).ToList();
        if (coach != "")
        {
            var mine = List(cup, "Results").Where(m => Field(m, "One").Equals(coach) || Field(m, "Two").Equals(coach)).ToList();
            var won = mine.Count(m => Field(m, "Winner").Equals(coach));
            Check(record.Contains("CSWCs coached 1"), $"the CSWC coached isn't counted: {string.Join(" | ", record)}");
            Check(record.Contains($"Matches won and lost {won} – {mine.Count - won}"), $"the matches are wrong: {string.Join(" | ", record)}");
            Check(record.Contains($"Targets met {((bool)Field(cup, "Met") ? 1 : 0)} of 1"), $"the target is wrong: {string.Join(" | ", record)}");
        }

        NativeTests.Press(past);
        yield return Wait.Until(() => GamePages.Current == PageName, "the past CSWC", 10f);
        foreach (var wait in Drawn()) yield return wait;
        Same(15, On("Cup tie").Length, "knockout matches of the past CSWC");
        Check(Says(Page, "7 to 10 January 2028"), "another CSWC opened");
    }
}
