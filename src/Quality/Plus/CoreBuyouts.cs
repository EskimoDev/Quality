using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>
/// Buying a core. The game's roster buyout keeps its letter, points and sponsors, and up to twice the players' value its price and chance. The page can
/// bid more, with a chance worked out here, and the players have to agree too. Only a bid that was
/// sent with this on has a record here. Every other one, and every one while this is off, is the game's alone. What follows a finished buyout goes on
/// while QP Contracts is on.
/// </summary>
internal static class CoreBuyouts
{
    internal static readonly string Name = Mark("Buying a core");
    internal static readonly string Help = Mark("In a roster buyout the players have to agree too. Each one who comes gets a moving bonus of two months' wage, and a promise to start if promised places are on. One buyout in 12 months, and you can't sell the players for 180 days.");
    private const string BonusId = "moving";

    /// <summary>A bid that waits for its answer, or a finished buyout of the last 12 months.</summary>
    internal sealed class Core
    {
        /// <summary>The id of the game's offer.</summary>
        public string Offer { get; set; } = "";
        public string Seller { get; set; } = "";
        public DateTime Sent { get; set; }
        /// <summary>Everyone in the bid, with the new length of the contract they asked for. 0 is for the months that are left.</summary>
        public Dictionary<string, int> Players { get; set; } = new();
        public DateTime? Bought { get; set; }
        /// <summary>Moving bonuses that aren't paid yet.</summary>
        public Dictionary<string, int> Owed { get; set; } = new();
        /// <summary>The seller's other starters.</summary>
        public List<string> LeftBehind { get; set; } = new();

        internal bool Valid => !string.IsNullOrEmpty(Offer) && !string.IsNullOrEmpty(Seller) && Players is { Count: > 0 } && Owed != null && LeftBehind != null;
        internal bool IsWithin(int days) => Bought is { } day && Today < day.AddDays(days);
    }

    private static bool _attached;
    private static (string Offer, Dictionary<string, int> Months)? _agreed; // From the check just before the sale. Afterwards they are your players, so nobody can ask again.

    internal static ConfigEntry<bool> Switch { get; private set; } = null!;
    internal static bool IsOn => _attached && Switch.Value && PlusContracts.IsActive;
    private static DateTime Today => LoanWatch.DateOf(GlobalValues.CurrentDate);

    internal static void Load(ConfigFile file) =>
        Switch = file.Bind("Quality Plus", "BuyingACore", false, "Let the players decide too when you buy several of them from one club.");

    internal static void Attach()
    {
        RosterBuyouts.WhyNot += WhyNot;
        RosterBuyouts.Sent += offer => PlusContracts.Run(() => Sent(offer));
        RosterBuyouts.Confirming += Confirming;
        RosterBuyouts.Refused += _ => PlusContracts.Run(Look);
        RosterBuyouts.Bought += purchase => PlusContracts.Run(() => Bought(purchase));
        RosterBuyouts.TurnedDown += offer => PlusContracts.Run(() => TurnedDown(offer));
        _attached = RosterBuyouts.CanWatch;
        Offers.ClosedToBids += IsKept;
        GameEvents.CareerOpened += () => _agreed = null;
        DayAdvance.After(Plugin.Id, () => PlusContracts.Run(Look));
    }

    /// <summary>Whether a player came with a core not long ago, so you can't sell them yet.</summary>
    internal static bool IsKept(DataPlayer player) =>
        PlusContracts.AnyCore(core => core.IsWithin(CoreNumbers.KeptDays) && core.Players.ContainsKey(player.Id));

    /// <summary>Whether a player lost their team-mates in a buyout not long ago and is still at that club.</summary>
    internal static bool IsLeftBehind(DataPlayer player) =>
        PlusContracts.AnyCore(core => core.IsWithin(CoreNumbers.UpsetDays) && core.Seller == player.TeamId && core.LeftBehind.Contains(player.Id));

    // What is asked. Nothing here changes anything.

    /// <summary>Why some of them won't come, one sentence for each. Empty if all of them would.</summary>
    private static List<string> Refusals(DataTeam seller, IReadOnlyList<DataPlayer> players) =>
        players.Select(p => AnswerOf(seller, p, players.Count).No).OfType<string>().ToList();

    /// <summary>A player who has left or agreed to leave can't come along.</summary>
    internal static PlusCharacter.CoreAnswer AnswerOf(DataTeam seller, DataPlayer player, int together)
    {
        if (player.TeamId != seller.Id) return new(false, true, 0, T($"{player.Nick} is no longer at {seller.Name}."), T("left the club"));
        if (DataOffers.ContractTransfers.Snapshot().Any(d => d._isActiveNegolations && d.UserId == player.Id && PlusContracts.ClubOf(MemberContract.ResolveDestinationTeamId(d)) != PlusContracts.ClubOf(seller.Id)))
            return new(false, true, 0, T($"{player.Nick} has agreed to join another club."), T("joining another club"));
        return PlusCharacter.JoinsCore(player, seller, together);
    }

