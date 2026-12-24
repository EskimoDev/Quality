using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Quality's own Statistics page, compared with numbers counted from the game's tournaments.</summary>
internal static class StatisticsPageTests
{
    private const string Mod = "eskimodev.quality";
    private const int MajorsAndTier1 = 0, AllEvents = 1; // In the first dropdown.

    internal static void Register()
    {
        Tests.BuiltIn("statistics page: comes and goes", Mod, ComesAndGoes);
        // The page keeps its choices while a career is open, and these two are about how it starts.
        Tests.BuiltIn("statistics page: players and events", Mod, Players, fresh: true);
        Tests.BuiltIn("statistics page: finds a player from a later page", Mod, Search, fresh: true);
        Tests.BuiltIn("statistics page: a leader opens the list", Mod, Leaders);
        Tests.BuiltIn("statistics page: compares two players", Mod, Compare);
    }

    internal static StatisticWindow Window => MainWindows._instance._statistic.Cast<StatisticWindow>();
    internal static Transform? Page => Window.transform.Find("QualityPart");

    // In the order they were drawn.
    internal static RectTransform[] Parts(string name) => Page is { } page && page != null ? page.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).ToArray() : Array.Empty<RectTransform>();
    // Without a logo, its place in a row is an empty text.
    internal static string[] Texts(Component of) => of.GetComponentsInChildren<TMP_Text>().Select(t => t.text).Where(t => t != "").ToArray();

    /// <summary>The long list, without the table beside it: place, nick, maps, won, K/D, kills per round and more, with the rating at the end.</summary>
    internal static string[][] Rows() => Parts("Row").Where(r => r.parent.name == "Rows").Select(r => Texts(r)).ToArray();

    private static string Two(double value) => value.ToString("0.00", Translations.Culture);
    private static double KillsPerRound(PlayerStats stats) => (double)stats.Kills / stats.Rounds;

    internal static IEnumerable<Wait> Drawn()
    {
        yield return Wait.Pause(0.3f);
        yield return Wait.Until(() => Parts("Dropdown").Length >= 4 && !Statistics.IsReading, "the page with everything read", 30f);
        yield return Wait.Pause(0.3f); // It is drawn again when the reading ends.
    }

    internal static IEnumerable<Wait> OpenPage()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Check(GamePages.Open("statistic"), "Statistics can't be opened");
        yield return Wait.Until(() => Page != null, "Quality's page", 10f);
        foreach (var wait in Drawn()) yield return wait;
        foreach (var wait in Tab("Overview")) yield return wait;
    }

    internal static IEnumerable<Wait> Tab(string name)
    {
        Parts($"Tab {name}").Single().GetComponent<Button>().onClick.Invoke();
        foreach (var wait in Drawn()) yield return wait;
    }

    internal static IEnumerable<Wait> Events(int choice)
    {
        Parts("Dropdown")[0].GetComponent<StyledDropdown>().SelectOption(choice);
        foreach (var wait in Drawn()) yield return wait;
    }

    /// <summary>Everyone with enough maps in the last twelve months, counted by hand, best rating first.</summary>
    /// <param name="withFew">Also those with too few maps.</param>
    private static List<(string Id, string Nick, PlayerStats Stats)> ByHand(int events, bool withFew = false)
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var all = Ratings.InTournaments(today.AddMonths(-12), today, t => events == AllEvents || t.Tier is TournamentType.Major or TournamentType.T1).Where(p => p.Value.Maps > 0).ToList();
        var needed = Math.Clamp(all.Select(p => p.Value.Maps).DefaultIfEmpty(0).Max() / 4, 3, 30);
        return all.Where(p => withFew || p.Value.Maps >= needed).Select(p => (p.Key, DataPlayers.Get(p.Key)?.Nick ?? "", p.Value)).Where(p => p.Item2 != "").OrderByDescending(p => p.Value.Rating).ToList();
    }

    private static IEnumerable<Wait> ComesAndGoes()
    {
        foreach (var wait in OpenPage()) yield return wait;
        Check(!GamePartsTests.IsSeen(Window._teams) && !GamePartsTests.IsSeen(Window._playersStats), "the game's own page still shows");

        Set(Mod, "StatisticsPage", false);
        yield return Wait.Until(() => Page == null, "Quality's page to go after the option was turned off", 3f);
        yield return Wait.Pause(0.2f);
        Check(Page == null, "Quality's page stayed with the option off");
        Check(GamePartsTests.IsSeen(Window._teams) && GamePartsTests.IsSeen(Window._playersStats), "the game's own page didn't come back");
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("statistic");
        yield return PageReady("statistic", 0.5f);
        yield return Wait.Pause(0.3f);
        Check(Page == null, "Quality's page came with the option off");

        Set(Mod, "StatisticsPage", true);
        yield return Wait.Until(() => Page != null, "Quality's page with the option on again", 5f);
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Players()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in Tab("Players")) yield return wait;

        var (big, all) = (ByHand(MajorsAndTier1), ByHand(AllEvents));
        CheckFirst(MajorsAndTier1, big);
        var before = string.Join("\n", Rows().Select(r => string.Join(" ", r)));
        foreach (var wait in Events(AllEvents)) yield return wait;
        CheckFirst(AllEvents, all);
        if (!big.SequenceEqual(all)) Check(before != string.Join("\n", Rows().Select(r => string.Join(" ", r))), "other events show the same rows");
        foreach (var wait in Events(MajorsAndTier1)) yield return wait;
        Same(before, string.Join("\n", Rows().Select(r => string.Join(" ", r))), "the rows with Majors and tier 1 again");
        GamePages.Open("home");
        SkipIf(big.Count == 0, "nobody has enough maps in Majors and tier 1 yet, so only all events were compared");

        static void CheckFirst(int events, List<(string Id, string Nick, PlayerStats Stats)> expected)
        {
            var rows = Rows();
            Same(expected.Count > 0, rows.Length > 0, $"whether choice {events} has rows");
            if (expected.Count == 0) return;
            var best = expected[0];
            // Players with the same rating can be in any order.
            Check(expected.Where(p => Math.Abs(p.Stats.Rating - best.Stats.Rating) < 1e-6).Any(p => p.Nick == rows[0][1]), $"the first player is {rows[0][1]}, not {best.Nick}");
            Same(("1", Two(best.Stats.Rating)), (rows[0][0], rows[0][^1]), "the place and rating in the first row");
        }
    }

    private static IEnumerable<Wait> Search()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in Tab("Players")) yield return wait;
        foreach (var wait in Events(AllEvents)) yield return wait;
        var expected = ByHand(AllEvents);
        var shown = Rows();
        SkipIf(expected.Count <= shown.Length, "everyone is on the first page");

        var last = expected[^1];
        Check(shown.All(r => r[1] != last.Nick), $"{last.Nick} is on the first page");
        var box = Parts("SearchBox").Single().GetComponentInChildren<TMP_InputField>(true);
        box.text = last.Nick;
        yield return Wait.Pause(0.2f);
        var found = Rows().FirstOrDefault(r => r[1] == last.Nick);
        Check(found != null, $"the search doesn't find {last.Nick}");
        Check(int.Parse(found![0]) > shown.Length, $"{last.Nick} got place {found[0]} from the search");
        Check(Rows().All(r => r[1].Contains(last.Nick, StringComparison.CurrentCultureIgnoreCase)), "the search shows other players too");
        Check(box != null && box.text == last.Nick, "typing drew the page again, so the box lost the focus");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Leaders()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in Events(AllEvents)) yield return wait;
        var most = Two(ByHand(AllEvents).Max(p => KillsPerRound(p.Stats)));

        var first = Parts("Tile")[0]; // Kills per round comes first.
        var (nick, number) = (Texts(first)[1], Texts(first)[2]);
        Same(most, number, "the most kills per round");
        first.GetComponent<Button>().onClick.Invoke();
        foreach (var wait in Drawn()) yield return wait;

        const int kills = 5;
        var rows = Rows();
        Check(rows.Length > 0, "a click on a leader doesn't open the list");
        Same((nick, most), (rows[0][1], rows[0][kills]), "the first row after a click on the leader");
        var column = rows.Select(r => double.Parse(r[kills], Translations.Culture)).ToList();
        Check(column.Zip(column.Skip(1), (a, b) => a >= b).All(ok => ok), $"the list isn't sorted by kills per round: {string.Join(", ", column)}");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Compare()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in Events(AllEvents)) yield return wait;
        foreach (var wait in Tab("Compare")) yield return wait;

        // The best and the worst whose nick can't be mixed up with another.
        var everyone = ByHand(AllEvents, withFew: true);
        var clear = ByHand(AllEvents).Where(p => p.Nick.Length >= 4 && everyone.Count(o => o.Nick.Contains(p.Nick, StringComparison.CurrentCultureIgnoreCase)) == 1).ToList();
        SkipIf(clear.Count < 2, "there are no two players with nicks of their own");
        var pair = new[] { clear[0], clear[^1] };
        for (var side = 0; side < 2; side++)
        {
            var nick = pair[side].Nick;
            var box = Parts("SearchBox")[side].GetComponentInChildren<TMP_InputField>(true);
            box.text = nick;
            yield return Wait.Pause(0.2f);
            Check(box != null && box.text == nick, "typing drew the page again, so the box lost the focus");
            var found = Parts("TableRow");
            Check(found.Length is > 0 and <= 5, $"the search lists {found.Length} names");
            var row = found.FirstOrDefault(r => Texts(r).Contains(nick)) ?? throw new TestFailed($"the search doesn't list {nick}");
            row.GetComponent<Button>().onClick.Invoke();
            foreach (var wait in Drawn()) yield return wait;
            Same(0, Parts("TableRow").Length, "names left after a click on one");
        }

        Same($"{pair[0].Nick}, {pair[1].Nick}", string.Join(", ", Parts("Person").Select(p => Texts(p)[0])), "the two players");
        // What it is, then left and right. The rating comes first, and then kills and deaths per round.
        var lines = Parts("Versus").Select(l => Texts(l)).ToArray();
        CheckLine(0, s => s.Rating);
        CheckLine(1, KillsPerRound);
        CheckLine(2, s => (double)s.Deaths / s.Rounds);
        GamePages.Open("home");

        void CheckLine(int at, Func<PlayerStats, double> number) =>
            Same((Two(number(pair[0].Stats)), Two(number(pair[1].Stats))), (lines[at][1], lines[at][2]), $"both numbers in line {at + 1}");
    }
}
