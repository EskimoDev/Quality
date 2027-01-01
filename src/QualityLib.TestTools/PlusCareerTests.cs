using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Quality Plus asks once in each career. A signing bonus that is paid, or isn't, shows whether it acts.</summary>
internal static class PlusCareerTests
{
    private const string Use = "Use it here", Not = "Close"; // The last button says "Not here".
    private const int Bonus = 500;
    private const float Longer = 1.6f; // Than the question ever takes on a free page.

    private static string Mods => Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "Mods");
    internal static string AnswerFile => Path.Combine(Mods, Plus + ".career.json");
    private static bool IsAsked => MenuWindow.Current?.Page is { IsWindow: true, Title: "Quality Plus" } && Visible("Use Quality Plus in this career?") == 1;
    private static MenuPage Settings => ModMenu.Pages.Single(p => p.ModId == Plus).SubPages[0];

    internal static void Register()
    {
        TestCommands.Register("careerask", "careerask new|copy: show the Quality Plus question for a picture without changing the career.", Command);
        Test("pictures leave the answer alone", Pictures);
        Test("every line fits in the window", Fits);
        Test("without the Personality hooks", WithoutHooks);
        Test("no answer, nothing acts", NoAnswer);
        Test("yes, and it is saved", Yes);
        Test("no, and it is saved", No);
        Test("no day passes while it asks", HoldsDay);
        Test("a copy in another slot asks again", () => TwoCareers(true));
        Test("another world asks again", OtherWorld);
        Test("a backup from before the answer asks again", BeforeAnswer);
        Test("broken, strange and newer files", Files);
        Test("contracts and characters from before", FromBefore);
        Test("Not here returns a clause bid", () => HandBack(false));
        Test("Not here returns our renewal", () => HandBack(true));
        Test("Not here leaves damaged and newer terms alone", BadTerms);
        Test("the switch in the settings", InSettings);
        Test("a click in the settings is the yes", ClickIsYes);
        Test("the main switch off and on", MainSwitch);
        Test("two careers one after the other", () => TwoCareers(false));
        Test("a mode, Undo and a share code never answer", ModesNeverAnswer);
        Test("a payment plan waits for a yes", PlanWaits);
        Test("an IGL change costs nothing without a yes", IglWaits);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("career: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(() => Asked(run)), opens: true);

        static IEnumerable<Wait> Asked(Func<IEnumerable<Wait>> run)
        {
            PlusAnswer.IsLeftToTest = true;
            try { foreach (var wait in run()) yield return wait; }
            finally { PlusAnswer.IsLeftToTest = false; }
        }
    }

    private static void Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        Check(words.Length == 1 && words[0] is "new" or "copy", "use careerask new or careerask copy");
        ModMenu.Close();
        var copy = words[0] == "copy";
        // A made-up job and bid, so that the copy has every line the question can have.
        var job = copy ? WorldCupTests.Make("CupEdition", WorldCupTests.Saved(new { Event = 1, Year = 2027, First = WorldCupTests.MastersFirst, Coach = "United Arab Emirates", Job = 2 })) : null;
        var core = copy ? string.Join(", ", GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Select(p => p.Nick)) : null;
        Ask("QualityPlus", "ShowQuestion", true, true, copy, copy ? 3 : 0, copy ? 1 : 0, copy ? 900_000L : 0L, copy, job, core, (Action<bool>)(_ => { }));
    }

    // Steps

    private static void Switches(bool person = false)
    {
        Set(Mod, "QualityPlus", true);
        Set(Mod, "QPContracts", true);
        if (person) Set(Mod, "QPPersonality", true);
    }

    internal static Wait Question() => Wait.Until(() => IsAsked, "the question about this career", 10f);

    private static IEnumerable<Wait> NotAsked(string when)
    {
        yield return Wait.Pause(Longer);
        Check(!ModMenu.IsOpen, $"it asks {when}");
    }

    private static IEnumerable<Wait> OpenAndSay(string button, bool person = false)
    {
        Switches(person);
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Question();
        ModesTests.Click(button);
        Check(!ModMenu.IsOpen, $"{button} left the window open");
    }

    /// <summary>A contract with a signing bonus that isn't paid yet.</summary>
    private static void AddBonus()
    {
        var player = Players(1).Single();
        PlusTests.Add(player);
        var terms = Terms(player)!;
        var signing = terms.GetType().GetProperty("Signing") ?? throw new TestFailed("Terms.Signing is gone");
        signing.SetValue(terms, Activator.CreateInstance(signing.PropertyType, Bonus, 0d));
    }

    private static void Pays(int sum, string when)
    {
        var before = DataFinances.Get(BudgetType.OPERATIONAL);
        DayAdvance.HasBegun();
        Same(before - sum, DataFinances.Get(BudgetType.OPERATIONAL), $"the operating budget after a day {when}");
    }

    private static void Edit(string file, string name, JsonNode? value)
    {
        var json = JsonNode.Parse(File.ReadAllText(file))!;
        json[name] = value;
        File.WriteAllText(file, json.ToJsonString());
    }

    private static string[] PlusFiles() => Directory.Exists(Mods) ? Directory.GetFiles(Mods, Mod + ".p*").Select(Path.GetFileName).ToArray()! : Array.Empty<string>();

    // The tests

    private static IEnumerable<Wait> Pictures()
    {
        foreach (var wait in Fresh(null)) yield return wait;
        foreach (var copy in new[] { false, true })
        {
            foreach (var wait in TestCommands.Run(copy ? "careerask copy" : "careerask new")) yield return wait;
            yield return Question();
            Same(1, Visible("QP Contracts, QP Personality"), "the two parts");
            Same(copy ? 1 : 0, Visible("This save is a copy"), "the copy line");
            Same(copy ? 1 : 0, Visible("3 contracts with terms will rest"), "the contracts");
            Same(copy ? 1 : 0, Visible("$900,000 is still owed for payment plans"), "what is owed");
            Same(copy ? 1 : 0, Visible("QP Personality will rest"), "the characters");
            Same(copy ? 1 : 0, Visible("If you choose \"Not here\":"), "the line above what a no does");
            Same(copy ? 1 : 0, Visible("1 loan has an option to buy"), "the option to buy");
            Same(copy ? 1 : 0, Visible("at the Nations Masters if Quality Plus is still off here when the squads are chosen on 29 November 2027."), "the national job");
            Same(copy ? 1 : 0, Visible("You can't confirm your bid with a payment plan for "), "the bid for a core");
            ModesTests.Click(copy ? Not : Use);
            SaveNow();
            Same("", string.Join(", ", PlusFiles()), "files after closing the picture");
        }
    }

    /// <summary>All lines at once, with all five parts named. The made-up language makes every text a third longer.</summary>
    private static IEnumerable<Wait> Fits()
    {
        foreach (var wait in Fresh(null)) yield return wait;
        foreach (var part in new[] { "QPWorldCup", "QPMasters", "QPCups" }) Set(Mod, part, true);
        var (language, style) = (Translations.Language, Look.Style);
        try
        {
            foreach (var look in new[] { MenuStyle.EM26, MenuStyle.System })
                foreach (var words in new[] { "en", Translations.Pretend })
                {
                    (Look.Style, Translations.Language) = (look, words);
                    foreach (var wait in TestCommands.Run("careerask copy")) yield return wait;
                    yield return Wait.Pause(0f);
                    var line = Overlay.Root.GetComponentsInChildren<TMPro.TMP_Text>().First(t => t.text.Contains("Your answer counts only for this career"));
                    var list = line.GetComponentInParent<UnityEngine.UI.ScrollRect>();
                    var (needs, has) = (list.content.rect.height, list.viewport.rect.height);
                    Check(needs <= has + 1f, $"the question needs {needs:0} and has {has:0}, {look}, {words}");
                    ModMenu.Close();
                }
        }
        finally
        {
            ModMenu.Close();
            (Look.Style, Translations.Language) = (style, language);
        }
    }

    private static IEnumerable<Wait> WithoutHooks()
    {
        var attached = (bool)Ask("PersonCharacter", "get_HooksAttached")!;
        try
        {
            Ask("PersonCharacter", "set_HooksAttached", false);
            Set(Mod, "QPPersonality", true);
            Set(Mod, "QualityPlus", true);
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in NotAsked("with only an unavailable part")) yield return wait;
            Set(Mod, "QPContracts", true);
            foreach (var wait in Fresh(null)) yield return wait;
            yield return Question();
            Same(1, Visible("QP Contracts"), "the part that can start");
            Same(0, Visible("QP Personality"), "the part without hooks");
            ModMenu.Close();
        }
        finally { Ask("PersonCharacter", "set_HooksAttached", attached); }
    }

    private static IEnumerable<Wait> NoAnswer()
    {
        Switches(person: true);
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Question();
        Hotkeys.Run(key => key == KeyCode.Escape, _ => false);
        Check(!ModMenu.IsOpen, "Escape didn't close the question");
        foreach (var wait in NotAsked("again after it was closed")) yield return wait;

        Check(Ask(Store, "Start", Players(1).Single()) == null, "a contract got terms without an answer");
        for (var day = 0; day < 2; day++)
            foreach (var wait in AutosaveTests.Continue()) yield return wait;
        SaveNow();
        Same("", string.Join(", ", PlusFiles()), "files of Quality Plus without an answer");

        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        yield return Question();
    }

    private static IEnumerable<Wait> Yes()
    {
        foreach (var wait in OpenAndSay(Use)) yield return wait;
        Check(!File.Exists(AnswerFile), "the answer was written before the game saved");
        AddBonus();
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        foreach (var wait in NotAsked("again after a yes was saved")) yield return wait;
        Pays(Bonus, "with a saved yes");
    }

    private static IEnumerable<Wait> No()
    {
        foreach (var wait in OpenAndSay(Not)) yield return wait;
        Check(Ask(Store, "Start", Players(1).Single()) == null, "a contract got terms after a no");
        SaveNow();
        Same(Path.GetFileName(AnswerFile), string.Join(", ", PlusFiles()), "files of Quality Plus after a no");
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        foreach (var wait in NotAsked("again after a no was saved")) yield return wait;
        Check(Ask(Store, "Start", Players(1).Single()) == null, "a contract got terms after a saved no");
    }

    private static IEnumerable<Wait> HoldsDay()
    {
        Switches();
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Question();
        Situation.Clear();
        Check(Situation.DayIsHeld() && IsAsked, "the day can pass while it asks");
        ModMenu.Close();
        Check(!Situation.DayIsHeld(), "the day is still held after the question was closed");
    }

    private static IEnumerable<Wait> TwoCareers(bool useCopy)
    {
        foreach (var wait in OpenAndSay(Use)) yield return wait;
        AddBonus();
        foreach (var wait in InCopy(OpenCopy)) yield return wait;
        foreach (var wait in NotAsked("in the original after the copy")) yield return wait;
        Pays(Bonus, "back in the original");

        IEnumerable<Wait> OpenCopy()
        {
            yield return Question();
            Same(1, Visible("This save is a copy of a career that uses Quality Plus."), "the line about a copy");
            Pays(0, "in a copy without an answer");
            ModesTests.Click(useCopy ? Use : Not);
            Pays(useCopy ? Bonus : 0, "after answering in the copy");
            SaveNow();
            if (useCopy) yield break;
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
            foreach (var wait in NotAsked("again in the second career")) yield return wait;
            Pays(0, "with a saved no in the second career");
        }
    }

    internal static IEnumerable<Wait> InCopy(Func<IEnumerable<Wait>> run)
    {
        SaveNow();
        var original = SlotController.CurrentSlot;
        var world = GlobalValues.WorldSeed;
        var other = SlotController.GetNextSlotId();
        var root = Path.GetFullPath(Path.Combine(SeparateSaves.Folder, "Save"));
        var copy = Path.GetFullPath(BackupStorage.GetSlotPath(other));
        Check(other != original && other.Length == 5 && other.All(char.IsDigit), "the copy needs a different slot number");
        CheckPath();
        Check(!Directory.Exists(copy) && SlotController.GetSlotMeta(other) == null, "the new slot is already in use");

        // Claim the name without merging with an existing folder, even if it appeared after the check.
        var empty = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N")));
        try { empty.MoveTo(copy); }
        catch { empty.Delete(); throw; }
        try
        {
            CopyFolder(BackupStorage.GetSlotPath(original), copy);
            Check(SlotController.ListUnpackedSlot(other), "the game didn't list the copied folder");
            var test = new Steps(OpenCopy);
            while (!test.Advance()) yield return Wait.Pause(0f);
            // Leave the copy even if a check or wait in it failed.
            foreach (var wait in Load(original)) yield return wait;
            if (test.Failure is { } failure) throw new TestFailed(failure);
            Same(original, SlotController.CurrentSlot, "the original slot");
        }
        finally
        {
            CheckPath();
            if (SlotController.GetSlotMeta(other) is { } meta)
            {
                Same(other, meta.SlotId, "the slot to remove");
                SlotController.DeleteSlot(other);
            }
            else if (Directory.Exists(copy)) Directory.Delete(copy, true); // Failed before registration.
            Check(!Directory.Exists(copy), "the copied folder was left behind");
        }

        void CheckPath()
        {
            Check(SeparateSaves.AreSeparate && Path.GetFullPath(MessagePackStorage.PATH) == root && Path.GetFullPath(JSONStorage.PATH) == root
                && Path.GetFullPath(BackupStorage.GetSlotPath(other)) == copy && Path.Combine(root, other) == copy,
                "the copy isn't in the separate test saves");
        }

        IEnumerable<Wait> OpenCopy()
        {
            foreach (var wait in Load(other)) yield return wait;
            Same(other, SlotController.CurrentSlot, "the copied slot");
            Same(world, GlobalValues.WorldSeed, "the copied world");
            foreach (var wait in run()) yield return wait;
        }
    }

    private static IEnumerable<Wait> BeforeAnswer()
    {
        const string backup = "quality-before-answer";
        Switches();
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Question();
        var slot = SlotController.CurrentSlot;
        var money = DataFinances.Get(BudgetType.OPERATIONAL);
        SaveNow();
        Check(!File.Exists(AnswerFile), "the backup already has an answer");
        BackupStorage.Create(backup, BackupType.Manual, slot, GlobalValues.CurrentDate, "Before Quality Plus");
        ModesTests.Click(Use);
        AddBonus();
        Pays(Bonus, "before going back");
        SaveNow();
        Check(File.Exists(AnswerFile), "the yes was never saved");

        // The game offers its backups only in the main menu.
        foreach (var wait in Load(slot, () => Check(SlotController.Restore(slot, backup), "the game couldn't restore its backup"))) yield return wait;
        Same(slot, SlotController.CurrentSlot, "the slot after going back");
        Same(money, DataFinances.Get(BudgetType.OPERATIONAL), "money in the backup");
        Check(!File.Exists(AnswerFile), "the later answer survived the restore");
        yield return Question();
        Pays(0, "after going back to before the answer");
        ModMenu.Close();
    }

    private static IEnumerable<Wait> OtherWorld()
    {
        foreach (var wait in OpenAndSay(Use)) yield return wait;
        AddBonus();
        SaveNow();
        var file = AnswerFile;
        var world = GlobalValues.WorldSeed;
        foreach (var other in new[] { world == 1 ? 2 : 1, 0 })
        {
            foreach (var wait in Load(SlotController.CurrentSlot, () => Edit(file, "World", other))) yield return wait;
            yield return Question();
            Same(0, Visible("This save is a copy"), "the line about a copy for another career");
            Pays(0, "with an answer from another career");
            ModMenu.Close();
        }
    }

    private static IEnumerable<Wait> Files()
    {
        foreach (var wait in OpenAndSay(Use)) yield return wait;
        AddBonus();
        SaveNow();
        var (slot, file) = (SlotController.CurrentSlot, AnswerFile);

        const string newer = "{ \"Format\": 42, \"Answer\": true }";
        foreach (var wait in Load(slot, () => File.WriteAllText(file, newer))) yield return wait;
        yield return Question();
        Pays(0, "with a newer file");
        ModesTests.Click(Not);
        SaveNow();
        Same(newer, File.ReadAllText(file), "a newer file after an answer");

        foreach (var strange in new[] { "null", "[]", "{ \"Format\": 1, \"Answer\": \"perhaps\", \"Slot\": 5 }" })
        {
            foreach (var wait in Load(slot, () => File.WriteAllText(file, strange))) yield return wait;
            yield return Question();
            Pays(0, $"with the file {strange}");
            ModMenu.Close();
            SaveNow();
            Same(strange, File.ReadAllText(file), "a strange file without an answer");
        }

        foreach (var wait in Load(slot, () => File.WriteAllText(file, "{"))) yield return wait;
        yield return Question();
        Same(1, Errors.Take().Count, "errors from reading a broken file");
        Pays(0, "with a broken file");
        ModesTests.Click(Use);
        Pays(Bonus, "after a yes over a broken file");
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        foreach (var wait in NotAsked("although the broken file was replaced")) yield return wait;
    }

    private static IEnumerable<Wait> FromBefore()
    {
        foreach (var wait in OpenAndSay(Use, person: true)) yield return wait;
        AddBonus();
        SaveNow();
        var (slot, file) = (SlotController.CurrentSlot, AnswerFile);
        var characters = PersonTests.People().GetRawText();

        // As 0.20.1 leaves a career.
        foreach (var wait in Load(slot, () => File.Delete(file))) yield return wait;
        yield return Question();
        Same(1, Visible("1 contract with terms will rest"), "the line about contracts");
        Same(1, Visible("QP Personality will rest"), "the line about characters");
        var contracts = File.ReadAllText(PathHere);
        Pays(0, "before the answer");
        ModMenu.Close();
        SaveNow();
        Same(contracts, File.ReadAllText(PathHere), "the contracts after a save without an answer");
        Check(!File.Exists(file), "an answer was written although there is none");

        foreach (var wait in Load(slot)) yield return wait;
        yield return Question();
        ModesTests.Click(Use);
        Pays(Bonus, "after the yes");
        SaveNow();
        Same(characters, PersonTests.People().GetRawText(), "the characters after the yes");
    }

    private static IEnumerable<Wait> HandBack(bool renew)
    {
        foreach (var wait in OpenAndSay(Use)) yield return wait;
        var player = PlusClauseTests.Ours();
        var id = player.Id;
        var buyer = PlusClauseTests.Buyer();
        var wage = 3 * player.ComputeWage(GlobalValues.TeamId, false);
        PlusClauseTests.Bid(player, buyer);
        if (renew)
        {
            DataFinances.WageBudget = 10_000_000;
            foreach (var wait in PlusClauseTests.Answer(player, wage)) yield return wait;
        }
        AddBonus();
        SaveNow();
        var bid = Entries().Single(e => Id(e) == id).GetProperty("Terms").GetProperty("Bid");
        Same(buyer.Id, bid.GetProperty("Buyer").GetString(), "the saved bidder");
        if (renew) Same(wage, bid.GetProperty("Answer").GetProperty("Wage").GetInt32(), "our saved wage");

        var (slot, file) = (SlotController.CurrentSlot, AnswerFile);
        foreach (var wait in Load(slot, () => File.Delete(file))) yield return wait;
        yield return Question();
        Check(!DataOffers.HasActiveNegotiations(DataPlayers.Get(id)) && !Offers.Pending.Any(o => o.Kind == OfferKind.BidForYours && o.Offer.UserId == id),
            "the game got the offer before the answer");
        var money = DataFinances.Get(BudgetType.OPERATIONAL);
        var letters = DataEmails.Emails.Count;
        ModesTests.Click(Not);
        Same(money, DataFinances.Get(BudgetType.OPERATIONAL), "money when handing back the offer");
        if (renew) Same(letters, DataEmails.Emails.Count, "letters when resuming our renewal");
        Ordinary();
        Pays(0, "after handing back the offer");
        SaveNow();
        Check(Entries().Single(e => Id(e) == id).GetProperty("Terms").GetProperty("Bid").ValueKind == System.Text.Json.JsonValueKind.Null,
            "the saved terms still hold the bid");
        foreach (var wait in Load(slot)) yield return wait;
        foreach (var wait in NotAsked("after saving the returned offer")) yield return wait;
        Ordinary();
        if (renew)
        {
            var offer = Renewal();
            if (offer.CheckDate.Ticks > GlobalValues.CurrentDate.Ticks) GlobalValues.CurrentDate = offer.CheckDate;
            ContractEngine.Instance.TickDueContractOfferReplies();
            Check(PlusPlaceTests.IsAgreed(offer), "the game didn't answer the returned renewal");
        }

        ContractOffer Renewal() => DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == id && o._isActiveNegolations);

        void Ordinary()
        {
            if (!renew)
            {
                Same(1, Offers.Pending.Count(o => o.Kind == OfferKind.BidForYours && o.Offer.UserId == id), "ordinary bids for the player");
                return;
            }
            var offer = Renewal();
            Same((wage, 24, 0), (offer.Salary, offer.DurationMonth, offer.TransferPrice), "the ordinary renewal");
        }
    }

    private static IEnumerable<Wait> BadTerms()
    {
        foreach (var wait in OpenAndSay(Use)) yield return wait;
        AddBonus();
        SaveNow();
        var (slot, path, answer) = (SlotController.CurrentSlot, PathHere, AnswerFile);
        const string newer = "{ \"Format\": 42 }";
        foreach (var text in new[] { newer, "{ \"Format\": 1, \"Entries\": [null] }", "{" })
        {
            foreach (var wait in Load(slot, () =>
            {
                File.Delete(answer);
                File.WriteAllText(path, text);
            })) yield return wait;
            yield return Question();
            if (text != newer) Same(1, Errors.Take().Count, "errors reading damaged terms");
            ModesTests.Click(Not);
            SaveNow();
            Same(text, File.ReadAllText(path), "the terms file after Not here");
        }
    }

    private static ToggleRow Here() => Settings.Rows.OfType<ToggleRow>().Single(r => r.Label == "In this career");

    private static IEnumerable<Wait> InSettings()
    {
        foreach (var wait in OpenAndSay(Use)) yield return wait;
        AddBonus();
        ModMenu.Open(Settings);
        Check(Here().IsVisible && Here().Get(), "the switch doesn't show the yes");
        Here().Set(false);
        Same(1, Visible("1 contract with terms will rest"), "the warning");
        ModesTests.Click("Close");
        Check(Here().Get(), "Cancel changed the answer");
        Here().Set(false);
        ModesTests.Click("Switch off");
        Check(!Here().Get(), "the switch doesn't show the no");
        Pays(0, "after the switch was turned off");
        ModMenu.Close();
        foreach (var wait in NotAsked("after a no in the settings")) yield return wait;
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        foreach (var wait in NotAsked("after a saved no from the settings")) yield return wait;

        ModMenu.Open(Settings);
        Here().Set(true);
        ModesTests.Click("Switch on");
        Pays(Bonus, "after the switch was turned on");
        ModesTests.Click("Reset");
        ModesTests.Click("Switch off");
        Check(!Here().IsVisible, "the switch is there without Quality Plus");
        Set(Mod, "QualityPlus", true);
        Check(Here().IsVisible && Here().Get(), "Reset page changed the answer");
        ModMenu.Close();
    }

    /// <summary>24 payments of 75,000 with 900,000 to come, and one that is 3 days late. There is always enough money while nothing may be paid.</summary>
    private static IEnumerable<Wait> PlanWaits()
    {
        const int rich = 1_000_000;
        foreach (var wait in OpenAndSay(Use)) yield return wait;
        PlanTests.Put(Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t)), 900_000, late: (75_000, 3, 0));
        SaveNow();
        var file = AnswerFile;
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.Delete(file))) yield return wait;
        yield return Question();
        Same(1, Visible("$975,000 is still owed for payment plans. Payments wait."), "the line about what is owed");
        ModMenu.Close();

        (DataFinances.TransferBudget, DataFinances.UnlocatedBudget) = (rich, 0);
        PlusPlaceTests.Days(40);
        Same((rich, "900000, 3 days late"), Now(), "the budget and the plan after 40 days without an answer");

        Ask("QualityPlus", "Answer", false);
        PlanTests.PlanRow.Set(true);
        Check(PlanTests.PlanRow.Get() && !ModMenu.IsOpen && !Here().Get(), "switching on Payment plans asked something or counted as a yes");
        PlusPlaceTests.Days(40);
        while (Day() != 1) PlusPlaceTests.Days(1);
        Same((rich, "900000, 3 days late"), Now(), "the budget and the plan after more than 40 days with a no");

        ModMenu.Open(Settings);
        Here().Set(true);
        ModesTests.Click("Switch on");
        DataFinances.TransferBudget = 0;
        PlusPlaceTests.Days(1);
        Same((0, "900000, 4 days late"), Now(), "the budget and the plan a day after the yes, without money");

        Here().Set(false);
        Same(1, Visible("$975,000 is still owed for"), "what is owed before a no");
        Same(1, Visible("Payments wait until you use Quality Plus in this career again."), "what a no does to the payments");
        ModesTests.Click("Close");
        Check(Here().Get(), "Cancel changed the answer");
        ModMenu.Close();

        DataFinances.TransferBudget = 200_000;
        PlusPlaceTests.Days(1);
        Same((125_000, "900000, nothing late"), Now(), "the budget and the plan once the late payment is made");
        while (Day() != 24) PlusPlaceTests.Days(1);
        Same((125_000, "900000, nothing late"), Now(), "the budget and the plan on the 24th");
        PlusPlaceTests.Days(1);
        Same((50_000, "825000, nothing late"), Now(), "the budget and the plan on the 25th");

        static int Day() => new DateTime(GlobalValues.CurrentDate.Ticks).Day;

        static (int Budget, string Plan) Now()
        {
            var plan = Plans()[0] ?? throw new TestFailed("the plan is gone");
            var late = Read<System.Collections.IList>(plan, "Late");
            return (DataFinances.TransferBudget, $"{Read<int>(plan, "Left")}, {(late.Count == 0 ? "nothing" : $"{Read<int>(late[0]!, "Days")} days")} late");
        }
    }

    private static IEnumerable<Wait> IglWaits()
    {
        Switches(person: true);
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Question();
        ModMenu.Close();
        var five = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().OrderByDescending(p => p.IsIGL).Select(p => p.Id).ToArray();
        SkipIf(five.Length != 5 || !DataPlayers.Get(five[0]).IsIGL, "needs five starters and an IGL");
        PersonTalkTests.Cheer(five);
        var letters = Letters();
        foreach (var answer in new[] { "without an answer", "with a no" })
        {
            if (answer == "with a no") Ask("QualityPlus", "Answer", false);
            foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
            foreach (var next in new[] { five[1], five[0], five[1] })
            {
                Active<PlayerSquadCard>().First(c => c._content.activeSelf && c._player?.Id == next).SetIGL();
                Check(!PersonRoleTests.IsAsked && DataPlayers.Get(next).IsIGL, $"the tick on Squad asked something {answer}");
            }
            PlusPlaceTests.Days(2);
            Same((PersonTalkTests.Same7, letters), (PersonTalkTests.Moods(five), Letters()), $"morale and letters after a change {answer}");
            PersonTalkTests.Give(five[0]);
        }

        // The one who has the role on the day of the yes is the settled IGL.
        PersonTalkTests.Give(five[1]);
        Ask("QualityPlus", "Answer", true);
        five = PersonTalkTests.Start();
        PersonTalkTests.Days(1);
        Same((PersonTalkTests.Same7, letters), (PersonTalkTests.Moods(five), Letters()), "morale and letters about a change from before the yes");
        PersonTalkTests.Give(five[1]);
        PersonTalkTests.Days(1);
        Same((PersonTalkTests.Now, letters + 1), (PersonTalkTests.Moods(five), Letters()), "morale and letters after a change with a yes");
        PersonRoleTests.CloseQuestions();

        static int Letters() => PlusPlaceTests.Mails(PersonMailTests.Notice);
    }

    private static IEnumerable<Wait> ClickIsYes()
    {
        foreach (var wait in Fresh(null)) yield return wait;
        foreach (var wait in NotAsked("with Quality Plus off")) yield return wait;
        ModMenu.Open(Settings);
        Settings.Rows.OfType<ToggleRow>().First().Set(true);
        ModMenu.Close();
        foreach (var wait in NotAsked("without a part")) yield return wait;

        var page = ModMenu.Pages.Single(p => p.ModId == Plus).SubPages[1];
        ModMenu.Open(page);
        page.Rows.OfType<ToggleRow>().First().Set(true);
        ModesTests.Click("Switch on");
        ModMenu.Close();
        foreach (var wait in NotAsked("after a click in the settings")) yield return wait;
        AddBonus();
        Pays(Bonus, "after a click in the settings");
    }

    private static IEnumerable<Wait> MainSwitch()
    {
        foreach (var wait in OpenAndSay(Use)) yield return wait;
        AddBonus();
        Set(Mod, "QualityPlus", false);
        Pays(0, "with the main switch off");
        Set(Mod, "QualityPlus", true);
        foreach (var wait in NotAsked("after the main switch came back on")) yield return wait;
        Pays(Bonus, "with the main switch on again");
    }

    private static IEnumerable<Wait> ModesNeverAnswer()
    {
        Switches();
        foreach (var wait in Fresh(null)) yield return wait;
        yield return Question();
        ModMenu.Close();

        ModesTests.WithClipboard(() =>
        {
            ModesTests.Paste(ModesTests.Code("SB1"));
            ModesTests.Click("Apply");
            Check(Ask(Store, "Start", Players(1).Single()) == null, "a share code counted as a yes");

            ModMenu.Open(ModMenu.Page(Mod, "Quality").SubPage("Modes"));
            ModesTests.Click("Off");
            ModesTests.Click("Apply");
            ModesTests.Click("Take back the last mode or code");
            Check(ConfigOf(Mod)["Quality Plus", "QualityPlus"].BoxedValue is true, "Undo didn't switch Quality Plus on again, so this proves nothing");
            Check(Ask(Store, "Start", Players(1).Single()) == null, "Undo counted as a yes");
        });
        yield return Question();
    }
}