    /// <summary>The record of a bid that is out, or null if it is the game's alone.</summary>
    internal static Core? RecordOf(RosterBuyoutOffer offer)
    {
        Core? found = null;
        PlusContracts.Run(() => found = PlusContracts.Cores.Find(core => core.Bought == null && core.Offer == offer.Id));
        return found;
    }

    /// <summary>Until when the club takes no bid because it said no to one, or null. Only for a new bid: a yes stays a yes.</summary>
    private static string? StillNo(DataTeam seller)
    {
        if (!PlusContracts.CoreRefusals.TryGetValue(seller.Id, out var day)) return null;
        var next = day.AddDays(CoreNumbers.RefusedDays);
        return Today < next ? T($"{seller.Name} said no to your last bid. They take a new one from {next:d MMMM yyyy}.") : null;
    }

    /// <summary>What is missing at your own club, or null. All of it can change until the sale.</summary>
    private static string? Missing(IReadOnlyList<DataPlayer> players)
    {
        if (PlusContracts.Cores.Find(core => core.Bought?.AddMonths(CoreNumbers.BetweenMonths) > Today)?.Bought is { } last)
            return T($"You can buy one core in 12 months. The next one is possible from {last.AddMonths(CoreNumbers.BetweenMonths):d MMMM yyyy}.");
        if (PlusPlaces.IsOn && !PlusCharacter.MayPromiseStarter(PlusContracts.Starters("") + players.Count - 1))
        {
            var names = string.Join(", ", PlusContracts.InUse().Where(e => e.Terms.Promise.Place == PlusPlace.Starter).Select(e => LinkFormatter.DisplayName(e.Person)));
            return T($"All {players.Count} expect to start, but you can promise only {PlusNumbers.MostStarters} players a start.")
                + (names == "" ? "" : " " + T($"These have that promise already: {names}."));
        }
        var (bonuses, severance, budget) = (Bonuses(players), Severance(players), DataFinances.Club.OperationalBudget - PlusContracts.Promised(""));
        if (bonuses + severance <= budget) return null;
        return severance == 0 ? T($"The moving bonuses come to ${bonuses:N0}, and the operating budget has only ${Math.Max(0L, budget):N0} left for them.")
            : T($"The moving bonuses come to ${bonuses:N0} and the severance for the players you release to ${severance:N0}, and the operating budget has only ${Math.Max(0L, budget):N0} left for both.");
    }

