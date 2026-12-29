using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Unity.IL2CPP;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Letters of QP Personality that ask something: where they are shown, what they stop, and what an answer does to them.</summary>
internal static class LettersTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter", Added = "LettersTest";
    private const string NotNow = "Your answer: Not now.", Passed = "The deadline has passed.";

    internal static void Register()
    {
        Test("to answer until there is an answer", ToAnswer);
        Test("Not now stays after loading, until the date", Stays);
        Test("a bubble until it is read", Bubble);
        Test("a skip stops, Continue doesn't", Stops);
        Test("a released player's letter doesn't stop a skip", Released);
        Test("a letter read before opens when the skip stops", ReadBefore);
        Test("an offer from the letter lets the skip go on, until it is gone", Offered);
        Test("the bubble goes on the day a matter ends by itself", Ends);
        Test("the letter about the role follows the game's own pick on the same day", Refilled);
        Test("the letter about the IGL role asks like the others", AboutRole);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("letters: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(() => Prepared(run)), fresh: true);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static IEnumerable<Wait> Prepared(Func<IEnumerable<Wait>> run)
    {
        Set(Mod, "NewMailPage", true);
        Set(Mod, "OfferPage", false); // A letter's "New contract" opens the game's window.
        Set(Mod, "BadgeCounts", MailBadge.ToAnswer);
        PersonTests.Enable();
        PlusPlaceTests.Days(3); // Leave any matches from the saved day behind.
        return run();
    }

    /// <summary>A player asks to talk about the future here. That letter always has "Not now" and "Open the player page".</summary>
    private static DataEmail Write(int index)
    {
        var player = PlusTests.Players(8).Where(p => !p.IsIGL).ElementAt(index);
        Lean(player, 2, 0);
        var m = Ask(Store, "Queue", Ask(Store, "Here", Ask(Store, "get_Current"))!, player, Choice(Store + "+Cause", "Request"))
            ?? throw new TestFailed("the player already has something to settle");
        m.GetType().GetProperty("Wage")!.SetValue(m, player.ComputeWage(GlobalValues.TeamId, false)); // As Notices does before the letter.
        Ask(Store, "Begin", player, m);
        return Letter(player.Nick + PersonMailTests.Notice);
    }

    /// <summary>Answers every open letter with "Not now", for skips over a long time.</summary>
    internal static void AnswerAll()
    {
        if (!IL2CPPChainloader.Instance.Plugins.ContainsKey(Mod)) return;
        foreach (var data in ((IEnumerable)Ask(Store, "IglQuestions")!).Cast<object>().Select(q => Read<string>(q, "Data")).ToList()) Ask(Store, "LeaveIgl", data);
        var open = ((IEnumerable)Ask(Store, "Questions")!).Cast<object>().ToList();
        if (open.Count == 0) return;
        var club = GlobalValues.DataTeam;
        foreach (var player in club.GetAllPlayers().Snapshot().Concat(club.GetAcademyTeam()?.GetAllPlayers().Snapshot() ?? new()))
            if (Ask(Store, "Live", player.Id) is { } m && open.Contains(m)) Answer(player, (string)Ask(Store, "Key", m)!, "Leave");
    }

    private static DataEmail Letter(string start) => DataEmails.Emails.Snapshot().LastOrDefault(e => e.Subject?.StartsWith(start) == true) ?? throw new TestFailed($"no letter \"{start}\"");

    private static IEnumerable<Wait> Open(DataEmail letter)
    {
        Emails.Open(letter);
        yield return Wait.Until(() => MailWindow.OpenEmail?.Pointer == letter.Pointer && Card != null, "the letter with its card", 10f);
        yield return Wait.Pause(0.3f);
    }

    private static RectTransform? Card => Active<RectTransform>().FirstOrDefault(r => r.name == "QualityEmailCard");
    private static Button Answers(string name) => Card?.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name) ?? throw new TestFailed($"there is no answer \"{name}\"");
    private static bool Says(string text) => Card is { } card && Caption(card).Contains(text);

    private static int Badge()
    {
        var badge = new UnreadEmailIndicatorDefinition();
        return badge.ShouldShow() ? badge._count : 0;
    }

    /// <summary>The number the player sees beside Mail now, or 0 if there is none. Badge counts again, this doesn't.</summary>
    private static int OnScreen()
    {
        var seen = Resources.FindObjectsOfTypeAll<Indicator>()
            .Where(i => i.gameObject.scene.IsValid() && i._container != null && i._container.activeInHierarchy)
            .Select(i => i._definition?.TryCast<UnreadEmailIndicatorDefinition>()).Where(d => d != null).Select(d => d!._count).Distinct().ToList();
        Check(seen.Count < 2, $"different numbers beside Mail: {string.Join(", ", seen)}");
        return seen.Count == 0 ? 0 : seen[0];
    }

    private static IEnumerable<Wait> ToAnswer()
    {
        var before = Badge();
        var letter = Write(0);
        Same(before + 1, Badge(), "the number beside Mail with a letter to answer");
        Check(!letter.IsActive, "the game would save the letter as one that holds up the day");

        foreach (var wait in MailPageTests.OpenMail()) yield return wait;
        MailWindow.PickTab(1);
        yield return Wait.Pause(0.3f);
        bool Listed() => MailWindow.Shown!.Items.Any(i => i.Email.Pointer == letter.Pointer);
        Check(Listed(), "the letter isn't on the tab To answer");

        foreach (var wait in Open(letter)) yield return wait;
        Same(before + 1, Badge(), "the number beside Mail once the letter is read");
        Answers("Not now").onClick.Invoke();
        yield return Wait.Pause(0.3f);
        Same(before, Badge(), "the number beside Mail after Not now");
        MailWindow.PickTab(1);
        yield return Wait.Pause(0.3f);
        Check(!Listed(), "the letter is still on the tab To answer after Not now");

        Write(1);
        Same(before + 1, Badge(), "the number beside Mail with a second letter");
        Set(Mod, "QPPersonality", false);
        Same(before, Badge(), "the number beside Mail with QP Personality off");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Stays()
    {
        var letter = Write(0);
        var subject = letter.Subject;
        foreach (var wait in Open(letter)) yield return wait;
        Check(!Says(NotNow), "the card shows an answer before there is one");
        Check(Answers("Not now").interactable, "Not now can't be pressed");
        Answers("Not now").onClick.Invoke();
        yield return Wait.Pause(0.3f);
        IsAnswered("after the click");

        // A field from a newer version has to stay in the file.
        SaveNow();
        var record = Read();
        record[Added] = 1;
        var changed = record.ToJsonString();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(PersonTests.FileHere, changed))) yield return wait;
        letter = Letter(subject);
        foreach (var wait in Open(letter)) yield return wait;
        IsAnswered("after loading");
        SaveNow();
        Same(1, Read()[Added]?.GetValue<int>() ?? 0, "a field that this version doesn't know");

        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        PlusPlaceTests.Days(29);
        letter = Letter(subject);
        foreach (var wait in Open(letter)) yield return wait;
        Check(Says(NotNow) && Says(Passed), $"the letter doesn't say how it ended: {Caption(Card!)}");
        Same(0, Card!.GetComponentsInChildren<Button>().Length, "answers after the date");
        GamePages.Open("home");

        static void IsAnswered(string when)
        {
            Check(Says(NotNow), $"the card doesn't show the answer {when}");
            Check(!Answers("Not now").interactable, $"Not now can be pressed again {when}");
            Check(Answers("Open the player page").interactable, $"the other answers are gone {when}");
        }
    }

    private static DayTaskView? Ours() => Active<DayTaskView>().FirstOrDefault(v => v.name == EmailBubblePatch.Name);

    private static IEnumerable<Wait> Bubble()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Check(Ours() == null, "a bubble without a letter");

        var usable = Situation.ContinueIsUsable;
        var letter = Write(0);
        yield return Wait.Until(() => Ours() != null, "the bubble", 5f);
        Same(usable, Situation.ContinueIsUsable, "whether Continue can be pressed");

        Ours()!.OnPointerClick(new PointerEventData(EventSystem.current));
        yield return Wait.Until(() => MailWindow.OpenEmail?.Pointer == letter.Pointer, "the letter after a click on its bubble", 10f);
        yield return Wait.Until(() => Ours() == null, "the bubble to go once the letter is read", 5f);

        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Write(1);
        yield return Wait.Until(() => Ours() != null, "the bubble of the second letter", 5f);
        Set(Mod, "QPPersonality", false);
        yield return Wait.Until(() => Ours() == null, "the bubble to go with QP Personality off", 5f);
    }

    private static IEnumerable<Wait> Stops()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var letter = Write(0);
        foreach (var wait in StopsHere("a new letter")) yield return wait;
        Check(GamePages.Current != "inbox", "a new letter opened by itself");
        foreach (var wait in StopsHere("a letter from before")) yield return wait;
        yield return Wait.Until(() => MailWindow.OpenEmail?.Pointer == letter.Pointer && Card != null, "the letter that stops the skip", 10f);
        yield return Wait.Pause(0.3f);
        Answers("Not now").onClick.Invoke();
        foreach (var wait in GoesOn(true, "after Not now")) yield return wait;

        Write(1);
        foreach (var wait in GoesOn(false, "with Continue")) yield return wait;
        Set(Mod, "QPPersonality", false);
        foreach (var wait in GoesOn(true, "with QP Personality off")) yield return wait;
    }

    private static IEnumerable<Wait> Released()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var player = DataPlayers.Get(Write(0).Author.AuthorId);
        foreach (var wait in StopsHere("the letter before the release")) yield return wait;
        ContractEngine.Instance.FirePlayer(player);
        yield return Wait.Pause(0.3f);
        Check(!DataTeam.IsOwnedByUser(player.TeamId), "the game didn't release the player");
        foreach (var wait in GoesOn(true, "after the release")) yield return wait;
    }

    private static IEnumerable<Wait> ReadBefore()
    {
        var letter = Write(0);
        foreach (var wait in Open(letter)) yield return wait;
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        foreach (var wait in StopsHere("a new letter that was read")) yield return wait;
        yield return OpensItself(letter);
    }

    private static Wait OpensItself(DataEmail letter) =>
        Wait.Until(() => GamePages.Current == "inbox" && MailWindow.OpenEmail?.Pointer == letter.Pointer && Card != null, "the letter that stops the skip", 10f);

    private static IEnumerable<Wait> Offered()
    {
        Situation.Clear();
        var before = Badge();
        var letter = Write(0);
        var player = DataPlayers.Get(letter.Author.AuthorId);
        SkipIf(Ask("ContractWindow", "WhyNot", player, true) is string, "this player can't get an offer now");
        foreach (var wait in Open(letter)) yield return wait;
        Same(before + 1, Badge(), "the number beside Mail before the offer");
        Answers("New contract").onClick.Invoke();
        yield return Wait.Pause(0.5f);
        var popup = PlusOfferTests.Popup;
        Check(popup.gameObject.activeInHierarchy, "New contract didn't open the contract window");
        popup._wageTxt.text = $"{player.ComputeWage(GlobalValues.TeamId, false) * 3 / 4}"; // Too little to settle it.
        popup._durationTxt.text = $"{Math.Max(24, NegotiationEngine.GetMinAcceptableContractMonths(player))}";
        yield return Wait.Pause(0.3f);
        popup.CreateOffer();
        var sent = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        Same(before, Badge(), "the number beside Mail while the offer runs");

        // Not GoesOn: it would clear the offer.
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a match in the first week");
        var day = Today;
        foreach (var wait in QualityTests.AdvanceWithoutPause(true)) yield return wait;
        Check(Today > day, "no day passed while the offer runs");

        if (sent._isActiveNegolations) ContractEngine.Instance.DeactivatedOffer(sent); // The answer can take longer than the skip.
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        foreach (var wait in StopsHere("the letter once the offer is gone")) yield return wait;
        yield return OpensItself(letter);
    }

    private static IEnumerable<Wait> Ends()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var before = Badge();
        var igl = LoseRole();
        yield return Wait.Until(() => Ours() != null, "the bubble of the letter about the role", 5f);
        Same(before + 1, Badge(), "the number beside Mail with the letter about the role");
        yield return Wait.Until(() => OnScreen() == before + 1, "the number on the screen with the letter about the role", 5f);

        // Somebody who would mind, and write, if this counted as another change.
        var other = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p => p.IsIGL);
        other.WantsTransfer = false;
        other.Attributes.SetValue(AttributeType.StressResistance, 0f, false, false);
        PersonTalkTests.Cheer(new[] { other.Id });
        Lean(other, 3, 1);
        var letters = PlusPlaceTests.Mails(other.Nick + PersonMailTests.Notice);
        GlobalValues.DataTeam.SetIGL(igl.Id);
        PlusPlaceTests.Days(1);
        yield return Wait.Until(() => Ours() == null, "the bubble to go on the day the role is back", 5f);
        Same(before, Badge(), "the number beside Mail on the day the role is back");
        yield return Wait.Until(() => OnScreen() == before, "the number on the screen to follow on the day the role is back", 5f);
        // The role back is free for everybody.
        Same(letters, PlusPlaceTests.Mails(other.Nick + PersonMailTests.Notice), "letters from the one who led for a day");
        Same("7", PersonTalkTests.Moods(new[] { other.Id }), "morale of the one who led for a day");
    }

    /// <summary>No day passes after the letter, and the game picks the IGL itself. Nothing but that can move the bubble and the number.</summary>
    private static IEnumerable<Wait> Refilled()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        var before = Badge();
        var team = GlobalValues.DataTeam;
        var igl = LoseRole();
        var other = team.GetMainSquadPlayers().Snapshot().First(p => p.IsIGL);
        yield return Shows(true, "with the letter about the role");

        team.SetIGL(igl.Id);
        EmailCards.Refresh(); // As the question on Squad does after a yes.
        yield return Shows(false, "with the role back");

        Best(other);
        team.RemovePlayerFromMainSquad(igl.Id);
        Check(other.IsIGL && !igl.IsIGL, "the game picked somebody else");
        yield return Shows(true, "after the game gave the role away again");

        team.AddPlayerToMainSquad(igl.Id);
        Check(other.IsIGL && !igl.IsIGL, "the game moved the role with nobody missing");
        Best(igl);
        team.RemovePlayerFromMainSquad(other.Id);
        Check(igl.IsIGL, "the game picked somebody else for the second time");
        yield return Shows(false, "after the game gave the role back");

        Wait Shows(bool letter, string when) =>
            Wait.Until(() => (Ours() != null) == letter && OnScreen() == before + (letter ? 1 : 0), $"the bubble and the number beside Mail to {(letter ? "show" : "go")} {when}", 5f);

        // The game picks by these three.
        void Best(DataPlayer player)
        {
            foreach (var p in team.GetMainSquadPlayers().Snapshot())
                foreach (var skill in new[] { AttributeType.Tactic, AttributeType.Leader, AttributeType.Teamwork }) p.Attributes.SetValue(skill, p.Id == player.Id ? 20 : 1, false, false);
        }
    }

    /// <summary>Somebody else is IGL without an agreement, and the day is over. Returns the one who lost the role and has written about it.</summary>
    private static DataPlayer LoseRole()
    {
        var team = GlobalValues.DataTeam;
        var igl = team.GetAllPlayers().Snapshot().First(p => p.IsIGL);
        var other = team.GetMainSquadPlayers().Snapshot().First(p => p.Id != igl.Id);
        igl.WantsTransfer = false;
        // Whoever resists the fall in morale, or is low already, writes no letter.
        igl.Attributes.SetValue(AttributeType.StressResistance, 0f, false, false);
        PersonTalkTests.Cheer(new[] { igl.Id });
        Lean(igl, 3, 1);
        Lean(other, 3, 0);
        team.SetIGL(other.Id);
        PlusPlaceTests.Days(1);
        Letter(igl.Nick + PersonMailTests.Notice);
        return igl;
    }

    private static IEnumerable<Wait> AboutRole()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Situation.Clear();
        var before = Badge();
        var letter = Letter(LoseRole().Nick + PersonMailTests.Notice);
        var subject = letter.Subject;
        // The list of who minded stops a skip once too, but not after it was open.
        yield return Wait.Until(() => PersonRoleTests.IglWindow != null, "the list of who minded", 5f);
        PersonRoleTests.CloseQuestions();
        yield return Wait.Pause(0.3f);

        foreach (var wait in StopsHere("a new letter about the role")) yield return wait;
        Check(GamePages.Current != "inbox", "a new letter about the role opened by itself");
        foreach (var wait in StopsHere("the letter about the role once more")) yield return wait;
        yield return OpensItself(letter);
        yield return Wait.Pause(0.3f);
        Same(before + 1, Badge(), "the number beside Mail with the letter about the role");
        Check(!Says(NotNow), "the card shows an answer before there is one");
        Answers("Not now").onClick.Invoke();
        yield return Wait.Pause(0.3f);
        Same(before, Badge(), "the number beside Mail after Not now");
        IsAnswered("after the click");

        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        foreach (var wait in Open(Letter(subject))) yield return wait;
        IsAnswered("after loading");
        foreach (var wait in GoesOn(true, "after Not now about the role")) yield return wait;

        static void IsAnswered(string when)
        {
            Check(Says(NotNow), $"the card doesn't show the answer {when}");
            Check(!Answers("Not now").interactable, $"Not now can be pressed again {when}");
            Check(Answers("The role back").interactable, $"the other answers are gone {when}");
        }
    }

    private static IEnumerable<Wait> StopsHere(string what)
    {
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a match in the first week");
        Situation.Clear();
        var day = Today;
        Press("LoopContinue");
        yield return Wait.Pause(1f);
        yield return Wait.Until(() => !CalendarController.Instance.IsDayInProgress, "the skip to stop", 60f);
        Same(day, Today, $"the day a skip stopped for {what}");
    }

    private static IEnumerable<Wait> GoesOn(bool skip, string when)
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a match in the first two weeks");
        Situation.Clear();
        var day = Today;
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip)) yield return wait;
        Check(Today > day, $"no day passed {when}");
    }
}
