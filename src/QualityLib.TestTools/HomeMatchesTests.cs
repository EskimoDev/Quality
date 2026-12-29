using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.ComingUpTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>What fills the places of an arranged Home, held against the game's own Home, and whether it stays inside them.</summary>
internal static class HomeMatchesTests
{
    private const string Mod = "eskimodev.quality";
    private static readonly HomeSize[] Sizes = { HomeSize.Small, HomeSize.Medium, HomeSize.Large };

    internal static void Register()
    {
        Tests.BuiltIn("home: today's matches in their place", Mod, TodaysMatches, fresh: true);
        Tests.BuiltIn("home: the last results in their place", Mod, LastResults, fresh: true);
        Tests.BuiltIn("home: each final in the results has its MVP", Mod, EveryFinal, fresh: true);
        Tests.BuiltIn("home: nothing is higher than its place", Mod, Fits, fresh: true);
        Tests.BuiltIn("home: arranging is off with its options", Mod, Off, fresh: true);
    }

    internal static HomeWindow_rd2 Page => Active<HomeWindow_rd2>()[0];

    /// <summary>Draws into the open Home, looks at it, and takes it away again.</summary>
    internal static T Drawn<T>(Action<Panel> draw, Func<RectTransform, float, T> look)
    {
        var box = Ui.Empty(Page.transform, "HomeMatchesTest");
        try
        {
            var panel = new Panel(box, 480f);
            draw(panel);
            return look(box, panel.ContentHeight);
        }
        finally { UnityEngine.Object.DestroyImmediate(box.gameObject); }
    }

    internal static RectTransform[] Parts(RectTransform box, string name) => box.GetComponentsInChildren<RectTransform>(true).Where(r => r.name == name).ToArray();

    internal static string Teams(Component box) => string.Join(" - ", box.GetComponentsInChildren<ImageLoader>(true).Where(l => l._type == ImageLoaderType.TEAM).Select(l => l._link));
    private static string Teams(string matchId) => MatchStorage.Get(matchId) is { } match ? Teams(match) : throw new TestFailed($"the game has no match {matchId}");
    internal static string Teams(DataMatch match) => $"{match.Team1Id} - {match.Team2Id}";

    private static string[] Rows(Il2CppSystem.Collections.Generic.List<HomeMatchObj> rows) =>
        rows.Snapshot().Where(r => r.gameObject.activeSelf).Select(r => Teams(r.matchId)).ToArray();

    private static DataTournament Tournament(string name)
    {
        var tournament = new DataTournament
        {
            Id = $"quality-home-{Guid.NewGuid():N}", Name = name, DateEnd = GlobalValues.CurrentDate, State = TournamentState.Finished, Tier = TournamentType.T2,
        };
        DataTournaments.Add(tournament);
        return tournament;
    }

    private static DataMatch Add(DataTournament tournament, DataTeam one, DataTeam two)
    {
        var match = new DataMatch(one, two, tournament, TypeMatch.GROUP, SeriesType.Bo3, GlobalValues.CurrentDate) { Id = $"quality-home-{Guid.NewGuid():N}" };
        tournament.MatchIdList.Add(match.Id);
        MatchStorage.Add(match);
        GlobalValues.TodayMatches.Add(match);
        return match;
    }

    /// <summary>Eleven matches of others in one tournament, one of them over, and then the club's and its academy's in another.</summary>
    private static (DataMatch Over, DataMatch Club, DataMatch Academy) FillToday()
    {
        var teams = Experiments.Rivals().Take(24).ToList();
        SkipIf(teams.Count < 24, "the career has too few teams");
        GlobalValues.TodayMatches.Clear();
        var (others, own) = (Tournament("Others"), Tournament("Own"));
        var over = Add(others, teams[0], teams[1]);
        (over.Team1Score, over.Team2Score, over.IsMatchOver) = (1, 2, true);
        for (var i = 2; i < 22; i += 2) Add(others, teams[i], teams[i + 1]);
        return (over, Add(own, GlobalValues.DataTeam, teams[22]), Add(own, teams[23], Experiments.Academy()));
    }

