using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>Checks what the club can afford before a chat makes a commitment or an email books a deal.</summary>
internal static class SkipDeals
{
    /// <summary>The budget that is too small for a cost, or null if it has enough.</summary>
    internal static BudgetType? Lacking(FinanceType cost, int amount) =>
        Money.CanAfford(cost, amount) ? null : FinancesEventEngine.Instance.GetBudgetTypeByFinance(cost);

    /// <summary>The wage a renewal is checked against. Null if it can't be promised for another reason than money.</summary>
    /// <param name="shortOf">The budget that can't cover it, or null.</param>
    internal static int? RenewalWage(DataUser? person, out BudgetType? shortOf)
    {
        shortOf = null;
        if (person?.Contract is not { IsContract: true } contract || ContractEngine.IsOnLoan(person)) return null;
        var team = DataTeams.Get(person.TeamId);
        if (team == null || !DataTeam.IsOwnedByUser(team.Id)) return null;
        var wage = Math.Max(contract.Salary, person.ComputeWage(team.Id, true));
        return Fits(team, person, wage, out shortOf) || shortOf != null ? wage : null;
    }

    /// <summary>What the cheapest office upgrade costs, 0 if you own one. Null if there is none.</summary>
    internal static int? OfficeUpgradeCost(out BudgetType? shortOf)
    {
        shortOf = null;
        if (Shop.IsOff || BasecampEngine.Instance == null) return null;
        var level = BasecampEngine.Instance.ReturnLevelBasecampItem(TypeShopItem.BOOTCAMP);
        var current = DataShopItems.Equipped.Snapshot().FirstOrDefault(item => item.Type == TypeShopItem.BOOTCAMP);
        // Require a whole higher level. A slight increase in the shop's fractional rating can leave the same office level.
        bool Upgrades(DataShopItem item) => item.Type == TypeShopItem.BOOTCAMP && item.RatingItem >= level + 1
            && (current == null || item.RatingItem > current.RatingItem);

        if (DataShopItems.Owned.Snapshot().Any(Upgrades)) return 0;
        var price = DataShopItems.All.Snapshot().Where(item => Upgrades(item) && item.Price >= 0)
            .Select(item => (int?)item.Price).Min();
        if (price is not int amount) return null;
        // GetTradeInCredit only applies after an office is added to the cart. Read the same credit without changing the cart.
        var tradeIn = DataShopItems.GetInstalledSellableBootcamp();
        var cost = Math.Max(0, amount - (int)(tradeIn?.BookValue ?? 0f));
        shortOf = Lacking(FinanceType.SHOP, cost);
        return cost;
    }

    /// <summary>How much more a raise costs each month. Null if it can't be given for another reason than money.</summary>
    internal static int? RaiseAmount(DataPlayer player, string quote, out BudgetType? shortOf)
    {
        shortOf = null;
        if (player.Contract is not { IsContract: true } || player.TeamId != GlobalValues.TeamId) return null;

        // CheckDialogResult takes the new monthly salary from the chat, even if market wages have changed.
        var current = player.Contract.Salary;
        if (!int.TryParse(quote, out var salary) || salary <= 0)
            salary = TransferTriggerEngine.GetWageDemandTarget(current, player.ComputeWage());
        if (current < 0 || salary <= current) return null;
        return Fits(GlobalValues.DataTeam, player, salary, out shortOf) || shortOf != null ? salary - current : null;
    }

    internal static bool CanConfirm(PendingOffer terms, out BudgetType? shortOf)
    {
        shortOf = null;
        var offer = terms.Offer;
        if (terms.Email.Content.Actions?.GetConfirmState() is not { Visible: true, Interactable: true }
            || terms.Person == null || !DataTeam.IsOwnedByUser(offer.TeamInput) || MarketBook.IsInsideManagersProperty(offer)) return false;

        var team = DataTeams.Get(MemberContract.ResolveDestinationTeamId(offer));
        if (team == null || !DataTeam.IsOwnedByUser(team.Id) || (offer.ToAcademy && team.Id == GlobalValues.TeamId)) return false;
        if ((terms.Person.TeamId ?? "") != (offer.TeamOutput ?? "")) return false;
        if (offer.TeamInput != GlobalValues.TeamId && MarketBook.MayAddAfterTitle(team) != MarketVerdict.Allowed) return false;
        if (!MemberContract.DealMovesNobody(offer) && (MarketBook.MayManagerSignForeigner(terms.Person) != MarketVerdict.Allowed
            || MarketBook.MayAcquire(terms.Person) != MarketVerdict.Allowed)) return false;

        // TickDueTransfers skips the arrival checks for renewals, even in a full squad.
        if (!MemberContract.StaysWhereHeIs(offer, terms.Person) && ContractEngine.Instance.CheckFullSquad(offer)) return false;
        return Fits(team, terms.Person, terms.Wage, out shortOf, terms.Price);
    }

