using System;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using static Quality.PlusNumbers;

namespace Quality;

internal static partial class RivalBids
{
    internal static readonly string Name = Mark("Rivals bid against you");
    internal static readonly string Help = Mark("Another club can make an offer for a top 250 player or a player aged 21 or under. You can improve yours once. The player decides in four days. If you turn this off, ordinary talks resume.");
    internal static ConfigEntry<bool> Switch { get; private set; } = null!;
    private static DateTime Today => LoanWatch.DateOf(GlobalValues.CurrentDate);

    internal sealed record Contest(string Player, string Seller, string Club, string Rival, int Fee, DateTime Until,
        PlusClauses.Renewal Answer, Offer Us, Offer Them)
    {
        public long Letter { get; set; }
        public bool Final { get; set; }
        internal string Id => Answer.Id;
    }

    internal static void Load(ConfigFile file) =>
        Switch = file.Bind("Quality Plus", "RivalBids", false, "Let another club compete for a player you want to sign.");

    internal static void Attach()
    {
        AttachMail();
        Switch.SettingChanged += (_, _) => { if (!Switch.Value) PlusContracts.Run(Rest); };
        DayAdvance.After(Plugin.Id, () => PlusContracts.Run(Check));
    }

    private static bool Eligible(ContractOffer sent, DataPlayer player) =>
        sent._isActiveNegolations && sent.RoundNumber == 0 && sent.TypeContract == TypeContract.FULLTIME && !sent.ToAcademy
        && !sent.IsStaffDeal && sent.TeamInput == GlobalValues.TeamId && !DataTeam.IsOwnedByUser(player.TeamId ?? "")
        && !ContractEngine.IsOnLoan(player) && !GlobalValues.IsTutorial && !Cheats.AreOffersAccepted
        && (player.Age <= PersonNumbers.TalentAge || CaliberGate.CaliberRankOf(player.Rating, CaliberGate.BuildActiveRatingsDesc()) < StarPlaces)
        && !_book.Starts.Any(p => p.Value.AddDays(ClubDays) > Today || p.Key == player.Id && p.Value.AddMonths(RetryMonths) > Today)
        && !PlusContracts.AnyUse(u => u.Buyer == GlobalValues.TeamId && u.Player == player.Id && u.Day.AddMonths(RetryMonths) > Today);

    // Asked with our own offer out of the way. A free agent has no seller to check.
    private static bool Available(DataPlayer player, DataTeam? seller, int fee) =>
        PlusClauses.ClubsTrade && !CoreBuyouts.IsKept(player) && !PersonCharacter.IsPromisedElsewhere(player.Id)
        && !PersonCharacter.BusyWithPlayer(player.Id) && !PersonCharacter.IsLeading(player.Id)
        && !DataOffers.RosterBuyouts.Snapshot().Any(c => c.PlayerIds.Contains(player.Id))
        && (seller == null ? fee == 0 && PlayerPersonalWillingnessCalculator.IsFreeAgent(player)
            && PlusClauses.Available(player) && !DataOffers.HasActiveNegotiations(player)
            && MarketBook.MayAiBidThisMonth(player) == MarketVerdict.Allowed
            : !seller.IsAcademy && !seller.IsDisbanded && player.TeamId == seller.Id && !ContractEngine.IsOnLoan(player)
            && PlusClauses.MayGo(player, fee) && PlusClauses.CanSpare(seller, player)
            && fee >= SellingTeamWillingnessCalculator.GetMinAskingPrice(player, seller));

    private static bool CanBid(DataPlayer player, DataTeam? seller, DataTeam team, int fee) =>
        team.Id != seller?.Id && !team.IsDisbanded && !team.IsAcademy && !DataTeam.IsOwnedByUser(team)
        && PlusClauses.Wants(team, player, fee) && PlusClauses.Willing(player, team)
        && (seller == null || AiMarketRules.SilentAINegotiation(player, team, seller, fee, true, false, TypeContract.FULLTIME, 0));

    private static Offer Terms(DataPlayer player, DataTeam club, int wage, int bonus, int months, PlusPlace place = PlusPlace.None) =>
        new(wage, bonus, months, place == PlusPlace.None ? PlusCharacter.PlaceAt(player, club) : place, TeamPage.PlaceOf(club),
            PersonCharacter.Has(player.Id) && PersonCharacter.BondsOf(player.Id).Any(b => b.Level >= PersonCharacter.Feeling.Friend
                && DataPlayers.Get(b.Id)?.TeamId == club.Id));

    private static Offer OurOffer(DataPlayer player, PlusClauses.Renewal answer) =>
        Terms(player, GlobalValues.DataTeam, answer.Wage, answer.Terms.Signing.Amount, answer.Months, answer.Terms.Promise.Place);