    private static IEnumerable<Wait> TodaysMatches()
    {
        Set(Mod, "Home:Arranged", false); // The game's own rows are what this is held against.
        var (over, club, academy) = FillToday();
        foreach (var wait in ReopenHome()) yield return wait;

        var featured = Teams(Page.featuredMatch.matchId);
        Same(Teams(club), featured, "the match the game features");
        Same(featured, Drawn(p => HomeMatches.DrawFeatured(p, HomeSize.Small), (box, _) => Teams(Parts(box, "Featured").Single())), "the featured match");

        var drawn = Drawn(p => HomeMatches.DrawToday(p, HomeSize.Large), (box, _) => Parts(box, "Match").Select(Teams).ToArray());
        var expected = Rows(Page.todayMatches).Where(m => m != featured).Append(Teams(over));
        Same(string.Join("\n", expected.OrderBy(m => m)), string.Join("\n", drawn.OrderBy(m => m)), "today's matches, each once");
        Same(Teams(academy), drawn[0], "the first match, as the academy plays in it");
        Same("1 : <b>2</b>", Drawn(p => HomeMatches.DrawToday(p, HomeSize.Large), (box, _) => Parts(box, "Match").Single(b => Teams(b) == Teams(over)).GetComponentInChildren<TMP_Text>(true).text), "the score of the match that is over");

        foreach (var size in Sizes)
        {
            var (first, all) = Drawn(p => HomeMatches.DrawToday(p, size), (box, _) =>
            {
                var seen = Parts(box, "Match").Length;
                HomeListTests.ToEnd(box);
                return (seen, Parts(box, "Match").Select(Teams).ToArray());
            });
            Same(string.Join("\n", drawn), string.Join("\n", all), $"today's matches after scrolling at {size}");
            Check(size != HomeSize.Small || first < all.Length, "everything fits at the smallest size, so this proves nothing");
        }

        // The game's own window, opened by a click on one of the boxes.
        var popup = PopupCreator.Instance._matchDetailsPopup;
        Check(!popup.gameObject.activeInHierarchy, "the match details are open already");
        var clicked = Drawn(p => HomeMatches.DrawToday(p, HomeSize.Large), (box, _) =>
        {
            var last = Parts(box, "Match").Last();
            last.GetComponent<Button>().onClick.Invoke();
            return Teams(last);
        });
        yield return Wait.Until(() => popup.gameObject.activeInHierarchy, "the match details after a click", 10f);
        Same(clicked, $"{popup._setup._t1Logo._link} - {popup._setup._t2Logo._link}", "the teams in the match details");
        popup.Close();

        Check(HomeMatches.HasToday(), "there are no matches today");
        var before = HomeMatches.State();
        over.Team1Score = 0;
        Check(before != HomeMatches.State(), "another score left the state as it was");
        GlobalValues.TodayMatches.Clear();
        GlobalValues.TodayMatches.Add(over);
        Check(!HomeMatches.HasToday(), "a day counts whose only match is over");
        Same(0, Drawn(p => HomeMatches.DrawFeatured(p, HomeSize.Small), (box, _) => Parts(box, "Watch").Length), "camera signs without a match to watch");
    }

    private static IEnumerable<Wait> LastResults()
    {
        Set(Mod, "Home:Arranged", false);
        foreach (var wait in NextDay()) yield return wait;
        var game = Rows(Page.recentMatches);
        SkipIf(game.Length == 0, "the game has no results on Home");
        foreach (var size in new[] { HomeSize.Small, HomeSize.Medium })
        {
            var rows = Drawn(p => HomeMatches.DrawResults(p, size), (box, _) =>
            {
                HomeListTests.ToEnd(box);
                return Parts(box, "Row").Select(Teams).ToArray();
            });
            Same(Math.Min(20, Page.recentMatchesList.Count), rows.Length, $"results at {size}");
            var both = Math.Min(rows.Length, game.Length);
            Same(string.Join("\n", game.Take(both)), string.Join("\n", rows.Take(both)), $"the first results at {size}");
        }
    }

    /// <summary>Two finals with a match between them that is none, without the game's news about an MVP.</summary>
    private static IEnumerable<Wait> EveryFinal()
    {
        Set(Mod, "Home:Arranged", false);
        foreach (var wait in ReopenHome()) yield return wait;
        var teams = Experiments.Rivals().Take(2).ToList();
        var players = Experiments.Players().Take(2).ToList();
        SkipIf(teams.Count < 2 || players.Count < 2, "the career has too few teams or players");

        var (list, news) = (Page.recentMatchesList, Page.newsMvp.gameObject);
        var (before, shown) = (list.Snapshot(), news.activeSelf);
        var (older, newer) = (Tournament("Older"), Tournament("Newer"));
        try
        {
            (older.MVPId, newer.MVPId) = (players[0].Id, players[1].Id);
            list.Clear();
            // The game draws its list from the end.
            foreach (var (tournament, type) in new[] { (older, TypeMatch.FINAL), (older, TypeMatch.GROUP), (newer, TypeMatch.UB_GRAND_FINAL) })
                list.Add(new DataMatch(teams[0], teams[1], tournament, type, SeriesType.Bo3, GlobalValues.CurrentDate) { Id = $"quality-home-{Guid.NewGuid():N}", IsMatchOver = true });
            news.SetActive(false);

            foreach (var size in Sizes)
                Drawn(p => HomeMatches.DrawResults(p, size), (box, _) =>
                {
                    HomeListTests.ToEnd(box);
                    var rows = Parts(box, "Row");
                    Same("True, False, True", string.Join(", ", rows.Select(r => r.parent.name == "TallRow")), $"results with an MVP at {size}");
                    foreach (var (row, player) in new[] { (rows[0], players[1]), (rows[2], players[0]) })
                        Check(row.parent.GetComponentsInChildren<TMP_Text>(true).Any(t => t.text.Contains(player.Nick)), $"{player.Nick} isn't below their final at {size}");
                    return true;
                });
        }
        finally
        {
            list.Clear();
            foreach (var match in before) list.Add(match);
            news.SetActive(shown);
            DataTournaments.Remove(older.Id);
            DataTournaments.Remove(newer.Id);
        }
    }

