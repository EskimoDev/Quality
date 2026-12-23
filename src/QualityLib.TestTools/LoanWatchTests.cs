using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The Home panel about loans. The game plays the matches, and each number is worked out again from its own records.</summary>
internal static class LoanWatchTests
{
    private const string Mod = "eskimodev.quality", Option = "LoanWatch", Title = "Loan Watch";

    internal static void Register()
    {
        Tests.BuiltIn("home: loan watch, from start to end", Mod, WholeLoan, fresh: true, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: loan watch, a loan that is already running", Mod, RunningLoan, fresh: true, applies: StatsTests.HomeApplies);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static RectTransform? Find() =>
        Active<RectTransform>().FirstOrDefault(r => r.name == "QualityPanel" && r.GetChild(1).GetComponent<TMP_Text>().text == Title);

    private static RectTransform? RowOf(string nick) => Find() is { } panel
        ? panel.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == "Row" && r.GetComponentsInChildren<TMP_Text>()[0].text == nick) : null;

    /// <summary>Matches, rating, change in skills and last day, or null if the player isn't on the panel.</summary>
    private static string? Shown(string nick) => RowOf(nick) is { } row ? string.Join(" | ", row.GetComponentsInChildren<TMP_Text>().Skip(1).Select(t => t.text)) : null;

    private static string Expected(DataPlayer player, DataTeam team, DateTime from, Dictionary<AttributeType, float> before)
    {
        var (matches, stats) = Played(player, team, from);
        var change = Math.Round(before.Sum(s => (double)player.Attributes.GetValue(s.Key) - s.Value), 1) + 0.0;
        return $"{matches} | {(stats.Maps == 0 ? "-" : $"{stats.Rating:0.00}")} | {change:+0.0;-0.0;0} | {new DateTime(player.Contract.EndDate.Ticks):d MMM yyyy}";
    }

    /// <summary>Goes by the dates of everyone's matches, where the panel goes by the player's own list.</summary>
    private static (int Matches, PlayerStats Stats) Played(DataPlayer player, DataTeam team, DateTime from)
    {
        var (matches, stats) = (0, default(PlayerStats));
        foreach (var match in MatchStorage.GetByDateRange(new(from.Ticks), new(Today.AddDays(1).AddTicks(-1).Ticks), null).Snapshot())
        {
            if (!match.IsMatchOver || match.Type is TypeMatch.TRAINING or TypeMatch.QUALIFICATION || match.Team1Id != team.Id && match.Team2Id != team.Id) continue;
            var before = stats.Maps;
            foreach (var map in match.MapStats.Snapshot())
                if (map._playerStats.TryGetValue(player.Id, out var record) && map.GetPlayerTeam(player.Id) == team.Id) stats += PlayerStats.Of(record);
            if (stats.Maps > before) matches++;
        }
        return (matches, stats);
    }

    private static Dictionary<AttributeType, float> SkillsOf(DataPlayer player) =>
        Training.Roles.SelectMany(role => Training.SkillsFor(role)).Distinct().ToDictionary(s => s, s => player.Attributes.GetValue(s));

    /// <summary>One of our players, a club to lend them to, and a club for that one to play against.</summary>
    private static (DataPlayer Player, DataTeam Borrower, DataTeam Rival) Cast()
    {
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().Last(p => !ContractEngine.IsOnLoan(p));
        player.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.AttendanceEnd, 0); // The career starts during an event.
        var clubs = Experiments.Rivals().Where(t => !MatchesEngine.CannotFieldFive(t)).Take(2).ToList();
        return (player, clubs[0], clubs[1]);
    }

    /// <summary>Has the game play and record a match, as it does for other clubs, with this player in the line-up.</summary>
    private static void Play(DataPlayer player, DataTeam team, DataTeam rival)
    {
        if (!team.MainSquad.Contains(player.Id)) team.MainSquad[0] = player.Id;
        var before = Played(player, team, Today).Matches;
        // It has to be a real tournament: Home looks up the one of every recent match, and stops halfway if there is none.
        var match = new DataMatch
        {
            Id = $"quality-loan-{Guid.NewGuid():N}", TournamentId = Invitations.Scheduled.First().Id, Team1Id = team.Id, Team2Id = rival.Id,
            SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, Date = GlobalValues.CurrentDate,
        };
        MatchStorage.Add(match);
        MatchesEngine.Instance.ProccesAIMatch(match, false);
        Same(before + 1, Played(player, team, Today).Matches, "matches the game recorded for the player");
    }

