using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>"Make an offer" on Quality's Scouting page is grey exactly when the game's own menu refuses, and says why.</summary>
internal static class ScoutingReasonTests
{
    private const string Mod = "eskimodev.quality";
    private const float Calm = 0.4f;

    internal static void Register() =>
        Tests.BuiltIn("scouting page: why there can be no offer", Mod, () => LoanContractDateTests.WithCleanCareer(Reasons), fresh: true);

    private static IEnumerable<Wait> Reasons()
    {
        foreach (var wait in ScoutingPageTests.Open()) yield return wait;
        var player = ScoutingPageTests.ForAnOffer();
        foreach (var wait in ScoutingPageTests.Press($"Row {player.Id}")) yield return wait;
        Check(GameAllows(player) && Offer().GetComponentInChildren<Button>(true).interactable, "the button is grey although the game's menu allows an offer");

        foreach (var (bans, id) in new[] { (DataOffers.BanPlayers, player.Id), (DataOffers.BanTeams, player.TeamId) })
        {
            var ban = new BanList(id, GlobalValues.CurrentDate.AddDays(10));
            bans.Add(ban);
            try
            {
                foreach (var wait in Redraw()) yield return wait;
                Check(!GameAllows(player), "the game's menu still allows an offer, so this proves nothing");
                Check(!Offer().GetComponentInChildren<Button>(true).interactable, "the button isn't grey although the game's menu refuses");
                Same("Refusal cooldown", Offer().GetComponent<StatusTooltip>()?._statusText, "the reason under the mouse");
            }
            finally { bans.Remove(ban); }
            foreach (var wait in Redraw()) yield return wait;
            Check(GameAllows(player) && Offer().GetComponentInChildren<Button>(true).interactable, "the button stays grey after the cooldown");
        }
    }

    private static RectTransform Offer() => ScoutingPageTests.Part($"Step {ScoutingStep.Offer}");

    private static bool GameAllows(DataPlayer player) => UserContextMenuBuilder.BuildItems(player).Snapshot().Any(i => i.Label == "Menu_Transfer" && i.Enabled);

    private static IEnumerable<Wait> Redraw()
    {
        GameParts.Refresh(GamePart.Scouting);
        yield return Wait.Pause(Calm);
    }
}
