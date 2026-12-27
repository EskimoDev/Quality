using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>After a club's no to a bid for a core it takes no other for 60 days. The no comes from the game's own roll, at 0%.</summary>
internal static partial class CorePageTests
{
    private const string Refusals = "CoreRefusals";

    internal static void RegisterWait()
    {
        CoreTests.Test("wait, 59 days after a club's no but not 60", SixtyDays);
        CoreTests.Test("wait, another club is free", AnotherClub);
        CoreTests.Test("wait, a no while the day passes", OnARealDay);
        CoreTests.Test("wait, none after a withdrawal", () => NoWait((offer, _, _) => Check(RosterBuyout.Withdraw(offer), "the bid can't be withdrawn")));
        CoreTests.Test("wait, none after a player's no", () => NoWait(PlayerSaysNo));
        CoreTests.Test("wait, none after a bid the game ended", () => NoWait(GameEnds));
        CoreTests.Test("wait, none after a yes that was withdrawn", () => NoWait((offer, _, _) =>
        {
            CoreTests.Letter(offer);
            Check(RosterBuyout.Withdraw(offer), "the answered bid can't be withdrawn");
        }));
        CoreTests.Test("wait, none after a letter that ran out", () => NoWait((offer, _, _) =>
        {
            CoreTests.Letter(offer);
            offer.ReplyDate = GlobalValues.CurrentDate.AddDays(-60);
            RosterBuyout.TickDueReplies();
        }));
        CoreTests.Test("wait, kept by a save, and a file without it", SavedWait);
        CoreTests.Test("wait, an earlier save", EarlierSave);
        CoreTests.Test("wait, none with the option off", WaitOff);
    }

    /// <summary>The seller says no today, through the game's own roll.</summary>
    private static void TurnDown(RosterBuyoutOffer offer)
    {
        SkipIf(RosterBuyout.GetRefusal(offer) != RosterBuyoutRefusal.None, "the game would end this bid for another reason");
        offer.WillingnessPercent = 0;
        offer.ReplyDate = GlobalValues.CurrentDate;
        RosterBuyout.TickDueReplies();
        Check(!RosterBuyout.HasPending(), "the bid still waits after the seller's no");
    }

    private static IEnumerable<Wait> OpenWith(DataTeam seller, IEnumerable<DataPlayer> players)
    {
        foreach (var wait in Open(seller)) yield return wait;
        foreach (var wait in Pick(players)) yield return wait;
    }

    private static void GameAllows(DataTeam seller, List<DataPlayer> players)
    {
        var why = RosterBuyouts.GameSays(seller, players);
        SkipIf(why != null, $"the game itself refuses this bid: {why}");
    }

    private static void Closed(DataTeam seller, List<DataPlayer> players, DateTime until)
    {
        GameAllows(seller, players);
        Check(!Send.interactable, "a bid can be sent to a club that said no");
        Check(Text("Notice").Contains(FormattableString.Invariant($"{until:d MMMM yyyy}")), $"the page doesn't say from {until:d MMMM yyyy}: {Text("Notice")}");
        Check(RosterBuyouts.Send(seller, players, 1f) == null && !RosterBuyout.HasPending(), "a bid went out past the page"); // Asked again at the click.
    }

    private static void Free(DataTeam seller, List<DataPlayer> players)
    {
        GameAllows(seller, players);
        Check(Send.interactable, $"no bid can be sent: {(Part("Notice") == null ? "without a reason" : Text("Notice"))}");
    }

    /// <summary>Only the open page is drawn on the new day, as nothing else in the career has moved on.</summary>
    private static IEnumerable<Wait> OnDay(DateTime day)
    {
        GlobalValues.CurrentDate = new(day.Ticks);
        ModPages.All.Single(p => p.Name == Name).Refresh();
        yield return Shown();
    }

    private static IEnumerable<Wait> SixtyDays()
    {
        var (seller, five) = CoreTests.Target();
        var (three, day) = (five.Take(3).ToList(), CoreTests.Today);
        TurnDown(Bid(seller, three));
        foreach (var wait in OpenWith(seller, three)) yield return wait;
        Closed(seller, three, day.AddDays(60));
        foreach (var wait in PressButton("Send")) yield return wait;
        yield return Wait.Pause(0.3f);
        Check(!RosterBuyout.HasPending(), "a click on the grey button sent a bid");

        foreach (var wait in OnDay(day.AddDays(59))) yield return wait;
        Closed(seller, three, day.AddDays(60));
        foreach (var wait in OnDay(day.AddDays(60))) yield return wait;
        Free(seller, three);
        foreach (var wait in SendBid()) yield return wait;
        Same(seller.Id, RosterBuyout.Pending().SellerTeamId, "the seller of the bid after 60 days");

        DayAdvance.HasBegun();
        SaveNow();
        Same(0, SavedRefusals().Count, "refusals in the file once they are over");
    }

    private static IEnumerable<Wait> AnotherClub()
    {
        var (other, more) = CoreTests.Target();
        var (seller, five) = CoreTests.Target(except: other.Id);
        GlobalValues.DataTeam.ERS = 2 * Math.Max(seller.ERS, other.ERS); // Enough for the players of both.
        TurnDown(Bid(seller, five.Take(3)));
        foreach (var wait in OpenWith(other, more.Take(3))) yield return wait;
        Free(other, more.Take(3).ToList());
        foreach (var wait in OpenWith(seller, five.Take(3))) yield return wait;
        Closed(seller, five.Take(3).ToList(), CoreTests.Today.AddDays(60)); // So it was this club's no that counted.
    }