    /// <summary>What the game pays, from the same budget, to those it releases to make room.</summary>
    internal static long Severance(IEnumerable<DataPlayer> players)
    {
        var ids = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var player in players) ids.Add(player.Id);
        return RosterBuyout.ComputeReleases(GlobalValues.DataTeam, ids).Snapshot().Select(id => DataPlayers.Get(id)).Where(p => p != null).Sum(p => (long)RosterBuyoutQuote.Severance(p));
    }

    private static long BonusOf(DataPlayer player) => (long)player.Salary * CoreNumbers.BonusWages;
    internal static long Bonuses(IEnumerable<DataPlayer> players) => players.Sum(p => BonusOf(p));

    /// <summary>The highest bid, in times their value. Less than usual if the price, together with a budget it changes, would be too large for the game.</summary>
    internal static float HighestBid(DataTeam seller, IReadOnlyList<DataPlayer> players)
    {
        var room = CoreNumbers.MostMoney - Math.Max(0L, Math.Max(seller.TransferBudget, -(long)DataFinances.TransferBudget));
        var value = Math.Max(1, RosterBuyouts.Quote(players, RosterBuyoutWillingness.MinMultiplier).Price);
        return (float)Math.Clamp((double)room / value, RosterBuyoutWillingness.MinMultiplier, CoreNumbers.HighestBid);
    }

    /// <summary>The chance for a yes in percent.</summary>
    /// <param name="game">The game's own at this price, or at its highest if this is above it.</param>
    internal static int ChanceAt(int game, float multiplier)
    {
        const float highest = CoreNumbers.HighestBid;
        var most = RosterBuyoutWillingness.MaxMultiplier;
        if (multiplier <= most) return game;
        var left = (highest - Math.Min(multiplier, highest)) / (highest - most);
        return (int)Math.Round(game + (Math.Max(CoreNumbers.HighChance, game) - game) * (1d - Math.Pow(left, CoreNumbers.ChanceCurve)));
    }

    /// <summary>The game's own chance with its reasons, at its highest price if this is above it.</summary>
    internal static RosterBuyoutWillingness GameChance(DataTeam seller, IReadOnlyList<DataPlayer> players, float multiplier) =>
        RosterBuyouts.Chance(seller, players, Math.Min(multiplier, RosterBuyoutWillingness.MaxMultiplier));

    /// <summary>The chance for a yes at any price in cash.</summary>
    internal static int ChanceFor(DataTeam seller, IReadOnlyList<DataPlayer> players, float multiplier) => ChanceAt(GameChance(seller, players, multiplier).Percent, multiplier);

    /// <param name="plan">How to pay, or null for all of it at once.</param>
    internal static void Send(DataTeam seller, IReadOnlyList<DataPlayer> players, float multiplier, PaymentPlans.Choice? plan = null)
    {
        if (plan is { } choice) PaymentPlans.Send(seller, players, multiplier, choice);
        else if (multiplier <= RosterBuyoutWillingness.MaxMultiplier) RosterBuyouts.Send(seller, players, multiplier);
        else RosterBuyouts.Send(seller, players, multiplier, ChanceFor(seller, players, multiplier));
    }

    /// <summary>Whether the check just before the sale came to its end for this bid, and nobody said no.</summary>
    internal static bool HasAgreed(string offer) => _agreed?.Offer == offer;

    private static Dictionary<string, int> MonthsFor(DataTeam seller, IReadOnlyList<DataPlayer> players) =>
        players.ToDictionary(p => p.Id, p => PlusCharacter.JoinsCore(p, seller, players.Count).Months);

    private static List<DataPlayer> PlayersOf(Core core) => core.Players.Keys.Select(id => DataPlayers.Get(id)).Where(p => p != null).ToList();

    /// <summary>The game's offer for a record that is still waiting. Null if the game has ended it, or if it is for other players.</summary>
    private static RosterBuyoutOffer? OfferOf(Core core) =>
        DataOffers.GetRosterBuyout(core.Offer) is { } offer && core.Players.Keys.ToHashSet().SetEquals(offer.PlayerIds.Snapshot()) ? offer : null;

    private static string? WhyNot(DataTeam seller, IReadOnlyList<DataPlayer> players) => WhyNot(seller, players, null);

    internal static string NotAsked => T("The players could not be asked. No bid went out.");

    /// <param name="refusals">What the players have said already, or null to ask them.</param>
    internal static string? WhyNot(DataTeam seller, IReadOnlyList<DataPlayer> players, List<string>? refusals)
    {
        string? why = null;
        var failed = IsOn; // As in Confirming. Without an answer the bid would go out, and nobody would be asked later.
        PlusContracts.Run(() =>
        {
            if (IsOn) why = StillNo(seller) ?? ((refusals ?? Refusals(seller, players)) is { Count: > 0 } no ? string.Join(" ", no) : Missing(players));
            failed = false;
        });
        return failed ? NotAsked : why;
    }

    private static string? Confirming(RosterBuyoutOffer offer)
    {
        string? why = null;
        _agreed = null;
        if (PaymentPlans.Objection(offer) is { } no) return no; // Also while this is off.
        var failed = IsOn; // Until the check has come to its end. The sale can't be undone, so an error has to count as a no.
        PlusContracts.Run(() =>
        {
            if (IsOn && PlusContracts.Cores.Find(c => c.Bought == null && c.Offer == offer.Id) is { } core) why = Objection(offer, core);
            failed = false;
        });
        return failed ? T("The players could not be asked. Nobody has moved.") : why;
    }

    private static string? Objection(RosterBuyoutOffer offer, Core core)
    {
        if (OfferOf(core) == null) return T("These aren't the players you made the bid for. Nobody has moved.");
        var players = PlayersOf(core);
        if (DataTeams.Get(core.Seller) is not { } seller || players.Count != core.Players.Count) return null; // The game has its own answer to someone who is gone.
        var why = Refusals(seller, players) is { Count: > 0 } no ? string.Join(" ", no) : Missing(players);
        if (why == null) _agreed = (offer.Id, core.Players); // With the lengths that were shown with the bid.
        return why;
    }

    // What happens

    private static void Sent(RosterBuyoutOffer offer)
    {
        if (!IsOn || DataTeams.Get(offer.SellerTeamId) is not { } seller) return;
        var players = offer.PlayerIds.Snapshot().Select(id => DataPlayers.Get(id)).Where(p => p != null).ToList();
        if (string.IsNullOrEmpty(offer.Id) || players.Count == 0) return;
        var months = MonthsFor(seller, players);
        PlusContracts.Cores.RemoveAll(core => core.Bought == null); // The game has one bid at a time.
        PlusContracts.Cores.Add(new() { Offer = offer.Id, Seller = seller.Id, Sent = Today, Players = months });
        PaymentPlans.BidSent(offer, players);

        var words = T($"If they come, you pay ${Bonuses(players):N0} in moving bonuses from the operating budget.");
        var longer = string.Join(", ", players.Where(p => months[p.Id] > 0).Select(p => p.Nick));
        if (longer != "") words += " " + T($"New contracts of {PersonNumbers.Long} months at the same wage: {longer}.");
        Messages.Show(words, 12f);
    }

    /// <summary>The club's own no. It can come on the day thread.</summary>
    private static void TurnedDown(RosterBuyoutOffer offer)
    {
        if (IsOn && offer.SellerTeamId is { Length: > 0 } seller) PlusContracts.CoreRefusals[seller] = Today;
    }

    /// <summary>
    /// After each day, and after a refused sale. A bid the game has ended goes without a word, as the game writes its own letter. One that a player no
    /// longer agrees to ends here, with one email.
    /// </summary>
    private static void Look()
    {
        // A bid that is now for other players keeps its record. Without one it would be the game's alone.
        PlusContracts.Cores.RemoveAll(core => core.Bought is { } day ? day.AddMonths(CoreNumbers.BetweenMonths) <= Today : DataOffers.GetRosterBuyout(core.Offer) == null);
        foreach (var (club, day) in PlusContracts.CoreRefusals.ToList())
            if (day.AddDays(CoreNumbers.RefusedDays) <= Today) PlusContracts.CoreRefusals.Remove(club);
        foreach (var core in PlusContracts.Cores.ToList())
        {
            if (core.Bought != null) Pay(core);
            else if (IsOn && OfferOf(core) is { } offer && DataTeams.Get(core.Seller) is { } seller
                && Refusals(seller, PlayersOf(core)) is { Count: > 0 } no && RosterBuyout.Withdraw(offer))
            {
                PlusContracts.Cores.Remove(core);
                Emails.Send(T($"The roster buyout from {seller.Name} is off"),
                    T($"Your bid for players of {Emails.Link(seller)} has ended. Nobody moves and nothing is paid.") + "\n\n" + string.Join("\n", no));
            }
        }
    }

    /// <summary>The game has moved everyone, with their wages and the months that were left.</summary>
    private static void Bought(RosterPurchase purchase)
    {
        var agreed = _agreed;
        _agreed = null;
        PaymentPlans.Bought(purchase);
        if (PlusContracts.Cores.Find(c => c.Bought == null && c.Offer == purchase.Offer) is not { } core) return;
        if (agreed is not var (offer, months) || offer != core.Offer)
        {
            PlusContracts.Cores.Remove(core); // Confirmed while this was off, so it was the game's own buyout.
            return;
        }

        (core.Bought, core.Players) = (Today, months);
        core.Owed = purchase.Players.ToDictionary(p => p.Id, p => (int)Math.Min(int.MaxValue, BonusOf(p)));
        core.LeftBehind = purchase.LeftBehind.Select(p => p.Id).ToList();
        foreach (var player in purchase.Players)
        {
            if (months.TryGetValue(player.Id, out var length) && length > 0)
            {
                var end = player.Contract.StartDate.AddMonths(length);
                if (end.Ticks > player.Contract.EndDate.Ticks) player.Contract.EndDate = end;
            }
            if (PlusContracts.Start(player) is not { } terms || !PlusPlaces.IsOn) continue;
            terms.Promise = new(PlusPlace.Starter, PlusPlace.Starter); // It took nothing off the wage.
            PlusContracts.Recount(player.Id);
        }
        foreach (var player in purchase.LeftBehind) player.ApplyMentalShift(-CoreNumbers.UpsetMorale, MentalChangeReason.LockerRoomToxicity);

        var sum = core.Owed.Values.Sum(amount => (long)amount);
        Pay(core);
        if (core.Owed.Count == 0) Messages.Show(T($"Moving bonuses paid: ${sum:N0}."), 10f);
    }

    /// <summary>Tries again on later days if a payment didn't get into the game's books. A player who has left gets nothing more.</summary>
    private static void Pay(Core core)
    {
        foreach (var (id, sum) in core.Owed.ToList())
        {
            var player = DataPlayers.Get(id);
            var terms = player != null && DataTeam.IsOwnedByUser(player.TeamId ?? "") ? PlusContracts.For(player) : null;
            if (terms == null || PlusContracts.WasPaid(terms, BonusId)
                || PlusContracts.TryPay(terms, BonusId, tag => PlusTerms.Book(sum, T($"Moving bonus for {player!.Nick}"), tag))) core.Owed.Remove(id);
        }
    }
}
