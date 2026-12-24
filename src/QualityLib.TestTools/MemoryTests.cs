using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>
/// What stays in memory. A weak reference doesn't keep anything itself, so after a clean-up it shows whether something else still does. There is no
/// option for any of this, so there is nothing to turn off.
/// </summary>
internal static class MemoryTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("memory: a closed career is let go", Mod, ClosedCareer, fresh: true);
        Tests.BuiltIn("memory: finished tournaments are let go after New Year", Mod, LastYearsTournaments);
        Tests.BuiltIn("memory: the first year is not kept twice", Mod, FirstYearOnce);
        Tests.BuiltIn("memory: a comparison goes with its numbers", Mod, () => { CrowdGoes(); return Enumerable.Empty<Wait>(); });
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static string StillThere(IEnumerable<(string What, WeakReference Kept)> all)
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return string.Join(", ", all.Where(k => k.Kept.IsAlive).Select(k => k.What));
    }

    private static IEnumerable<Wait> ClosedCareer()
    {
        const string id = "quality-test-memory", name = "Kept in the file";
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        Set(Mod, "HltvStyle", true);
        GamePages.Open("squad");
        yield return PageReady("squad", 0.5f);
        Check(SquadSeasonPatch.Players.Count > 0, "no card on Squad has a rating");

        SeasonArchive.Now.Finishes[id] = new() { Name = name, End = new(Today.Year - 1, 6, 1) };
        SeasonArchive.Changed();
        var (slot, kept, left) = (SlotController.CurrentSlot, Fill(), "");
        SaveNow();
        foreach (var wait in Load(slot, () => left = StillThere(kept))) yield return wait;
        Same("", left, "what is still in memory in the main menu");
        Same(name, Seasons.KnownTournamentName(id, GlobalValues.TeamId), "the saved name after opening the career again");
        foreach (var wait in FinishClean(() => { })) yield return wait;
    }

    // In a function of its own, so that no variable of the test keeps anything.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<(string What, WeakReference Kept)> Fill()
    {
        Seasons.Forget(); // A page could still have the old ones.
        Ratings.Tournament.Forget();
        InDepth.Forget();
        return new()
        {
            ("the seasons of this year", new(Seasons.In(Seasons.ThisYear))),
            ("the players of a tournament", new(Ratings.Tournament.Of(FinishedTournament()))),
            ("the maps of this year", new(InDepth.Of(false))),
            ("the tournaments for Squad", new(AccessTools.Field(typeof(SquadSeasonPatch), "_tournaments").GetValue(null))),
            ("the library's data", new(LibraryData.Now)),
            ("the file of past seasons", new(SeasonArchive.Now)),
            ("the file of statistics", new(StatisticsArchive.Now)),
        };
    }

    private static DataTournament FinishedTournament() =>
        Ratings.Tournaments(Today.AddDays(-30), Today).First(t => t.State == TournamentState.Finished && t.PlayersStats.Count > 0);

    private static IEnumerable<Wait> LastYearsTournaments()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        var (now, tournament) = (GlobalValues.CurrentDate, FinishedTournament());
        Ratings.Tournament.Forget();
        try
        {
            var kept = Ask();
            Check(StillThere(kept) != "", "a finished tournament is added up again each time");
            GlobalValues.CurrentDate = new(new DateTime(Today.Year + 1, 1, 1).Ticks);
            Ask();
            Same("", StillThere(kept), "what is still in memory in the next year");
        }
        finally
        {
            GlobalValues.CurrentDate = now;
            Ratings.Tournament.Forget();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        List<(string What, WeakReference Kept)> Ask() => new() { ("the players of a tournament", new(Ratings.Tournament.Of(tournament))) };
    }

    private static IEnumerable<Wait> FirstYearOnce()
    {
        const string name = "memory";
        var (now, player) = (GlobalValues.CurrentDate, PlayerInDepthTests.Newcomer());
        try
        {
            PlayerInDepthTests.AddMatch(name, Today, player, MapType.Inferno, new PlayerInDepthTests.Round[] { new(Side.T, RoundType.Pistol, true, Kills: 1) });
            InDepth.Forget();
            // Each question reads on for a few milliseconds.
            for (var i = 0; i < 500 && Maps(wholeCareer: true) == 0; i++) { }
            Same((1, 1), (Maps(wholeCareer: true), Maps(wholeCareer: false)), "maps in the whole career and this year");
            Check(ReferenceEquals(InDepth.Of(wholeCareer: true), InDepth.Of(wholeCareer: false)), "the first year is in memory twice");

            GlobalValues.CurrentDate = new(new DateTime(Today.Year + 1, 1, 1).Ticks);
            Same((1, 0), (Maps(wholeCareer: true), Maps(wholeCareer: false)), "maps in the whole career and this year after New Year");
        }
        finally
        {
            GlobalValues.CurrentDate = now;
            PlayerInDepthTests.RemoveMatches(name); // Forgets what was read too.
        }
        yield break;

        int Maps(bool wholeCareer) => InDepth.Of(wholeCareer).TryGetValue(player.Id, out var depth) ? depth.All.Maps : 0;
    }

    /// <summary>The Statistics pages compare a player with everyone. That is part of Quality itself, so it is called by name.</summary>
    private static void CrowdGoes()
    {
        var of = AccessTools.Method(AccessTools.TypeByName("Quality.StatCrowd"), "Of") ?? throw new TestFailed("Quality has no StatCrowd.Of");
        Same("", StillThere(Compare()), "what is still in memory without a page that uses it");

        [MethodImpl(MethodImplOptions.NoInlining)]
        List<(string What, WeakReference Kept)> Compare()
        {
            var answer = new StatsAnswer(new Dictionary<string, PlayerLine>(), new Dictionary<string, TeamLine>(), 0, 0);
            var crowd = of.Invoke(null, new object[] { answer, 1 })!;
            Check(ReferenceEquals(crowd, of.Invoke(null, new object[] { answer, 1 })), "the same numbers are gone through twice");
            Check(!ReferenceEquals(crowd, of.Invoke(null, new object[] { answer, 2 })), "another number of maps gives the same players");
            return new() { ("the numbers", new(answer)), ("the comparison", new(crowd)) };
        }
    }
}
