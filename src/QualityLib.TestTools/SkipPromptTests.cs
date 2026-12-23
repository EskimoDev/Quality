using System;
using System.Linq;
using static QualityLib.TestTools.Situation;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class SkipPromptTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Test("illness and injury notices", Notices);
        Test("physio replies", Physio);
        Test("vacation and paperwork", Vacations);
        Test("monthly raise", Raises);
        Test("agreed signings and renewals", Contracts);

        static void Test(string name, Action run, bool fresh = true) =>
            Tests.BuiltIn($"skip day: {name}", Mod, () => { run(); return Enumerable.Empty<Wait>(); }, fresh);
    }

    private static DataTalk Ask(DialogSubject subject, DataUser author, string about = "")
    {
        TalkEventEngine.Instance.CreateDialogBySubject(subject, author, about);
        var talk = DataTalks.Talks.Snapshot().Single(t => !t.IsEnd);
        var count = talk.Messages.Count;
        Check(DayIsHeld() && !talk.IsEnd, $"{subject} didn't wait on Ask me");
        Same(count, talk.Messages.Count, "messages on Ask me");
        return talk;
    }

    private static void Answer(DataTalk talk, string key, string choice, TypeMessage expected)
    {
        var count = talk.Messages.Count;
        Set(Mod, key, choice);
        Check(ContinueIsUsable && !DayIsHeld(), $"{choice} to {talk.Messages[0].Message.Subject} still held up the day, with {OpenChats} chats and {WaitingEmails} emails open, after {expected} was expected");
        Check(talk.IsEnd && OpenChats == 0 && DataTalks.Pools.Count == 0, $"{choice} left an unfinished chat");
        Same(expected, talk.Messages[count].Message.Type, $"first reply for {choice}");
        Set(Mod, key, "AskMe");
    }

    private static DataUser[] Authors() => new DataUser[] { BuiltInCommands.Player(), GlobalValues.DataTeam.GetAllStaffs().Snapshot().First() };

    private static void Notices()
    {
        foreach (var author in Authors())
            foreach (var subject in new[] { DialogSubject.user_sick, DialogSubject.user_injured })
                Answer(Ask(subject, author), "HealthNotices", "Acknowledge", TypeMessage.ANSWER_NEUTRAL);
    }

    private static void Physio()
    {
        var player = BuiltInCommands.Player();
        var physio = DataStaffs.GetMyStaffByRole(StaffRole.Physiotherapist, true);
        Check(physio != null, "no active physio");
        player.PhysicalStatus.SetStatus(PhysicalStatusType.Injured, PhysicalStatusChangeReason.Injury, 60);
        foreach (var (choice, type) in new[] { ("KeepPlaying", TypeMessage.ANSWER_NEGATIVE),
            ("AssessFirst", TypeMessage.ANSWER_NEUTRAL), ("LetThemRecover", TypeMessage.ANSWER_POSITIVE) })
        {
            var talk = Ask(DialogSubject.treatment_of_the_injured, physio, player.Id);
            Same(PhysicalStatusChangeReason.Injury, player.PhysicalStatus.Current.Reason, "injury on Ask me");
            Answer(talk, "InjuryTreatment", choice, type);
            Same(choice == "LetThemRecover", player.PhysicalStatus.Current.Reason == PhysicalStatusChangeReason.Treated, $"treatment after {choice}");
        }
    }

    private static void Vacations()
    {
        foreach (var author in Authors())
        {
            author.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.AttendanceEnd, 0); // The career starts during an event.
            Answer(Ask(DialogSubject.vacation, author), "VacationRequests", "Decline", TypeMessage.ANSWER_NEGATIVE);
            Same(PhysicalStatusType.Active, author.PhysicalStatus.CurrentStatus, "declined vacation");
            var talk = Ask(DialogSubject.vacation, author);
            var count = talk.Messages.Count;
            Same(PhysicalStatusType.Active, author.PhysicalStatus.CurrentStatus, "vacation on Ask me");
            Answer(talk, "VacationRequests", "Accept", TypeMessage.ANSWER_POSITIVE);
            Check(talk.Messages.Count >= count + 3, "the second vacation question was skipped");
            Same(PhysicalStatusType.Vacation, author.PhysicalStatus.CurrentStatus, "accepted vacation");
            Same(7, author.PhysicalStatus.Current.Duration, "days away");
        }
    }

    private static void Raises()
    {
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p => !ContractEngine.IsOnLoan(p));
        var before = player.Contract.Salary;
        var quote = (before + 500).ToString();
        var payroll = UserEventEngine.GetFirstTeamPayroll(GlobalValues.DataTeam).Snapshot().Sum(m => m.Contract.Salary);
        TestCommands.Print($"payroll {payroll}, all members {GlobalValues.DataTeam.GetAllMembers().Snapshot().Sum(m => m.Contract.Salary)}");
        var talk = Ask(DialogSubject.wage_demand, player, quote);
        Same(before, player.Contract.Salary, "salary on Ask me");
        DataFinances.WageBudget = payroll + 499;
        Set(Mod, "WageDemandsIf", "Monthly raise");
        Set(Mod, "WageDemandsAmount", "500");
        Set(Mod, "WageDemandsOtherwise", "Decline");
        Set(Mod, "WageDemands", "Accept");
        Check(DayIsHeld() && !talk.IsEnd, "a raise short by one dollar didn't wait");
        Same(before, player.Contract.Salary, "unaffordable raise");
        DataFinances.WageBudget++;
        Set(Mod, "WageDemandsAmount", "50KK");
        Check(DayIsHeld() && !talk.IsEnd, "a bad limit didn't wait");
        Set(Mod, "WageDemandsAmount", "499");
        Answer(talk, "WageDemands", "Accept", TypeMessage.ANSWER_NEGATIVE);
        Same(before, player.Contract.Salary, "raise above the limit");
        Set(Mod, "WageDemandsAmount", "500");
        Answer(Ask(DialogSubject.wage_demand, player, quote), "WageDemands", "Accept", TypeMessage.ANSWER_POSITIVE);
        Same(before + 500, player.Contract.Salary, "salary at the limit");
        Same(payroll + 500, DataFinances.WageBudget, "wages were taken before payday");
        Answer(Ask(DialogSubject.wage_demand, player, (before + 800).ToString()), "WageDemands", "Decline", TypeMessage.ANSWER_NEGATIVE);
        Same(before + 500, player.Contract.Salary, "declined raise");
    }

    private static void Contracts()
    {
        var team = GlobalValues.DataTeam;
        var candidates = Experiments.Players().Where(p => MarketBook.MayAcquire(p) == MarketVerdict.Allowed
            && MarketBook.MayManagerSignForeigner(p) == MarketVerdict.Allowed).Take(2).ToArray();
        var signing = candidates[0];
        var renewal = BuiltInCommands.Player();
        var squad = team.FullSquad.Snapshot();
        var deals = DataOffers.ContractTransfers.Count;
        try
        {
            var incoming = Terms(signing, 5000);
            Check(DayIsHeld() && incoming.IsActive && !Booked(signing), "signing confirmed on Ask me");
            Set(Mod, "AgreedTerms", "Confirm");
            DataFinances.TransferBudget = 4999;
            DataFinances.WageBudget = 10_000_000;
            Check(DayIsHeld() && incoming.IsActive && !Booked(signing), "signed without the fee");
            DataFinances.TransferBudget++;
            DataFinances.WageBudget = 0;
            Check(DayIsHeld() && incoming.IsActive && !Booked(signing), "signed without wages");
            DataFinances.WageBudget = 10_000_000;
            while (team.FullSquad.Count < 10) team.FullSquad.Add(renewal.Id);
            Check(DayIsHeld() && incoming.IsActive && !Booked(signing), "signed into a full squad");

            Set(Mod, "AgreedTerms", "AskMe");
            var extension = Terms(renewal, 0);
            Check(DayIsHeld() && extension.IsActive && !Booked(renewal), "renewed on Ask me");
            Set(Mod, "AgreedTerms", "Confirm");
            Check(DayIsHeld() && !extension.IsActive && Booked(renewal) && !Booked(signing), "a full squad should allow only the renewal");
            team.FullSquad.RemoveAt(team.FullSquad.Count - 1);
            Check(!DayIsHeld() && !incoming.IsActive && Booked(signing), "the signing wasn't booked when a place opened");
            Check(MainWindows._instance._currentWindowName != "transfers", "confirmation opened transfers");

            var second = Terms(candidates[1], 5000);
            DataFinances.TransferBudget = 10_000;
            Check(DayIsHeld() && second.IsActive && !Booked(candidates[1]), "two players were booked for the last place");
            team.FullSquad.RemoveAt(team.FullSquad.Count - 1);
            DataFinances.TransferBudget--;
            Check(DayIsHeld() && second.IsActive && !Booked(candidates[1]), "the same transfer money was spent twice");
            DataFinances.TransferBudget++;
            Check(!DayIsHeld() && !second.IsActive && Booked(candidates[1]), "the second signing still waited with money and room for both");
        }
        finally
        {
            team.FullSquad.Clear();
            foreach (var id in squad) team.FullSquad.Add(id);
            while (DataOffers.ContractTransfers.Count > deals) DataOffers.ContractTransfers.RemoveAt(DataOffers.ContractTransfers.Count - 1);
        }

        static bool Booked(DataUser person) => DataOffers.ContractTransfers.Snapshot().Any(o => o.UserId == person.Id);

        static DataEmail Terms(DataUser person, int fee)
        {
            var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(3), 24, person, GlobalValues.TeamId, 20_000, fee, TypeContract.FULLTIME, 0) { Points = 5 };
            DataOffers.ContractOffers.Add(offer);
            var email = new DataEmail(EmailAuthorFactory.CreateBoardOfDirectorsAuthor(GlobalValues.DataTeam), true, new ContractOfferContent(offer)) { IsActive = true, Subject = "Agreed terms" };
            DataEmails.Add(email);
            return email;
        }
    }
}
