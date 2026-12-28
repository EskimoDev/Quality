using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>The arithmetic of payment plans, with made-up numbers. The career is never touched.</summary>
internal static class PlanRuleTests
{
    private const string Rules = "PlanRules";

    internal static void Register()
    {
        Test("shares and worth", Worths);
        Test("payments and how many are left", Payments);
        Test("a plan of 36 months to its end", ToTheEnd);
        Test("regular income and the monthly limit", Incomes);
        Test("what is in the way of a plan", Reasons);
        Test("the next 25th", Days);
        Test("a payment that is late for 60 days", LatePayment);
        Test("days nobody looked at", Gap);
        Test("paying off early", PayingOff);
        Test("a player of a core is sold", Sold);
        Test("a lump sum", Lumps);
        Test("three plans for a named price", Choices);

        static void Test(string name, Action run) => Tests.BuiltIn("plus: payment plans, " + name, Mod, () => { run(); return Enumerable.Empty<Wait>(); });
    }

    // Quality's own functions and classes, by name

    private static T Rule<T>(string name, params object?[] values) => (T)Ask(Rules, name, values)!;

    private static void Case<T>(T expected, string name, params object?[] values) =>
        Same(expected, Rule<T>(name, values), $"{name}({string.Join(", ", values)})");

    /// <summary>One of Quality's classes, from an object with the same property names.</summary>
    private static object Make(string type, object like) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(like), AccessTools.TypeByName($"Quality.{Rules}+{type}") ?? throw new TestFailed($"Quality.{Rules}.{type} is gone"))!;

    private static object Debt(int months, int monthly, int left, DateTime? next = null, DateTime? seen = null, params (int Sum, int Days, int Fee)[] late) =>
        Make("Debt", new { Months = months, Monthly = monthly, Left = left, Next = next, Seen = seen, Late = late.Select(part => new { part.Sum, part.Days, part.Fee }) });

    private static object Core(int left, params int[] values) =>
        Make("Debt", new { Months = 24, Monthly = 100_000, Left = left, Players = values.Select((value, i) => new { Id = $"player {i + 1}", Value = value }) });

    /// <summary>korz in example C, on the day before the payment that will be late.</summary>
    private static object Korz() => Debt(24, 75_000, 975_000, new(2029, 1, 25), new(2029, 1, 24));

    /// <summary>The same on 7 February 2029, with that payment 13 days late.</summary>
    private static object LateKorz() => Debt(24, 75_000, 900_000, new(2029, 2, 25), new(2029, 2, 7), (75_000, 13, 0));

    private static int Left(object plan) => Read<int>(plan, "Left");
    private static string Next(object plan) => Text(Read<DateTime?>(plan, "Next"));
    private static string Text(DateTime? day) => day is { } d ? $"{d.Year}-{d.Month}-{d.Day}" : "none";

    /// <summary>Sum, days and fee of each late payment.</summary>
    private static string Late(object plan) => string.Join(", ", Read<IList>(plan, "Late").Cast<object>()
        .Select(part => $"{Read<int>(part, "Sum")}/{Read<int>(part, "Days")}/{Read<int>(part, "Fee")}"));

    /// <summary>One day, with every payment that is asked for booked.</summary>
    private static List<string> Step(object plan, DateTime day, long available)
    {
        var said = new List<string>();
        foreach (var todo in ((IEnumerable)Ask(Rules, "Step", plan, day, available)!).Cast<object>().ToList())
        {
            var kind = Read<object>(todo, "Kind").ToString();
            if (kind == "Pay") Read<IList>(plan, "Late").Remove(Read<object>(todo, "Part"));
            said.Add($"{kind} {Read<int>(todo, "Sum")}" + (kind == "Missed" ? $" missing {Read<int>(todo, "Missing")}" : "")
                + (Read<DateTime?>(todo, "Day") is { } until ? $" {Text(until)}" : ""));
        }
        return said;
    }

    /// <summary>Every day from the first to the last. Returns what happened, with the day in front.</summary>
    private static string Run(object plan, DateTime first, DateTime last, long available)
    {
        var said = new List<string>();
        for (var day = first; day <= last; day = day.AddDays(1)) said.AddRange(Step(plan, day, available).Select(what => $"{Text(day)}: {what}"));
        return string.Join("; ", said);
    }

    // The tests

    private static void Worths()
    {
        Case(90, "Share", 12, true, false);
        Case(80, "Share", 24, true, false);
        Case(70, "Share", 36, true, false);
        Case(65, "Share", 36, false, false);
        Case(45, "Share", 36, false, true);
        Case(70, "Share", 12, true, true);

        Case(840_000, "Worth", 1_000_000, 200_000, 80);
        Case(7_600_000, "Worth", 10_000_000, 2_000_000, 70);
        Case(8_360_000, "Worth", 11_000_000, 2_200_000, 70);
        Case(7_920_000, "Worth", 11_000_000, 2_200_000, 65);
        Case(1_512_000, "Worth", 1_800_000, 360_000, 80);
        Case(230_000, "Worth", 250_001, 50_000, 90);
        Case(1_680_000_000, "Worth", 2_000_000_000, 400_000_000, 80); // More than an int on the way.

        Case(2_200_000, "First", 11_000_000, 20);
        Case(50_000, "First", 250_001, 20);
        Case(1_600_000_000, "First", 2_000_000_000, 80);
    }

    private static void Payments()
    {
        Case(244_444, "Monthly", 11_000_000, 2_200_000, 36);
        Case(75_000, "Monthly", 2_400_000, 600_000, 24);
        foreach (var (left, monthly, months, due, count) in new[]
        {
            (8_800_000, 244_444, 36, 244_444, 36),
            (488_904, 244_444, 36, 244_444, 2),
            (244_460, 244_444, 36, 244_460, 1),
            (900_000, 75_000, 24, 75_000, 12),
            (130_000, 75_000, 24, 75_000, 2),
            (55_000, 75_000, 24, 55_000, 1),
            (20, 75_000, 24, 20, 1),
            (0, 75_000, 24, 0, 0),
        })
        {
            Case(due, "Due", left, monthly, months);
            Case(count, "Count", left, monthly, months);
        }
    }

    private static void ToTheEnd()
    {
        var start = new DateTime(2029, 1, 10);
        var plan = Debt(36, 244_444, 8_800_000, Rule<DateTime>("NextDue", start), start);
        var (paid, count, last, day) = (0L, 0, 0, start);
        while (!Rule<bool>("IsOver", plan))
        {
            day = day.AddDays(1);
            Check(day.Year < 2033, "the plan never ends");
            foreach (var what in Step(plan, day, 300_000))
            {
                Check(what.StartsWith("Pay "), $"with enough money: {what}");
                Same(25, day.Day, "the day of a payment");
                last = int.Parse(what[4..]);
                (paid, count) = (paid + last, count + 1);
            }
        }
        Same((8_800_000L, 36, 244_460), (paid, count, last), "the sum of the payments, how many there were, and the last one");
        Same("2031-12-25", Text(day), "the day of the last payment");
        Same("none", Next(plan), "the payment after the last one");
        Same("", Run(plan, day.AddDays(1), day.AddDays(40), 300_000), "what happens after the end");
    }

    private static void Incomes()
    {
        var today = new DateTime(2029, 2, 7);
        var old = new DateTime(2027, 6, 1);
        var bookings = new List<(DateTime Day, int Sum)>
        {
            (new(2028, 10, 31), 5_000_000), (new(2028, 11, 1), 900_000), (new(2028, 12, 1), 400_000), (new(2028, 12, 31, 23, 0, 0), 500_001),
            (new(2029, 1, 31, 23, 0, 0), 900_001), (new(2029, 2, 1), 7_000_000),
        };
        Case(900_000, "Income", bookings, old, today);
        Case(900_001, "Income", bookings, new DateTime(2028, 12, 15), today); // Only January.
        Case(900_001, "Income", bookings, new DateTime(2028, 12, 1), today); // December and January.
        Case<int?>(null, "Income", bookings, new DateTime(2029, 1, 15), today);
        bookings[4] = (bookings[4].Day, 100_001);
        Case(500_001, "Income", bookings, new DateTime(2028, 12, 1), today); // Tells these two months from January alone.
        Case(100_001, "Income", bookings, new DateTime(2028, 12, 2), today);

        Case(279_426, "Limit", 900_000L, 341_147L);
        Case(179_426, "Limit", 700_000L, 341_147L);
        Case(179_426, "Limit", 610_000L, 251_147L);
        Case(0, "Limit", 200_000L, 251_147L);
    }

    private static void Reasons()
    {
        Same("BelowValue", WhyNot(total: 10_000_000), "A for 10 million");
        Same("None", WhyNot(total: 10_000_000, value: null), "A for 10 million, with a value you don't know");
        Same("None", WhyNot(), "A for 11 million");
        Same("BelowValue", WhyNot(share: 65), "A for 11 million, below #100");
        Same("Limit", WhyNot(income: 700_000), "A with an income of 700,000");
        Same("Budget", WhyNot(budget: 2_444_443), "A with a budget one short");
        Same("None", WhyNot(budget: 2_444_444), "A with a budget that is just enough");
        Same("NoIncome", WhyNot(income: null), "A without a full month");

        // Another plan of 34,982 a month brings all of them to the limit of 279,426.
        Same("None", WhyNot(plans: new[] { Other(34_982) }), "all plans at the limit");
        Same("Limit", WhyNot(plans: new[] { Other(34_983) }), "all plans one above the limit");
        Same("None", WhyNot(plans: new[] { Other(1), Other(1) }), "a third plan");
        Same("TooMany", WhyNot(plans: new[] { Other(1), Other(1), Other(1) }), "a fourth plan");
        Same("None", WhyNot(plans: new[] { Other(1, 13) }), "a payment 13 days late");
        Same("Late14", WhyNot(plans: new[] { Other(1, 14) }), "a payment 14 days late");

        Same("TooSmall", WhyNot(total: 249_999, core: false, value: 1), "one player for 249,999");
        Same("None", WhyNot(total: 250_000, core: false, value: 1), "one player for 250,000");
        Same("None", WhyNot(total: 249_999, value: 1), "a core for 249,999");

        // The order, when everything is in the way at once.
        Same("Late14", WhyNot(249_999, 45, 9_000_000, null, 0, false, Other(1, 20), Other(1), Other(1)), "everything at once");
        Same("TooMany", WhyNot(249_999, 45, 9_000_000, null, 0, false, Other(1), Other(1), Other(1)), "everything but a late payment");
        Same("TooSmall", WhyNot(249_999, 45, 9_000_000, null, 0, false), "without other plans");
        Same("NoIncome", WhyNot(250_000, 45, 9_000_000, null, 0, false), "for enough money");
        Same("BelowValue", WhyNot(250_000, 45, 9_000_000, 0, 0, false), "with a full month");
        Same("Limit", WhyNot(250_000, 45, 1, 0, 0, false), "above the value");
        Same("Budget", WhyNot(250_000, 45, 1, 900_000, 0, false), "with an income");

        static object Other(int monthly, int days = -1) => days < 0 ? Debt(36, monthly, monthly * 36) : Debt(36, monthly, monthly * 35, null, null, (monthly, days, 0));

        // Example A: 20% up front over 36 months.
        static string WhyNot(int total = 11_000_000, int share = 70, long? value = 8_000_000, int? income = 900_000, long budget = 2_500_000, bool core = true, params object[] plans) =>
            Ask(Rules, "WhyNot", Make("Facts", new
            {
                Plans = plans, IsCore = core, Total = total, First = Rule<int>("First", total, 20), Months = 36, Share = share, Value = value, Income = income,
                Wages = 341_147L, Budget = budget,
            }))!.ToString()!;
    }

    private static void Days()
    {
        foreach (var (day, after, from) in new[]
        {
            (new DateTime(2029, 2, 24), "2029-2-25", "2029-2-25"),
            (new DateTime(2029, 2, 25), "2029-3-25", "2029-2-25"),
            (new DateTime(2029, 2, 26), "2029-3-25", "2029-3-25"),
            (new DateTime(2029, 12, 26), "2030-1-25", "2030-1-25"),
            (new DateTime(2029, 12, 31), "2030-1-25", "2030-1-25"),
            (new DateTime(2029, 2, 25, 18, 0, 0), "2029-3-25", "2029-2-25"),
        })
        {
            Same(after, Text(Rule<DateTime>("NextDue", day)), $"the first 25th after {Text(day)}");
            Same(from, Text(Rule<DateTime>("FromGap", day)), $"the first 25th from {Text(day)} on");
        }
    }

    private static void LatePayment()
    {
        const long tooLittle = 53_000;
        var plan = Korz();
        Same("Missed 75000 missing 22000 2029-2-8", string.Join("; ", Step(plan, new(2029, 1, 25), tooLittle)), "25 January");
        Same((900_000, "75000/0/0", "2029-2-25"), (Left(plan), Late(plan), Next(plan)), "the plan on 25 January");
        Same("", string.Join("; ", Step(plan, new(2029, 1, 25), 1_000_000)), "the same day again, with money");
        Same("75000/0/0", Late(plan), "the late payment after the same day again");

        Same("", Run(plan, new(2029, 1, 26), new(2029, 2, 7), tooLittle), "the next 13 days");
        Same("75000/13/0", Late(plan), "7 February");
        Same("Fee 3750 2030-2-8", string.Join("; ", Step(plan, new(2029, 2, 8), tooLittle)), "8 February");
        Same("75000/14/3750", Late(plan), "the late payment on 8 February");

        Same("2029-2-25: Missed 75000 missing 100750 2029-3-11; 2029-3-11: Fee 3750 2030-3-11; 2029-3-25: Missed 75000 missing 179500 2029-4-8",
            Run(plan, new(2029, 2, 9), new(2029, 3, 25), tooLittle), "9 February to 25 March");
        Check(!Rule<bool>("IsStopped", plan), "the stop came after 59 days");
        Same("Stopped 78750", string.Join("; ", Step(plan, new(2029, 3, 26), tooLittle)), "26 March");
        Check(Rule<bool>("IsStopped", plan), "no stop after 60 days");
        Same("75000/60/3750, 75000/29/3750, 75000/1/0", Late(plan), "the late payments on 26 March");

        Same("Pay 78750", string.Join("; ", Step(plan, new(2029, 3, 27), 100_000)), "27 March");
        Same("75000/30/3750, 75000/2/0", Late(plan), "the late payments on 27 March");
        Check(!Rule<bool>("IsStopped", plan), "the stop is still there after the payment");
        Same(750_000, Left(plan), "what isn't due yet on 27 March");

        // Paid on the last day without a fee.
        plan = LateKorz();
        Same("Pay 75000", string.Join("; ", Step(plan, new(2029, 2, 8), 75_000)), "8 February with just enough");

        // A payment that didn't get into the books is asked for again, and nothing is lost.
        plan = LateKorz();
        Ask(Rules, "Step", plan, new DateTime(2029, 2, 8), 75_000L);
        Same("75000/14/0", Late(plan), "the late payment after a booking that failed");
        Same("Pay 75000", string.Join("; ", Step(plan, new(2029, 2, 9), 75_000)), "the day after a booking that failed");
    }

    private static void Gap()
    {
        var plan = Korz();
        Run(plan, new(2029, 1, 25), new(2029, 2, 9), 53_000);
        Same("75000/15/3750", Late(plan), "the last day before the gap");
        Same("", string.Join("; ", Step(plan, new(2029, 3, 20), 53_000)), "the first day after the gap");
        Same(("75000/16/3750", "2029-3-25", 900_000), (Late(plan), Next(plan), Left(plan)), "the plan after the gap");
        Same("2029-3-25: Missed 75000 missing 100750 2029-4-8", Run(plan, new(2029, 3, 21), new(2029, 3, 25), 53_000), "until the next 25th");

        plan = LateKorz();
        Same("Pay 75000; Pay 75000", string.Join("; ", Step(plan, new(2029, 3, 25), 150_000)), "back on a 25th");
        Same((825_000, "2029-4-25"), (Left(plan), Next(plan)), "the plan after coming back on a 25th");

        plan = LateKorz();
        Step(plan, new(2029, 2, 20), 0);
        Same("2029-2-25", Next(plan), "a 25th that hasn't passed in the gap");
    }

    private static void PayingOff()
    {
        var plan = LateKorz();
        Case(885_000, "PayOff", plan);
        Step(plan, new(2029, 2, 8), 0);
        Case(888_750, "PayOff", plan);
        Case(360_000, "PayOff", Debt(12, 60_000, 360_000)); // zyvox, with 6 left.
        Case(825_000, "PayOff", Debt(24, 75_000, 825_000)); // 11 left.
        Case(810_000, "PayOff", Debt(24, 75_000, 900_000)); // 12 left.
    }

    private static void Sold()
    {
        var plan = Core(8_000_000, 4_000_000, 2_500_000, 1_500_000);
        var players = Read<IList>(plan, "Players");
        Sell(1, 4_000_000, 4_000_000);
        Sell(2, 2_500_000, 2_500_000);
        Sell(3, 1_500_000, 1_500_000);
        Check(Rule<bool>("IsOver", plan), "the plan goes on after all three were sold");

        // What a sale doesn't cover stays with the others.
        plan = Core(8_000_000, 4_000_000, 2_500_000, 1_500_000);
        players = Read<IList>(plan, "Players");
        Sell(1, 4_000_000, 1_000_000);
        Same(4_375_000, Rule<int>("SoldShare", plan, "player 2"), "the second share after a poor sale");
        Same(0, Rule<int>("SoldShare", plan, "player 1"), "the share of someone sold already");
        Same(0, Rule<int>("SoldShare", plan, "nobody"), "the share of a stranger");

        Same(700_000, Rule<int>("SoldShare", Core(700_000, 3), "player 1"), "the share of a single player");
        Same(1_000_000_000, Rule<int>("SoldShare", Core(2_000_000_000, 1_000_000_000, 500_000_000, 500_000_000), "player 1"), "a share of a very large sum");

        void Sell(int number, int share, int fee)
        {
            Same(share, Rule<int>("SoldShare", plan, $"player {number}"), $"the share of player {number}");
            Same(fee, Rule<int>("Lump", plan, Math.Min(share, fee)), $"what the plan took for player {number}");
            var player = players[number - 1]!;
            player.GetType().GetProperty("Settled")!.SetValue(player, true);
        }
    }

    private static void Lumps()
    {
        var plan = LateKorz();
        Same(975_000, Rule<int>("Lump", plan, 1_000_000), "what is taken of 1,000,000");
        Check(Rule<bool>("IsOver", plan), "the plan isn't over");
        Same("none", Next(plan), "the next payment of a plan that is over");

        plan = LateKorz();
        Same(400_000, Rule<int>("Lump", plan, 400_000), "what is taken of 400,000");
        Same((575_000, ""), (Left(plan), Late(plan)), "the plan after 400,000");
        Case(8, "Count", Left(plan), 75_000, 24);

        plan = LateKorz();
        Rule<int>("Lump", plan, 30_000);
        Same((900_000, "45000/13/0"), (Left(plan), Late(plan)), "the plan after 30,000");

        // The fee goes first, and doesn't come back.
        plan = Debt(24, 75_000, 900_000, new(2029, 2, 25), new(2029, 2, 9), (75_000, 15, 3_750));
        Rule<int>("Lump", plan, 5_000);
        Same("73750/15/0", Late(plan), "a late payment with a fee after 5,000");
        Same("", string.Join("; ", Step(plan, new(2029, 2, 10), 0)), "the day after");
        Same(0, Rule<int>("Lump", plan, 0), "what is taken of nothing");
    }

    private static void Choices()
    {
        Same("MoreNow 1800000 45% 810000 + 24 x 41250 = 1602000; Shorter 1800000 20% 360000 + 12 x 120000 = 1656000; HigherTotal 1905000 20% 381000 + 24 x 63500 = 1600200",
            Offers(1_800_000, 20, 24, 80, 1_600_000), "B");
        Same("HigherTotal 1905000 80% 1524000 + 12 x 31750 = 1866900", Offers(1_800_000, 80, 12, 90, 1_866_000), "with nothing else to change");
        // 24 months are enough, so 12 aren't named.
        Check(Offers(1_800_000, 20, 36, 70, 1_500_000).Contains("Shorter 1800000 20% 360000 + 24 x 60000 = 1512000"), "the longest shorter time isn't chosen");
        Check(!Offers(1_800_000, 20, 24, 80, 1_790_000).Contains("Shorter"), "a shorter time that isn't enough is offered");

        // The higher total is never short of the price, and 1,000 less would be.
        foreach (var share in new[] { 45, 65, 70, 90 })
            for (var ask = 1_600_000; ask < 1_600_050; ask++)
            {
                var total = ((IEnumerable)Ask(Rules, "Offers", 1_600_000, 25, 36, share, ask)!).Cast<object>().Where(c => Read<object>(c, "Kind").ToString() == "HigherTotal").Select(c => Read<int>(c, "Total")).Single();
                Check(WorthOf(total) >= ask && WorthOf(total - 1_000) < ask, $"{total} is the wrong total for {ask} and a share of {share}");
                int WorthOf(int all) => Rule<int>("Worth", all, Rule<int>("First", all, 25), share);
            }

        static string Offers(int total, int percent, int months, int share, int ask) => string.Join("; ", ((IEnumerable)Ask(Rules, "Offers", total, percent, months, share, ask)!).Cast<object>()
            .Select(c => $"{Read<object>(c, "Kind")} {Read<int>(c, "Total")} {Read<int>(c, "Percent")}% {Read<int>(c, "First")} + {Read<int>(c, "Months")} x {Read<int>(c, "Monthly")} = {Read<int>(c, "Worth")}"));
    }
}
