using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static QualityLib.TestTools.Tests;
using static QualityLib.MailGroup;

namespace QualityLib.TestTools;

internal static class MailPageTests
{
    private const string Mod = "eskimodev.quality";
    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static void Register()
    {
        TestCommands.Register("mailfill", "Adds four days of mail to a test career, with three requests in total.", _ => Fill());
        Tests.Register("mail page: content and senders", Mod, Groups);
        Tests.Register("mail page: counts, search, badge and batches", Mod, Overview, fresh: true);
        Tests.Register("mail page: saved emails with and without the feature", Mod, Saves, fresh: true);
    }

    private static void Fill()
    {
        Check(SeparateSaves.AreSeparate && BuiltInCommands.InCareer && GameEvents.IsCareerOpen, "open a test career first");
        Check(Situation.WaitingEmails <= 3, "more than three requests already waiting");
        var clock = GlobalValues.CurrentDate;
        var before = DataEmails.Emails.Snapshot().Select(e => e.Pointer).ToHashSet();
        var rivals = Experiments.Rivals().Where(t => !t.IsAcademy).OrderByDescending(t => t.ERS).Take(20).ToList();
        var events = Invitations.Scheduled.Where(t => t.State == TournamentState.Upcoming).OrderBy(t => t.DateStart.Ticks).Take(5).ToList();
        Check(rivals.Count >= 5 && events.Count >= 4, "need five opponents and four upcoming tournaments");
        var analyst = DataStaffs.GetMyStaffByRole(StaffRole.Analyst);
        var scout = DataStaffs.GetMyStaffByRole(StaffRole.Scout);
        var month = new DateTime(Today.Year, Today.Month, 1);
        try
        {
            // The game's senders date their letters from the clock. Never edit delivered mail.
            for (var age = 3; age >= 0; age--)
            {
                GlobalValues.CurrentDate = clock.AddDays(-age);
                var club = rivals[age];
                if (age > 0) TournamentEngine.Instance.SendPreTournamentNoticeEmail(events[age]);
                if (age == 2)
                {
                    if (analyst != null) AnalystEventEngine.Instance.SendMonthlyReport(analyst, new(month.AddMonths(-1).Ticks), new(month.Ticks));
                    if (DataStaffs.GetMyStaffByRole(StaffRole.CFO, true) != null) FinancesEventEngine.Instance.SendReport(3);
                }
                if (age == 1) ContractLetter();
                if (age == 0 && analyst != null) AnalystEventEngine.Instance.SendReport(analyst, club);
                if (scout != null && age > 0) TransferEmailComposer.SendFireSaleScoutEmail(scout, club.GetMainSquadPlayers()[0]);
                if (scout != null && age == 0)
                {
                    var players = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
                    foreach (var rival in rivals.Take(3)) players.Add(rival.GetMainSquadPlayers()[0]);
                    ScoutEventEngine.SendScoutReportEmail(scout, players);
                }
                var target = age switch { 3 => 5, 2 => 11, 1 => 16, _ => 23 };
                for (var i = 0; i < rivals.Count && Added() < target; i++)
                {
                    var team = rivals[(age * 3 + i) % rivals.Count];
                    var bench = NewsEmailTests.Bench(team);
                    if (i == 0 && bench.Count > 0) AiAcquisitionPasses.SendBenchAndListEmail(team, bench[0], team.GetMainSquadPlayers()[0]);
                    else TransferEmailComposer.SendRenewalDeclineEmail(team.GetMainSquadPlayers()[age], team);
                }
            }
        }
        finally { GlobalValues.CurrentDate = clock; }

        if (Situation.WaitingEmails < 3) FinancesEventEngine.Instance.SendMonthlyBonus();
        if (Situation.WaitingEmails < 3 && GlobalValues.DataTeam.GetAllPlayers().Snapshot().FirstOrDefault(p => !ContractEngine.IsOnLoan(p) && !DataOffers.HasActiveNegotiations(p)) is { } player)
        {
            try { EventTests.Bid(player); }
            catch (TestFailed) { } // No willing buyer. A real claim can take the place of the bid.
        }
        if (Situation.WaitingEmails < 3)
        {
            events[0].State = TournamentState.Registration;
            TournamentEngine.Instance.SendInviteEmail(events[0]);
        }
        if (Situation.WaitingEmails < 3) LawsuitEventEngine.Instance.SendLawsuit();
        Same(3, Situation.WaitingEmails, "requests in Mail");
        TestCommands.Print($"Added {Added()} emails over four days, {Situation.WaitingEmails} waiting.");

        int Added() => DataEmails.Emails.Snapshot().Count(e => !before.Contains(e.Pointer));
    }

