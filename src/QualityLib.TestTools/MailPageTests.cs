using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine.UI;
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
        TestCommands.Register("mailshow", "mailshow <overview|quiet|open|tab>: shows the new Mail page in one of its states. Use mailfill first.", Display);
        Tests.Register("mail page: opens on the overview and changes nothing", Mod, Landing, fresh: true);
        Tests.Register("mail page: opening, next, answering and back", Mod, Reading, fresh: true);
        Tests.Register("mail page: next, previous and the ways back", Mod, Steps, fresh: true);
        Tests.Register("mail page: an open email that a rule answers", Mod, Answered, fresh: true);
        Tests.Register("mail page: a request while an answered email is open", Mod, NewRequest, fresh: true);
        Tests.Register("mail page: Escape with a menu in front", Mod, Escapes, fresh: true);
        Tests.Register("mail page: a card that can't choose its group", Mod, BadCard, fresh: true);
        Tests.Register("mail page: the buttons of a tab from a chosen day", Mod, ChosenDay, fresh: true);
        Tests.Register("mail page: another career with Mail open", Mod, OtherCareer, fresh: true);
        Tests.Register("mail page: options and the game's own page", Mod, Options, fresh: true);
        Tests.Register("mail page: an error brings back the game's page", Mod, Broken, fresh: true);
        Tests.Register("mail page: 500 emails", Mod, Many, fresh: true);
    }

    private static Button[] Buttons(string start) => BuiltInCommands.Active<Button>().Where(b => b.name.StartsWith(start)).ToArray();
    private static DataEmail[] Waiting => DataEmails.Emails.Snapshot().Where(e => e.IsActive).ToArray();

    internal static IEnumerable<Wait> OpenMail()
    {
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
        GamePages.Open("inbox");
        yield return BuiltInCommands.PageReady("inbox", 0.5f);
        yield return Wait.Until(() => MailWindow.IsMounted && MailWindow.Shown != null, "the new Mail page", 5f);
        yield return Wait.Pause(0.2f);
    }

    private static IEnumerable<Wait> Display(string[] words)
    {
        Check(SeparateSaves.AreSeparate && BuiltInCommands.InCareer, "open a test career first");
        Check(MailPage.NewPage, "turn on New mail page first");
        var state = words.FirstOrDefault() ?? "overview";
        Check(state is "overview" or "quiet" or "open" or "tab", "use overview, quiet, open or tab");
        if (state == "quiet") Situation.Clear();
        foreach (var wait in OpenMail()) yield return wait;
        if (state == "open") MailWindow.Open(Waiting.LastOrDefault() ?? DataEmails.Emails.Snapshot()[^1]);
        if (state == "tab") MailWindow.PickTab(5); // Transfer news.
        yield return Wait.Pause(1f);
    }

    /// <summary>Two claims and an income to answer, a reminder, and letters of several kinds and ages.</summary>
    private static void SomeMail()
    {
        foreach (var age in new[] { 90, 45, 4, 3, 2, 1 })
        {
            var letter = Emails.Write($"Letter {age}", "", age % 2 == 0 ? EmailAuthorFactory.CreateNews() : null);
            letter.Date = new(Today.AddDays(-age).AddHours(12).Ticks);
            DataEmails.Add(letter);
        }
        Reminder(0);
        Emails.Send($"A club letter about {Emails.Link(BuiltInCommands.Player())}", "Words");
        Emails.Send("A news letter", "", EmailAuthorFactory.CreateNews());
        LawsuitEventEngine.Instance.SendLawsuit();
        LawsuitEventEngine.Instance.SendLawsuit();
        FinancesEventEngine.Instance.SendMonthlyBonus();
        Check(Waiting.Length >= 2, "expected requests to answer");
    }

    private static IEnumerable<Wait> Landing()
    {
        SomeMail();
        var before = EmailBytes();
        foreach (var wait in OpenMail()) yield return wait;
        Check(!MailWindow.IsReading, "an email opened by itself");
        Check(before.SequenceEqual(EmailBytes()), "opening the page changed the emails");
        Same(Math.Min(6, Waiting.Length), Buttons("Answer ").Length, "cards to answer");
        Check(Buttons("Know ").Length > 0, "the reminder isn't under Good to know");
        Check(Buttons("Month ").Length > 0, "no older months");
        var window = MainWindows._instance._inbox.Cast<InboxWindow>();
        Check(!window.transform.Find(MailWindow.Name).GetComponentsInChildren<TMPro.TMP_Text>().Any(t => t.text.Contains("<link")), "a subject still has the game's link in it");
        Check(window._emailCounter.GetComponentsInParent<UnityEngine.CanvasGroup>(true).Any(g => g.alpha < 0.01f), "the game's own counter still shows");

        var draws = MailWindow.Draws;
        DataEmails.OnChanged?.Invoke();
        yield return Wait.Pause(0.2f);
        Same(draws, MailWindow.Draws, "draws after a change that changed nothing");

        // Each group has its own tab, so together they have every email.
        var found = new HashSet<IntPtr>();
        for (var tab = 1; tab < MailWindow.TabCount; tab++)
        {
            MailWindow.PickTab(tab);
            yield return Wait.Pause(0.2f);
            found.UnionWith(MailWindow.Shown!.Items.Select(i => i.Email.Pointer));
            if (tab == 1) Same(Waiting.Length, MailWindow.Shown.Items.Count(), "emails on the tab To answer");
            else Same(1, Buttons("To answer line").Length, $"the line about answers on tab {tab}");
        }
        Check(found.SetEquals(DataEmails.Emails.Snapshot().Select(e => e.Pointer)), "an email is on no tab");
        Check(before.SequenceEqual(EmailBytes()), "changing tabs changed the emails");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Reading()
    {
        SomeMail();
        foreach (var wait in OpenMail()) yield return wait;
        var claim = Waiting.First(e => e.Content.TryCast<LawsuitEmailContent>() != null);
        var unread = DataEmails.Emails.Snapshot().Where(e => !e.IsRead).Select(e => e.Pointer).ToHashSet();
        BuiltInCommands.Press($"Answer {claim.Pointer}");
        yield return Wait.Pause(0.3f);
        Same(claim.Pointer, MailWindow.OpenEmail?.Pointer ?? IntPtr.Zero, "the open email");
        Same(claim.Pointer, BuiltInCommands.Active<EmailView>().Single().GetEmail().Pointer, "the email in the game's reader");
        unread.Remove(claim.Pointer);
        Check(unread.SetEquals(DataEmails.Emails.Snapshot().Where(e => !e.IsRead).Select(e => e.Pointer)), "opening one email changed what else is unread");
        Same(DataEmails.Emails.Count, MailWindow.Order.Select(i => i.Email.Pointer).Distinct().Count(), "emails that next leads to");

        LawsuitEventEngine.Instance.SendLawsuit();
        yield return Wait.Pause(0.3f);
        Same(claim.Pointer, MailWindow.OpenEmail?.Pointer ?? IntPtr.Zero, "the open email after another came");
        Check(Waiting.All(e => MailWindow.Shown!.Items.Any(i => i.Email.Pointer == e.Pointer)), "a request that came while reading isn't in the list");

        var waiting = Waiting.Length;
        BuiltInCommands.Active<EmailView>().Single().Cancel(); // Settles the claim.
        yield return Wait.Pause(0.5f);
        SkipIf(claim.IsActive, "the claim couldn't be settled here");
        Same(claim.Pointer, MailWindow.OpenEmail?.Pointer ?? IntPtr.Zero, "the open email after the answer");
        BuiltInCommands.Press("Next email");
        yield return Wait.Pause(0.3f);
        Check(MailWindow.OpenEmail is { IsActive: true }, "next doesn't lead to another email to answer");

        BuiltInCommands.Press("Back to the emails");
        yield return Wait.Pause(0.3f);
        Same(Math.Min(6, Waiting.Length), Buttons("Answer ").Length, "cards after one answer");
        Check(Waiting.Length < waiting, "the answered claim still waits");
        GamePages.Open("home");
    }

    private static IntPtr Open => MailWindow.OpenEmail?.Pointer ?? IntPtr.Zero;

    private static IEnumerable<Wait> Steps()
    {
        SomeMail();
        foreach (var wait in OpenMail()) yield return wait;
        BuiltInCommands.Press($"Answer {new MailPage().Waiting[0].Email.Pointer}");
        yield return Wait.Pause(0.3f);
        var (first, second) = (MailWindow.Order[0].Email.Pointer, MailWindow.Order[1].Email.Pointer);
        Same(first, Open, "the open email");
        Check(!Buttons("Previous email").Single().interactable, "there is a previous email before the first");
        BuiltInCommands.Press("Next email");
        yield return Wait.Pause(0.3f);
        Same(second, Open, "the open email after Next");
        BuiltInCommands.Press("Previous email");
        yield return Wait.Pause(0.3f);
        Same(first, Open, "the open email after Previous");

        // The game's arrow at the top comes back to the same email.
        var buttons = BuiltInCommands.Active<EmailView>().Single()._btnContainer;
        Check(buttons.activeSelf, "the open request has no buttons");
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
        buttons.SetActive(false); // Only drawing the reader again brings them back.
        MainWindows._instance.GoBack();
        yield return BuiltInCommands.PageReady("inbox", 0.5f);
        yield return Wait.Pause(0.3f);
        Same(first, Open, "the open email after going back to the page");
        Check(BuiltInCommands.Active<EmailView>().Single()._btnContainer.activeSelf, "the reader wasn't drawn again after going back");
        BuiltInCommands.Press("Back to the emails");
        yield return Wait.Pause(0.3f);
        Check(!MailWindow.IsReading, "still reading after Overview");

        // With nothing to answer or read, the game itself does nothing on a click on Mail in the side menu.
        Situation.Clear();
        MailPage.MarkRead(DataEmails.Emails.Snapshot());
        MailWindow.Open(DataEmails.Emails.Snapshot()[^1]);
        yield return Wait.Pause(0.3f);
        Check(MailWindow.IsReading && DataEmails.GetActive() == null && DataEmails.GetLastUnread() == null, "this needs an open email with everything read");
        MainWindows._instance.SwitchWindows("inbox");
        yield return Wait.Pause(0.3f);
        Check(!MailWindow.IsReading, "Mail in the side menu doesn't lead to the overview");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Answered()
    {
        SomeMail();
        foreach (var wait in OpenMail()) yield return wait;
        var claim = Waiting.First(e => e.Content.TryCast<LawsuitEmailContent>() != null);
        MailWindow.Open(claim);
        yield return Wait.Pause(0.3f);
        var view = BuiltInCommands.Active<EmailView>().Single();
        Check(view._btnContainer.activeInHierarchy, "the claim has no buttons");
        Skips.Begin(); // One that stops before its first day. The page isn't drawn until that is noticed.
        Check(Skips.IsSkipping, "the skip didn't begin");
        DataEmails.Deactivate(claim); // As the buttons do that a rule presses.
        Check(!view._btnContainer.activeInHierarchy, "the buttons of an answered email can still be pressed");
        yield return Wait.Until(() => !Skips.IsSkipping, "the skip to end", 5f);
        yield return Wait.Pause(0.2f);
        Same(claim.Pointer, Open, "the open email after the skip");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> NewRequest()
    {
        SomeMail();
        foreach (var wait in OpenMail()) yield return wait;
        MailWindow.PickTab(1); // To answer.
        yield return Wait.Pause(0.2f);
        var answered = MailWindow.Shown!.Items.First().Email;
        MailWindow.Open(answered);
        yield return Wait.Pause(0.2f);
        var before = MailWindow.Order.Select(i => i.Email.Pointer).ToArray();
        DataEmails.Deactivate(answered);
        yield return Wait.Pause(0.2f);
        var waiting = Waiting.Length;
        LawsuitEventEngine.Instance.SendLawsuit();
        Check(Waiting.Length > waiting, "no new request came");
        yield return Wait.Pause(0.3f);
        Same(answered.Pointer, Open, "the open email after a new request");
        var after = MailWindow.Order.Select(i => i.Email.Pointer).ToArray();
        Check(before.SequenceEqual(after.Take(before.Length)), "the list changed its order while reading");
        Check(Waiting.All(e => after.Contains(e.Pointer)), "the new request isn't in the list");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Escapes()
    {
        SomeMail();
        foreach (var wait in OpenMail()) yield return wait;
        MailWindow.Open(Waiting[0]);
        yield return Wait.Pause(0.3f);
        try
        {
            UserContextMenuBuilder.ShowFor(BuiltInCommands.Player(), new UnityEngine.Vector2(UnityEngine.Screen.width / 2f, UnityEngine.Screen.height / 2f), Ui.Font, null);
            yield return Wait.Pause(0.1f);
            Check(UserContextMenu.IsOpen, "the game's menu didn't stay open");
            Check(!MailWindow.Escape() && MailWindow.IsReading, "Escape closed the email behind the menu");
        }
        finally { UserContextMenu.Hide(); }
        // The game may close the menu first, with the same key.
        Check(!MailWindow.Escape() && MailWindow.IsReading, "the key that closed the menu closed the email too");
        yield return Wait.Pause(0.1f);
        var players = GlobalValues.DataTeam.GetAllPlayers().Snapshot();
        try
        {
            UserComparisonWindow.Show(players[0], players[1]);
            yield return Wait.Pause(0.2f);
            Check(UserComparisonWindow.IsOpen, "the game's comparison didn't open");
            Check(!MailWindow.Escape() && MailWindow.IsReading, "Escape closed the email behind the comparison");
        }
        finally { UserComparisonWindow.Hide(); }
        yield return Wait.Pause(0.1f);
        Check(MailWindow.Escape() && !MailWindow.IsReading, "Escape doesn't leave the email");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> BadCard()
    {
        const string name = "test broken group";
        Check(MailPage.TrackKinds, "cards aren't asked for a group");
        MailPage.RegisterCard(Plugin.Id, name, _ => throw new InvalidOperationException("broken on purpose"));
        var email = EmailCards.Send(Plugin.Id, name, "", "A bad card", "Words", EmailAuthorFactory.CreateNews());
        Same(MailGroup.TransferNews, MailPage.GroupOf(email), "the group from the sender");
        foreach (var wait in OpenMail()) yield return wait;
        MailWindow.PickTab(5); // Transfer news.
        yield return Wait.Pause(0.2f);
        Check(MailWindow.IsMounted && MailWindow.Shown!.Items.Any(i => i.Email.Pointer == email.Pointer), "the email isn't on the new page");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> ChosenDay()
    {
        SomeMail();
        foreach (var wait in OpenMail()) yield return wait;
        MailWindow.PickTab(5); // Transfer news.
        yield return Wait.Pause(0.2f);
        var all = MailWindow.Shown!.Items.Select(i => i.Email).ToArray();
        BuiltInCommands.Press($"Day {Today.AddDays(-2):yyyy-MM-dd}");
        yield return Wait.Pause(0.2f);
        var shown = MailWindow.Shown.Items.Select(i => i.Email).ToArray();
        var newer = all.Where(e => shown.All(s => s.Pointer != e.Pointer) && !e.IsRead).ToArray();
        Check(shown.Length > 0 && newer.Length > 0, "this needs news before and after the chosen day");
        Same($"Delete all {shown.Length}", Buttons("Delete all").Single().name, "the button");
        Buttons("Read all").Single().onClick.Invoke();
        Check(shown.All(e => e.IsRead), "an email in the list is still unread");
        Check(newer.All(e => !e.IsRead), "the button also took emails that aren't in the list");

        // A search from here also finds what is newer than the chosen day.
        var window = MainWindows._instance._inbox.Cast<InboxWindow>();
        var was = window._quickSearch._text;
        try
        {
            window._quickSearch._text = newer[0].Subject;
            window.Renew();
            yield return Wait.Pause(0.2f);
            Check(MailWindow.Shown!.Items.Any(i => i.Email.Pointer == newer[0].Pointer), "the search left out an email newer than the chosen day");
        }
        finally { window._quickSearch._text = was; }
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> OtherCareer()
    {
        SomeMail();
        foreach (var wait in OpenMail()) yield return wait;
        MailWindow.Open(Waiting[0]);
        yield return Wait.Pause(0.3f);
        Check(MailWindow.IsReading, "no email is open");
        foreach (var wait in BuiltInCommands.Load(SlotController.CurrentSlot)) yield return wait;
        Check(!MailWindow.IsReading && MailWindow.Order.Count == 0, "the last career's emails are still kept");
        foreach (var wait in OpenMail()) yield return wait;
        Check(!MailWindow.IsReading, "an email opened by itself");
        var there = DataEmails.Emails.Snapshot().Select(e => e.Pointer).ToHashSet();
        Check(MailWindow.Shown!.Items.All(i => there.Contains(i.Email.Pointer)), "an email of the last career is in the list");
        GamePages.Open("home");
    }

    /// <summary>Whether the game's own list is there and works.</summary>
    private static void OwnPage(string when)
    {
        Check(!MailWindow.IsMounted, $"the new page is still there {when}");
        var rows = BuiltInCommands.Active<EmailRow>().Where(r => r._email != null).ToArray();
        Check(rows.Length > 0 && rows[0].GetComponentsInParent<UnityEngine.CanvasGroup>(true).All(g => g.alpha > 0.9f && g.interactable), $"the game's list can't be used {when}");
        rows[^1].OnClick();
        var view = BuiltInCommands.Active<EmailView>().Single();
        Same(rows[^1]._email.Pointer, view.GetEmail().Pointer, $"the email a click opens {when}");
        Check(view.GetComponentsInParent<UnityEngine.CanvasGroup>(true).All(g => g.alpha > 0.9f && g.interactable && g.blocksRaycasts), $"the game's reader can't be used {when}");
    }

    private static IEnumerable<Wait> Options()
    {
        SomeMail();
        foreach (var wait in OpenMail()) yield return wait;
        Set(Mod, "GoodToKnow", false);
        Set(Mod, "GroupTabs", false);
        yield return Wait.Pause(0.3f);
        Same(0, Buttons("Know ").Length, "parts of Good to know with it off");
        Same(3, Buttons("Tab ").Count(b => b.transform.IsChildOf(MainWindows._instance._inbox.transform)), "tabs without groups");
        Set(Mod, "NewMailPage", false);
        yield return Wait.Pause(0.3f);
        OwnPage("after turning it off");
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
        GamePages.Open("inbox");
        yield return BuiltInCommands.PageReady("inbox", 0.5f);
        OwnPage("when it opens");
        Set(Mod, "NewMailPage", true);
        yield return Wait.Until(() => MailWindow.IsMounted, "the new page to come back", 2f);
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Broken()
    {
        SomeMail();
        foreach (var when in new[] { "in the first draw", "in a later draw", "while reading" })
        {
            // Turned on again, it gets another chance.
            Set(Mod, "NewMailPage", false);
            Set(Mod, "NewMailPage", true);
            try
            {
                if (when != "in the first draw")
                {
                    foreach (var wait in OpenMail()) yield return wait;
                    if (when == "while reading") MailWindow.Open(Waiting[0]);
                    yield return Wait.Pause(0.3f);
                    Same(when == "while reading", MailWindow.IsReading, $"whether an email is open before the error {when}");
                }
                MailWindow.BeforeDraw = () => throw new InvalidOperationException("on purpose");
                if (when == "in the first draw") GamePages.Open("inbox");
                else Emails.Send("Another letter", "Words");
                yield return BuiltInCommands.PageReady("inbox", 0.5f);
                yield return Wait.Pause(0.3f);
                OwnPage($"after an error {when}");
            }
            finally { MailWindow.BeforeDraw = null; }
            GamePages.Open("home");
            yield return BuiltInCommands.PageReady("home", 0.5f);
        }
    }

    private static IEnumerable<Wait> Many()
    {
        for (var i = DataEmails.Emails.Count; i < 500; i++)
        {
            var letter = Emails.Write($"Letter {i}", "Some words", i % 2 == 0 ? EmailAuthorFactory.CreateNews() : null);
            letter.Date = new(Today.AddDays(-i / 5).AddHours(12).Ticks);
            DataEmails.Add(letter);
        }
        Same(500, DataEmails.Emails.Count, "emails");
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
        var draws = MailWindow.Draws;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        GamePages.Open("inbox");
        MailWindow.Tick();
        Check(MailWindow.Draws > draws, "the page wasn't drawn at once, so the time says nothing");
        const double most = 500; // Far above what it takes, as several games can share the computer.
        Check(watch.Elapsed.TotalMilliseconds < most, $"Mail took {watch.Elapsed.TotalMilliseconds:0} ms to open");
        TestCommands.Print($"Mail with 500 emails opened in {watch.Elapsed.TotalMilliseconds:0} ms.");
        yield return BuiltInCommands.PageReady("inbox", 0.5f);
        MailWindow.PickTab(5);
        watch.Restart();
        MailWindow.Tick();
        Check(watch.Elapsed.TotalMilliseconds < most, $"a tab took {watch.Elapsed.TotalMilliseconds:0} ms");
        TestCommands.Print($"The tab Transfer news took {watch.Elapsed.TotalMilliseconds:0} ms.");
        yield return Wait.Pause(0.3f);
        Check(MailWindow.Shown!.Items.Count() > 100, "too few emails on the tab for this test");
        Check(MailWindow.Shown.Built <= 100, $"{MailWindow.Shown.Built} rows were made");

        // Pictures take the longest, so a new email must not make those of the others again.
        var pictures = MailWindow.Shown.Rows.ToDictionary(r => r.Item!.Email.Pointer, r => r.Picture!.GetInstanceID());
        var selected = MailWindow.Shown.Rows.First();
        var email = selected.Item!.Email.Pointer;
        UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(selected.Rect.gameObject);
        draws = MailWindow.Draws;
        Emails.Send("One more", "", EmailAuthorFactory.CreateNews());
        yield return Wait.Pause(0.3f);
        Check(MailWindow.Draws > draws, "a new email didn't draw the page again");
        Same($"Mail {email}", UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject?.name, "the selected row after the list was drawn again");
        var kept = MailWindow.Shown.Rows.Count(r => pictures.TryGetValue(r.Item!.Email.Pointer, out var was) && was == r.Picture!.GetInstanceID());
        Check(kept >= pictures.Count - 3, $"only {kept} of {pictures.Count} rows kept their picture");

        watch.Restart();
        MailWindow.Open(MailWindow.Shown.Items.Last().Email);
        MailWindow.Tick();
        Check(watch.Elapsed.TotalMilliseconds < most, $"an email took {watch.Elapsed.TotalMilliseconds:0} ms to open");
        TestCommands.Print($"An email with 500 in the list opened in {watch.Elapsed.TotalMilliseconds:0} ms.");
        yield return Wait.Pause(0.3f);
        Check(MailWindow.Shown.Rows.Any(r => MailWindow.IsOpen(r.Item!)), "the open email isn't in view in the list");
        GamePages.Open("home");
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
