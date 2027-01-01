using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

// Saved as numbers, so new ones go to the end.
internal enum RescueAnswer { None, Declined, Advance, PayCut, Ended }

/// <summary>The way out for a club that runs out of money: an advance or lower wages, at most once in two years.</summary>
internal static partial class Finances
{
    private const string RescueCard = "rescue-plan";
    private const int RescueRest = 24, AdvanceMonths = 3, CutMonths = 3; // Months.
    private const int LossDays = 90, FirstPart = 20; // Days of the books that decide, and how long an advance rests before the first part goes back.
    private const double PayCut = 0.2;

    private sealed class RescuePlan
    {
        /// <summary>The day of the email. Every booking of this plan has it in its tag.</summary>
        public int Letter { get; set; }
        public int Until { get; set; }
        /// <summary>The advance, as offered.</summary>
        public int Sum { get; set; }
        public RescueAnswer Answer { get; set; }
        public int Taken { get; set; }
        /// <summary>Parts of the advance that went back, or paydays with lower wages.</summary>
        public int Parts { get; set; }

        internal bool Runs => Answer == RescueAnswer.Advance && Parts < Long || Answer == RescueAnswer.PayCut && Parts < CutMonths;
        internal string AdvanceTag => $"[QP:advance:{Letter}]";
        /// <summary>What goes back as this part. All twelve add up to the advance.</summary>
        internal int Part(int number) => (int)((long)Sum * number / Long - (long)Sum * (number - 1) / Long);
        internal bool Valid() => Letter > 0 && Letter <= Today && Sum >= 0 && Parts >= 0 && Parts <= Long && Enum.IsDefined(Answer);
    }

    /// <summary>The plan that still waits for an answer. If the books already have its advance, our file is older than they are.</summary>
    private static RescuePlan? OpenRescue(string letter) =>
        _open?.Rescue is { Answer: RescueAnswer.None } plan && $"{plan.Letter}" == letter && Today <= plan.Until && !PlusContracts.IsBooked(plan.AdvanceTag) ? plan : null;

    /// <summary>The money of a rescue plan is no income. The parts that go back do count, as less of it.</summary>
    internal static bool IsAdvance(DataTransaction booking) => booking.Amount > 0 && booking.Description?.Contains("[QP:advance:") == true;

    /// <summary>Once a day, after the sponsors have paid.</summary>
    private static void CheckRescue(Book book, DataTeam club, Dictionary<string, int> bases)
    {
        if (book.Rescue is { } plan)
        {
            if (plan.Answer == RescueAnswer.None && PlusContracts.IsBooked(plan.AdvanceTag)) (plan.Answer, plan.Taken) = (RescueAnswer.Advance, Today);
            if (plan.Answer == RescueAnswer.None && Today > plan.Until) plan.Answer = RescueAnswer.Declined;
            if (plan.Runs)
            {
                if (plan.Answer == RescueAnswer.PayCut) CutWages(plan, club);
                else if (Date(Today).Day == PayDay && Today - plan.Taken >= FirstPart)
                {
                    plan.Parts++;
                    Pay(-plan.Part(plan.Parts), T($"Part {plan.Parts} of {Long} of the advance goes back"), $"[QP:advance:{plan.Letter}:{plan.Parts}]");
                }
                return;
            }
            if (plan.Answer == RescueAnswer.None || Date(Today) < Date(plan.Letter).AddMonths(RescueRest)) return;
        }
        if (DataFinances.Club.TotalBudget >= 2 * SkipDeals.Wages(club) || Today - Math.Max(book.Since, Day(LoanWatch.DateOf(GlobalValues.StartGameDate))) < FewestDays ||Result() >= 0) return;
        book.Rescue = new() { Letter = Today, Until = Today + DaysToChoose, Sum = AdvanceMonths * bases.Values.Sum() };
        EmailCards.Send(Plugin.Id, RescueCard, $"{Today}", T("A rescue plan for the club"),
            T($"All budgets together hold {Deal.Money(DataFinances.Club.TotalBudget)}. That is less than two months of wages, and the club is losing money. You can take an advance from your sponsors or lower the wages for three months. Answer by {Date(book.Rescue.Until):d MMMM yyyy}. The next such offer can come in {RescueRest} months at the earliest."));
    }