    /// <summary>The academy has a purse of its own. What that can't pay, the game takes from the club's wage budget each month.</summary>
    private static bool WagesFit(DataTeam team, long wages, int budget)
    {
        var club = GlobalValues.DataTeam;
        if (team.Id != club.Id) return wages <= budget || Payroll(club) + wages - Math.Max(0, budget) <= DataFinances.WageBudget;
        if (club.GetAcademyTeam() is not { } academy) return wages <= budget;
        var purse = Math.Max(0, DataFinances.LedgerOfUserSquad(academy)?.WageBudget ?? 0);
        return wages + Math.Max(0, Payroll(academy) - purse) <= budget;
    }

    /// <summary>What a team pays each month once every deal that is already booked has gone through.</summary>
    private static long Payroll(DataTeam team)
    {
        var members = Members(team);
        return Wages(members) + Booked(team).Sum(b => AddedWage(b, members));
    }

    /// <summary>What a team pays each month now, to the people the game pays on the 1st.</summary>
    internal static long Wages(DataTeam team) => Wages(Members(team));

    private static long Wages(List<DataUser> members) => members.Sum(m => (long)(m.Contract?.Salary ?? 0));

    private static List<DataUser> Members(DataTeam team) =>
        (team.Id == GlobalValues.TeamId ? UserEventEngine.GetFirstTeamPayroll(team) : team.GetAllMembers()).Snapshot();

    internal static IEnumerable<ContractOffer> Booked(DataTeam team) => DataOffers.ContractTransfers.Snapshot()
        .Where(b => b._isActiveNegolations && DataTeam.IsOwnedByUser(b.TeamInput) && MemberContract.ResolveDestinationTeamId(b) == team.Id);

    private static long AddedWage(ContractOffer booked, List<DataUser> members) =>
        Math.Max(0L, (long)booked.Salary - (members.FirstOrDefault(m => m.Id == booked.UserId)?.Contract?.Salary ?? 0));

    /// <summary>What deals that are already booked will still change for a team: the fees it pays, how much its wages rise, and who comes and goes.</summary>
    internal sealed record AgreedDeals(bool Any, long Fees, long Wages, List<DataUser> Coming, HashSet<string> Going);

    /// <summary>The game takes fees, wages and places on the day of the move. What a sale brings isn't counted, because it can still fall through.</summary>
    /// <param name="except">Whose deals are left out.</param>
    internal static AgreedDeals Agreed(DataTeam team, DataUser except)
    {
        var members = Members(team);
        var booked = Booked(team).Where(b => b.UserId != except.Id).ToList();
        var leaving = DataOffers.ContractTransfers.Snapshot().Where(b => b._isActiveNegolations && b.UserId != except.Id && MemberContract.ResolveDestinationTeamId(b) != team.Id)
            .Select(b => b.UserId).ToHashSet();
        var going = members.Where(m => leaving.Contains(m.Id)).ToList();
        return new(booked.Count + going.Count > 0, booked.Sum(b => (long)Math.Max(0, b.TransferPrice)), booked.Sum(b => AddedWage(b, members)) - Wages(going),
            booked.Select(b => b.User).Where(u => u != null).ToList(), going.Select(m => m.Id).ToHashSet());
    }

    /// <param name="shortOf">Set only if money is all that is in the way.</param>
    private static bool Fits(DataTeam team, DataUser person, int salary, out BudgetType? shortOf, int? fee = null)
    {
        shortOf = null;
        var budget = DataFinances.LedgerOfUserSquad(team);
        if (budget == null || salary <= 0 || fee < 0) return false;
        var members = Members(team);
        var staying = members.Any(m => m.Id == person.Id);
        if (!staying && fee == null) return false;
        long wages = salary + members.Where(m => m.Id != person.Id).Sum(m => (long)(m.Contract?.Salary ?? 0));
        long fees = fee ?? 0;
        var players = team.FullSquad.Count;

        // The game only takes the fee and fills the place on arrival. Two emails can be waiting together.
        foreach (var booked in Booked(team))
        {
            if (booked.UserId == person.Id) return false;
            wages += AddedWage(booked, members);
            fees += Math.Max(0, booked.TransferPrice);
            if (staying || members.Any(m => m.Id == booked.UserId)) continue;
            if (booked.User.TryCast<DataPlayer>() != null) players++;
            if (person.TryCast<DataStaff>() is { } staff && booked.User.TryCast<DataStaff>() is { } other
                && (staff.Role & other.Role) != 0) return false;
        }
        if (!staying && person.TryCast<DataPlayer>() != null && players >= 10) return false;
        shortOf = !WagesFit(team, wages, budget.WageBudget) ? BudgetType.WAGE
            : fee != null && fees != 0 && fees > budget.TransferBudget ? BudgetType.TRANSFER : null;
        return shortOf == null;
    }
}
