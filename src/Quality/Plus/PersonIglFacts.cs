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
            if (series.Chance < 0) continue;
            series.Won = match.WinnerId == GlobalValues.TeamId;
            facts.Series.Add(series);
            if (facts.Series.Count > KeptSeries) facts.Series.RemoveAt(0);
        }
        var now = Igl(GlobalValues.DataTeam)?.Id ?? "";
        if (now != facts.LedBy) (facts.LedBy, facts.Led) = (now, 0);
        CountMonth(facts);
        if (facts.PairsTo == 0 || Today - facts.PairsTo >= Week) CountPairs(facts);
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

    // The game keeps line-ups for 180 days. Only the days since the last time are read, and no match is opened.
    private static void CountPairs(FactSection facts)
    {
        if (DataStandings.Ledger?.Matches is not { } matches) return;
        var seen = new HashSet<string>();
        foreach (var row in matches.Snapshot())
        {
            var day = (int)(row.Date.Ticks / TimeSpan.TicksPerDay);
            if (day < facts.PairsTo || day >= Today || string.IsNullOrEmpty(row.TournamentId) || string.IsNullOrEmpty(row.MatchId) || !seen.Add(row.MatchId)) continue;
            foreach (var side in new[] { row.WinnerLineup, row.LoserLineup })
            {
                var five = side.Snapshot().Where(id => !string.IsNullOrEmpty(id)).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();
                for (var i = 0; i < five.Count; i++)
                    for (var j = i + 1; j < five.Count; j++)
                    {
                        var pair = $"{five[i]}|{five[j]}";
                        facts.Pairs[pair] = facts.Pairs.GetValueOrDefault(pair) + 1;
                    }
            }
        }
        facts.PairsTo = Today;
        foreach (var pair in facts.Pairs.Where(p => p.Value < FewestTogether).Select(p => p.Key).ToList())
        {
            var ids = pair.Split('|');
            if (ids.Length != 2 || DataPlayers.Get(ids[0]) is not { } one || DataPlayers.Get(ids[1]) is not { } other || string.IsNullOrEmpty(one.TeamId) || one.TeamId != other.TeamId)
                facts.Pairs.Remove(pair);
        }
    }

    private static void AddTitles(Sections sections, DataTournament tournament)
    {
        if (sections.Facts is not { } facts || !tournament.FinalList.Snapshot().Any(f => f.Place == 1 && f.TeamId == GlobalValues.TeamId)) return;
        foreach (var id in Starters())
            if (!facts.Titles.Exists(t => t.Player == id && t.Event == tournament.Id)) facts.Titles.Add(new() { Player = id, Event = tournament.Id, Day = Today });
    }
}
