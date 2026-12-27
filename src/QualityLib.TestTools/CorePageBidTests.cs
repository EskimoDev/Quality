using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Bids above twice the players' value, which only Quality's page can send.</summary>
internal static partial class CorePageTests
{
    internal static void RegisterBids()
    {
        CoreTests.Test("page, the chance up to 6 times for a top 32 club whose core breaks", () => Chances(true));
        CoreTests.Test("page, the chance up to 6 times for another club", () => Chances(false));
        CoreTests.Test("page, the budget at 4 times", HighBudget);
        CoreTests.Test("page, a price too large for the game", TooLarge);
        CoreTests.Test("page, a sale at 4 times", HighSale);
        CoreTests.Test("page, a bid at 4 times after loading, switched off", HighLoaded);
        CoreTests.Test("page, no more than twice with the option off", StaysAtTwo);
    }

    private static Slider PriceSlider => Part("Core price")?.GetComponent<Slider>() ?? throw new TestFailed("there is no slider");

    /// <summary>Moves the slider up from its start until the page names this price.</summary>
    private static IEnumerable<Wait> PutPrice(float times)
    {
        var words = FormattableString.Invariant($", {times:0.00} times");
        for (var step = 0; ; step++)
        {
            Check(step <= PriceSlider.maxValue, $"the slider has no step for {times} times their value");
            PriceSlider.value = step;
            if (Text("Price").Contains(words)) break;
        }
        yield return Wait.Pause(0.2f);
    }

    private static Il2CppSystem.Collections.Generic.List<DataPlayer> ListOf(IEnumerable<DataPlayer> players)
    {
        var list = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
        foreach (var player in players) list.Add(player);
        return list;
    }

    private static int PriceAt(IEnumerable<DataPlayer> players, float times) =>
        RosterBuyout.CalculatePrice(ListOf(players).Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>(), times);

    /// <summary>The game's own chance, asked without Quality.</summary>
    private static int GameChance(DataTeam seller, IEnumerable<DataPlayer> players, float times) => RosterBuyoutWillingness.Estimate(seller,
        ListOf(players).Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<DataPlayer>>(), times, GlobalValues.DataTeam).Percent;

    private static int ShownChance() => Page!.GetComponentsInChildren<TMP_Text>().Select(t => Regex.Match(t.text, @"^(\d+)%, ")).Where(m => m.Success)
        .Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(-1).First();

    private static int ShownPoints() => Page!.GetComponentsInChildren<TMP_Text>().Where(t => t.name == "Points" || t.transform.parent?.name == "Points").Sum(t => int.Parse(t.text));

