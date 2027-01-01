using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using HarmonyLib;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>
/// Payment plans in a career: what leaves the budgets, what the seller gets, what is in the game's books. Each test puts in the plan itself, 24 payments
/// of 75,000 for one of your own players. The career is loaded again afterwards. PlanRuleTests has the arithmetic.
/// </summary>
internal static partial class PlanTests
{
    private const int Monthly = 75_000;
    private const string Missed = "A payment for", Fee = "Late payment for", Stopped = "No more transfer fees for now", Finished = "Paid off:";

    private static bool _patched, _fails, _creditPatched;
    private static string? _creditFor; // The club whose credits are written down.
    private static readonly List<int> Credits = new();

    internal static void Register()
    {
        Test("the 25th", The25th);
        Test("a real day", RealDay);
        Test("money from unallocated", Unallocated);
        Test("never all five budgets together below zero", OtherBudgets);
        Test("nothing is taken if it's short", Short);
        Test("a skip over two 25ths", TwoMonths);
        Test("14 days late", Day14);
        Test("60 days late", Day60);
        Test("the game's books are ahead of the file", BooksAhead);
        Test("a receipt that is there already", BookedAlready);
        Test("opened while a day is worked out", OpenedDuringDay);
        Test("no payment while a day is worked out", PayingDuringDay);
        Test("switched off for 40 days", SwitchedOff);
        Test("all three switches and Cancel", SwitchQuestions);
        Test("Reset page and the mode Off", ResetAndMode);
        Test("a booking that fails", FailedBooking);
        Test("pay off twice quickly", Twice);
        Test("pay off during a day", DuringDay);
        Test("pay off with too little or a changed price", CannotPayOff);
        Test("a payoff in the books alone", RecoverPayOff);
        Test("a paid plan leaves the list", PaidOff);
        Test("one letter after catching up", LastLetter);
        Test("a seller that has closed", ClosedSeller);
        Test("income and wages from the game", IncomeAndWages);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: payment plans, " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    // The situation

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static DataTeam Seller() => Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t));

    /// <summary>A plan that runs and was last looked at today.</summary>
    /// <param name="next">Days until the next payment comes due.</param>
    /// <param name="late">A payment that is late already.</param>
    internal static object Put(DataTeam seller, int left, int booked = 1, int next = 1, string offer = "offer-1", (int Sum, int Days, int Fee)? late = null, DataPlayer[]? players = null)
    {
        players ??= Players(1);
        var plan = MadeUpPlan(offer, players.Length);
        plan["Seller"] = seller.Id;
        for (var i = 0; i < players.Length; i++) plan["Players"]![i]!["Id"] = players[i].Id;
        plan["Left"] = left;
        plan["Booked"] = booked;
        plan["Late"] = late is { } part ? JsonSerializer.SerializeToNode(new[] { new { part.Sum, part.Days, part.Fee } }) : new JsonArray();
        plan["Sales"] = new JsonObject();
        plan["Started"] = Today.AddDays(-90);
        plan["Seen"] = Today;
        plan["Next"] = null;
        if (left > 0) plan["Next"] = Today.AddDays(next);
        var real = Real(plan);
        Check(Read<bool>(real, "Valid"), "the test made a plan that isn't valid");
        Plans().Add(real);
        return real;
    }

    /// <summary>Turns the calendar on, so that tomorrow is a 25th.</summary>
    private static void ToThe24th()
    {
        while (Today.Day != 24) GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
    }

    private static void Budgets(int transfer, int unallocated) => (DataFinances.TransferBudget, DataFinances.UnlocatedBudget) = (transfer, unallocated);
    private static (int Transfer, int Unallocated) Budgets() => (DataFinances.TransferBudget, DataFinances.UnlocatedBudget);

    /// <summary>The other three budgets, all of it in the operating budget.</summary>
    private static void Others(int operating) => (DataFinances.WageBudget, DataFinances.MarketingBudget, DataFinances.Club.OperationalBudget) = (0, 0, operating);

    /// <summary>A payment in the game's books that the plan knows nothing of.</summary>
    private static void Book(string offer, int number, int sum) =>
        FinancesEventEngine.Instance.FinanceOperation(-sum, FinanceType.TRANSFER, $"Test [QP:plan:{offer}:{number}:m:{sum}]", DataFinances.Club);

    // What came of it

    private static List<DataTransaction> Receipts() => DataFinances.Club.Transactions.Snapshot().Where(t => t.Description?.Contains("[QP:plan:") == true).ToList();

    private static DateTime Next(object plan) => Read<DateTime?>(plan, "Next") ?? throw new TestFailed("no payment is to come");

    /// <summary>What isn't due yet, each late payment as sum/days/fee, and the number of receipts.</summary>
    private static string Of(object plan)
    {
        var late = Read<IList>(plan, "Late").Cast<object>().Select(part => $"{Read<int>(part, "Sum")}/{Read<int>(part, "Days")}/{Read<int>(part, "Fee")}");
        return $"{Read<int>(plan, "Left")}, late {string.Join(" ", late)}, booked {Read<int>(plan, "Booked")}";
    }

    private static bool AnyLetter(string subject, string words) =>
        DataEmails.Emails.Snapshot().Any(e => e.Subject?.Contains(subject) == true && e.BodyBeforeContent?.Contains(words) == true);

    private static string Money(int sum) => "$" + sum.ToString("N0", Translations.Culture);

    // The tests

    private static IEnumerable<Wait> The25th()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        ToThe24th();
        var due = Today.AddDays(1);
        Budgets(200_000, 1_000);
        var plan = Put(seller, 1_725_000);
        DayAdvance.HasBegun();
        Same((200_000, 1_000), Budgets(), "the budgets on the 24th");

        Days(1);
        Same((200_000 - Monthly, 1_000), Budgets(), "the budgets on the 25th");
        Same(theirs + Monthly, seller.TransferBudget, "the seller's budget");
        Same("1650000, late , booked 2", Of(plan), "the plan");
        Same(due.AddMonths(1), Next(plan), "the next payment");
        var receipt = Receipts().Single();
        Check(receipt.Description.EndsWith("[QP:plan:offer-1:2:m:75000]"), $"the receipt is {receipt.Description}");
        Same((-Monthly, FinanceType.TRANSFER, BudgetType.TRANSFER), (receipt.Amount, receipt.TypeTransaction, receipt.TypeBudget), "the booking");

        DayAdvance.HasBegun(); // The same day again.
        Days(3);
        Same((200_000 - Monthly, 1_000), Budgets(), "the budgets on the 28th");
        Same(theirs + Monthly, seller.TransferBudget, "the seller's budget on the 28th");
        Same(1, Receipts().Count, "bookings");
        yield break;
    }

    /// <summary>With Continue, as the game still calls the day in progress when the payment is made.</summary>
    private static IEnumerable<Wait> RealDay()
    {
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a match in the first days");
        if (!_creditPatched)
        {
            new Harmony(Plugin.Id + ".plancredit").Patch(AccessTools.Method(typeof(ContractEngine), nameof(ContractEngine.CreditSellerOfUserPurchase)),
                prefix: new HarmonyMethod(typeof(PlanTests), nameof(BeforeCredit)), postfix: new HarmonyMethod(typeof(PlanTests), nameof(AfterCredit)));
            _creditPatched = true;
        }
        Enable();
        Budgets(1_000_000, 0);
        var seller = Seller();
        var plan = Put(seller, 1_725_000);
        var day = Today;
        Credits.Clear();
        try
        {
            _creditFor = seller.Id;
            foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        }
        finally { _creditFor = null; }
        Same(day.AddDays(1), Today, "the day after Continue");
        Same("1650000, late , booked 2", Of(plan), "the plan after a real day");
        Same(-Monthly, Receipts().Single().Amount, "the booking");
        Same(1_000_000 - Monthly, DataFinances.TransferBudget, "the transfer budget after a real day");
        Check(DataFinances.UnlocatedBudget >= 0, "unallocated money was taken although the transfer budget was enough");
        Same($"{Monthly}", string.Join(" ", Credits), "what the seller's budget got");
    }

    // The other clubs trade on a real day too, so only what this one call does to the seller's budget counts.
    private static void BeforeCredit(ContractOffer __0, out int __state) => __state = IsWatched(__0) ? DataTeams.Get(_creditFor).TransferBudget : 0;

    private static void AfterCredit(ContractOffer __0, int __state)
    {
        if (IsWatched(__0)) Credits.Add(DataTeams.Get(_creditFor).TransferBudget - __state);
    }

    private static bool IsWatched(ContractOffer offer) => _creditFor != null && offer?.TeamOutput == _creditFor;

    private static IEnumerable<Wait> Unallocated()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(41_000, 40_000);
        Put(seller, 1_725_000);
        Days(1);
        Same((0, 6_000), Budgets(), "the budgets after a payment from both");

        // What is below zero stays there, and isn't made up for with this money.
        Plans().Clear();
        Budgets(-10_000, 80_000);
        Others(5_000); // Just enough in all five together.
        Put(seller, 1_725_000, offer: "offer-2");
        Days(1);
        Same((-10_000, 5_000), Budgets(), "the budgets after a payment with a transfer budget below zero");
        Same(theirs + 2 * Monthly, seller.TransferBudget, "the seller's budget");
        yield break;
    }

    /// <summary>The game starts a bankruptcy once all five budgets together are below zero.</summary>
    private static IEnumerable<Wait> OtherBudgets()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(100_000, 0);
        Others(-60_000);
        var plan = Put(seller, 1_725_000);
        Days(1);
        Same((100_000, 0), Budgets(), "the budgets with an operating budget far below zero");
        Same("1650000, late 75000/0/0, booked 1", Of(plan), "the plan with an operating budget far below zero");
        Same((0, theirs), (Receipts().Count, seller.TransferBudget), "the bookings and the seller's budget without a payment");
        Check(AnyLetter(Missed, Money(35_000)), "the letter doesn't say how much is missing in all budgets together");

        Others(-25_001);
        Days(1);
        Same((100_000, 0), Budgets(), "the budgets with $1 too little in all five");
        Others(-25_000);
        Days(1);
        Same((25_000, 0), Budgets(), "the budgets after the payment");
        Same("1650000, late , booked 2", Of(plan), "the plan after the payment");
        Same(0, DataFinances.TotalBudget, "all five budgets together");

        // The transfer budget itself is the one below zero.
        Plans().Clear();
        Budgets(-50_000, 80_000);
        Others(0);
        plan = Put(seller, 1_725_000, offer: "offer-2");
        Days(1);
        Same((-50_000, 80_000), Budgets(), "the budgets with a transfer budget far below zero");
        Same("1650000, late 75000/0/0, booked 1", Of(plan), "the plan with a transfer budget far below zero");
        Others(45_000);
        Days(1);
        Same((-50_000, 5_000), Budgets(), "the budgets after the payment from unallocated");
        Same(0, DataFinances.TotalBudget, "all five budgets together after the second plan");
        Same(theirs + 2 * Monthly, seller.TransferBudget, "the seller's budget after both");
        yield break;
    }

    private static IEnumerable<Wait> Short()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(41_000, 12_000);
        var plan = Put(seller, 975_000, booked: 11);
        Days(1);
        Same((41_000, 12_000), Budgets(), "the budgets on the day");
        Same("900000, late 75000/0/0, booked 11", Of(plan), "the plan on the day");
        Same(1, Mails(Missed), "letters on the day");
        Check(!MailPage.NeedsAnswer(DataEmails.Emails.Snapshot().Last(e => e.Subject?.Contains(Missed) == true)), "the letter about a late payment counts as one to answer");
        Check(AnyLetter(Missed, Money(22_000)), "the letter doesn't say how much is missing");
        Days(3);
        Same((41_000, 12_000), Budgets(), "the budgets 3 days later");
        Same((0, 1), (Receipts().Count, Mails(Missed)), "bookings and letters 3 days later");
        Same(theirs, seller.TransferBudget, "the seller's budget without a payment");

        Budgets(Monthly, 0);
        Days(1);
        Same((0, 0), Budgets(), "the budgets once there is enough");
        Same("900000, late , booked 12", Of(plan), "the plan once there is enough");
        Same(theirs + Monthly, seller.TransferBudget, "the seller's budget after the payment");
        yield break;
    }

    private static IEnumerable<Wait> TwoMonths()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        ToThe24th();
        var due = Today.AddDays(1);
        Budgets(1_000_000, 0);
        var plan = Put(seller, 1_725_000);
        Days(40);
        Same((1_000_000 - 2 * Monthly, 0), Budgets(), "the budgets after two 25ths");
        Same(theirs + 2 * Monthly, seller.TransferBudget, "the seller's budget after two 25ths");
        Same($"{due:yyyy-MM-dd} {due.AddMonths(1):yyyy-MM-dd}", string.Join(" ", Receipts().Select(t => $"{new DateTime(t.Date.Ticks):yyyy-MM-dd}")), "the days of the bookings");
        Same("1575000, late , booked 3", Of(plan), "the plan after two 25ths");
        Same(due.AddMonths(2), Next(plan), "the next payment");
        yield break;
    }

    private static IEnumerable<Wait> Day14()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(0, 0);
        var plan = Put(seller, 900_000, booked: 11, next: 60, late: (Monthly, 12, 0));
        Days(1);
        Same(0, Mails(Fee), "letters after 13 days");
        Check(Ask(Store, "get_PlanLateUntil") == null, "plans count for less after 13 days");
        Days(1);
        Same("900000, late 75000/14/3750, booked 11", Of(plan), "the plan after 14 days");
        Same((DateTime?)Today.AddMonths(12), (DateTime?)Ask(Store, "get_PlanLateUntil"), "the day until which plans count for less");
        Check(AnyLetter(Fee, Money(3_750)), "the letter doesn't name the fee");
        Days(2);
        Same(1, Mails(Fee), "letters after 16 days");

        Budgets(100_000, 0);
        Days(1);
        Same((100_000 - 78_750, 0), Budgets(), "the budgets after the payment with its fee");
        Same(theirs + 78_750, seller.TransferBudget, "the seller's budget");
        Same("900000, late , booked 12", Of(plan), "the plan after the payment");
        yield break;
    }

    private static IEnumerable<Wait> Day60()
    {
        Enable();
        Budgets(0, 0);
        var plan = Put(Seller(), 900_000, booked: 11, next: 60, late: (Monthly, 58, 3_750));
        Days(1);
        Same(0, Mails(Stopped), "letters after 59 days");
        Check(!(bool)Ask("PlanRules", "IsStopped", plan)!, "the stop came after 59 days");
        Days(1);
        Same(1, Mails(Stopped), "letters after 60 days");
        Check((bool)Ask("PlanRules", "IsStopped", plan)!, "no stop after 60 days");
        Days(2);
        Same((1, 0), (Mails(Stopped), Receipts().Count), "letters and bookings after 62 days");
        yield break;
    }

    private static IEnumerable<Wait> BooksAhead()
    {
        Enable();
        var slot = SlotController.CurrentSlot;
        var seller = Seller();
        var (id, theirs) = (seller.Id, seller.TransferBudget);
        Budgets(200_000, 0);
        Put(seller, 1_725_000);
        SaveNow();
        var early = File.ReadAllBytes(PathHere);
        Days(1);
        Same((200_000 - Monthly, 0), Budgets(), "the budgets after the payment");
        SaveNow();

        // As after a crash between the game's file and ours.
        foreach (var wait in Load(slot, () => File.WriteAllBytes(PathHere, early))) yield return wait;
        seller = DataTeams.Get(id);
        var plan = Plans()[0]!;
        Same("1650000, late , booked 2", Of(plan), "the plan after loading");
        Days(2);
        Same((200_000 - Monthly, 0), Budgets(), "the budgets two days after loading");
        Same((1, theirs + Monthly), (Receipts().Count, seller.TransferBudget), "the bookings and the seller's budget two days after loading");
        Same(null, LateUntil(), "the day until which plans count for less after a payment on time");

        // A fee the file knows already had its consequence on day 14.
        Plans().Clear();
        plan = Put(seller, 1_650_000, booked: 5, next: 20, offer: "offer-3", late: (Monthly, 20, 3_750));
        Book("offer-3", 6, 78_750);
        Ask("PaymentPlans", "Recover");
        Same("1650000, late , booked 6", Of(plan), "the plan after comparing a payment with a known fee");
        Same(null, LateUntil(), "the day until which plans count for less after a known fee");

        // Two payments behind. The first had a fee, the second wasn't due yet. The last booking is of a plan with a similar id.
        Plans().Clear();
        plan = Put(seller, 1_650_000, booked: 5, offer: "offer-2", late: (Monthly, 13, 0));
        var next = Next(plan);
        Book("offer-2", 7, Monthly);
        Book("offer-2", 6, 78_750);
        Book("offer-2", 5, Monthly);
        Book("offer-22", 8, Monthly);
        var before = (Budgets(), seller.TransferBudget, Receipts().Count);
        for (var time = 1; time <= 2; time++)
        {
            Ask("PaymentPlans", "Recover");
            Same("1575000, late , booked 7", Of(plan), $"the plan after comparing {time} times");
            Same(next.AddMonths(1), Next(plan), "the next payment after comparing");
            Same(before, (Budgets(), seller.TransferBudget, Receipts().Count), "the budgets and bookings after comparing");
            Same(Today.AddMonths(12), LateUntil(), "the day until which plans count for less after a fee the file didn't know");
        }

        // A later day stays.
        var book = Read<object>(Ask(Store, "get_Data")!, "Value");
        book.GetType().GetProperty("PlanLateUntil")!.SetValue(book, Today.AddMonths(13));
        Plans().Clear();
        Put(seller, 1_650_000, booked: 5, next: 20, offer: "offer-4", late: (Monthly, 13, 0));
        Book("offer-4", 6, 78_750);
        Ask("PaymentPlans", "Recover");
        Same(Today.AddMonths(13), LateUntil(), "a later day until which plans count for less");

        static DateTime? LateUntil() => (DateTime?)Ask(Store, "get_PlanLateUntil");
    }

    /// <summary>A payment that is due and in the books already, with nothing compared before. The seller got theirs with the booking.</summary>
    private static IEnumerable<Wait> BookedAlready()
    {
        Enable();
        var seller = Seller();
        Budgets(200_000, 0);
        var plan = Put(seller, 1_725_000, booked: 5);
        Book("offer-1", 6, Monthly);
        var before = (Budgets(), seller.TransferBudget, Receipts().Count);
        Days(1);
        Same("1650000, late , booked 6", Of(plan), "the plan");
        Same(before, (Budgets(), seller.TransferBudget, Receipts().Count), "the budgets, the seller's budget and the bookings");
        yield break;
    }

    /// <summary>Comparing with the books has to wait then, and the next day does it.</summary>
    private static IEnumerable<Wait> OpenedDuringDay()
    {
        Enable();
        var seller = Seller();
        Budgets(200_000, 0);
        var plan = Put(seller, 1_725_000, booked: 5, next: 20);
        var next = Next(plan);
        Book("offer-1", 6, Monthly);
        var before = (Budgets(), seller.TransferBudget, Receipts().Count);
        Set(Mod, "QPContracts", false);
        try
        {
            CalendarController.IsDayBeingComputed = true;
            Set(Mod, "QPContracts", true);
        }
        finally { CalendarController.IsDayBeingComputed = false; }
        Same("1725000, late , booked 5", Of(plan), "the plan while the day is worked out");

        Days(1);
        Same("1650000, late , booked 6", Of(plan), "the plan after the day");
        Same(next.AddMonths(1), Next(plan), "the next payment after the day");
        Same(before, (Budgets(), seller.TransferBudget, Receipts().Count), "the budgets, the seller's budget and the bookings");
        yield break;
    }

    private static IEnumerable<Wait> PayingDuringDay()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(200_000, 0);
        var plan = Put(seller, 1_725_000);
        try
        {
            CalendarController.IsDayBeingComputed = true;
            Days(1);
        }
        finally { CalendarController.IsDayBeingComputed = false; }
        Same("1650000, late 75000/0/0, booked 1", Of(plan), "the plan while the day is worked out");
        Same(((200_000, 0), theirs, 0), (Budgets(), seller.TransferBudget, Receipts().Count), "the budgets and bookings while the day is worked out");

        Days(1);
        Same("1650000, late , booked 2", Of(plan), "the plan a day later");
        Same(((200_000 - Monthly, 0), theirs + Monthly, 1), (Budgets(), seller.TransferBudget, Receipts().Count), "the budgets and bookings a day later");
        yield break;
    }

    /// <summary>Nothing is paid meanwhile, and the plan goes on with the next 25th.</summary>
    private static IEnumerable<Wait> SwitchedOff()
    {
        Enable();
        var seller = Seller();
        foreach (var part in new[] { "QPContracts", "QualityPlus" })
        {
            ToThe24th();
            var due = Today.AddDays(1);
            Plans().Clear();
            Budgets(200_000, 1_000);
            var plan = Put(seller, 1_725_000, offer: $"offer-{part}");
            var (theirs, booked) = (seller.TransferBudget, Receipts().Count);
            Set(Mod, part, false);
            Days(40);
            Same(((200_000, 1_000), theirs, booked), (Budgets(), seller.TransferBudget, Receipts().Count), $"the budgets and bookings with {part} off");

            Set(Mod, part, true);
            Days(1);
            Check(Plans().Count == 1 && ReferenceEquals(Plans()[0], plan), $"the plan is gone after {part} was off");
            Same("1725000, late , booked 1", Of(plan), $"the plan after {part} was off");
            Same(due.AddMonths(2), Next(plan), $"the next payment after {part} was off");
            Same((200_000, 1_000), Budgets(), $"the budgets a day after {part} was off");

            Days((Next(plan) - Today).Days);
            Same("1650000, late , booked 2", Of(plan), $"the plan on the next 25th after {part} was off");
            Same(((200_000 - Monthly, 1_000), theirs + Monthly, booked + 1), (Budgets(), seller.TransferBudget, Receipts().Count), $"the budgets and bookings on the next 25th after {part} was off");
        }
        Same(0, Mails(Missed), "letters about late payments");
        yield break;
    }

    private static MenuPage ContractsPage => ModMenu.Pages.Single(p => p.ModId == Plus).SubPages.Single(p => p.Title == "QP Contracts");
    internal static ToggleRow PlanRow => ContractsPage.Rows.OfType<ToggleRow>().Single(r => r.Label == "Payment plans");

    private static IEnumerable<Wait> SwitchQuestions()
    {
        Enable();
        PlanRow.Set(true);
        PlanRow.Set(false);
        Check(!PlanRow.Get() && !ModMenu.IsOpen, "asked about an empty list");
        PlanRow.Set(true);
        var players = Players(2);
        var seller = Seller();
        var first = Put(seller, 900_000, late: (Monthly, 60, 3_750), players: new[] { players[0] });
        var last = Put(seller, 75_020, offer: "other", players: new[] { players[1] });
        var before = (Of(first), Of(last), Budgets(), seller.TransferBudget, Receipts().Count);
        var settings = ModMenu.Pages.Single(p => p.ModId == Plus).SubPages.First();
        foreach (var (page, row) in new[] { (ContractsPage, PlanRow), (ContractsPage, ContractsPage.Rows.OfType<ToggleRow>().First()), (settings, settings.Rows.OfType<ToggleRow>().First()) })
        {
            ModMenu.Open(page);
            row.Set(false);
            Check(row.Get() && Visible($"{Money(978_750)} is still owed for {players[0].Nick}") == 1
                && Visible($"{Money(75_020)} is still owed for {players[1].Nick}") == 1, $"missing debt before switching off {row.Label}");
            Same(1, Visible(row == PlanRow ? "Running plans" : "Payments wait"), "what happens to the payments");
            ModesTests.Click("Close");
            Check(row.Get() && MenuWindow.Current?.Page == page && Plans().Count == 2, $"Cancel changed {row.Label}");
            row.Set(false);
            ModesTests.Click("Switch off");
            Check(!row.Get() && MenuWindow.Current?.Page == page, $"didn't switch off {row.Label}");
            Same(row == PlanRow, (bool)Ask(Store, "get_IsActive")!, "whether payments still run");
            if (row != PlanRow) Set(Mod, row.Label == "Quality Plus" ? "QualityPlus" : "QPContracts", true);
            Check(Plans().Contains(first) && Plans().Contains(last), $"lost a plan after switching {row.Label}");
            Same(before, (Of(first), Of(last), Budgets(), seller.TransferBudget, Receipts().Count), "plans and payments after switching");
        }
        ModMenu.Close();
        yield break;
    }

    private static IEnumerable<Wait> ResetAndMode()
    {
        PlusOfferTests.On("PaymentPlans", "SigningBonus");
        var plan = Put(Seller(), 900_000);
        var modes = ModMenu.Page(Mod, "Quality").SubPage("Modes");
        ModMenu.Open(modes);
        foreach (var cancel in new[] { true, false })
        {
            ModesTests.Click("Off");
            ModesTests.Click("Apply");
            Check(Visible("$900,000 is still owed") == 1 && On("QualityPlus") && On("OfferPage"), "Off didn't wait with all changes");
            ModesTests.Click(cancel ? "Close" : "Switch off");
            Check(MenuWindow.Current?.Page == modes && On("QualityPlus") == cancel && On("OfferPage") == cancel && PlanRow.Get(), "Off lost a choice or asked twice");
        }
        ModesTests.Click("Take back the last mode or code");
        ModesTests.Click("Switch on");
        Check(MenuWindow.Current?.Page == modes && On("QualityPlus") && Plans().Contains(plan), "Undo didn't restore the plan");
        foreach (var active in new[] { true, false })
        {
            Set(Mod, "PaymentPlans", true);
            Set(Mod, "SigningBonus", true);
            ModMenu.Open(ContractsPage);
            ModesTests.Click("Reset");
            Check(Visible("$900,000 is still owed") == 1 && PlanRow.Get() && On("SigningBonus"), "Reset didn't wait for an answer");
            ModesTests.Click("Close");
            Check(On("QPContracts") == active && PlanRow.Get() && On("SigningBonus"), "Cancel reset a switch");
            ModesTests.Click("Reset");
            ModesTests.Click("Switch off");
            Check(MenuWindow.Current?.Page == ContractsPage && !On("QPContracts") && !PlanRow.Get() && !On("SigningBonus"), "Reset asked twice or left something on");
            Check(Plans().Contains(plan), "Reset lost the plan");
        }
        ModMenu.Close();
        yield break;

        static bool On(string key) => ConfigOf(Mod).Single(s => s.Key.Key == key).Value.BoxedValue is true;
    }

    private static void PatchBooking()
    {
        if (!_patched)
        {
            new Harmony(Plugin.Id + ".plans").Patch(AccessTools.Method(typeof(FinancesEventEngine), nameof(FinancesEventEngine.FinanceOperation)),
                prefix: new HarmonyMethod(typeof(PlanTests), nameof(NoBooking)));
            _patched = true;
        }
    }

    private static IEnumerable<Wait> FailedBooking()
    {
        PatchBooking();
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(50_000, 130_000); // Enough for both.
        var plan = Put(seller, 1_650_000, late: (Monthly, 3, 0));
        try
        {
            _fails = true;
            Days(1);
            Same((50_000, 130_000), Budgets(), "the budgets after a booking that failed");
            Same("1575000, late 75000/4/0 75000/0/0, booked 1", Of(plan), "the plan after a booking that failed");
            Same((0, theirs), (Receipts().Count, seller.TransferBudget), "the bookings and the seller's budget");
            Same(1, Errors.Take().Count, "errors logged"); // The second payment waits for the first.

            Budgets(50_000, 2_000_000);
            Check(!PayOff(plan, 1_567_500), "the failed payoff went through");
            Same((50_000, 2_000_000), Budgets(), "both pots after the failed payoff");
            Same("1575000, late 75000/4/0 75000/0/0, booked 1", Of(plan), "the plan after the failed payoff");
            Same((1, 0, theirs), (Plans().Count, Receipts().Count, seller.TransferBudget), "the plans, bookings and seller after the failed payoff");
            Same(1, Errors.Take().Count, "errors logged for the payoff");
            Same(0, Mails(Finished), "letters for a failed payoff");
            Budgets(50_000, 130_000);
        }
        finally { _fails = false; }

        Days(1);
        Same((0, 30_000), Budgets(), "the budgets a day later");
        Same("1575000, late , booked 3", Of(plan), "the plan a day later");
        Same((2, theirs + 2 * Monthly), (Receipts().Count, seller.TransferBudget), "the bookings and the seller's budget a day later");
        yield break;
    }

    /// <summary>A game function that stops halfway: the money is gone, and nothing is in the books.</summary>
    private static bool NoBooking(int __0, string? __2, BudgetLedger? __3)
    {
        if (!_fails || __2?.Contains("[QP:plan:") != true || __3 == null) return true;
        __3.TransferBudget += __0;
        return false;
    }

    private static bool PayOff(object plan, int sum) => (bool)Ask("PaymentPlans", "PayOff", plan, sum)!;

    private static IEnumerable<Wait> Twice()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(41_000, 2_000_000);
        Others(0);
        var plan = Put(seller, 900_000, booked: 11, late: (Monthly, 14, 3_750));
        const int cost = 888_750; // The late payment and its fee get no discount.
        Check(PayOff(plan, cost), "the first click did nothing");
        Check(!PayOff(plan, cost), "the second click paid again");
        Same((0, 2_041_000 - cost), Budgets(), "the two pots");
        Same(theirs + cost, seller.TransferBudget, "the seller's budget");
        Same("0, late , booked 12", Of(plan), "the paid plan");
        Same(0, Plans().Count, "plans left");
        var receipt = Receipts().Single();
        Check(receipt.Description.EndsWith("[QP:plan:offer-1:12:o:888750]"), $"the receipt is {receipt.Description}");
        Same((-cost, FinanceType.TRANSFER, BudgetType.TRANSFER), (receipt.Amount, receipt.TypeTransaction, receipt.TypeBudget), "the payoff");
        Days(2);
        Same(1, Mails(Finished), "letters after both clicks and two days");
        Check(AnyLetter($"{Finished} {Players(1).Single().Nick}", Money(cost)), "the payoff letter doesn't name the player and price");
        yield break;
    }

    private static IEnumerable<Wait> DuringDay()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(100_000, 0);
        Others(0);
        var plan = Put(seller, Monthly);
        var calendar = CalendarController.Instance;
        try
        {
            calendar._dayInProgress = true;
            Check(!PayOff(plan, Monthly), "paid while a day was in progress");
            calendar._dayInProgress = false;
            CalendarController.IsDayBeingComputed = true;
            Check(!PayOff(plan, Monthly), "paid while a day was being worked out");
        }
        finally { calendar._dayInProgress = CalendarController.IsDayBeingComputed = false; }
        Same(((100_000, 0), theirs, 0), (Budgets(), seller.TransferBudget, Receipts().Count), "both clubs and bookings during a day");
        Same("75000, late , booked 1", Of(plan), "the plan during a day");
        Check(PayOff(plan, Monthly), "couldn't pay afterwards");
        yield break;
    }

    private static IEnumerable<Wait> CannotPayOff()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        var plan = Put(seller, 0, late: (Monthly, 3, 0));
        Budgets(50_000, 24_999);
        Others(1_000_000);
        Check(!PayOff(plan, Monthly), "paid from the operating budget");
        Same((50_000, 24_999), Budgets(), "the two pots with too little");
        Budgets(50_000, 25_000);
        Others(-1);
        Check(!PayOff(plan, Monthly), "paid with too little in all five budgets");
        Others(0);
        Check(!PayOff(plan, Monthly - 1), "paid a different price from the question");
        Same(((50_000, 25_000), theirs, 0), (Budgets(), seller.TransferBudget, Receipts().Count), "both clubs and bookings");
        Same("0, late 75000/3/0, booked 1", Of(plan), "the late payment");
        Check(PayOff(plan, Monthly), "couldn't pay with just enough");
        yield break;
    }

    private static IEnumerable<Wait> RecoverPayOff()
    {
        Enable();
        var seller = Seller();
        Budgets(2_000_000, 0);
        var plan = Put(seller, 975_000, booked: 11);
        Book("offer-1", 12, Monthly);
        FinancesEventEngine.Instance.FinanceOperation(-810_000, FinanceType.TRANSFER, "Test [QP:plan:offer-1:13:o:810000]", DataFinances.Club);
        var before = (Budgets(), seller.TransferBudget, Receipts().Count);
        Ask("PaymentPlans", "Recover");
        Ask("PaymentPlans", "Recover");
        Same("0, late , booked 13", Of(plan), "the plan after both receipts");
        Same(0, Plans().Count, "plans after recovery");
        Days(2);
        Same(before, (Budgets(), seller.TransferBudget, Receipts().Count), "both clubs and bookings after recovery");
        Same(0, Mails(Finished), "new letters from old receipts");

        // A short receipt only covers the sum it names.
        plan = Put(seller, 150_000, offer: "offer-2");
        FinancesEventEngine.Instance.FinanceOperation(-80_000, FinanceType.TRANSFER, "Test [QP:plan:offer-2:2:o:80000]", DataFinances.Club);
        Ask("PaymentPlans", "Recover");
        Same("70000, late , booked 2", Of(plan), "what a short receipt left");
        Check(Plans().Contains(plan), "a short receipt ended the plan");
        yield break;
    }

    private static IEnumerable<Wait> LastLetter()
    {
        Enable();
        var seller = Seller();
        Budgets(0, 0);
        Put(seller, Monthly + 20, booked: 22, late: (Monthly, 15, 3_750));
        Days(1);
        Same(0, Mails(Finished), "letters before catching up");
        Budgets(200_000, 0);
        Days(2);
        Same((2, 0, 1), (Receipts().Count, Plans().Count, Mails(Finished)), "payments, plans and letters after catching up");
        Check(AnyLetter($"{Finished} {Players(1).Single().Nick}", Money(Monthly + 20)), "the letter doesn't name the last payment");
        yield break;
    }

    private static IEnumerable<Wait> PaidOff()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(200_000, 0);
        Put(seller, Monthly + 20, booked: 23); // The last one takes what the division left over.
        var other = Put(seller, 1_725_000, next: 20, offer: "offer-2");
        Days(1);
        Check(Plans().Count == 1 && ReferenceEquals(Plans()[0], other), "the paid plan is still there, or the other one is gone");
        Same((200_000 - Monthly - 20, 0), Budgets(), "the budgets after the last payment");
        Same(theirs + Monthly + 20, seller.TransferBudget, "the seller's budget after the last payment");

        Plans().Clear();
        Put(seller, 0, booked: 23, late: (Monthly, 5, 0));
        Days(1);
        Same(0, Plans().Count, "plans after the last late payment");
        Days(2);
        Same(2, Receipts().Count, "bookings after the end");
        Same(2, Mails(Finished), "letters for two finished plans");
        yield break;
    }

    private static IEnumerable<Wait> ClosedSeller()
    {
        Enable();
        var seller = Seller();
        var theirs = seller.TransferBudget;
        Budgets(200_000, 0);
        var plan = Put(seller, 1_725_000);
        seller.IsDisbanded = true;
        try { Days(1); }
        finally { seller.IsDisbanded = false; }
        Same((200_000 - Monthly, 0), Budgets(), "the budgets after paying a club that has closed");
        Same((theirs, "1650000, late , booked 2"), (seller.TransferBudget, Of(plan)), "the closed club's budget and the plan");
        yield break;
    }

    private static IEnumerable<Wait> IncomeAndWages()
    {
        var books = DataFinances.Club.Transactions;
        books.Clear();
        Check(Ask("PaymentPlans", "Income") == null, "an income without any bookings");

        var month = new DateTime(Today.Year, Today.Month, 1);
        Book(month.AddMonths(-6), FinanceType.WAGE, -1);
        Book(month.AddMonths(-4), FinanceType.SPONSOR, 9_000_000); // Too long ago.
        for (var back = 1; back <= 3; back++)
        {
            Book(month.AddMonths(-back), FinanceType.YEAR_ORGANIZATION_BONUS, 200_000);
            Book(month.AddMonths(-back).AddDays(14), FinanceType.SPONSOR, 600_000);
            Book(month.AddMonths(1 - back).AddDays(-1), FinanceType.STICKERS, 100_000);
            Book(month.AddMonths(-back), FinanceType.TOURNAMENT, 5_000_000);
            Book(month.AddMonths(-back), FinanceType.TRANSFER, 5_000_000);
        }
        Book(month, FinanceType.SPONSOR, 9_000_000); // This month isn't over.
        Book(month.AddMonths(-1), FinanceType.SPONSOR, 3_000_000, "Test [QP:advance:1]"); // Neither of these comes every month.
        Book(month.AddMonths(-1), FinanceType.SPONSOR, 3_000_000, "Test [QP:audience:2026]");
        Same<object?>(900_000, Ask("PaymentPlans", "Income"), "the regular income");

        var wages = UserEventEngine.GetFirstTeamPayroll(GlobalValues.DataTeam).Snapshot().Sum(p => (long)(p.Contract?.Salary ?? 0));
        Same<object?>(wages, Ask("PaymentPlans", "Wages"), "the monthly wages");
        yield break;

        void Book(DateTime day, FinanceType type, int sum, string text = "Test") =>
            books.Add(new DataTransaction { Date = new(day.Ticks), TypeTransaction = type, Amount = sum, Description = text });
    }
}
