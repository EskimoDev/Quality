using System;
using System.Collections.Generic;
using System.Linq;

namespace Quality;

/// <summary>
/// The numbers and the arithmetic of payment plans. Nothing here knows the game, its texts or another file of ours, so this file can be compiled and
/// checked alone. Days and money come in as arguments. Divisions round down unless a comment says otherwise.
/// </summary>
internal static class PlanRules
{
    internal const int MostPlans = 3; // At the same time, open bids included.
    internal const int LeastTotal = 250_000; // For one player. A core has no lowest price.
    internal const int LessPerYear = 10; // Percent that later money counts less, for each year of the plan.
    internal const int KnownPlace = 100, UnknownLess = 5; // World ranking, and percent less below it.
    internal const int LateLess = 20, LateMonths = 12; // Percent less after a payment that was very late, and for how long.
    internal const int LeastPercent = 20, MostPercent = 80, PercentStep = 5; // Of the total, for the part up front.
    internal const int DueDay = 25; // Of each month.
    internal const int IncomeMonths = 3; // Full calendar months that make the regular income.
    internal const int FeeDays = 14, FeePercent = 5; // Days late, and percent of that payment, added once.
    internal const int StopDays = 60; // Days late. From here on no bids with a fee.
    internal const int DiscountPayments = 12, DiscountPercent = 10; // Payments not due yet, and percent off them for paying at once.
    internal const int Rounding = 1_000; // A higher total goes up to the next of these.

    /// <summary>The lengths there are, in months. One payment a month.</summary>
    internal static readonly int[] Lengths = { 12, 24, 36 };

    // The part of a plan the rules work with. PaymentPlans.Plan adds the rest and is what the career's file holds.

    /// <summary>What is owed, and when the next payment comes due.</summary>
    internal class Debt
    {
        public List<Player> Players { get; set; } = new();
        public int Months { get; set; }
        public int Monthly { get; set; }
        /// <summary>Not due yet.</summary>
        public int Left { get; set; }
        /// <summary>Due and not paid, oldest first.</summary>
        public List<LatePart> Late { get; set; } = new();
        /// <summary>The next 25th. Null once nothing is left to come due.</summary>
        public DateTime? Next { get; set; }
        /// <summary>The last day <see cref="Step"/> looked at.</summary>
        public DateTime? Seen { get; set; }
    }

    /// <summary>Someone the plan pays for.</summary>
    internal sealed class Player
    {
        public string Id { get; set; } = "";
        /// <summary>The market value on the day of the bid.</summary>
        public int Value { get; set; }
        /// <summary>Sold, and the fee has gone to the plan. What it didn't cover is carried by the others.</summary>
        public bool Settled { get; set; }
    }

    /// <summary>A payment that is due.</summary>
    internal sealed class LatePart
    {
        public int Sum { get; set; }
        public int Days { get; set; }
        public int Fee { get; set; }
    }

    // What a plan is worth

    /// <summary>How many percent of the later money count for the seller.</summary>
    internal static int Share(int months, bool isRankedTop100, bool wasLate) =>
        100 - LessPerYear * months / 12 - (isRankedTop100 ? 0 : UnknownLess) - (wasLate ? LateLess : 0);

    /// <summary>What the plan counts for as cash.</summary>
    internal static int Worth(int total, int first, int share) => Int(first + ((long)total - first) * share / 100);

    /// <summary>The part up front.</summary>
    internal static int First(int total, int percent) => Int((long)total * percent / 100);

    internal static int Monthly(int total, int first, int months) => Int(((long)total - first) / months);

    /// <summary>The next payment. The last one takes what the division left over.</summary>
    internal static int Due(int left, int monthly, int months) => left <= (long)monthly + months ? left : monthly;

    /// <summary>How many payments are still to come due.</summary>
    internal static int Count(int left, int monthly, int months) =>
        left <= 0 ? 0 : Math.Max(1, left / monthly + (left % monthly > months ? 1 : 0));

    // Whether you can have one

    /// <summary>
    /// The average of the last full calendar months, fewer in a young career, or null without one. The month the career began in counts only if that was
    /// on the 1st.
    /// </summary>
    internal static int? Income(IEnumerable<(DateTime Day, int Sum)> bookings, DateTime careerStart, DateTime today)
    {
        var end = new DateTime(today.Year, today.Month, 1);
        var months = Enumerable.Range(1, IncomeMonths).Count(back => end.AddMonths(-back) >= careerStart.Date);
        if (months == 0) return null;
        var start = end.AddMonths(-months);
        return Int(bookings.Where(b => b.Day >= start && b.Day < end).Sum(b => (long)b.Sum) / months);
    }

