using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Players and teams added up over any period and kind of tournament, compared with the game's own numbers.</summary>
internal static class StatisticsTests
{
    internal static void Register()
    {
        Tests.Register("statistics: this year against the game", "eskimodev.quality", ThisYear);
        Tests.Register("statistics: past years", "eskimodev.quality", PastYears);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    /// <summary>Asks until everything has been read.</summary>
    internal static IEnumerable<Wait> Complete(StatsQuestion question, Action<StatsAnswer> use)
    {
        Statistics.In(question);
        yield return Wait.Until(() => { Statistics.In(question); return !Statistics.IsReading; }, "the tournaments to be added up", 20f);
        use(Statistics.In(question));
    }

    private static IEnumerable<Wait> ThisYear()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        var year = new DateTime(Today.Year, 1, 1);
        var all = new Dictionary<EventTiers, StatsAnswer>();
        foreach (var tiers in new[] { EventTiers.All, EventTiers.Major, EventTiers.Tier1, EventTiers.Tier2, EventTiers.Tier3, EventTiers.Tier4, EventTiers.Big })
            foreach (var wait in Complete(new(year, Today) { Tiers = tiers }, answer => all[tiers] = answer)) yield return wait;
        var everything = all[EventTiers.All];
        Check(everything.Players.Count >= 10, $"only {everything.Players.Count} players this year");

        // Counted by hand from the game's tournaments.
        var tournaments = Ratings.Tournaments(year, Today).Where(t => t.PlayersStats.Count > 0).ToList();
        var id = everything.Players.OrderByDescending(p => p.Value.Stats.Maps).First().Key;
        int kills = 0, heads = 0, maps = 0, won = 0, big = 0, events = 0;
        foreach (var tournament in tournaments)
        {
            if (!tournament.PlayersStats.TryGetValue(id, out var part) || part?.Stats is not { MapPlayed: > 0 } total) continue;
            (kills, heads, maps, won, events) = (kills + total.Kills, heads + total.Headshots, maps + total.MapPlayed, won + total.GetOverallResults(ResultType.Win), events + 1);
            if (tournament.Tier is TournamentType.Major or TournamentType.T1) big += total.MapPlayed;
        }
        var line = everything.Players[id];
        Same((kills, heads, maps, won, events), (line.Stats.Kills, line.Headshots, line.Stats.Maps, line.MapsWon, line.Events), "kills, headshots, maps, maps won and tournaments");
        Same(big, all[EventTiers.Big].Players.GetValueOrDefault(id).Stats.Maps, "maps in big tournaments");
        Same(line.Stats.Maps, all.Where(a => a.Key is not (EventTiers.All or EventTiers.Big)).Sum(a => a.Value.Players.GetValueOrDefault(id).Stats.Maps), "maps of all kinds together");

        var list = Statistics.EventsOf(id, new(year, Today));
        Same(events, list.Count, "tournaments of the player");
        Check(list.Zip(list.Skip(1), (a, b) => a.End >= b.End).All(ok => ok), "the tournaments aren't newest first");

        var (team, teamLine) = everything.Teams.OrderByDescending(t => t.Value.Maps.Played).First();
        int teamMaps = 0, teamRounds = 0;
        foreach (var tournament in tournaments)
            if (tournament.TeamsStats.TryGetValue(team, out var part) && part?.Stats is { } total) (teamMaps, teamRounds) = (teamMaps + total.MapPlayed, teamRounds + total.RoundsPlayed);
        Same((teamMaps, teamRounds), (teamLine.Maps.Played, teamLine.Attack.Played + teamLine.Defence.Played), "maps and rounds of a team");
        Same(teamMaps * 2, teamLine.Pistols.Played, "pistol rounds, two on each map");
        Same(teamMaps * 5, teamLine.Players.Maps, "maps of a team's players");

        var (lan, online) = (default(StatsAnswer)!, default(StatsAnswer)!);
        foreach (var wait in Complete(new(year, Today) { Place = EventPlace.Lan }, answer => lan = answer)) yield return wait;
        foreach (var wait in Complete(new(year, Today) { Place = EventPlace.Online }, answer => online = answer)) yield return wait;
        Same(everything.Events, lan.Events + online.Events, "tournaments on LAN and online");
    }

    private static IEnumerable<Wait> PastYears()
    {
        var last = Today.Year - 1;
        if (last < Statistics.FirstYear) throw new TestSkipped("this career has no past year");
        var answer = default(StatsAnswer)!;
        var longest = 0f;
        Statistics.Forget();
        Statistics.In(new(new(last, 1, 1), new(last, 12, 31)));
        Check(Statistics.IsReading, "a past year was read at once, which holds up the game");
        while (Statistics.IsReading)
        {
            yield return Wait.Pause(0f);
            longest = Math.Max(longest, UnityEngine.Time.unscaledDeltaTime);
            Statistics.In(new(new(last, 1, 1), new(last, 12, 31)));
        }
        answer = Statistics.In(new(new(last, 1, 1), new(last, 12, 31)));
        TestCommands.Print($"the longest frame was {longest * 1000f:0} ms, for {answer.Events} tournaments and {answer.Players.Count} players");
        yield return Wait.Until(() => { Seasons.Of("", last); return Seasons.In(last).Count > 0; }, "the season to be read", 30f);
        // The seasons are read in another way. A tournament that was still being played at New Year counts for the year it ended in there.
        var same = Seasons.In(last).Count(s => answer.Players.TryGetValue(s.Key, out var line) && line.Stats.Maps == s.Value.All.Maps && Math.Abs(line.Stats.Rating - s.Value.All.Rating) < 0.005);
        Check(same >= Seasons.In(last).Count * 0.9, $"only {same} of {Seasons.In(last).Count} players have the same maps and rating as in the seasons");
    }
}
