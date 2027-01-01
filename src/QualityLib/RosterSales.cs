using System;
using System.Collections.Generic;

namespace QualityLib;

/// <summary>Moves an academy roster in one day: every check first, the fee once, then both squads.</summary>
public static class RosterSales
{
    public sealed class Result
    {
        public bool Moved;
        public string Problem = "";
        public int BuyerBefore, BuyerAfter, AcademyBefore, AcademyAfter;
        public bool MoneyOk, PointsOk, SquadsMatch;
        /// <summary>The ids of those who moved, and what was paid for them. Someone the game doesn't let sign stays, and their part is paid back.</summary>
        public List<string> Sold = new();
        public int Price;
    }

    /// <summary>Whether a contract in a player's history comes from the sale of this academy's roster.</summary>
    public static bool IsSale(ContractOffer offer, string academyId) => offer?.Id != null && offer.Id.Contains($":rostersale:{academyId}:", StringComparison.Ordinal);

    /// <summary>The players, the fee and, when asked, the points. Nothing is released or billed at the player's own club.</summary>
    public static Result Sell(DataTeam academy, DataTeam buyer, bool toAcademy, IReadOnlyList<DataPlayer> players, int price, bool points)
    {
        var stop = Check(academy, buyer, toAcademy, players, price, out var receiving, out var leaving);
        if (stop != null) return new Result { Problem = stop };
        var ledger = DataFinances.LedgerOfUserSquad(academy) ?? DataFinances.Academy;
        var shares = Shares(players, price);

        // The contracts carry the fee for the records. The money itself is booked once here, never through MarketBook, and before anyone moves or is released.
        var result = new Result { BuyerBefore = buyer._transferBudget, AcademyBefore = ledger.TransferBudget };
        if (!Book(buyer, ledger, price, academy.Name))
        {
            result.Problem = "the fee could not be booked";
            return result;
        }
        var back = 0;
        receiving.PurgeGhostSquadEntries();
        for (var i = 0; i < players.Count; i++)
        {
            var id = players[i].Id;
            try
            {
                if (MakeRoom(receiving, leaving)) Sign(players[i], academy.Id, buyer.Id, toAcademy, shares[i]);
                else Plugin.Logger.LogError($"Roster sale: {receiving.Name} has no room for {id}.");
            }
            catch (Exception e) { Plugin.Logger.LogError($"Roster sale: error while {id} signed. {e}"); }
            if (DataPlayers.Get(id)?.TeamId == receiving.Id) result.Sold.Add(id);
            else back += shares[i];
        }
        if (result.Sold.Count < players.Count)
        {
            Plugin.Logger.LogError($"Roster sale: only {result.Sold.Count} of {players.Count} could sign, so ${back} is paid back.");
            if (back != 0) Book(buyer, ledger, -back, academy.Name);
        }
        result.Price = price - back;
        result.BuyerAfter = buyer._transferBudget;
        result.AcademyAfter = ledger.TransferBudget;
        result.MoneyOk = result.BuyerAfter == result.BuyerBefore - result.Price && result.AcademyAfter == result.AcademyBefore + result.Price;
        if (!result.MoneyOk)
            Plugin.Logger.LogError($"Roster sale money: buyer {result.BuyerBefore} to {result.BuyerAfter}, academy {result.AcademyBefore} to {result.AcademyAfter}, price {result.Price}.");
        result.Moved = result.Sold.Count > 0;
        if (!result.Moved)
        {
            result.Problem = "nobody could sign";
            return result;
        }

        // They have moved and are paid for, so an error from here on must not hide the sale from the caller.
        try
        {
            academy.PurgeGhostSquadEntries();
            receiving.PurgeGhostSquadEntries();
            DropMissing(academy);
            DropMissing(receiving);
            SetFive(receiving, players);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Roster sale line-ups were not set. {e}"); }

        if (points && result.Sold.Count >= 3)
        {
            try
            {
                MovePoints(academy, receiving);
                result.PointsOk = true;
            }
            catch (Exception e) { Plugin.Logger.LogError($"Roster sale points were not moved. {e}"); }
        }

        result.SquadsMatch = SquadsMatch(academy, receiving, result.Sold);
        var squads = result.SquadsMatch ? "match" : "do not match";
        Plugin.Logger.LogInfo($"Roster sale: {result.Sold.Count} from {academy.Name} to {receiving.Name} for ${result.Price}. Academy squad {Count(academy.FullSquad)}, {receiving.Name} {Count(receiving.FullSquad)}. Squads {squads}.");
        if (!result.SquadsMatch)
            Plugin.Logger.LogError($"Roster sale squads do not match after {academy.Name} to {receiving.Name}.");
        return result;
    }

    private static string? Check(DataTeam academy, DataTeam buyer, bool toAcademy, IReadOnlyList<DataPlayer> players, int price, out DataTeam receiving, out List<DataPlayer> leaving)
    {
        receiving = null!;
        leaving = new List<DataPlayer>();
        if (academy == null || buyer == null || players == null) return "a team is missing";
        if (GlobalValues.DataTeam?.GetAcademyTeam()?.Id != academy.Id) return "not your academy";
        if (players.Count < 3) return "fewer than three players";
        if (price <= 0) return "the price is nothing";
        if (buyer.IsAcademy || buyer.IsDisbanded || buyer.Id == GlobalValues.TeamId || DataTeam.IsOwnedByUser(buyer)) return "that club cannot buy";
        receiving = toAcademy ? buyer.GetAcademyTeam() : buyer;
        if (receiving == null) return "the buyers have no academy";
        if (DataTeam.IsOwnedByUser(receiving)) return "that is your team";
        if (ContractEngine.Instance == null || FinancesEventEngine.Instance == null) return "contracts or finances are missing";
        if ((DataFinances.LedgerOfUserSquad(academy) ?? DataFinances.Academy) == null) return "the academy ledger is missing";
        var seen = new HashSet<string>();
        foreach (var player in players)
        {
            if (player?.Contract == null || player.TeamId != academy.Id) return "a player is no longer at the academy";
            if (!seen.Add(player.Id)) return $"{player.Id} is in the list twice";
            if (Deal(player) is { } deal) return $"{player.Id} is {deal}";
        }
        if (Started(academy) is { } sellerTour) return $"{academy.Name} is in {sellerTour}";
        if (Started(receiving) is { } buyerTour) return $"{receiving.Name} is in {buyerTour}";
        if (buyer._transferBudget < price) return "the buyer does not have the money";
        // With those who come back from a loan or have agreed to join.
        var need = Math.Max(0, AiMarketRules.CommittedSquadSize(receiving, players.Count) - AiMarketRules.MaxFullSquadSize);
        leaving = Weakest(receiving, need);
        if (leaving.Count < need) return "the buyer has no room";
        return null;
    }

    /// <summary>Releases the next of these until one more fits. One at a time, so that nobody goes for someone who then can't sign.</summary>
    private static bool MakeRoom(DataTeam team, List<DataPlayer> leaving)
    {
        while (leaving.Count > 0 && AiMarketRules.CommittedSquadSize(team, 1) > AiMarketRules.MaxFullSquadSize)
        {
            var player = leaving[0];
            leaving.RemoveAt(0);
            try { ContractEngine.Instance.EndContract(player, false, default); }
            catch (Exception e) { Plugin.Logger.LogError($"Roster sale: {player.Id} could not be released. {e}"); }
            team.PurgeGhostSquadEntries();
        }
        return Count(team.FullSquad) < AiMarketRules.MaxFullSquadSize;
    }

    /// <summary>Both sides of a payment. False if the academy didn't get it, and then the buyer hasn't paid either.</summary>
    /// <param name="sum">Below 0 for what is paid back.</param>
    private static bool Book(DataTeam buyer, BudgetLedger ledger, int sum, string academy)
    {
        var before = ledger.TransferBudget;
        try { FinancesEventEngine.Instance.FinanceOperation(sum, FinanceType.TRANSFER, Words.T($"{academy} roster"), ledger); }
        catch (Exception e) { Plugin.Logger.LogError($"Roster sale: error while ${sum} was booked. {e}"); }
        if (ledger.TransferBudget != before + sum)
        {
            Plugin.Logger.LogError($"Roster sale: ${sum} was not booked, academy {before} to {ledger.TransferBudget}.");
            return false;
        }
        buyer._transferBudget -= sum;
        return true;
    }

    private static void MovePoints(DataTeam academy, DataTeam receiving)
    {
        var retired = receiving.Id + "#roster" + academy.Id;
        while (DataTeams.Get(retired) != null) retired += "x";
        DataStandings.MoveResults(academy.Id, receiving.Id, retired);
        var teams = new Il2CppSystem.Collections.Generic.List<DataTeam>();
        foreach (var team in DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot())
            if (team != null) teams.Add(team);
        DataStandings.RecomputeAll(teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam>>(), GlobalValues.CurrentDate);
        TeamRatingDrift.RaiseToTargetNow(receiving, DataTeams.GetERSPlace(receiving), teams.Count);
        Career.RefreshRanking();
    }

    private static bool SquadsMatch(DataTeam academy, DataTeam receiving, List<string> sold)
    {
        var gone = new HashSet<string>(sold);
        foreach (var id in sold)
        {
            var player = DataPlayers.Get(id);
            if (player == null || player.TeamId != receiving.Id) return false;
        }
        if (academy.FullSquad != null)
            foreach (var id in academy.FullSquad.Snapshot())
                if (!string.IsNullOrEmpty(id) && gone.Contains(id)) return false;
        if (receiving.FullSquad == null) return false;
        var there = new HashSet<string>();
        foreach (var id in receiving.FullSquad.Snapshot())
            if (!string.IsNullOrEmpty(id)) there.Add(id);
        foreach (var id in sold)
            if (!there.Contains(id)) return false;
        return true;
    }

    private static int[] Shares(IReadOnlyList<DataPlayer> players, int price)
    {
        var values = new Il2CppSystem.Collections.Generic.List<int>();
        foreach (var player in players)
        {
            var alone = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
            alone.Add(player);
            values.Add(RosterBuyout.CalculatePrice(alone.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>(), 1f));
        }
        var split = RosterBuyout.SplitPrice(price, values.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<int>>());
        var shares = new int[players.Count];
        if (split == null || split.Length != players.Count)
        {
            shares[0] = price;
            return shares;
        }
        var sum = 0;
        for (var i = 0; i < split.Length; i++) { shares[i] = split[i]; sum += split[i]; }
        shares[^1] += price - sum;
        return shares;
    }

    private static void Sign(DataPlayer player, string academyId, string clubId, bool toAcademy, int share)
    {
        var today = GlobalValues.CurrentDate;
        var months = Math.Max(1, RosterBuyout.RemainingMonths(player.Contract.EndDate, today));
        var offer = new ContractOffer
        {
            Id = $"{player.Id}:rostersale:{academyId}:{today.Ticks}", // See IsSale.
            CreateDate = today,
            TransferDate = today,
            DurationMonth = months,
            UserId = player.Id,
            User = player,
            TeamInput = clubId,
            Salary = player.Contract.Salary,
            TransferPrice = share,
            TypeContract = TypeContract.FULLTIME,
            ToAcademy = toAcademy,
            IsActiveNegolations = false,
        };
        ContractEngine.CreateNewContractPlayer(offer);
    }

    private static void SetFive(DataTeam team, IReadOnlyList<DataPlayer> newcomers)
    {
        var ranked = new List<DataPlayer>();
        foreach (var player in newcomers)
            if (player != null && player.Id != null && player.TeamId == team.Id) ranked.Add(player);
        ranked.Sort((a, b) => b.Rating.CompareTo(a.Rating));
        var keep = new List<string>();
        for (var i = 0; i < ranked.Count && keep.Count < 5; i++) keep.Add(ranked[i].Id);
        if (team.MainSquad != null)
            foreach (var id in team.MainSquad.Snapshot())
                if (!string.IsNullOrEmpty(id) && !keep.Contains(id)) team.RemovePlayerFromMainSquad(id);
        var have = new HashSet<string>();
        if (team.MainSquad != null)
            foreach (var id in team.MainSquad.Snapshot())
                if (id != null) have.Add(id);
        foreach (var id in keep)
            if (have.Add(id)) team.AddPlayerToMainSquad(id);
        team.EnsureMainSquadFilled(true);
    }

    private static void DropMissing(DataTeam team)
    {
        if (team.MainSquad == null) return;
        foreach (var id in team.MainSquad.Snapshot())
        {
            var player = string.IsNullOrEmpty(id) ? null : DataPlayers.Get(id);
            if (player != null && player.TeamId == team.Id) continue;
            team.RemovePlayerFromMainSquad(id);
        }
    }

    private static List<DataPlayer> Weakest(DataTeam team, int need)
    {
        var found = new List<DataPlayer>();
        if (need <= 0 || team?.FullSquad == null) return found;
        foreach (var id in team.FullSquad.Snapshot())
        {
            var player = string.IsNullOrEmpty(id) ? null : DataPlayers.Get(id);
            if (player?.Contract == null || Deal(player) != null) continue;
            found.Add(player);
        }
        found.Sort((a, b) => a.Rating.CompareTo(b.Rating));
        if (found.Count > need) found.RemoveRange(need, found.Count - need);
        return found;
    }

    /// <summary>
    /// The tournament this team is playing in, or null. It counts from its qualifier, when the field is final, until the team is out or it is over.
    /// The game's own TryGetTeamActiveTournament gives only the first one the team is entered for, also if that one hasn't begun.
    /// </summary>
    public static DataTournament? Playing(DataTeam? team)
    {
        if (string.IsNullOrEmpty(team?.Id)) return null;
        foreach (var tournament in Invitations.Scheduled)
            if (tournament.State is TournamentState.Qualification or TournamentState.InProgress && tournament.IsActiveParticipant(team!.Id)) return tournament;
        return null;
    }

    private static string? Started(DataTeam team) =>
        Playing(team) is not { } live ? null : string.IsNullOrEmpty(live.Name) ? "a tournament" : live.Name;

    private static string? Deal(DataUser user)
    {
        if (user == null) return "missing";
        if (ContractEngine.IsOnLoan(user)) return "on loan";
        if (DataOffers.HasActiveNegotiations(user)) return "in negotiations";
        if (DataOffers.HasAgreedPendingDeal(user)) return "in a deal";
        if (user.Id != null && DataOffers.HasLiveRowFor(user.Id)) return "in a deal";
        return null;
    }

    private static int Count(Il2CppSystem.Collections.Generic.List<string> list) => list == null ? 0 : list.Count;
}
