using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class RetiringNoticeTests
{
    private const string Announced = "Has announced retirement";

    internal static void Register()
    {
        Tests.BuiltIn("native: retiring players in the transfer offer window", QualityLib.Plugin.Id, () => Restored(TransferWindow), fresh: true);
        Tests.BuiltIn("native: retiring players in the contract offer window", QualityLib.Plugin.Id, () => Restored(ContractWindow), fresh: true);
        Tests.BuiltIn("native: retiring players on their page", QualityLib.Plugin.Id, () => Restored(PlayerPage), fresh: true);
    }

    private static readonly List<Action> Undo = new();

    private static IEnumerable<Wait> Restored(Func<IEnumerable<Wait>> run)
    {
        try
        {
            foreach (var wait in run()) yield return wait;
        }
        finally
        {
            RetiringNotice.Enabled = true;
            PopupCreator.Instance._popupTransferOffer.gameObject.SetActive(false);
            PopupCreator.Instance._popupContractOffer.gameObject.SetActive(false);
            foreach (var undo in Undo) undo();
            Undo.Clear();
        }
    }

    private static DateTime LeaveDay => new DateTime(GlobalValues.CurrentDate.Ticks).Date.AddDays(75);
    private static string WithDay => $"{Announced}, retires on {LeaveDay.ToString("d MMM yyyy", Translations.Culture)}";

    /// <summary>Sets what the game sets when a player announces it. An early one leaves on the day, whatever the contract says.</summary>
    private static void Announce(DataPlayer player, bool early)
    {
        var (will, wasEarly, day) = (player.WillRetire, player.IsEarlyRetirement, player.RetirementLeaveDate);
        Undo.Add(() => (player.WillRetire, player.IsEarlyRetirement, player.RetirementLeaveDate) = (will, wasEarly, day));
        player.WillRetire = true;
        player.IsEarlyRetirement = early;
        player.RetirementLeaveDate = new(LeaveDay.Ticks);
    }

    private static DataPlayer[] ForSale(int count)
    {
        var players = Experiments.Players().Where(p => !p.Retired && !p.WillRetire && !ContractEngine.RefusesBidWindow(p)).Take(count).ToArray();
        Same(count, players.Length, "players the game lets you bid for");
        return players;
    }

    private static DataPlayer Own() => GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First();

    /// <summary>What the player can read about it anywhere in the window.</summary>
    private static string Lines(Component window) =>
        string.Join(" | ", window.GetComponentsInChildren<TMP_Text>().Where(t => t.text != null && t.text.Contains(Announced)).Select(t => t.text));

    private static IEnumerable<Wait> TransferWindow()
    {
        var players = ForSale(3);
        var (early, later, other) = (players[0], players[1], players[2]);
        Announce(early, early: true);
        Announce(later, early: false);
        Announce(Own(), early: true);
        var popup = PopupCreator.Instance._popupTransferOffer;

        void Open(DataPlayer player)
        {
            PopupCreator.Instance.ShowTransferOffer(player, null);
            Check(popup.gameObject.activeInHierarchy && popup._user?.Id == player.Id, "the game didn't open the transfer offer window");
        }

        Open(early);
        Same(WithDay, Lines(popup), "the line for a player who leaves early");
        yield return Wait.Pause(0.5f);
        IsReadable(popup, popup._feeTxt, popup._scoutRecomendation);
        Open(other);
        Same("", Lines(popup), "the line for the next player, who isn't retiring");
        Open(later);
        Same(Announced, Lines(popup), "the line for a player who plays out the contract");

        var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(20), 24, early, GlobalValues.TeamId, 0, 100_000, TypeContract.FULLTIME, 0);
        PopupCreator.Instance.ShowOfferForEditTransfer(new TransferOfferContent(offer));
        Same(WithDay, Lines(popup), "the line in a reply from the club");
        Same("100000", popup._feeTxt.text, "the fee in the reply");

        popup.InitForListing(Own(), null);
        Same("", Lines(popup), "the line while listing your own player");

        RetiringNotice.Enabled = false;
        Open(early);
        Same("", Lines(popup), "the line with the fix off");
    }

    private static IEnumerable<Wait> ContractWindow()
    {
        var players = ForSale(2);
        var (early, other) = (players[0], players[1]);
        var free = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().FirstOrDefault(p => string.IsNullOrEmpty(p.TeamId) && !p.Retired && !p.WillRetire);
        SkipIf(free == null, "there is no player without a club");
        if (BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey("eskimodev.quality"))
            Set("eskimodev.quality", "OfferPage", false); // Quality's page would take the game's window.
        Announce(early, early: true);
        Announce(free!, early: false);
        Announce(Own(), early: true);
        var popup = PopupCreator.Instance._popupContractOffer;

        void Open(DataPlayer player)
        {
            PopupCreator.Instance.ShowOffer(player);
            Check(popup.gameObject.activeInHierarchy && popup._user?.Id == player.Id, "the game didn't open the contract offer window");
        }

        Open(free!);
        Same(Announced, Lines(popup), "the line for a player without a club");
        yield return Wait.Pause(0.5f);
        IsReadable(popup, popup._wageTxt, popup._scout);
        Open(Own());
        Same("", Lines(popup), "the line for your own player");

        AfterTransfer(early);
        Same(WithDay, Lines(popup), "the line once the club has agreed");
        AfterTransfer(other);
        Same("", Lines(popup), "the line for the next player, who isn't retiring");

        RetiringNotice.Enabled = false;
        Open(free!);
        Same("", Lines(popup), "the line with the fix off");

        static void AfterTransfer(DataPlayer player) => PopupCreator.Instance.ShowOfferAfterTransfer(new TransferOfferContent(
            new ContractOffer(GlobalValues.CurrentDate.AddDays(20), 24, player, GlobalValues.TeamId, 0, 100_000, TypeContract.FULLTIME, 0)));
    }

    private static IEnumerable<Wait> PlayerPage()
    {
        var players = ForSale(2);
        Announce(players[0], early: true);
        foreach (var (player, on, expected) in new[] { (players[0], true, WithDay), (players[1], true, ""), (players[0], false, "") })
        {
            RetiringNotice.Enabled = on;
            GamePages.Open("home");
            yield return PageReady("home", 0.5f);
            GamePages.OpenPlayer(player);
            yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == player.Id), "the player's page", 5f);
            yield return Wait.Pause(0.5f);
            Same(expected, Lines(Active<Player>().First()._overview), $"the line on the page of {(player.WillRetire ? "a retiring" : "another")} player with the fix {(on ? "on" : "off")}");
        }
        GamePages.Open("home");
    }

    /// <summary>The line is on the screen, and not over the parts the player has to use.</summary>
    private static void IsReadable(Component window, params Component[] parts)
    {
        var line = window.GetComponentsInChildren<RectTransform>().Single(r => r.name == RetiringNotice.Name);
        var screen = window.GetComponentInParent<Canvas>().rootCanvas.GetComponent<RectTransform>();
        var place = Place(line);
        var all = screen.rect;
        Check(place.width > 0f && place.xMin >= all.xMin && place.xMax <= all.xMax && place.yMin >= all.yMin && place.yMax <= all.yMax, $"the line is off the screen: {place} in {all}");
        foreach (var part in parts) Check(!place.Overlaps(Place(part.GetComponent<RectTransform>())), $"the line covers {part.name}");

        Rect Place(RectTransform rect)
        {
            var low = screen.InverseTransformPoint(rect.TransformPoint(new Vector3(rect.rect.xMin, rect.rect.yMin, 0f)));
            var high = screen.InverseTransformPoint(rect.TransformPoint(new Vector3(rect.rect.xMax, rect.rect.yMax, 0f)));
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }
    }
}
