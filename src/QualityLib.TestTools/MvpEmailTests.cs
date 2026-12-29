using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.HomeMatchesTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TopPlayerEmailTests;

namespace QualityLib.TestTools;

/// <summary>The email about the MVP of a tournament, cards in emails of mods, and the MVP below the final on Home. The tournaments and their numbers are the game's own.</summary>
internal static class MvpEmailTests
{
    private const string Mod = "eskimodev.quality", Plain = "Test MVP: an ordinary email", Broken = "Test MVP: a broken card";

    internal static void Register()
    {
        Tests.BuiltIn("mvp email: one for each tournament", Mod, OneEach, fresh: true);
        Tests.BuiltIn("mvp email: the choices", Mod, () => WithTournament(Choices));
        Tests.BuiltIn("mvp email: the numbers on the card", Mod, () => WithTournament(Numbers));
        Tests.BuiltIn("mvp email: the mouse on a shortened team name", Mod, () => WithTournament(ShortName));
        Tests.BuiltIn("mvp email: other emails, and the option off", Mod, () => WithTournament(Others));
        Tests.BuiltIn("mvp email: beside a top 20 email", Mod, () => RealTop(BesideTop20), fresh: true);
        Tests.BuiltIn("mvp email: after saving and loading", Mod, () => WithTournament(Loaded), fresh: true);
        Tests.BuiltIn("mvp email: a card that fails", Mod, Failing);
        TestCommands.Register("mvpemail", "mvpemail <major|tier1|tier2|small> [end]: sends and opens the email about the MVP of the newest finished tournament of this size, and scrolls to its end if you ask. Without one, a tier 1 tournament stands in.", Show);

        Tests.BuiltIn("mvp home: in the final's place", Mod, () => WithTournament(t => OnHome(t, InPlace)), fresh: true);
        Tests.BuiltIn("mvp home: the numbers and the look of each tier", Mod, () => WithTournament(t => OnHome(t, _ => Looks(t))), fresh: true);
        Tests.BuiltIn("mvp home: clicks", Mod, () => WithTournament(t => OnHome(t, final => Clicks(t, final))), fresh: true);
        Tests.BuiltIn("mvp home: the numbers are read once", Mod, () => WithTournament(t => OnHome(t, _ => ReadOnce(t))), fresh: true);
        TestCommands.Register("mvphome", "mvphome <major|tier1|tier2|small> [small]: shows Home with the newest final of this size and its MVP, in the smallest panel if you ask. Without one, a tier 1 tournament stands in. Changes your layout of Home.", ShowHome);
    }

    private static DateTime Today => new(GlobalValues.CurrentDate.Ticks);

    private static bool HasMvp(DataTournament tournament) =>
        tournament.State == TournamentState.Finished && !string.IsNullOrEmpty(tournament.MVPId) && DataPlayers.Get(tournament.MVPId) != null
        && tournament.PlayersStats.TryGetValue(tournament.MVPId, out var part) && part?.Stats is { MapPlayed: > 0 };

    private static string Subject(DataTournament tournament) => $"MVP of {tournament.Name}: {DataPlayers.Get(tournament.MVPId).Nick}";
    private static List<DataEmail> About(DataTournament tournament) => DataEmails.Emails.Snapshot().Where(e => e.Subject == Subject(tournament)).ToList();
    private static void Delete(DataTournament tournament) => Emails.Delete(e => e.Subject == Subject(tournament));

    /// <summary>Runs with the newest finished tournament of the size that was typed. If there is none, the newest of tier 1 has that tier for as long as this runs.</summary>
    private static IEnumerable<Wait> WithNewest(string[] a, Func<DataTournament, IEnumerable<Wait>> run)
    {
        var tiers = a.FirstOrDefault() switch
        {
            "major" => new[] { TournamentType.Major }, "tier1" => new[] { TournamentType.T1 }, "tier2" => new[] { TournamentType.T2 }, "small" => new[] { TournamentType.T3, TournamentType.T4 },
            _ => throw new TestFailed("give major, tier1, tier2 or small"),
        };
        var ended = Ratings.Tournaments(new DateTime(Seasons.ThisYear, 1, 1), Today).Where(HasMvp).OrderBy(t => t.DateEnd.Ticks).ToList();
        var tournament = ended.LastOrDefault(t => tiers.Contains(t.Tier)) ?? ended.LastOrDefault(t => t.Tier == TournamentType.T1)
            ?? throw new TestFailed("no such tournament has ended this year, and none of tier 1");
        var tier = tournament.Tier;
        try
        {
            if (!tiers.Contains(tier))
            {
                tournament.Tier = tiers[0];
                TestCommands.Print($"no such tournament has ended this year, so this is {tournament.Name} from tier 1, drawn as {tiers[0]}");
            }
            foreach (var wait in run(tournament)) yield return wait;
        }
        finally { tournament.Tier = tier; }
    }

