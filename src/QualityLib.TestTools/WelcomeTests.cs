using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The message for new players: when it comes, and what its buttons do.</summary>
internal static class WelcomeTests
{
    private const string Mod = "eskimodev.quality", Answered = "WelcomeAnswered";
    internal const string PlusSeen = "QualityPlusSeen";
    private const string Quick = "Answer the simplest prompts for me", Choose = "Pick each answer myself", Keep = "Leave it as it is";
    private const float Longer = 1.6f; // Than the message ever takes on a free page.

    internal static void Register()
    {
        Tests.BuiltIn("welcome: until a button is pressed, for a new settings file", Mod, Once);
        Tests.BuiltIn("welcome: never for an old settings file", Mod, NeverForOld);
        Tests.BuiltIn("welcome: each button does what it says", Mod, Buttons);
        Tests.BuiltIn("welcome: not in the tutorial", Mod, Tutorial);
        Tests.BuiltIn("welcome: waits until the page is free", Mod, WaitsForPage);
    }

    /// <summary>Commands and tests run without the message, also in a copy of the game whose settings file is new.</summary>
    internal static void Skip()
    {
        if (!OtherMods.IsLoaded(Mod)) return;
        foreach (var seen in ConfigOf(Mod).Where(s => s.Key.Key is Answered or PlusSeen).Select(s => s.Value).ToList()) seen.BoxedValue = true;
    }

    private static bool IsShown => MenuWindow.Current?.Page.Title == "Welcome to Quality";

    private static Dictionary<string, string> Settings() =>
        ConfigOf(Mod).Where(s => s.Key.Key is not (Answered or PlusSeen)).ToDictionary(s => $"{s.Key.Section}: {s.Key.Key}", s => s.Value.GetSerializedValue());

    private static string Changed(Dictionary<string, string> before) =>
        string.Join(", ", Settings().Where(s => before[s.Key] != s.Value).Select(s => $"{s.Key} = {s.Value}").OrderBy(s => s, StringComparer.Ordinal));

    /// <summary>What Quality itself makes of a settings file when the game starts.</summary>
    private static bool AnsweredIn(string path)
    {
        var bind = ((BasePlugin)IL2CPPChainloader.Instance.Plugins[Mod].Instance).GetType().Assembly.GetType("Quality.Welcome")?.GetMethod("BindAnswered", BindingFlags.Static | BindingFlags.NonPublic);
        Check(bind != null, "Quality.Welcome.BindAnswered is gone");
        return ((ConfigEntry<bool>)bind!.Invoke(null, new object[] { new ConfigFile(path, false) })!).Value;
    }

    private static IEnumerable<Wait> OpenCareer(bool seen)
    {
        Set(Mod, Answered, seen);
        foreach (var wait in Fresh(null)) yield return wait;
        if (seen) yield return Wait.Pause(Longer);
        else yield return Wait.Until(() => IsShown, "the message for new players", 10f);
    }

    private static IEnumerable<Wait> Once()
    {
        var path = Path.Combine(SeparateSaves.Folder, "welcome-new.cfg");
        try
        {
            File.Delete(path);
            Check(!AnsweredIn(path), "a new settings file counts as seen");
            Check(File.Exists(path), "the settings file wasn't written, so this proves nothing about the next start");
            Set(Mod, Answered, AnsweredIn(path)); // Closed before the message was seen, and started again.
        }
        finally { File.Delete(path); }

        foreach (var wait in MainMenu()) yield return wait;
        yield return Wait.Pause(Longer);
        Check(!ModMenu.IsOpen, "the message is in the main menu");
        var before = Settings();
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Wait.Until(() => IsShown, "the message for new players", 10f);
        Same("home", GamePages.Current, "the page behind the message");

        Hotkeys.Run(key => key == KeyCode.Escape, _ => false);
        Check(!ModMenu.IsOpen, "Escape didn't close the message");
        Same("", Changed(before), "settings changed by closing the message");
        yield return Wait.Pause(Longer);
        Check(!ModMenu.IsOpen, "the message came back on the same page");
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Wait.Until(() => IsShown, "the message again with the next career, as nothing was answered", 10f);
        Press(Keep);
        Same("", Changed(before), "settings changed by " + Keep);

        // "Reset page" must not bring it back either.
        ModMenu.Open(ModMenu.Page(Mod, "Quality").SubPage("Skip day"));
        Press("Reset");
        ModMenu.Close();
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Wait.Pause(Longer);
        Check(!ModMenu.IsOpen, "the message came again after loading the career again");
    }

