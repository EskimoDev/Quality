using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;
using QualityLib;
using static Quality.CardParts;

namespace Quality;

internal static partial class PlusClauses
{
    internal static readonly string Name = Mark("Release clauses");
    internal static readonly string Help = Mark("A lower price can save wages. After 90 days a club that bids the price goes straight to the player. You have 7 days to offer a new contract. You can use other clubs' clauses too.");
    internal static ConfigEntry<bool> Switch { get; private set; } = null!;
    internal static bool IsOn => _attached && Switch.Value && PlusContracts.IsActive;
    private static DateTime Today => LoanWatch.DateOf(GlobalValues.CurrentDate);

    internal sealed record Use(string Buyer, string Seller, string Player, DateTime Day);
    internal sealed record Renewal(string Id, int Wage, int Months, PlusContracts.Terms Terms);
    internal sealed record Bid(string Id, string Buyer, int Fee, int Wage, int Months, PlusPlace Place, DateTime Until)
    {
        public Renewal? Answer { get; set; }
        internal bool Valid => !string.IsNullOrEmpty(Id) && !string.IsNullOrEmpty(Buyer) && Fee > 0 && Wage > 0 && Months > 0
            && Enum.IsDefined(Place) && Until != default && (Answer == null || Answer is { Wage: > 0, Months: > 0, Terms: { Valid: true, Bid: null } });
    }

    internal static void Load(ConfigFile file)
    {
        Switch = file.Bind("Quality Plus", "ReleaseClauses", false, "Allow release clauses in player contracts at your club and others.");
        Market = file.Bind("Quality Plus", "ClubsUseClauses", false, "Other clubs use each other's release clauses, and more of their new signings get one. Needs ReleaseClauses.");
    }

    internal static int Most(int value) => (int)Math.Min(int.MaxValue, (long)value * PlusNumbers.MostValue);

    internal static void Sign(PlusContracts.Terms terms, DataPlayer player, DateTime start, DateTime? usableFrom = null)
    {
        var value = player.TransferCost;
        terms.Clause = value <= 0 ? new() : new(Math.Clamp(terms.Clause.Amount, value * PlusNumbers.LeastValue, Most(value)));
        terms.UsableFrom = usableFrom ?? start.AddDays(PlusNumbers.RestDays);
    }

    internal static PlusContracts.Terms? NewSigning(Signing signing)
    {
        if (!IsOn || signing.IsLoan || signing.IsLoanReturn || signing.IsRenewal || signing.To is not { } team
            || DataTeam.IsOwnedByUser(team) || signing.Person.TryCast<DataPlayer>() is not { TransferCost: > 0 } player) return null;
        var place = TeamPage.PlaceOf(DataTeam.ResolveOwningClub(team) ?? team); // 0 for a club that isn't ranked.
        var isTop = MarketIsOn && place is > 0 and <= PlusNumbers.BelowPlace;
        if (!MarketIsOn && (place <= PlusNumbers.BelowPlace || player.Age > PlusNumbers.ClauseAge)) return null;
        if (System.Random.Shared.Next(isTop ? PlusNumbers.TopOneIn : MarketIsOn ? PlusNumbers.MarketOneIn : PlusNumbers.OneIn) != 0) return null;

        var (least, most) = isTop ? (PlusNumbers.TopMinValue, PlusNumbers.TopMaxValue) : (PlusNumbers.AiMinValue, PlusNumbers.AiMaxValue);
        var multiple = least + System.Random.Shared.NextDouble() * (most - least);
        var terms = new PlusContracts.Terms { Clause = new((int)Math.Min(int.MaxValue, Math.Round(player.TransferCost * multiple))) };
        Sign(terms, player, LoanWatch.DateOf(player.Contract.StartDate));
        return terms;
    }

    internal static bool Has(PlusContracts.Terms terms) => IsOn && terms.Clause.Amount > 0;

    private static PlusContracts.Terms? Current(DataPlayer player) =>
        IsOn && player.Contract is { TypeContract: TypeContract.FULLTIME } && PlusContracts.For(player) is { Clause.Amount: > 0 } terms ? terms : null;

    // A player can renew and clubs can move someone to the academy. Neither resets a buyer's clock.
    private static bool CanUse(string buyer, DataPlayer player)
    {
        var seller = PlusContracts.ClubOf(player.TeamId);
        return !PlusContracts.AnyUse(u => u.Buyer == buyer && (u.Seller == seller && u.Day.AddDays(PlusNumbers.ClubDays) > Today
            || u.Player == player.Id && u.Day.AddMonths(PlusNumbers.RetryMonths) > Today));
    }

    internal static bool Available(DataPlayer player) => !player.WillRetire && !player.Retired && !DataOffers.ReturnIsUserInTransfers(player)
        && player.PhysicalStatus is not { CurrentStatus: not (PhysicalStatusType.Active or PhysicalStatusType.OnEvent or PhysicalStatusType.Vacation) };

    private static PlusContracts.Terms? Ready(DataPlayer player, string buyer) =>
        Current(player) is { Bid: null } terms && terms.UsableFrom <= Today && Available(player) && CanUse(buyer, player) ? terms : null;

    internal static int? Price(DataPlayer player) => Current(player)?.Clause.Amount;
    internal static DateTime? Decision(DataPlayer player) => BidFor(player)?.Until;
    internal static Bid? BidFor(DataPlayer player) => Current(player)?.Bid;

    /// <summary>Whether rival clubs could use the clause today for less than the player is worth.</summary>
    internal static bool IsLow(DataPlayer player) =>
        Current(player) is { Bid: null } terms && terms.UsableFrom <= Today && Available(player) && terms.Clause.Amount < MarketValue.Of(player);

    internal static void AddRow(Deal deal, List<(string Label, Action<RectTransform, float> Draw)> fields)
    {
        if (deal.IsLoan || Current(deal.Player) is not { } terms) return;
        var buyer = deal.IsSelling ? PlusContracts.ClubOf(deal.Other?.Id) : GlobalValues.TeamId;
        var ready = Ready(deal.Player, buyer) != null;
        var label = terms.Bid != null ? T("Cannot decline") : ready ? T("No talks with their club") : T("Clause rests");
        fields.Add((label, (box, width) => OneLine(box, Deal.Money(terms.Clause.Amount), 16f, White, 0f, 0f, width, 34f, least: Least)
            .Tooltip(terms.Bid is { } bid ? T($"Offer a new contract before {bid.Until:d MMMM yyyy}.") : T(Help))));
    }
}
