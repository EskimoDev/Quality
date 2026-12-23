using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib.TestTools;

internal static class StatsCommands
{
    private static IEnumerable<Wait> OpenTournament(string[] a)
    {
        var today = GlobalValues.CurrentDate;
        var tournament = Ratings.Tournaments(new DateTime(today.Year, 1, 1), new DateTime(today.Ticks)).LastOrDefault(t => t.Name.StartsWith(a[0], StringComparison.OrdinalIgnoreCase));
        if (tournament == null) TestCommands.Fail($"no tournament this year is called {a[0]}");
        GamePages.OpenTournament(tournament!);
        yield return Wait.Pause(1f);
        if (a.Length < 2) yield break;
        BuiltInCommands.Active<TournamentWindow>()[0].ShowStatistics();
        yield return Wait.Pause(0.5f);
        var statistics = BuiltInCommands.Active<TournamentStatisticsView>()[0];
        if (a[1] == "teams") statistics.ShowTeams(); else statistics.ShowPlayers();
        yield return Wait.Pause(1f);
    }

    internal static void Register()
    {
        TestCommands.Register("seasons", "Reads every past year, then shows a player's seasons and how far back the club's ranking goes.", _ => PastSeasons());
        TestCommands.Register("years", "Times how long it takes to add up every tournament of each year.", _ =>
        {
            for (var year = 2025; year <= GlobalValues.CurrentDate.Year; year++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var tournaments = Ratings.Tournaments(new(year, 1, 1), new(year, 12, 31)).ToList(); var read = watch.ElapsedMilliseconds; watch.Restart();
                var players = Ratings.InTournaments(new(year, 1, 1), new(year, 12, 31)); 
                TestCommands.Print($"{year}: {tournaments.Count} tournaments read in {read} ms, {players.Count} players added up in {watch.ElapsedMilliseconds} ms, {PlayerOfYearEngine.Instance._topHistory.Count} years of top 20");
            }
            var honours = 0; var watch2 = System.Diagnostics.Stopwatch.StartNew(); var with = 0;
            foreach (var stats in PlayerStatsDatabase.List.Cast<Il2CppSystem.Collections.Generic.List<EntityStats>>().Snapshot()) { var n = stats._careerHonours?.Count ?? 0; honours += n; if (n > 0) with++; }
            TestCommands.Print($"{honours} honours of {with} players in {watch2.ElapsedMilliseconds} ms");
        });
        TestCommands.Register("chunks", "Times how long the game needs to read each month of tournaments, matches and maps.", _ =>
        {
            var today = new DateTime(GlobalValues.CurrentDate.Ticks);
            for (var month = new DateTime(today.Year, 1, 1); month <= today; month = month.AddMonths(1))
            {
                var (from, to) = (new Il2CppSystem.DateTime(month.Ticks), new Il2CppSystem.DateTime(month.AddMonths(1).AddDays(-1).Ticks));
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var tournaments = DataTournaments.GetByDateRange(from, to, null).Count; var a1 = watch.ElapsedMilliseconds; watch.Restart();
                var matches = MatchStorage.GetByDateRange(from, to, null).Count; var a2 = watch.ElapsedMilliseconds; watch.Restart();
                var maps = MapStatsStorage.GetByDateRange(from, to, null).Count;
                TestCommands.Print($"{month:MMM}: {tournaments} tournaments {a1} ms, {matches} matches {a2} ms, {maps} maps {watch.ElapsedMilliseconds} ms");
            }
        });
        TestCommands.Register("tournament", "tournament <start of its name> [players|teams]: opens the newest tournament with this name, or its statistics.", OpenTournament);
        TestCommands.Register("mvps", "Has the game pick the MVP of each big tournament this year again, with its own rating and with ours, and lists the year's top 5.", _ =>
        {
            var today = GlobalValues.CurrentDate;
            var ours = Ratings.OnGamePages;
            try
            {
                foreach (var tournament in Ratings.Tournaments(new DateTime(today.Year, 1, 1), new DateTime(today.Ticks)).Where(t => t.State == TournamentState.Finished && t.Tier is TournamentType.Major or TournamentType.T1))
                {
                    var (before, picks) = (tournament.MVPId, new List<string>());
                    foreach (var on in new[] { false, true })
                    {
                        Ratings.OnGamePages = on;
                        tournament.MVPId = null;
                        tournament.ChooseTournamentMVP();
                        var id = tournament.MVPId;
                        picks.Add(string.IsNullOrEmpty(id) || !tournament.PlayersStats.TryGetValue(id, out var part) ? "nobody"
                            : $"{(on ? "ours" : "game")} {DataPlayers.Get(id)?.Nick} {PlayerStats.Of(part.Stats, id).Rating:0.00} (game's {part.Stats.CurrentImpactRating.Value:0.00})");
                    }
                    TestCommands.Print($"{tournament.Name}: MVP {DataPlayers.Get(before)?.Nick}; {string.Join("; ", picks)}");
                }
                foreach (var on in new[] { false, true })
                {
                    Ratings.OnGamePages = on;
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var scores = new List<(string, float)>();
                    foreach (var score in PlayerOfYearEngine.ComputeScores(PlayerOfYearEngine.DefaultYearData(today.Year))) scores.Add((score.Key, score.Value.Points));
                    TestCommands.Print($"top 5 of the year, {(on ? "ours" : "game")}, {watch.ElapsedMilliseconds} ms: {string.Join(", ", scores.OrderByDescending(x => x.Item2).Take(5).Select(x => $"{DataPlayers.Get(x.Item1)?.Nick} {x.Item2:0}"))}");
                }
            }
            finally { Ratings.OnGamePages = ours; }
        });
        TestCommands.Register("top", "top [all]: the best players this year in tier 1 tournaments and Majors, or in all of them, by our rating and with the game's.", a =>
        {
            var today = GlobalValues.CurrentDate;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var players = Ratings.InTournaments(new DateTime(today.Year, 1, 1), new DateTime(today.Ticks), t => a.Length > 0 || t.Tier is TournamentType.Major or TournamentType.T1);
            TestCommands.Print($"{players.Count} players in {watch.ElapsedMilliseconds} ms");
            var ranked = players.Where(p => p.Value.Maps >= 10).OrderByDescending(p => p.Value.Rating).ToList();
            if (ranked.Count == 0) return;
            foreach (var (id, s) in ranked.Take(12).Concat(ranked.TakeLast(3)))
                TestCommands.Print(FormattableString.Invariant($"{s.Rating:0.00} {DataPlayers.Get(id)?.Nick}, {s.Maps} maps, {s.KillsPerRound:0.00}/{s.DeathsPerRound:0.00}, {s.DamagePerRound:0.0}, {s.Kast:P0}; career in the game {PlayerStatsDatabase.Get(id)?.OverAll?.CurrentImpactRating?.Value:0.00}"));
            var ratings = ranked.Select(p => p.Value.Rating).ToList();
            TestCommands.Print(FormattableString.Invariant($"{ratings.Count} with 10 maps: average {ratings.Average():0.000}, best {ratings[0]:0.00}, 20th {ratings.ElementAtOrDefault(19):0.00}, middle {ratings[ratings.Count / 2]:0.00}, last {ratings[^1]:0.00}"));
        });
        TestCommands.Register("stats", "stats [days]: the averages of every map played in the last days, for tuning ratings.", a =>
        {
            var today = GlobalValues.CurrentDate;
            var maps = MapStatsStorage.GetByDateRange(today.AddDays(a.Length > 0 ? -int.Parse(a[0]) : -30), today, null).Snapshot();
            TestCommands.Print($"{maps.Count} maps up to {today:d}");
            foreach (var live in new[] { false, true })
            {
                var rows = new List<(PlayerStats S, float Game)>();
                MapRatingPatch.Keeping++; // So that the game's own rating is asked, not ours.
                foreach (var map in maps) foreach (var player in map._playerStats) if (player.Value.CountsAsLiveSim == live && player.Value.RoundCount > 0) rows.Add((PlayerStats.Of(player.Value), player.Value.GetImpactRating()));
                MapRatingPatch.Keeping--;
                if (rows.Count == 0) continue;
                void Row(string name, Func<PlayerStats, double> of)
                {
                    var v = rows.Select(r => of(r.S)).OrderBy(x => x).ToList(); var mean = v.Average();
                    TestCommands.Print($"{(live ? "watched" : "skipped")} {name}: mean {mean:0.000} sd {Math.Sqrt(v.Average(x => (x - mean) * (x - mean))):0.000} p5 {v[v.Count / 20]:0.000} p50 {v[v.Count / 2]:0.000} p95 {v[v.Count * 19 / 20]:0.000}");
                }
                Row("KPR", s => (double)s.Kills / s.Rounds); Row("DPR", s => (double)s.Deaths / s.Rounds); Row("APR", s => (double)s.Assists / s.Rounds);
                Row("ADR", s => (double)s.Damage / s.Rounds); Row("KAST", s => (double)s.KastRounds / s.Rounds); Row("opening", s => (double)s.OpeningKills / s.Rounds);
                Row("opening deaths", s => (double)s.OpeningDeaths / s.Rounds); Row("multi", s => (double)s.MultiKillRounds / s.Rounds); Row("clutch", s => (double)s.ClutchesWon / s.Rounds); Row("rounds", s => s.Rounds);
                var g = rows.Select(r => (double)r.Game).OrderBy(x => x).ToList();
                var o = rows.Select(r => r.S.Rating).OrderBy(x => x).ToList();
                TestCommands.Print($"our rating: mean {o.Average():0.000} p5 {o[o.Count / 20]:0.00} p50 {o[o.Count / 2]:0.00} p95 {o[o.Count * 19 / 20]:0.00} max {o[^1]:0.00}");
                var (mo, mg) = (rows.Average(r => r.S.Rating), rows.Average(r => (double)r.Game));
                var (both, own, game) = (rows.Average(r => (r.S.Rating - mo) * (r.Game - mg)), rows.Average(r => (r.S.Rating - mo) * (r.S.Rating - mo)), rows.Average(r => (r.Game - mg) * (r.Game - mg)));
                TestCommands.Print($"ours = {mo:0.000} + {both / game:0.000} x (game's - {mg:0.000}), correlation {both / Math.Sqrt(own * game):0.000}");
                TestCommands.Print($"game's rating: mean {g.Average():0.000} p5 {g[g.Count / 20]:0.00} p50 {g[g.Count / 2]:0.00} p95 {g[g.Count * 19 / 20]:0.00} max {g[^1]:0.00}; {rows.Count} players");
            }
        });
    }

    private static IEnumerable<Wait> PastSeasons()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        _ = Seasons.Years; // Asking is what starts it.
        yield return Wait.Until(() => Seasons.AllRead, "past years to be read", 60f);
        TestCommands.Print($"{string.Join(" ", Seasons.Years)} read in {watch.Elapsed.TotalSeconds:0.0} s");
        foreach (var player in GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Take(2))
            foreach (var season in Seasons.Of(player.Id))
                TestCommands.Print($"{player.Nick} {season.Year}: {season.All.Rating:0.00} in {season.All.Maps} maps, {season.Big.Maps} big, for {string.Join(", ", season.Teams.Select(t => DataTeams.Get(t)?.Name ?? t))}");
        var history = Rankings.LongHistory(GlobalValues.DataTeam);
        TestCommands.Print($"ranking: {history.Count} months from {history[0].Month:MMM yyyy}, places {string.Join(" ", history.Select(h => h.Place))}");
    }
}
