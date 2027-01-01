using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>How far a goal is. Without a share there is nothing to count, only who is at the club today.</summary>
internal sealed record SponsorGoalSight(string Text, string Now, double Share, bool Done, bool Behind, DataPlayer? Player = null);

internal sealed record SponsorReach(double Fans, double Viewers, double Stars, double Rating)
{
    internal double Total => Fans + Viewers + Stars + Rating;
}

internal sealed record SponsorPreview(int Base, List<string> Goals, int Bonus, SponsorReach Reach, int Required, bool Interested);

/// <summary>A goal in an offer: a few large words, and what they mean.</summary>
internal sealed record OfferedGoal(SponsorGoal Kind, string Title, string Detail);

/// <summary>What the Sponsors page shows about one sponsor. Nothing in it can change the deal.</summary>
/// <param name="Base">A month on a Safe deal.</param>
/// <param name="Paid">The last payment, or null before the first.</param>
/// <param name="IsNew">Signed, still waiting for the email with the deals.</param>
/// <param name="Letter">The day of the email that asks, for the answer.</param>
/// <param name="Expected">The viewers of six months when it was signed, or 0 while nobody knows.</param>
internal sealed record SponsorSight(DataSponsor Sponsor, SponsorDeal Deal, int Base, int Fixed, int? Paid, bool IsNew, DateTime Start, DateTime End, int DaysLeft, bool Leaves, bool GoesOn,
    SponsorQuestion Asks, int Letter, DateTime Until, double Expected, double? Viewers, IReadOnlyList<SponsorGoalSight> Goals, int Bonus, DateTime? PaidOn)
{
    /// <summary>Viewers now as a part of those at the signing. The sponsor leaves below a half.</summary>
    internal double? Reached => Expected > 0 && Viewers is { } now ? now / Expected : null;
    internal DateTime Renewal => End.AddMonths(-1);
}

/// <summary>What the Sponsors page asks. Everything comes from the rules in SponsorDeals.cs.</summary>
internal static partial class Finances
{
    /// <summary>The part of a deal that comes every month.</summary>
    internal static int FixedOf(SponsorDeal kind, int sum) => kind switch { SponsorDeal.Audience => Rounded(sum * 0.75), SponsorDeal.Results => Rounded(sum * 0.6), _ => sum };

    /// <summary>The most a deal can pay on top of that.</summary>
    internal static int MostExtra(SponsorDeal kind, int sum) => kind switch { SponsorDeal.Audience => Rounded(sum * 0.5), SponsorDeal.Results => Rounded(sum * 0.8), _ => 0 };

    private static (int Day, string Club, double? Best) _usual;
    private static (int Day, int Count, Dictionary<string, (int Sum, DateTime Day)> Sums) _payments = (0, 0, new());

    private static GoalPool? _preview;

    private static void ForgetSights() => (_usual, _payments, _preview) = (default, (0, 0, new()), null);

    internal static void ForgetPreview()
    {
        lock (Gate) _preview = null;
    }

    internal static SponsorPreview Preview(DataSponsor sponsor)
    {
        lock (Gate)
        {
            var club = GlobalValues.DataTeam;
            var sum = Bases(club, club.GetSponsors().Snapshot().Where(s => s != null && s.Id != sponsor.Id).Append(sponsor))[sponsor.Id];
            if (_preview == null || _preview.Day != Today || _preview.Club != club.Id) _preview = new(club);
            var goals = Fit(GoalsFor(club, sponsor, _preview), SponsorDeal.Safe, Long);
            return new(sum, goals.Select(GoalText).ToList(), BonusOf(sum, Long), ReachOf(club), Tiers[(int)sponsor.Tier].Reach, Cheats.SponsorsSign || Wants(sponsor));
        }
    }

    internal static int BonusRoom()
    {
        lock (Gate) return Room(_open!, GlobalValues.DataTeam);
    }

    internal static DateTime NextPayment()
    {
        var today = Date(Today);
        var pay = new DateTime(today.Year, today.Month, PayDay);
        return pay > today ? pay : pay.AddMonths(1);
    }

    /// <summary>All sponsors of the club, those that ask something first.</summary>
    internal static List<SponsorSight> Sights()
    {
        lock (Gate)
        {
            if (!IsActive || GlobalValues.DataTeam is not { } club) return new();
            var sponsors = club.GetSponsors().Snapshot().Where(s => s != null).ToList();
            var (bases, payments, viewers) = (Bases(club, sponsors), LastPayments(), SixMonths(club));
            return sponsors.Select(sponsor =>
            {
                var known = _open!.Sponsors.GetValueOrDefault(sponsor.Id);
                var (deal, sum) = (known ?? NewDeal(SponsorDeal.Safe, Long), bases[sponsor.Id]);
                var hasPaid = payments.TryGetValue(sponsor.Id, out var paid) && known?.Paid == MonthOf(paid.Day);
                return new SponsorSight(sponsor, deal.Deal, sum, FixedOf(deal.Deal, sum), hasPaid ? paid.Sum : null, known == null,
                    Date(deal.Start), Date(deal.End), deal.End - Today, deal.Leaves, deal.Next != null || deal.Told && !deal.Leaves && deal.Asks == SponsorQuestion.None,
                    deal.Asks, deal.Letter, Date(deal.Until), deal.Expected, viewers, deal.Goals.Select(g => SightOf(g, deal, club)).ToList(), GoalBonus(sum, deal), hasPaid ? paid.Day : null);
            }).OrderBy(s => s.Asks == SponsorQuestion.None).ThenByDescending(s => (int)s.Sponsor.Tier).ThenBy(s => s.Sponsor.Id, StringComparer.Ordinal).ToList();
        }
    }

