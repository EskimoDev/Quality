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
        { ("Overview", "Cup Overview"), ("Road to the Cup", "Cup Road"), ("Squad", "Cup Squad"), ("Match day", "Cup MatchDay"), ("Ranking and history", "Cup Ranking") };
    private static Action? _undo; // Of the command.

    internal static void Register()
    {
        TestCommands.Register("cswcstage", "cswcstage december|quarters|finished|later|real: fills the World Cup page with a Cup played for pictures. Don't save.", StageCommand);
        TestCommands.Register("cswcpage", "cswcpage overview|road|squad [country]|ranking|match: opens a tab of the World Cup page, or its latest match.", PageCommand);
        Add("the way in and before the draw", WayIn);
        Add("International menu, arrows and past winners", InternationalMenu);
        Add("International is in the menu after the tutorial", AfterTutorial);
        Add("International reads the players once for each event", ReadOnce);
        Add("overview of a finished Cup", () => Staged("finished", Finished));
        Add("overview while it is on", () => Staged("quarters", Playing));
        Add("road to the Cup", () => Staged("december", Road));
        Add("squad and why others are out", () => Staged("december", Squad));
        Add("locked squad", () => Staged("quarters", LockedSquad));
        Add("choosing between rivals", Standoff);
        Add("ranking and history", () => Staged("later", Ranking));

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
    private static Button? WayInButton => Active<Button>().FirstOrDefault(b => Caption(b).Equals("World Cup", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<Wait> Drawn()
    {
        var page = ModPages.All.Single(p => p.Name == PageName);
        page.Refresh();
        yield return Wait.Pause(0f);
        yield return Wait.Until(() => ModPages.IsShown && GamePages.Current == PageName && !page.Stale && On("Tabs").Length == 1, "the World Cup page", 20f);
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

    // The made-up clock

    internal static void SwitchOn()
    {
        PlusAnswer.Yes();
        Set(PlusTests.Mod, "QualityPlus", true);
        Set(PlusTests.Mod, "QPWorldCup", true);
        Check(Ask("WorldCup", "get_Book") != null, "the World Cup is still off");
    }

    /// <summary>A Cup as far as a date, with the offered job taken.</summary>
    private static object Played(string stage)
    {
        var book = Start();
        Check((bool)Call(Field(book, "Current"), "Answer", true, December)!, "there was no job offer to accept");
        if (stage == "december") return book;
        Advance(book, January);
        for (var day = 2; day <= (stage == "quarters" ? 6 : 8); day++) Advance(book, January.AddDays(day - 1), true);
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
        Check(stage is "december" or "quarters" or "finished" or "later" or "real", "use december, quarters, finished, later or real");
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
        var tab = name switch
        {
            "overview" or "match" => "Overview", "road" => "Road to the Cup", "squad" => "Squad", "ranking" => "Ranking and history",
            _ => throw new TestFailed("use overview, road, squad, ranking or match")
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
        Check(!entry.gameObject.activeSelf, "International shown with the World Cup off");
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
            var winner = CupScreens.Named("International winner").Single();
            var old = Rows(CupScreens.Book, "History")[0]!;
            Check(Says(winner, "2028") && Says(winner, Name(Field(old, "Champion"))), "wrong winner");
            Same(1, CupScreens.Named("International Masters").Length, "Masters on the page");
            NativeTests.Press(winner);
            yield return Wait.Until(() => GamePages.Current == PageName && Says(Page, "2–8 January 2028"), "the previous World Cup", 10f);
            yield return Wait.Pause(0.6f);
            windows.GoBack();
            yield return NationalMatchDayTests.InternationalReady();
            yield return Wait.Pause(0.6f);
            Highlight();
            windows.GoBack();
            yield return PageReady("home", 0.6f);
            Same("home", GamePages.Current, "Back from International");
            windows.GoForward();
            yield return NationalMatchDayTests.InternationalReady();
            yield return Wait.Pause(0.6f);
            Highlight();
            foreach (var (caption, part) in new[] { ("Open squad", "Cup Squad"), ("Open full ranking", "Cup Ranking"), ("Match day", "Cup MatchDay") })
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
            var bar = menu._bgForBtns.rectTransform;
            Check(entry.gameObject.activeInHierarchy && !entry.interactable && bar.gameObject.activeInHierarchy &&
                (bar.position - entry.transform.position).sqrMagnitude < 0.01f, "International is not selected");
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
        Check(Ask("WorldCup", "get_Book") != null, "the World Cup didn't start after the tutorial");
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
        }
        finally
        {
            harmony.UnpatchSelf();
            CupScreens.Restore();
        }
    }

    private static IEnumerable<Wait> WayIn()
    {
        Set(PlusTests.Mod, "QPWorldCup", false);
        GamePages.Open("tournaments");
        yield return PageReady("tournaments", 0.5f);
        yield return Wait.Pause(1f);
        var next = (int)Ask("CupBook", "Next", new DateTime(GlobalValues.CurrentDate.Ticks).Date)!;
        foreach (var wait in NationalMatchDayTests.TurnTo(new DateTime(next, 1, 1))) yield return wait;
        Same(0, CupScreens.Named("Cup tournament").Length, "rows while the World Cup is off");
        SwitchOn();
        yield return Wait.Until(() => CupScreens.Named("Cup tournament").Length == 1, "the World Cup among the tournaments", 10f);
        Check(WayInButton == null, "the old button is still at the top of Tournaments");
        CupScreens.Named("Cup tournament").Single().GetComponentsInChildren<Button>().First().onClick.Invoke();
        yield return NationalMatchDayTests.InternationalReady();
        yield return Wait.Pause(0.6f);
        Same(0, CupScreens.Named("International Masters").Length, "Masters while switched off");
        Same(0, CupScreens.Named("Cup accept").Length, "a job before offers arrive");
        NativeTests.Press(CupScreens.Named("International WorldCup").Single());
        yield return Wait.Until(() => GamePages.Current == PageName, "the World Cup page to open", 5f);
        foreach (var wait in Open("Overview")) yield return wait;

        Check(Says(Page, $"2–8 January {next}"), "the dates of the next World Cup are missing");
        Check(Says(Page, "Squads lock and the groups are drawn"), "what is coming is missing");
        Same(16, On("Cup entrant").Length, "countries that would be in");
        Same(0, On("Cup game").Length + On("Cup tie").Length, "matches before the draw");

        Set(PlusTests.Mod, "QPWorldCup", false);
        foreach (var _ in Enumerable.Range(0, 3)) yield return Wait.Pause(0f);
        yield return Wait.Until(() => Says(Page, "There is no World Cup in this career now"), "the note on the page", 5f);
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
        Check(Active<RectTransform>().Any(r => r.name == "Cup whole"), "it doesn't say that the figures are for the whole World Cup");
        CheckFigures(List(cup, "Players").Where(p => Field(p, "Country").Equals(Field(final, "One")) || Field(p, "Country").Equals(Field(final, "Two"))), "figures over the whole World Cup");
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
        Same(16, rows.Length, "countries that get in");
        for (var i = 0; i < 16; i++)
            Check(Texts(rows[i]).Contains($"{i + 1}") && Says(rows[i], Name(Field(entrants[i], "Country"))), $"seed {i + 1} is wrong: {string.Join(" | ", Texts(rows[i]))}");
        Same(all.Count(t => Playable(t) >= 5) - 16, On("Cup out").Length, "countries that can field five but aren't among the 16");
        Listed("Cup one short", 4, 4);
        Listed("Cup short", 1, 3);
        Check(Says(On("Cup seeding").Single(), "strength also decides the seeds"), "how the first seeds are earned is missing");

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
        Check(Says(Page, "Provisional until 2 January 2028"), "it doesn't say that the squad can change");
        Same(On("Cup miss").Length, On("Cup why").Length, "reasons for those left out");

        // The best one gets injured, so somebody else takes the place.
        var best = List(team, "Players").First(p => Is(p, "Selected"));
        DataPlayers.Get((string)Field(best, "Id")).PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        CountAgain();
        foreach (var wait in Drawn()) yield return wait;
        Same(5, On("Cup player").Length, "players after the injury");
        Check(!On("Cup player").Any(r => Says(r, Nick(Field(best, "Id")))), "the injured player is still in the five");
        var miss = On("Cup miss").FirstOrDefault(r => Texts(r).Contains(Nick(Field(best, "Id")))) ?? throw new TestFailed("the injured player isn't among those left out");
        Check(Says(miss, "Injured or ill"), $"the wrong reason: {string.Join(" | ", Texts(miss))}");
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
        var team = List(Field(book, "Current"), "Field")[0];
        // Nothing that happens now changes it.
        DataPlayers.Get((string)Field(List(team, "Players").First(p => Is(p, "Selected")), "Id")).PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        CountAgain();
        Ask("CupPage", "ShowSquad", (string)Field(team, "Country"));
        foreach (var wait in Open("Squad")) yield return wait;
        CheckFive(team);
        Check(Says(Page, "Locked for the 2028 World Cup"), "it doesn't say that the squad is locked");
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
            // With both in reach, one is in and the other says why not. Each click turns it round.
            var isIn = On("Cup player").Any(r => Texts(r).Contains(Nick(two[0]))) ? 0 : 1;
            for (var i = 0; i < 2; i++, isIn = 1 - isIn)
            {
                OneOfThem(two[isIn], two[1 - isIn]);
                NativeTests.Press(On("Cup swap").Single());
                Same(two[1 - isIn], (string)Field(cup, "Keep"), "who stays");
                foreach (var wait in Drawn()) yield return wait;
            }
            OneOfThem(two[isIn], two[1 - isIn]);
        }
        finally
        {
            harmony.UnpatchSelf();
            undo?.Invoke();
        }

        void OneOfThem(string plays, string waits)
        {
            Check(On("Cup player").Any(r => Texts(r).Contains(Nick(plays))), $"{Nick(plays)} isn't in the five");
            var row = On("Cup miss").FirstOrDefault(r => Texts(r).Contains(Nick(waits))) ?? throw new TestFailed($"{Nick(waits)} isn't among those left out");
            Check(Says(row, $"Won't play with {Nick(plays)}"), $"the wrong reason: {string.Join(" | ", Texts(row))}");
        }
    }

    private static IEnumerable<Wait> Ranking(object book)
    {
        var cup = List(book, "History").Single();
        var (champion, coach) = (Name(Field(cup, "Champion")), (string)Field(cup, "Coach"));
        foreach (var wait in Open("Ranking and history")) yield return wait;
        var first = On("Cup rank")[0];
        var points = Field(List(cup, "Field").Single(t => Field(t, "Country").Equals(Field(cup, "Champion"))), "Points");
        Check(Says(first, champion) && Texts(first).Contains($"{points}") && Says(first, "Winners"), $"the champions aren't first with {points} points: {string.Join(" | ", Texts(first))}");
        var past = On("Cup past").Single();
        Check(Says(past, "2028") && Says(past, champion) && Says(past, Nick(Field(cup, "Mvp"))), $"the past World Cup is wrong: {string.Join(" | ", Texts(past))}");

        var record = On("Cup record").Select(r => string.Join(" ", Texts(r))).ToList();
        if (coach != "")
        {
            var mine = List(cup, "Results").Where(m => Field(m, "One").Equals(coach) || Field(m, "Two").Equals(coach)).ToList();
            var won = mine.Count(m => Field(m, "Winner").Equals(coach));
            Check(record.Contains("World Cups coached 1"), $"the World Cup coached isn't counted: {string.Join(" | ", record)}");
            Check(record.Contains($"Matches won and lost {won} – {mine.Count - won}"), $"the matches are wrong: {string.Join(" | ", record)}");
            Check(record.Contains($"Targets met {((bool)Field(cup, "Met") ? 1 : 0)} of 1"), $"the target is wrong: {string.Join(" | ", record)}");
        }

        Click(past);
        foreach (var wait in Drawn()) yield return wait;
        Same(7, On("Cup tie").Length, "knockout matches of the past World Cup");
        Check(Says(Page, "2–8 January 2028"), "another World Cup opened");
    }
}
