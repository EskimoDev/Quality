using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Unity.IL2CPP;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>QP Personality: the windows and letters around an IGL change, with clicks on their own buttons. The rules behind them are in PersonTalkTests.</summary>
internal static class PersonTalkWindowTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";
    private const string Speak = "Speak to them first", ChangeNow = "Change now", Break = "Break the agreement", Leave = "Leave it as it is";
    private const string Settle = PersonMailTests.Notice, Had = ": we had an agreement", Ready = ": ready to hand over";

    internal static void Register()
    {
        Test("cancel", Cancel);
        Test("speak and leave it", Left);
        Test("agree", Agreeing);
        Test("change now, and the list once", Changing);
        Test("break the agreement", Breaking);
        Test("yes to what was agreed", Agreed);
        Test("no money", NoMoney);
        Test("the role back is free", Return);
        foreach (var answer in new[] { "Not now", "One month's wage", "The role back" }) Test($"letter, {answer.ToLowerInvariant()}", () => Letter(answer));
        Test("letter, agree a price", Price);
        Test("Hide while a window is open", Hide);
        Test("texts with each setting", Settings);
        Test("a skip stops for the list and the reminder", Skip);
        Test("an old letter and a newer agreement", OldLetter);
        Test("another wage behind the talk", OtherTerms);
        Test("another refusal behind the question", OtherRefusal);
        Test("a price once the setting is on", PriceLater);
        foreach (var style in new[] { MenuStyle.EM26, MenuStyle.System })
        {
            var kind = style == MenuStyle.EM26 ? "native" : "replacement";
            Tests.BuiltIn($"native: talk bubble sizes, {kind}", QualityLib.Plugin.Id, () => BubbleSizes(style), opens: true);
            Tests.BuiltIn($"native: talk bubble in every language, {kind}", QualityLib.Plugin.Id, () => BubbleLanguages(style), opens: true);
        }
        TestCommands.Register("talkshots", "talkshots: saves pictures of the windows and letters around an IGL change in BepInEx/shots, from a fresh test career.", _ => LoanContractDateTests.WithCleanCareer(Shoot));

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: talk window, " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(() => Closing(run))) yield return wait;
        }

        static IEnumerable<Wait> Closing(Func<IEnumerable<Wait>> run)
        {
            try
            {
                foreach (var wait in run()) yield return wait;
            }
            finally { PersonRoleTests.CloseQuestions(); }
        }
    }

    // What is on screen

    private static NativeWindow? Window => PersonRoleTests.IglWindow;
    private static string Words => Window == null ? "" : PersonRoleTests.Asked;
    private static bool Has(string text) => Words.Contains(text);
    private static string Date(int days) => new DateTime(GlobalValues.CurrentDate.Ticks).AddDays(days).ToString("d MMMM yyyy", Translations.Culture);
    private static string Sum(int amount) => "$" + amount.ToString("N0", Translations.Culture);

    private static RectTransform? Find(string button) => Window?.Content.GetComponentsInChildren<RectTransform>().FirstOrDefault(r => r.name == button);
    private static bool IsUsable(string button) => (Find(button) ?? throw new TestFailed($"no button {button} in: {Words}")).GetComponentInChildren<Button>().interactable;

    private static IEnumerable<Wait> Click(string button)
    {
        yield return Wait.Pause(.3f); // It can only be clicked once a frame with it has been drawn.
        NativeTests.Press(Find(button) ?? throw new TestFailed($"no button {button} in: {Words}"));
        yield return Wait.Pause(.3f);
    }

    private static IEnumerable<Wait> Appoint(string id)
    {
        Ask(Store, "Appoint", P(id));
        yield return Wait.Pause(.3f);
        Check(Has($"Make {P(id).Nick} IGL?"), $"the question didn't open, but: {Words}");
    }

    private static IEnumerable<Wait> List()
    {
        yield return Wait.Until(() => Has(": who minded"), "the list", 5f);
        yield return Wait.Pause(.3f);
    }

    private static DataEmail Mail(string subject) => DataEmails.Emails.Snapshot().LastOrDefault(e => e.Subject?.Contains(subject) == true) ?? throw new TestFailed($"no letter with {subject}");
    private static Transform[] Cards => Active<RectTransform>().Where(r => r.name == "QualityEmailCard").ToArray();
    private static bool OnCard(string text) => Cards.SelectMany(c => c.GetComponentsInChildren<TMP_Text>()).Any(t => t.text.Contains(text));
    private static Button? Answer(string name) => Cards.SelectMany(c => c.GetComponentsInChildren<Button>()).FirstOrDefault(b => b.name == name);

    private static IEnumerable<Wait> Open(string subject)
    {
        var mail = Mail(subject);
        Ask("AgreedPage", "OpenEmail", mail);
        yield return Wait.Until(() => GamePages.Current == "inbox" && Active<EmailView>().Any(v => v._subject.text == mail.Subject), "the letter", 10f);
        yield return Wait.Pause(.5f);
    }

    // The question and the talk

    private static IEnumerable<Wait> Cancel()
    {
        var five = Start();
        foreach (var wait in Appoint(five[1])) yield return wait;
        Check(Has("Nobody has agreed to this yet. If you change now, morale falls after today:"), $"the first line is missing: {Words}");
        Check(Has($"{P(five[0]).Nick}: up to two steps. The rest of the five: up to one step each."), $"what it costs is missing: {Words}");
        foreach (var wait in Click("Cancel")) yield return wait;
        Check(Window == null && P(five[0]).IsIGL, "Cancel left a window or gave the role away");
        Days(1);
        Same(Same7, Moods(five), "morale after Cancel");
    }

    private static IEnumerable<Wait> Left()
    {
        var five = Start();
        foreach (var wait in Appoint(five[1])) yield return wait;
        foreach (var wait in Click(Speak)) yield return wait;
        Check(Has("I'd like to keep the role.") && Has("I'd do it."), $"somebody says something else: {Words}");
        foreach (var wait in Click(Leave)) yield return wait;
        Check(Window == null, "the talk stayed open");
        foreach (var wait in Appoint(five[1])) yield return wait;
        Check(Has($"{P(five[0]).Nick}: two steps."), $"the question doesn't know more after the talk: {Words}");
        foreach (var wait in Click(ChangeNow)) yield return wait;
        Days(1);
        Same(Now, Moods(five), "morale after a talk without an agreement");
    }

    private static IEnumerable<Wait> Agreeing()
    {
        var five = Start();
        foreach (var wait in Appoint(five[1])) yield return wait;
        foreach (var wait in Click(Speak)) yield return wait;
        var (from, until, wage) = (Date(14), Date(42), Sum(P(five[0]).Salary));
        Check(Has($"From {from}. {wage} on the day of the change.") && Has($"by {until}."), $"other terms than expected: {Words}");
        foreach (var wait in Click("Agree")) yield return wait;
        Check(Window == null && P(five[0]).IsIGL, "Agree left a window or gave the role away");
        Same(Budget, PersonTalkTests.Money, "money after agreeing");
        foreach (var wait in Appoint(five[1])) yield return wait;
        Check(Has($"{P(five[0]).Nick} has your word until {from}."), $"nothing was agreed: {Words}");
    }

    private static IEnumerable<Wait> Changing()
    {
        var five = Start();
        foreach (var wait in Appoint(five[1])) yield return wait;
        foreach (var wait in Click(ChangeNow)) yield return wait;
        Check(Window == null && P(five[1]).IsIGL, "Change now didn't give the role");
        Days(1);
        Same(Now, Moods(five), "morale after the change");
        foreach (var wait in List()) yield return wait;
        foreach (var text in new[] { "Would have kept the role.", "Would have liked to be asked.", $"Stands by {P(five[0]).Nick}.", "Two won series settle it.", "The IGL is your decision.", "Down two steps", "Down one step", "No change" })
            Check(Has(text), $"the list doesn't say \"{text}\": {Words}");
        foreach (var wait in Click("Close")) yield return wait;
        yield return Wait.Pause(1.5f);
        Check(Window == null, "the list came twice");
        Same(1, PlusPlaceTests.Mails(P(five[0]).Nick + Settle), "letters");
    }

    private static IEnumerable<Wait> Breaking()
    {
        var five = Start();
        Agree(five[1]);
        Days(3);
        foreach (var wait in Appoint(five[2])) yield return wait;
        Check(IsUsable(Speak), "nobody else can be agreed on");
        PersonRoleTests.No();
        foreach (var wait in Appoint(five[1])) yield return wait;
        Check(Find(Speak) == null, "a talk about what is agreed already");
        Check(Has("goes down three steps, won't sign with you again and asks to leave.") && Has("up to two steps each."), $"what it costs is missing: {Words}");
        foreach (var wait in Click(Break)) yield return wait;
        Check(P(five[1]).IsIGL, "the button didn't give the role");
        Days(1);
        Same((BrokenWord, true), (Moods(five), P(five[0]).WantsTransfer), "morale and the wish to leave");
        foreach (var wait in List()) yield return wait;
        Check(Has("You broke your word.") && Has("Down three steps"), $"the list doesn't say so: {Words}");
    }

    private static IEnumerable<Wait> Agreed()
    {
        var five = Start();
        Agree(five[1]);
        Days(14);
        Same(1, PlusPlaceTests.Mails(P(five[0]).Nick + Ready), "reminders on the first day");
        DataFinances.Club.OperationalBudget = Budget;
        foreach (var wait in Appoint(five[1])) yield return wait;
        Check(Has($"Agreed with {P(five[0]).Nick}. Nobody loses morale.") && Has($"{Sum(P(five[0]).Salary)} is paid when the day ends."), $"other words: {Words}");
        foreach (var wait in Click("Yes")) yield return wait;
        Check(P(five[1]).IsIGL, "Yes didn't give the role");
        Days(1);
        Same((Same7, Budget - P(five[0]).Salary), (Moods(five), PersonTalkTests.Money), "morale and money after the change");
        yield return Wait.Pause(1.5f);
        Check(Window == null, "a list although nobody minded");
    }

    private static IEnumerable<Wait> NoMoney()
    {
        var five = Start();
        Agree(five[1]);
        Days(14);
        DataFinances.Club.OperationalBudget = P(five[0]).Salary - 1;
        foreach (var wait in Appoint(five[1])) yield return wait;
        Check(!IsUsable("Yes") && Has($"You need {Sum(P(five[0]).Salary)}."), $"Yes can be pressed without the money: {Words}");
        PersonRoleTests.No();
        // Spent while the question is open.
        DataFinances.Club.OperationalBudget = Budget;
        foreach (var wait in Appoint(five[1])) yield return wait;
        DataFinances.Club.OperationalBudget = 0;
        foreach (var wait in Click("Yes")) yield return wait;
        Check(P(five[0]).IsIGL && !IsUsable("Yes"), "the role went without the money");
    }

    private static IEnumerable<Wait> Return()
    {
        var five = Start();
        Give(five[1]);
        Days(1);
        foreach (var wait in List()) yield return wait;
        foreach (var wait in Click("Close")) yield return wait;
        foreach (var wait in Appoint(five[0])) yield return wait;
        Check(Has($"{P(five[0]).Nick} gets the role back. Nobody loses morale."), $"other words: {Words}");
        foreach (var wait in Click("Yes")) yield return wait;
        Days(1);
        Same((true, "6 6 7 6 7"), (P(five[0]).IsIGL, Moods(five)), "the role and morale after the return");
    }

    // The letters

    private static IEnumerable<Wait> Letter(string answer)
    {
        var five = Start();
        Give(five[1]);
        Days(1);
        foreach (var wait in List()) yield return wait;
        foreach (var wait in Click("Close")) yield return wait;
        DataFinances.Club.OperationalBudget = 0;
        foreach (var wait in Open(P(five[0]).Nick + Settle)) yield return wait;
        Check(OnCard($"I was IGL, and it changed without an agreement. We can settle this until {Date(28)}."), "the letter says something else");
        Check(OnCard($"One step comes back for: {P(five[0]).Nick}, {P(five[2]).Nick}."), "the letter doesn't name who gets a step back");
        Check(Answer("One month's wage")?.interactable == false, "the wage can be paid without the money");
        DataFinances.Club.OperationalBudget = Budget;
        EmailCards.Refresh();
        yield return Wait.Pause(.5f);
        (Answer(answer) ?? throw new TestFailed($"no answer {answer}")).onClick.Invoke();
        yield return Wait.Pause(.5f);

        var (pays, back) = (answer == "One month's wage", answer == "The role back");
        Same(pays ? Budget - P(five[0]).Salary : Budget, PersonTalkTests.Money, "money after the answer");
        Same(back, P(five[0]).IsIGL, "whether the first one has the role again");
        Same(answer == "Not now", Answer(answer) != null, "whether the letter can still be answered");
        Days(1);
        Same(answer == "Not now" ? Now : "6 6 7 6 7", Moods(five), "morale a day later");
    }

    private static IEnumerable<Wait> Price()
    {
        var five = PersonTalkTests.Break();
        var old = P(five[0]);
        foreach (var wait in List()) yield return wait;
        foreach (var wait in Click("Close")) yield return wait;
        foreach (var wait in Open(old.Nick + Had)) yield return wait;
        Check(OnCard("You didn't wait. I won't sign with you again, and I'd like to leave."), "the letter says something else");
        // The wish to leave is part of the game's value, and it ends with the click. So the price is the one from before.
        var fee = old.TransferCost;
        var agree = Answer("Agree a price") ?? throw new TestFailed("no price can be agreed");
        Check(agree.interactable && OnCard($"The first bid of {Sum(fee)} or more is accepted"), "the letter offers another price, or none");
        agree.onClick.Invoke();
        yield return Wait.Pause(.5f);
        Check(OnCard($"Agreed: a price of {Sum(fee)} until "), "the letter doesn't show the price");
        Days(1);
        Check(!old.WantsTransfer, "a wish to leave with a price agreed");
        foreach (var wait in OpenPage(old)) yield return wait;
        Check(Active<TMP_Text>().Any(t => t.text.Contains("Won't sign with you again.")), "the player's page doesn't say so");
    }

    private static IEnumerable<Wait> OpenPage(DataPlayer player)
    {
        GamePages.OpenPlayer(player);
        var page = PlayerStatisticsTabTests.Window;
        yield return Wait.Until(() => MainWindows._instance._currentWindow == MainWindows._instance._player && page._player?.Id == player.Id, "the player's page", 10f);
        page._attributesButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(1f);
    }

    // Hidden, the setting and a skip

    private static IEnumerable<Wait> Hide()
    {
        var five = Start();
        void Hidden(bool hide) => Ask(Store, "Hide", five[0], hide);
        foreach (var wait in Appoint(five[1])) yield return wait;
        Hidden(true);
        Check(!Has("up to two steps") && Has("The rest of the five: up to one step each."), $"the question after Hide: {Words}");
        foreach (var wait in Click(Speak)) yield return wait;
        Check(!Has("I'd like to keep the role.") && Has($"Terms: from {Date(14)}, {Sum(P(five[0]).Salary)}."), $"the talk after Hide: {Words}");
        Hidden(false);
        Check(Has("I'd like to keep the role.") && !Has("Terms: from"), $"the talk after Show: {Words}");
        Hidden(true);
        foreach (var wait in Click(Leave)) yield return wait;

        Hidden(false);
        Give(five[1]);
        Days(1);
        foreach (var wait in List()) yield return wait;
        Check(Has("Would have kept the role."), $"no row before Hide: {Words}");
        Hidden(true);
        Check(Has(": who minded") && !Has("Would have kept the role."), $"the list after Hide: {Words}");
        Same(Now, Moods(five), "morale, whoever is hidden");
        foreach (var wait in Click("Close")) yield return wait;
        foreach (var wait in Open(P(five[0]).Nick + Settle)) yield return wait;
        Check(!OnCard("I was IGL") && Answer("The role back") != null, "the letter after Hide");
        Check(!Mail(P(five[0]).Nick + Settle).BodyBeforeContent.Contains("I was IGL"), "the game's save has what somebody thinks");
    }

    private static IEnumerable<Wait> Settings()
    {
        foreach (var voice in new[] { 1, 0, -1 })
        {
            var five = Start(old: voice);
            Agree(five[1]);
            foreach (var setting in new[] { "NeverAgain", "TwelveMonths", "Off" })
            {
                Set(Mod, "PersonBroken", setting);
                foreach (var wait in Appoint(voice < 0 ? five[2] : five[1])) yield return wait;
                var expected = (voice, setting) switch
                {
                    (1, "NeverAgain") => "goes down three steps, won't sign with you again and asks to leave.",
                    (1, "TwelveMonths") => "goes down three steps and won't sign with you for 12 months.",
                    (1, _) => "goes down three steps.",
                    (0, "Off") => "goes down two steps.",
                    (0, _) => "goes down two steps and won't sign with you for 12 months.",
                    _ => "goes down one step."
                };
                Check(Has($"{P(five[0]).Nick} {expected}"), $"Voice {voice} with {setting}: {Words}");
                PersonRoleTests.CloseQuestions();
            }
            Set(Mod, "PersonBroken", "NeverAgain");
            foreach (var wait in Fresh(null)) yield return wait;
        }
    }

    /// <summary>Goes on to a day after which the club has no match for three days. A match stops a skip as well.</summary>
    private static IEnumerable<Wait> QuietDays(int atLeast)
    {
        static bool Busy()
        {
            var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
            return MatchStorage.GetByDateRange(new(today.AddDays(1).Ticks), new(today.AddDays(4).AddTicks(-1).Ticks), null).Snapshot()
                .Any(m => !m.IsMatchOver && (m.Team1Id == GlobalValues.TeamId || m.Team2Id == GlobalValues.TeamId));
        }

        for (var days = 0; ; days++)
        {
            foreach (var wait in PlayToday()) yield return wait;
            if (days >= atLeast && !Busy()) yield break;
            Check(days < 30, "the club had a match within three days for a month");
            Situation.Clear();
            foreach (var wait in Advance(skip: false)) yield return wait;
        }
    }

    /// <summary>The club's matches of today with the quick result. The day stays.</summary>
    private static IEnumerable<Wait> PlayToday()
    {
        var day = Date(0);
        for (var played = 0; GlobalValues.TryGetTodayMatch(out var match); played++)
        {
            Check(played < 5, "the club still has a match today");
            var id = match.Id;
            Situation.Clear();
            Press("ContinueBtn");
            yield return Wait.Until(() => Active<PopupStartDebugMatch>().Length > 0 || MatchStorage.Get(id)?.IsMatchOver == true, "the match preview", 20f);
            if (Active<PopupStartDebugMatch>().FirstOrDefault() is { } preview) preview.FastResult();
            yield return Wait.Until(() => MatchStorage.Get(id)?.IsMatchOver == true, "the result", 20f);
            yield return AutosaveTests.WriterIdle();
            yield return Wait.Pause(1f);
            foreach (var result in Active<WinLossPopup>()) result.gameObject.SetActive(false);
            foreach (var open in Active<PopupStartDebugMatch>()) open.Close();
            Same(day, Date(0), "the day after the match");
        }
    }

    /// <summary>Whether the game has a reason of its own to stop a skip today.</summary>
    private static bool GameAsks => Situation.WaitingEmails + Situation.OpenChats > 0 || GlobalValues.TryGetTodayMatch(out _);

    private static IEnumerable<Wait> SkipOnce(string what)
    {
        var day = Date(1);
        Situation.Clear();
        foreach (var wait in Advance(skip: true)) yield return wait;
        Same(day, Date(0), $"the day the skip stopped for {what}");
    }

    /// <summary>A stop only proves something if the game asked nothing that day. If it did, all of it starts again a day later.</summary>
    private static IEnumerable<Wait> Skip()
    {
        QualityTests.AnswerEverything();
        for (var attempt = 0; ; attempt++)
        {
            var asked = false;
            foreach (var wait in Once()) yield return wait;
            if (!asked) yield break;
            Check(attempt < 4, "the game asked something of its own five times, so this proves nothing");
            foreach (var wait in Fresh(null)) yield return wait;

            IEnumerable<Wait> Once()
            {
                foreach (var wait in QuietDays(attempt)) yield return wait;
                foreach (var wait in Stops()) yield return wait;
            }

            IEnumerable<Wait> Stops()
            {
                var five = Start(old: -1);
                // The one who only plays their own game agrees for tomorrow, so the reminder comes first.
                Agree(five[1]);
                foreach (var wait in SkipOnce("the reminder")) yield return wait;
                if (asked = GameAsks) yield break;
                Same(1, PlusPlaceTests.Mails(P(five[0]).Nick + Ready), "reminders");
                SaveNow();
                Check(!PersonMatterTests.Read()["IglTalk"]!["Agreement"]!["Stop"]!.GetValue<bool>(), "the skip didn't stop for the reminder");
                Give(five[2]);
                foreach (var wait in SkipOnce("the list")) yield return wait;
                if (asked = GameAsks) yield break;
                foreach (var wait in SkipOn()) yield return wait;
            }
        }
    }

    /// <summary>The list is there once, and the next skip goes on.</summary>
    private static IEnumerable<Wait> SkipOn()
    {
        foreach (var wait in List()) yield return wait;
        foreach (var wait in Click("Close")) yield return wait;
        var before = GlobalValues.CurrentDate.Ticks;
        Situation.Clear();
        foreach (var wait in Advance(skip: true)) yield return wait;
        Check(GlobalValues.CurrentDate.Ticks > before, "the next skip didn't leave the day");
        yield return Wait.Pause(1f);
        Check(Window == null, "the list came again after the next skip");
    }

    // After the review

    /// <summary>The letter of the one before last, while the present IGL has an agreement.</summary>
    private static IEnumerable<Wait> OldLetter()
    {
        var five = Start(next: 1);
        Give(five[1]);
        Days(1);
        foreach (var wait in List()) yield return wait;
        foreach (var wait in Click("Close")) yield return wait;
        Agree(five[2]);
        IEnumerable<Wait> RoleBack()
        {
            foreach (var wait in Open(P(five[0]).Nick + Settle)) yield return wait;
            (Answer("The role back") ?? throw new TestFailed("the role can't be asked for")).onClick.Invoke();
            yield return Wait.Pause(.3f);
            Check(P(five[1]).IsIGL && Has($"{P(five[1]).Nick} has your word until "), $"the role went without a warning: {Words}");
        }
        foreach (var wait in RoleBack()) yield return wait;
        PersonRoleTests.No();
        Days(1);
        Check(P(five[1]).IsIGL && !P(five[1]).WantsTransfer, "Cancel broke the agreement");

        foreach (var wait in RoleBack()) yield return wait;
        foreach (var wait in Click(Break)) yield return wait;
        Check(P(five[0]).IsIGL, "the button didn't give the role");
        EmailCards.Refresh();
        yield return Wait.Pause(.5f);
        Check(!OnCard("is IGL again."), "the letter calls a broken agreement settled");
        Days(1);
        Check(P(five[1]).WantsTransfer, "the agreement wasn't broken");
        PersonRoleTests.CloseQuestions();
        foreach (var wait in Open(P(five[0]).Nick + Settle)) yield return wait;
        Check(Answer("One month's wage") == null, "the letter is still open for someone who has the role");
    }

    private static IEnumerable<Wait> OtherTerms()
    {
        var five = Start();
        var old = P(five[0]);
        foreach (var wait in Appoint(five[1])) yield return wait;
        foreach (var wait in Click(Speak)) yield return wait;
        var wage = old.Salary * 2;
        old.Contract.SetWage(wage);
        foreach (var wait in Click("Agree")) yield return wait;
        Check(Has($"{Sum(wage)} on the day of the change."), $"the new wage wasn't shown before it was agreed: {Words}");
        foreach (var wait in Click("Agree")) yield return wait;
        Check(Window == null, "the talk stayed open");
        Days(14);
        DataFinances.Club.OperationalBudget = Budget;
        foreach (var wait in Appoint(five[1])) yield return wait;
        Check(Has($"{Sum(wage)} is paid when the day ends."), $"another wage than agreed: {Words}");
    }

    private static IEnumerable<Wait> OtherRefusal()
    {
        var five = Start();
        Agree(five[1]);
        Set(Mod, "PersonBroken", "Off");
        foreach (var wait in Appoint(five[1])) yield return wait;
        Check(!Has("asks to leave"), "a refusal with the setting off");
        Set(Mod, "PersonBroken", "NeverAgain");
        foreach (var wait in Click(Break)) yield return wait;
        Check(P(five[0]).IsIGL && Has("asks to leave"), $"the new refusal wasn't shown before the change: {Words}");
        foreach (var wait in Click(Break)) yield return wait;
        Days(1);
        Check(P(five[1]).IsIGL && P(five[0]).WantsTransfer, "no break after confirming the new terms");
    }

    private static IEnumerable<Wait> PriceLater()
    {
        Set(Mod, "PersonBroken", "Off");
        var id = PersonTalkTests.Break()[0];
        PersonRoleTests.CloseQuestions();
        Days(3);
        Same(0, PlusPlaceTests.Mails(P(id).Nick + Had), "letters about a refusal with the setting off");
        Check(Ask(Store, "PriceLetter", id) == null, "a price with the setting off");
        Set(Mod, "PersonBroken", "NeverAgain");
        foreach (var gone in new[] { false, true })
        {
            if (gone) DataEmails.Delete(Mail(P(id).Nick + Had));
            foreach (var wait in OpenPage(P(id))) yield return wait;
            Check(Active<TMP_Text>().Any(t => t.text.Contains("<u>Agree a price</u>")), "the player's page has no way to agree a price");
            ((Action)(Ask(Store, "PriceLetter", id) ?? throw new TestFailed("no letter for a price")))();
            yield return Wait.Until(() => Answer("Agree a price") != null, "the letter with the price", 10f);
            Same(1, PlusPlaceTests.Mails(P(id).Nick + Had), "letters about it");
        }

        // Hidden and with nothing left to refuse, the game's own text is all there is.
        Check(!Mail(P(id).Nick + Had).BodyBeforeContent.Contains("sign"), "the game's save has what somebody thinks");
        Ask(Store, "Hide", id, true);
        Set(Mod, "PersonBroken", "Off");
        EmailCards.Refresh();
        yield return Wait.Pause(.5f);
        Check(!OnCard("sign with you"), "the letter still says no with the setting off");
    }

    // The speech bubbles

    private const float BubbleWidth = 496f;

    private static TalkWindow GameTalk => MainWindows._instance._talk.TryCast<TalkWindow>() ?? throw new TestFailed("there is no Talk page");

    /// <summary>Which of the game's own layouts are on in the row its Talk page copies from.</summary>
    private static string GameRow() => string.Join(" ", GameTalk._content._chatRowPrefab.GetComponentsInChildren<LayoutGroup>(true).Select(g => $"{g.name}:{g.enabled}:{g.transform.parent?.name}"));

    private static NativePart Say(NativeWindow window, DataUser person, string text, bool ours, float height, MenuStyle style)
    {
        var part = NativeUi.Say(window.Content, person, text, ours, BubbleWidth, height).Place(20f, 20f);
        Same(style == MenuStyle.EM26, part.IsNative, "whether the bubble is the game's");
        return part;
    }

    private static IEnumerable<Wait> BubbleSizes(MenuStyle style)
    {
        foreach (var wait in Fresh(null)) yield return wait;
        Set(Mod, "Look:Style", style);
        var person = DataStaffs.GetMyStaffByRole(StaffRole.CEO) ?? throw new TestFailed("no CEO");
        const string brief = "I'd do it.", two = "I'd like to keep the role. If it changes, then in two weeks and for one month's wage.";
        var before = GameRow();
        var window = NativeUi.Window("Bubbles", 700f, 400f);
        try
        {
            foreach (var ours in new[] { false, true })
            {
                var (wide, high) = (new List<float>(), new List<float>());
                foreach (var (text, height) in new[] { (brief, 80f), (two, 126f), ($"{two} {two}", 126f) })
                {
                    var part = Say(window, person, text, ours, height, style);
                    yield return Wait.Pause(.3f); // A layout of the game's would move things back by now.
                    var (bubble, size) = Fits(part, height, ours, $"{text.Length} letters, {(ours ? "ours" : "theirs")}");
                    wide.Add(bubble.width);
                    high.Add(bubble.height);
                    if (text.Length > 200) Check(size < 19f, $"the letters of a very long text didn't get smaller: {size}");
                    part.Remove();
                }
                Check(wide[0] < 200f && wide[1] > wide[0] + 150f && Mathf.Abs(wide[2] - wide[1]) < 2f, $"other widths than the texts need: {string.Join(", ", wide)}");
                Check(high[1] > high[0] + 10f && high[2] > high[1], $"the height doesn't follow the text: {string.Join(", ", high)}");
            }
            Same(before, GameRow(), "the layouts of the game's own row");
        }
        finally { window.Close(); }
    }

    /// <summary>Every bubble of the talk about the IGL, in each language Quality has a file for.</summary>
    private static IEnumerable<Wait> BubbleLanguages(MenuStyle style)
    {
        foreach (var wait in Fresh(null)) yield return wait;
        Set(Mod, "Look:Style", style);
        var person = DataStaffs.GetMyStaffByRole(StaffRole.CEO) ?? throw new TestFailed("no CEO");
        var folder = Path.Combine(Path.GetDirectoryName(IL2CPPChainloader.Instance.Plugins[Mod].Location)!, "translations");
        var languages = Directory.GetFiles(folder, "*.po").Select(f => Path.GetFileNameWithoutExtension(f)).ToList();
        Check(languages.Count >= 10, $"only {languages.Count} translations in {folder}");
        var (before, words) = (Translations.Language, Translations.Of(Mod));
        var window = NativeUi.Window("Bubbles", 700f, 400f);
        try
        {
            yield return Wait.Pause(.3f);
            var wrong = new List<string>();
            // Nothing waits in here, so the game can't put its own language back in between.
            foreach (var language in languages)
            {
                Translations.Language = language;
                var nick = "Wwwwwwwwwwwwww";
                var texts = new (string Text, bool Ours, float Height)[]
                {
                    (words.Text($"I'd like {nick} to be IGL from now on."), true, 80f),
                    (words.Text("I'd like that."), false, 80f), (words.Text("I'd do it."), false, 80f), (words.Text("I'd do it for 90 days."), false, 80f),
                    (words.Text("That's fine. From tomorrow."), false, 126f),
                    (words.Text("I'd like to keep the role. If it changes, then in two weeks and for one month's wage."), false, 126f),
                    (words.Text("All right. Give me a week to hand it over."), false, 126f),
                };
                foreach (var (text, ours, height) in texts)
                {
                    var part = Say(window, person, text, ours, height, style);
                    try { Fits(part, height, ours, $"{language}: {text}"); }
                    catch (TestFailed e) { wrong.Add(e.Message); }
                    part.Remove();
                }
            }
            Check(wrong.Count == 0, string.Join(" | ", wrong));
        }
        finally
        {
            Translations.Language = before;
            window.Close();
        }
    }

    /// <summary>Measures what is on screen: the words in the bubble, the bubble beside the face, all of it in the size that was given.</summary>
    private static (Rect Bubble, float Letters) Fits(NativePart part, float height, bool ours, string what)
    {
        var row = part.Rect;
        RectTransform Part(string name) => row.Find(name)?.GetComponent<RectTransform>() ?? throw new TestFailed($"{what}: there is no {name}");
        Rect InRow(Transform of, Vector3 low, Vector3 high)
        {
            Vector3 from = row.InverseTransformPoint(of.TransformPoint(low)), to = row.InverseTransformPoint(of.TransformPoint(high));
            return Rect.MinMaxRect(from.x, from.y, to.x, to.y);
        }
        Rect Of(RectTransform rect) => InRow(rect, new Vector3(rect.rect.xMin, rect.rect.yMin, 0f), new Vector3(rect.rect.xMax, rect.rect.yMax, 0f));

        var (bubblePart, face) = (Part("Bubble"), Part("Face"));
        var words = bubblePart.GetComponentInChildren<TMP_Text>() ?? throw new TestFailed($"{what}: no words in the bubble");
        words.ForceMeshUpdate();
        var letters = words.textBounds;
        var (room, bubble, text) = (row.rect, Of(bubblePart), InRow(words.transform, letters.min, letters.max));
        // The picture of the game's bubble has 14 around the bubble itself.
        if (part.IsNative) bubble = Rect.MinMaxRect(bubble.xMin + 14f, bubble.yMin + 14f, bubble.xMax - 14f, bubble.yMax - 14f);
        // The circle, not the box around it.
        var circle = Of(face.GetComponentsInChildren<Mask>(true).FirstOrDefault()?.GetComponent<RectTransform>() ?? face);

        var (above, below) = (bubble.yMax - text.yMax, text.yMin - bubble.yMin);
        Check(above >= 0f && below >= 0f && Mathf.Abs(above - below) <= 2f, $"{what}: {above:0.0} above the words and {below:0.0} below");
        Check(text.xMin >= bubble.xMin && text.xMax <= bubble.xMax, $"{what}: the words leave the bubble at a side");
        var needed = words.GetPreferredValues(words.text, words.rectTransform.rect.width, 0f).y;
        Check(needed <= words.rectTransform.rect.height + 1f && words.fontSize >= 14f, $"{what}: cut off, {needed} high in {words.rectTransform.rect.height} at {words.fontSize}");
        Check(Mathf.Abs(circle.center.y - bubble.center.y) <= 2f, $"{what}: the face's centre is at {circle.center.y}, the bubble's at {bubble.center.y}");
        Check(ours ? bubble.xMax <= circle.xMin + .5f : circle.xMax <= bubble.xMin + .5f, $"{what}: the face and the bubble overlap or are on the wrong sides");
        Check(bubble.width >= 119.5f && bubble.height >= 53.5f && bubble.height <= height + .5f, $"{what}: a bubble of {bubble.width} by {bubble.height}");
        foreach (var box in new[] { bubble, circle })
            Check(box.xMin >= room.xMin - .5f && box.xMax <= room.xMin + BubbleWidth + .5f && box.yMin >= room.yMin - .5f && box.yMax <= room.yMax + .5f, $"{what}: outside the size given");
        return (bubble, words.fontSize);
    }

    // Pictures

    private static void Hierarchy(Transform at, int depth)
    {
        var rect = at.GetComponent<RectTransform>();
        var parts = at.GetComponents<Component>().Select(c => c.GetIl2CppType().Name + (c.TryCast<Behaviour>() is { } b && !b.enabled ? " (off)" : ""));
        TestCommands.Print($"{new string(' ', depth * 2)}{at.name}{(at.gameObject.activeSelf ? "" : " (hidden)")}: {rect?.rect.width:0}x{rect?.rect.height:0}, {string.Join(", ", parts)}");
        for (var i = 0; i < at.childCount; i++) Hierarchy(at.GetChild(i), depth + 1);
    }

    private static IEnumerable<Wait> Shoot()
    {
        using var settings = new Tests.Settings();
        var (language, game) = (Translations.Language, LocalizationSettings.SelectedLocale);
        Directory.CreateDirectory(Shots.Folder);
        foreach (var file in Directory.GetFiles(Shots.Folder, "*plus-talk-*.png")) File.Delete(file);
        var count = 0;
        IEnumerable<Wait> Shot(string name)
        {
            yield return Wait.Pause(.6f);
            foreach (var wait in Capture(Path.Combine(Shots.Folder, $"{++count:00}-plus-talk-{name}.png"))) yield return wait;
            TestCommands.Print($"{count:00}-plus-talk-{name}.png");
            Shots.PrintWhatDoesNotFit();
        }
        IEnumerable<Wait> Question(string id, string name) => Appoint(id).Concat(Shot(name));

        UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1; // The tests draw only one frame in six.
        try
        {
            foreach (var wait in Fresh(null)) yield return wait;
            var five = Start();
            foreach (var wait in Question(five[1], "question")) yield return wait;
            foreach (var wait in Click(Speak).Concat(Shot("talk"))) yield return wait;
            if (Window?.Content.Find("TalkRow") is { } row) Hierarchy(row, 0);
            Ask(Store, "Hide", five[0], true);
            foreach (var wait in Shot("talk-hidden")) yield return wait;
            Ask(Store, "Hide", five[0], false);
            foreach (var wait in Click(Leave)) yield return wait;
            foreach (var wait in Question(five[1], "question-known")) yield return wait;
            PersonRoleTests.CloseQuestions();
            Agree(five[1]);
            foreach (var wait in Question(five[1], "break")) yield return wait;
            foreach (var wait in Question(five[2], "break-somebody-else")) yield return wait;
            PersonRoleTests.CloseQuestions();
            Days(14);
            foreach (var wait in Open(P(five[0]).Nick + Ready).Concat(Shot("reminder"))) yield return wait;
            DataFinances.Club.OperationalBudget = Budget;
            foreach (var wait in Question(five[1], "agreed")) yield return wait;
            DataFinances.Club.OperationalBudget = 0;
            foreach (var wait in Question(five[1], "agreed-no-money")) yield return wait;
            PersonRoleTests.CloseQuestions();
            Days(29);
            foreach (var wait in List().Concat(Shot("list-ended"))) yield return wait;

            foreach (var wait in Fresh(null)) yield return wait;
            five = Start();
            Give(five[1]);
            Days(1);
            foreach (var wait in List().Concat(Shot("list"))) yield return wait;
            foreach (var wait in Click("Close")) yield return wait;
            foreach (var wait in Open(P(five[0]).Nick + Settle).Concat(Shot("letter"))) yield return wait;
            foreach (var wait in Question(five[0], "return")) yield return wait;
            PersonRoleTests.CloseQuestions();

            foreach (var wait in Fresh(null)) yield return wait;
            five = PersonTalkTests.Break();
            foreach (var wait in List().Concat(Shot("list-broken"))) yield return wait;
            foreach (var wait in Click("Close")) yield return wait;
            foreach (var wait in Open(P(five[0]).Nick + Had).Concat(Shot("letter-broken"))) yield return wait;
            foreach (var wait in OpenPage(P(five[0])).Concat(Shot("player-page"))) yield return wait;

            // "I'd do it for 90 days." and "That's fine. From tomorrow."
            foreach (var wait in Fresh(null)) yield return wait;
            five = Start(old: -1, next: -1);
            foreach (var wait in Appoint(five[1]).Concat(Click(Speak)).Concat(Shot("talk-short"))) yield return wait;
            PersonRoleTests.CloseQuestions();

            foreach (var code in new[] { "de", "ru", "ja" })
            {
                foreach (var wait in TranslationTests.Choose(code)) yield return wait;
                foreach (var wait in Fresh(null)) yield return wait;
                five = Start();
                Ask(Store, "Appoint", P(five[1]));
                yield return Wait.Pause(.3f);
                // A button is named as its caption reads.
                foreach (var wait in Click(Translations.Of(Mod).Text(Speak)).Concat(Shot($"talk-{code}"))) yield return wait;
                PersonRoleTests.CloseQuestions();
            }
        }
        finally
        {
            if (LocalizationSettings.SelectedLocale != game) LocalizationSettings.SelectedLocale = game;
            Translations.Language = language;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = Runner.TestName == null ? 1 : 6;
            PersonRoleTests.CloseQuestions();
        }
    }
}
