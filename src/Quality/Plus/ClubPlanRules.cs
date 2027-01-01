using System.Linq;

namespace Quality;

/// <summary>What another club can offer in parts. Only numbers, like <see cref="PlanRules"/>, which has the arithmetic.</summary>
internal static class ClubPlanRules
{
    internal const int LeastPercent = 30, MostPercent = 50; // Of the total, for the part when the player moves.
    internal const int MostClubs = 3; // That offer a plan or owe you at the same time. One plan each.
    internal const int GiftShare = 3; // The payments of a month are at most a third of what the game gives the club in one.
    internal const double CashShare = 0.6; // Of its transfer budget, the most the game lets a club pay at once.
    internal const double BigShare = 0.5; // A cash bid above this share of the budget can come with a plan,
    internal const int OneIn = 2; // in one of so many cases,
    internal const double Better = 1.05; // which is then worth this much more.
    internal const int Rounds = 3; // The game's clubs agree to a price before this round, not in it.
    internal const int LeastPoints = -5; // And only above this score.

    /// <summary>The lengths there are, in months. The shortest one that works is offered.</summary>
    internal static readonly int[] Lengths = { 12, 24 };

    internal static int Last(int total, int first, int months) => PlanRules.Monthly(total, first, months) + (total - first) % months;

    /// <summary>The first plan that is worth the price and that the club can pay, or null.</summary>
    /// <param name="ask">What it has to be worth as cash. Up to a thousand less if it would otherwise be above <paramref name="most"/>.</param>
    /// <param name="most">What the club would give for the player if it had the money.</param>
    /// <param name="cash">Its bid in cash. The part up front is never the same sum, so that the two deals can be told apart.</param>
    /// <param name="now">The most it can pay at once.</param>
    /// <param name="gift">What the game gives it in a month.</param>
    internal static PlanRules.Choice? Best(int ask, int most, int cash, bool isRankedTop100, long now, long gift)
    {
        if (ask > most || ask < PlanRules.LeastTotal) return null;
        foreach (var months in Lengths)
        {
            var share = PlanRules.Share(months, isRankedTop100, false);
            for (var percent = MostPercent; percent >= LeastPercent; percent -= PlanRules.PercentStep)
            {
                // From a total of 1 only the way over a higher total is left.
                if (PlanRules.Offers(1, percent, months, share, ask).LastOrDefault(c => c.Kind == PlanRules.ChoiceKind.HigherTotal) is not { } plan) continue;
                if (plan.Worth > most)
                {
                    var total = plan.Total - PlanRules.Rounding;
                    var first = PlanRules.First(total, percent);
                    plan = plan with { Total = total, First = first, Monthly = PlanRules.Monthly(total, first, months), Worth = PlanRules.Worth(total, first, share) };
                }
                var last = Last(plan.Total, plan.First, months);
                if (plan.Worth > cash && plan.Worth <= most && plan.First != cash && plan.First <= now && plan.Monthly > 0 && (long)last * GiftShare <= gift) return plan;
            }
        }
        return null;
    }
}
