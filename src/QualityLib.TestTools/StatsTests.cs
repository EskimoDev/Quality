using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Ratings, team statistics and the panels on Home. They need matches to look at, so the first one skips a few days.</summary>
internal static class StatsTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("ratings: they add up", Mod, AddUp, applies: () => SkipIf(OtherMods.Setting("com.gri.emskin", "GameplayChanges") == "true", "the Realism Pack's invitations hold up the day"));
        Tests.BuiltIn("ratings: the game's pages show them", Mod, PagesShowThem, applies: RatingApplies);
        Tests.BuiltIn("ratings: the game's own averages stay", Mod, OwnAveragesStay, applies: RatingApplies);
        Tests.Register("ranking: history and preview", Mod, () => { RankingIsRight(); return Enumerable.Empty<Wait>(); });
        Tests.BuiltIn("home: panels come and go", Mod, PanelsComeAndGo, applies: HomeApplies);
        Tests.BuiltIn("home: a mod's own panel", Mod, OwnPanel, applies: HomeApplies);
        Tests.BuiltIn("pages: a mod's own page", "eskimodev.quality", OwnPage);
    }

    private static void RatingApplies() => SkipIf(OtherMods.IsLoaded("com.gri.emskin"), "the iamgri mod has a rating of its own");

    internal static void HomeApplies() => SkipIf(OtherMods.IsLoaded("com.gri.emskin"), "the iamgri mod has a Home page of its own");

    private static DateTime Today => new(GlobalValues.CurrentDate.Ticks);

    /// <summary>A tournament that has been played for a few days, and its results.</summary>
    internal static IEnumerable<Wait> Played(Action<DataTournament> use, bool toTheEnd = false)
    {
        for (var i = 0; i < 14 && Find() == null; i++)
        {
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        }
        use(Find() ?? throw new TestFailed("no tournament has players with three maps"));

        DataTournament? Find() => Ratings.Tournaments(Today.AddDays(-30), Today).FirstOrDefault(t => (!toTheEnd || t.State == TournamentState.Finished) && Most(t).Total is { MapPlayed: >= 3 });
    }

    private static (string Id, GameStats? Total) Most(DataTournament tournament)
    {
        (string Id, GameStats? Total) most = ("", null);
        foreach (var player in tournament.PlayersStats)
            if (player.Value?.Stats is { } total && total.MapPlayed > (most.Total?.MapPlayed ?? 0)) most = (player.Key, total);
        return most;
    }

    /// <summary>Works a player's numbers out again from every map, and compares them with the total the game kept.</summary>
    private static IEnumerable<Wait> AddUp()
    {
        DataTournament tournament = null!;
        foreach (var wait in Played(t => tournament = t)) yield return wait;
        var (id, total) = Most(tournament);
        var sum = default(PlayerStats);
        foreach (var match in tournament.MatchIdList)
        {
            // The game leaves qualifiers out of the total.
            if (MatchStorage.Get(match) is not { } played || played.Type == TypeMatch.QUALIFICATION) continue;
            foreach (var map in played.MapStats.Snapshot())
                if (map._playerStats.TryGetValue(id, out var record)) sum += PlayerStats.Of(record);
        }
        var kept = PlayerStats.Of(total!, id);
        Same(Counted(sum), Counted(kept), "the numbers of a player");
        Check(Math.Abs(sum.Rating - kept.Rating) < 0.0001, $"the rating is {kept.Rating} from the total, but {sum.Rating} from the maps");

        var everyone = Ratings.InTournaments(Today.AddDays(-30), Today).Values.Where(p => p.Rounds > 0).ToList();
        var average = everyone.Sum(p => p.Rating * p.Rounds) / everyone.Sum(p => p.Rounds);
        Check(average is > 0.97 and < 1.03, $"the average rating is {average:0.000}, not 1.00");

        static string Counted(PlayerStats s) => $"{s.Maps} maps, {s.Rounds} rounds, {s.Kills}/{s.Deaths}/{s.Assists}, {s.Damage} damage, {s.KastRounds} KAST, {s.OpeningKills}/{s.OpeningDeaths} opening, {s.MultiKillRounds} multi, {s.ClutchesWon} of {s.ClutchesPlayed} clutches, {s.SniperKills} with the AWP";
    }

    private static IEnumerable<Wait> PagesShowThem()
    {
        DataTournament tournament = null!;
        foreach (var wait in Played(t => tournament = t, toTheEnd: true)) yield return wait;
        var player = DataPlayers.Get(Most(tournament).Id);
        // The game's pages write numbers the way the player's language does.
        string Rating(GameStats total) => ((float)PlayerStats.Of(total, player.Id).Rating).ToString("F2");
        string Own(GameStats total) => total.CurrentImpactRating.Value.ToString("F2");
        var part = tournament.PlayersStats[player.Id].Stats;
        var career = PlayerStatsDatabase.Get(player.Id).OverAll;

        foreach (var on in new[] { true, false })
        {
            Tests.Set(Mod, "HltvStyle", on);
            GamePages.Open("home");
            yield return PageReady("home", 0.3f);
            GamePages.OpenPlayer(player);
            yield return Ready(() => Active<HomeWindow_rd2>().Length == 0 && Active<UnityEngine.UI.Button>().Any(b => b.name == "Statistic" && b.IsInteractable()), 0.5f);
            Click("Statistic");
            yield return Wait.Until(() => Active<TournamentHistoryRowView>().Any(r => r._tournament?.Id == tournament.Id), "the player's tournaments", 5f);
            Same(on ? Rating(career) : Own(career), Active<OverallStatsView>()[0].ratingValue.ToString("F2"), $"the rating on a player's page with the option {(on ? "on" : "off")}");
            Same(on ? Rating(part) : Own(part), Active<TournamentHistoryRowView>().First(r => r._tournament?.Id == tournament.Id)._impactRating.text, "the rating for a tournament on a player's page");
        }
        GamePages.Open("home");
    }

    /// <summary>The game keeps averages that change morale and prices. With our rating on, they must come out just as without it.</summary>
    private static IEnumerable<Wait> OwnAveragesStay()
    {
        var ours = Ratings.OnGamePages;
        DataTournament tournament = null!;
        foreach (var wait in Played(t => tournament = t)) yield return wait;
        var match = tournament.MatchIdList._slots.Select(s => s.value).Where(id => id != null).Select(id => MatchStorage.Get(id)).First(m => m is { IsMatchOver: true } && m.MapStats.Count > 0);
        var record = match.MapStats[0]._playerStats._entries.First(e => e.value != null).value;
        var results = new List<(float Shown, float Kept)>();
        foreach (var on in new[] { false, true })
        {
            Ratings.OnGamePages = on;
            var total = new GameStats();
            total.AddMapRecord(record);
            results.Add((record.GetImpactRating(), total.CurrentImpactRating.Value));
        }
        Ratings.OnGamePages = ours;
        Same(results[0].Kept, results[1].Kept, "the average the game keeps");
        Same(results[0].Shown, results[0].Kept, "the game's own rating of one map");
        Same((float)PlayerStats.Of(record).Rating, results[1].Shown, "the rating shown for one map");
    }

    /// <summary>Compares places with the game's ranking of today, and previews with what the game gives for a finished match.</summary>
    private static void RankingIsRight()
    {
        var table = new List<DataTeam>();
        foreach (var team in DataTeams.ERSTable()) table.Add(team);
        foreach (var at in new[] { 0, 2, 19, 60 })
        {
            var now = Rankings.History(table[at])[^1];
            Same((table[at].ERS, table.FindIndex(t => t.ERS == table[at].ERS) + 1), (now.Points, now.Place), $"points and place of {table[at].Name} now");
        }

        var tournament = Invitations.Scheduled.First(t => t.Tier == TournamentType.T2);
        foreach (var (a, b) in new[] { (0, 1), (2, 40), (40, 2), (100, 101) })
        {
            var (ours, theirs) = (table[a], table[b]);
            var match = new DataMatch { Team1Id = ours.Id, Team2Id = theirs.Id, TournamentId = tournament.Id, SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, Date = GlobalValues.CurrentDate };
            var preview = Rankings.Preview(match, ours) ?? throw new TestFailed("there is no preview");
            foreach (var won in new[] { true, false })
            {
                (match.Team1Score, match.Team2Score) = won ? (2, 0) : (0, 2);
                var game = MatchesEngine.Instance.GetERSChange(match, false);
                Same(won ? game : -game, (won ? preview.Win : preview.Loss).Change, $"points for {ours.Name} after {(won ? "beating" : "losing to")} {theirs.Name}");
            }
            Check(preview.Win.Place <= a + 1 && preview.Loss.Place >= a + 1, $"a win moves {ours.Name} from place {a + 1} to {preview.Win.Place} and a loss to {preview.Loss.Place}");
        }
    }

    private static IEnumerable<string> Panels() => Active<UnityEngine.RectTransform>().Where(r => r.name == "QualityPanel").Select(r => r.GetChild(1).GetComponent<TMP_Text>().text);

    private static IEnumerable<Wait> PanelsComeAndGo()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.3f);
        var all = new[] { "Season", "Squad Ratings", "Maps", "Top Players", "Your Ranking" };
        Same(string.Join(", ", all.OrderBy(n => n)), string.Join(", ", Panels().OrderBy(n => n)), "the panels on Home");
        var list = Active<HomeWindow_rd2>()[0].ranksScrollRect.GetComponent<UnityEngine.RectTransform>();
        var below = list.rect.height;
        Tests.Set(Mod, "TopPlayers", false);
        Check(!Panels().Contains("Top Players") && Panels().Count() == all.Length - 1, "one panel was turned off, but the page has " + string.Join(", ", Panels()));
        Tests.Set(Mod, "Home:Enabled", false);
        Same(0, Panels().Count(), "panels with all of them off");
        Check(list.rect.height > below + 100f, "the game's ranking didn't get its place back");
        Tests.Set(Mod, "Home:Enabled", true);
        Same(below, list.rect.height, "the height of the ranking with the panels back");
    }

    private static bool _own, _broken;

    private static ModPage? _board;
    private static bool _showBoard;

    // The example from the docs.
    private static IEnumerable<Wait> OwnPage()
    {
        _board ??= ModPages.Add(Plugin.Id, "scouting-board", page => page.Player == null ? "Scouting board" : page.Player.Nick, (page, panel) =>
        {
            if (page.Player is { } player) panel.Numbers((Cell.Rating(Seasons.Of(player.Id, Seasons.ThisYear)?.All.Rating ?? 0), "rating this year"));
            else panel.Note("Pick a player on Home.");
        }, button: "Scouting board", after: "scouting", isShown: () => _showBoard);
        try
        {
            _showBoard = true;
            ModPages.Refresh();
            yield return Wait.Pause(0.2f);
            var button = Button() ?? throw new TestFailed("the page has no button");
            var scouting = BuiltInCommands.Active<UnityEngine.UI.Button>().First(b => b.name == "scouting");
            Check(button.transform.position.y < scouting.transform.position.y, "the button isn't below Scouting");
            button.onClick.Invoke();
            yield return Wait.Pause(0.3f);
            Check(Texts().Contains("Pick a player on Home."), "the page didn't open from its button");
            Check(Texts().Any(t => t.Contains("Scouting board")), "the title is missing");
            var player = GlobalValues.DataTeam.GetMainSquadPlayers()[0];
            _board.Open(player);
            yield return Wait.Pause(0.3f);
            Check(Texts().Contains("rating this year"), "the page didn't change to the player");
            Check(GamePages.Open("home"), "Home can't be opened from the page");
            yield return BuiltInCommands.PageReady("home", 0.5f);
            Check(!Texts().Contains("rating this year"), "the page stayed on screen");
            _board.Open();
            yield return Wait.Pause(0.3f);
            Check(Texts().Contains("Pick a player on Home."), "the page still shows the player");
            GamePages.Open("home");
            yield return BuiltInCommands.PageReady("home", 0.5f);
        }
        finally
        {
            _showBoard = false;
            ModPages.Refresh();
        }
        yield return Wait.Pause(0.2f);
        Check(Button() == null, "the button stayed after its option was turned off");

        static List<string> Texts() => BuiltInCommands.Active<TMPro.TMP_Text>().Select(t => t.text).ToList();
        static UnityEngine.UI.Button? Button() => BuiltInCommands.Active<UnityEngine.UI.Button>().FirstOrDefault(b => b.GetComponentInChildren<TMPro.TMP_Text>()?.text == "Scouting board");
    }

    private static IEnumerable<Wait> OwnPanel()
    {
        if (HomePanels.All.All(p => p.Title != "Test"))
            HomePanels.Add("test", "Test", HomeColumn.Middle, () => _own, panel =>
            {
                panel.Numbers(("7", "days")).Table(new("Name"), new("Points", 80f, Right: true)).Row(new Cell[] { "First", "10" }, own: true)
                    .Bars(new[] { ("Half", 0.5, "50%") }).Graph(new[] { ("a", 1.0), ("b", 3.0), ("c", 2.0) });
                if (_broken) throw new InvalidOperationException("on purpose");
            });
        GamePages.Open("home");
        yield return PageReady("home", 0.3f);
        try
        {
            _own = true;
            HomePanels.Refresh();
            Check(Panels().Contains("Test"), "the panel isn't there");
            Check(Active<TMP_Text>().Any(t => t.text == "First") && Active<TMP_Text>().Any(t => t.text == "days"), "the panel is empty");
            _broken = true;
            HomePanels.Refresh();
            Same(1, Errors.Take().Count, "errors logged"); // Also keeps this one from failing the test.
            Check(Panels().Count() > 1 && Panels().Contains("Test"), "one broken panel took the others away");
        }
        finally
        {
            _own = _broken = false;
            HomePanels.Refresh();
        }
        Check(!Panels().Contains("Test"), "the panel is still there");
    }
}
