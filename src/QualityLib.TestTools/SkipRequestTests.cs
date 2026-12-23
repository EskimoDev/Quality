using System;
using System.Linq;
using static QualityLib.TestTools.Situation;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class SkipRequestTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Test("renewal requests", Renewals);
        Test("psychological help", Psychology);
        Test("short starting five", ShortSquad);
        Test("inactive starters", Inactive);
        Test("office complaints", Office);
        Test("transfer requests", Transfers);

        static void Test(string name, Action run) =>
            Tests.BuiltIn($"skip day: {name}", Mod, () => { run(); return Enumerable.Empty<Wait>(); }, fresh: true);
    }

    private static DataTalk Ask(DialogSubject subject, DataUser author, string about = "")
    {
        TalkEventEngine.Instance.CreateDialogBySubject(subject, author, about);
        var talk = DataTalks.Talks.Snapshot().Single(t => !t.IsEnd);
        var messages = talk.Messages.Count;
        Check(DayIsHeld() && !talk.IsEnd, $"{subject} didn't wait on Ask me");
        Same(messages, talk.Messages.Count, $"messages on Ask me for {subject}");
        return talk;
    }

    private static void Answer(DataTalk talk, string setting, string choice)
    {
        Set(Mod, setting, choice);
        Check(ContinueIsUsable, $"{choice} didn't unlock Continue");
        Check(!DayIsHeld() && talk.IsEnd, $"{choice} didn't finish the chat and let the day advance");
        Set(Mod, setting, "AskMe");
    }

    private static bool Promised(DialogSubject subject, DataUser author) =>
        DataTalks.Promises.Snapshot().Any(p => p.Subject == subject && p.AuthorId == author.Id);

    private static void Renewals()
    {
        const string key = "RenewalRequests";
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p => !ContractEngine.IsOnLoan(p));
        var staff = GlobalValues.DataTeam.GetAllStaffs().Snapshot().First();
        var booked = DataOffers.ContractTransfers.Count;
        foreach (var author in new DataUser[] { player, staff })
        {
            author.Contract.StartDate = GlobalValues.CurrentDate.AddDays(-30);
            var end = author.Contract.EndDate;
            var wage = author.Contract.Salary;
            foreach (var subject in new[] { DialogSubject.contract_renewal, DialogSubject.contract_renewal_newcomer })
            {
                var talk = Ask(subject, author);
                Check(!Promised(subject, author), "promised a renewal on Ask me");
                DataFinances.WageBudget = 0;
                Set(Mod, key, "Agree");
                Check(DayIsHeld() && !talk.IsEnd && !Promised(subject, author), "promised a renewal without payroll room");
                DataFinances.WageBudget = 10_000_000;
                Set(Mod, key + "If", "Estimated monthly wage");
                Set(Mod, key + "Amount", "0");
                Check(DayIsHeld() && !talk.IsEnd && !Promised(subject, author), "promised a renewal above the wage limit");
                Set(Mod, key + "If", "Always");
                Answer(talk, key, "Agree");
                Check(Promised(subject, author), "the game didn't record a promise to renew");
                Same(end, author.Contract.EndDate, "end date after promising to renew");
                Same(wage, author.Contract.Salary, "wage after promising to renew");
                Same(booked, DataOffers.ContractTransfers.Count, "deals booked after promising to renew");
            }
        }
    }

    private static void Psychology()
    {
        var player = BuiltInCommands.Player();
        var psychologist = DataStaffs.GetMyStaffByRole(StaffRole.Psychologist, false);
        Check(psychologist != null, "no psychologist");
        psychologist.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.AttendanceEnd, 0);
        player.MentalStatus._currentStatus = MentalStatusType.Burnout;
        var emails = DataEmails.Emails.Count;
        var talk = Ask(DialogSubject.psychological_help, psychologist, player.Id);
        Same(MentalStatusType.Burnout, player.MentalStatus.CurrentStatus, "player morale on Ask me");
        Same(emails, DataEmails.Emails.Count, "psychologist reports on Ask me");
        Answer(talk, "PsychologicalHelp", "Decline");
        Same(MentalStatusType.Burnout, player.MentalStatus.CurrentStatus, "player morale after declining a session");
        Answer(Ask(DialogSubject.psychological_help, psychologist, player.Id), "PsychologicalHelp", "Agree");
        Same(MentalStatusType.Irritated, player.MentalStatus.CurrentStatus, "player morale after a psychologist session");
        Same(emails + 1, DataEmails.Emails.Count, "psychologist's report");
    }

    private static void ShortSquad()
    {
        var team = GlobalValues.DataTeam;
        var coach = DataStaffs.GetMyStaffByRole(StaffRole.Coach);
        Check(coach != null && team.MainSquad.Count == 5, "need a coach and five starters");
        team.MainSquad.RemoveAt(4);
        const DialogSubject subject = DialogSubject.mainsquad_not_full;
        var talk = Ask(subject, coach);
        Check(!Promised(subject, coach), "promised a full line-up on Ask me");
        Answer(talk, "ShortMainSquad", "Agree");
        Check(Promised(subject, coach), "the game didn't record a promise to fill the line-up");
        Same(4, team.MainSquad.Count, "starting five after making a promise");
    }

    private static void Inactive()
    {
        var team = GlobalValues.DataTeam;
        var player = team.GetMainSquadPlayers()[0];
        var coach = DataStaffs.GetMyStaffByRole(StaffRole.Coach);
        Check(coach != null, "no coach");
        player.PhysicalStatus.SetStatus(PhysicalStatusType.Sick, PhysicalStatusChangeReason.Illness, 3);
        const DialogSubject subject = DialogSubject.players_not_active;
        var talk = Ask(subject, coach, player.Id);
        Check(!Promised(subject, coach), "promised active starters on Ask me");
        Answer(talk, "InactivePlayers", "Agree");
        Check(Promised(subject, coach), "the game didn't record a promise to field active starters");
        Same(PhysicalStatusType.Sick, player.PhysicalStatus.CurrentStatus, "player health after making a promise");
    }

    private static void Office()
    {
        const string key = "OfficeComplaints";
        const DialogSubject subject = DialogSubject.player_complaints_about_office;
        var staff = GlobalValues.DataTeam.GetAllStaffs().Snapshot().First();
        var level = BasecampEngine.Instance.ReturnLevelBasecampItem(TypeShopItem.BOOTCAMP);
        var budget = FinancesEventEngine.Instance.GetBudgetTypeByFinance(FinanceType.SHOP);
        var talk = Ask(subject, staff);
        Check(!Promised(subject, staff), "promised an office on Ask me");
        Career.AddMoney(budget, -Budget(budget));
        Set(Mod, key, "Agree");
        Check(DayIsHeld() && !talk.IsEnd && !Promised(subject, staff), "promised an office with no shop budget");
        const int plenty = 100_000_000;
        Career.AddMoney(budget, plenty);
        Set(Mod, key + "If", "Office upgrade cost");
        Set(Mod, key + "Amount", "0");
        Check(DayIsHeld() && !talk.IsEnd && !Promised(subject, staff), "promised an office above the cost limit");
        Set(Mod, key + "If", "Always");
        Answer(talk, key, "Agree");
        Check(Promised(subject, staff), "the game didn't record the office promise");
        Same(level, BasecampEngine.Instance.ReturnLevelBasecampItem(TypeShopItem.BOOTCAMP), "office level after making a promise");
        Same(plenty, Budget(budget), "shop budget after making a promise");
    }

    private static void Transfers()
    {
        const string key = "TransferRequests";
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p =>
            !DataOffers.IsInPriceList(p) && MarketBook.MayStartListing(p) == MarketVerdict.Allowed);
        foreach (var subject in new[] { DialogSubject.transfer_request_bad_streak, DialogSubject.transfer_request_prestige_decline,
            DialogSubject.transfer_request_morale_collapse, DialogSubject.transfer_request_ambition_mismatch, DialogSubject.transfer_request_low_loyalty })
        {
            var talk = Ask(subject, player);
            Check(!DataOffers.IsInPriceList(player), $"{subject} listed the player on Ask me");
            Set(Mod, key, "Agree");
            Check(DayIsHeld() && !talk.IsEnd && !DataOffers.IsInPriceList(player), $"{subject} listed the player without List for sale");
            var question = talk.Messages[talk.Messages.Count - 1];
            if (TalkContent.AnswersOffered(question, player).Snapshot().Any(a => a.Type == TypeMessage.ANSWER_NEUTRAL))
            {
                Answer(talk, key, "Defer");
                Check(!DataOffers.IsInPriceList(player), $"deferring {subject} listed the player");
                talk = Ask(subject, player);
            }
            Answer(talk, key, "Decline");
            Check(!DataOffers.IsInPriceList(player), $"refusing {subject} listed the player");
            Answer(Ask(subject, player), key, "ListForSale");
            Check(DataOffers.IsInPriceList(player), $"agreed {subject} didn't list the player");
            DataOffers.Pricelist.Remove(player);
        }
    }
}
