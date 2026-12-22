using System.Collections.Generic;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class MessageTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("messages: close when the player moves on", Mod, MoveOn);
        Tests.Register("messages: the one after a skip", Mod, AfterSkip, fresh: true);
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
