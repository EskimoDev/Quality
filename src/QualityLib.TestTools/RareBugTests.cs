using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Things that only go wrong at an unlucky moment: closing the game right after a match, a file that is in use, an academy that is gone.</summary>
internal static class RareBugTests
{
    private const string Mod = "eskimodev.quality";
    private static readonly CareerData<Note> Data = new(Plugin.Id + ".rare");

    public sealed class Note { public long Day { get; set; } }

    internal static void Register()
    {
        Tests.BuiltIn("rare: a watched match counts after closing right away", Mod, ClosedAfterMatch, fresh: true);
        Tests.BuiltIn("rare: a closed academy leaves no one on the club's roster", Mod, ClosedAcademy, fresh: true);
        Tests.BuiltIn("rare: a backup is restored whole or not at all", Mod, HeldBackup, fresh: true);
        Tests.BuiltIn("rare: a failed save before closing asks first", Mod, FailedSaveOnQuit, fresh: true);
    }

    /// <summary>The game is really asked to close, and stopped after every other part has let it. The save fails because its file is in use.</summary>
    private static IEnumerable<Wait> FailedSaveOnQuit()
    {
        const string Again = "Save and close the game", Keep = "Go back to the career", Anyway = "Close the game anyway";
        var slot = SlotController.CurrentSlot;
        var career = Path.Combine(BackupStorage.GetSlotPath(slot), "SlotData.mpack");
        FileStream Hold() => new(career, FileMode.Open, FileAccess.Read, FileShare.None);
        static bool IsAsked() => Active<Button>().Any(b => b.name == Again);
        static long Today() => new DateTime(GlobalValues.CurrentDate.Ticks).Date.Ticks;

        Set(Mod, "Speed:FewerAutosaves", true);
        var closing = 0;
        Il2CppSystem.Func<bool> stop = (Func<bool>)(() => { closing++; return false; });
        Application.wantsToQuit += stop; // Unity asks in order and stops at the first no, so this one is only asked when the game would close.
        IEnumerable<Wait> CloseAndFail()
        {
            Application.Quit();
            var before = closing;
            yield return Wait.Until(() => IsAsked() || closing > before, "the question after a save that failed", 20f);
            Check(closing == before, "the game closes without a word although the save failed");
        }

        try
        {
            foreach (var wait in AutosaveTests.OmitOne()) yield return wait;
            var saved = Today();
            Data.Value.Day = saved;
            Check(AutosaveTests.SavedDay(slot) < saved, "the game already saved the test day");
            using (Hold())
            {
                foreach (var wait in CloseAndFail()) yield return wait;
                Press(Keep);
                yield return Wait.Pause(0.5f);
                Check(!IsAsked() && closing == 0, "the game doesn't stay open after choosing to keep playing");
                foreach (var wait in CloseAndFail()) yield return wait;
            }
            Press(Again);
            yield return Wait.Until(() => closing == 1, "the game to close after a save that worked", 20f);
            Check(!IsAsked(), "the question is still there after a save that worked");
            Same(saved, AutosaveTests.SavedDay(slot), "the day in the save after trying again");
            Check(File.ReadAllText(Data.FilePath).Contains($"\"Day\": {saved}"), "a mod's data is missing from the save after trying again");

            // Both ways to leave without the save.
            foreach (var byButton in new[] { true, false })
            {
                foreach (var wait in AutosaveTests.OmitOne()) yield return wait;
                var before = closing;
                using (Hold())
                {
                    foreach (var wait in CloseAndFail()) yield return wait;
                    if (byButton) Press(Anyway);
                    else
                    {
                        yield return Wait.Pause(1.2f);
                        Application.Quit();
                    }
                    yield return Wait.Until(() => closing > before, byButton ? "the game to close without saving" : "the game to close when asked again", 5f);
                }
                Check(!IsAsked(), "the question is still there while the game closes");
                Check(AutosaveTests.SavedDay(slot) < Today(), "the day was saved although its file was in use");
            }

            SaveNow();
            Set(Mod, "Speed:FewerAutosaves", false);
            var last = closing;
            using (Hold())
            {
                Application.Quit();
                yield return Wait.Until(() => closing > last, "the game to close with the option off", 5f);
            }
            Check(!IsAsked(), "the game asks with the option off");
            Check(Errors.Take().All(e => e.Contains("[AutoSave]")), "something else than the save failed");
        }
        finally
        {
            Application.wantsToQuit -= stop;
            ModMenu.Close();
        }
    }

