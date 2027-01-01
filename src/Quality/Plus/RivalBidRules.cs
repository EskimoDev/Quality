using System;
using System.Linq;
using static Quality.PlusNumbers;

namespace Quality;

internal static partial class RivalBids
{
    internal sealed record Offer(int Wage, int Bonus, int Months, PlusPlace Place, int Rank, bool Friend)
    {
        internal double Pay => Wage + (double)Bonus / Months;
    }

    internal enum Reason { Pay, Place, Rank, Friends, Length, Tie }

    // All differences favour us when positive. The largest advantage on the winning side explains the choice.
    internal static (bool Ours, Reason Why) Compare(Offer us, Offer them, bool ambitious, bool loyal, bool personality)
    {
        var rank = us.Rank == them.Rank ? 0 : us.Rank == 0 ? -1 : them.Rank == 0 ? 1
            : Math.Clamp((them.Rank - us.Rank) / (double)RivalRankGap, -1, 1);
        var parts = new[]
        {
            (Reason.Pay, (us.Pay - them.Pay) / Math.Max(us.Pay, them.Pay)),
            (Reason.Place, us.Place.CompareTo(them.Place) * RivalStart),
            (Reason.Rank, rank * (RivalRank + (ambitious ? RivalAmbition : 0))),
            (Reason.Friends, personality ? us.Friend.CompareTo(them.Friend) * RivalFriend : 0),
            (Reason.Length, loyal ? Math.Clamp((us.Months - them.Months) / (double)RivalMonthGap, -1, 1) * RivalLength : 0)
        };
        var total = parts.Sum(p => p.Item2);
        return (total >= 0, total == 0 ? Reason.Tie : parts.OrderByDescending(p => p.Item2 * Math.Sign(total)).First().Item1);
    }
}
