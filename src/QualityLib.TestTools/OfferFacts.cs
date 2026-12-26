using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.TestCommands;

namespace QualityLib.TestTools;

internal static class OfferFacts
{
    internal static IEnumerable<Wait> Run(string[] words)
    {
        if (!GamePages.IsOpen || GamePages.IsCovered()) throw new TestFailed("open a career and close any popups first");
        var name = string.Join(" ", words);
        var matches = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .Where(p => p.Id == name || string.Equals(p.Nick, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count != 1) throw new TestFailed(matches.Count == 0 ? "use offerfacts <nickname or player id>"
            : "more than one player, use an id from " + string.Join(", ", matches.Select(p => p.Id)));
        var player = matches[0];
        Print($"{player.Nick}  TransferCost = {player.TransferCost}, TransferMarketMath.EffectiveTransferCost = {TransferMarketMath.EffectiveTransferCost(player)}");
        GamePages.OpenPlayer(player);
        yield return Wait.Until(() => BuiltInCommands.Active<Player>().Any(p => p._player?.Id == player.Id), "the player's page", 5f);
        var page = BuiltInCommands.Active<Player>().First(p => p._player?.Id == player.Id);
        Print("PlayerOverview.Renew has no market value or price field.");

        page._contractButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(0f);
        Show("Contract", page._contract.Cast<UserContractWindow>()._wage, "UserContractWindow.Renew, MemberContract.Salary (wage only)");
        page._transferButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(0f);
        Show("Transfer", page._transfer.Cast<PlayerTransferWindow>()._priceTxt, "PlayerTransferWindow.Renew, TransferCost via StaticEngine.FormatNumber");

        // Fill a spare row so even a player outside the current filters goes through the game's own visibility check.
        var model = MainWindows._instance._scouting.Cast<ScoutingWindow>()._playerScouting.GetComponentInChildren<ScoutingRow>(true);
        var row = UnityEngine.Object.Instantiate(model, model.transform.parent);
        try
        {
            row.Init(player, ScoutingRow.GetScoutAbilityLevel());
            var source = !player.Contract.IsContract ? "no contract" : player.TeamId == GlobalValues.TeamId
                ? "TransferCost" : "SellingTeamWillingnessCalculator.GetEffectiveMarketRate";
            Show("Scouting", row._transferValue, $"ScoutingRow.Init, {source}, PlayerRowStrategy.Setup", true);
            Print($"Scouting sort and filter use PlayerScouting.GetDisplayPriceCached, uncached GetDisplayPrice = {PlayerScouting.GetDisplayPrice(player)} before hiding");
        }
        finally { UnityEngine.Object.DestroyImmediate(row.gameObject); }
    }

    private static void Show(string tab, TMP_Text field, string method, bool spare = false)
    {
        var text = !spare && !field.isActiveAndEnabled ? "no visible field" : field.text;
        Print($"{tab} shows {text} ({method}), " + (text.Contains('?') ? "hidden by the scout check" : "no scout blur"));
    }
}
