using System.Collections.Generic;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class ClubSaveTests
{
    internal static void Register()
    {
        Tests.BuiltIn("clubs change switch off before saving", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(SwitchOff), fresh: true);
        Tests.BuiltIn("clubs change quit after a move", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Deferred), fresh: true);
    }

    private static IEnumerable<Wait> SwitchOff()
    {
        JobsTests.Enable();
        SaveNow();
        var old = GlobalValues.TeamId;
        var next = ClubMoveTests.Free();
        var destination = next.Id;
        ClubMoveTests.Move(next);
        JobsTests.Enable(false);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Same(destination, GlobalValues.TeamId, "club after saving with Jobs off");
        var home = DataTeams.Get(old);
        JobsTests.Enable();
        JobsTests.Bid(home, false);
        JobsTests.Enable(false);
        JobsTests.Bid(home, true);
        foreach (var wait in TestCommands.Run("jobspage record pick " + old)) yield return wait;
    }

    private static IEnumerable<Wait> Deferred()
    {
        var slot = SlotController.CurrentSlot;
        MatchSaveTests.Options(one: false, fewer: false);
        foreach (var wait in AutosaveTests.Continue()) yield return wait;
        Same(AutosaveTests.Today().Ticks, AutosaveTests.SavedDay(slot), "Continue with Fewer autosaves off");
        MatchSaveTests.Options(one: false, fewer: true);
        foreach (var wait in AutosaveTests.OmitOne()) yield return wait;
        var saved = AutosaveTests.SavedDay(slot);
        Check(saved < AutosaveTests.Today().Ticks, "the day was already saved");
        var home = GlobalValues.DataTeam;
        ClubMoveTests.Move(ClubMoveTests.Free());
        Check(Autosaves.ForSave() is { } first && Autosaves.CanSaveOnQuit(first), "quit lost the omitted day after moving");

        // Check the quit decision without asking Unity to close the test game.
        ClubChangeTests.Interrupt(home);
        Check(Autosaves.ForSave() is { } second && !Autosaves.CanSaveOnQuit(second), "quit would try to save an interrupted move");
        SaveNow();
        Same(saved, AutosaveTests.SavedDay(slot), "day on disk after the interrupted move");
    }
}
