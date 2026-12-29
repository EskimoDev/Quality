using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.DuoTests;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>QP Personality: a player follows a friend. One club may buy, the game moves the player, and the fee arrives once.</summary>
internal static class DuoSaleTests
{
    internal static void Register()
    {
        foreach (var off in new[] { false, true }) Test($"the clubs agree{(off ? ", then the part off" : "")}", () => Follows(off));
        foreach (var why in new[] { "no money", "a full squad", "too few players", "called off", "the friend is gone" }) Test($"the clubs talk, {why}", () => Stays(why));
        Test("the clubs agree on a later Monday", Later);
        foreach (var days in new[] { 179, 180 }) Test($"{days} days after coming with a core", () => FromCore(days));
        Test("stopped halfway through a sale", Halfway);
        Test("a sale in a file that is behind", Behind);
        Test("another club bids during the talks", OtherClub);
        Test("a loan to the friend's club is no sale", Lent);
        foreach (var falls in new[] { false, true }) Test($"loyal players after a sale{(falls ? " that falls through" : "")}", () => Loyal(falls));
    }

    private static List<ContractOffer> Deals(string id) => DataOffers.ContractTransfers.Snapshot().Where(o => o.UserId == id && o._isActiveNegolations).ToList();

    private static (string Stays, string Left, DataTeam Club) Asked()
    {
        var (left, stays) = Two(-1);
        // Enough players that two can go.
        foreach (var player in OfferWindowTests.Targets().Where(p => !ContractEngine.IsOnLoan(p) && p.MainRole != PlayerMainRole.AWPer).ToList())
        {
            if (GlobalValues.DataTeam.GetAllPlayers().Count >= 8) break;
            if (MarketBook.MayJoinByGender(player, GlobalValues.DataTeam) == MarketVerdict.Allowed) ContractEngine.CreateNewContractPlayer(PlusTests.Offer(player, GlobalValues.TeamId));
        }
        var club = Club(left, stays);
        Move(left, club);
        Days(1);
        Same(6, Mood(stays), "morale the morning after");
        return (stays, left, club);
    }

    /// <summary>Whole days, with the game's own look at the moves that are due.</summary>
    private static void UntilMoved(string id)
    {
        for (var i = 0; i < 14 && DataTeam.IsOwnedByUser(P(id).TeamId); i++)
        {
            Days(1);
            ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
            ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
        }
    }

    private static IEnumerable<Wait> Follows(bool off)
    {
        var (stays, _, club) = Asked();
        var id = club.Id;
        var (money, theirs, price) = (DataFinances.TransferBudget, club.TransferBudget, P(stays).TransferCost);
        Answer("Talk", stays);
        Answer("Talk", stays);
        var deal = Deals(stays).Single();
        Same((id, price), (deal.TeamInput, deal.TransferPrice), "the club and the fee in the deal");
        Check(!Offers.Pending.Any(o => o.Person.Id == stays), "another offer for the player");
        Same((money, theirs), (DataFinances.TransferBudget, club.TransferBudget), "both budgets before the move");
        foreach (var wait in LoadHere()) yield return wait;
        Same(1, Deals(stays).Count, "deals after loading");
        if (off) Set(Mod, "QPPersonality", false);
        UntilMoved(stays);
        Same(id, P(stays).TeamId, "the player's club");
        Same((money + price, theirs - price), (DataFinances.TransferBudget, DataTeams.Get(id).TransferBudget), "both budgets after the move");
        Days(3);
        Same(off ? 0 : 1, PlusPlaceTests.Mails(P(stays).Nick + " follows "), "letters about the move");
        Same(money + price, DataFinances.TransferBudget, "the fee came again");
    }