    private static Dictionary<string, string> Files(string slot) => Directory.GetFiles(BackupStorage.GetSlotPath(slot), "*", SearchOption.AllDirectories)
        .ToDictionary(path => path, path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));

    /// <summary>Another program reads a mod's file in a way that lets others write to it, but not replace it.</summary>
    private static IEnumerable<Wait> HeldBackup()
    {
        const string Backup = "quality-rare";
        var (slot, file) = (SlotController.CurrentSlot, Data.FilePath);
        var money = Situation.Budget(BudgetType.UNALLOCATED);
        Data.Value.Day = 1;
        SaveNow();
        BackupStorage.Create(Backup, BackupType.Manual, slot, GlobalValues.CurrentDate, "Quality test");
        Career.AddMoney(BudgetType.UNALLOCATED, 7000);
        Data.Value.Day = 2;
        SaveNow();

        var before = Files(slot);
        bool restored;
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) restored = SlotController.Restore(slot, Backup);
        var after = Files(slot);
        Same(before.Count, after.Count, "files in the career after a backup that couldn't be restored");
        foreach (var (path, hash) in before) Check(after.GetValueOrDefault(path) == hash, $"{Path.GetFileName(path)} changed, although the backup couldn't be restored");
        Check(!restored, "the game says that the backup was restored");
        yield return Wait.Until(() => Active<TMP_Text>().Any(t => t.text.Contains(Path.GetFileName(file))), "the message about the file that is in use", 5f);

        foreach (var wait in Load(slot, () => Check(SlotController.Restore(slot, Backup), "the backup could not be restored with the file free again"))) yield return wait;
        Same(1L, Data.Value.Day, "the mod's data after going back to the backup");
        Same(money, Situation.Budget(BudgetType.UNALLOCATED), "the money after going back to the backup");
    }

    /// <summary>One player signed for the academy and one for the main squad, both gone again before the academy closes.</summary>
    private static IEnumerable<Wait> ClosedAcademy()
    {
        var (club, academy) = (GlobalValues.DataTeam, Experiments.Academy());
        var signed = Experiments.Players().Where(p => p.Age < 24 && p.TeamId != club.Id && p.TeamId != academy.Id && !ContractEngine.IsOnLoan(p)).Take(2).ToList();
        var (young, main) = (signed[0], signed[1]);
        using var past = new ErsHistoryTests.PastYears(club, Experiments.Rivals().First(t => t.Id != club.Id && t.Id != academy.Id));
        var (joined, left) = (new DateTime(past.First + 1, 3, 10), new DateTime(past.First + 1, 9, 20));
        RosterTests.On(joined, () =>
        {
            ContractEngine.CreateNewContractPlayer(new ContractOffer(GlobalValues.CurrentDate, 24, young, club.Id, 1000, 0, TypeContract.FULLTIME, 0) { TeamOutput = young.TeamId ?? "", ToAcademy = true });
            Same(academy.Id, young.TeamId, "the team of the player signed for the academy");
            RosterTests.Sign(main, club);
        });
        RosterTests.On(left, () =>
        {
            foreach (var player in signed) ContractEngine.Instance.EndContract(player, false, DepartureReason.ReleasedByClub);
        });
        try
        {
            foreach (var wait in RosterTests.Open(club)) yield return wait;
            Check(RosterTests.RowOf(young) == null, "a player of the academy is on the club's roster");
            RosterTests.SameDays(main, "Bar", (joined, left));

            Career.AddMoney(BudgetType.OPERATIONAL, 10_000_000);
            Check(FinancesEventEngine.Instance.CloseOwnAcademy() && club.GetAcademyTeam() == null, "the game didn't close the academy");
            foreach (var wait in RosterTests.Open(club)) yield return wait;
            Check(RosterTests.RowOf(young) == null, "a player of the closed academy is on the roster of the club, where they never played");
            RosterTests.SameDays(main, "Bar", (joined, left));
        }
        finally { GamePages.Open("home"); }
    }

    /// <summary>The game saves at the end of a match in the same frame, before mods hear of the result.</summary>
    private static IEnumerable<Wait> ClosedAfterMatch()
    {
        DataTournament tournament = null!;
        foreach (var wait in StatsTests.Played(t => tournament = t)) yield return wait;
        var place = tournament.Id; // The objects are others after loading.
        var rival = Experiments.Rivals().First(t => !DataTeam.IsOwnedByUser(t) && !MatchesEngine.CannotFieldFive(t)).Id;
        var player = GlobalValues.DataTeam.GetMainSquadPlayers()[0].Id;

        Play(watched: true);
        var uncorrected = Total();
        SaveNow();
        yield return Wait.Pause(0.1f);
        var right = Total();
        Check(Math.Abs(right - uncorrected) > 0.1, "a watched match is rated like a skipped one, so this test can't tell them apart");
        foreach (var when in new[] { "after closing the game right after the match", "after loading once more" })
        {
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
            Near(right, when);
            SaveNow();
        }

        Play(watched: false);
        var skipped = Total();
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Near(skipped, "after closing the game right after a skipped match");

        // The rating shown for the career, times rounds, so that one match among many still stands out.
        double Total() => PlayerStats.Of(PlayerStatsDatabase.Get(player).OverAll, player) is var stats ? stats.Rating * stats.Rounds : 0;

        void Near(double expected, string when) => Check(Math.Abs(expected - Total()) < 0.01, $"the player's rating times rounds is {Total():0.00} and not {expected:0.00} {when}");

        void Play(bool watched)
        {
            var match = new DataMatch
            {
                Id = $"quality-rare-{Guid.NewGuid():N}", TournamentId = place, Team1Id = GlobalValues.TeamId, Team2Id = rival,
                SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, Date = GlobalValues.CurrentDate,
            };
            MatchStorage.Add(match);
            MatchesEngine.Instance.AutoGenerateMatch(match, MatchesEngine.ForceSeries(match, true));
            if (watched)
                foreach (var map in match.MapStats.Snapshot())
                    foreach (var record in map._playerStats) record.Value.SetLiveSim(true);
            match.IsMatchOver = true;
            MatchesEngine.Instance.RecordMatchResults(match);
        }
    }
}