    private static IEnumerable<Wait> NeverForOld()
    {
        var path = Path.Combine(SeparateSaves.Folder, "welcome-old.cfg");
        bool seen;
        try
        {
            File.WriteAllText(path, "[Skip day]\n\nHealthNotices = AskMe\n");
            seen = AnsweredIn(path);
        }
        finally { File.Delete(path); }
        foreach (var wait in OpenCareer(seen)) yield return wait;
        Check(seen && !ModMenu.IsOpen, "a player who updates gets the message");
    }

    private static IEnumerable<Wait> Buttons()
    {
        var before = Settings();
        foreach (var wait in OpenCareer(seen: false)) yield return wait;
        Press(Keep);
        Check(!ModMenu.IsOpen, "the message stayed open");
        Same("", Changed(before), $"settings changed by {Keep}");
        Situation.Clear();
        Sick();
        Check(Situation.DayIsHeld(), "an illness was answered although nothing was chosen");

        foreach (var wait in OpenCareer(seen: false)) yield return wait;
        Press(Choose);
        Check(MenuWindow.Current?.Page is { IsWindow: false, ModId: Mod }, "Quality's options didn't open");
        Same("", Changed(before), $"settings changed by {Choose}");
        ModMenu.Close();

        foreach (var wait in OpenCareer(seen: false)) yield return wait;
        Press(Quick);
        Check(!ModMenu.IsOpen, "the message stayed open");
        Same("Skip day: HealthNotices = Acknowledge, Skip day: IncomeEmails = Confirm, Skip day: SponsorGoalRewards = Confirm", Changed(before), $"settings changed by {Quick}");

        Set(Mod, "UnallocatedFunds", "Transfers"); // The income itself arrives as unallocated money.
        Situation.Clear();
        Sick();
        Check(!Situation.DayIsHeld() && Situation.OpenChats == 0, "an illness still holds the day up");
        Check(Trigger.MediaRevenue(), "no media revenue could be sent");
        Check(!Situation.DayIsHeld() && Situation.WaitingEmails == 0, "an income email still holds the day up");
        Trigger.SponsorGoalsMet(); // There may be none in this career.
        Check(!Situation.DayIsHeld() && !SponsorsEventEngine.Instance.HasCompletedQuests(), "a sponsor goal still holds the day up");
        Chat(DialogSubject.technical_training_of_the_team, StaffRole.CEO);
        Check(Situation.DayIsHeld(), "a staff request was answered too");
        Situation.Clear();

        static void Sick() => TalkEventEngine.Instance.CreateDialogBySubject(DialogSubject.user_sick, Player(), "");
    }

    private static IEnumerable<Wait> Tutorial()
    {
        Set(Mod, Answered, false);
        foreach (var wait in MainMenu()) yield return wait;
        try
        {
            foreach (var wait in Fresh(null))
            {
                if (GameEvents.IsCareerOpen) GlobalValues.IsTutorial = true; // Loading sets it, so not before that.
                yield return wait;
            }
            Check(GlobalValues.IsTutorial, "the career doesn't count as the tutorial, so this proves nothing");
            yield return Wait.Pause(Longer);
            Check(!ModMenu.IsOpen, "the message is in the tutorial");
        }
        finally { GlobalValues.IsTutorial = false; }
    }

    private static IEnumerable<Wait> WaitsForPage()
    {
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        var ran = 0;
        try
        {
            NativeUi.Ask("Really?", "A question in front.", () => { });
            GamePages.WhenFree("home", () => ran++);
            yield return Wait.Pause(Longer);
            Same(0, ran, "runs behind a question");

            ModMenu.Open(ModMenu.Window("test", "In front").Note("A window in front."));
            PopupCreator.Instance._popupYesNo.gameObject.SetActive(false);
            yield return Wait.Pause(Longer);
            Same(0, ran, "runs behind a window");

            MainWindows._instance.SwitchWindows("squad");
            ModMenu.Close();
            yield return Wait.Pause(Longer);
            Same(0, ran, "runs on another page");

            GamePages.Open("home");
            yield return Wait.Until(() => ran > 0, "the page to be free", 5f);
            yield return Wait.Pause(Longer);
            Same(1, ran, "runs on a free page");

            var inDay = false;
            QualityTests.AnswerEverything();
            Situation.Clear();
            GamePages.WhenFree("home", () => inDay = CalendarController.Instance.IsDayInProgress || Skips.IsSkipping);
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: true)) yield return wait;
            Check(!inDay, "it ran while days were passing");
        }
        finally
        {
            GamePages.Forget();
            ModMenu.Close();
            PopupCreator.Instance._popupYesNo.gameObject.SetActive(false);
        }
    }
}