    private static IEnumerable<Wait> OnARealDay()
    {
        var (seller, five) = CoreTests.Target();
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "a match is waiting today");
        var three = five.Take(3).ToList();
        var offer = Bid(seller, three);
        offer.WillingnessPercent = 0;
        offer.ReplyDate = GlobalValues.CurrentDate.AddDays(1);
        DataTalks.Promises.Clear(); // NextDay puts back promises whose talks it ended.
        foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        SkipIf(RosterBuyout.HasPending(), "the seller's answer didn't come with the day");
        foreach (var wait in OpenWith(seller, three)) yield return wait;
        Closed(seller, three, CoreTests.Today.AddDays(60));
    }

    // No wait

    private static IEnumerable<Wait> NoWait(Action<RosterBuyoutOffer, DataTeam, List<DataPlayer>> end)
    {
        var (seller, five) = CoreTests.Target();
        var three = five.Take(3).ToList();
        end(Bid(seller, three), seller, five);
        Check(!RosterBuyout.HasPending(), "the bid still waits");
        GlobalValues.DataTeam.ERS = seller.ERS * 2;
        foreach (var wait in OpenWith(seller, three)) yield return wait;
        Free(seller, three);
        foreach (var wait in SendBid()) yield return wait;
    }

    private static void PlayerSaysNo(RosterBuyoutOffer offer, DataTeam seller, List<DataPlayer> five)
    {
        SkipIf(CoreTests.Place(five[0]) > 250, "no star at a club you can buy from");
        CoreTests.Weaken(seller);
        PlusPlaceTests.Days(1);
    }

    /// <summary>The bid is due, but one of them has a deal with another club. The game writes the same kind of email as after its roll.</summary>
    private static void GameEnds(RosterBuyoutOffer offer, DataTeam seller, List<DataPlayer> five)
    {
        var deal = PlusTests.Offer(five[2], Experiments.Rivals().First(t => t.Id != seller.Id && !t.IsAcademy).Id, 5);
        DataOffers.ContractTransfers.Add(deal);
        SkipIf(RosterBuyout.GetRefusal(offer) is RosterBuyoutRefusal.None or RosterBuyoutRefusal.NotWilling, "the game doesn't mind the other deal");
        offer.WillingnessPercent = 0;
        offer.ReplyDate = GlobalValues.CurrentDate;
        RosterBuyout.TickDueReplies();
        DataOffers.ContractTransfers.Remove(deal);
    }

    // The file

    private static JsonObject Book() => JsonNode.Parse(File.ReadAllText(PathHere))!.AsObject();
    private static JsonObject SavedRefusals() => Book()[Refusals]?.AsObject() ?? throw new TestFailed("the file has no list of refusals");

    private static (DataTeam Seller, List<DataPlayer> Players) Again(string seller, List<string> players) =>
        (DataTeams.Get(seller), players.Select(id => DataPlayers.Get(id)).ToList());

    private static IEnumerable<Wait> SavedWait()
    {
        var (seller, five) = CoreTests.Target();
        var three = five.Take(3).ToList();
        var (club, ids, until) = (seller.Id, three.Select(p => p.Id).ToList(), CoreTests.Today.AddDays(60));
        TurnDown(Bid(seller, three));
        PlusPlaceTests.Days(2);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        (seller, three) = Again(club, ids);
        PlusPlaceTests.Days(1);
        foreach (var wait in OpenWith(seller, three)) yield return wait;
        Closed(seller, three, until); // Still from the day of the answer.

        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () =>
        {
            var book = Book();
            Check(book.Remove(Refusals), "the file has no list of refusals to take out");
            File.WriteAllText(PathHere, book.ToJsonString());
        })) yield return wait;
        (seller, three) = Again(club, ids);
        foreach (var wait in OpenWith(seller, three)) yield return wait; // Only opens if Quality Plus could read the file.
        Free(seller, three);
    }

    private static IEnumerable<Wait> EarlierSave()
    {
        var (seller, five) = CoreTests.Target();
        var three = five.Take(3).ToList();
        var (club, ids) = (seller.Id, three.Select(p => p.Id).ToList());
        var offer = Bid(seller, three);
        SaveNow();
        TurnDown(offer);
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Check(RosterBuyout.Withdraw(RosterBuyout.Pending() ?? throw new TestFailed("the earlier save lost the bid")), "the bid can't be withdrawn");
        (seller, three) = Again(club, ids);
        foreach (var wait in OpenWith(seller, three)) yield return wait;
        Free(seller, three);
    }

    private static IEnumerable<Wait> WaitOff()
    {
        var (seller, five) = CoreTests.Target();
        var three = five.Take(3).ToList();
        Set(Mod, CoreTests.Core, false);
        TurnDown(Bid(seller, three));
        TurnDown(Bid(seller, three)); // The game takes the next one at once.
        Set(Mod, CoreTests.Core, true);
        foreach (var wait in OpenWith(seller, three)) yield return wait;
        Free(seller, three);

        TurnDown(Bid(seller, three));
        Check(RosterBuyouts.Send(seller, three, 1f) == null, "a bid went out during the wait");
        Set(Mod, CoreTests.Core, false);
        Bid(seller, three);
        Check(RosterBuyout.HasPending(), "the wait goes on with the option off");
    }
}
