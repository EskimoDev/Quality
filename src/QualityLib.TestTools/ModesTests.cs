using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>The modes and the share code, through the buttons of the page. The settings go back by themselves after every test.</summary>
internal static class ModesTests
{
    private const string Mod = "eskimodev.quality", UndoKey = "ModesUndo", UndoRow = "Take back the last mode or code";
    private const string Damaged = "This code is damaged", Newer = "This code needs a newer Quality";

    /// <summary>The columns of the table in Quality.OptionTable, and how many options each mode changes for a new player.</summary>
    private static readonly (string Name, int? Column, int Changes)[] Modes = { ("Off", 0, 42), ("Minimal", 1, 23), ("Skip-day", 2, 28), ("Recommended", null, 0), ("Max", 3, 27) };

    // Never changed by a mode and never an option in a code. A new option belongs here or in Quality.OptionTable. The Home layout has a part of its own in a code.
    private static readonly string[] LeftAlone = new[]
    {
        "Skip day: ScoutAgeFrom", "Skip day: ScoutAgeTo", "Skip day: TrainingPlans", "Cheats: CheatModeKey", "Cheats: SkipToDate",
        "Home: Arranged", "Home: Layout", "Home: RankingGraphOpen", "Training: PlansCarriedOver", "Squad: SquadWholeClub", "Squad: SquadColumnsOverview", "Squad: SquadColumnsForm", "Squad: SquadColumnsContracts", "Look: Style", "Start: WelcomeAnswered", "Start: QualityPlusSeen", $"Start: {UndoKey}",
        "Transfers: TransfersColumns", "Transfers: WorldOverviewColumns", "Transfers: WorldFormColumns", "Transfers: WorldContractsColumns",
        "Transfers: ListOverviewColumns", "Transfers: ListFormColumns", "Transfers: ListContractsColumns",
        "Scouting: ScoutingColumnsOverview", "Scouting: ScoutingColumnsForm", "Scouting: ScoutingColumnsContracts",
        "Scouting: ScoutingStaffColumnsOverview", "Scouting: ScoutingStaffColumnsContracts",
    }
        .Concat(new[] { "EU", "CIS", "UA", "NA", "BR", "SA", "CN", "ASIA", "OCE", "MENA", "Other" }.Select(r => $"Skip day: ScoutRegion{r}"))
        .Concat(new[] { "AWPer", "Rifler", "Leader", "Support", "Lurker", "Sniper" }.Select(r => $"Skip day: ScoutRole{r}"))
        .Concat(new[] { "Home", "Mail", "Talk", "Squad", "Staff", "Training", "Strategies", "Scouting", "Transfers", "Tournaments", "Statistics", "Basecamp", "Shop", "Sponsors", "Finances", "Glossary", "Settings" }.Select(p => $"Page hotkeys: {p}"))
        .ToArray();

    internal static void Register()
    {
        TestCommands.Register("modespage", "modespage page|confirm|share|paste|damaged|newer: opens the page Modes or one of its windows, for a picture. Changes no option.", a =>
        {
            Show(a.FirstOrDefault() ?? "page");
            return BuiltInCommands.Paused(0.3f);
        });

        Test("modes: every option is known", EveryOption);
        Test("modes: letters, money and cheats", Table);
        Test("modes: each sets its options and is in use", EachMode);
        Test("modes: Undo puts everything back", UndoAll);
        Test("modes: Off switches the fixes off", Fixes);
        Test("plus: modes, Undo and share codes", Plus);
        Test("plus: payment plans, share codes", PlanCodes);
        Test("modes: maps of the open career", CareerMaps);
        Test("modes: Undo of maps from another career", OtherCareerMaps);
        Test("modes: Skip-day and Max keep answers", KeptAnswers);
        Test("modes: Off, Minimal and Recommended reset answers", ResetAnswers);
        Test("modes: Home is drawn once", OneRedraw);
        Test("modes: the note about new panels", PanelNote);
        Test("share code: there and back", RoundTrip);
        Test("share code: money and cheats wait for a tick", Unticked);
        Test("share code: the news options", NewsOptions);
        Test("share code: a newer list of options", NewerList);
        Test("share code: an older list of options", OlderList);
        Test("share code: bad codes change nothing", BadCodes);
        Test("share code: every panel is known", EveryPanel);
        Test("share code: the Home layout there and back", HomeRoundTrip);
        Test("share code: the Home layout waits for a tick", HomeUnticked);
        Test("share code: Home with panels of other mods", HomeOfOtherMods);
        Test("share code: hidden panels of other mods", HiddenPanels);
        Test("share code: Home options wait for a tick", HomeOptions);
        Test("share code: Defer only where the menu has it", Defer);
    }

    // Games that test at the same time share the clipboard, so they take turns.
    private static readonly System.Threading.Mutex Turn = new(false, "Quality clipboard tests");

    private static void Test(string name, Action run) => Tests.BuiltIn(name, Mod, () =>
    {
        WithClipboard(run);
        return Enumerable.Empty<Wait>();
    });

    internal static void WithClipboard(Action run)
    {
        try { if (!Turn.WaitOne(20000)) throw new TimeoutException("Another game kept the clipboard."); }
        catch (System.Threading.AbandonedMutexException) { } // That game was closed, and the turn is ours.
        var before = GUIUtility.systemCopyBuffer;
        try { run(); }
        finally
        {
            ModMenu.Close();
            GUIUtility.systemCopyBuffer = before;
            Turn.ReleaseMutex();
        }
    }

    // Quality's own table, which this project can't see

    private sealed class Row
    {
        private readonly object _option;
        internal Row(object option) => _option = option;

        private T Get<T>(string property) =>
            (T)(_option.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new TestFailed($"Option.{property} is gone")).GetValue(_option)!;

        internal string Id => Get<string>("Id");
        internal string Group => $"{Get<object>("Group")}";
        internal ConfigEntryBase Entry => Get<ConfigEntryBase>("Entry");
        internal long?[] Sets => Get<long?[]>("Sets");
        internal long Default => Get<long>("Default");
        internal long? Now => Get<long?>("Now");
        internal string? Text(long value) => Get<Func<long, string?>>("Say")(value);
        internal bool Allows(long value) => Text(value) != null;
        internal void Set(long value) => Entry.BoxedValue = Get<Func<long, object>>("Write")(value);
        internal long? For(int? column) => column is { } at ? Sets[at] : Sets[3] == null ? null : Default;
    }