    // The whole sentence of the email doesn't fit on a card.
    private static string GoalText(Goal goal) => goal.Kind == SponsorGoal.Country ? T($"A player from {Translations.Country(goal.Who)} on the last day") : Text(goal);

    private static SponsorGoalSight SightOf(Goal goal, Contract deal, DataTeam club)
    {
        if (goal.Done) return new(Text(goal), T("Done"), 1, true, false);
        if (goal.Kind is SponsorGoal.Events or SponsorGoal.Places)
        {
            var count = Math.Min(goal.Kind == SponsorGoal.Events ? deal.Events : deal.TopFours, goal.Target);
            return new(Text(goal), T($"{count} of {goal.Target}"), goal.Target > 0 ? count / (double)goal.Target : 0, false, false);
        }
        var isHere = IsHere(goal, club);
        return new(GoalText(goal), isHere ? T("Yes, today") : T("Not today"), isHere ? 1 : 0, false, !isHere, goal.Kind == SponsorGoal.Keep ? DataPlayers.Get(goal.Who) : null);
    }

    /// <summary>What each sponsor paid last. The books of a long career are large, so they are only read again after something was booked.</summary>
    private static Dictionary<string, (int Sum, DateTime Day)> LastPayments()
    {
        var books = DataFinances.Club.Transactions;
        if (_payments.Day == Today && _payments.Count == books.Count) return _payments.Sums;
        const string mark = "[QP:sponsor:";
        var sums = new Dictionary<string, (int, DateTime)>();
        foreach (var booking in books.Snapshot())
        {
            if (booking.TypeTransaction != FinanceType.SPONSOR || booking.Description is not { } text || text.IndexOf(mark, StringComparison.Ordinal) is not (>= 0 and var at)) continue;
            var (from, to) = (at + mark.Length, text.LastIndexOf(':'));
            if (to > from) sums[text[from..to]] = (booking.Amount, LoanWatch.DateOf(booking.Date)); // The books are in the order of the days.
        }
        _payments = (Today, books.Count, sums);
        return sums;
    }

    /// <summary>What the best place of a month was worth on average in the last year, from 0 to 1. Null while there are too few days.</summary>
    private static double? UsualBest(DataTeam club)
    {
        if (_usual.Day == Today && _usual.Club == club.Id) return _usual.Best;
        var days = Math.Min(365, Today - Day(LoanWatch.DateOf(GlobalValues.StartGameDate)));
        double? best = days < FewestDays ? null : Math.Min(1, Finished(days).Select(t => (Month: MonthOf(LoanWatch.DateOf(t.DateEnd)), Worth: PlaceIn(t, club) is { } place ? Worth(place) : 0))
            .GroupBy(t => t.Month).Sum(month => month.Max(t => t.Worth)) * (365 / 12.0) / days);
        _usual = (Today, club.Id, best);
        return best;
    }

    /// <summary>
    /// What a deal would pay a month if the next year is like the last one: as many viewers, and the same places. Null if nobody can say yet.
    /// The shared limit isn't in it.
    /// </summary>
    internal static int? Likely(SponsorDeal kind, int sum)
    {
        lock (Gate)
        {
            if (kind != SponsorDeal.Results) return sum; // As many viewers as at the signing make it whole.
            return UsualBest(GlobalValues.DataTeam) is { } best ? Rounded(sum * (0.6 + 0.8 * best)) : null;
        }
    }

    /// <summary>The goals a contract would have, and the bonus for each.</summary>
    internal static (List<OfferedGoal> Goals, int Bonus) GoalsIn(string sponsor, SponsorDeal kind, int months, int sum)
    {
        lock (Gate)
        {
            if (_open?.Sponsors.GetValueOrDefault(sponsor) is not { } deal) return (new(), 0);
            return (Fit(deal.Offered, kind, months).Select(goal => goal.Kind switch
            {
                SponsorGoal.Events => new OfferedGoal(goal.Kind, T(goal.Target, "1 event", $"{goal.Target} events"), T("to play before the contract ends")),
                SponsorGoal.Places => new OfferedGoal(goal.Kind, T(goal.Target, "1 top four", $"{goal.Target} top fours"), T("at events before the contract ends")),
                SponsorGoal.Keep => new OfferedGoal(goal.Kind, T($"Keep {DataPlayers.Get(goal.Who)?.Nick ?? "?"}"), T("still with you on the last day")),
                _ => new OfferedGoal(goal.Kind, Translations.Country(goal.Who), T("a player from there on the last day"))
            }).ToList(), BonusOf(sum, months));
        }
    }

    /// <summary>What the club has to show to sponsors: fans, viewers of six months, and its best-known player.</summary>
    internal static (double Fans, double? Viewers, DataPlayer? Star) Standing()
    {
        lock (Gate)
        {
            var club = GlobalValues.DataTeam;
            return (Fans(club), SixMonths(club), club.GetMainSquadPlayers().Snapshot().OrderByDescending(p => p.PrRating).FirstOrDefault());
        }
    }
}
