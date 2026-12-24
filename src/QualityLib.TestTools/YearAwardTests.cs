using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The game makes the yearly top 20 itself here, with our rating of each map and with the same rating counted the long way.</summary>
internal static class YearAwardTests
{
    private static bool _patched, _longWay;

    internal static void Register() => Tests.Register("awards: the yearly top 20 stays the same", "eskimodev.quality", SameAwards, fresh: true);

    // Runs after the library's own patch, and puts the rating in its place that goes through every entry.
    private static void CountTheLongWay(MapRecord __instance, ref float __result)
    {
        if (_longWay) __result = (float)LongWay(__instance).Rated(__instance.CountsAsLiveSim).Rating;
    }

    private static PlayerStats LongWay(MapRecord map) =>
        Counted(map.RoundCount, map.Kills, map.Deaths, map.Assists, map.Damage, map.KASTCount, map.EntryStats, map._multiKillCounts, map._clutchStatsByType);

    private static PlayerStats LongWay(GameStats total) =>
        Counted(total.RoundsPlayed, total.Kills, total.Deaths, total.Assists, total.Damage, total.KASTCount, total.EntryStats, total._multiKillCounts, total._clutchStatsByType);

    private static PlayerStats Counted(int rounds, int kills, int deaths, int assists, int damage, int kast, KDStatsBySide? opening,
        Il2CppSystem.Collections.Generic.Dictionary<int, int>? multiKills, Il2CppSystem.Collections.Generic.Dictionary<int, ClutchStats>? clutches)
    {
        var (multi, won) = (0, 0);
        if (multiKills != null) foreach (var entry in multiKills) if (entry.Key >= 2) multi += entry.Value;
        if (clutches != null) foreach (var entry in clutches) won += entry.Value.Successes;
        return PlayerStats.Unpack($"1,{rounds},{kills},{deaths},{assists},{damage},{kast},{opening?.Kills ?? 0},0,{multi},{won},0");
    }

    private static string Numbers(PlayerStats s) =>
        $"{s.Rounds} rounds, {s.Kills}/{s.Deaths}/{s.Assists}, {s.Damage} damage, {s.KastRounds} KAST, {s.OpeningKills} opening, {s.MultiKillRounds} multi, {s.ClutchesWon} clutches";

    private static IEnumerable<Wait> SameAwards()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        if (!_patched)
        {
            new Harmony(Plugin.Id + ".awards").Patch(AccessTools.Method(typeof(MapRecord), nameof(MapRecord.GetImpactRating)),
                postfix: new HarmonyMethod(typeof(YearAwardTests), nameof(CountTheLongWay)) { priority = Priority.Last });
            _patched = true;
        }

        var (engine, watched, ours) = (PlayerOfYearEngine.Instance, LibraryData.Now.WatchedMaps, Ratings.OnGamePages);
        var before = (engine._frozenYear, engine._topIds, engine._emailsSent, engine._frozenScores, engine._topHistory);
        var changes = watched.Changes;
        var year = GlobalValues.CurrentDate.Year;
        var data = PlayerOfYearEngine.DefaultYearData(year);
        // The game rates everyone who played a round on a map of a tournament it knows.
        var records = new List<(string Match, string Player, MapRecord Record)>();
        foreach (var match in data.Matches.Snapshot())
        {
            if (string.IsNullOrEmpty(match.TournamentId) || !data.TournamentTiers.ContainsKey(match.TournamentId)) continue;
            foreach (var map in match.MapStats.Snapshot())
            {
                if (map?._playerStats == null) continue;
                foreach (var player in map._playerStats) if (player.Value.RoundCount > 0) records.Add((match.Id, player.Key, player.Value));
            }
        }
        Check(records.Count >= 100, $"only {records.Count} ratings this year");
        var live = records.Where(r => r.Match == records[0].Match).Select(r => (r.Match, r.Player, r.Record, Was: r.Record.IsLiveSim)).ToList();

