using System;
using System.Collections.Generic;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PlusCharacter
{
    internal readonly record struct Quote(Request Request, PlusContracts.Terms Terms, int Reference, int Months, bool Extra)
    {
        internal double Length => Extra ? LengthMore : 0d;
        internal int Wage => Round(Reference * (1d - PlusTerms.Less(Terms) + Length));
        internal double Less => 1d - (double)Wage / Reference;
        internal static int Round(double wage) => (int)Math.Clamp(Math.Round(wage / RoundWage) * RoundWage, RoundWage, int.MaxValue);
    }

    internal static Quote? LengthPrice(DataPlayer player, int basis, int months) =>
        basis > 0 && months > 0 && Asks(player) is { Roots: not 0 } ask
            ? new Quote(ask, new(), basis, months, ask.Extra(months)) : null;

    internal static Quote? Price(DataPlayer player, PlusContracts.Terms terms, int months)
    {
        if (terms.Reference <= 0 || months <= 0 || Asks(player) is not { } ask) return null;
        var priced = ask.Price(terms, player.TransferCost);
        priced.Reference = terms.Reference;
        if (ask.Aim > 0 && priced.Promise.Less > 0 && FullStart(player)) priced.Promise = priced.Promise with { Less = 0d };
        return new(ask, priced, terms.Reference, months,
            ask.Extra(months) && PlusClauses.Decision(player) == null && !PersonCharacter.Comparing(player.Id));
    }

    private static Quote? Price(ContractOffer offer, PlusContracts.Terms terms) =>
        terms.Reference > 0 && offer.TypeContract == TypeContract.FULLTIME && DataTeam.IsOwnedByUser(offer.TeamInput)
        && DataPlayers.Get(offer.UserId) is { } player ? Price(player, terms, offer.DurationMonth) : null;

    internal static double Less(ContractOffer offer) => PlusContracts.OpenTerms(offer) is { } terms
        ? Price(offer, terms)?.Less ?? PlusTerms.Less(terms) : 0d;

    internal static int AskedWage(ContractOffer offer) => PlusContracts.OpenTerms(offer) is { } terms
        ? Price(offer, terms)?.Wage ?? 0 : 0;

    internal static bool MissingStart(ContractOffer offer) =>
        PlusContracts.OpenTerms(offer) is { } terms && Price(offer, terms) is { } price && price.Request.NeedsStart(price.Terms.Promise);

    internal static PlusContracts.Terms CurrentOffer(ContractOffer offer, PlusContracts.Terms terms)
    {
        if (terms.Reference <= 0 || PersonCharacter.Has(offer.UserId)) return terms;
        var ordinary = terms.Copy();
        foreach (var term in PlusTerms.All)
            if (terms.Ordinary?.TryGetValue(term.Id, out var less) == true)
                term.Put(ordinary, term.In(terms) with { Less = less });
        return ordinary;
    }

    internal static PlusContracts.Terms Agreed(ContractOffer offer, PlusContracts.Terms terms) =>
        Price(offer, terms)?.Terms ?? CurrentOffer(offer, terms);
}

internal sealed partial class ContractPage
{
    private int _reference;

    private void OpenTalks(ContractForm form)
    {
        _reference = 0;
        if (!CanAdd(form) || !PersonCharacter.Has(_player.Id)) return;
        PersonCharacter.LearnTerms(_player.Id);
        _reference = LastTerms(form)?.Reference is > 0 and var first ? first : _player.ComputeWage(GlobalValues.TeamId, true);
    }

    // Bonus discounts depend on the game's length multiplier and bench cut when characters rest.
    private void KeepOrdinary(PlusContracts.Terms terms, PlusContracts.Terms? last, int months, int place)
    {
        if (terms.Reference <= 0) return;
        double? usual = null;
        foreach (var term in PlusTerms.All)
        {
            var sum = term.In(terms);
            if (sum.Amount <= 0) continue;
            usual ??= (double)_player.ComputeWage(GlobalValues.TeamId, false) * NegotiationEngine.GetDurationWageMult(months);
            var less = last != null && term.In(last).Amount == sum.Amount
                ? last.Ordinary?.GetValueOrDefault(term.Id, term.In(last).Less) ?? term.In(last).Less
                : term.Less(sum.Amount, usual.Value, months, place);
            (terms.Ordinary ??= new())[term.Id] = less;
        }
    }

    private int Reference => _reference > 0 && PersonCharacter.Has(_player.Id) ? _reference : 0;
    private double Share(PlusContracts.Terms terms, int months) =>
        PlusCharacter.Price(_player, terms, months)?.Less ?? PlusTerms.Less(terms);
}