    /// <summary>The most all payments of a month can come to.</summary>
    internal static int Limit(long income, long wages) => Int(Math.Max(0L, (income - wages) / 2));

    internal enum Reason { None, Late14, TooMany, TooSmall, NoIncome, BelowValue, Limit, Budget }

    /// <summary>A plan before it is sent, and how you stand.</summary>
    /// <param name="Plans">All other plans of any state. Leave out the one this bid would replace.</param>
    /// <param name="Value">The market value, or null if the player may not know it. The club then simply refuses.</param>
    /// <param name="Income">From <see cref="PlanRules.Income"/>.</param>
    /// <param name="Budget">The transfer budget, or what all five budgets hold together if that is less.</param>
    internal sealed record Facts(IReadOnlyList<Debt> Plans, bool IsCore, int Total, int First, int Months, int Share, long? Value, int? Income, long Wages, long Budget);

    /// <summary>The first thing that is in the way of a plan.</summary>
    internal static Reason WhyNot(Facts facts)
    {
        var monthly = Monthly(facts.Total, facts.First, facts.Months);
        if (facts.Plans.Any(plan => plan.Late.Exists(part => part.Days >= FeeDays))) return Reason.Late14;
        if (facts.Plans.Count >= MostPlans) return Reason.TooMany;
        if (!facts.IsCore && facts.Total < LeastTotal) return Reason.TooSmall;
        if (facts.Income is not { } income) return Reason.NoIncome;
        if (Worth(facts.Total, facts.First, facts.Share) < facts.Value) return Reason.BelowValue; // Never true for an unknown value.
        if (facts.Plans.Sum(plan => (long)plan.Monthly) + monthly > Limit(income, facts.Wages)) return Reason.Limit;
        return (long)facts.First + monthly > facts.Budget ? Reason.Budget : Reason.None;
    }

    internal enum ChoiceKind { MoreNow, Shorter, HigherTotal }

    /// <summary>A plan the club would take.</summary>
    internal sealed record Choice(ChoiceKind Kind, int Total, int Percent, int Months, int First, int Monthly, int Worth);

    /// <summary>Up to three plans that are worth the cash price a club has named. One that doesn't exist is left out.</summary>
    /// <param name="share">Of the present length, from <see cref="Share"/>.</param>
    internal static List<Choice> Offers(int total, int percent, int months, int share, int ask)
    {
        var choices = new List<Choice>();
        for (var more = percent + PercentStep; more <= MostPercent; more += PercentStep)
            if (Add(ChoiceKind.MoreNow, total, more, months)) break;
        foreach (var shorter in Lengths.Where(length => length < months).OrderByDescending(length => length))
            if (Add(ChoiceKind.Shorter, total, percent, shorter)) break;

        // Each part of the total counts in full or by its share. Rounded up, so that it is never just short of the price.
        var step = (percent * 100L + (100L - percent) * share) * Rounding;
        var higher = (ask * 10_000L + step - 1) / step * Rounding;
        if (higher > total && higher <= int.MaxValue) Add(ChoiceKind.HigherTotal, (int)higher, percent, months);
        return choices;

        bool Add(ChoiceKind kind, int all, int part, int length)
        {
            var first = First(all, part);
            var worth = Worth(all, first, share + LessPerYear * (months - length) / 12); // The other two parts of the share stay the same.
            if (worth < ask) return false;
            choices.Add(new(kind, all, part, length, first, Monthly(all, first, length), worth));
            return true;
        }
    }

    // From day to day

    /// <summary>The first 25th after this day.</summary>
    internal static DateTime NextDue(DateTime day) => FromGap(day.Date.AddDays(1));

    /// <summary>The first 25th from this day on, for the first day after a gap.</summary>
    internal static DateTime FromGap(DateTime day)
    {
        var due = new DateTime(day.Year, day.Month, DueDay);
        return day.Date <= due ? due : due.AddMonths(1);
    }

    internal enum TodoKind { Pay, Missed, Fee, Stopped }

    /// <summary>Something to do after a day. All but <see cref="TodoKind.Pay"/> are letters.</summary>
    /// <param name="Sum">Pay and Stopped: the payment with its fee. Missed: the payment. Fee: only the fee.</param>
    /// <param name="Missing">Missed: what is missing for this payment and every older one.</param>
    /// <param name="Day">Missed: the day it gets a fee. Fee: the day until which plans count for less, for the book.</param>
    internal sealed record Todo(TodoKind Kind, LatePart Part, int Sum, int Missing = 0, DateTime? Day = null);