    internal static void Sent(ContractOffer sent, PlusContracts.Terms terms)
    {
        if (!Switch.Value || _book.Live != null || Random.Shared.Next(RivalOneIn) != 0) return;
        try { Start(sent, terms); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not start a rival bid. The game will answer the offer. {e}"); }
    }

    private static void Start(ContractOffer sent, PlusContracts.Terms terms)
    {
        if (!PlusContracts.IsActive || !Switch.Value || _book.Live != null || terms.Academy || sent.User?.TryCast<DataPlayer>() is not { } player
            || !Eligible(sent, player) || PlusClauses.Hold(sent, terms) is not { } answer) return;
        var due = sent.CheckDate;
        try
        {
            var seller = string.IsNullOrEmpty(player.TeamId) ? null : DataTeams.Get(player.TeamId);
            var fee = PaymentPlans.InTalks(sent)?.Total ?? sent.TransferPrice;
            if (!Available(player, seller, fee)) return;
            var months = TransferMarketMath.GetAIContractDuration(player);
            if (months <= 0) return;
            foreach (var club in PlusClauses.Clubs().Where(t => t.TransferBudget > 0 && t.TransferBudget >= fee).OrderBy(_ => Random.Shared.Next()))
            {
                if (!CanBid(player, seller, club, fee) || !PlusClauses.Crosses(player, club)) continue;
                var wage = (int)Math.Round(player.ComputeWage(club.Id, false) * (double)NegotiationEngine.GetDurationWageMult(months)
                    * Random.Shared.Next(RivalMin, RivalMax + 1) / 100);
                if (wage <= 0 || wage > int.MaxValue / RivalBonusMonths) continue;
                var bonus = wage * Random.Shared.Next(RivalBonusMonths + 1);
                if (bonus > club.TransferBudget - fee) bonus = 0;
                var bid = new Contest(player.Id, seller?.Id ?? "", GlobalValues.TeamId, club.Id, fee, Today.AddDays(1 + RivalDays),
                    answer, OurOffer(player, answer), Terms(player, club, wage, bonus, months));
                // Keep a native reservation with no reply due. Without Quality the game answers it by itself.
                sent.CheckDate = GlobalValues.CurrentDate.AddDays(2 + RivalDays);
                foreach (var id in _book.Starts.Where(p => p.Value.AddMonths(RetryMonths) <= Today).Select(p => p.Key).ToList())
                    _book.Starts.Remove(id);
                _book.Starts[player.Id] = Today;
                _book.Live = bid;
                Record();
                return;
            }
        }
        catch
        {
            sent.CheckDate = due;
            _book.Live = null;
            throw;
        }
        finally { sent.IsActiveNegolations = true; }
    }

    private static ContractOffer? Original(Contest bid) => DataOffers.ContractOffers.Snapshot().Find(o => o.Id == bid.Id
        && o.UserId == bid.Player && o.TeamInput == bid.Club && o._isActiveNegolations && o.RoundNumber == 0);

    internal static void Rest()
    {
        if (_book.Live is { } bid) Finish(bid, Original(bid), null);
    }

    private static void Check()
    {
        if (_book.Live is not { } bid) return;
        var sent = Original(bid);
        var player = DataPlayers.Get(bid.Player);
        var rival = DataTeams.Get(bid.Rival);
        var seller = bid.Seller == "" ? null : DataTeams.Get(bid.Seller);
        if (!Switch.Value || Cheats.AreOffersAccepted || sent == null || player == null || rival == null || bid.Club != GlobalValues.TeamId
            || (player.TeamId ?? "") != bid.Seller || Today > bid.Until || bid.Fee > rival.TransferBudget - bid.Them.Bonus)
        {
            Finish(bid, sent, null);
            return;
        }
        // Don't reroll the regional check. A freeze, a full squad or a refusal can still end the contest.
        var booked = false;
        var possible = false;
        Reason? why = null;
        sent.IsActiveNegolations = false;
        try
        {
            possible = Available(player, seller, bid.Fee) && CanBid(player, seller, rival, bid.Fee);
            if (possible && Today == bid.Until)
            {
                var ask = PlusCharacter.Asks(player);
                var choice = Compare(bid.Us, bid.Them, ask?.Aim > 0, ask?.Roots > 0, ask != null);
                if (!choice.Ours)
                    booked = PlusClauses.Settle(rival, seller, player, bid.Fee, bid.Them.Months, bid.Them.Wage, bid.Them.Bonus);
                if (choice.Ours || booked) why = choice.Why;
            }
        }
        finally
        {
            if (!booked && !DataOffers.ReturnIsUserInTransfers(player)) sent.IsActiveNegolations = true;
        }
        if (possible && Today < bid.Until)
        {
            if (bid.Letter == 0 && Today >= bid.Until.AddDays(-RivalDays)) Invite(bid, player, rival);
            return;
        }
        if (booked && PaymentPlans.InTalks(sent) is { } plan) PlusContracts.Plans.Remove(plan);
        Finish(bid, sent._isActiveNegolations ? sent : null, why);
    }

    private static void Finish(Contest bid, ContractOffer? sent, Reason? reason)
    {
        _book.Live = null;
        if (sent != null)
        {
            sent.CheckDate = GlobalValues.CurrentDate.AddDays(1);
            PlusClauses.ReturnOffer(sent, bid.Answer);
            _book.Returned = bid.Answer;
        }
        Record();
        if (bid.Letter != 0 || reason != null) Result(bid, sent != null, reason); // Without a letter you never heard of the other bid.
    }
}
