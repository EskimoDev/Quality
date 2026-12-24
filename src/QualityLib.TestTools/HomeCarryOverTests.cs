using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.HomeGridTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Loan watch for a player who updates, has nobody on loan yet, and then changes something on Home.</summary>
internal static class HomeCarryOverTests
{
    private const string Mod = "eskimodev.quality", Title = "Loan Watch";

    internal static void Register()
    {
        Tests.BuiltIn("home from before: loan watch without loans stays after a change", Mod, () => LoanAfterChange(true), fresh: true);
        Tests.BuiltIn("home from before: loan watch that was off stays off", Mod, () => LoanAfterChange(false), fresh: true);
    }

    private static RectTransform? Panel() => Named("QualityPanel").FirstOrDefault(r => IsSeen(r) && r.GetChild(1).GetComponent<TMP_Text>().text == Title);

    private static bool Says(string text) => Panel() is { } panel && panel.GetComponentsInChildren<TMP_Text>().Any(t => t.text == text);

    private static IEnumerable<Wait> LoanAfterChange(bool isOn)
    {
        SkipIf(GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Any(ContractEngine.IsOnLoan), "someone is on loan in this career already");
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Set(Mod, "LoanWatch", isOn);
        Set(Mod, "Home:Layout", ""); // As after an update.
        Set(Mod, "Home:Arranged", true);
        yield return Wait.Pause(0.2f);
        Check(HomeGrid.Layer != null, "Home isn't arranged");
        HomeGrid.Shown = 1;
        Same(isOn, Says("Nobody is on loan, at your club or from it."), "whether the panel is on the second page without loans");
        HomeGrid.Shown = 0;

        try
        {
            HomeEditor.ReadsMouse = false;
            HomePanels.Edit();
            yield return Wait.Pause(0.2f);
            var minus = Named("Minus").FirstOrDefault(r => r.parent.name == "Edit game.results") ?? throw new TestFailed("the results have no minus");
            minus.GetComponent<Button>().onClick.Invoke();
        }
        finally
        {
            HomeEditor.Close();
            HomeEditor.ReadsMouse = true;
        }
        Check(HomeGrid.Find("game.results") == null, "nothing was changed on Home, so this proves nothing");

        var (player, borrower, _) = LoanWatchTests.Cast();
        ComingUpTests.Lend(player, GlobalValues.DataTeam, borrower);
        Same(borrower.Id, player.TeamId, "where the player is on loan");
        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        HomeGrid.Shown = 1;
        yield return Wait.Pause(0.2f);
        Same(isOn, Says(player.Nick), "whether the player on loan is on the second page");
    }
}
