using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>One term that can be in a contract: a switch, a sum with a limit, and how much less the player asks for it.</summary>
/// <param name="Id">For its payments and the name of its field on the page.</param>
/// <param name="Name">In English, like the help.</param>
/// <param name="Switch">Whether new offers can have it. What is agreed or offered already stays.</param>
/// <param name="MostWages">The largest sum, in months of the asked wage.</param>
/// <param name="Worth">The share of the asked wage it takes off, from the sum, the asked wage, the months and the club's place in the world ranking (0 without one).</param>
/// <param name="About">What it comes to, for the line below the field.</param>
internal sealed record PlusTerm(string Id, string Name, string Help, ConfigEntry<bool> Switch, int MostWages, Func<double, double, int, int, double> Worth,
    Func<int, string> About, Func<PlusContracts.Terms, PlusContracts.Sum> In, Action<PlusContracts.Terms, PlusContracts.Sum> Put)
{
    internal bool IsOn => Switch.Value;
    internal int Most(double asked) => (int)Math.Min(int.MaxValue, Math.Floor(asked * MostWages));
    internal double Less(int sum, double asked, int months, int place) => sum <= 0 || asked <= 0d || months <= 0 ? 0d : Math.Min(PlusNumbers.MostLess, Worth(sum, asked, months, place));
}

/// <summary>The terms there are, and the payments they lead to. A new term is one more entry in <see cref="All"/>.</summary>
internal static class PlusTerms
{
    internal static IReadOnlyList<PlusTerm> All { get; private set; } = Array.Empty<PlusTerm>();
    private static PlusTerm _signing = null!, _title = null!;
    internal static bool HasSigning => _signing.IsOn;
    internal static bool HasTitle => _title.IsOn;

    internal static void Load(ConfigFile file)
    {
        _signing = new("signing", Mark("Signing bonus"), Mark("Paid once, on the first day, from the operating budget. It stays with the player, even if you sell. The longer the contract, the less it counts for each month."),
            file.Bind("Quality Plus", "SigningBonus", false, "Offer players a signing bonus for a lower wage."), PlusNumbers.SigningMostWages,
            (sum, asked, months, _) => Math.Min(PlusNumbers.SigningMostLess, sum / months * PlusNumbers.SigningWorth / asked),
            _ => T("Paid once, on the first day"), terms => terms.Signing, (terms, sum) => terms.Signing = sum);
        _title = new("title", Mark("Title bonus, tier 1 win"), Mark("Paid the same day from the operating budget, which can go below zero. Everyone whose contract had it when the tournament started gets it, played or not. Only titles of the team they signed for count, the main team or the academy. It counts most at a club in the top 10, and hardly at all below #30."),
            file.Bind("Quality Plus", "TitleBonus", false, "Offer players a bonus for each title for a lower wage."), PlusNumbers.TitleMostWages,
            (sum, asked, _, place) => sum / asked * (place is 0 or > PlusNumbers.TitleMiddlePlace ? PlusNumbers.TitleOtherLess
                : place > PlusNumbers.TitleTopPlace ? PlusNumbers.TitleMiddleLess : PlusNumbers.TitleTopLess),
            sum => sum <= 0 ? T("Only if the team wins") : T($"Only if the team wins. Major ${TitleFor(TournamentType.Major, sum):N0}, tier 2 ${TitleFor(TournamentType.T2, sum):N0}"),
            terms => terms.Title, (terms, sum) => terms.Title = sum);
        All = new[] { _signing, _title };
    }

    /// <summary>What a title pays. The game's tiers aren't in the order of their value.</summary>
    internal static int TitleFor(TournamentType tier, int sum) => tier switch
    {
        TournamentType.Major => (int)(sum * PlusNumbers.TitleMajor),
        TournamentType.T1 => sum,
        TournamentType.T2 => (int)(sum * PlusNumbers.TitleTier2),
        _ => 0,
    };

    /// <summary>How much less the player asks for all of them together, with the promised place. Below 0 they ask more.</summary>
    internal static double Less(PlusContracts.Terms terms)
    {
        var place = PlusPlaces.IsOn ? terms.Promise.Less : 0d; // A promise that rests is worth nothing.
        var clause = PlusClauses.IsOn ? terms.Clause.Less : 0d;
        return Math.Min(PlusNumbers.MostLess, All.Sum(t => t.In(terms).Less) + Math.Max(0d, place) + Math.Max(0d, clause))
            + Math.Min(0d, place) + Math.Min(0d, clause);
    }

    /// <summary>The operating budget without the signing bonuses that are promised to others.</summary>
    internal static long Budget(DataUser except) => DataFinances.Club.OperationalBudget - PlusContracts.Promised(except.Id);

    internal static void Attach()
    {
        Negotiations.AsksLess += PlusCharacter.Less;
        Negotiations.AskedWage += PlusCharacter.AskedWage;
        Negotiations.Refuses += offer => PlusPlaces.Refuses(offer) || PlusStars.Refuses(offer) || PlusCharacter.MissingStart(offer);
        Negotiations.ContractAgreed += PlusContracts.Agreed;
        GameEvents.Signed += _ => PaySigning();
        DayAdvance.After(Plugin.Id, PaySigning); // For a contract that began while Quality Plus was off.
        GameEvents.TournamentFinished += tournament => PlusContracts.Run(() => PayTitle(tournament));
    }

    private static void PaySigning() => PlusContracts.Run(() =>
    {
        foreach (var (person, terms) in PlusContracts.InUse())
            if (terms.Signing.Amount > 0)
                PlusContracts.TryPay(terms, _signing.Id, tag => Book(terms.Signing.Amount, T($"Signing bonus for {person.Nick}"), tag));
    });

    internal static bool IsSigningPaid(PlusContracts.Terms terms) => PlusContracts.Has(terms, _signing.Id);

    private static void PayTitle(DataTournament tournament)
    {
        var winner = tournament.FinalList.Snapshot().FirstOrDefault(f => f.Place == 1)?.TeamId;
        if (string.IsNullOrEmpty(winner) || !DataTeam.IsOwnedByUser(winner)) return;
        var paid = 0L;
        // The contracts of the first day count. A renewal, a sale or a place on the bench since then can't take the bonus away.
        foreach (var (person, terms, sum) in BonusesFor(tournament, winner != GlobalValues.TeamId))
            if (PlusContracts.TryPay(terms, $"{_title.Id}-{tournament.Id}", tag => Book(sum, T($"Title bonus for {person.Nick}, {tournament.Name}"), tag))) paid += sum;
        if (paid > 0) Messages.Show(T($"{tournament.Name} won. Title bonuses paid: ${paid:N0}."), 10f);
    }

    /// <summary>What each player with a title bonus gets if the main team, or the academy, wins this tournament.</summary>
    internal static List<(DataUser Person, PlusContracts.Terms Terms, int Sum)> BonusesFor(DataTournament tournament, bool academy) =>
        PlusContracts.InUse(LoanWatch.DateOf(tournament.DateStart)).Where(e => e.Terms.Academy == academy)
            .Select(e => (e.Person, e.Terms, Sum: TitleFor(tournament.Tier, e.Terms.Title.Amount))).Where(e => e.Sum > 0).ToList();

    internal static void Book(int sum, string what, string tag) =>
        FinancesEventEngine.Instance.FinanceOperation(-sum, FinanceType.CONTRACT, $"{what} {tag}", DataFinances.Club);
}
