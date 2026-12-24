using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Panels in the place of parts of the game's pages, the long table, and what the game's titles call our rating.</summary>
internal static class GamePartsTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("game parts: the Statistics page", Mod, StatisticsPage);
        Tests.BuiltIn("game parts: a player's statistics", Mod, PlayerTab);
        Tests.BuiltIn("long table: sorts, searches and turns pages", Mod, LongTables);
        Tests.BuiltIn("ratings: the game's titles say EMTV", Mod, Titles, applies: () => SkipIf(OtherMods.IsLoaded("com.gri.emskin"), "the iamgri mod has a rating of its own"));
    }

    private static bool _filled, _shown, _broken;
    private static int _draws;
    private static PlayerStats _stats;

    private static void FillParts()
    {
        (_shown, _broken) = (false, false);
        if (_filled) return;
        _filled = true;
        foreach (var part in new[] { GamePart.Statistics, GamePart.PlayerStatistics })
        {
            GameParts.Fill(Plugin.Id, part, () => _shown, (filled, panel) =>
            {
                _draws++;
                panel.Note(filled.Player == null ? "Test part" : $"Test part about {filled.Player.Nick}");
                filled.ShowOverview(_stats);
                if (_broken) throw new InvalidOperationException("on purpose");
            });
            // Before any part that Quality fills itself.
            var added = GameParts.All[^1];
            GameParts.All.Remove(added);
            GameParts.All.Insert(0, added);
        }
    }

    private static bool Says(string text) => Active<TMP_Text>().Any(t => t.text == text && IsSeen(t));

    internal static bool IsSeen(Component part)
    {
        for (var at = part.transform; at != null; at = at.parent)
            if (at.GetComponent<CanvasGroup>() is { alpha: < 0.01f }) return false;
        return true;
    }

    private static IEnumerable<Wait> Home()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.3f);
    }

    private static IEnumerable<Wait> StatisticsPage()
    {
        FillParts();
        Set(Mod, "StatisticsPage", false); // Otherwise Quality's page comes instead of the game's own.
        try
        {
            foreach (var wait in Home()) yield return wait;
            _shown = true;
            Check(GamePages.Open("statistic"), "Statistics can't be opened");
            yield return Wait.Until(() => Says("Test part"), "the part on Statistics", 5f);
            yield return Wait.Pause(0.5f); // The game builds the tab that isn't open a little later.
            var page = MainWindows._instance._statistic.Cast<StatisticWindow>();
            Check(!IsSeen(page._teams) && !IsSeen(page._playersStats), "the game's own page still shows");
            Check(page._teams.gameObject.activeSelf || page._playersStats.gameObject.activeSelf, "the game's own page was switched off");

            foreach (var broken in new[] { false, true })
            {
                (_shown, _broken) = (broken, broken);
                GameParts.Refresh();
                yield return Wait.Pause(0.3f);
                Same(broken, Errors.Take().Count > 0, "whether an error was logged");
                Check(!Says("Test part"), $"the part stayed {(broken ? "after an error" : "with isShown false")}");
                foreach (var own in new Component[] { page._teams, page._playersStats })
                    Check(IsSeen(own) && own.GetComponentInParent<CanvasGroup>() is not { interactable: false } and not { blocksRaycasts: false }, $"the game's own {own.name} didn't come back");
            }

            (_shown, _broken) = (true, false);
            GameParts.Refresh();
            yield return Wait.Pause(0.3f);
            Check(Says("Test part"), "the part didn't come back");
            foreach (var wait in Home()) yield return wait;
            var draws = _draws;
            GameParts.Refresh();
            yield return Wait.Pause(0.3f);
            Same(draws, _draws, "times drawn while Home is open");
        }
        finally
        {
            (_shown, _broken) = (false, false);
            GameParts.Refresh();
        }
    }

    private static IEnumerable<Wait> PlayerTab()
    {
        FillParts();
        Set(Mod, "PlayerStatisticsTab", false); // Otherwise Quality's tab comes instead of the game's own.
        var squad = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot();
        var (player, other) = (squad[0], squad[1]);
        PlayerStatsView Tab() => Active<PlayerStatsView>().First(IsSeen);
        OverallStatsView Dial() => Tab()._overallStatsView;
        string Numbers() => string.Join(" | ", new[] { Dial()._dpr, Dial()._adr, Dial()._kast, Dial()._kpr }.Select(t => t.text));
        try
        {
            foreach (var wait in Home()) yield return wait;
            GamePages.OpenPlayerStatistics(player);
            yield return Wait.Until(() => Active<PlayerStatsView>().Length > 0, "the Statistic tab", 5f);
            yield return Wait.Pause(0.5f);
            var own = Numbers();

            // 1000 rounds: 0.90 kills, 0.60 deaths, 80 damage, 70% KAST and a rating of 1.20.
            _stats = PlayerStats.Unpack("40,1000,900,600,100,80000,700,100,90,120,5,1200");
            _shown = true;
            GameParts.Refresh();
            yield return Wait.Until(() => Says($"Test part about {player.Nick}"), "the part on the tab", 5f);
            yield return Wait.Pause(1.5f); // The ring fills up.
            Check(IsSeen(Dial()), "the dial is hidden");
            Check(!IsSeen(Tab()._matchHistoryListView) && !IsSeen(Tab()._tournamentHistoryListView), "the game's lists still show");
            CheckDial(0.6f, 0.9f, "80", "70", 1.2f);
            var full = Dial()._blue.fillAmount;
            Check(full > 0.1f && Dial()._blue.gameObject.activeSelf && !Dial()._red.gameObject.activeSelf, $"the ring isn't blue and filled, but {full:0.00} full");

            // The game fills its tab again by itself.
            Tab().Setup(player.Id);
            CheckDial(0.6f, 0.9f, "80", "70", 1.2f);

            _stats = PlayerStats.Unpack("40,1000,500,1000,100,60000,600,80,120,90,4,600");
            GameParts.Refresh();
            yield return Wait.Pause(1.7f);
            CheckDial(1f, 0.5f, "60", "60", 0.6f);
            Check(Dial()._red.gameObject.activeSelf && !Dial()._blue.gameObject.activeSelf, "the ring isn't red for a low rating");
            Check(Math.Abs(Dial()._red.fillAmount - full / 2f) < 0.02f, $"half the rating fills {Dial()._red.fillAmount:0.00} of the ring, and the whole {full:0.00}");

            GamePages.OpenPlayerStatistics(other);
            yield return Wait.Until(() => Says($"Test part about {other.Nick}"), "the part for another player", 5f);
            GamePages.OpenPlayerStatistics(player);
            yield return Wait.Until(() => Says($"Test part about {player.Nick}"), "the part for the first player again", 5f);

            _shown = false;
            GameParts.Refresh();
            yield return Wait.Pause(0.3f);
            Check(!Says($"Test part about {player.Nick}") && IsSeen(Tab()._matchHistoryListView) && IsSeen(Tab()._tournamentHistoryListView), "the game's own tab didn't come back");
            Same(own, Numbers(), "the numbers in the dial with isShown false");
        }
        finally
        {
            _shown = false;
            GameParts.Refresh();
            GamePages.Open("home");
        }

        void CheckDial(float deaths, float kills, string damage, string kast, float rating)
        {
            var dial = Dial();
            Same(deaths.ToString("F2"), dial._dpr.text, "deaths per round");
            Same(kills.ToString("F2"), dial._kpr.text, "kills per round");
            Check(dial._adr.text.Contains(damage) && dial._kast.text.Contains(kast), $"damage and KAST are {dial._adr.text} and {dial._kast.text}");
            Same(rating.ToString("F2"), dial.ratingValue.ToString("F2"), "the rating in the dial");
        }
    }

    private static IEnumerable<Wait> LongTables()
    {
        // The numbers 0 to 499 in another order. One row has none.
        var rows = Enumerable.Range(0, 500).Select(i => new LongRow(new Cell[] { $"Player {i:000}", i == 123 ? "-" : $"{i * 7 % 500}" }, $"Player {i:000}", Marked: i == 357)).ToList();
        var state = new LongTable { Sorting = new(1, down: true) };
        var draws = 0;
        ModMenu.Open(ModMenu.Window("test", "Long table").Panel(panel =>
        {
            draws++;
            panel.LongTable(state, new Column[] { new("Name"), new("Points", 120f, Right: true) }, rows, count: "500 players", search: true);
        }));
        RectTransform[] Parts(string name) => Active<RectTransform>().Where(r => r.name == name && r.IsChildOf(Overlay.Root)).ToArray();
        RectTransform[] Lines() => Parts("Row").OrderByDescending(r => r.position.y).ToArray();
        string[] Names() => Lines().Select(r => r.GetComponentInChildren<TMP_Text>().text).ToArray();
        void Turn(int to)
        {
            var numbers = Parts("PageNumbers").Single();
            if (numbers.GetComponent<Pagination>() is { } game) { game.SetPage(to - 1); return; }
            while (state.Page < to) numbers.Find("Next").GetComponent<Button>().onClick.Invoke();
        }
        yield return Ready(() => Lines().Length > 0, 0.1f);
        var drawn = draws;
        try
        {
            Same(20, Lines().Length, "rows on a page");
            Same("Player 357", Names()[0], "the highest of all rows");
            Check(Lines()[0].Find("Highlight") != null && Lines()[1].Find("Highlight") == null, "not only the marked row is lit up");

            Turn(25);
            Same((20, "Player 123"), (Lines().Length, Names()[^1]), "rows on the last page, and the one without a number");

            Parts("Sort Points").Single().GetComponent<Button>().onClick.Invoke();
            Same("Player 000", Names()[0], "the lowest of all rows");
            Turn(25);
            Same("Player 123", Names()[^1], "the row without a number, sorted the other way");

            var box = Parts("SearchBox").Single().GetComponentInChildren<TMP_InputField>(true);
            box.text = "player 12";
            Same("Player 120, Player 121, Player 122, Player 123, Player 124, Player 125, Player 126, Player 127, Player 128, Player 129", string.Join(", ", Names().OrderBy(n => n)), "what the search finds");
            Same("Player 123", Names()[^1], "the row without a number in what was found");
            Same(0, Parts("PageNumbers").Length, "page numbers for a single page");
            Check(box != null && box.text == "player 12", "the search box lost its text");
            box!.text = "nobody";
            Same(0, Lines().Length, "rows for a name that isn't there");
            box.text = "";
            Same((20, "Player 000"), (Lines().Length, Names()[0]), "rows without a search");
            Same(drawn, draws, "times the panel was drawn");
        }
        finally { ModMenu.Close(); }
    }

    private static IEnumerable<Wait> Titles()
    {
        DataTournament tournament = null!;
        foreach (var wait in StatsTests.Played(t => tournament = t)) yield return wait;
        var player = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot()[0];
        var before = Array.Empty<string>();
        foreach (var on in new[] { false, true, false })
        {
            var option = $"with the option {(on ? "on" : "off")}";
            Set(Mod, "HltvStyle", on);

            foreach (var wait in Home()) yield return wait;
            GamePages.OpenPlayerStatistics(player);
            yield return Wait.Until(() => Active<PlayerStatsView>().Length > 0, "the Statistic tab", 5f);
            yield return Wait.Pause(0.5f);
            var texts = Active<PlayerStatsView>()[0].GetComponentsInChildren<TMP_Text>(true);
            string Text(string name) => texts.First(t => t.name == name || t.transform.parent.name == name).text;
            Same(on ? "DPR, KPR" : "DRP, KRP", $"{Text("drpName")}, {Text("krpName")}", $"deaths and kills per round {option}");
            Same(on ? "EMTV\nRating" : "Impact\nRating", Text("irName"), $"the name of the rating {option}");
            Same(on ? 2 : 0, texts.Count(t => t.text == "EMTV"), $"titles that say EMTV {option}");
            var player1 = $"{Text("drpName")}, {Text("krpName")}, {Text("irName")}";

            foreach (var wait in Home()) yield return wait;
            GamePages.Open("statistic");
            yield return Wait.Until(() => Active<StatisticWindow>().Length > 0, "Statistics", 5f);
            var page = MainWindows._instance._statistic.Cast<StatisticWindow>();
            page.ShowPlayers();
            yield return Wait.Pause(0.7f);
            var list = TitlesOf(page._playersStats);
            CheckList(list, "Statistics");
            var teams = string.Join(" | ", page._teams.GetComponentsInChildren<StringTableHeader>(true).Select(h => h.GetComponentInChildren<TMP_Text>(true)?.text));

            GamePages.OpenTournament(tournament);
            yield return Wait.Until(() => MainWindows._instance._currentWindow?.TryCast<TournamentWindow>() != null, "the tournament", 5f);
            yield return Wait.Pause(0.5f);
            var window = MainWindows._instance._currentWindow.Cast<TournamentWindow>();
            window.ShowStatistics();
            yield return Wait.Pause(0.5f);
            window._statistics.ShowPlayers();
            yield return Wait.Pause(0.7f);
            var inTournament = TitlesOf(window._statistics._players);
            CheckList(inTournament, "a tournament's statistics");

            var now = new[] { player1, string.Join(" | ", list), string.Join(" | ", inTournament), teams };
            if (before.Length == 0) before = now;
            Same(before[3], now[3], $"the titles of the teams {option}");
            if (!on) Same(string.Join("\n", before), string.Join("\n", now), "the game's own titles with the option off again");

            void CheckList(string[] titles, string where)
            {
                var all = string.Join(" | ", titles);
                Same(on, titles.Contains("EMTV") && titles.Contains("#") && !titles.Contains("IR") && !titles.Contains("# IR"), $"whether {where} says EMTV {option} ({all})");
                Same(!on, titles.Contains("IR") && titles.Contains("# IR"), $"whether {where} says IR {option} ({all})");
                Check(titles.Any(t => t.StartsWith("IR 1")), $"{where} has lost IR 1+ {option} ({all})");
            }
        }
        GamePages.Open("home");

        static string[] TitlesOf(Component list) =>
            list.GetComponentsInChildren<StringTableHeader>(true).Select(h => h.GetComponentInChildren<TMP_Text>(true)?.text ?? "").ToArray();
    }
}
