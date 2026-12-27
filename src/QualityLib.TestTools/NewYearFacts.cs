using System;
using System.Collections.Generic;
using System.Globalization;
using static QualityLib.TestTools.TestCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class NewYearFacts
{
    internal static void Register()
    {
        TestCommands.Register("newyear", "Shows what can stop the day. newyear resume resets an inactivity dismissal in the open test copy.", args =>
        {
            Check(BuiltInCommands.InCareer, "open a test career and wait for the day to finish");
            if (args.Length != 0)
            {
                Check(args.Length == 1 && args[0] == "resume", "use newyear or newyear resume");
                Check(InactivityEventEngine.Instance?.IsCareerEnded == true && BankruptcyEventEngine.Instance?.IsCareerEnded != true,
                    "the career hasn't ended solely through inactivity");
                RestartInactivityClock();
            }
            Show();
        });

        Test("with characters off", () => Cross(false));
        Test("with characters on", () => Cross(true));
        Test("after an inactivity dismissal", Resume);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: New Year " + name, PlusTests.Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in BuiltInCommands.Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    // Don't call CheckForEvents here. It can answer mail, start talks and even finish a match.
    internal static void Show()
    {
        var calendar = CalendarController.Instance;
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        Print($"{today:yyyy-MM-dd}, start {new DateTime(GlobalValues.StartGameDate.Ticks):yyyy-MM-dd}, Continue {calendar.IsContinueInteractable}");
        Print($"in progress {calendar.IsDayInProgress}, computing {CalendarController.IsDayBeingComputed}, skipping {Skips.IsSkipping}, one day passed {calendar._oneDayPassed}");
        Print($"undismissable {GlobalValues.ManagerUndismissable}, bankruptcy ended {BankruptcyEventEngine.Instance?.IsCareerEnded}");
        if (InactivityEventEngine.Instance is { } inactivity)
        {
            var data = inactivity.CaptureState();
            var last = new DateTime(data.LastCompetitiveMatchDate.Ticks).Date;
            Print($"inactivity ended {data.IsCareerEnded}, stage {data.Stage}, last competitive match or start {last:yyyy-MM-dd}, {(today - last).Days} days");
        }
        if (calendar.IsDayInProgress) return; // The game can be changing the lists on another thread.
        Print($"tutorial {GlobalValues.IsTutorial}, restricted {calendar.IsRestricted}, month {today.Month}");
        Print($"unanswered {DataTalks.IsHaveUnAnswerDialog()}, queued {DataTalks.Pools.Count}, active email {DataEmails.GetActive()?.Subject ?? "none"}");
        Print($"unallocated {DataFinances.UnlocatedBudget}, sponsor reward {SponsorsEventEngine.Instance?.HasCompletedQuests()}");
        if (!GlobalValues.TryGetTodayMatch(out var match)) Print("no match today");
        else
        {
            Print($"match {match.Id}, participant {DataTournaments.Get(match.TournamentId)?.IsParticipant}");
            Print($"cannot field five, club {MatchesEngine.CannotFieldFive(GlobalValues.DataTeam)}, team 1 {MatchesEngine.CannotFieldFive(match.Team1)}, team 2 {MatchesEngine.CannotFieldFive(match.Team2)}");
        }
    }

    private static void RestartInactivityClock() =>
        InactivityEventEngine.Instance.RestoreState(new InactivitySaveData { LastCompetitiveMatchDate = GlobalValues.CurrentDate });

    private static IEnumerable<Wait> Resume()
    {
        var day = new DateTime(GlobalValues.CurrentDate.Year + 1, 1, 1);
        GlobalValues.CurrentDate = new(day.Ticks);
        Situation.Clear();
        InactivityEventEngine.Instance.RestoreState(new InactivitySaveData
        {
            Stage = 2, IsCareerEnded = true, LastCompetitiveMatchDate = GlobalValues.CurrentDate.AddDays(-365)
        });
        foreach (var wait in TestCommands.Run("newyear")) yield return wait;
        Check(Situation.DayIsHeld(), "the report let a dismissed manager go on");
        Same(DayNotice.Inactivity, CalendarController.Instance._outcome.Notice, "the game's reason for stopping");
        foreach (var wait in TestCommands.Run("newyear resume")) yield return wait;
        foreach (var wait in BuiltInCommands.Advance(skip: false)) yield return wait;
        Same(day.AddDays(1), new DateTime(GlobalValues.CurrentDate.Ticks).Date, "the date after resuming");
    }

    // These two season tests decline every tournament. The game otherwise fires the manager after 365 days.
    internal static IEnumerable<Wait> WithoutTournaments(DateTime end)
    {
        QualityTests.AnswerEverything();
        var before = GlobalValues.ManagerUndismissable;
        try
        {
            GlobalValues.ManagerUndismissable = true;
            foreach (var wait in BuiltInCommands.Until(end)) yield return wait;
        }
        finally { GlobalValues.ManagerUndismissable = before; }
    }

    private static IEnumerable<Wait> Cross(bool on)
    {
        var start = new DateTime(GlobalValues.CurrentDate.Year, 12, 30);
        var end = start.AddDays(3);
        GlobalValues.CurrentDate = new(start.Ticks);
        RestartInactivityClock(); // The months we jumped over weren't played.
        Set(PlusTests.Mod, "QualityPlus", true);
        Set(PlusTests.Mod, "QPPersonality", on);
        QualityTests.AnswerEverything();
        Set(PlusTests.Mod, "Cheats:Enabled", true);
        Set(PlusTests.Mod, "SkipToDate", end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        foreach (var wait in BuiltInCommands.Until(end)) yield return wait;
        Same(end, new DateTime(GlobalValues.CurrentDate.Ticks).Date, "the date after three days");
    }
}