    private static IEnumerable<Wait> Fits()
    {
        Set(Mod, "Home:Arranged", false);
        foreach (var wait in ReopenHome()) yield return wait;
        CheckAll("as the career is");

        // More of everything than there is room for.
        var club = GlobalValues.DataTeam;
        var borrower = Experiments.Rivals().First();
        foreach (var player in club.GetAllPlayers().Snapshot().Where(p => !ContractEngine.IsOnLoan(p)).Take(4)) Lend(player, club, borrower);
        foreach (var guest in Experiments.Players().Where(p => p.TeamId != borrower.Id && !ContractEngine.IsOnLoan(p)).Take(8).ToList()) Lend(guest, DataTeams.Get(guest.TeamId), club);
        Set(Mod, "ComingUpDays", 365);
        Set(Mod, "ComingUpContractDays", 365);
        FillToday();
        foreach (var wait in ReopenHome()) yield return wait;
        CheckAll("with loans and many matches");
        var loans = Drawn(p => HomePanels.All.Single(e => e.Id == $"{Mod}.loans").Draw(p), (box, _) => Parts(box, "Row").Length); // Without a size it has them all.
        Check(loans > 8, $"there are only {loans} loans, so this proves nothing");
        foreach (var size in new[] { HomeSize.Small, HomeSize.Medium })
        {
            var (rows, titles) = Scrolled("loans", size);
            Same((loans, 2), (rows, titles), $"loans and tables at {size}");
            Check(Scrolled("coming", size).Rows >= loans, $"the list of dates has less than the loans at {size}");
        }

        // Nothing has been played yet on the first day of a year.
        var now = GlobalValues.CurrentDate;
        GlobalValues.TodayMatches.Clear();
        Page.recentMatchesList.Clear();
        try
        {
            GlobalValues.CurrentDate = new(new DateTime(new DateTime(now.Ticks).Year + 1, 1, 1).Ticks);
            CheckAll("in an empty season");
        }
        finally { GlobalValues.CurrentDate = now; }

        static (int Rows, int Titles) Scrolled(string id, HomeSize size) => Drawn(p => HomePanels.All.Single(e => e.Id == $"{Mod}.{id}").DrawSized!(p, size), (box, _) =>
        {
            Check(box.GetComponentInChildren<ScrollRect>(true) != null, $"{id} doesn't scroll at {size}");
            HomeListTests.ToEnd(box);
            return (Parts(box, "Row").Length, Parts(box, "Titles").Length);
        });

        static void CheckAll(string when)
        {
            var sized = HomePanels.All.Where(e => e.ModId == Mod && e.DrawSized != null).ToList();
            Same("coming, events, loans, maps, money, season, squad, top, week", string.Join(", ", sized.Select(e => e.Id[(Mod.Length + 1)..]).OrderBy(id => id)), "Quality's panels with sizes");
            foreach (var entry in sized)
                foreach (var size in entry.Sizes) CheckHeight(entry.Id, size, p => entry.DrawSized!(p, size));
            foreach (var size in Sizes)
            {
                CheckHeight("today", size, p => HomeMatches.DrawToday(p, size));
                CheckHeight("featured", size, p => HomeMatches.DrawFeatured(p, size));
                CheckHeight("results", size, p => HomeMatches.DrawResults(p, size));
            }

            void CheckHeight(string what, HomeSize size, Action<Panel> draw)
            {
                var height = Drawn(draw, (_, used) => used);
                Check(height > 0f, $"{what} is empty at {size} {when}");
                Check(height <= HomePanels.Room(size) + 0.01f, $"{what} is {height} high at {size} {when}, and there is room for {HomePanels.Room(size)}");
            }
        }
    }

    private static IEnumerable<Wait> Off()
    {
        Set(Mod, "Home:Arranged", false);
        foreach (var wait in ReopenHome()) yield return wait;
        Check(!HomePanels.Arranged!.IsOn(), "Home is still arranged with the option off");
        Check(Active<TMP_Text>().Any(t => t.text == "Season" && t.transform.parent.name == "QualityPanel"), "the panels aren't between the game's own parts");

        Set(Mod, "Home:Arranged", true);
        Set(Mod, "Home:Enabled", false);
        foreach (var wait in ReopenHome()) yield return wait;
        Check(!HomePanels.Arranged!.IsOn(), "Home is still arranged without extra panels");
        Check(!Active<RectTransform>().Any(r => r.name == "QualityPanel"), "a panel stayed without extra panels");
        Check(Page.recentMatchesHolder.gameObject.activeInHierarchy, "the game's own part is gone");
    }
}
