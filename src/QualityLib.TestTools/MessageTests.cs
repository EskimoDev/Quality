using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class MessageTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("messages: close when the player moves on", Mod, MoveOn);
        Tests.Register("messages: the one after a skip", Mod, AfterSkip, fresh: true);
        Tests.Register("messages: while days pass", Mod, WhileDaysPass, fresh: true);
        Tests.Register("skip summary: goes when the next skip starts", Mod, SkipAgain, fresh: true);
        DayAdvance.After("eskimodev.qualitylib.testtools", () =>
        {
            if (_seen == null) return;
            _seen.Add(Texts());
            Messages.Show($"Day {_seen.Count}", 60f);
        });
    }

    /// <summary>What is on the screen at the end of each day, while the test below runs.</summary>
    private static List<string>? _seen;

    private static string Texts() => string.Join(", ", Enumerable.Range(0, Overlay.Root.childCount).Select(i => Overlay.Root.GetChild(i))
        .Where(c => c.name == "Message").Select(c => c.GetComponentInChildren<TMPro.TMP_Text>().text));

    /// <summary>Skips again right after a skip, with the summary still there, first as a message and then as a window.</summary>
    private static IEnumerable<Wait> SkipAgain()
    {
        QualityTests.AnswerEverything();
        Set(Mod, "Speed:PauseBetweenDays", 500);
        foreach (var kind in new[] { "Message", "Window" })
        {
            Set(Mod, "Summary", kind);
            Situation.Clear();
            foreach (var wait in BuiltInCommands.Advance(skip: true)) yield return wait;
            yield return Wait.Until(() => Messages.Count == (kind == "Message" ? 1 : 0) && ModMenu.IsOpen == (kind == "Window"), $"the summary as a {kind.ToLowerInvariant()}", 3f);

            Situation.Clear();
            BuiltInCommands.Press("LoopContinue");
            yield return Wait.Until(() => CalendarController.Instance.IsDayInProgress, "the next day to begin", 5f);
            yield return Wait.Pause(0.3f);
            Check(CalendarController.Instance.IsDayInProgress, "the day was over too soon to tell");
            Check(Messages.Count == 0 && !ModMenu.IsOpen, $"the summary is still there as a {kind.ToLowerInvariant()} while the next days pass");
            yield return Wait.Until(() => !CalendarController.Instance.IsDayInProgress, "the days to finish", 60f);
            yield return Wait.Pause(0.5f);
            ModMenu.Close();
        }
    }

    private static IEnumerable<Wait> WhileDaysPass()
    {
        QualityTests.AnswerEverything();
        Set(Mod, "Summary", "Off");
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
        Messages.Show("About Home", 60f);
        Messages.Show("Stays", 60f, null, null, stay: true);
        yield return Wait.Pause(1f);
        Same("About Home, Stays", Texts(), "the messages before the skip");
        _seen = new();
        try
        {
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: true)) yield return wait;
            Check(_seen.Count > 2, $"only {_seen.Count} days passed, so this proves nothing");
            Same(string.Join(" | ", _seen.Select(_ => "Stays")), string.Join(" | ", _seen), "the messages at the end of each day");
            Same($"Stays, Day {_seen.Count}", Texts(), "the messages after the skip");
            // Nothing of this test stays on screen for the next one.
            for (var i = 0; i < 5 && Messages.Count > 0; i++)
            {
                Overlay.Root.Find("Message").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                yield return Wait.Pause(0.2f);
            }
        }
        finally { _seen = null; }
    }

    private static IEnumerable<Wait> MoveOn()
    {
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f, "squad");
        var home = MainWindows._instance._currentWindowName;
        for (var i = 0; i < 5; i++) Messages.Show($"About Home {i}", 30f);
        Messages.Show("Stays", 30f, null, null, stay: true);
        yield return Wait.Pause(1f);
        Same(4, Messages.Count, "messages while nothing changes");
        Check(GamePages.Open("squad"), "couldn't open Squad");
        yield return Wait.Pause(0.3f);
        Check(MainWindows._instance._currentWindowName != home, "the page didn't change");
        // The fifth one and the one that stays were waiting their turn. Only the second of those still matters.
        Same(1, Messages.Count, "messages after going to another page");
        Same("Stays", Overlay.Root.Find("Message").GetComponentInChildren<TMPro.TMP_Text>().text, "the message that is left");

        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
        Same(1, Messages.Count, "messages that stay, after another page");
        Overlay.Root.Find("Message").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        yield return Wait.Until(() => Messages.Count == 0, "the clicked message to go away", 3f);
    }

    private static IEnumerable<Wait> AfterSkip()
    {
        Set(Mod, "Summary", "Message");
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: true)) yield return wait;
        yield return Wait.Until(() => Messages.Count == 1, "the message after a skip", 3f);
        yield return Wait.Pause(1.5f);
        Same(1, Messages.Count, "messages once the skip has settled");
        Situation.Clear();
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        Same(0, Messages.Count, "messages after pressing Continue");
    }
}