    private static void Improve(DataPlayer player)
    {
        var weakest = SkillsOf(player).OrderBy(s => s.Value).First();
        player.Attributes.SetValue(weakest.Key, weakest.Value + 2f, false, false);
        Check(player.Attributes.GetValue(weakest.Key) > weakest.Value + 1f, "the skill didn't change");
    }

    private static IEnumerable<Wait> WholeLoan()
    {
        var club = GlobalValues.DataTeam;
        var (player, borrower, rival) = Cast();
        var guest = Experiments.Players().First(p => p.TeamId != borrower.Id && p.TeamId != rival.Id && !ContractEngine.IsOnLoan(p) && p.Nick != player.Nick);
        var owner = DataTeams.Get(guest.TeamId);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Set(Mod, Option, true);
        Same((null, null), (Shown(player.Nick), Shown(guest.Nick)), "the panel before the loans");

        var (start, skills, guestSkills) = (Today, SkillsOf(player), SkillsOf(guest));
        ComingUpTests.Lend(player, club, borrower);
        ComingUpTests.Lend(guest, owner, club);
        Same((borrower.Id, club.Id), (player.TeamId, guest.TeamId), "where the two are on loan");
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(2);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Same(Expected(player, borrower, start, skills), Shown(player.Nick), "the player who has just left");
        Same(Expected(guest, club, start, guestSkills), Shown(guest.Nick), "the player who has just come");

        var first = Shown(player.Nick);
        Play(player, borrower, rival);
        Improve(player);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Same(first, Shown(player.Nick), "the row on the same day");

        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        Same(borrower.Id, player.TeamId, "the player's club before the loan ends");
        Same(Expected(player, borrower, start, skills), Shown(player.Nick), "the row after a match and better skills");
        Check(!Find()!.GetComponentsInChildren<TMP_Text>().Any(t => t.text.StartsWith("The loan had already begun")), "a loan seen from its first day says it counts from later");
        var stats = Played(player, borrower, start).Stats;
        var rating = RowOf(player.Nick)!.GetComponentsInChildren<TMP_Text>()[2];
        Same(Panel.Color(stats.Maps < 5 ? Tone.Soft : Cell.Rating(stats.Rating).Tone), rating.color, $"the colour of a rating from {stats.Maps} maps");

        RowOf(player.Nick)!.GetComponent<Button>().onClick.Invoke();
        yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == player.Id), "the player's page after a click", 10f);

        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        SkipIf(player.TeamId == borrower.Id, "the game holds the loan until a tournament is over");
        Same(club.Id, player.TeamId, "the player's club after the loan");
        Same(null, Shown(player.Nick), "the row after the loan");
        Check(Shown(guest.Nick) != null, "the other loan went away too");

        Set(Mod, Option, false);
        Check(Find() == null, "the panel stayed with the option off");
    }

    private static IEnumerable<Wait> RunningLoan()
    {
        var (player, borrower, rival) = Cast();
        var lent = Today;
        ComingUpTests.Lend(player, GlobalValues.DataTeam, borrower);
        Play(player, borrower, rival);
        Improve(player);
        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        Check(Find() == null, "the panel is there with the option off");

        var (from, skills) = (Today, SkillsOf(player));
        Set(Mod, Option, true);
        Same(Expected(player, borrower, from, skills), Shown(player.Nick), "the row on the first day of the panel");
        Check(Played(player, borrower, lent).Matches > Played(player, borrower, from).Matches, "no match was played before the panel was on, so this proves nothing");
        Check(Find()!.GetComponentsInChildren<TMP_Text>().Any(t => t.text.StartsWith("The loan had already begun") && t.text.Contains($"{player.Nick} from {from:d MMM yyyy}")), "the panel doesn't say from when it counts");

        Play(player, borrower, rival);
        Improve(player);
        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        var row = Expected(player, borrower, from, skills);
        Same(row, Shown(player.Nick), "the row a day later");

        // The skills of the first day can only come from what was kept with the career.
        var nick = player.Nick;
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Same(row, Shown(nick), "the row after opening the career again");
    }
}