    private static IEnumerable<Wait> Stays(string why)
    {
        var (stays, left, club) = Asked();
        var id = club.Id;
        var money = DataFinances.TransferBudget;
        if (why == "no money") club.TransferBudget = 0;
        if (why == "too few players")
            foreach (var player in GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => p.Id != stays).Skip(4).ToList())
                ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired);
        if (why is "a full squad" or "the friend is gone")
            foreach (var player in OfferWindowTests.Targets().Where(p => p.TeamId != id && !ContractEngine.IsOnLoan(p)).ToList())
            {
                if (AiMarketRules.CommittedSquadSize(club, 1) > AiMarketRules.MaxFullSquadSize) break;
                ContractEngine.CreateNewContractPlayer(PlusTests.Offer(player, id));
            }
        Answer("Talk", stays);
        Same(why == "called off" ? 1 : 0, Deals(stays).Count, "deals after the click");
        if (why == "called off")
        {
            var deal = Deals(stays).Single();
            deal.IsActiveNegolations = false;
            DataOffers.ContractTransfers.Remove(deal);
            Days(1);
        }
        else if (why == "the friend is gone")
        {
            ContractEngine.Instance.EndContract(P(left), false, DepartureReason.ReleasedByClub);
            Days(1);
        }
        else
        {
            Days(28);
            Same(0, PlusPlaceTests.Mails(P(stays).Nick + " stays"), "letters before the last day is over");
            Days(1);
        }
        Same((1, 7), (PlusPlaceTests.Mails(P(stays).Nick + " stays"), Mood(stays)), "letters and morale after no sale");
        Check(DataTeam.IsOwnedByUser(P(stays).TeamId) && Deals(stays).Count == 0, "the player is gone or sold");
        Same(money, DataFinances.TransferBudget, "money without a sale");

        var reason = why switch
        {
            "no money" => "They can't pay $", "a full squad" => "Their squad is full.", "too few players" => "It would leave you with fewer than five players.",
            "called off" => "The deal fell through.", _ => $"{P(left).Nick} has left {DataTeams.Get(id).Name}."
        };
        Ask(Store, "OpenMail", DataEmails.Emails.Snapshot().Single(e => e.Subject == P(stays).Nick + " stays"));
        yield return Wait.Until(() => Active<TMPro.TMP_Text>().Any(t => t.text.Contains(reason) && t.text.Contains("One step of morale comes back.")), "the reason in the letter", 10f);
        Days(40);
        Same((1, 0), (PlusPlaceTests.Mails(P(stays).Nick + " stays"), Deals(stays).Count), "letters and deals later");
    }

    private static IEnumerable<Wait> Later()
    {
        var (stays, _, club) = Asked();
        var budget = club.TransferBudget;
        club.TransferBudget = 0;
        Answer("Talk", stays);
        club.TransferBudget = budget;
        for (var i = 0; i < 7; i++)
        {
            Days(1);
            var isMonday = new DateTime(GlobalValues.CurrentDate.Ticks).DayOfWeek == DayOfWeek.Monday;
            SkipIf(isMonday && (MarketBook.MayDealWhilePlaying(club.Id) != MarketVerdict.Allowed || MarketBook.MayDealWhilePlaying(GlobalValues.TeamId) != MarketVerdict.Allowed), "one of the clubs is at an event");
            Same(isMonday ? 1 : 0, Deals(stays).Count, "deals on a day of the first week");
            if (isMonday) break;
        }
        yield break;
    }

    /// <summary>The clubs agree at once otherwise, so only the core can stop the sale.</summary>
    private static IEnumerable<Wait> FromCore(int days)
    {
        var (stays, _, club) = Asked();
        PlusTests.Enable();
        var cores = (System.Collections.IList)Ask(PlusTests.Store, "get_Cores")!;
        var core = Activator.CreateInstance(cores.GetType().GetGenericArguments()[0], true)!;
        void Put(string name, object value) => core.GetType().GetProperty(name)!.SetValue(core, value);
        var bought = new DateTime(GlobalValues.CurrentDate.Ticks).Date.AddDays(-days);
        Put("Offer", "quality-core");
        Put("Seller", club.Id);
        Put("Sent", bought);
        Put("Bought", bought);
        Put("Players", new Dictionary<string, int> { [stays] = 0 });
        cores.Add(core);
        Answer("Talk", stays);
        Same(days < 180 ? 0 : 1, Deals(stays).Count, $"deals {days} days after the buyout");
        yield break;
    }

    private static IEnumerable<Wait> Halfway()
    {
        var (stays, _, _) = Asked();
        SaveNow();
        var record = PersonMatterTests.Read();
        var row = record["Duos"]!["Partings"]!.AsArray().Single()!;
        (row["State"], row["Price"]) = (3, 1000); // As if the game had stopped before it was booked.
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        Days(1);
        Check(DataTeam.IsOwnedByUser(P(stays).TeamId) && Deals(stays).Count == 0, "the player was sold");
        Same((1, 7), (PlusPlaceTests.Mails(P(stays).Nick + " stays"), Mood(stays)), "letters and morale after half a sale");
    }

    private static IEnumerable<Wait> Behind()
    {
        var (stays, _, club) = Asked();
        var (id, money, price) = (club.Id, DataFinances.TransferBudget, P(stays).TransferCost);
        SaveNow();
        var earlier = PersonMatterTests.Read().ToJsonString();
        Answer("Talk", stays);
        Same(1, Deals(stays).Count, "deals after the click");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, earlier))) yield return wait;
        Answer("Talk", stays);
        Same(1, Deals(stays).Count, "deals after a second click");
        UntilMoved(stays);
        Days(1);
        Same((id, money + price), (P(stays).TeamId, DataFinances.TransferBudget), "the club and the fee");
        Same(1, PlusPlaceTests.Mails(P(stays).Nick + " follows "), "letters about the move");
    }

    private static IEnumerable<Wait> OtherClub()
    {
        var (stays, _, club) = Asked();
        club.TransferBudget = 0;
        Answer("Talk", stays);
        var other = PlusClauseTests.Buyer(club.Id);
        var price = P(stays).TransferCost;
        other.TransferBudget = 10 * price;
        PlusClauseTests.Bid(P(stays), other, price);
        Check(!DataOffers.HasActiveNegotiations(P(stays)), "another club could bid during the talks");
        Days(29);
        Same(1, PlusPlaceTests.Mails(P(stays).Nick + " stays"), "letters after the talks");
        PlusClauseTests.Bid(P(stays), other, price);
        Check(DataOffers.HasActiveNegotiations(P(stays)), "still closed after the talks, or the bid proves nothing");
        yield break;
    }

    private static IEnumerable<Wait> Lent()
    {
        var (stays, _, club) = Asked();
        var loan = new ContractOffer(GlobalValues.CurrentDate.AddDays(5), 6, P(stays), club.Id, 5000, 0, TypeContract.LOAN, 6) { TeamOutput = GlobalValues.TeamId };
        DataOffers.ContractTransfers.Add(loan);
        Days(1);
        DataOffers.ContractTransfers.Remove(loan);
        ComingUpTests.Lend(P(stays), GlobalValues.DataTeam, club);
        yield return Wait.Pause(.3f);
        Days(3);
        Check(ContractEngine.IsOnLoan(P(stays)), "the loan didn't start, so this proves nothing");
        Same(0, PlusPlaceTests.Mails(P(stays).Nick + " follows "), "letters about a sale after a loan");
    }

    private static IEnumerable<Wait> Loyal(bool falls)
    {
        var (stays, _, club) = Asked();
        var id = club.Id;
        Answer("Talk", stays);
        var deal = Deals(stays).Single();
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, "LoyalPlayers", true);
        if (!falls)
        {
            UntilMoved(stays);
            Days(1);
            Same((id, 0), (P(stays).TeamId, PlusPlaceTests.Mails(P(stays).Nick + " follows ")), "the club, and letters with the cheat");
            yield break;
        }
        deal.IsActiveNegolations = false;
        DataOffers.ContractTransfers.Remove(deal);
        Days(8);
        Same((0, 6, 0), (PlusPlaceTests.Mails(P(stays).Nick + " stays"), Mood(stays), Deals(stays).Count), "letters, morale and deals with the cheat");
        Set(Mod, "LoyalPlayers", false);
        Days(1);
        Same((1, 7, 0), (PlusPlaceTests.Mails(P(stays).Nick + " stays"), Mood(stays), Deals(stays).Count), "letters, morale and deals once the cheat is off");
    }
}
