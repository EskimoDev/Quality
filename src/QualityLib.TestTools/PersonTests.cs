using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using TMPro;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class PersonTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";
    private static string Folder => BackupStorage.GetSlotPath(SlotController.CurrentSlot);
    internal static string FileHere => Path.Combine(Folder, "Mods", Mod + ".person.json");
    private static readonly string[] Names = { "Roots", "Aim", "Word", "Voice" };

    internal static void Register()
    {
        Test("draws alone over invented ids", Draws);
        Test("four examples, cutoffs and shares", Scores);
        Test("switches, training, a new player and retirement", Players);
        Test("neutral, hidden, known and the game's own save", Kept);
        Test("damaged and newer files rest", Formats);
        Test("an earlier save of the same career", Earlier);
        Test("settings, Cancel and Reset page", SettingsPage);
        Test("Attributes, another player, Hide and neutral", AttributesPage);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            // Open after the settings have been reset. Otherwise the last test's switch can start the file on load.
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    internal static void Enable()
    {
        PlusAnswer.Yes();
        Set(Mod, "PersonPairs", false); // Two of the test club can be a starting pair, with a row and bids of their own. BondTests switches it on.
        Set(Mod, "PersonAcademyChances", false); // A letter of its own would hold up the others for a week. AcademyChanceTests switches it on.
        Set(Mod, "PersonRivals", false); // The same, and two who lose together could become rivals. RivalTests switches it on.
        Set(Mod, "QualityPlus", true);
        Set(Mod, "QPPersonality", true);
    }

    private static object Trait(string name) => Choice("PersonTrait", name);
    private static int Answer(string id, object trait) => (int)Ask(Store, "Trait", id, trait)!;
    internal static JsonElement People()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(FileHere));
        return json.RootElement.GetProperty("People").Clone();
    }

    private delegate void Draw(int seed, string id, Span<double> draws);

    private static IEnumerable<Wait> Draws()
    {
        var draw = Trait("Aim").GetType().Assembly.GetType("Quality.PersonCharacter")!.GetMethod("Draws",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.CreateDelegate<Draw>();
        const int count = 20000;
        var rows = new double[count][];
        for (var i = 0; i < count; i++) draw(12345, $"made-up-{i}", rows[i] = new double[4]);
        for (var i = 0; i < 4; i++)
        {
            Check(Math.Abs(rows.Average(row => row[i])) < .03, Names[i] + " mean");
            foreach (var side in new[] { -1, 1 })
                Check(Math.Abs(rows.Count(row => side * row[i] > .55) / (double)count - .29) < .02, $"{Names[i]} side {side}");
        }
        return Array.Empty<Wait>();
    }

    private static IEnumerable<Wait> Scores()
    {
        void Example(AttributeType type, double value, double usual, double spread, double draw, double expected, int direction)
        {
            var (score, lean) = ((double, int))Ask(Store, "Score", type, value, usual, spread, draw)!;
            Same(expected, Math.Round(score, 2), $"score for {type}");
            Same(direction, lean, $"lean for {type}");
        }
        Example(AttributeType.Conflict, 9.5, 14, 2.7, -.2, -1.45, -1);
        Example(AttributeType.Leader, 15, 5.8, 4.2, .3, 1.93, 1);
        Example(AttributeType.Loyalty, 8, 8.9, 1.6, -.5, -.75, -1);
        Example(AttributeType.StressResistance, 20, 12, 2, .9, .9, 1);
        Example(AttributeType.Leader, 0, 9, 2, -.55, -.55, -1);
        Example(AttributeType.Conflict, 19, 6, 1, .55, .55, 1);
        Example(AttributeType.Loyalty, 9, 10, 1, 2.5, .7, 0);
        Example(AttributeType.Loyalty, 11, 10, 1, -2.5, -.7, 0);

        Enable();
        var players = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .Where(p => !p.Retired).Select(p => p.Id).ToList();
        Check(players.Count > 1000, "too few players to check the shares");
        foreach (var name in Names)
        {
            var trait = Trait(name);
            var ask = trait.GetType().Assembly.GetType("Quality.PersonCharacter")!.GetMethod("Trait",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
            var counts = new int[3];
            foreach (var id in players) counts[1 + (int)ask.Invoke(null, new[] { id, trait })!]++;
            TestCommands.Print($"{name}: {string.Join("/", counts)}");
            for (var i = 0; i < 3; i++)
                Check(Math.Abs((double)counts[i] / players.Count - (i == 1 ? .4 : .3)) < .08, $"{name} shares {string.Join("/", counts)}");
        }
        SaveNow();
        var all = People();
        Check(players.All(id => all.TryGetProperty(id, out _)), "some players never got a character");
        TestCommands.Print($"{new FileInfo(FileHere).Length / (double)all.EnumerateObject().Count():F1} bytes per player");
        yield break;
    }

    private static IEnumerable<Wait> Players()
    {
        var slot = SlotController.CurrentSlot;
        var id = PlusTests.Players(1).Single().Id;
        Set(Mod, "QualityPlus", true);
        DayAdvance.HasBegun();
        SaveNow();
        Check(!File.Exists(FileHere), "a file with QP Personality off");
        Enable();
        // Reload without saving the draws, as after a crash.
        var before = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Where(p => !p.Retired).Take(50).Select(p => p.Id).ToArray();
        var roots = Trait("Roots");
        var answers = before.Select(p => Answer(p, roots)).ToArray();
        foreach (var wait in Load(slot)) yield return wait;
        Check(answers.SequenceEqual(before.Select(p => Answer(p, roots))), "different answers on a second first day");
        SaveNow();
        var scores = People().GetProperty(id).GetRawText();
        DataPlayers.Get(id).Attributes.SetValue(AttributeType.Loyalty, 20, false, false);
        Set(Mod, "QPPersonality", false);
        var changed = before[Array.FindIndex(answers, n => n != 0)];
        Same(0, Answer(changed, roots), "a lean while off");
        Enable();
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        var fresh = PlayerGeneration.Instance.TriggerNewPlayerManual();
        DayAdvance.HasBegun();
        SaveNow();
        Same(scores, People().GetProperty(id).GetRawText(), "training to 20 or switching off and on changed a score");
        Check(People().TryGetProperty(fresh.Id, out _), "the new player was missed");
        Set(Mod, "PersonNewOnly", true);
        Same(0, Answer(changed, roots), "a player from before switching on");
        Ask(Store, "Hide", fresh.Id, true);
        Same(true, Ask(Store, "Hidden", fresh.Id), "new players were left out");
        var added = fresh.Id;
        foreach (var wait in Load(slot)) yield return wait;
        Set(Mod, "PersonNewOnly", false);
        Same(20f, DataPlayers.Get(id).Attributes.GetValue(AttributeType.Loyalty), "the trained value in the game");
        Check(answers.SequenceEqual(before.Select(p => Answer(p, roots))), "different answers after training and loading");
        RetirementRoll.ForceRetire(DataPlayers.Get(added));
        yield return Wait.Pause(.1f);
        SaveNow();
        Same(scores, People().GetProperty(id).GetRawText(), "scores after loading");
        Check(!People().TryGetProperty(added, out _), "retired free agent still kept");
    }

    private static IEnumerable<Wait> Kept()
    {
        SaveNow();
        var path = Path.Combine(Folder, "SlotData.mpack");
        var native = File.ReadAllBytes(path);
        Enable();
        var trait = Trait("Aim");
        var id = Experiments.Players().First(p => Answer(p.Id, trait) != 0).Id;
        var lean = Answer(id, trait);
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        Check(Ask(Store, "Known", id, trait) == null, "asking revealed the answer");
        Ask(Store, "Learn", id, trait);
        Ask(Store, "Hide", id, true);
        Same(lean, Answer(id, trait), "hiding changed the answer");
        Ask(Store, "SetNeutral", id, true);
        void Verify()
        {
            Same(0, Answer(id, trait), "a neutral player still leans");
            Same(true, Ask(Store, "Hidden", id), "hidden player");
            Same(today, Ask(Store, "Known", id, trait), "when the trait was learned");
        }
        Verify();
        SaveNow();
        Check(native.SequenceEqual(File.ReadAllBytes(path)), "characters changed the game's own save");
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Verify();
        Ask(Store, "SetNeutral", id, false);
        Same(lean, Answer(id, trait), "undo neutral");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        Ask(Store, "Learn", id, trait);
        Same(today, Ask(Store, "Known", id, trait), "learning again changed the first day");
        Set(Mod, "QualityPlus", false);
        Same(0, Answer(id, trait), "Quality Plus off");
    }

    private static IEnumerable<Wait> SettingsPage()
    {
        Set(Mod, "QualityPlus", true);
        var page = ModMenu.Pages.Single(p => p.ModId == PlusTests.Plus).SubPages.Single(p => p.Title == "QP Personality");
        ModMenu.Open(page);
        var switches = page.Rows.OfType<ToggleRow>().ToArray();
        var who = page.Rows.OfType<ChoiceRow>().Single(r => r.Label == "Who has one");
        var broken = page.Rows.OfType<ChoiceRow>().Single(r => r.Label == "After a broken agreement");
        Check(switches.Select(s => s.Get()).SequenceEqual(new[] { false, true, true, true, true, true }) && who.Get() == 0 && broken.Get() == 0, "wrong defaults");
        switches[0].Set(true);
        ModesTests.Click("Close"); // The Cancel button.
        SaveNow();
        Check(!File.Exists(FileHere), "Cancel started a character file");
        switches[0].Set(true);
        ModesTests.Click("Switch on");
        var aim = Trait("Aim");
        var id = Experiments.Players().First(p => Answer(p.Id, aim) != 0).Id;
        who.Set(1);
        Same(0, Answer(id, aim), "Who has one didn't exclude existing players");
        who.Set(0);
        switches[1].Set(false);
        switches[2].Set(false);
        switches[3].Set(false);
        switches[4].Set(false);
        switches[5].Set(false);
        broken.Set(2);
        ModesTests.Click("Reset");
        Check(Answer(id, aim) != 0, "Reset switched off without asking");
        ModesTests.Click("Switch off");
        Same(0, Answer(id, aim), "Reset left characters on");
        Check(switches.Skip(1).All(s => s.Get()) && broken.Get() == 0, "Reset missed an option");
        ModMenu.Close();
        yield break;
    }

    private static IEnumerable<Wait> AttributesPage()
    {
        var own = PlusTests.Players(1).Single();
        var other = Experiments.Players().First(p => !p.Retired);
        var question = PopupCreator.Instance._popupYesNo;
        try
        {
            foreach (var wait in Open(own)) yield return wait;
            Check(Count("Open Personality") == 0, "characters visible by default");
            DataStandings.Ledger.Matches.Clear(); // A friend from the career's own results would add a row.
            Enable();
            yield return Wait.Until(() => Count("Type not known yet") == 1, "the unknown type", 5f);
            Same(1, Count("Open Personality"), "boxes");
            Same(0, Count(": not known yet"), "the box lists contract terms");
            Check(GamePartsTests.IsSeen(Window()._attributes.Cast<AttributeOverview>()._diagramController), "the game's history was hidden");
            foreach (var wait in Press("Hide")) yield return wait;
            yield return Wait.Until(() => Count("Hidden") == 1, "hidden entry", 5f);
            Check(Count("not known yet") == 0 && Count("Set to neutral") == 0 && !GamePages.IsCovered(), "Hide left the type or asked a question");
            foreach (var wait in Press("Show")) yield return wait;
            yield return Wait.Until(() => Count("Type not known yet") == 1, "Show", 5f);
            Same(0, Count("Set to neutral"), "the link of a cheat that is off");
            Set(Mod, "Cheats:Enabled", true);
            Set(Mod, "SetNeutral", true);
            yield return Wait.Until(() => Count("Set to neutral") == 1, "the link of the cheat", 5f);
            foreach (var wait in Press("Set to neutral")) yield return wait;
            yield return Wait.Until(() => question.gameObject.activeInHierarchy, "the game's question", 5f);
            Check(question._title.text.Contains(own.Nick), "the question names the wrong player");
            question.Close();
            yield return Wait.Pause(.3f);
            Same(1, Count("Type not known yet"), "Cancel changed the page");
            foreach (var wait in Press("Set to neutral")) yield return wait;
            yield return Wait.Pause(.3f);
            GameParts.Refresh(); // A background read can redraw the panel behind the question.
            yield return Wait.Pause(.5f);
            question.ClickButtonYes();
            yield return Wait.Until(() => Count("Undo neutral") == 1, "neutral after Yes", 5f);
            Window()._contractButton.GetComponentInChildren<Button>(true).onClick.Invoke();
            yield return Wait.Pause(.3f);
            Check(!Window()._attributes.gameObject.activeInHierarchy, "Attributes still visible on Contract");
            Attributes();
            yield return Wait.Pause(.5f);
            Same(1, Count("Open Personality"), "boxes after reopening the tab");
            foreach (var wait in Press("Undo neutral")) yield return wait;
            yield return Wait.Until(() => Count("Type not known yet") == 1, "ordinary rows after undo", 5f);
            foreach (var wait in Press("Hide")) yield return wait;
            yield return Wait.Until(() => Count("Hidden") == 1, "Hide again", 5f);

            Ask(Store, "Learn", other.Id, Trait("Roots"));
            foreach (var wait in PersonWordsTests.Page(other)) yield return wait;
            Same(1, Tab("Known since"), "known contract length");
            Same(3, Tab(": not known yet"), "looking taught the manager something");
            Set(Mod, "PersonTexts", false);
            yield return Wait.Until(() => Tab("Contract wishes") == 0, "texts hidden for everyone", 5f);
            Set(Mod, "PersonTexts", true);
            yield return Wait.Until(() => Tab("Known since") == 1, "texts back", 5f);
            foreach (var wait in Open(own)) yield return wait;
            Same(1, Count("Hidden"), "first player's page after coming back");
            Set(Mod, "QPPersonality", false);
            yield return Wait.Until(() => Count("Open Personality") == 0, "off on the open tab", 5f);
            Check(GamePartsTests.IsSeen(Window()._attributes.Cast<AttributeOverview>()._diagramController), "the game's own chart didn't stay");
        }
        finally { if (question != null) question.gameObject.SetActive(false); }

        static global::Player Window() => PlayerStatisticsTabTests.Window;
        static void Attributes() => Window()._attributesButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        static TMP_Text[] Words() => Window()._attributes.GetComponentsInChildren<TMP_Text>().ToArray();
        static int Count(string text) => Words().Count(w => w.text.Contains(text) && GamePartsTests.IsSeen(w));
        static int Tab(string text) => PersonWordsTests.Words().Count(w => w.text.Contains(text) && GamePartsTests.IsSeen(w));
        static IEnumerable<Wait> Press(string text)
        {
            // New words can only be clicked once a frame with them has been rendered. Updating the canvas alone isn't enough.
            yield return Wait.Pause(.3f);
            var link = Words().Single(w => w.text == $"<u>{text}</u>");
            Check(link.depth >= 0 && link.raycastTarget, $"no rendered click target for {text}");
            NativeTests.Press(link.rectTransform);
        }

        static IEnumerable<Wait> Open(DataPlayer player)
        {
            GamePages.OpenPlayer(player);
            yield return Wait.Until(() => MainWindows._instance._currentWindow == MainWindows._instance._player
                && Window()._player?.Id == player.Id, "player page", 10f);
            Attributes();
            yield return Wait.Pause(1f);
        }
    }

    /// <summary>
    /// Back to a backup, which brings its own characters. Then the same with a file that is newer than the save, as after copying files by hand: it rests
    /// without an error and is left alone, and counts again once the career has reached its day.
    /// </summary>
    private static IEnumerable<Wait> Earlier()
    {
        const string backup = "quality-person-test";
        var slot = SlotController.CurrentSlot;
        Enable();
        SaveNow();
        BackupStorage.Create(backup, BackupType.Manual, slot, GlobalValues.CurrentDate, "Quality test");
        var early = People().GetRawText();
        PlusPlaceTests.Days(5);
        SaveNow();
        var (late, text) = (new DateTime(GlobalValues.CurrentDate.Ticks), File.ReadAllText(FileHere));

        foreach (var wait in Load(slot, () => Check(BackupStorage.Restore(backup, slot), "the game couldn't restore its backup"))) yield return wait;
        Same("", (string)Ask(Store, "get_Status")!, "the note on the page in the earlier save");
        Same(early, People().GetRawText(), "the characters in the earlier save");
        PlusPlaceTests.Days(1);
        SaveNow();
        Same("", (string)Ask(Store, "get_Status")!, "the note on the page a day later");

        foreach (var wait in Load(slot, () => { Check(BackupStorage.Restore(backup, slot), "the game couldn't restore its backup again"); File.WriteAllText(FileHere, text); })) yield return wait;
        Check(((string)Ask(Store, "get_Status")!).Contains("dates of this save"), "no note about a file that is newer than the save");
        SaveNow();
        Check(text == File.ReadAllText(FileHere), "a file that is newer than the save was replaced");
        GlobalValues.CurrentDate = new(late.Ticks);
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        Same("", (string)Ask(Store, "get_Status")!, "the note on the page once the career has reached the day of the file");
    }

    private static IEnumerable<Wait> Formats()
    {
        var slot = SlotController.CurrentSlot;
        Enable();
        SaveNow();
        var damaged = File.ReadAllText(FileHere);
        var row = People().EnumerateObject().First().Value.GetRawText();
        damaged = damaged.Replace(row, "[1,2]");
        const string newer = "{\"Format\":42,\"People\":false}";
        foreach (var text in new[] { newer, damaged, "{" })
        {
            foreach (var wait in Load(slot, () => File.WriteAllText(FileHere, text))) yield return wait;
            Set(Mod, "QPPersonality", false);
            Enable();
            Check(((string)Ask(Store, "get_Status")!).Contains("resting"), "no warning on the page");
            Same(text == newer ? 0 : 1, Errors.Take().Count, "reading a character file");
            SaveNow();
            Check(text == File.ReadAllText(FileHere), "a newer or damaged file was replaced");
        }
    }
}
