using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using Page = QualityLib.TestTools.StatisticsPageTests;
using PlayerTab = QualityLib.TestTools.PlayerStatisticsTabTests;

namespace QualityLib.TestTools;

/// <summary>What keeps the Statistics page and a player's Statistic tab quick: nothing is made again without a reason, and nothing hidden is worked out.</summary>
internal static class StatisticsSpeedTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("statistics speed: the game's hidden history on a player's page", Mod, HiddenHistory);
        Tests.BuiltIn("statistics speed: a player's tab is only drawn again after a change", Mod, KeepsTheTab, fresh: true);
        Tests.BuiltIn("statistics speed: the game's lists come back on the open page", Mod, () => HiddenLists(whileOpen: true), fresh: true);
        Tests.BuiltIn("statistics speed: the game's lists come back when the page opens", Mod, () => HiddenLists(whileOpen: false), fresh: true);
        Tests.BuiltIn("statistics speed: a click on a row leaves the list alone", Mod, KeepsTheList, fresh: true);
        Tests.BuiltIn("statistics speed: the rest of a long table follows", Mod, RestOfTheRows);
    }

    /// <summary>Everything that is drawn goes when it is drawn again, so this one is still there only if it wasn't.</summary>
    private static Transform Drawn() => PlayerTab.Tab!.GetChild(0);

    private static string DialNow() => $"{PlayerTab.Dial._kpr.text} {PlayerTab.Dial._dpr.text} {PlayerTab.Dial.ratingValue:F2}";

    /// <summary>The game's own list of tournaments, which it fills by opening every year of the player's career.</summary>
    private static IEnumerable<Wait> HiddenHistory()
    {
        DataTournament tournament = null!;
        foreach (var wait in StatsTests.Played(t => tournament = t, toTheEnd: true)) yield return wait;
        var id = "";
        foreach (var one in tournament.PlayersStats) if (id == "" && one.Value?.Stats is { MapPlayed: > 0 }) id = one.Key;
        var player = DataPlayers.Get(id);
        foreach (var wait in OpenRead(player)) yield return wait;
        Same(id, CoveredHistory.Missing, "the player whose hidden lists were left out");

        Set(Mod, "PlayerStatisticsTab", false);
        yield return Wait.Until(() => CoveredHistory.Missing == null, "the game's own lists with the option off", 10f);
        yield return Wait.Pause(0.2f);
        var tab = MainWindows._instance._player.Cast<global::Player>()._statistic.GetComponent<PlayerStatsView>();
        var history = PlayerStatsDatabase.Get(id).TournamentHistory.Cast<Il2CppSystem.Collections.Generic.List<string>>().Snapshot();
        var first = tab.GetComponentsInChildren<TournamentHistoryRowView>().OrderByDescending(r => r.transform.position.y).First();
        Check(first._tournament != null && history.Contains(first._tournament.Id), "the first row of the game's tournaments isn't one of the player's");
        Check(tab.GetComponentsInChildren<MatchHistoryRowView>().Any(r => r._match != null), "the game's list of matches is empty");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> KeepsTheTab()
    {
        var (player, other) = (default(DataPlayer)!, default(DataPlayer)!);
        foreach (var wait in PlayerTab.TwoPlayed((a, b) => (player, other) = (a, b))) yield return wait;
        foreach (var wait in OpenRead(player)) yield return wait;

        var all = DialNow();
        for (var choice = 2; choice <= 4 && DialNow() == all; choice++) // Something else than the whole career in the dial, if there is any.
        {
            var old = Drawn();
            foreach (var wait in PlayerTab.Events(choice)) yield return wait;
            Check(old == null, "the tab wasn't drawn again after another choice");
        }

        var (kept, dial) = (Drawn(), DialNow());
        foreach (var wait in PlayerTab.Open(player)) yield return wait;
        Check(kept != null, "the tab was drawn again for the same player");
        Same(dial, DialNow(), "the numbers in the dial after the page was opened again");
        Check(GamePartsTests.IsSeen(PlayerTab.Tab!) && !GamePartsTests.IsSeen(PlayerTab.GameTab._matchHistoryListView), "the game's own tab shows after the page was opened again");

        Click(w => w._attributesButton);
        yield return Wait.Until(() => PlayerTab.Window._currentWindow != PlayerTab.Window._statistic, "Attributes", 5f);
        yield return Wait.Pause(0.3f);
        Click(w => w._statisticButton);
        yield return Wait.Until(() => PlayerTab.Window._currentWindow == PlayerTab.Window._statistic, "the Statistic tab", 5f);
        yield return Wait.Pause(1.5f); // The ring fills up.
        Check(kept != null, "the tab was drawn again after a look at Attributes");
        Same(dial, DialNow(), "the numbers in the dial after a look at Attributes");

        foreach (var wait in PlayerTab.Open(other)) yield return wait;
        Check(kept == null, "another player has the same tab");
        foreach (var wait in OpenRead(player)) yield return wait;

        kept = Drawn();
        // Reported like a match the game has just finished. The day stays the same.
        var match = PlayerStatsDatabase.Get(player.Id).OverAll._matchHistory.Snapshot().Select(id => MatchStorage.Get(id)).First(m => m is { IsMatchOver: true });
        GameEvents.Finished(match);
        foreach (var wait in PlayerTab.Open(player)) yield return wait;
        Check(kept == null, "the tab wasn't drawn again after a match");
        foreach (var wait in OpenRead(player)) yield return wait;

        kept = Drawn();
        var day = GlobalValues.CurrentDate.Date.Ticks;
        Situation.Clear();
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        SkipIf(GlobalValues.CurrentDate.Date.Ticks == day, "the club plays today in this career, so the day didn't end. Everything before that passed");
        foreach (var wait in PlayerTab.Open(player)) yield return wait;
        Check(kept == null, "the tab wasn't drawn again after a day");
        GamePages.Open("home");

        static void Click(Func<Player, PlayerButtonTopmenu> which) => which(PlayerTab.Window).GetComponentInChildren<Button>(true).onClick.Invoke();
    }

    /// <summary>Opens the tab, and once more when everything is read. What was drawn while something was being read isn't kept.</summary>
    private static IEnumerable<Wait> OpenRead(DataPlayer player)
    {
        foreach (var wait in PlayerTab.Open(player)) yield return wait;
        yield return Wait.Until(() => !ModPages.IsReading, "everything to be read", 60f);
        foreach (var wait in PlayerTab.Open(player)) yield return wait;
    }

    private static IEnumerable<Wait> HiddenLists(bool whileOpen)
    {
        foreach (var wait in Page.OpenPage()) yield return wait;
        var (teams, players) = (Page.Window._teams, Page.Window._playersStats);
        yield return Wait.Pause(1f); // The game builds the tab that isn't open a little later.
        Same((0, 0), Filled(), "teams and players in the game's hidden lists");

        if (!whileOpen)
        {
            GamePages.Open("home");
            yield return PageReady("home", 0.5f);
        }
        Set(Mod, "StatisticsPage", false);
        yield return Wait.Pause(0.2f);
        if (!whileOpen) GamePages.Open("statistic");
        yield return Wait.Until(() => Filled() is (> 0, > 0), "the game's own lists with the option off", 20f);
        yield return Wait.Until(() => players._visible.Count > 0 && players._selectedPlayer != null, "the game's players on screen, with one chosen", 20f); // It fills them on another thread first.
        yield return Wait.Pause(0.5f);
        Check(Page.Page == null, "Quality's page is there with the option off");
        Check(teams._rows[0]._name.text != "" && teams._rows[0].Team != null, "the first row of the game's teams is empty");
        Check(players._visible.Count > 0 && players._selectedPlayer != null, "the game's players aren't on screen, or none is chosen");

        // As if Quality's page had never been there.
        var filled = Filled();
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("statistic");
        yield return PageReady("statistic", 0.5f);
        yield return Wait.Pause(1f);
        Same(filled, Filled(), "teams and players when the page opens once more");
        GamePages.Open("home");

        (int Teams, int Players) Filled() => (teams._all?.Count ?? 0, players._all?.Count ?? 0);
    }

    private static IEnumerable<Wait> KeepsTheList()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        foreach (var wait in Page.OpenPage()) yield return wait;
        foreach (var wait in Page.Events(1)) yield return wait; // All of them.
        foreach (var tab in new[] { "Players", "Teams" })
        {
            foreach (var wait in Page.Tab(tab)) yield return wait;
            var rows = Page.Parts("Row").Where(r => r.parent.name == "Rows").ToArray();
            SkipIf(rows.Length < 2, $"there are no two rows in {tab}");
            Check(IsLit(rows[0]) && !IsLit(rows[1]), $"not only the first row in {tab} is lit up at first");

            rows[1].GetComponent<Button>().onClick.Invoke();
            yield return Wait.Pause(0.3f);
            Check(rows.All(r => r != null), $"the list of {tab} was drawn again after a click on a row");
            Check(!IsLit(rows[0]) && IsLit(rows[1]), $"the light in {tab} didn't move to the row that was clicked");
            var name = Page.Texts(rows[1])[1];
            Same(name, Page.Texts(Page.Parts("Person").Single())[0], $"who is beside the list of {tab}");
        }
        GamePages.Open("home");

        static bool IsLit(Transform row) => row.Find("Highlight") != null;
    }

    private static IEnumerable<Wait> RestOfTheRows()
    {
        const int count = 40;
        ModMenu.Open(ModMenu.Window("test", "Many rows").Panel(panel =>
        {
            panel.Table(new("Name"), new("Number", 120f, Right: true));
            panel.Rows(count, (rows, at) => rows.Row(new Cell[] { $"Row {at:00}", $"{at}" }));
            panel.Note("Below all of them");
        }));
        RectTransform[] Rows() => Active<RectTransform>().Where(r => r.name == "Row" && r.IsChildOf(Overlay.Root)).OrderByDescending(r => r.position.y).ToArray();
        try
        {
            yield return Wait.Until(() => Rows().Length == count, "all rows", 5f);
            yield return Wait.Pause(0.2f);
            var rows = Rows();
            Same(string.Join(", ", Enumerable.Range(0, count).Select(i => $"Row {i:00}")), string.Join(", ", rows.Select(r => r.GetComponentInChildren<TMP_Text>().text)), "the rows from top to bottom");
            for (var i = 1; i < count; i++) Same(40, Mathf.RoundToInt(rows[i - 1].anchoredPosition.y - rows[i].anchoredPosition.y), $"the way from row {i - 1} to the next");
            var below = Active<TMP_Text>().Single(t => t.text == "Below all of them");
            Check(below.transform.position.y < rows[^1].position.y, "what comes after the table is above its last row");
        }
        finally { ModMenu.Close(); }
    }
}