    private static List<Row> Options() => ((IEnumerable)Ask("OptionTable", "get_All")!).Cast<object>().Select(o => new Row(o)).ToList();

    private static string NameOf(ConfigDefinition key) => $"{key.Section}: {key.Key}";

    private static Dictionary<string, string> Settings() =>
        ConfigOf(Mod).Where(s => s.Key.Key != UndoKey).ToDictionary(s => NameOf(s.Key), s => s.Value.GetSerializedValue());

    private static void Unchanged(Dictionary<string, string> before, string what)
    {
        var changed = Settings().Where(s => before[s.Key] != s.Value).Select(s => $"{s.Key} = {s.Value}, was {before[s.Key]}").ToList();
        Check(changed.Count == 0, $"{what}: {string.Join(", ", changed)}");
    }

    // The page

    private static MenuPage Page => ModMenu.Page(Mod, "Quality").SubPage("Modes");

    internal static void Click(string name)
    {
        var button = Overlay.Root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name) ?? throw new TestFailed($"there is no button {name}");
        Check(button.interactable, $"the button {name} is grey");
        button.onClick.Invoke();
    }

    private static void Choose(string mode)
    {
        ModMenu.Open(Page);
        Click(mode);
        Same($"Change to {mode}", MenuWindow.Current?.Page.Title, "the window before a change");
        Click("Apply");
        Check(MenuWindow.Current?.Page == Page, "Apply didn't go back to the page Modes");
    }

    private static string InUse() => string.Join(", ", Page.Rows.OfType<LineRow>().Select(r => r.Label));

    internal static void Paste(string code)
    {
        GUIUtility.systemCopyBuffer = code;
        ModMenu.Open(Page);
        Click("Use a code from a friend");
    }

    internal static string Code(string options, int format = 1, int list = 1)
    {
        var text = $"QUALITY{format}-{list}-{options}";
        return $"{text}-{Ask("ShareCode", "Checksum", text)}";
    }

    private static string Shown() => string.Join("\n", Overlay.Root.GetComponentsInChildren<TMP_Text>().Select(t => t.text));

    private static void Show(string what)
    {
        ModMenu.Open(Page);
        var before = GUIUtility.systemCopyBuffer;
        try
        {
            switch (what)
            {
                case "page": break;
                case "confirm": Click(Page.Rows.OfType<ButtonRow>().Any(r => r.Label == "Skip-day") ? "Skip-day" : "Max"); break;
                case "share": Click("Make a code from my options"); break;
                case "paste": Paste(Code("SB1SC1SH1SL1SN50000PA0MF1MH1MI30RH1CA1CN1")); break;
                case "damaged": Paste("QUALITY1-1-SB1-00000000"); break;
                case "newer": Paste(Code("SB1", format: 2)); break;
                default: TestCommands.Fail("choose page, confirm, share, paste, damaged or newer"); break;
            }
        }
        finally { GUIUtility.systemCopyBuffer = before; }
    }

    // Modes

    private static void EveryOption()
    {
        var known = Options().Select(o => NameOf(o.Entry.Definition)).Concat(LeftAlone).ToList();
        var stored = ConfigOf(Mod).Select(s => NameOf(s.Key)).ToList();
        Same("", string.Join(", ", stored.Except(known)), "options that are neither in Quality.OptionTable nor in the list of this test");
        Same("", string.Join(", ", known.Except(stored)), "options that are listed and don't exist");
        Same("", string.Join(", ", known.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key)), "options that are listed twice");
    }

    private static void Table()
    {
        var options = Options();
        Same("", string.Join(", ", options.GroupBy(o => o.Id).Where(g => g.Count() > 1).Select(g => g.Key)), "letters that two options share");
        foreach (var option in options)
        {
            var name = NameOf(option.Entry.Definition);
            Check(option.Id.Length == 2 && option.Id.All(c => c is >= 'A' and <= 'Z'), $"{name} has the letters {option.Id}");
            Check(option.Allows(option.Default), $"the default of {name} isn't allowed");
            Same(option.Entry.DefaultValue, option.Now == option.Default ? option.Entry.BoxedValue : null, $"the default of {name}");
            foreach (var value in option.Sets.Where(v => v != null))
            {
                Check(option.Allows(value!.Value), $"a mode sets {name} to {value}, which isn't allowed");
                if (option.Group is "Money" or "Cheat") Same(0L, value.Value, $"what a mode sets {name} to");
            }
        }
        Same(33, options.Count(o => o.Group == "Money"), "options that can cost something");
        Same(25, options.Count(o => o.Group == "Cheat"), "cheats");
        // By name as well, in case one is in the wrong group.
        foreach (var key in new[] { "UnallocatedFunds", "LegalCases", "BusinessClassFlights", "FiveStarHotels", "RenewalRequests", "WageDemands", "AgreedTerms", "TransferRequests", "StaffRequests", "OfficeComplaints", "DeleteReadAfter" })
            Same("Money", options.Single(o => o.Entry.Definition.Key == key).Group, $"the group of {key}");
    }

    private static void EachMode()
    {
        ModMenu.Open(Page);
        Same("Recommended", InUse(), "the mode in use for a new player");
        foreach (var (name, _, changes) in Modes.Where(m => m.Changes > 0))
            Check(Page.Rows.OfType<ButtonRow>().Single(r => r.Label == name).Help.EndsWith($" {changes} options change."), $"{name} doesn't say that {changes} options change");

        // Not on their defaults, so that a mode which touches them is noticed.
        foreach (var (key, value) in new[] { ("Training:Forecast", "Numbers"), ("Main team tournaments:WaitDays", "5"), ("LegalCasesAmount", "50K"), ("LongestSkip", "30"), ("ScoutAgeFrom", "18"), ("Page hotkeys:Home", "F12"), ("RankingGraph", "Points"), ("NewsTop", "50"), ("NewsNear", "0") })
            Set(Mod, key, value);

        foreach (var (name, column, _) in new[] { 0, 1, 2, 4, 3 }.Select(i => Modes[i])) // Recommended last, when there is something to put back.
        {
            var before = Settings();
            Choose(name);
            var after = Settings();
            var set = Options().Where(o => o.For(column) != null).ToDictionary(o => NameOf(o.Entry.Definition));
            foreach (var (key, option) in set) Same(option.For(column), option.Now, $"{key} with {name}");
            foreach (var (key, value) in after.Where(s => !set.ContainsKey(s.Key))) Same(before[key], value, $"{key}, which {name} leaves alone");
            Same(name, InUse(), "the mode in use");
            Check(!Options().Any(o => o.Group is "Money" or "Cheat" && o.Id != "SN" && o.Id != "CQ" && o.Now != o.Default), $"{name} turned on a cheat or an answer that costs something");
        }

        Set(Mod, "SkipIntro", true);
        ModMenu.Open(Page);
        Same("", InUse(), "the mode in use after an option was changed by hand");
        Check(Shown().Contains("Custom"), "the page doesn't say Custom");

        // A few by hand, so that a mistake in the table is noticed too.
        Choose("Skip-day");
        foreach (var (key, value) in new[] { ("IncomeEmails", "Confirm"), ("PsychologicalHelp", "Agree"), ("PauseBetweenDays", "0"), ("MvpEmails", "Never"), ("NewsAsArticles", "false"), ("FarewellArticles", "false"), ("NewMailPage", "false"), ("BadgeCounts", "AllUnread") }) Same(value, ValueOf(key), key);
        Choose("Max");
        foreach (var (key, value) in new[] { ("NewMailPage", "true"), ("BadgeCounts", "ToAnswer"), ("MvpEmails", "All"), ("NewsAsArticles", "true"), ("NewsTop", "10"), ("NewsNear", "10"), ("FarewellArticles", "true"), ("TransferNews", "Weekly"), ("CoachAuto", "true"), ("CoachRule", "FillEmpty"), ("OpenMatchReport", "true"), ("FewerAutosaves", "false"), ("OneSavePerMatch", "false"), ("Forecast", "Numbers") }) Same(value, ValueOf(key), key);
    }

    private static string ValueOf(string key) => ConfigOf(Mod).Single(s => s.Key.Key == key).Value.GetSerializedValue();

    private static void UndoAll()
    {
        // An amount with a typing mistake has to come back as it was typed.
        foreach (var (key, value) in new[] { ("StopBelowTransfer", "5OK; = 100%"), ("Page hotkeys:Enabled", "True"), ("ScoutWishes", "True"), ("PauseBetweenDays", "350"), ("LegalCases", "PayFine"), ("Main team tournaments:Tier1", "Accept") })
            Set(Mod, key, value);
        var before = Settings();
        foreach (var (name, _, _) in Modes)
        {
            Choose(name);
            Check(Settings().Any(s => before[s.Key] != s.Value), $"{name} changed nothing, so this proves nothing");
            // What a restart does: the setting is written and read again.
            var undo = ConfigOf(Mod).Single(s => s.Key.Key == UndoKey).Value;
            var written = undo.GetSerializedValue();
            undo.BoxedValue = "";
            undo.SetSerializedValue(written);
            ModMenu.Open(Page);
            Click(UndoRow);
            Unchanged(before, $"still different after {name} and Undo");
            Check(Page.Rows.OfType<ButtonRow>().All(r => r.Label != UndoRow), "Undo is still there after it was used");
        }
    }

    private static void Fixes()
    {
        static string On() => string.Join(" ", AcademyClosingPatch.Enabled, TournamentMvpGoalPatch.Enabled, LoanContractDates.Enabled, RetiringNotice.Enabled, AcademyPromises.Enabled, MissedNotices.Enabled, ClosedOffers.Enabled);
        Same("True True True True True True True", On(), "the fixes at the start");
        Choose("Off");
        Same("False False False False False False False", On(), "the fixes with Off");
        Click(UndoRow);
        Same("True True True True True True True", On(), "the fixes after Undo");
    }

    private static void Plus()
    {
        Set(Mod, "QualityPlus", true);
        Set(Mod, "QPContracts", true);
        foreach (var mode in new[] { "Minimal", "Skip-day", "Max", "Recommended" })
        {
            Choose(mode);
            Same("true", ValueOf("QualityPlus"), $"Quality Plus after {mode}");
            Same("true", ValueOf("QPContracts"), $"QP Contracts after {mode}");
        }
        Click("Make a code from my options");
        Check(Shown().Contains("Not in the code: Quality Plus"), "the omission isn't explained");
        Click("Copy");
        var code = GUIUtility.systemCopyBuffer;
        Check(!code.Contains("QA") && !code.Contains("QB"), "a Plus switch went into the code");
        Paste(Code("QA1"));
        Same(Damaged, MenuWindow.Current?.Page.Title, "a code with a Plus switch");
        Paste(Code("SB1"));
        Click("Apply");
        Same("true", ValueOf("QualityPlus"), "Quality Plus after Apply");
        Same("true", ValueOf("QPContracts"), "QP Contracts after Apply");

        var before = Settings();
        Click("Off");
        Click("Apply");
        Unchanged(before, "before confirming Off");
        Click("Close"); // The last button says Cancel.
        Unchanged(before, "after cancelling Off");
        Click("Off");
        Click("Apply");
        Click("Switch off");
        Same("false", ValueOf("QualityPlus"), "Quality Plus after Off");
        Same("true", ValueOf("QPContracts"), "the part's own choice after Off");
        Same("Off", InUse(), "the chosen mode");
        Click(UndoRow);
        Same("false", ValueOf("QualityPlus"), "before confirming Undo");
        Click("Switch on");
        Unchanged(before, "after Undo");
    }

    private static void PlanCodes()
    {
        Set(Mod, "PaymentPlans", true);
        Check(!MyCode().Contains("QV"), "Payment plans went into a share code");
        Paste(Code("QV0"));
        Same(Damaged, MenuWindow.Current?.Page.Title, "a code that tries to switch plans off");
        Paste(Code("SB1"));
        Click("Apply");
        Check(MenuWindow.Current?.Page == Page && ValueOf("PaymentPlans") == "true", "a code asked about plans or changed the switch");
        Click(UndoRow);
        Check(MenuWindow.Current?.Page == Page && ValueOf("PaymentPlans") == "true", "Undo asked about plans or changed the switch");
    }

    private static void CareerMaps()
    {
        static bool Here() => (bool)Ask("TrainingAuto", "get_MapsOnHere")!;
        var back = SwapNotes(copy: false);
        try
        {
            Ask("TrainingAuto", "SetMapsAuto", true);
            Check(Here(), "the maps aren't on in this career, so this proves nothing");
            Choose("Minimal");
            Check(Here(), "Minimal switched the maps of this career off");
            Choose("Off");
            Check(!Here(), "Off left the maps of this career on");
            Same("Off", InUse(), "the mode in use");
            Click(UndoRow);
            Check(Here(), "Undo didn't switch the maps of this career on again");
        }
        finally { back(); }
    }

    private static void OtherCareerMaps()
    {
        static bool Here() => (bool)Ask("TrainingAuto", "get_MapsOnHere")!;
        static ButtonRow? Row() => Page.Rows.OfType<ButtonRow>().SingleOrDefault(r => r.Label == UndoRow);
        var before = Settings();
        var back = SwapNotes(copy: false);
        try
        {
            Ask("TrainingAuto", "SetMapsAuto", true);
            Choose("Off");
            Check(!Here(), "Off left the maps on, so this proves nothing");

            var first = SwapNotes(copy: false); // What another career looks like to the page.
            Click(UndoRow);
            Unchanged(before, "still different after Undo in another career");
            Check(!Here(), "Undo switched the maps of another career on");
            Check(Row()?.Help.Contains("Open that career") == true, "the page doesn't say that the maps are left");

            first();
            ModMenu.Open(Page);
            Click(UndoRow);
            Check(Here(), "Undo in the first career didn't switch its maps on again");
            Check(Row() == null, "Undo is still there after everything is back");
        }
        finally { back(); }
    }

    /// <summary>Every answer that starts on "Ask me", also those of the limits, and the two others that Skip-day and Max leave alone. None is on its default.</summary>
    private static List<Row> ChooseAnswers()
    {
        var answers = Options().Where(o => o.Default == 0 && o.Text(0) == "Ask me").ToList();
        Same(35, answers.Count, "answers that start on Ask me");
        answers.AddRange(Options().Where(o => o.Id is "MI" or "SS"));
        foreach (var option in answers) option.Set(Enumerable.Range(0, 91).First(n => n != option.Default && option.Allows(n)));
        Set(Mod, "LegalCasesIf", "The fine");
        Set(Mod, "LegalCasesAmount", "50K");
        return answers;
    }

    private static void LimitStays(string mode)
    {
        Same("The fine", ValueOf("LegalCasesIf"), $"the limit after {mode}");
        Same("50K", ValueOf("LegalCasesAmount"), $"the amount after {mode}");
    }

    private static void KeptAnswers()
    {
        foreach (var (name, changes) in new[] { ("Skip-day", 24), ("Max", 23) }) // Four fewer than without answers of one's own.
        {
            var chosen = ChooseAnswers().ToDictionary(o => o, o => o.Now);
            ModMenu.Open(Page);
            var help = Page.Rows.OfType<ButtonRow>().Single(r => r.Label == name).Help;
            Check(help.EndsWith($" {changes} options change.") && help.Contains("Answers you chose stay."), $"the line of {name} is: {help}");
            Choose(name);
            foreach (var (option, value) in chosen) Same(value, option.Now, $"{NameOf(option.Entry.Definition)} after {name}");
            LimitStays(name);
            Same(name, InUse(), "the mode in use with answers of one's own");
            Click(UndoRow);
        }

        // One answer of the player's own, and the rest is filled in.
        foreach (var option in Options()) option.Set(option.Default);
        Set(Mod, "PsychologicalHelp", "Decline");
        Choose("Skip-day");
        foreach (var (key, value) in new[] { ("PsychologicalHelp", "Decline"), ("IncomeEmails", "Confirm"), ("SponsorGoalRewards", "Confirm"), ("HealthNotices", "Acknowledge"), ("VacationRequests", "AskMe") }) Same(value, ValueOf(key), key);
        Set(Mod, "VacationRequests", "Decline");
        ModMenu.Open(Page);
        Same("Skip-day", InUse(), "the mode in use after another answer was chosen");
        Set(Mod, "IncomeEmails", "AskMe");
        ModMenu.Open(Page);
        Same("", InUse(), "the mode in use with an answer left to fill in");
    }

    private static void ResetAnswers()
    {
        foreach (var (name, column, _) in new[] { Modes[0], Modes[1], Modes[3] })
        {
            var chosen = ChooseAnswers();
            Choose(name);
            foreach (var option in chosen.Where(o => o.For(column) != null)) Same(option.For(column), option.Now, $"{NameOf(option.Entry.Definition)} after {name}");
            foreach (var key in new[] { "LegalCases", "FiveStarHotels", "PromotionalEvents" }) Same("AskMe", ValueOf(key), $"{key} after {name}");
            Same("0", ValueOf("DeleteReadAfter"), $"DeleteReadAfter after {name}");
            LimitStays(name);
            Same(name, InUse(), "the mode in use");
        }
    }

    private static void OneRedraw()
    {
        const string mod = "test.redraw";
        var draws = 0;
        HomePanels.Add(mod, "Redraws", HomeColumn.Left, () => true, panel => { draws++; panel.Note("Here"); });
        try
        {
            HomePanels.Refresh();
            Same(1, draws, "drawings after one refresh");
            draws = 0;
            Choose("Max"); // Switches five panels on.
            Same(1, draws, "drawings of Home after Apply");
            draws = 0;
            Click(UndoRow);
            Same(1, draws, "drawings of Home after Undo");
        }
        finally
        {
            HomePanels.All.RemoveAll(e => e.ModId == mod);
            HomePanels.Refresh();
        }
    }

    private static void PanelNote()
    {
        foreach (var (layout, waits) in new[] { ("", false), ("game.ranking=1/1/1/S", true) })
        {
            Arrange(layout);
            ModMenu.Open(Page);
            Click("Max");
            Same(waits, Shown().Contains("wait in the bar of Edit Home"), $"the note that panels wait, with the layout \"{layout}\"");
        }
    }

    // Share code

    private static void RoundTrip()
    {
        var candidates = Enumerable.Range(0, 366).Select(n => (long)n).Concat(new[] { 1000L, 2500L, 50_000L }).Reverse().ToArray();
        // Without the main switch, so that no cheat does anything to the career.
        var options = Options().Where(o => o.Group != "LeftOut" && o.Id != "CA").ToList();
        foreach (var option in options) option.Set(candidates.First(n => n != option.Default && option.Allows(n)));
        options.Single(o => o.Id == "SH").Set(1); // Its limits only count for a fine that is paid.
        var wanted = Settings();

        ModMenu.Open(Page);
        Click("Make a code from my options");
        foreach (var label in new[] { "Add answers that cost money, sign, sell or delete", "Add cheats" })
        {
            MenuWindow.Current!.Page.Rows.OfType<ToggleRow>().Single(r => r.Label == label).Set(true);
            ModMenu.Refresh();
        }
        Click("Copy");
        var code = GUIUtility.systemCopyBuffer;
        Check(code.Length < 1000, $"the code has {code.Length} letters, and none over 1000 is read");
        Check(Shown().Contains(code), "the code on the clipboard isn't the one in the window");

        foreach (var option in options) option.Set(option.Default);
        // As a chat may change it: small letters, spaces and a line break.
        Paste($" {code[..30].ToLowerInvariant()}\r\n{code[30..]} ");
        Same("Code from a friend", MenuWindow.Current?.Page.Title, "the window for a good code");
        foreach (var box in Overlay.Root.GetComponentsInChildren<Toggle>())
        {
            Check(!box.isOn, "something was ticked from the start");
            box.isOn = true;
        }
        Click("Apply");
        Unchanged(wanted, "different after the code was used");
        Click(UndoRow);
        foreach (var option in options) Same(option.Default, option.Now ?? -1, $"{NameOf(option.Entry.Definition)} after Undo");
    }

    private static void Unticked()
    {
        Set(Mod, "FreeShop", true);
        Set(Mod, "SkipIntro", true);
        Set(Mod, "FiveStarHotels", "Accept");
        Paste(Code("SB1SH1SL1SN50000MI30CA1CN1"));
        var boxes = Overlay.Root.GetComponentsInChildren<Toggle>();
        Same(5, boxes.Length, "rows to tick: legal cases, hotels, deleting emails and two cheats");
        Check(boxes.All(b => !b.isOn), "something was ticked from the start");
        Check(Shown().Contains("saved in your career and can't be undone"), "the window doesn't say that some cheats can't be undone");
        Same("AskMe", ValueOf("IncomeEmails"), "an option before Apply");
        Click("Apply");
        foreach (var (key, value) in new[] { ("IncomeEmails", "Confirm"), ("SkipIntro", "false"), ("LegalCases", "AskMe"), ("LegalCasesAmount", "100K"), ("FiveStarHotels", "Accept"), ("DeleteReadAfter", "0"), ("LoyalPlayers", "false"), ("FreeShop", "true") })
            Same(value, ValueOf(key), $"{key} without a tick");

        Paste(Code("SH1SL1SN50000"));
        Overlay.Root.GetComponentsInChildren<Toggle>()[0].isOn = true;
        Click("Apply");
        foreach (var (key, value) in new[] { ("LegalCases", "PayFine"), ("LegalCasesIf", "The fine"), ("LegalCasesAmount", "50000"), ("FiveStarHotels", "Accept") }) Same(value, ValueOf(key), $"{key} after a tick beside Legal cases");
    }

    private static void NewsOptions()
    {
        Paste(Code("MJ0MK20ML0MM1"));
        foreach (var text in new[] { "News as articles: News about clubs in the", "Top 20", "News as articles: Also clubs near yours", "Within 10 ranks" }) Check(Shown().Contains(text), $"the window doesn't say \"{text}\"");
        Click("Apply");
        foreach (var (key, value) in new[] { ("NewsAsArticles", "false"), ("NewsTop", "20"), ("NewsNear", "0"), ("FarewellArticles", "true") }) Same(value, ValueOf(key), key);
    }

    private static void NewerList()
    {
        Paste(Code("SB1ZY7ZZ12", list: 7));
        Check(Shown().Contains("2 options are newer than your Quality"), "the window doesn't say that two options were left out");
        Click("Apply");
        Same("Confirm", ValueOf("IncomeEmails"), "the option that is known");
    }

    /// <summary>A code from before an option was added says nothing about it. A later one without it means the sender had the default.</summary>
    private static void OlderList()
    {
        var added = new[] { "OfferPage", "MarketValue", "NewMailPage", "GroupTabs", "GoodToKnow" };
        var newest = new[] { "ReportCards", "BestUnlocked", "BestShopPage", "AutoInstall", "AskAfterBasecamp" };
        foreach (var (list, value, badge) in new[] { (1, "false", "AllUnread"), (2, "true", "ToAnswer"), (3, "true", "ToAnswer"), (4, "true", "ToAnswer"), (5, "true", "ToAnswer"), (6, "true", "ToAnswer") })
        {
            foreach (var key in added.Concat(newest)) Set(Mod, key, false);
            Set(Mod, "TurnOff", true);
            Set(Mod, "BadgeCounts", "AllUnread");
            Set(Mod, "IncomeEmails", "AskMe");
            Set(Mod, "HeadToHead", false);
            Set(Mod, "SquadPage", false);
            Set(Mod, "TransfersPage", false);
            Set(Mod, "ScoutingPage", false);
            Set(Mod, "TournamentsPage", false);
            Set(Mod, "SwitchClubs", true);
            Set(Mod, "SackForResults", true);
            Set(Mod, "ChooseRivals", true);
            Paste(Code("SB1", list: list));
            Same(0, Overlay.Root.GetComponentsInChildren<Toggle>().Length, $"rows to tick for a cheat that came with list 4, after a code with list {list}");
            Click("Apply");
            Same(list < 4 ? "false" : "true", ValueOf("HeadToHead"), $"HeadToHead, which came with list 4, after a code with list {list}");
            Same(list < 5 ? "false" : "true", ValueOf("SquadPage"), $"SquadPage, which came with list 5, after a code with list {list}");
            Same(list < 5 ? "false" : "true", ValueOf("TransfersPage"), $"TransfersPage, which came with list 5, after a code with list {list}");
            Same(list < 5 ? "false" : "true", ValueOf("ScoutingPage"), $"ScoutingPage, which came with list 5, after a code with list {list}");
            Same(list < 5 ? "false" : "true", ValueOf("TournamentsPage"), $"TournamentsPage, which came with list 5, after a code with list {list}");
            foreach (var key in new[] { "SwitchClubs", "SackForResults" })
                Same(list < 6 ? "true" : "false", ValueOf(key), $"{key} after a code with list {list}");
            Same("Confirm", ValueOf("IncomeEmails"), $"the option in the code with list {list}");
            foreach (var key in added) Same(value, ValueOf(key), $"{key} after a code with list {list}");
            foreach (var key in newest) Same(list < 3 ? "false" : "true", ValueOf(key), $"{key} after a code with list {list}");
            Same(badge, ValueOf("BadgeCounts"), $"BadgeCounts after a code with list {list}");
            Same(list < 4 ? "true" : "false", ValueOf("TurnOff"), $"TurnOff after a code with list {list}");
        }
        Set(Mod, "TurnOff", false);
    }

    private static void BadCodes()
    {
        var good = Code("SB1PA0");
        Paste(good);
        Same("Code from a friend", MenuWindow.Current?.Page.Title, "the window for a good code");

        var before = Settings();
        var bad = new List<(string What, string Code, string Title)>
        {
            ("empty", "", Damaged), ("words", "hello there", Damaged), ("huge", new string('A', 100_000), Damaged),
            ("too long", Code(string.Concat(Enumerable.Repeat("SB1", 400))), Damaged), ("too long, with spaces", good + new string(' ', 1000), Damaged),
            ("wrong checksum", good[..^1] + (good[^1] == '0' ? '1' : '0'), Damaged), ("no checksum", good[..^9], Damaged), ("one part more", good + "-1", Damaged),
            ("newer format", Code("SB1", format: 2), Newer), ("format 0", Code("SB1", format: 0), Damaged), ("list 0", Code("SB1", list: 0), Damaged),
            ("unknown letters", Code("ZZ1"), Damaged), ("unknown letters twice", Code("ZZ1ZZ1", list: 7), Damaged), ("an option twice", Code("SB1SB1"), Damaged),
            ("a good option first", Code("SB1PA1001"), Damaged), ("out of range", Code("SB2"), Damaged), ("a choice this option doesn't have", Code("SO1"), Damaged),
            ("days that aren't in the list", Code("MI8"), Damaged), ("a world rank that isn't in the list", Code("MK11"), Damaged), ("a distance that isn't in the list", Code("ML1"), Damaged), ("too much money", Code("SN2000000001"), Damaged), ("negative", Code("PA-1"), Damaged),
            ("overflow", Code("PA4294967296"), Damaged), ("more digits than any number", Code("PA99999999999999999999"), Damaged), ("a zero in front", Code("SB01"), Damaged),
            ("no value", Code("SB"), Damaged), ("one letter", Code("S1"), Damaged), ("three letters", Code("SBA1"), Damaged), ("digits first", Code("1SB1"), Damaged),
            ("an option that is never shared", Code("KB1"), Damaged), ("Arabic digits", Code("SB\u0661"), Damaged), ("wide letters", Code("\uFF33\uFF221"), Damaged),
            ("a Turkish i", Code("S\u01311"), Damaged), ("an invisible space", good.Insert(5, "\u200B"), Damaged), ("half of an emoji", good + "\uD83D", Damaged), ("a tag", Code("<b>SB1"), Damaged),
        };
        // Each with a good option in front, which mustn't be used either.
        foreach (var (what, home, list) in new[]
        {
            ("nothing", "", 1), ("neither pages nor columns", "XQO111M", 1), ("page 0", "PQO011M", 1), ("page 3", "PQO311M", 1), ("column 0", "PQO101M", 1), ("column 4", "PQO141M", 1),
            ("place 0", "PQO110M", 1), ("a panel below the end of the page", "PQO114M", 1), ("a place far down", "SQO1201M", 1), ("a zero in front", "SQO101M", 1),
            ("a huge place", "SQO199999999999M", 1), ("a size this panel doesn't have", "PQO111S", 1), ("an unknown size", "PQO111X", 1), ("no size", "PQO111", 1), ("no place", "PQO11M", 1),
            ("a panel twice", "PQO111MQO121M", 1), ("panels over each other", "PQO111MOB112S", 1), ("panels over each other in a column", "SQO11MOB12S", 1),
            ("an unknown panel", "PZZ111S", 1), ("an unknown panel twice", "PZZ111SZZ121S", 6), ("an unknown panel over another", "PQO111MZZ112S", 6),
            ("too many panels", "S" + string.Concat(Enumerable.Range(0, 25).Select(i => $"Z{(char)('A' + i)}1{i + 1}S")), 6), ("a part after it", "PQO111M-1", 1),
        })
            bad.Add(($"a Home layout with {what}", Code($"SB1-{home}", list: list), Damaged));
        foreach (var (what, code, title) in bad)
        {
            var result = Ask("ShareCode", "Read", code)!;
            Same(title == Newer ? "Newer" : "Damaged", $"{result.GetType().GetProperty("Result")!.GetValue(result)}", $"the answer to a code with {what}");
            Paste(code);
            Same(title, MenuWindow.Current?.Page.Title, $"the window for a code with {what}");
            Check(code.Length < 12 || !Shown().Contains(code), $"the window shows the code with {what}");
        }
        Unchanged(before, "changed by a bad code");
        Same("", ValueOf(UndoKey), "what Undo would take back");
    }

    // The Home layout in a code

    private const string HomeRow = "Add your Home layout";

    private static void Arrange(string layout, bool on = true)
    {
        Set(Mod, "Home:Layout", layout);
        Set(Mod, "Home:Arranged", on);
    }

    private static string MyCode()
    {
        ModMenu.Open(Page);
        Click("Make a code from my options");
        Click("Copy");
        return GUIUtility.systemCopyBuffer;
    }

    private static Toggle OnlyBox()
    {
        var boxes = Overlay.Root.GetComponentsInChildren<Toggle>();
        Same(1, boxes.Length, "rows to tick");
        Check(!boxes[0].isOn, "the Home layout was ticked from the start");
        return boxes[0];
    }

    private static void EveryPanel()
    {
        var table = ((IEnumerable)Ask("PanelTable", "get_All")!).Cast<object>().Select(p => (Id: Read<string>(p, "Id"), Panel: Read<string>(p, "Panel"), Sizes: Read<HomeSize[]>(p, "Sizes"))).ToList();
        var known = HomeGrid.GamePanels.Concat(HomePanels.All.Where(e => e.ModId == Mod).Select(e => e.Id)).ToList();
        Same("", string.Join(", ", known.Except(table.Select(p => p.Panel))), "panels that aren't in Quality.PanelTable");
        Same("", string.Join(", ", table.Select(p => p.Panel).Except(known)), "panels that are in Quality.PanelTable and don't exist");
        Same(table.Count, table.Select(p => p.Id).Distinct().Count(), "different letters");
        Same(table.Count, table.Select(p => p.Panel).Distinct().Count(), "different panels");
        foreach (var (id, panel, sizes) in table)
        {
            Check(id.Length == 2 && id.All(c => c is >= 'A' and <= 'Z'), $"{panel} has the letters {id}");
            Same(string.Join(", ", HomeGrid.SizesOf(panel)), string.Join(", ", sizes), $"the sizes of {panel}");
            var option = Options().SingleOrDefault(o => o.Id == id);
            Same(panel.StartsWith(Mod) ? "Home" : null, option?.Entry.Definition.Section, $"the section of the option for {panel}");
        }
    }

    private static void HomeRoundTrip()
    {
        foreach (var (layout, part) in new[]
        {
            ("game.organization=1/1/1/M, eskimodev.quality.season=1/1/3/S, game.today=1/2/1/L, eskimodev.quality.week=2/3/4/S, game.ranking=1/3/1/M", "-PQO111MOB113SQT121LOG234SQK131M-"),
            ("scroll, game.organization=1/1/1/M, eskimodev.quality.season=1/1/3/S, eskimodev.quality.maps=1/1/4/M, game.today=1/2/1/L, eskimodev.quality.week=1/3/1/S", "-SQO11MOB13SOE14MQT21LOG31S-"),
        })
        {
            Arrange(layout);
            var code = MyCode();
            Check(code.Contains(part), $"{part} isn't in {code}");

            Arrange("game.ranking=1/1/1/S");
            Set(Mod, "Home:Season", false);
            Set(Mod, "Home:PlayerOfTheWeek", false);
            var before = Settings();
            Paste(code);
            OnlyBox().isOn = true;
            Unchanged(before, "changed before Apply");
            Click("Apply");
            Same(layout, ValueOf("Layout"), "the layout after the code was used");
            Same(layout, HomeGrid.Layout.ToString(), "the layout as Home reads it");
            foreach (var key in new[] { "Arranged", "Season", "PlayerOfTheWeek" }) Same("true", ValueOf(key), key);
            Click(UndoRow);
            Unchanged(before, "still different after Undo");
        }

        // A Home that wasn't arranged goes back to that. The code says that a panel of its layout is off, and the layout wins.
        Arrange("game.ranking=1/1/1/S", on: false);
        var old = Settings();
        Paste(Code("OB0-POB111S"));
        OnlyBox().isOn = true;
        Click("Apply");
        Same("true", ValueOf("Arranged"), "Arrange Home yourself");
        Same("true", ValueOf("Season"), "the option of a panel in the layout");
        Check(ValueOf("Layout").StartsWith("eskimodev.quality.season=1/1/1/S"), $"the layout is {ValueOf("Layout")}");
        Click(UndoRow);
        Unchanged(old, "still different after Undo on a Home that wasn't arranged");
    }

    private static void HomeUnticked()
    {
        foreach (var on in new[] { true, false })
        {
            Arrange("game.ranking=1/1/1/S", on);
            Set(Mod, "IncomeEmails", "AskMe");
            var before = Settings();
            Paste(Code("SB1-PQO111MOG121S"));
            OnlyBox();
            Click("Apply");
            Same("Confirm", ValueOf("IncomeEmails"), "the option in the code");
            Set(Mod, "IncomeEmails", "AskMe");
            Unchanged(before, "changed without a tick");
        }

        // Not arranged now.
        Check(MyCode().Split('-').Length == 4, "a Home that isn't arranged is in the code");
        Check(MenuWindow.Current!.Page.Rows.OfType<ToggleRow>().All(r => r.Label != HomeRow), "a Home that isn't arranged can be added");
        Check(Shown().Contains("Your Home layout can't be added"), "the window doesn't say why Home can't be added");

        Arrange("game.ranking=1/1/1/S");
        Check(MyCode().Contains("-PQK111S-"), "Home isn't in the code from the start");
        MenuWindow.Current!.Page.Rows.OfType<ToggleRow>().Single(r => r.Label == HomeRow).Set(false);
        ModMenu.Refresh();
        Click("Copy");
        Same(4, GUIUtility.systemCopyBuffer.Split('-').Length, "parts of a code without Home");

        Paste(Code("-PZZ111SQO121M", list: 7));
        Check(Shown().Contains("1 panel is newer than your Quality"), "the window doesn't say that a panel was left out");
        OnlyBox().isOn = true;
        Click("Apply");
        Same("game.organization=1/2/1/M", ValueOf("Layout"), "the layout without the unknown panel");
    }

    private static void HomeOptions()
    {
        // Without the tick nothing about Home changes, with a layout in the code and without one.
        foreach (var (on, options) in new[] { (true, "SB1OA0OB0OJ1"), (false, "SB1OJ1"), (true, "SB1OA0OJ1-PQO111M"), (false, "SB1OJ1-PQO111M") })
        {
            Arrange("game.ranking=1/1/1/S");
            Set(Mod, "Home:Enabled", on);
            var old = Settings();
            Paste(Code(options));
            OnlyBox();
            Click("Apply");
            Same("Confirm", ValueOf("IncomeEmails"), $"the ordinary option of {options}");
            Set(Mod, "IncomeEmails", "AskMe");
            Unchanged(old, $"changed by {options} without a tick");
        }

        var before = Settings(); // Extra panels is off now.
        Paste(Code("OJ1"));
        Check(Shown().Contains("Use their Home options"), "a code without a layout has no tick for its Home options");
        OnlyBox().isOn = true;
        Click("Apply");
        var after = Settings();
        foreach (var (key, value) in new[] { ("Enabled", "true"), ("RankingGraph", "Points"), ("Arranged", "true"), ("Layout", "game.ranking=1/1/1/S") }) Same(value, after[$"Home: {key}"], $"{key} after a tick");
        Click(UndoRow);
        Unchanged(before, "still different after Undo");

        Paste(Code("OA0OJ1-PQO111M"));
        OnlyBox().isOn = true;
        Click("Apply");
        after = Settings();
        foreach (var (key, value) in new[] { ("Enabled", "true"), ("RankingGraph", "Points"), ("Layout", "game.organization=1/1/1/M") }) Same(value, after[$"Home: {key}"], $"{key} after a tick with a layout");
    }

    private static void HiddenPanels()
    {
        const string mod = "test.hidden", title = "Hidden panel", gone = "gone.mod.panel";
        HomePanels.Add(mod, "panel", title, HomeColumn.Left, new[] { HomeSize.Small }, () => false, (panel, _) => panel.Note("Here"));
        try
        {
            foreach (var (on, arranged) in new[] { (false, true), (true, false), (true, true) })
            {
                Arrange($"game.organization=1/1/1/M, {mod}.panel=1/1/3/S, {gone}=1/1/4/S", arranged);
                Set(Mod, "Home:Enabled", on);
                Paste(Code("-PQO111M"));
                Check(Shown().Contains($"in a free place if theirs is taken: {title}, {gone}"), "the window doesn't name the hidden panels");
                OnlyBox().isOn = true;
                Click("Apply");
                Same($"game.organization=1/1/1/M, {mod}.panel=1/1/3/S, {gone}=1/1/4/S", ValueOf("Layout"), $"the layout with hidden panels, Extra panels {on}, arranged {arranged}");
            }

            Arrange($"{gone}=2/1/1/L");
            Paste(Code("-PQF111SOB121SOG131SOT211SOE221SOF231S"));
            Check(Shown().Contains($"there is no room for these: {gone}"), "the window doesn't say that the hidden panel has no room");
        }
        finally
        {
            HomePanels.All.RemoveAll(e => e.ModId == mod);
            HomePanels.Refresh();
        }
    }

    private static void Defer()
    {
        var rows = ModMenu.Page(Mod, "Quality").SubPage("Skip day").Rows.OfType<ChoiceRow>().Where(r => r.IsVisible).ToList();
        foreach (var (label, id) in new[] { ("Psychological help", "SE"), ("Renewal requests", "NA"), ("Transfer requests", "ST"), ("Short starting five", "SQ"), ("Inactive starters", "SR"), ("Office complaints", "BA") })
        {
            var offers = rows.Single(r => r.Label == label).Choices.Contains("Defer the decision");
            Same(offers ? "Fine" : "Damaged", $"{Read<object>(Ask("ShareCode", "Read", Code($"{id}2"))!, "Result")}", $"the answer to a code that defers {label}");
        }
    }

    private static void HomeOfOtherMods()
    {
        const string mod = "test.other", title = "Panel of another mod";
        HomePanels.Add(mod, "panel", title, HomeColumn.Left, new[] { HomeSize.Small, HomeSize.Large }, () => true, (panel, _) => panel.Note("Here"));
        try
        {
            Arrange($"game.organization=1/1/1/M, {mod}.panel=1/1/3/S");
            var code = MyCode();
            Check(code.Contains("-PQO111M-") && Shown().Contains($"from other mods: {title}"), "the window doesn't say what is left out");

            Paste(Code("-PQO111MOB113S"));
            Check(Shown().Contains($"in a free place if theirs is taken: {title}"), "the window doesn't say that the panel stays");
            OnlyBox().isOn = true;
            Click("Apply");
            Same($"game.organization=1/1/1/M, eskimodev.quality.season=1/1/3/S, {mod}.panel=1/1/4/S", ValueOf("Layout"), "the layout with the other panel in a free place");

            Arrange($"scroll, {mod}.panel=1/1/1/S");
            Paste(Code("-SQO11MOB21S"));
            OnlyBox().isOn = true;
            Click("Apply");
            Same($"scroll, game.organization=1/1/1/M, eskimodev.quality.season=1/2/1/S, {mod}.panel=1/1/3/S", ValueOf("Layout"), "the layout with the other panel at the end of its column");

            // One small panel in every column leaves no room for a large one.
            Arrange($"{mod}.panel=2/1/1/L");
            Paste(Code("-PQF111SOB121SOG131SOT211SOE221SOF231S"));
            Check(Shown().Contains($"there is no room for these: {title}"), "the window doesn't say that the panel has no room");
            OnlyBox().isOn = true;
            Click("Apply");
            Check(!ValueOf("Layout").Contains(mod), "the panel without room is in the layout");
            Click(UndoRow);
            Same($"{mod}.panel=2/1/1/L", ValueOf("Layout"), "the layout after Undo");
        }
        finally
        {
            HomePanels.All.RemoveAll(e => e.ModId == mod);
            HomePanels.Refresh();
        }
    }
}