    private static void ContractLetter()
    {
        var team = GlobalValues.DataTeam;
        var player = team.GetAllPlayers().Snapshot().First(p => p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME } && !DataOffers.ReturnIsUserInTransfers(p));
        var end = player.Contract.EndDate;
        try
        {
            player.Contract.EndDate = new(Today.AddMonths(3).Ticks);
            UserEventEngine.CheckContractExpiryNotifications(GlobalValues.CurrentDate, team, CreatorDataEmails.Emails);
        }
        finally { player.Contract.EndDate = end; }
    }

    private static IEnumerable<Wait> Groups()
    {
        // Detached objects only. Empty content would not be safe to open or save.
        static EmailAuthor Author(EmailAuthorType type)
        {
            var author = EmailAuthorFactory.Create(GlobalValues.DataTeam);
            author.Type = type;
            return author;
        }

        void Expect(MailGroup group, params EmailContent[] contents)
        {
            foreach (var content in contents)
            {
                var email = new DataEmail { Content = content, Author = Author(group == MailGroup.TransferNews ? EmailAuthorType.Team : EmailAuthorType.News) };
                Same(group, MailPage.GroupOf(email), content.GetIl2CppType().Name);
            }
        }

        Expect(MailGroup.Matches, new MapStatsReportContent(), new MonthlyReportContent(), new TournamentRegistrationContent(),
            new TournamentFinalContent(), new PlayoffTeamsContent(new Il2CppSystem.Collections.Generic.List<TeamTournamentRecord>()), new MapPoolContent());
        Expect(MyTeam, new TransferOfferContent(), new ContractOfferContent(), new RosterBuyoutContent(), new ScoutRecomendationContent(),
            new TrainingReportContent(new Il2CppSystem.Collections.Generic.Dictionary<AttributeType, float>()));
        Expect(ClubAndMoney, new BudgetTypeContent(), new SponsorTypeContent(), new FinanceReportContent(new DataFinanceReport()),
            new LawsuitEmailContent(new LawsuitCase()), new BankruptcyWarningContent(), new InactivityWarningContent(), new StickerMoneyContent());
        Expect(MailGroup.TransferNews, new TransferNewsContent());
        Expect(AwardsAndRankings, new AnnualERSRebalanceContent(), new PlayerOfYearAwardContent(), new ReputationChangesContent(), new ClubRatingRecalcContent());

        var byAuthor = new Dictionary<EmailAuthorType, MailGroup>
        {
            [EmailAuthorType.Player] = MyTeam, [EmailAuthorType.Staff] = MyTeam, [EmailAuthorType.Team] = MyTeam,
            [EmailAuthorType.Tournament] = MailGroup.Matches, [EmailAuthorType.News] = MailGroup.TransferNews,
            [EmailAuthorType.Shop] = ClubAndMoney, [EmailAuthorType.Sponsor] = ClubAndMoney, [EmailAuthorType.Lawsuit] = ClubAndMoney,
        };
        foreach (var (type, group) in byAuthor)
            foreach (var content in new EmailContent?[] { null, new AcknowledgementContent() })
                Same(group, MailPage.GroupOf(new DataEmail { Author = Author(type), Content = content }), $"{type} letter");
        yield break;
    }

    private static DataEmail Reminder(int age)
    {
        var email = Emails.Write("Reminder", "Contract", null);
        email.Date = new(Today.AddDays(-age).AddHours(18).Ticks);
        MailPage.ContractReminder(email);
        DataEmails.Add(email);
        return email;
    }

    private static IEnumerable<Wait> Overview()
    {
        var prior = DataEmails.Emails.Snapshot().Select(e => e.Pointer).ToHashSet();
        ContractLetter();
        var sent = new MailPage().GoodToKnow.FirstOrDefault(i => i.Group == MyTeam && !prior.Contains(i.Email.Pointer));
        Check(sent != null, "the game's contract sender was not recognised");
        MailPage.MarkRead(new[] { sent!.Email });
        var old = Reminder(8);
        var recent = Reminder(7);
        var newest = Reminder(0);
        foreach (var age in new[] { 1, 2, 3, 4, 45, 90 })
        {
            var letter = Emails.Write("Older", "", null);
            letter.Date = new(Today.AddDays(-age).AddHours(12).Ticks);
            DataEmails.Add(letter);
        }
        var first = Emails.Send("First", "A <b>searchable</b> letter");
        var second = Emails.Send("Second", "", EmailAuthorFactory.CreateNews());
        LawsuitEventEngine.Instance.SendLawsuit();
        FinancesEventEngine.Instance.SendMonthlyBonus();
        var active = DataEmails.Emails.Snapshot().Where(e => e.IsActive).ToArray();
        Check(active.Length >= 2, "expected two real requests");
        var page = new MailPage();
        Same(DataEmails.Emails.Count, page.All.Count, "all mail");
        Same(page.All.Count, page.Days.Sum(d => d.Club + d.News + d.Waiting), "day totals");
        Same(page.All.Count, page.Days.Take(4).Sum(d => d.Items.Count) + page.Months.Sum(m => m.Items.Count), "recent days and older months");
        Same(page.All.Count(i => i.Unread), page.Days.Sum(d => d.Unread), "day unread");
        Same(page.All.Count, page.Days.Sum(d => d.Rows.Count) + page.Waiting.Count + page.GoodToKnow.Count, "one place per email");
        Same(newest.Pointer, page.GoodToKnow.First().Email.Pointer, "newest reminder");
        Check(!page.Days.SelectMany(d => d.Rows).Any(i => i.Email.Pointer == newest.Pointer), "day button includes a highlight");
        Same(page.All.Count, Enum.GetValues<MailGroup>().Sum(g => new MailPage(g).Days.Sum(d => d.Items.Count)), "group totals");

        void Answers(MailPage filtered) => Check(active.Select(e => e.Pointer).ToHashSet().SetEquals(filtered.Waiting.Select(i => i.Email.Pointer)), "a filter lost a request");
        foreach (var group in Enum.GetValues<MailGroup>()) Answers(new(group, false));
        var window = MainWindows._instance._inbox.Cast<InboxWindow>();
        var search = window._quickSearch;
        var was = search._text;
        try
        {
            search._text = "A SEARCHABLE LETTER";
            var found = new MailPage(search: window);
            Answers(found);
            Check(found.Days.SelectMany(d => d.Rows).Any(i => i.Email.Pointer == first.Pointer), "native body search missed the letter");
            Answers(new(MailGroup.TransferNews, false, window));
        }
        finally { search._text = was; }

        var badge = new UnreadEmailIndicatorDefinition();
        void Count(MailBadge mode, int expected)
        {
            Set(Mod, "BadgeCounts", mode);
            Same(expected > 0, badge.ShouldShow(), $"visibility for {mode}");
            Same(expected, badge._count, $"badge for {mode}");
        }
        Count(MailBadge.ToAnswer, active.Length);
        Count(MailBadge.ToAnswerAndClub, active.Length + page.All.Count(i => i.Incoming && i.Unread && !i.WorldNews && i.Group != ToAnswer));
        Count(MailBadge.AllUnread, DataEmails.GetUnreadCount());

        var selected = active.Concat(new[] { first, second, second }).ToArray();
        var states = active.Select(e => e.IsRead).ToArray();
        var changes = 0;
        Il2CppSystem.Action changed = (Action)(() => changes++);
        DataEmails.OnChanged = Il2CppSystem.Delegate.Combine(DataEmails.OnChanged, changed).Cast<Il2CppSystem.Action>();
        try
        {
            Same(2, MailPage.MarkRead(selected), "read count");
            Same(1, changes, "read notifications");
            Check(first.IsRead && second.IsRead && !newest.IsRead && active.Select(e => e.IsRead).SequenceEqual(states), "wrong emails marked read");
            Same(2, MailPage.DeleteConfirmed(selected), "deleted count");
            Same(2, changes, "notifications after deletion");
            Check(!DataEmails.Emails.Contains(first) && !DataEmails.Emails.Contains(second) && active.All(e => DataEmails.Emails.Contains(e) && e.IsActive), "wrong emails deleted");
        }
        finally { DataEmails.OnChanged = Il2CppSystem.Delegate.Remove(DataEmails.OnChanged, changed)?.Cast<Il2CppSystem.Action>(); }
        MailPage.MarkRead(new[] { newest });
        Same(recent.Pointer, new MailPage().GoodToKnow.First().Email.Pointer, "seven days inclusive");
        MailPage.MarkRead(new[] { recent });
        Check(!new MailPage().GoodToKnow.Any(i => i.Email.Pointer == old.Pointer), "eight-day-old highlight");
        yield break;
    }

    // SlotDataFormatter writes a 79-element array starting with chats and emails. PrepareWrite only makes bytes.
    // Give it nil chats, then strip the header, the nil and the unchanged tail of a blank slot.
    private static byte[] EmailBytes()
    {
        var data = new SlotController.SlotData { ChatDialogs = null!, Emails = null! };
        byte[] Pack() => MessagePackStorage.PrepareWrite<SlotController.SlotData>("SlotData", data).Bytes.ToArray();
        var empty = Pack();
        Check(empty.Take(5).SequenceEqual(new byte[] { 0xdc, 0, 79, 0xc0, 0xc0 }), "unexpected SlotData layout");
        data.Emails = DataEmails.Emails;
        var full = Pack();
        var end = full.Length - (empty.Length - 5);
        Check(full.AsSpan(end).SequenceEqual(empty.AsSpan(5)), "slot tail changed while isolating emails");
        return full[4..end];
    }

    private static void SaveAndFind(byte[] expected)
    {
        var file = Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "SlotData.mpack");
        var before = File.GetLastWriteTimeUtc(file);
        BuiltInCommands.SaveNow();
        Check(File.GetLastWriteTimeUtc(file) > before && SaveWriter._failure == null, "save failed");
        Check(File.ReadAllBytes(file).AsSpan().IndexOf(expected) >= 0, "saved email array differs from the expected bytes");
    }

    private static IEnumerable<Wait> Saves()
    {
        var slot = SlotController.CurrentSlot;
        var tracking = MailPage.TrackKinds;
        try
        {
            MailPage.TrackKinds = true;
            LawsuitEventEngine.Instance.SendLawsuit();
            FinancesEventEngine.Instance.SendMonthlyBonus();
            var reminder = Reminder(0);
            var key = MailFacts.Key(reminder);
            var clicked = Emails.Send("Read this one", "Last letter");
            var expected = EmailBytes();
            var page = new MailPage();
            Check(page.Waiting.Count >= 2 && page.GoodToKnow.Any(i => i.Email.Pointer == reminder.Pointer), "missing active mail or reminder");
            Set(Mod, "BadgeCounts", MailBadge.ToAnswerAndClub);
            Check(new MailPage(MailGroup.TransferNews).Waiting.Count == page.Waiting.Count, "filter hid an answer");
            Check(expected.SequenceEqual(EmailBytes()), "display changed serialized emails");
            // The final three fields of the final letter are IsRead, IsActive and IsIncoming.
            Same((byte)0xc2, expected[^3], "unread flag before the click");
            Same(1, MailPage.MarkRead(new[] { clicked }), "read button");
            expected[^3] = 0xc3;
            Check(expected.SequenceEqual(EmailBytes()), "the click changed more than IsRead");
            SaveAndFind(expected);
            foreach (var wait in BuiltInCommands.Load(slot)) yield return wait;
            Check(expected.SequenceEqual(EmailBytes()), "email order or fields changed after loading");
            Check(new MailPage().GoodToKnow.Any(i => MailFacts.Key(i.Email) == key), "lost the contract fact");
            MailPage.TrackKinds = false;
            Set(Mod, "BadgeCounts", MailBadge.AllUnread);
            foreach (var wait in BuiltInCommands.Load(slot)) yield return wait;
            Check(!MailPage.TrackKinds && MailPage.Badge == MailBadge.AllUnread, "mail changes still on");
            Check(expected.SequenceEqual(EmailBytes()), "email order or fields changed on the second load");
            SaveAndFind(expected);
        }
        finally { MailPage.TrackKinds = tracking; }
    }
}