    /// <summary>
    /// Moves a running plan on to this day. Call it once a day. A payment that can be made is only named here and stays in <see cref="Debt.Late"/>: take
    /// its part out once it is in the game's books. If the booking fails, the next day names it again.
    /// </summary>
    /// <param name="available">The transfer budget and the unallocated money, or what all five budgets hold together if that is less.</param>
    internal static List<Todo> Step(Debt plan, DateTime today, long available)
    {
        var todo = new List<Todo>();
        today = today.Date;
        if (plan.Seen?.Date >= today) return todo;
        // After days nobody looked at, a 25th that has passed is left out, and the days a payment is late stood still.
        if (plan.Seen?.Date.AddDays(1) < today && plan.Next?.Date < today) plan.Next = FromGap(today);

        foreach (var part in plan.Late) part.Days++;
        if (plan.Left > 0 && plan.Next?.Date <= today) ComeDue(plan);

        var paid = 0;
        for (; paid < plan.Late.Count && Owed(plan.Late[paid]) <= available; paid++)
        {
            var part = plan.Late[paid];
            available -= Owed(part);
            todo.Add(new(TodoKind.Pay, part, Int(Owed(part))));
        }

        var unpaid = 0L;
        for (var i = paid; i < plan.Late.Count; i++)
        {
            var part = plan.Late[i];
            if (part.Days == FeeDays && part.Fee == 0)
            {
                part.Fee = Int((long)part.Sum * FeePercent / 100);
                todo.Add(new(TodoKind.Fee, part, part.Fee, Day: today.AddMonths(LateMonths)));
            }
            unpaid += Owed(part);
            if (part.Days == 0) todo.Add(new(TodoKind.Missed, part, part.Sum, Int(unpaid - available), today.AddDays(FeeDays)));
            if (part.Days == StopDays && i == paid) todo.Add(new(TodoKind.Stopped, part, Int(Owed(part)))); // With an older one unpaid it has stopped already.
        }
        plan.Seen = today;
        return todo;
    }

    /// <summary>The next payment is due now. Only while something is left.</summary>
    internal static void ComeDue(Debt plan)
    {
        var due = Due(plan.Left, plan.Monthly, plan.Months);
        plan.Left -= due;
        plan.Late.Add(new() { Sum = due });
        plan.Next = plan.Left > 0 ? plan.Next?.AddMonths(1) : null;
    }

    /// <summary>Whether a payment is so late that no bid with a fee can go out.</summary>
    internal static bool IsStopped(Debt plan) => plan.Late.Exists(part => part.Days >= StopDays);

    internal static bool IsOver(Debt plan) => plan.Left <= 0 && plan.Late.Count == 0;

    // Paying more than the monthly payment

    private static long Owed(LatePart part) => (long)part.Sum + part.Fee;
    internal static long Owed(Debt plan) => plan.Late.Sum(part => Owed(part)) + plan.Left;

    /// <summary>What it costs to end the plan now.</summary>
    internal static int PayOff(Debt plan) =>
        Int(Owed(plan) - (Count(plan.Left, plan.Monthly, plan.Months) >= DiscountPayments ? (long)plan.Left * DiscountPercent / 100 : 0L));

    /// <summary>How much of what is owed belongs to this player, by value among those not settled. The last one has all of it.</summary>
    internal static int SoldShare(Debt plan, string player)
    {
        var open = plan.Players.Where(p => !p.Settled).ToList();
        return open.Find(p => p.Id == player) is { } sold ? Int(Owed(plan) * sold.Value / open.Sum(p => (long)p.Value)) : 0;
    }

    /// <summary>Takes a sum off what is owed, the oldest late payment first and its fee before the rest of it. Returns how much of it was needed.</summary>
    internal static int Lump(Debt plan, int sum)
    {
        var rest = Math.Max(0, sum);
        var given = rest;
        while (rest > 0 && plan.Late.Count > 0)
        {
            var part = plan.Late[0];
            var fee = Math.Min(rest, part.Fee);
            part.Fee -= fee;
            rest -= fee;
            var main = Math.Min(rest, part.Sum);
            part.Sum -= main;
            rest -= main;
            if (part.Sum == 0) plan.Late.RemoveAt(0);
        }
        var early = Math.Min(rest, plan.Left);
        plan.Left -= early;
        if (plan.Left == 0) plan.Next = null;
        return given - rest + early;
    }

    // The game's sums are int.
    private static int Int(long sum) => (int)Math.Clamp(sum, int.MinValue, int.MaxValue);
}
