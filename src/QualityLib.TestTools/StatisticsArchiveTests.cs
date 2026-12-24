using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>
/// The file with the tournaments of finished years. The clean career is usually in its first year, so most of these move the date past New Year.
/// The results still come from the game.
/// </summary>
internal static class StatisticsArchiveTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("statistics file: a year is the same as from the game", Mod, SameAsTheGame);
        Tests.Register("statistics file: a watched map found later", Mod, WatchedMapFound);
        Tests.Register("statistics file: an older save and a damaged file", Mod, OlderSaveAndDamagedFile, fresh: true);
        Tests.Register("statistics file: the game leaves a kept year closed", Mod, StaysClosed, fresh: true);
        Tests.Register("statistics: this year is ready before anyone asks", Mod, ReadyAhead);
    }

    private static readonly JsonSerializerOptions Format = new() { IncludeFields = true };
    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static string FilePath => Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), CareerFile.Folder, "eskimodev.qualitylib.statistics.json");
    private static StatsQuestion Whole(int year) => new(new(year, 1, 1), new(year, 12, 31));
    private static StatisticsArchive.Kept OnDisk(string file) => JsonSerializer.Deserialize<StatisticsArchive.Kept>(File.ReadAllBytes(file), Format)!;

    /// <summary>As if the mod had been there for longer than a year, so that no more watched maps can turn up.</summary>
    private static void LookedBack() =>
        (LibraryData.Now.WatchedMaps.Averages, LibraryData.Now.WatchedMaps.LookedBackTo) = (WatchedMaps.Averages, new(Today.Year - 2, 1, 1));

    /// <summary>Runs something in February of the next year, where this one is over. It gets this year and the real day. Everything is put back afterwards.</summary>
    private static IEnumerable<Wait> NextYear(Func<int, long, IEnumerable<Wait>> run)
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        var (now, year, watched) = (GlobalValues.CurrentDate.Ticks, Today.Year, LibraryData.Now.WatchedMaps);
        var before = (watched.Averages, watched.LookedBackTo);
        try
        {
            GlobalValues.CurrentDate = new(new DateTime(year + 1, 2, 1).Ticks);
            LookedBack();
            Statistics.Forget();
            foreach (var wait in run(year, now)) yield return wait;
        }
        finally
        {
            GlobalValues.CurrentDate = new(now);
            (watched.Averages, watched.LookedBackTo) = before;
            Statistics.Forget();
        }
    }

    /// <summary>Saves on the day the career is really on.</summary>
    private static void Save(long day)
    {
        var moved = GlobalValues.CurrentDate.Ticks;
        GlobalValues.CurrentDate = new(day);
        try { BuiltInCommands.SaveNow(); }
        finally { GlobalValues.CurrentDate = new(moved); }
    }

    // Without rating times rounds, which has fewer decimals here.
    private static string Counts(PlayerStats stats) => string.Join(",", stats.Pack().Split(',').Where((_, i) => i != 11));

    private static string Text(PlayerLine line) => $"{Counts(line.Stats)} {line.MapsWon} {line.Headshots} {line.MapMvps} {line.Events} {line.TeamId}";

    private static string Text(TeamLine line) =>
        $"{Counts(line.Players)} {line.Events} {line.Titles} {line.Attack} {line.Defence} {line.Pistols} {string.Join(" ", line.ByMap.OrderBy(m => m.Key).Select(m => $"{m.Key} {m.Value}"))}";

    private static string Text(PlayerEvent played) =>
        $"{played.TournamentId} {played.Name} {played.LogoKey} {played.Tier} {played.IsLan} {played.End.Ticks} {played.IsOver} {played.Place} {played.IsMvp} {Text(played.Line)}";

    private static Dictionary<string, string> EventsOf(StatsAnswer answer, StatsQuestion question) =>
        answer.Players.Keys.ToDictionary(id => id, id => string.Join("\n", Statistics.EventsOf(id, question).Select(Text)));

    private static IEnumerable<Wait> SameAsTheGame()
    {
        foreach (var wait in NextYear(Compare)) yield return wait;

        IEnumerable<Wait> Compare(int year, long day)
        {
            var question = Whole(year);
            StatisticsArchive.Forget(year);
            LibraryData.Now.WatchedMaps.LookedBackTo = new(year, 12, 1);
            foreach (var wait in StatisticsTests.Complete(question, _ => { })) yield return wait;
            Check(StatisticsArchive.Of(year) == null, "a year was kept while watched maps could still turn up");

            LookedBack();
            Statistics.Forget();
            var game = default(StatsAnswer)!;
            foreach (var wait in StatisticsTests.Complete(question, answer => game = answer)) yield return wait;
            var gameEvents = EventsOf(game, question);
            Check(game.Players.Count >= 10, $"only {game.Players.Count} players this year");
            Check(StatisticsArchive.Of(year) != null, "the finished year was not kept");
            Save(day);

            // Exactly what a later start of the game would get.
            var read = OnDisk(FilePath).Years[year];
            StatisticsArchive.Now.Years[year] = read;
            Statistics.Forget();
            var file = default(StatsAnswer)!;
            foreach (var wait in StatisticsTests.Complete(question, answer => file = answer)) yield return wait;
            Same((game.Players.Count, game.Teams.Count, game.Events, game.Maps), (file.Players.Count, file.Teams.Count, file.Events, file.Maps), "players, teams, tournaments and maps");
            foreach (var (id, line) in game.Players)
            {
                Same(Text(line), Text(file.Players[id]), "the numbers of a player");
                Check(Math.Abs(line.Stats.Rating - file.Players[id].Stats.Rating) < 0.000001, $"a rating is {file.Players[id].Stats.Rating} instead of {line.Stats.Rating}");
            }
            foreach (var (id, line) in game.Teams)
            {
                Same(Text(line), Text(file.Teams[id]), "the numbers of a team");
                Check(Math.Abs(line.Players.Rating - file.Teams[id].Players.Rating) < 0.000001, $"a team's rating is {file.Teams[id].Players.Rating} instead of {line.Players.Rating}");
            }
            foreach (var (id, events) in EventsOf(file, question)) Same(gameEvents[id], events, "the tournaments of a player");

            // A name that is only in the file shows that the year came from there.
            foreach (var tournament in read.Events) tournament.Name = "From the file";
            Statistics.Forget();
            foreach (var wait in StatisticsTests.Complete(question, _ => { })) yield return wait;
            Check(Statistics.EventsOf(game.Players.Keys.First(), question).All(e => e.Name == "From the file"), "a kept year was read from the game again");
            StatisticsArchive.Forget(year);
        }
    }

    private static IEnumerable<Wait> WatchedMapFound()
    {
        foreach (var wait in NextYear(Find)) yield return wait;

        IEnumerable<Wait> Find(int year, long day)
        {
            var question = Whole(year);
            StatisticsArchive.Forget(year);
            var before = default(StatsAnswer)!;
            foreach (var wait in StatisticsTests.Complete(question, answer => before = answer)) yield return wait;
            Check(StatisticsArchive.Of(year) != null, "the finished year was not kept");

            var (id, line) = before.Players.OrderByDescending(p => p.Value.Stats.Rounds).First();
            var totals = Ratings.Tournaments(new(year, 1, 1), new(year, 12, 31)).Where(t => t.PlayersStats.ContainsKey(id)).Select(t => t.PlayersStats[id].Stats).Where(t => t != null).ToList();
            var match = MatchStorage.GetByDateRange(new(new DateTime(year, 1, 1).Ticks), new(new DateTime(year, 12, 31).Ticks), null).Snapshot().FirstOrDefault(m => totals.Any(t => t.HasMatch(m.Id)));
            Check(match != null, "none of the player's matches was found");

            const double change = 10;
            var watched = LibraryData.Now.WatchedMaps;
            var known = watched.Changes.TryGetValue(id, out var matches);
            if (!known) watched.Changes[id] = matches = new();
            var old = matches!.GetValueOrDefault(match!.Id);
            try
            {
                matches[match.Id] = old + change;
                watched.LookedBackTo = watched.LookedBackTo.AddMonths(-1); // What looking back a month further does.
                Statistics.Forget();
                var after = default(StatsAnswer)!;
                foreach (var wait in StatisticsTests.Complete(question, answer => after = answer)) yield return wait;
                var (expected, actual) = (line.Stats.Rating + change / line.Stats.Rounds, after.Players[id].Stats.Rating);
                Check(Math.Abs(expected - actual) < 0.000001, $"the rating is {actual} instead of {expected}, so the watched map is missing");
            }
            finally
            {
                if (!known) watched.Changes.Remove(id);
                else if (old == 0) matches.Remove(match.Id);
                else matches[match.Id] = old;
                StatisticsArchive.Forget(year);
            }
        }
    }

    private static IEnumerable<Wait> OlderSaveAndDamagedFile()
    {
        var (slot, file, played) = (SlotController.CurrentSlot, FilePath, Today.Year);
        foreach (var wait in NextYear(ReadAndSave)) yield return wait;
        Check(OnDisk(file).Years.ContainsKey(played), "the finished year is not in the file");

        // The save is from before New Year, so its year still has to end. One from before that stays.
        foreach (var wait in BuiltInCommands.Load(slot, () =>
        {
            var kept = OnDisk(file);
            kept.Years[played - 1] = kept.Years[played];
            File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes(kept, Format));
        })) yield return wait;
        Same((played - 1).ToString(), string.Join(",", StatisticsArchive.Now.Years.Keys), "the years kept after going back to an older save");
        BuiltInCommands.SaveNow();
        Check(!OnDisk(file).Years.ContainsKey(played), "a year that isn't over is still in the file");

        Errors.Take();
        Check(!File.Exists(file + ".unreadable"), "an old copy of the damaged file is already there");
        foreach (var wait in BuiltInCommands.Load(slot, () => File.WriteAllText(file, "{ \"Version\": 1, "))) yield return wait;
        Check(!StatisticsArchive.Now.Years.ContainsKey(played), "a year came out of a file that can't be read");
        Check(File.Exists(file + ".unreadable"), "the damaged file was not kept");
        Same(1, Errors.Take().Count, "errors logged");
        foreach (var wait in NextYear(ReadAndSave)) yield return wait;
        Check(OnDisk(file).Years.ContainsKey(played), "the damaged file was not made again");

        foreach (var wait in FinishClean(() => Check(!StatisticsArchive.Now.Years.ContainsKey(played), "a year of another career was kept"))) yield return wait;

        IEnumerable<Wait> ReadAndSave(int year, long day)
        {
            foreach (var wait in StatisticsTests.Complete(Whole(year), answer => Check(answer.Players.Count >= 10, $"only {answer.Players.Count} players this year"))) yield return wait;
            Save(day);
        }
    }

    private static IEnumerable<Wait> StaysClosed()
    {
        var (slot, last) = (SlotController.CurrentSlot, Today.Year - 1);
        SkipIf(last < Statistics.FirstYear, "this career has no past year");
        SkipIf(Today < new DateTime(last + 1, 2, 1), "last year can still get results");
        LookedBack();
        Statistics.Forget();
        var before = default(StatsAnswer)!;
        foreach (var wait in StatisticsTests.Complete(Whole(last), answer => before = answer)) yield return wait;
        Check(StatisticsArchive.Of(last) != null, "last year was not kept");
        BuiltInCommands.SaveNow();

        foreach (var wait in BuiltInCommands.Load(slot)) yield return wait;
        SkipIf(IsOpen(), "the game has opened last year by itself");
        var after = default(StatsAnswer)!;
        foreach (var wait in StatisticsTests.Complete(Whole(last), answer => after = answer)) yield return wait;
        Same((before.Players.Count, before.Events), (after.Players.Count, after.Events), "players and tournaments of last year");
        Check(!IsOpen(), "the game opened last year although it is kept");
        foreach (var wait in FinishClean(() => { })) yield return wait;

        bool IsOpen() => DataTournaments.Instance._chunks.ContainsKey(DataTournaments.Instance.ChunkKeyPolicy.GetKey(new Il2CppSystem.DateTime(new DateTime(last, 6, 1).Ticks)));
    }

    private static IEnumerable<Wait> ReadyAhead()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        Statistics.Forget();
        Check(!Statistics.IsComplete(Today.Year), "this year was still there after forgetting it");
        yield return Wait.Until(() => Statistics.IsComplete(Today.Year), "this year to be added up without a question", 20f);
        Check(Statistics.In(new(new(Today.Year, 1, 1), Today)).Players.Count >= 10, "there are fewer than ten players this year");
    }
}
