namespace Quality;

/// <summary>The numbers of buying a core. The points a star needs are in <see cref="PlusNumbers"/> and <see cref="PersonNumbers"/>.</summary>
internal static class CoreNumbers
{
    // Up to twice the players' value the chance is the game's own. From there it climbs to HighChance at HighestBid, first quickly and then more slowly:
    // 35% at 2 times becomes 47% at 3, 58% at 4, 66% at 5 and 70% at 6. A club that is at HighChance or more by then keeps its chance.
    internal const float HighestBid = 6f; // Times their value. The game's own window stops at 2.
    internal const int HighChance = 70; // Percent.
    internal const double ChanceCurve = 1.5; // 1 would be a straight line.
    internal const long MostMoney = 2_000_000_000; // Dollars. The game's sums turn negative a little above this.

    internal const int Together = 3; // Players. So many make a core.
    internal const int SettledMonths = 24; // Months at a club after which someone who likes to stay won't move.
    internal const int BonusWages = 2; // Months of wage, for each player who comes.
    internal const int BetweenMonths = 12; // Months between two buyouts.
    internal const int RefusedDays = 60; // Days in which a club that said no takes no other bid.
    internal const int KeptDays = 180; // Days in which none of them can be sold.
    internal const int UpsetDays = 60; // Days in which the starters left behind are easier to get.
    internal const int UpsetMorale = 1; // The game's steps of morale.
}
