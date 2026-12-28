using System;
using QualityLib;

namespace Quality;

internal static partial class PlusCharacter
{
    /// <summary>What a player says to a roster buyout.</summary>
    /// <param name="IsFirm">Nothing you can offer changes a no.</param>
    /// <param name="Months">The new length of the contract they ask for, at the same wage, or 0 for the months that are left.</param>
    /// <param name="Reason">Why, with the numbers. Empty for a plain yes.</param>
    /// <param name="Summary">One short line for the table when the player says no.</param>
    internal sealed record CoreAnswer(bool Yes, bool IsFirm, int Months, string Reason, string Summary = "")
    {
        internal string? No => Yes ? null : Reason;
    }

    /// <summary>
    /// Whether a player comes along in a buyout. It never depends on what another one says, only on how many are asked. The club counts first, then how
    /// long they have been where they are, then what is left of their contract. A length only matters to someone who has a character.
    /// </summary>
    internal static CoreAnswer JoinsCore(DataPlayer player, DataTeam seller, int together)
    {
        if (Cheats.AreOffersAccepted) return new(true, false, 0, "");
        if (PersonCharacter.Refuses(player.Id)) return new(false, true, 0, PersonCharacter.WontSign(player), T("won't sign with you"));
        if (!Joins(player, null, together >= CoreNumbers.Together).Yes)
            return new(false, together >= CoreNumbers.Together, 0, T($"{player.Nick} doesn't want to join a club of our rank: {GlobalValues.DataTeam.ERS:N0} ranking points against {seller.ERS:N0}."), T("too few points"));
        if (PersonCharacter.Trait(player.Id, PersonTrait.Roots) <= 0) return new(true, false, 0, "");

        var left = ContractHelper.GetContractMonthsRemaining(player);
        var there = MonthsThere(player);
        if (there >= CoreNumbers.SettledMonths && left > PlusNumbers.LastMonths)
            return new(false, true, 0, T($"{player.Nick} has been at {seller.Name} for {there} months, has {left} months left and wants to stay."), T("wants to stay"));
        return left < PersonNumbers.Long ? new(true, false, PersonNumbers.Long, T($"{player.Nick} wants a contract of {PersonNumbers.Long} months at the same wage.")) : new(true, false, 0, "");
    }

    /// <summary>
    /// Whole months someone has been at their club, as far as this career has seen it. The game sets JoinDate on each move. For everyone who hasn't moved
    /// it is the first day of the career, and the contracts of that day have invented dates.
    /// </summary>
    private static int MonthsThere(DataPlayer player)
    {
        var (first, joined, today) = (LoanWatch.DateOf(GlobalValues.StartGameDate), LoanWatch.DateOf(player.JoinDate), LoanWatch.DateOf(GlobalValues.CurrentDate));
        var since = joined > first ? joined : first;
        return Math.Max(0, (today.Year - since.Year) * 12 + today.Month - since.Month - (today.Day < since.Day ? 1 : 0));
    }
}