    private static IEnumerable<Wait> Chances(bool breaksCore)
    {
        var (seller, five) = CoreTests.Target(fits: t => StandingsCore.IsTop32(t) == breaksCore);
        var three = five.Take(3).ToList();
        var twice = GameChance(seller, three, 2f);
        SkipIf(breaksCore && (GameChance(seller, three, 1f), twice) != (5, 35), "these three aren't the core of a top 32 club for the game");
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(three)) yield return wait;
        var last = 0;
        foreach (var (times, ofCore) in new[] { (1f, 5), (1.5f, 20), (2f, 35), (3f, 47), (4f, 58), (5f, 66), (6f, 70) })
        {
            foreach (var wait in PutPrice(times)) yield return wait;
            var shown = ShownChance();
            if (times <= 2f) Same(GameChance(seller, three, times), shown, $"the chance at {times} times, as in the game");
            if (breaksCore) Same(ofCore, shown, $"the chance at {times} times");
            else if (times > 2f && twice >= 70) Same(twice, shown, $"the chance at {times} times, which was high enough at 2");
            Check(shown >= last, $"the chance falls from {last}% to {shown}% at {times} times");
            Same(shown, ShownPoints(), $"the sum of the points at {times} times");
            last = shown;
        }
        Same(Math.Max(70, twice), last, "the chance at 6 times");
        Same(PriceSlider.maxValue, PriceSlider.value, "the end of the slider");
    }

    private static IEnumerable<Wait> HighBudget()
    {
        var (seller, five) = CoreTests.Target();
        var price = PriceAt(five.Take(3), 4f);
        DataFinances.TransferBudget = price - 1;
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(five.Take(3))) yield return wait;
        foreach (var wait in PutPrice(4f)) yield return wait;
        Check(!Send.interactable && Text("Notice").Contains(FormattableString.Invariant($"${price:N0}")), "a bid $1 above the budget can be sent, or the page doesn't name its price");
        foreach (var wait in PutPrice(3f)) yield return wait;
        Check(Send.interactable, "a bid within the budget can't be sent");
    }

    /// <summary>The seller has so much already that three times the value is the most the game's sums can take.</summary>
    private static IEnumerable<Wait> TooLarge()
    {
        var (seller, five) = CoreTests.Target();
        var before = seller.TransferBudget;
        try
        {
            seller.TransferBudget = 2_000_000_000 - 3 * PriceAt(five.Take(3), 1f);
            foreach (var wait in Open(seller)) yield return wait;
            foreach (var wait in Pick(five.Take(3))) yield return wait;
            PriceSlider.value = PriceSlider.maxValue;
            yield return Wait.Pause(0.2f);
            Check(Text("Price").Contains(", 3.00 times"), $"the slider doesn't end at 3 times: {Text("Price")}");
        }
        finally { seller.TransferBudget = before; }
    }

    private static IEnumerable<Wait> BidAtFour(DataTeam seller, List<DataPlayer> three)
    {
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(three)) yield return wait;
        foreach (var wait in PutPrice(4f)) yield return wait;
        var shown = ShownChance();
        foreach (var wait in SendBid()) yield return wait;
        var offer = RosterBuyout.Pending();
        Same((PriceAt(three, 4f), shown), (offer.Price, offer.WillingnessPercent), "the price and the chance in the game's bid");
        Check(Page!.GetComponentsInChildren<TMP_Text>().Any(t => t.text == FormattableString.Invariant($"${offer.Price:N0}")), "the page of the open bid doesn't show its price");
    }

    private static IEnumerable<Wait> HighSale()
    {
        var (seller, five) = CoreTests.Target();
        var three = five.Take(3).ToList();
        foreach (var wait in BidAtFour(seller, three)) yield return wait;
        var offer = RosterBuyout.Pending();
        var (price, ours, theirs) = (offer.Price, DataFinances.TransferBudget, seller.TransferBudget);
        CoreTests.Confirm(CoreTests.Letter(offer));
        CoreTests.Sold(offer, three);
        Same((ours - price, theirs + price), (DataFinances.TransferBudget, seller.TransferBudget), "your transfer budget and the seller's after the sale");
    }

    private static IEnumerable<Wait> HighLoaded()
    {
        var (seller, five) = CoreTests.Target();
        foreach (var wait in BidAtFour(seller, five.Take(3).ToList())) yield return wait;
        var offer = RosterBuyout.Pending();
        var (id, sent) = (offer.Id, (offer.Price, offer.WillingnessPercent));
        Set(Mod, CoreTests.Core, false);
        Same(sent, (offer.Price, offer.WillingnessPercent), "the price and the chance once the option is off");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        offer = DataOffers.GetRosterBuyout(id) ?? throw new TestFailed("the game lost the bid");
        Same(sent, (offer.Price, offer.WillingnessPercent), "the price and the chance after loading");
    }

    private static IEnumerable<Wait> StaysAtTwo()
    {
        var (seller, five) = CoreTests.Target();
        var three = five.Take(3).ToList();
        Set(Mod, CoreTests.Core, false);
        var offer = Bid(seller, three); // From the game's window.
        Same((PriceAt(three, RosterBuyout.PriceMultiplier), GameChance(seller, three, RosterBuyout.PriceMultiplier)), (offer.Price, offer.WillingnessPercent), "the game's own bid");
        Check(RosterBuyout.Withdraw(offer), "the bid can't be withdrawn");

        offer = RosterBuyouts.Send(seller, three, 6f) ?? throw new TestFailed("the bid didn't go out"); // As another mod would.
        PopupCreator.Instance._offerSendedPopup.gameObject.SetActive(false);
        Same((PriceAt(three, 2f), GameChance(seller, three, 2f)), (offer.Price, offer.WillingnessPercent), "a bid without a chance of its own");
        yield break;
    }
}
