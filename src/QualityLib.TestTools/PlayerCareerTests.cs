using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The page with a player's career, the button that opens it, and what each of its tabs shows.</summary>
internal static class PlayerCareerTests
{
    private const string Mod = "eskimodev.quality", PageName = "eskimodev.quality.player-career", ButtonName = "eskimodev.quality.Career";

    internal static void Register()
    {
        Tests.BuiltIn("player career: opens from a player's page", Mod, Opens);
        Tests.BuiltIn("player career: every year", Mod, EveryYear);
        Tests.BuiltIn("player career: tournament prize shares and old season cache", Mod, PrizeShares, fresh: true);
        Tests.BuiltIn("player career: starting prize figure before any maps", Mod, StartingPrize, fresh: true);
        Tests.BuiltIn("player career: last matches", Mod, LastMatches);
        Tests.BuiltIn("player career: accolades in order", Mod, Accolades);
        Tests.Register("charts: a mark at the average", Mod, Marks);
        TestCommands.Register("accolades", "accolades <place> [<place>...]: gives the first of your main squad these top 20 places in past years and opens the Accolades of their career, so don't save afterwards.", ShowAccolades);
    }

    private static Transform? Page => Active<RectTransform>().FirstOrDefault(r => r.name == PageName);
    internal static RectTransform[] Parts(string name) => Page is { } page ? page.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).ToArray() : Array.Empty<RectTransform>();
    internal static bool Says(string start) => Texts(Page).Any(t => t.StartsWith(start));
    internal static string[] Texts(Component? of) => of == null ? Array.Empty<string>() : of.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray();
    internal static string[][] Rows() => Parts("Row").OrderByDescending(r => r.position.y).Select(r => Texts(r)).ToArray();

    // The game keeps its page after leaving it, so look for the player as well.
    private static bool IsOn(DataPlayer player) => GamePages.Current is not ("home" or PageName) && Active<Player>().Any(p => p._player?.Id == player.Id);
    internal static Button? CareerButton() => Active<Player>().SelectMany(p => p.GetComponentsInChildren<Button>()).FirstOrDefault(b => b.name == ButtonName);

    internal static IEnumerable<Wait> OpenProfile(DataPlayer player)
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.OpenPlayer(player);
        yield return Wait.Until(() => IsOn(player), "the player's page", 10f);
        yield return Wait.Pause(0.3f);
    }

    internal static IEnumerable<Wait> OpenCareer(DataPlayer player, string tab)
    {
        foreach (var wait in OpenProfile(player)) yield return wait;
        var button = CareerButton() ?? throw new TestFailed("the player's page has no Career button");
        button.onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current == PageName && Parts($"Tab {tab}").Length == 1, "the career page", 5f);
        foreach (var wait in Pick(tab)) yield return wait;
    }

    internal static IEnumerable<Wait> Pick(string tab)
    {
        Click($"Tab {tab}");
        yield return Wait.Pause(0.1f);
        Check(Parts($"Tab {tab}").Single().Find("Here")?.gameObject.activeSelf == true, $"{tab} isn't marked as the open tab");
    }

    /// <summary>Someone who played in a finished tournament.</summary>
    private static IEnumerable<Wait> SomeonePlayed(Action<DataPlayer> use)
    {
        DataTournament tournament = null!;
        foreach (var wait in StatsTests.Played(t => tournament = t, toTheEnd: true)) yield return wait;
        var id = "";
        foreach (var player in tournament.PlayersStats) if (id == "" && player.Value?.Stats is { MapPlayed: >= 3 }) id = player.Key;
        use(DataPlayers.Get(id) ?? throw new TestFailed("nobody with three maps is in the game's list"));
    }

    private static IEnumerable<Wait> Opens()
    {
        DataPlayer player = null!;
        foreach (var wait in SomeonePlayed(p => player = p)) yield return wait;
        foreach (var wait in OpenCareer(player, "Rating")) yield return wait;
        Check(MainWindows._instance._nameWindow.text.Contains(player.Nick), $"the title is {MainWindows._instance._nameWindow.text}");
        Check(Texts(Page).Any(t => t.Contains(player.Surname)), "the player's name isn't on the page");

        // Counted from the game's own totals.
        var (kills, rounds) = (0, 0);
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        foreach (var tournament in Ratings.Tournaments(new(today.Year, 1, 1), today))
            if (tournament.PlayersStats.TryGetValue(player.Id, out var part) && part?.Stats is { } total) (kills, rounds) = (kills + total.Kills, rounds + total.RoundsPlayed);
        if (rounds > 0)
        {
            var bar = Parts("Bar").Select(r => Texts(r)).FirstOrDefault(t => t.Contains("Kills per round"));
            Check(bar != null && bar.Contains($"{(double)kills / rounds:0.00}") && bar.Any(t => t.StartsWith("average ")), $"the bar for kills says {string.Join(" | ", bar ?? Array.Empty<string>())}");
        }
        Check(Parts("Average").Length >= 6, "the bars have no mark at the average");
        Check(Texts(Page).Contains("AWP kills per round"), "there is no bar for AWP kills");

        MainWindows._instance.GoBack();
        yield return Wait.Until(() => IsOn(player), "the player's page after going back", 5f);

        // Another player gets the same button, not a second one.
        var other = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First(p => p.Id != player.Id);
        foreach (var wait in OpenProfile(other)) yield return wait;
        Same(1, Active<Player>().SelectMany(p => p.GetComponentsInChildren<Button>()).Count(b => b.name == ButtonName), "Career buttons");
        CareerButton()!.onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current == PageName && MainWindows._instance._nameWindow.text.Contains(other.Nick), "the career of the other player", 5f);

        Set(Mod, "PlayerCareer", false);
        foreach (var wait in OpenProfile(player)) yield return wait;
        Check(CareerButton() == null, "the button stayed with the option off");
        Check(Active<Button>().Any(b => b.name == "Statistic"), "the game's own tabs are gone");
        Set(Mod, "PlayerCareer", true);
        Check(CareerButton() != null, "the button didn't come back with the option on");
        GamePages.Open("home");
    }

    /// <summary>The career gets two made-up years. One is written as an older version did, without clutches played and AWP kills.</summary>
    private static IEnumerable<Wait> EveryYear()
    {
        var player = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First();
        var team = GlobalValues.DataTeam;
        var first = Seasons.ThisYear - 2;
        SeasonArchive.Year Year(string stats) => new() { Teams = { team.Id }, Players = { [player.Id] = $"{stats}||0" }, LineUps = new(), Prizes = new() };
        var kept = SeasonArchive.Now;
        var (oldFirst, oldYears) = (kept.First, kept.Years);
        var (start, earnings) = (GlobalValues.StartGameDate, player.CareerEarnings);
        try
        {
            GlobalValues.StartGameDate = new(new DateTime(first, 1, 1).Ticks);
            player.CareerEarnings = 0;
            kept.First = first;
            kept.Years = new()
            {
                [first] = Year("40,1000,900,600,100,80000,700,100,90,120,5,1200,20,300"),
                [first + 1] = Year("50,1000,500,1000,100,60000,600,80,120,90,4,800"),
            };
            Same((20, 300), (Seasons.In(first)[player.Id].All.ClutchesPlayed, Seasons.In(first)[player.Id].All.SniperKills), "clutches and AWP kills of a past year");
            Same((4, 0, 0), (Seasons.In(first + 1)[player.Id].All.ClutchesWon, Seasons.In(first + 1)[player.Id].All.ClutchesPlayed, Seasons.In(first + 1)[player.Id].All.SniperKills), "the same of a year from an older version");

            foreach (var wait in OpenCareer(player, "Years")) yield return wait;
            Check(!Texts(Page).Any(t => t.StartsWith("Still reading")), "the page is still reading with every year there");
            foreach (var (year, words) in new[]
            {
                (first, new[] { team.Name, "40", "1.50", "80", $"{0.7:P0}", "1.20" }),
                (first + 1, new[] { team.Name, "50", "0.50", "60", $"{0.6:P0}", "0.80" }),
            })
            {
                var row = Rows().FirstOrDefault(r => r[0] == $"{year}") ?? throw new TestFailed($"{year} isn't in the table");
                foreach (var word in words) Check(row.Contains(word), $"{year} shows {string.Join(" | ", row)} without {word}");
            }
            var years = Rows().Select(r => r[0]).ToList();
            Check(years.IndexOf($"{first + 1}") < years.IndexOf($"{first}"), "the newest year isn't first");
            Same("Total", years[^1], "the last row");
            var now = Seasons.Of(player.Id, Seasons.ThisYear)?.All ?? default;
            Same($"{90 + now.Maps}", Rows()[^1].First(t => int.TryParse(t, out _)), "maps in all years");
            Same(years.Count - 1, Parts("Reach").Length, "years in the graph");
        }
        finally
        {
            (GlobalValues.StartGameDate, player.CareerEarnings) = (start, earnings);
            (kept.First, kept.Years) = (oldFirst, oldYears);
            GamePages.Open("home");
        }
    }

    private static IEnumerable<Wait> PrizeShares()
    {
        var player = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First();
        var year = Seasons.ThisYear - 1;
        var oldTeam = DataTeams.ERSTable().Snapshot().First(team => team.Id != player.TeamId).Id;
        var parts = new[] { player.Id, "substitute", "third", "fourth", "fifth", "sixth" };
        var past = new DateTime(year, 12, 31);
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var start = GlobalValues.StartGameDate;
        var kept = SeasonArchive.Now;
        var (oldFirst, oldYears) = (kept.First, kept.Years);
        var tournaments = new List<DataTournament>();
        // Roundtripping an old sidecar supplies no prize summary. Keep its other data exactly as it was.
        var legacy = System.Text.Json.JsonSerializer.Deserialize<SeasonArchive.Year>(
            """{"Teams":["old team"],"Players":{"old player":"40,1000,900,600,100,80000,700,100,90,120,5,1200,20,300||0"},"Points":{"old team":"100"},"People":["old player"],"LineUps":{"old team":"0"},"Fourths":[]}""",
            new System.Text.Json.JsonSerializerOptions { IncludeFields = true })!;
        var (players, teams, points, lineUps, people, fourths) = (legacy.Players, legacy.Teams, legacy.Points, legacy.LineUps, legacy.People, legacy.Fourths);
        try
        {
            GlobalValues.StartGameDate = new(new DateTime(year, 1, 1).Ticks);
            kept.First = year;
            kept.Years = new() { [year] = legacy };
            var forfeit = Add(past, 251, TournamentState.Finished);
            // A paid team that forfeited every match: records, but no maps. The totals below stay complete.
            forfeit.FinalList.Add(new TournamentFinalData { TeamId = "forfeit team", Place = 8, Money = 100 });
            forfeit.PlayersStats["forfeited"] = new TournamentStats { TeamId = "forfeit team", Stats = new GameStats() };
            Add(past, 0, TournamentState.Finished, teamId: player.TeamId);
            var pending = Add(past, 253, TournamentState.InProgress);
            Add(today, 52, TournamentState.Finished);
            Seasons.Forget();

            var reading = Seasons.PrizeMoneyOf(player.Id);
            Check(reading.IsReading && reading.Total == null && reading.Years[year] == null, "the old cache gave an apparently complete total");
            Same(10.4m, reading.Years[year + 1], "the current year's exact share");
            yield return Wait.Until(() => !Seasons.PrizeMoneyOf(player.Id).IsReading, "the previous year's prize summary", 20f);
            foreach (var id in parts)
                Same(50.2m, Seasons.PrizeMoneyOf(id).Years[year], $"the share for {id}");
            Same(0m, Seasons.PrizeMoneyOf("sat out").Total, "a player with a record but no maps");
            Same(0m, Seasons.PrizeMoneyOf("different team").Total, "a player whose recorded team did not receive the prize");
            Same(60.6m, Seasons.PrizeMoneyOf(player.Id).Total, "the sum using the team the player left");
            Same(1, players.Count, "the cached player data");
            Check(ReferenceEquals(legacy, kept.Years[year]) &&
                (legacy.Players, legacy.Teams, legacy.Points, legacy.LineUps, legacy.People, legacy.Fourths) == (players, teams, points, lineUps, people, fourths),
                "enriching the old cache replaced existing data");

            var warm = legacy.Prizes;
            yield return Wait.Pause(0.25f);
            Check(warm != null && ReferenceEquals(warm, legacy.Prizes), "a warm prize summary was rebuilt");
            pending.State = TournamentState.Finished;
            GameEvents.HasFinished(pending);
            yield return Wait.Until(() => Seasons.PrizeMoneyOf(player.Id).Total == 111.2m, "the prize for the late finish", 20f);
            Same(100.8m, Seasons.PrizeMoneyOf(player.Id).Years[year], "the late finish belongs to its end year");

            var missing = Add(today, 100, TournamentState.Finished);
            missing.FinalList.Clear();
            GameEvents.HasFinished(missing);
            yield return Wait.Until(() => Seasons.PrizeMoneyOf(player.Id).Total == null, "the incomplete total", 5f);
            Check(!Seasons.PrizeMoneyOf(player.Id).IsReading, "missing source records look like pending reads");
        }
        finally
        {
            foreach (var tournament in tournaments) DataTournaments.Remove(tournament.Id);
            GlobalValues.StartGameDate = start;
            (kept.First, kept.Years) = (oldFirst, oldYears);
            Seasons.Forget();
        }

        DataTournament Add(DateTime end, int prize, TournamentState state, string? teamId = null)
        {
            var team = teamId ?? oldTeam;
            var tournament = new DataTournament
            {
                Id = $"quality-prizes-{Guid.NewGuid():N}", Name = "Prize share test",
                DateEnd = new(end.Ticks), State = state, PrizeFund = prize, Tier = TournamentType.T2,
            };
            tournament.FinalList ??= new();
            tournament.FinalList.Add(new TournamentFinalData { TeamId = team, Place = 7, Money = prize });
            var map = new MapOverviewStats(MapType.Dust);
            map.OverallStats.IncrementStat(ResultType.Win, 1);
            var stats = new GameStats();
            stats._mapStatistics[MapType.Dust] = map;
            foreach (var id in parts) tournament.PlayersStats[id] = new TournamentStats { TeamId = team, Stats = stats };
            tournament.PlayersStats["sat out"] = new TournamentStats { TeamId = team, Stats = new GameStats() };
            tournament.PlayersStats["different team"] = new TournamentStats { TeamId = "another team", Stats = stats };
            DataTournaments.Add(tournament);
            tournaments.Add(tournament);
            return tournament;
        }
    }

    private static IEnumerable<Wait> StartingPrize()
    {
        var player = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .First(p => !p.Retired && Seasons.Of(p.Id, Seasons.ThisYear) == null);
        var earnings = player.CareerEarnings;
        try
        {
            player.CareerEarnings = 1234567;
            foreach (var wait in OpenCareer(player, "Years")) yield return wait;
            var before = $"Before {GlobalValues.StartGameDate.Year}";
            Check(Texts(Page).Contains("Prize money"), "the prize money heading is missing");
            Same("$1,234,567", Rows().Single(r => r[0] == before)[^1], "the database figure for a player with no maps");
            Same("$1,234,567", Rows().Single(r => r[0] == "Total")[^1], "the total before any maps");
            Check(Texts(Page).Any(t => t.Contains($"{before} is the earnings figure")), "the explanation of the database figure is missing");
            player.CareerEarnings = 0;
            foreach (var wait in Pick("Years")) yield return wait;
            Check(!Texts(Page).Any(t => t.Contains(before)), "the database row or note stayed with a zero starting figure");
        }
        finally
        {
            player.CareerEarnings = earnings;
            GamePages.Open("home");
        }
    }

    private static IEnumerable<Wait> LastMatches()
    {
        DataPlayer player = null!;
        foreach (var wait in SomeonePlayed(p => player = p)) yield return wait;
        // From the game's matches themselves, newest first.
        var expected = new List<(string Rival, string Score, bool Won)>();
        foreach (var id in Enumerable.Reverse(PlayerStatsDatabase.Get(player.Id).OverAll._matchHistory.Snapshot()))
        {
            if (expected.Count == 10) break;
            if (MatchStorage.Get(id) is not { } match || match.Type is TypeMatch.TRAINING or TypeMatch.QUALIFICATION || match.MapStats.Count == 0) continue;
            var team = match.MapStats.Snapshot().FirstOrDefault(m => m._playerStats.ContainsKey(player.Id))?.GetPlayerTeam(player.Id);
            if (string.IsNullOrEmpty(team)) continue;
            var (own, theirs, rival) = team == match.Team1Id ? (match.Team1Score, match.Team2Score, match.Team2) : (match.Team2Score, match.Team1Score, match.Team1);
            expected.Add((rival.Name, $"{own}-{theirs}", match.WinnerId == team));
        }
        Check(expected.Count > 0, "the player has no matches");

        foreach (var wait in OpenCareer(player, "Matches")) yield return wait;
        yield return Wait.Until(() => !Texts(Page).Any(t => t.StartsWith("Still reading")), "the matches", 20f);
        var rows = Parts("Row").OrderByDescending(r => r.position.y).ToArray();
        Same(expected.Count, rows.Length, "matches on the page");
        for (var i = 0; i < rows.Length; i++)
        {
            var texts = rows[i].GetComponentsInChildren<TMP_Text>();
            Same(expected[i].Score, texts.Last().text, $"the score of match {i + 1}");
            Check(texts.Any(t => t.text == expected[i].Rival), $"match {i + 1} isn't against {expected[i].Rival}");
            Same(expected[i].Won, texts.Last().color == Look.Accent, $"whether match {i + 1} is green");
        }
        GamePages.Open("home");
    }

    /// <summary>The player gets made-up honours, some of which don't belong on the page, and a top 20 place whose email isn't there yet.</summary>
    private static IEnumerable<Wait> Accolades()
    {
        var player = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First();
        var (stats, engine, year) = (PlayerStatsDatabase.Get(player.Id), PlayerOfYearEngine.Instance, Seasons.ThisYear - 1);
        Check(stats != null, "the player has no statistics");
        var before = (stats!._careerHonours, engine._topHistory, engine._frozenYear, engine._emailsSent);
        try
        {
            var honours = new Il2CppSystem.Collections.Generic.List<CareerHonour>();
            void Won(string name, int when, TournamentType tier, int place, bool mvp = false) =>
                honours.Add(new CareerHonour { TournamentId = name, TournamentName = name, LogoKey = "", Year = when, Tier = tier, Place = place, IsMvp = mvp });
            Won("Old second", year - 1, TournamentType.T2, 2);
            Won("Small cup", year - 1, TournamentType.T2, 1);
            Won("Older big cup", year - 1, TournamentType.T1, 1);
            Won("Big cup", year, TournamentType.T1, 1, mvp: true);
            Won("A Major", year, TournamentType.Major, 1);
            Won("Lost final", year, TournamentType.T1, 2);
            Won("Tiny cup", year, TournamentType.T3, 1);
            var top = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var id in new[] { "one", "two", player.Id }) top.Add(id);
            var history = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.Collections.Generic.List<string>>();
            history[year] = top;
            history[year - 1] = TopWith(player.Id, 18);
            (stats._careerHonours, engine._topHistory, engine._frozenYear, engine._emailsSent) = (honours, history, year, 17); // 20 to 4 are known.

            foreach (var wait in OpenCareer(player, "Accolades")) yield return wait;
            var titles = new[] { "Big cup", "A Major", "Big cup", "Older big cup", "Small cup", "Old second" };
            Same(string.Join(", ", titles.Prepend("#18 in the world")), Shown(), "accolades before the email about third place");
            Same(6, Parts("Trophy").Length, "groups in the trophy row");
            yield return Wait.Pause(0.1f); // The numbers come a frame after their medals.
            CheckPicture(Row("#18 in the world"), "18", "#18 in the table");
            CheckPicture(Parts("Trophy").Single(t => Texts(t).Contains("Top 20, best #18")), "18", "#18 in the trophy row");

            engine._emailsSent = 18;
            foreach (var wait in Pick("Accolades")) yield return wait;
            Same(string.Join(", ", titles.Prepend("#18 in the world").Prepend("#3 in the world")), Shown(), "accolades after it");
            Same(6, Parts("Trophy").Length, "groups in the trophy row after it");
            yield return Wait.Pause(0.1f);
            CheckPicture(Row("#3 in the world"), "", "#3 in the table");
            CheckPicture(Row("#18 in the world"), "18", "#18 in the table after drawing it again");
            CheckPicture(Parts("Trophy").Single(t => Texts(t).Contains("Top 20, best #3")), "", "#3 in the trophy row");
        }
        finally
        {
            (stats._careerHonours, engine._topHistory, engine._frozenYear, engine._emailsSent) = before;
            GamePages.Open("home");
        }

        // The last two texts of a row are what it is and the year.
        static string Shown() => string.Join(", ", Rows().Select(r => r[^2]));
        static RectTransform Row(string what) => Parts("Row").Single(r => Texts(r).Contains(what));
    }

    /// <summary>The number on the medal in a row or box with one picture, or "" for none. It is large enough to read and inside the disc.</summary>
    internal static void CheckPicture(RectTransform box, string expected, string what)
    {
        var medal = box.GetComponentsInChildren<Image>().SingleOrDefault(i => i.name == "Picture" && i.sprite != null) ?? throw new TestFailed($"{what} has no medal");
        TopPlayerEmailTests.CheckNumber(medal, expected, what);
        // The medal keeps its shape, so it can be narrower than its box.
        var rect = medal.rectTransform.rect;
        var width = Mathf.Min(rect.width, rect.height * medal.sprite.rect.width / medal.sprite.rect.height);
        var middle = rect.xMin + (rect.width - width) * medal.rectTransform.pivot.x + width / 2f;
        foreach (var text in medal.GetComponentsInChildren<TMP_Text>())
        {
            Check(!text.raycastTarget, $"the number of {what} catches the mouse");
            for (var i = 0; i < text.textInfo.characterCount; i++)
            {
                var letter = text.textInfo.characterInfo[i];
                float X(Vector3 corner) => medal.rectTransform.InverseTransformPoint(text.rectTransform.TransformPoint(corner)).x;
                float Y(Vector3 corner) => medal.rectTransform.InverseTransformPoint(text.rectTransform.TransformPoint(corner)).y;
                Check(Mathf.Abs(X(letter.bottomLeft) - middle) <= width * 0.4f && Mathf.Abs(X(letter.topRight) - middle) <= width * 0.4f, $"the number of {what} goes over the disc");
                Check(Y(letter.topRight) - Y(letter.bottomLeft) >= 6f, $"the number of {what} is too small to read");
            }
        }
    }

    /// <summary>A made-up top 20 with this player in one place.</summary>
    private static Il2CppSystem.Collections.Generic.List<string> TopWith(string id, int place)
    {
        var top = new Il2CppSystem.Collections.Generic.List<string>();
        for (var at = 1; at <= 20; at++) top.Add(at == place ? id : $"nobody {at}");
        return top;
    }

    /// <summary>The first of the main squad gets these places in past years, newest first. Test careers are thrown away.</summary>
    private static IEnumerable<Wait> ShowAccolades(string[] a)
    {
        var places = a.Select(n => int.TryParse(n, out var place) && place is >= 1 and <= 20 ? place : throw new TestFailed("give places from 1 to 20")).ToArray();
        if (places.Length == 0) throw new TestFailed("give places from 1 to 20");
        var player = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First();
        var engine = PlayerOfYearEngine.Instance;
        engine._topHistory ??= new();
        for (var i = 0; i < places.Length; i++) engine._topHistory[Seasons.ThisYear - 1 - i] = TopWith(player.Id, places[i]);
        engine._emailsSent = 20; // So every place is known.
        foreach (var wait in OpenCareer(player, "Accolades")) yield return wait;
        yield return Wait.Pause(0.1f); // The numbers come a frame after their medals.
        for (var i = 0; i < places.Length; i++)
        {
            var (place, year) = (places[i], $"{Seasons.ThisYear - 1 - i}");
            var row = Parts("Row").SingleOrDefault(r => Texts(r).Contains($"#{place} in the world") && Texts(r).Contains(year))
                ?? throw new TestFailed($"#{place} of {year} isn't in the table");
            CheckPicture(row, place > 3 ? $"{place}" : "", $"#{place} of {year}");
        }
    }

    private static IEnumerable<Wait> Marks()
    {
        ModMenu.Open(ModMenu.Window("test", "Stat bars").Panel(panel => panel.StatBars(new StatBar[]
        {
            new("Kills", 1, 2, 0, 4, "1"), new("Deaths", 1, 2, 4, 0, "1"), new("Same for all", 3, 3, 3, 3, "3"),
        })));
        RectTransform[] Boxes(string name) => Active<RectTransform>().Where(r => r.name == name && r.IsChildOf(Overlay.Root)).OrderByDescending(r => r.position.y).ToArray();
        yield return Ready(() => Boxes("Average").Length == 3, 0.1f);
        var (bars, marks) = (Boxes("Full"), Boxes("Average"));
        Same(3, marks.Length, "marks");
        var whole = bars[0].parent.GetComponent<RectTransform>().rect.width;
        for (var i = 0; i < 3; i++)
        {
            Check(Mathf.Abs(bars[i].rect.width / whole - new[] { 0.25f, 0.75f, 0.5f }[i]) < 0.01f, $"bar {i + 1} is {bars[i].rect.width / whole:P0} full");
            Check(Mathf.Abs(marks[i].anchoredPosition.x / whole - 0.5f) < 0.01f, $"mark {i + 1} isn't in the middle");
        }
        ModMenu.Close();
    }
}
