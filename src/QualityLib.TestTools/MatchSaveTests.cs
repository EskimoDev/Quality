using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static QualityLib.TestTools.AutosaveTests;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class MatchSaveTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        foreach (var fewer in new[] { false, true })
        foreach (var one in new[] { false, true })
        {
            var settings = $"match option {(one ? "on" : "off")}, fewer autosaves {(fewer ? "on" : "off")}";
            Tests.BuiltIn($"native: one save per match, watched, {settings}", Mod,
                () => WithinStep(Watched(one, fewer), "the watched match test", 55f), fresh: true);
            Tests.BuiltIn($"native: one save per match, skip, {settings}", Mod,
                () => WithinStep(Skip(one, fewer), "the skip match test", 55f), fresh: true);
        }
        Tests.BuiltIn("native: one save per match keeps both writes after a save failure", Mod,
            () => WithinStep(Skip(one: true, fewer: true, failFirst: true), "the match after a failed save test", 55f), fresh: true);
    }

    internal static void Options(bool one, bool fewer)
    {
        Set(Mod, "Speed:OneSavePerMatch", one);
        Set(Mod, "Speed:FewerAutosaves", fewer);
    }

    internal static DataMatch ScheduledMatch()
    {
        var rival = DataTeams.ERSTable().Snapshot().First(t => !DataTeam.IsOwnedByUser(t) && !MatchesEngine.CannotFieldFive(t));
        var tournament = new DataTournament
        {
            Id = $"quality-match-save-{Guid.NewGuid():N}", Name = "Test match", DateEnd = GlobalValues.CurrentDate,
            State = TournamentState.Finished, Tier = TournamentType.T2,
        };
        var match = new DataMatch(GlobalValues.DataTeam, rival, tournament, TypeMatch.GROUP, SeriesType.Bo1, GlobalValues.CurrentDate)
        {
            Id = $"quality-match-{Guid.NewGuid():N}",
        };
        tournament.MatchIdList.Add(match.Id);
        DataTournaments.Add(tournament);
        MatchStorage.Add(match);
        GlobalValues.TodayMatches.Insert(0, match);
        return match;
    }

    private static (bool Over, int First, int Second, int Maps) Result(DataMatch match) =>
        (match.IsMatchOver, match.Team1Score, match.Team2Score, match.MapStatsIds.Count);

    internal static IEnumerable<Wait> StartWatched(DataMatch match)
    {
        GlobalValues.CurrentMatch = match;
        MatchesEngine.PrepareSquadsForMatch(match);
        PopupCreator.Instance._debugMatch.StartSimulation();
        yield return Wait.Until(() => !WorldHandover.InProgress && SceneController.Instance?.CurrentState == GameState.Simulating,
            "the watched match scene", 12f);
        yield return WriterIdle();
    }

    /// <summary>Returns before the first map. The managing scene's MatchesEngine.Start settles the abandoned match itself.</summary>
    internal static IEnumerable<Wait> LeaveWatched()
    {
        SceneController.Instance.LoadScene(GameState.Managing, null);
        yield return Wait.Until(() => InCareer && !WorldHandover.InProgress && GlobalValues.CurrentMatch == null, "the abandoned match result", 12f);
        yield return WriterIdle();
        foreach (var result in Active<WinLossPopup>()) result.gameObject.SetActive(false);
    }

    private static IEnumerable<Wait> Watched(bool one, bool fewer)
    {
        Options(one, fewer);
        var match = ScheduledMatch();
        var id = match.Id;
        var slot = SlotController.CurrentSlot;
        GlobalValues.CurrentMatch = null;
        SaveNow();

        var before = Writes();
        foreach (var wait in StartWatched(match)) yield return wait;
        var atStart = Writes() - before;
        // Read the disk state a quit here would reopen. Loading a career while the game is in the match would finish it.
        var startedOnDisk = SlotController.LoadSlot(slot).GlobalValuesData.CurrentMatch?.Id;

        foreach (var wait in LeaveWatched()) yield return wait;
        var total = Writes() - before;
        var played = Result(match);
        foreach (var wait in Load(slot)) yield return wait;
        var saved = MatchStorage.Get(id) is { } stored ? Result(stored) : default;
        yield return WriterIdle();
        foreach (var wait in RestoreBaseline(slot)) yield return wait;

        Same(one ? 0 : 1, atStart, "writes starting a watched match");
        Same(one ? null : id, startedOnDisk, "the match in the latest save while watching");
        Same(one ? 1 : 2, total, "writes from starting to ending the match");
        Check(played.Over && played.First + played.Second > 0, "the game did not settle the match");
        Same(played, saved, "the result after loading the career");
    }

    private static IEnumerable<Wait> Skip(bool one, bool fewer, bool failFirst = false)
    {
        Options(one, fewer);
        // The club is absent from the fixture's participant list. The game settles this match in CheckForEvents.
        var match = ScheduledMatch();
        var id = match.Id;
        var slot = SlotController.CurrentSlot;
        yield return WriterIdle();
        if (failFirst)
        {
            using (new FileStream(Path.Combine(BackupStorage.GetSlotPath(slot), "SlotData.mpack"), FileMode.Open, FileAccess.Read, FileShare.None))
                SaveNow();
            var errors = Errors.Take();
            Check(errors.Any(e => e.Contains("[AutoSave]")), "the game did not report the failed save");
        }
        var before = Writes();
        CalendarController.Instance.ClickContinue(true);
        yield return Wait.Until(() => CalendarController.Instance?.IsDayInProgress == false, "the skip to stop on the match", 10f);
        yield return WriterIdle();
        var total = Writes() - before;
        var played = Result(match);
        foreach (var result in Active<WinLossPopup>()) result.gameObject.SetActive(false);
        foreach (var wait in Load(slot)) yield return wait;
        var saved = MatchStorage.Get(id) is { } stored ? Result(stored) : default;
        yield return WriterIdle();
        foreach (var wait in RestoreBaseline(slot)) yield return wait;

        Same(one && !failFirst ? 1 : 2, total, "writes when an automatic result stops a skip");
        Check(played.Over && played.First + played.Second > 0, "the game did not settle the match during the skip");
        Same(played, saved, "the result after loading the career");
    }
}
