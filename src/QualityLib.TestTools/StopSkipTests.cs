using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Reasons to stop a skip. Each test looks at the date the skip really ends on, and at the message on screen.</summary>
internal static class StopSkipTests
{
    private const string Mod = "eskimodev.quality";

    // Something that happens while a skip is under way, once this day has been worked out.
    private static (DateTime Day, Action Do)? _plan;

    internal static void Register()
    {
        DayAdvance.After(Plugin.Id, () =>
        {
            if (_plan is not { } plan || Today != plan.Day) return;
            _plan = null;
            plan.Do();
        });
        Test("a budget", Budget);
        Test("several budgets at once", Several);
        Test("contracts", ContractsEnd);
        Test("a promise", PromiseRunsOut);
        Test("mood", Mood);
        Test("what was already so", AlreadySo);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn($"skip day: stops for {name}", Mod, () => Prepared(run), fresh: true, applies: QualityTests.NeedsGameInvitations);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static IEnumerable<Wait> Prepared(Func<IEnumerable<Wait>> run)
    {
        _plan = null;
        // Fewer prompts that would end a skip as well.
        Set(Mod, "UnallocatedFunds", "Marketing");
        foreach (var setting in new[] { "ScoutTips", "BusinessClassFlights", "FiveStarHotels", "PromotionalEvents", "StaffRequests", "BenchedPlayers" }) Set(Mod, setting, "Decline");
        Set(Mod, "LegalCases", "GoToCourt");
        Set(Mod, "IncomeEmails", "Confirm");
        Set(Mod, "SponsorGoalRewards", "Confirm");
        foreach (var tier in new[] { "Major", "Tier1", "Tier2", "Tier3", "Tier4" }) Set(Mod, tier, "Decline");
        Set(Mod, "Cheats:Enabled", true); // Only for skips to a date.
        return run();
    }

    private static RectTransform? Message() => Overlay.Root.GetComponentsInChildren<RectTransform>()
        .FirstOrDefault(r => r.name == "Message" && r.GetComponentInChildren<TMP_Text>().text.StartsWith("Skip stopped"));

    private static string? Text() => Message()?.GetComponentInChildren<TMP_Text>().text;

    private static void ClearPrompts()
    {
        // Clearing what holds up the day also drops the promises.
        var promises = DataTalks.Promises.Snapshot();
        Situation.Clear();
        foreach (var promise in promises) DataTalks.Promises.Add(promise);
    }

    /// <summary>Skips to a date, and checks where the skip ends. A prompt can end it early. That is cleared, and it starts again.</summary>
    private static IEnumerable<Wait> Skip(DateTime to, DateTime ends)
    {
        for (var attempt = 1; ; attempt++)
        {
            SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a match in the first two weeks");
            ClearPrompts();
            Set(Mod, "SkipToDate", to.ToString("yyyy-MM-dd"));
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: true)) yield return wait;
            yield return Wait.Pause(0.3f);
            if (Today == ends) break;
            if (Today > ends || attempt == 4 || Text() != null || Situation.WaitingEmails + Situation.OpenChats == 0) Same(ends, Today, "the day the skip ended");
        }
    }

    private static IEnumerable<Wait> StopsOn(DateTime day, params string[] says)
    {
        foreach (var wait in Skip(day.AddDays(3), day)) yield return wait;
        SkipIf(Text() == null && Situation.DayIsHeld(), "the game had a prompt of its own on that day");
        Check(Text() != null, "there is no message about why the skip stopped");
        foreach (var part in says) Check(Text()!.Contains(part), $"the message should say \"{part}\" but is \"{Text()}\"");
    }

    private static IEnumerable<Wait> GoesOnTo(DateTime day, string when)
    {
        foreach (var wait in Skip(day, day)) yield return wait;
        Check(Text() == null, $"the skip stopped {when}: {Text()}");
    }

    private static void SetBudget(BudgetType budget, int amount) => Career.AddMoney(budget, amount - Situation.Budget(budget));

    private static void ClickMessage() => Message()!.GetComponentsInChildren<Button>().First(b => b.name == "Action").onClick.Invoke();

    private static IEnumerable<Wait> Budget()
    {
        void FallsIn(int days)
        {
            SetBudget(BudgetType.TRANSFER, 10_000_000);
            _plan = (Today.AddDays(days), () => SetBudget(BudgetType.TRANSFER, 60_000));
        }

        FallsIn(1);
        foreach (var wait in GoesOnTo(Today.AddDays(2), "with the option off")) yield return wait;
        Same(60_000, Situation.Budget(BudgetType.TRANSFER), "the transfer budget the skip went past");

        FallsIn(2);
        Set(Mod, "StopBelowTransfer", "100K");
        foreach (var wait in StopsOn(Today.AddDays(2), "Transfer budget", $"${60_000:N0}", $"${100_000:N0}")) yield return wait;
        ClickMessage();
        yield return Wait.Until(() => MainWindows._instance._currentWindowName == "finances", "Finances after a click on the message", 10f);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);

        foreach (var wait in GoesOnTo(Today.AddDays(2), "a second time for the same budget")) yield return wait;
        FallsIn(2);
        foreach (var wait in StopsOn(Today.AddDays(2), "Transfer budget")) yield return wait;
    }

    private static IEnumerable<Wait> Several()
    {
        Set(Mod, "UnallocatedFunds", "Transfers"); // The one budget this test leaves alone.
        var budgets = new[] { (BudgetType.WAGE, "Wage"), (BudgetType.OPERATIONAL, "Operating"), (BudgetType.MARKETING, "Marketing") };
        foreach (var (budget, name) in budgets)
        {
            SetBudget(budget, 10_000_000);
            Set(Mod, $"StopBelow{name}", "100K");
        }
        _plan = (Today.AddDays(2), () => { foreach (var (budget, _) in budgets) SetBudget(budget, 50_000); });
        foreach (var wait in StopsOn(Today.AddDays(2), budgets.Select(b => $"{b.Item2} budget").ToArray())) yield return wait;
        ClickMessage();
        yield return Wait.Until(() => ModMenu.IsOpen, "the window with every reason", 10f);
        Same(budgets.Length, Overlay.Root.GetComponentsInChildren<RectTransform>().Count(r => r.name == "Row"), "reasons in the window");
        ModMenu.Close();
        foreach (var wait in GoesOnTo(Today.AddDays(2), "a second time for the same budgets")) yield return wait;
    }

    private static IEnumerable<Wait> ContractsEnd()
    {
        const int months = 5; // The game sends something of its own at 6, 3 and 1.
        var club = GlobalValues.DataTeam;
        var academy = Experiments.Academy();
        foreach (var hired in academy.GetAllPlayers().Snapshot()) ComingUpTests.Hire(hired);
        var everyone = club.GetAllMembers().Snapshot().Concat(academy.GetAllMembers().Snapshot()).Where(p => p.Contract != null).ToList();
        foreach (var person in everyone) person.Contract.EndDate = GlobalValues.CurrentDate.AddYears(3);
        var people = new List<DataUser>
        {
            club.GetAllPlayers().Snapshot().First(p => p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }),
            academy.GetAllPlayers().Snapshot().First(p => p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }),
        };
        if (club.GetAllStaffs().Snapshot().FirstOrDefault(s => s.Role != StaffRole.CEO && s.Contract is { IsContract: true }) is { } staff) people.Add(staff);

        // Each one gets there a day after the one before.
        void EndFrom(int days)
        {
            for (var i = 0; i < people.Count; i++) people[i].Contract.EndDate = GlobalValues.CurrentDate.AddDays(days + i).AddMonths(months);
        }

        EndFrom(1);
        foreach (var wait in GoesOnTo(Today.AddDays(2), "with the option off")) yield return wait;

        EndFrom(2);
        Set(Mod, "StopContractMonths", months);
        Set(Mod, "StopForContracts", true);
        var first = Today.AddDays(2);
        for (var i = 0; i < people.Count; i++)
        {
            foreach (var wait in StopsOn(first.AddDays(i), LinkFormatter.DisplayName(people[i]), "contract ends")) yield return wait;
            if (i > 0) Check(!Text()!.Contains(LinkFormatter.DisplayName(people[i - 1])), "the message names someone it already named");
        }
        foreach (var wait in GoesOnTo(Today.AddDays(2), "a second time for the same contracts")) yield return wait;
    }

    private static IEnumerable<Wait> PromiseRunsOut()
    {
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p => !ContractEngine.IsOnLoan(p));
        var promise = ComingUpTests.Promise(player);
        promise.FinishDate = GlobalValues.CurrentDate.AddDays(5);
        Set(Mod, "StopPromiseDays", 4);
        foreach (var wait in GoesOnTo(Today.AddDays(2), "with the option off")) yield return wait;

        promise = DataTalks.Promises.Snapshot().Single(p => p.AuthorId == player.Id);
        promise.FinishDate = GlobalValues.CurrentDate.AddDays(6);
        Set(Mod, "StopForPromises", true);
        foreach (var wait in StopsOn(Today.AddDays(2), LinkFormatter.DisplayName(player), "4 days")) yield return wait;
        ClickMessage();
        yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == player.Id), "the player's page after a click on the message", 10f);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);

        foreach (var wait in GoesOnTo(Today.AddDays(2), "a second time for the same promise")) yield return wait;
        Check(DataTalks.HasPromiseFromUser(player.Id), "the promise was gone, so this test proves nothing");
    }

    private static IEnumerable<Wait> Mood()
    {
        var club = GlobalValues.DataTeam;
        var player = club.GetAllPlayers().Snapshot().First(p => p.MentalStatus != null);
        void FallsIn(int days)
        {
            Career.MaxMorale(club);
            if (club.GetAcademyTeam() is { } academy) Career.MaxMorale(academy);
            _plan = (Today.AddDays(days), () => player.MentalStatus.ShiftStatus(-9, MentalChangeReason.MoraleRecovery));
        }

        Set(Mod, "StopMoodBelow", "Burnout"); // Only the lowest step, which nobody else gets to in a few days.
        FallsIn(1);
        foreach (var wait in GoesOnTo(Today.AddDays(1), "with the option off")) yield return wait;
        Same(MentalStatusType.Crushed, player.MentalStatus.CurrentStatus, "the mood the skip went past");

        FallsIn(2);
        Set(Mod, "StopForMood", true);
        foreach (var wait in StopsOn(Today.AddDays(2), LinkFormatter.DisplayName(player), "Crushed")) yield return wait;
        // The game can cheer someone up by itself, and then a second stop would be right.
        _plan = (Today.AddDays(1), () => player.MentalStatus.ShiftStatus(-9, MentalChangeReason.MoraleRecovery));
        foreach (var wait in GoesOnTo(Today.AddDays(1), "a second time for the same mood")) yield return wait;
        FallsIn(2);
        foreach (var wait in StopsOn(Today.AddDays(2), LinkFormatter.DisplayName(player))) yield return wait;
    }

    /// <summary>Continue never waits for these. A skip stops before its first day, once.</summary>
    private static IEnumerable<Wait> AlreadySo()
    {
        SetBudget(BudgetType.TRANSFER, 60_000);
        Set(Mod, "StopBelowTransfer", "100K");
        ClearPrompts();
        var day = Today;
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        Same(day.AddDays(1), Today, "the day after Continue");
        Check(Text() == null, "Continue gave a message");

        SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a match in the first two weeks");
        ClearPrompts();
        day = Today;
        Press("LoopContinue");
        yield return Wait.Until(() => Text() != null, "the message about the budget", 5f);
        yield return Wait.Until(() => !CalendarController.Instance.IsDayInProgress, "the skip to stop", 10f);
        Same(day, Today, "the day the skip stopped");
        foreach (var wait in GoesOnTo(Today.AddDays(2), "a second time for the same budget")) yield return wait;
    }
}
