using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>Who led each official series, and facts written down quietly for later. Nothing is worked out for the time before.</summary>
internal static partial class PersonCharacter
{
    private static void AttachFacts()
    {
        GameEvents.TournamentFinished += tournament => ChangeSections(sections => AddTitles(sections, tournament));
        GameEvents.MatchStarting += Starting;
        DayAdvance.Before(Plugin.Id, _ => Change(book => WithSections(book, sections =>
        {
            if (sections.Talk is { } talk) talk.Evening = EveningOf(talk, Here(book), Today);
        })));
    }

    private static void Starting(DataMatch match)
    {
        try
        {
            Change(book => WithSections(book, sections =>
            {
                if (sections.Facts is not { } facts || facts.Started.Any(s => s.Id == match.Id)) return;
                var leader = Igl(GlobalValues.DataTeam)?.Id ?? "";
                facts.Started.Add(new()
                {
                    Id = match.Id, Day = Today, Chance = ChanceOf(match), Five = Starters(), Leader = leader,
                    Free = sections.Talk is not { } talk || !IsSwitch(talk, leader, Here(book)), Deal = sections.Talk is { } now ? LiveDeal(now)?.Id ?? "" : ""
                });
            }));
            Change(book => WithPart(book, AcademyName, sections => NoteStart(sections.Academy!, match)));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not write down the start of a series. {e}"); }
    }

    /// <summary>The game's own chance to win for your team, or -1 if the result won't come from that.</summary>
    private static float ChanceOf(DataMatch match)
    {
        try
        {
            if (QualityLib.Matches.OddsAreChanged(match)) return -1;
            var first = MatchesEngine.GetTeamOneSeriesChance(match);
            return !float.IsFinite(first) ? -1 : match.Team1Id == GlobalValues.TeamId ? first : 1 - first;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not read the chance to win. {e}");
            return -1;
        }
    }

    private static List<Series> StartedOn(Sections sections, int day) => sections.Facts?.Started.Where(s => s.Day == day).ToList() ?? new();

    /// <summary>Counts the last day once. Returns the series that started on it.</summary>
    private static List<Series> CountSeries(Sections sections)
    {
        if (sections.Facts is not { } facts || facts.Day == Today) return new();
        var started = StartedOn(sections, Today - 1);
        facts.Day = Today;
        foreach (var series in facts.Started.ToList())
        {
            var match = MatchStorage.Get(series.Id);
            if (match is not { IsMatchOver: true })
            {
                if (Today - series.Day > Week) facts.Started.Remove(series);
                continue;
            }
            facts.Started.Remove(series);
            if (match.ByTechicalIssue || match.MapStats.Snapshot().Count == 0) continue;
            facts.Led = facts.LedBy == series.Leader ? facts.Led + 1 : 1;
            facts.LedBy = series.Leader;
            foreach (var id in series.Five) facts.Starts.TryAdd(id, series.Day);
            // It has an error of its own and doesn't need the odds.
            if (Current is { } book) WithPart(book, AcademyName, all => CountTryout(all.Academy!, series, match));
            if (series.Chance < 0) continue;
            series.Won = match.WinnerId == GlobalValues.TeamId;
            facts.Series.Add(series);
            if (facts.Series.Count > KeptSeries) facts.Series.RemoveAt(0);
        }
        var now = Igl(GlobalValues.DataTeam)?.Id ?? "";
        if (now != facts.LedBy) (facts.LedBy, facts.Led) = (now, 0);
        CountMonth(facts);
        return started;
    }

    private static void CountMonth(FactSection facts)
    {
        var month = Date(Today).Year * Year + Date(Today).Month;
        if (facts.Monthly.ContainsKey(month)) return;
        var ratings = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Select(p => (p.Id, Rating: RatingEngine.GetRoleFreeRating(p)))
            .Where(p => float.IsFinite(p.Rating)).OrderByDescending(p => p.Rating).ToList();
        if (ratings.Count == 0) return;
        facts.Monthly.Add(month, new() { Ratings = ratings.ToDictionary(p => p.Id, p => p.Rating), Best = ratings[0].Id, Gap = ratings.Count > 1 ? ratings[0].Rating - ratings[1].Rating : 0 });
        foreach (var old in facts.Monthly.Keys.Where(m => m <= month - KeptMonths).ToList()) facts.Monthly.Remove(old);
    }

    private static void AddTitles(Sections sections, DataTournament tournament)
    {
        if (sections.Facts is not { } facts) return;
        var oldest = Date(Today).AddMonths(-KeptMonths).Ticks / TimeSpan.TicksPerDay;
        facts.Titles.RemoveAll(t => t.Day < oldest);
        if (!tournament.FinalList.Snapshot().Any(f => f.Place == 1 && f.TeamId == GlobalValues.TeamId)) return;
        foreach (var id in Starters())
            if (!facts.Titles.Exists(t => t.Player == id && t.Event == tournament.Id)) facts.Titles.Add(new() { Player = id, Event = tournament.Id, Day = Today });
    }
}
