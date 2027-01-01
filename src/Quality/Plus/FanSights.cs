using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>What moved the fans of your club. The numbers are saved, so new ones go to the end.</summary>
internal enum FanReason { Title, Signs, Leaves, Slump }

internal sealed record FanMark(DateTime Month, FanReason Kind, string Name, double Change);

/// <param name="Months">The fans at each count, the oldest first. Nothing before the first count.</param>
/// <param name="Marks">What moved them most, by month.</param>
/// <param name="Starters">Your five, the best known first, and how many fans would leave with each.</param>
/// <param name="Next">The day of the next count.</param>
internal sealed record FanSight(DataTeam Club, double All, double Loyal, int Pay, int LoyalPay, List<(DateTime Month, double All)> Months, List<FanMark> Marks,
    List<(DataPlayer Player, double Brings)> Starters, double? Viewers, DateTime Next);

/// <summary>What the Fans page asks, and the months it shows.</summary>
internal static partial class Finances
{
    internal const int BringsFrom = Star + 1;
    private const int MostMarks = 4, SlumpsApart = 4; // Months. Closer ones are one slump, and its worst month gets the mark.

    private sealed class FanMonth
    {
        /// <summary>The month of the count, as 202603.</summary>
        public int Month { get; set; }
        public double All { get; set; }
        /// <summary>What moved them since the count before.</summary>
        public List<FanMove> Why { get; set; } = new();

        internal bool Valid() => Month / 100 is > 0 and < 9999 && Month % 100 is >= 1 and <= 12 && double.IsFinite(All) && All >= 0
            && Why != null && Why.All(w => w != null && Enum.IsDefined(w.Kind) && w.Name != null && double.IsFinite(w.Change));
    }

    private sealed class FanMove
    {
        public FanReason Kind { get; set; }
        /// <summary>Of the tournament or the player.</summary>
        public string Name { get; set; } = "";
        public double Change { get; set; }
    }

    private static void Remember(Book book, DateTime from, double before, double now, List<FanMove> why)
    {
        var month = MonthOf(Date(Today));
        if (book.History.Count == 0) book.History.Add(new() { Month = MonthOf(from), All = before });
        book.History.Add(new() { Month = month, All = now, Why = why });
        book.History.RemoveAll(m => m.Month < month - 100); // A year ago.
    }

    /// <summary>Everything for the Fans page, or null while the option is off. Changes nothing.</summary>
    internal static FanSight? FansNow()
    {
        lock (Gate)
        {
            if (!IsActive || GlobalValues.DataTeam is not { } club) return null;
            var book = _open!;
            var crowd = book.Fans.GetValueOrDefault(club.Id) ?? NewCrowd(club, Place(club));
            var today = Date(Today);
            var history = book.Club == club.Id ? book.History : new(); // After a move while it was off they are those of the club before until the day is settled.
            var starters = club.GetMainSquadPlayers().Snapshot().Where(p => p != null).OrderByDescending(p => p.PrRating).Take(5).Select(p => (p, crowd.Casual * Pull(p.PrRating))).ToList();
            return new(club, crowd.All, crowd.Loyal, Rounded(crowd.LoyalSpend + crowd.CasualSpend), Rounded(crowd.LoyalSpend),
                history.Select(m => (FirstOf(m), m.All)).ToList(), MarksOf(history), starters, SixMonths(club), new DateTime(today.Year, today.Month, 1).AddMonths(1));
        }
    }

    private static DateTime FirstOf(FanMonth month) => new(month.Month / 100, month.Month % 100, 1);

    /// <summary>The largest changes, one for each month. What moved the first month was before the curve.</summary>
    private static List<FanMark> MarksOf(List<FanMonth> months)
    {
        var marks = new List<FanMark>();
        foreach (var mark in months.Skip(1).SelectMany(m => m.Why.Select(w => new FanMark(FirstOf(m), w.Kind, w.Name, w.Change))).Where(m => Math.Abs(m.Change) >= 1).OrderByDescending(m => Math.Abs(m.Change)))
        {
            if (marks.Count == MostMarks) break;
            if (!marks.Exists(m => m.Month == mark.Month || m.Kind == FanReason.Slump && mark.Kind == FanReason.Slump && Apart(m.Month, mark.Month) < SlumpsApart)) marks.Add(mark);
        }
        return marks.OrderBy(m => m.Month).ToList();

        static int Apart(DateTime a, DateTime b) => Math.Abs((a.Year - b.Year) * Year + a.Month - b.Month);
    }
}