    private static IEnumerable<Wait> Show(string[] a) => WithNewest(a, tournament => ShowEmail(tournament, a.Contains("end")));

    private static IEnumerable<Wait> ShowEmail(DataTournament tournament, bool end)
    {
        foreach (var wait in Finish(tournament, mine: true)) yield return wait;
        var email = About(tournament).LastOrDefault() ?? throw new TestFailed("no email came. Is \"MVP emails\" on Never?");
        foreach (var wait in Open(email)) yield return wait;
        yield return Wait.Pause(1f);
        if (end)
        {
            // The card scrolls with the email, or inside if the email doesn't grow with it.
            var scroll = Card().GetComponentInChildren<ScrollRect>() ?? Card().GetComponentInParent<ScrollRect>() ?? throw new TestFailed("the email doesn't scroll");
            scroll.verticalNormalizedPosition = 0f;
            yield return Wait.Pause(0.2f);
        }
        TestCommands.Print($"{email.Subject}, {tournament.Tier}, {tournament.PlayersStats[tournament.MVPId].Stats.MapPlayed} maps");
    }

    /// <summary>A finished tournament that the player's teams weren't in.</summary>
    private static IEnumerable<Wait> WithTournament(Func<DataTournament, IEnumerable<Wait>> run)
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        var tournament = Ratings.Tournaments(Today.AddDays(-30), Today).FirstOrDefault(t => HasMvp(t) && !t.IsParticipant && !t.IsAcademyParticipant)
            ?? throw new TestFailed("no finished tournament has an MVP with maps");
        var tier = tournament.Tier;
        Delete(tournament); // The one that came when it ended.
        try
        {
            foreach (var wait in run(tournament)) yield return wait;
        }
        finally
        {
            tournament.Tier = tier;
            Delete(tournament);
            Emails.Delete(e => e.Subject == Plain);
            GamePages.Open("home");
        }
    }

    /// <summary>Tells the mods that a tournament has ended, and then that the day is over.</summary>
    /// <param name="mine">As if the player's main team was in it.</param>
    private static IEnumerable<Wait> Finish(DataTournament tournament, bool mine = false)
    {
        var add = mine && !tournament.IsParticipant;
        if (add) tournament.Participants[GlobalValues.TeamId] = tournament.Participants._entries.First(e => e.value != null).value;
        try
        {
            GameEvents.HasFinished(tournament);
            yield return Wait.Pause(0.2f);
        }
        finally { if (add) tournament.Participants.Remove(GlobalValues.TeamId); }
        DayAdvance.HasBegun();
    }

    private static IEnumerable<Wait> OneEach()
    {
        Set(Mod, "MvpEmails", "All");
        var ended = new List<DataTournament>();
        void Finished(DataTournament tournament)
        {
            if (tournament.Tier is TournamentType.Major or TournamentType.T1 or TournamentType.T2 && HasMvp(tournament)) ended.Add(tournament);
        }

        GameEvents.TournamentFinished += Finished;
        try
        {
            for (var day = 0; day < 35 && ended.Count == 0; day++)
                foreach (var wait in NextDay()) yield return wait;
        }
        finally { GameEvents.TournamentFinished -= Finished; }
        Check(ended.Count > 0, "no tournament from tier 2 up ended in five weeks, so this proves nothing");

        for (var day = 0; day < 2; day++)
            foreach (var wait in NextDay()) yield return wait;
        foreach (var tournament in ended)
        {
            Same(1, About(tournament).Count, $"emails about {tournament.Name}");
            var email = About(tournament)[0];
            Check(!email.IsActive && email.Content == null, "the email holds up the day or has something of the game's in it");
            Same("mvp@emtv.gg", email.Author.Address, "the sender's address");
            Check(email.Body.Contains(DataPlayers.Get(tournament.MVPId).Nick) && email.Body.Contains(tournament.Name), $"the letter doesn't say who it is about: {email.Body}");
        }

        static IEnumerable<Wait> NextDay()
        {
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
            yield return Wait.Pause(0.2f);
        }
    }

    private static IEnumerable<Wait> Choices(DataTournament tournament)
    {
        var kinds = new[] { (TournamentType.Major, false), (TournamentType.T1, false), (TournamentType.T2, false), (TournamentType.T3, false), (TournamentType.T3, true) };
        foreach (var (choice, expected) in new[] { ("Never", ""), ("Mine", "T3 mine"), ("Big", "Major, T1, T3 mine"), ("All", "Major, T1, T2, T3 mine") })
        {
            Set(Mod, "MvpEmails", choice);
            var sent = new List<string>();
            foreach (var (tier, mine) in kinds)
            {
                tournament.Tier = tier;
                foreach (var wait in Finish(tournament, mine)) yield return wait;
                var count = About(tournament).Count;
                Check(count <= 1, $"{count} emails about one tournament");
                if (count == 1) sent.Add(mine ? $"{tier} mine" : $"{tier}");
                Delete(tournament);
            }
            Same(expected, string.Join(", ", sent), $"tournaments with an email for {choice}");
        }
    }

    /// <summary>Compares the card with the total the game keeps for the player in this tournament, and with the records of the maps.</summary>
    private static IEnumerable<Wait> Numbers(DataTournament tournament)
    {
        var (player, part) = (DataPlayers.Get(tournament.MVPId), tournament.PlayersStats[tournament.MVPId]);
        var total = PlayerStats.Of(part.Stats, player.Id);
        // The player's nick, the name and short name of every team, and which of the two the card shows.
        var cases = new[]
        {
            ("CaptainZyvox28", "GamerLegion", "GamerLegion", "GamerLegion"), // A nick that has to shrink, and one long word without a shorter name.
            ("b7a", "The GamerLegion Esports Organization", "GL", "GL"),
            ("b7a", "BOZA", "BZ", "BOZA"),
        };
        var own = string.IsNullOrEmpty(part.TeamId) ? player.TeamId : part.TeamId;
        var (nick, lines, teams) = (player.Nick, new List<string>(), new Dictionary<string, (string Name, string Nick)>());
        foreach (var id in tournament.MatchIdList)
        {
            if (MatchStorage.Get(id) is not { IsMatchOver: true } match || match.Type is TypeMatch.QUALIFICATION or TypeMatch.TRAINING) continue;
            foreach (var map in match.MapStats.Snapshot())
                if (map._playerStats.TryGetValue(player.Id, out var record)) lines.Add($"{record.Kills}–{record.Deaths}");
            if (match.Team1Id != own && match.Team2Id != own) continue;
            foreach (var side in new[] { match.Team1Id, match.Team2Id })
                if (DataTeams.Get(side) is { } team) teams[side] = (team.Name, team.Nick);
        }
        try
        {
            foreach (var (name, full, brief, shown) in cases)
                foreach (var tier in new[] { TournamentType.Major, TournamentType.T1, TournamentType.T2, TournamentType.T4 })
                {
                    (player.Nick, tournament.Tier) = (name, tier);
                    foreach (var id in teams.Keys) Rename(id, full, brief);
                    foreach (var wait in Finish(tournament, mine: true)) yield return wait;
                    foreach (var wait in Open(About(tournament).Single())) yield return wait;
                    yield return Wait.Pause(1f); // Also for the check whether the email grew with the card.

                    var (card, texts) = (Card(), Texts(Card()));
                    foreach (var text in new[] { "MVP", name, tournament.Name, $"{total.Rating:0.00}", $"{total.DamagePerRound:0}", $"{(double)total.Kills / Math.Max(1, total.Deaths):0.00}", $"{total.Maps}" })
                        Check(texts.Contains(text), $"the {tier} card has no \"{text}\": {string.Join(" | ", texts)}");
                    var (names, tips) = (texts.Where(t => t == full || t == brief).ToList(), card.GetComponentsInChildren<StatusTooltip>().Count(t => t._statusText == full));
                    Check(names.Count > 1 && names.All(t => t == shown), $"the {tier} card should call each team \"{shown}\": {string.Join(" | ", names)}");
                    Same(shown == full ? 0 : names.Count, tips, $"tooltips with the full name \"{full}\" on the {tier} card");
                    Check(texts.Any(t => t.Contains(total.Kills == 1 ? "1 kill" : $"{total.Kills} kills") && t.Contains(total.Deaths == 1 ? "1 death" : $"{total.Deaths} deaths")), $"the {tier} card has other totals: {string.Join(" | ", texts)}");
                    Same(string.Join(", ", lines.OrderBy(l => l)), string.Join(", ", texts.Where(t => Regex.IsMatch(t, @"^\d+–\d+$")).OrderBy(l => l)), $"kills and deaths of each map on the {tier} card");
                    CheckTexts(card, $"{tier}");
                    Delete(tournament);
                }
        }
        finally
        {
            Delete(tournament); // Before the nick changes back, as it is in the subject.
            player.Nick = nick;
            foreach (var (id, (full, brief)) in teams) Rename(id, full, brief);
        }

        static void Rename(string id, string full, string brief)
        {
            var team = DataTeams.Get(id);
            (team.Name, team.Nick) = (full, brief);
        }
    }

    /// <summary>With the mouse, so it also fails if something lies on top of the name.</summary>
    private static IEnumerable<Wait> ShortName(DataTournament tournament)
    {
        const string full = "The GamerLegion Esports Organization", brief = "GL";
        var (player, part) = (DataPlayers.Get(tournament.MVPId), tournament.PlayersStats[tournament.MVPId]);
        var own = string.IsNullOrEmpty(part.TeamId) ? player.TeamId : part.TeamId;
        DataTeam? team = null;
        foreach (var id in tournament.MatchIdList)
        {
            if (MatchStorage.Get(id) is not { IsMatchOver: true } match || match.Type is TypeMatch.QUALIFICATION or TypeMatch.TRAINING) continue;
            if (match.Team1Id != own && match.Team2Id != own || !match.MapStats.Snapshot().Any(m => m._playerStats.ContainsKey(player.Id))) continue;
            team ??= DataTeams.Get(match.Team1Id == own ? match.Team2Id : match.Team1Id);
        }
        if (team == null) throw new TestFailed("the MVP has no match against a team the game knows");

        var before = (team.Name, team.Nick);
        try
        {
            (team.Name, team.Nick) = (full, brief);
            foreach (var wait in Finish(tournament, mine: true)) yield return wait;
            foreach (var wait in Open(About(tournament).Single())) yield return wait;
            yield return Wait.Pause(1f); // The email grows with the card.

            var name = Card().GetComponentsInChildren<StatusTooltip>().FirstOrDefault(t => t._statusText == full)?.GetComponent<RectTransform>() ?? throw new TestFailed("no team name is shortened");
            Same(brief, name.GetComponent<TMP_Text>().text, "the name on the card");
            var scroll = Card().GetComponentInChildren<ScrollRect>() ?? Card().GetComponentInParent<ScrollRect>();
            for (var step = 0; !Reached(); step++)
            {
                Check(scroll != null && step <= 40, "the mouse can't reach the name anywhere in the email");
                scroll!.verticalNormalizedPosition = 1f - step / 40f;
                yield return Wait.Pause(0f);
            }

            var pointer = NativeTests.Hover(name);
            yield return Wait.Pause(0.2f);
            NativeTests.CheckTooltip(full);
            ExecuteEvents.ExecuteHierarchy(name.gameObject, pointer, ExecuteEvents.pointerExitHandler);
            yield return Wait.Pause(0.2f);
            Check(Tooltips.Shown == null, "the tooltip stayed");

            NativeTests.Press(name);
            yield return Wait.Until(() => Active<SquadWindow>().Any(w => w._team?.Id == team.Id && w.IsShown), "the team's page after a click on its name", 10f);

            bool Reached() => NativeTests.Hit(NativeTests.Middle(name, 0.5f)) is { } hit && hit.transform.IsChildOf(name);
        }
        finally { (team.Name, team.Nick) = before; }
    }

    private static IEnumerable<Wait> Others(DataTournament tournament)
    {
        foreach (var wait in Finish(tournament, mine: true)) yield return wait;
        var email = About(tournament).Single();
        var plain = Emails.Send(Plain, "Nothing about players.");
        foreach (var wait in Open(email)) yield return wait;

        Row(plain).OnClick();
        yield return Wait.Until(() => Hosts().Length == 0, "the card to go away for an ordinary email", 5f);
        Row(email).OnClick();
        yield return Wait.Until(() => Hosts().Length == 1, "the card to come back", 5f);

        Set(Mod, "MvpEmails", "Never");
        Row(plain).OnClick();
        yield return Wait.Until(() => Hosts().Length == 0, "the card to go away again", 5f);
        Row(email).OnClick();
        yield return Wait.Until(() => Hosts().Length == 1, "the card of an old email with the option off", 5f);
        Letter(DataPlayers.Get(tournament.MVPId).Nick);

        Active<EmailView>().Single(v => v._email?.Pointer == email.Pointer).Init(null); // As the inbox does when no email is chosen.
        Same(0, Hosts().Length, "cards without an email");
    }

    private static IEnumerable<Wait> BesideTop20(PlayerOfYearEngine engine)
    {
        var tournament = Ratings.Tournaments(Today.AddDays(-30), Today).First(HasMvp);
        Delete(tournament);
        foreach (var wait in Finish(tournament, mine: true)) yield return wait;
        var (email, top) = (About(tournament).Single(), Send(1));
        foreach (var wait in Open(email)) yield return wait;
        foreach (var wait in Click(top)) yield return wait; // Waits for the one card of the top 20.
        Same(0, Hosts().Length, "MVP cards in the email about the top 20");
        Row(email).OnClick();
        yield return Wait.Until(() => Hosts().Length == 1, "the MVP card to come back", 5f);
        Same(0, Active<RectTransform>().Count(r => r.name == "QualityTopPlayer"), "top 20 cards in the email about an MVP");
        Delete(tournament);
    }

    private static IEnumerable<Wait> Loaded(DataTournament tournament)
    {
        foreach (var wait in Finish(tournament, mine: true)) yield return wait;
        foreach (var wait in Open(About(tournament).Single())) yield return wait;
        var before = string.Join(" | ", Texts(Card()));
        var subject = Subject(tournament);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;

        foreach (var wait in Open(DataEmails.Emails.Snapshot().Single(e => e.Subject == subject))) yield return wait;
        Same(before, string.Join(" | ", Texts(Card())), "the card after loading");
    }

    private static IEnumerable<Wait> Failing()
    {
        EmailCards.Register(Plugin.Id, "broken", (_, _) => throw new InvalidOperationException("on purpose"));
        try
        {
            var email = EmailCards.Send(Plugin.Id, "broken", "", Broken, "Only this letter.");
            foreach (var wait in Inbox()) yield return wait;
            Row(email).OnClick();
            yield return Wait.Pause(0.5f);
            Same(0, Hosts().Length, "cards after an error");
            Letter("Only this letter.");
            Check(Errors.Take().Any(e => e.Contains("on purpose")), "the log doesn't say why"); // Also keeps this one from failing the test.
            EmailCards.Refresh();
            Same(0, Errors.Take().Count, "errors logged for the second try");
        }
        finally
        {
            Emails.Delete(e => e.Subject == Broken);
            GamePages.Open("home");
        }
    }

    // The MVP on Home.

    private static IEnumerable<Wait> ShowHome(string[] a) => WithNewest(a, tournament => ShowFinal(tournament, a.Skip(1).Contains("small") ? "S" : "M"));

    private static IEnumerable<Wait> ShowFinal(DataTournament tournament, string size)
    {
        Set(Mod, "Home:Layout", $"game.organization=1/1/1/M, game.featured=1/2/1/S, game.today=1/2/2/S, game.results=1/2/3/{size}, game.ranking=1/3/1/M");
        Set(Mod, "Home:Arranged", true);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        PutOnHome(FinalOf(tournament));
        HomePanels.Refresh();
        yield return Wait.Pause(1f);
        TestCommands.Print($"{tournament.Name}, {tournament.Tier}, {DataPlayers.Get(tournament.MVPId).Nick}");
    }

    private static DataMatch FinalOf(DataTournament tournament)
    {
        DataMatch? final = null;
        foreach (var id in tournament.MatchIdList)
            if (MatchStorage.Get(id) is { IsMatchOver: true } match && match.Type is TypeMatch.FINAL or TypeMatch.UB_GRAND_FINAL) final = match;
        return final ?? throw new TestFailed($"{tournament.Name} has no final");
    }

    /// <summary>Does what the game does with the final it has news about: it fills the news and moves the final to the end of its list, which is drawn first.</summary>
    private static void PutOnHome(DataMatch final)
    {
        var (list, news) = (Page.recentMatchesList, Page.newsMvp);
        for (var i = list.Count - 1; i >= 0; i--) if (list[i].Id == final.Id) list.RemoveAt(i);
        list.Add(final);
        news.gameObject.SetActive(true);
        news.Setup(final);
        Check(news.gameObject.activeSelf, "the game has no news about this final");
    }

    private static IEnumerable<Wait> OnHome(DataTournament tournament, Func<DataMatch, IEnumerable<Wait>> run)
    {
        Set(Mod, "Home:Arranged", false); // Only the test's own drawing is there then.
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        var final = FinalOf(tournament);
        PutOnHome(final);
        foreach (var wait in run(final)) yield return wait;
    }

    private static T Results<T>(HomeSize size, Func<RectTransform, float, T> look) => Drawn(p => HomeMatches.DrawResults(p, size), look);

    private static IEnumerable<Wait> InPlace(DataMatch final)
    {
        var list = Page.recentMatchesList;
        var listed = Enumerable.Range(0, Math.Min(20, list.Count)).Select(i => list[list.Count - 1 - i]).ToList();
        var expected = listed.Select(Teams).ToList();
        var finals = listed.Count(m => m.Type is TypeMatch.FINAL or TypeMatch.UB_GRAND_FINAL && HomeMvp.ResolveBannerMvpId(m) is { Length: > 0 });
        Same(Teams(final), expected[0], "the first result");
        foreach (var size in new[] { HomeSize.Small, HomeSize.Medium, HomeSize.Large })
            Results(size, (box, height) =>
            {
                HomeListTests.ToEnd(box);
                var (rows, places) = (Parts(box, "Row"), Parts(box, "TallRow"));
                Same(string.Join("\n", expected), string.Join("\n", rows.Select(Teams)), $"results at {size}");
                Same(finals, places.Length, $"places with an MVP at {size}");
                Check(rows[0].parent.name == "TallRow", $"the MVP isn't with the final at {size}");
                var lines = rows.Select(r => r.parent.name == "TallRow" ? r.parent.GetComponent<RectTransform>() : r).ToArray();
                for (var i = 1; i < lines.Length; i++)
                    Check(-lines[i].anchoredPosition.y >= -lines[i - 1].anchoredPosition.y + lines[i - 1].sizeDelta.y - 0.1f, $"result {i + 1} covers the one above it at {size}");
                Check(height <= HomePanels.Room(size) + 0.01f, $"the results are {height} high at {size}");
                return true;
            });

        Page.newsMvp.gameObject.SetActive(false); // As on a day without a final.
        Check(Results(HomeSize.Medium, (box, _) => Parts(box, "Row")[0].parent.name == "TallRow"), "the MVP is gone without news about a final");
        yield break;
    }

    private static IEnumerable<Wait> Looks(DataTournament tournament)
    {
        var player = DataPlayers.Get(tournament.MVPId);
        var total = PlayerStats.Of(tournament.PlayersStats[player.Id].Stats, player.Id);
        var (nick, looks) = (player.Nick, new List<(HomeSize Size, float Height, Color Ink)>());
        try
        {
            foreach (var name in new[] { "CaptainZyvox28", "b7a" }) // One that has to shrink, and one at full size.
            foreach (var tier in new[] { TournamentType.Major, TournamentType.T1, TournamentType.T2, TournamentType.T4 })
                foreach (var size in new[] { HomeSize.Small, HomeSize.Medium })
                {
                    (player.Nick, tournament.Tier) = (name, tier);
                    looks.Add(Results(size, (box, _) =>
                    {
                        var place = Parts(box, "TallRow")[0]; // Other finals of the last days are further down.
                        var (row, words) = (Parts(place, "Row").Single(), string.Join(" | ", Texts(place)));
                        foreach (var text in new[] { player.Nick, $"{total.Rating:0.00}", $"{(double)total.Kills / Math.Max(1, total.Deaths):0.00} K/D", $"{total.Maps} Maps" })
                            Check(words.Contains(text), $"{tier} at {size} has no \"{text}\": {words}");
                        var own = place.GetComponentsInChildren<TMP_Text>().Where(t => !t.transform.IsChildOf(row)).ToList(); // A long name of a tournament may be shortened.
                        foreach (var text in own)
                        {
                            Check(Shots.IsWhole(text), $"\"{text.text}\" can't be seen for {tier} at {size}, or only a part of it");
                            Check(Shots.Fits(text) && !text.isTextTruncated, $"\"{text.text}\" is cut off for {tier} at {size}");
                            Check(Inside(text.rectTransform, place), $"\"{text.text}\" goes over the side for {tier} at {size}");
                        }
                        return (size, place.sizeDelta.y, own.FirstOrDefault(t => t.text == "MVP")?.color ?? Color.clear);
                    }));
                }
        }
        finally { player.Nick = nick; }
        looks = looks.Distinct().ToList(); // The nick changes nothing about these.
        var (small, medium) = (looks.Where(l => l.Size == HomeSize.Small).ToList(), looks.Where(l => l.Size == HomeSize.Medium).ToList());
        Same(4, medium.Select(l => l.Height).Distinct().Count(), "different heights for four tiers");
        // The smallest size has the height of tier 2 for all but the lowest.
        Same(string.Join(", ", new[] { 2, 2, 2, 3 }.Select(i => medium[i].Height)), string.Join(", ", small.Select(l => l.Height)), "heights at the smallest size");
        foreach (var some in new[] { small, medium }) Same(4, some.Select(l => ColorUtility.ToHtmlStringRGBA(l.Ink)).Distinct().Count(), "different colours for four tiers");
        yield break;
    }

    private static IEnumerable<Wait> Clicks(DataTournament tournament, DataMatch final)
    {
        var popup = PopupCreator.Instance._matchDetailsPopup;
        Check(!popup.gameObject.activeInHierarchy, "the match details are open already");
        Click("Row");
        yield return Wait.Until(() => popup.gameObject.activeInHierarchy, "the match details after a click on the final", 10f);
        Same(Teams(final), $"{popup._setup._t1Logo._link} - {popup._setup._t2Logo._link}", "the teams in the match details");
        popup.Close();

        Click("MVP");
        yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == tournament.MVPId), "the player's page after a click below the final", 10f);

        static void Click(string half) => Results(HomeSize.Medium, (box, _) =>
        {
            Parts(Parts(box, "TallRow")[0], half).Single().GetComponent<Button>().onClick.Invoke();
            return true;
        });
    }

    /// <summary>Changes the game's numbers after the first drawing. The next one must not look at them again.</summary>
    private static IEnumerable<Wait> ReadOnce(DataTournament tournament)
    {
        var stats = tournament.PlayersStats[tournament.MVPId].Stats;
        var (before, kills) = (Words(), stats.Kills);
        try
        {
            stats.Kills = kills + 50;
            Same(before, Words(), "the MVP drawn a second time");
        }
        finally { stats.Kills = kills; }
        yield break;

        static string Words() => Results(HomeSize.Medium, (box, _) => string.Join(" | ", Texts(Parts(box, "TallRow")[0])));
    }

    private static void Letter(string text) =>
        Check(Active<EmailView>().Any(v => v._bodyBeforeContent.isActiveAndEnabled && v._bodyBeforeContent.text.Contains(text)), $"the letter doesn't show \"{text}\"");

    internal static IEnumerable<Wait> Open(DataEmail email)
    {
        foreach (var wait in Inbox()) yield return wait;
        Row(email).OnClick();
        yield return Wait.Until(() => Hosts().Length == 1, "one card", 5f);
        yield return Wait.Pause(0.5f);
    }

    /// <summary>Whether every text on a card in an email can be read, and the email scrolls to its end.</summary>
    internal static void CheckTexts(RectTransform card, string which)
    {
        foreach (var text in card.GetComponentsInChildren<TMP_Text>())
        {
            Check(Shots.Fits(text) && !text.isTextTruncated, $"\"{text.text}\" is cut off on the {which} card");
            Check(Shots.IsWhole(text), $"\"{text.text}\" can't be seen on the {which} card, or only a part of it");
            Check(!Shots.BreaksWord(text), $"a word in \"{text.text}\" is broken over two lines on the {which} card");
            Check(Inside(text.rectTransform, card), $"\"{text.text}\" goes over the side of the {which} card");
        }
        var scroll = card.GetComponentInParent<ScrollRect>();
        if (scroll != null) Check(scroll.content.rect.height + 1f >= card.rect.height, $"the email doesn't scroll to the end of the {which} card");
    }

    internal static RectTransform[] Hosts() => Active<RectTransform>().Where(r => r.name == "QualityEmailCard").ToArray();
    internal static RectTransform Card() => Hosts() is { Length: 1 } hosts ? hosts[0] : throw new TestFailed($"there are {Hosts().Length} cards");
}