        try
        {
            engine._topHistory = new(); // The game adds the year to this list, so the real one is put aside.
            var skipped = Compare("with skipped maps");
            // As if one match had been watched.
            watched.Changes = changes.ToDictionary(c => c.Key, c => new Dictionary<string, double>(c.Value));
            foreach (var (match, player, record, _) in live)
            {
                record.SetLiveSim(true);
                if (!watched.Changes.TryGetValue(player, out var matches)) watched.Changes[player] = matches = new();
                matches[match] = matches.GetValueOrDefault(match) + PlayerStats.WatchedChange(record);
            }
            Check(skipped != Compare("with a watched match"), "a watched match changes nothing, so this proves nothing about it");
        }
        finally
        {
            foreach (var (_, _, record, was) in live) record.SetLiveSim(was);
            watched.Changes = changes;
            _longWay = false;
            Ratings.OnGamePages = ours;
            (engine._frozenYear, engine._topIds, engine._emailsSent, engine._frozenScores, engine._topHistory) = before;
        }

        // Returns the awards with our rating.
        string Compare(string when)
        {
            foreach (var (_, player, record) in records) Same(Numbers(LongWay(record)), Numbers(PlayerStats.Of(record)), $"the numbers of {player} on a map {when}");
            foreach (var tournament in data.Tournaments.Snapshot())
                foreach (var (id, total) in RatingSwap.PlayersOf(tournament))
                {
                    if (total == null) continue;
                    Same(Numbers(LongWay(total)), Numbers(PlayerStats.Of(total, id)), $"the numbers of {id} in {tournament.Name} {when}");
                    Same(PlayerStats.Of(total, id).Rating, PlayerStats.RatingOf(total, id), $"the rating of {id} in {tournament.Name} {when}");
                }

            Ratings.OnGamePages = false;
            var off = Awards();
            Same(0, off.Rated, $"ratings of a map worked out for the awards with the option off {when}");

            Ratings.OnGamePages = true;
            var now = Awards();
            Same(records.Count, now.Rated, $"ratings of a map worked out for the awards {when}");
            _longWay = true;
            var expected = Awards();
            _longWay = false;

            var (old, lines) = (expected.Text.Split('\n'), now.Text.Split('\n'));
            Same(old.Length, lines.Length, $"lines in the awards {when}");
            for (var i = 0; i < old.Length; i++) Same(old[i], lines[i], $"line {i + 1} of the awards {when}");
            Check(now.Text != off.Text, $"our rating changes nothing in the awards {when}, so this proves nothing");
            TestCommands.Print($"awards {when}: {off.Time} ms with the option off, {now.Time} ms with it on, {now.Rated} ratings");
            return now.Text;
        }

        // What the game keeps for its emails, best first, and then the points of everyone.
        (string Text, int Rated, long Time) Awards()
        {
            var (rated, watch) = (MapRatingPatch.Rated, Stopwatch.StartNew());
            engine.FreezeTop(year);
            var time = watch.ElapsedMilliseconds;
            rated = MapRatingPatch.Rated - rated;
            var lines = new List<string>();
            foreach (var id in engine._topIds)
            {
                var score = engine._frozenScores[id];
                var matches = score.TopMatches == null ? "" : string.Join(" ", score.TopMatches.Snapshot().Select(m => $"{m.MatchId} {m.Kills}/{m.Deaths}"));
                lines.Add($"{id} {score.Points:R} {score.Kills}/{score.Deaths} {score.Maps} {score.Trophies} {score.TournamentMvps} {score.MatchMvps} {matches}");
            }
            Check(lines.Count > 0, "the game chose nobody");
            foreach (var score in PlayerOfYearEngine.ComputeScores(PlayerOfYearEngine.DefaultYearData(year))) lines.Add($"{score.Key} {score.Value.Points:R}");
            return (string.Join("\n", lines), rated, time);
        }
    }
}