    /// <summary>The club you leave gives back the rest of its advance at once, from the four sums the computer runs it with, and never below zero.</summary>
    private static void TakeBack(RescuePlan plan, DataTeam old)
    {
        var owed = 0;
        for (var part = plan.Parts + 1; part <= Long; part++) owed += plan.Part(part);
        int Less(int budget)
        {
            var paid = Math.Clamp(budget, 0, owed);
            owed -= paid;
            return budget - paid;
        }
        old.TransferBudget = Less(old._transferBudget);
        old.MarketingBudget = Less(old.MarketingBudget);
        old.OperationalBudget = Less(old.OperationalBudget);
        old.WageBudget = Less(old.WageBudget);
    }

    /// <summary>What the club earned and spent lately. Transfers, the shop and money moved to or from the academy are the player's choice, so they make it neither a loss nor a profit.</summary>
    private static long Result() => DataFinances.Club.Transactions.Snapshot().Where(t => Day(LoanWatch.DateOf(t.Date)) > Today - LossDays
        && t.TypeTransaction is not (FinanceType.TRANSFER or FinanceType.LOAN or FinanceType.CREDIT or FinanceType.SHOP or FinanceType.ACADEMY_TRANSFER)).Sum(t => (long)t.Amount);

    /// <summary>The game pays the wages on the 1st as always. A fifth of what it booked comes back, and everyone who is paid loses a step of morale, unless their character shrugs it off as the game has it.</summary>
    private static void CutWages(RescuePlan plan, DataTeam club)
    {
        if (Date(Today).Day != 1) return;
        var wages = -DataFinances.Club.Transactions.Snapshot().Where(t => t.TypeTransaction == FinanceType.WAGE && t.Amount < 0 && Day(LoanWatch.DateOf(t.Date)) == Today).Sum(t => (long)t.Amount);
        if (wages <= 0) return;
        plan.Parts++;
        Pay((int)Math.Round(wages * PayCut), T($"Lower wages, month {plan.Parts} of {CutMonths}"), $"[QP:cut:{plan.Letter}:{plan.Parts}]", FinanceType.WAGE);
        foreach (var person in UserEventEngine.GetFirstTeamPayroll(club).Snapshot()) Shift(person, -1, MentalChangeReason.PromiseFailed);
    }

    /// <summary>An answer from the email. False if there is nothing left to answer.</summary>
    private static bool ChooseRescue(string letter, RescueAnswer answer)
    {
        var done = false;
        Change(_ =>
        {
            if (CalendarController.Instance is { IsDayInProgress: true } || OpenRescue(letter) is not { } plan) return;
            if (answer == RescueAnswer.Advance && !Pay(plan.Sum, T("Advance from your sponsors"), plan.AdvanceTag)) return;
            (plan.Answer, plan.Taken) = (answer, Today);
            done = true;
        });
        EmailCards.Refresh();
        return done;
    }

    private static void DrawRescue(Panel panel, EmailCard card)
    {
        lock (Gate)
        {
            if (!IsActive) return; // It rests.
            if (OpenRescue(card.Data) is not { } plan)
            {
                panel.Note(_open!.Rescue is { Answer: RescueAnswer.Advance or RescueAnswer.PayCut } last && $"{last.Letter}" == card.Data ? Progress(last) : T("There is nothing left to answer here."));
                return;
            }
            var cut = Rounded(SkipDeals.Wages(GlobalValues.DataTeam) * PayCut);
            PersonCharacter.AnswerRow(panel, T("Take the advance"), plan.Sum > 0
                ? T($"{Deal.Money(plan.Sum)} now. {Deal.Money(plan.Part(1))} goes back on the 20th of each month, {Long} times.") : T("You have no sponsor who could pay it."),
                ButtonColor.Green, plan.Sum > 0, () => ChooseRescue(card.Data, RescueAnswer.Advance));
            PersonCharacter.AnswerRow(panel, T("Lower the wages"), T($"About {Deal.Money(cut)} less on each of the next {CutMonths} paydays. Players and staff of the main team can lose a step of morale each time."),
                ButtonColor.Cyan, true, () => ChooseRescue(card.Data, RescueAnswer.PayCut));
            PersonCharacter.AnswerRow(panel, T("No plan"), T("Nothing changes."), ButtonColor.Red, true, () => ChooseRescue(card.Data, RescueAnswer.Declined));
        }
    }

    private static string Progress(RescuePlan plan) => plan.Answer == RescueAnswer.Advance
        ? T($"You took the advance of {Deal.Money(plan.Sum)}. {plan.Parts} of {Long} parts have gone back.")
        : T($"You lowered the wages. {plan.Parts} of {CutMonths} paydays are over.");
}
