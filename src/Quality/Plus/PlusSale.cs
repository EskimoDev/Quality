using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>Why a club doesn't buy. Saved by number, so add new ones at the end.</summary>
internal enum NoSale { Money, Squad, Role, Now, Five, Level, Fell, Left }

/// <summary>
/// A sale of one of your players to one named club. No other club hears of it. The game moves the player on the day of the deal, and only then pays
/// the fee.
/// </summary>
internal static class PlusSale
{
    /// <summary>Books the sale if nothing speaks against it today. Null if it is booked.</summary>
    internal static NoSale? Sell(DataPlayer player, DataTeam buyer, int fee)
    {
        if (WhyNot(player, buyer, fee) is { } reason) return reason;
        return Book(player, buyer, fee, System.Math.Max(player.Salary, player.ComputeWage(buyer.Id, false)), TransferMarketMath.GetAIContractDuration(player)) == null
            ? NoSale.Now : null;
    }

    private static NoSale? WhyNot(DataPlayer player, DataTeam buyer, int fee)
    {
        if (fee <= 0 || !PlusClauses.Available(player) || DataOffers.HasActiveNegotiations(player)) return NoSale.Now;
        if (CoreBuyouts.IsKept(player)) return NoSale.Now; // No bid comes in here, so Offers.ClosedToBids isn't asked.
        if (PlusClauses.WhyNotBuy(buyer, player, fee) is { } reason) return reason;
        // The game asks that only of the other clubs.
        if (player.TeamId == GlobalValues.TeamId)
        {
            var going = SkipDeals.Agreed(GlobalValues.DataTeam, player).Going;
            if (GlobalValues.DataTeam.GetAllPlayers().Snapshot().Count(p => p.Id != player.Id && !going.Contains(p.Id)) < PlusNumbers.MostStarters) return NoSale.Five;
        }
        if (player.MainRole == PlayerMainRole.AWPer && MarketBook.MayAddAwper(buyer, player, true) != MarketVerdict.Allowed) return NoSale.Role;
        if (!AiMarketTiers.IsSameRoleUpgrade(buyer, player)) return NoSale.Level;
        return MarketBook.MayDealWhilePlaying(player.TeamId) != MarketVerdict.Allowed || MarketBook.MayDealWhilePlaying(buyer.Id) != MarketVerdict.Allowed ? NoSale.Now : null;
    }

    /// <summary>The deal, or null if the game didn't take it. Then nothing has changed.</summary>
    internal static ContractOffer? Book(DataPlayer player, DataTeam buyer, int fee, int wage, int months)
    {
        if (DataOffers.ReturnIsUserInTransfers(player)) return null;
        var offer = new ContractOffer(GlobalValues.CurrentDate, months, player, buyer.Id, wage, fee, TypeContract.FULLTIME, 0);
        if (MarketBook.MayBook(offer) != MarketVerdict.Allowed) return null;
        var engine = ContractEngine.Instance;
        engine.AddToTransfer(offer);
        if (!DataOffers.ContractTransfers.Contains(offer)) return null;
        engine.CommitSellerSideAgreement(offer); // The player has already decided. The day engine still checks the move and books both sides.
        return offer;
    }
}
