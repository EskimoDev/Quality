using System;
using System.Diagnostics;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Other clubs pay each other's release clauses, on Mondays. The game's own function for deals between them moves the money and books the move.</summary>
internal static partial class PlusClauses
{
    internal static readonly string MarketName = Mark("Clubs use each other's clauses");
    internal static readonly string MarketHelp = Mark("Up to two players a week move between other clubs this way. One in three new signings there gets a clause, and one in ten at clubs in the top 20. Contracts that already run stay as they are.");
    internal static ConfigEntry<bool> Market { get; private set; } = null!;
    /// <summary>Milliseconds. A Monday looks at no more clauses after this. Tests change it.</summary>
    private static int MarketTime { get; set; } = 800;
    private static bool MarketIsOn => IsOn && Market.Value;

    /// <summary>
    /// Whether a club paid the release clause for the move that has just been booked or made, between two clubs that aren't yours. The game can hold a
    /// move back for weeks, so every use that is still kept counts.
    /// </summary>
    internal static bool PaidFor(string player, string buyer)
    {
        var club = PlusContracts.ClubOf(buyer);
        return PlusContracts.AnyUse(u => u.Player == player && u.Buyer == club && IsBetweenOthers(u));
    }

    private static bool IsBetweenOthers(Use use) => use.Buyer != GlobalValues.TeamId && use.Seller != GlobalValues.TeamId;

    private static void UseEachOthers()
    {
        if (!MarketIsOn || !ClubsTrade) return;
        var left = PlusNumbers.MovesAWeek - PlusContracts.Uses.Count(u => IsBetweenOthers(u) && u.Day.AddDays(7) > Today);
        if (left <= 0) return;

        // What only depends on the club is asked once, as there can be many clauses.
        var buyers = Clubs().Where(t => t.TransferBudget > 0 && !t.IsAcademy && !DataTeam.IsOwnedByUser(t) && !DataOffers.IsTeamInAISigningCooldown(t.Id)
                && MarketBook.MayDealWhilePlaying(t.Id) == MarketVerdict.Allowed)
            .Select(t => (Team: t, Most: t.TransferBudget * PlusNumbers.BudgetShare, Points: t.ERS)).OrderBy(_ => System.Random.Shared.Next()).ToList();
        if (buyers.Count == 0) return;
        var most = buyers.Max(b => b.Most);
        var watch = Stopwatch.StartNew();
        foreach (var (player, terms) in PlusContracts.AtOthers())
        {
            // The game can take 15 ms to work out one player's value. The clauses come in random order, so next Monday others have their turn.
            if (watch.ElapsedMilliseconds > MarketTime) return;
            var price = terms.Clause.Amount;
            if (price <= 0 || price > most || !(terms.UsableFrom <= Today) || Current(player) != terms || DataTeam.IsOwnedByUser(player.TeamId) || !MayGo(player, price)
                || DataOffers.RosterBuyouts.Snapshot().Any(core => core.PlayerIds.Contains(player.Id))) continue; // You are bidding for a core.
            var club = PlusContracts.ClubOf(player.TeamId);
            var floor = PlayerPersonalWillingnessCalculator.GetStepDownErsFloor(player, PlusNumbers.BuyerShare);
            var buyer = buyers.Where(b => b.Most >= price && b.Points >= floor && b.Team.Id != club).Take(PlusNumbers.ClubsAsked)
                .Select(b => b.Team).FirstOrDefault(t => Wants(t, player, price) && Agrees(player, t));
            if (buyer == null || DataTeams.Get(player.TeamId) is not { } seller || !CanSpare(seller, player) || !Pay(buyer, seller, player, price)) continue;
            buyers.RemoveAll(b => b.Team.Id == buyer.Id);
            if (--left == 0) return;
        }
    }

    /// <summary>What the game asks the player in a deal between other clubs, beyond what <see cref="Wants"/> has asked.</summary>
    private static bool Agrees(DataPlayer player, DataTeam buyer) => Willing(player, buyer) && Crosses(player, buyer);

    internal static bool Willing(DataPlayer player, DataTeam buyer) =>
        (player.MainRole != PlayerMainRole.AWPer || MarketBook.MayAddAwper(buyer, player, true) == MarketVerdict.Allowed)
        && WillingnessCalculator.Calculate(player, buyer, TypeContract.FULLTIME, false) >= PlusNumbers.WillingToMove;

    internal static bool Crosses(DataPlayer player, DataTeam buyer) =>
        NationalityBarrier.CrossRegionRollShouldProceed(player.Country, NationalityBarrier.GetEffectiveCountry(buyer));

    // The seller can't refuse, but the game's limits for its squad still count. Its own check doesn't see who has agreed to leave.
    internal static bool CanSpare(DataTeam seller, DataPlayer player) =>
        MarketBook.MaySellBelowFive(seller) == MarketVerdict.Allowed && MarketBook.MaySellCoreMan(seller, player, TypeContract.FULLTIME) == MarketVerdict.Allowed
        && seller.GetAllPlayers().Snapshot().Count(p => p.Id != player.Id && !DataOffers.ReturnIsUserInTransfers(p)) >= PlusNumbers.MostStarters;

    private static bool Pay(DataTeam buyer, DataTeam seller, DataPlayer player, int price)
    {
        // As the game makes its own offers between other clubs.
        var months = TransferMarketMath.GetAIContractDuration(player);
        var wage = (int)Math.Round(player.ComputeWage(buyer.Id, false) * NegotiationEngine.GetDurationWageMult(months));
        if (!Settle(buyer, seller, player, price, months, wage, 0)) return false;
        PlusContracts.Uses.Add(new(buyer.Id, PlusContracts.ClubOf(seller.Id), player.Id, Today));
        Plugin.Logger.LogDebug($"A club paid a release clause of ${price:N0} for {player.Nick}.");
        return true;
    }

    internal static bool Settle(DataTeam buyer, DataTeam? seller, DataPlayer player, int price, int months, int wage, int bonus)
    {
        var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(MyRandom.Range(8, 16)), months, player, buyer.Id, wage, price, TypeContract.FULLTIME, 0);
        if (MarketBook.MayBook(offer) != MarketVerdict.Allowed) return false; // The game would take the money first.

        // Its list for the daily transfer news. It writes them once a day, so this deal is in tomorrow's.
        var news = ContractEngine.Instance._dailyTransferNewsBuffer ?? new Il2CppSystem.Collections.Generic.List<ContractOffer>();
        AiDealSettlement.SettleAiSigning(buyer, seller!, player, offer, price, false, 0, news);
        if (bonus > 0) buyer.TransferBudget -= bonus;
        AiDealSettlement.ClaimSignedPlayerAndClearListing(player, GlobalValues.CurrentDate);
        return true;
    }
}
