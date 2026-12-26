using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>What an email about an MVP keeps, so that an old one still has its numbers. The totals are over all maps.</summary>
/// <param name="Before">The latest MVP awards before this one, two at most.</param>
/// <param name="Earlier">How many there were before this one.</param>
internal sealed record MvpRun(string Name, string Logo, TournamentType Tier, int Year, string Player, string Nick, string Team, bool Won, List<string> Before, int Earlier,
    int Maps, int Kills, int Deaths, double Rating, double Damage, double Kast, List<MvpMatch> Matches)
{
    internal double KillsToDeaths => (double)Kills / Math.Max(1, Deaths); // Internal, so it isn't saved.
}

/// <param name="Won">Maps won.</param>
internal sealed record MvpMatch(string Id, TypeMatch Stage, string Opponent, int Won, int Lost, bool IsMvp, List<MvpMap> Maps);

/// <param name="Won">Rounds won.</param>
internal sealed record MvpMap(string Name, int Won, int Lost, int Kills, int Deaths, double Rating, bool IsMvp);

/// <summary>An email about the MVP of a tournament that has just ended, with a card of every map they played there.</summary>
internal sealed class MvpEmails
{
    public enum Which { Never, Mine, Big, All }

    private const string Card = "mvp";

    internal ConfigEntry<Which> For { get; }

    internal MvpEmails(ConfigFile file, string section)
    {
        For = file.Bind(section, "MvpEmails", Which.Big, "The tournaments whose MVP you get an email about. Mine are those of your main team or academy, Big adds Majors and tier 1, All adds tier 2.");
        MailPage.RegisterCard(Plugin.Id, Card, _ => MailGroup.AwardsAndRankings);
        EmailCards.Register(Plugin.Id, Card, (panel, card) => MvpCard.Draw(panel, card, JsonSerializer.Deserialize<MvpRun>(card.Data)!));
        GameEvents.TournamentFinished += tournament =>
        {
            var due = Notes.Kept.Value.MvpsDue;
            if (Wants(tournament) && !due.Contains(tournament.Id)) due.Add(tournament.Id);
        };
        DayAdvance.After(Plugin.Id, SendDue);
    }

    private bool Wants(DataTournament tournament) => For.Value != Which.Never && (tournament.IsParticipant || tournament.IsAcademyParticipant || tournament.Tier switch
    {
        TournamentType.Major or TournamentType.T1 => For.Value != Which.Mine,
        TournamentType.T2 => For.Value == Which.All,
        _ => false,
    });

    /// <summary>A tournament can end so late in a day that its email only comes a day later. The player may have chosen Never by then.</summary>
    private void SendDue()
    {
        var due = Notes.Kept.Value.MvpsDue;
        while (due.Count > 0)
        {
            var id = due[0];
            due.RemoveAt(0); // First, so that one that can't be read isn't tried again every day.
            if (For.Value != Which.Never && DataTournaments.Get(id) is { } tournament) Send(tournament);
        }
    }

    private static void Send(DataTournament tournament)
    {
        if (string.IsNullOrEmpty(tournament.MVPId) || DataPlayers.Get(tournament.MVPId) is not { } player) return;
        var teamId = tournament.PlayersStats is { } players && players.TryGetValue(player.Id, out var part) ? part?.TeamId : null;
        if (string.IsNullOrEmpty(teamId)) teamId = player.TeamId;
        if (string.IsNullOrEmpty(teamId) || DataTeams.Get(teamId) is not { } team) return;

        var run = Read(tournament, player, team.Id);
        var (who, club, awards) = (Emails.Link(player), Emails.Link(team), run.Earlier + 1);
        var letter = run.Maps == 0 ? T($"{who} ({club}) is the MVP of {run.Name}.")
            : T(run.Maps, $"{who} ({club}) is the MVP of {run.Name}, with an EMTV rating of {run.Rating:0.00} and a K/D of {run.KillsToDeaths:0.00} on 1 map.",
                $"{who} ({club}) is the MVP of {run.Name}, with an EMTV rating of {run.Rating:0.00} and a K/D of {run.KillsToDeaths:0.00} over {run.Maps} maps.");
        letter += " " + (awards == 1 ? T("It is their first MVP award.") : T(awards, "They now have 1 MVP award.", $"They now have {awards} MVP awards."));
        var from = EmailAuthorFactory.CreateNews(NewsSource.EMTV);
        from.Address = "mvp@emtv.gg"; // The game's own is for the top 20.
        EmailCards.Send(Plugin.Id, Card, JsonSerializer.Serialize(run), T($"MVP of {run.Name}: {run.Nick}"), letter, from);
    }

    private static MvpRun Read(DataTournament tournament, DataPlayer player, string team)
    {
        var played = new List<DataMatch>();
        foreach (var id in tournament.MatchIdList)
            if (MatchStorage.Get(id) is { IsMatchOver: true } match && match.Type is not (TypeMatch.TRAINING or TypeMatch.QUALIFICATION) && (match.Team1Id == team || match.Team2Id == team))
                played.Add(match);

        var total = new PlayerStats();
        var matches = new List<MvpMatch>();
        foreach (var match in played.OrderBy(m => m.Date.Ticks))
        {
            var (rival, won, lost) = match.Team1Id == team ? (match.Team2Id, match.Team1Score, match.Team2Score) : (match.Team1Id, match.Team2Score, match.Team1Score);
            var maps = new List<MvpMap>();
            foreach (var map in match.MapStats.Snapshot())
            {
                if (!map._playerStats.TryGetValue(player.Id, out var record) || record == null) continue;
                var stats = PlayerStats.Of(record);
                if (stats.Rounds == 0) continue;
                total += stats;
                maps.Add(new($"{map.Map}", map.GetTeamScore(team), map.GetTeamScore(rival), stats.Kills, stats.Deaths, Math.Round(stats.Rating, 2), map.GetMvpPlayerId() == player.Id));
            }
            matches.Add(new(match.Id, match.Type, rival, won, lost, match.MVPId == player.Id, maps));
        }

        var year = tournament.DateEnd.Year;
        var awards = Honours.Of(player.Id).Where(h => h.Kind == HonourKind.Mvp).ToList();
        var thisOne = awards.FindIndex(h => h.Tournament == tournament.Name && h.Year == year);
        if (thisOne >= 0) awards.RemoveAt(thisOne);
        return new(tournament.Name, tournament.LogoKey ?? "", tournament.Tier, year, player.Id, player.Nick, team, tournament.FinalList.Snapshot().Any(p => p.Place == 1 && p.TeamId == team),
            awards.Where(h => h.Tournament != "").Take(2).Select(h => h.Tournament.Contains($"{h.Year}") ? h.Tournament : $"{h.Tournament} {h.Year}").ToList(), awards.Count,
            total.Maps, total.Kills, total.Deaths, Math.Round(total.Rating, 2), Math.Round(total.DamagePerRound, 3), Math.Round(total.Kast, 5), matches);
    }
}
