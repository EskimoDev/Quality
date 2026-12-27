using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using UnityEngine;

namespace Quality;

/// <summary>The page with the ready-made modes and the share code. Nothing changes before the player has seen it in a list and pressed Apply.</summary>
internal sealed class Modes
{
    /// <param name="Column">Its place in <see cref="Option.Sets"/>, or null for Recommended, which has the defaults.</param>
    private sealed record Mode(string Name, string Line, int? Column);

    /// <summary>One option with the value it would get.</summary>
    private sealed record Change(Option Option, long To);

    private const int Off = 0, SkipDay = 2, Max = 3;

    private static readonly Mode[] All =
    {
        new(Mark("Off"), Mark("The game almost as it comes. This menu stays."), Off),
        new(Mark("Minimal"), Mark("Faster pages, fixes and warnings."), 1),
        new(Mark("Skip-day"), Mark("Minimal, and free answers are given for you. Answers you chose stay."), SkipDay),
        new(Mark("Recommended"), Mark("How Quality starts. Nothing is answered for you."), null),
        new(Mark("Max"), Mark("Everything on, but no cheats or paid answers. Answers you chose stay."), Max),
    };

    // The panels that wait in the bar of Edit Home on a Home the player arranged.
    private static readonly string[] Panels = { "OB", "OC", "OE", "OF", "OG", "OH", "OI", "OL", "OS", "OT" };

    private readonly ConfigFile _file;
    private readonly ConfigEntry<string> _undo;
    private readonly Action _applied;
    private readonly MenuPage _page = ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Modes"));
    private bool _withMoney, _withCheats, _withHome, _copied;

    /// <param name="applied">Runs after many options have changed at once, for what the menu only does when its page closes.</param>
    internal Modes(ConfigFile file, Action applied)
    {
        (_file, _applied) = (file, applied);
        _undo = file.Bind("Start", "ModesUndo", "", "The options from before the last mode or code. Empty when there is nothing to undo.");
        _page.Header(T("Modes")).OnOpened(Fill).Status(() => T("You see every change before it happens."));
    }

    private void Fill()
    {
        _page.Clear().Header(T("Modes"));
        var found = false;
        foreach (var mode in All)
        {
            var count = ChangesOf(mode).Count + (ClearsMaps(mode) ? 1 : 0);
            if (count == 0) _page.Line(T(mode.Name), T("In use"), T(mode.Line));
            else _page.Button(T(mode.Name), T("Choose"), () => Confirm(mode), $"{T(mode.Line)} {T(count, "1 option changes.", $"{count} options change.")}");
            found |= count == 0;
        }
        if (!found) _page.Note(T("Custom: your options match none of these."));
        if (ReadUndo() is { Count: > 0 } before)
            _page.Button(T("Take back the last mode or code"), T("Undo"), Undo, before is [MapsHere] ? T("Only the automatic maps of one career are left. Open that career, then press Undo.") : T(before.Count,"Puts 1 option back to what it was.", $"Puts {before.Count} options back to what they were."));
        _page.Header(T("Share with friends"))
            .Button(T("Make a code from my options"), T("Create a code"), Share)
            .Button(T("Use a code from a friend"), T("Paste a code"), Paste);
    }

    private void Back() => ModMenu.Open(_page);

    private static List<Change> ChangesOf(Mode mode) => OptionTable.All
        .Where(o => o.Sets[mode.Column ?? Max] != null && !(o.Keeps && mode.Column is SkipDay or Max && o.Now != o.Default))
        .Select(o => new Change(o, mode.Column is { } column ? o.Sets[column]!.Value : o.Default))
        .Where(IsChange).ToList();

    private static bool IsChange(Change change) => change.Option.Now != change.To;

    /// <summary>A career where the player switched the maps on doesn't follow the option, so Off has to switch them off there.</summary>
    private static bool ClearsMaps(Mode mode) => mode.Column == Off && TrainingAuto.MapsOnHere;

    // A mode

    private void Confirm(Mode mode)
    {
        var (changes, maps) = (ChangesOf(mode), ClearsMaps(mode));
        var count = changes.Count + (maps ? 1 : 0);
        var window = ModMenu.Window(Plugin.Id, T($"Change to {T(mode.Name)}"))
            .Note(T(count, "1 option changes. Everything else stays as it is, also the keys you chose and your Home layout.", $"{count} options change. Everything else stays as it is, also the keys you chose and your Home layout."))
            .Panel(panel =>
            {
                Table(panel, changes, T(mode.Name));
                if (maps) panel.Row(new Cell[] { new(T("Training"), Tone.Soft), T("Automatic maps in this career"), new(T("On"), Tone.Soft), T("Off") });
            });
        AddNotes(window, changes);
        ModMenu.Open(window
            .Status(() => T("You can undo this on the Modes page."))
            .WindowAction(T("Apply"), () =>
            {
                if (changes.Any(c => c.Option.Id == QualityPlus.Option)) QualityPlus.ConfirmMode(false, () => Apply(changes, maps), Back);
                else Apply(changes, maps);
            }, () => true)
            .LastButton(T("Cancel"), Back));
    }

    private static void Table(Panel panel, IEnumerable<Change> changes, string after)
    {
        panel.Table(new(T("Page"), 130f), new(T("Option")) { FitText = true }, new(T("Now"), 260f) { FitText = true }, new(after, 260f) { FitText = true });
        foreach (var (option, to) in changes)
            panel.Row(new Cell[] { new(T(option.Page), Tone.Soft), option.Title, new(option.NowText, Tone.Soft), After(option, to) });
    }

    private static Cell After(Option option, long to) => new(option.Say(to) ?? "", to != option.Default ? Tone.Good : Tone.Normal);

    private void AddNotes(MenuPage window, List<Change> changes)
    {
        if (changes.Any(c => c.Option.Id == "PI")) window.Note(T("Skip the intro counts from the next start of the game."));
        // Without a layout of their own, new panels go on Home at once.
        if (_file["Home", "Arranged"].BoxedValue is true && HasLayout && changes.Any(c => c.To == 1 && Panels.Contains(c.Option.Id)))
            window.Note(T("You arrange Home yourself, so new panels wait in the bar of Edit Home."));
    }

    // Writing and taking back

    /// <param name="layout">A new Home layout as the setting has it, or null to leave Home alone.</param>
    private void Apply(IReadOnlyCollection<Change> changes, bool maps, string? layout = null)
    {
        var (arranged, places) = (_file["Home", "Arranged"], _file["Home", "Layout"]);
        var id = Guid.NewGuid().ToString("N");
        // The old values as the settings file has them, also those a player typed in there. Escaped, because an amount can be any text.
        var before = string.Join(";", changes.Select(c => $"{c.Option.Id}={Uri.EscapeDataString(c.Option.Entry.GetSerializedValue())}").Prepend(id));
        if (layout != null) before += $";{HomeHere}{Uri.EscapeDataString($"{arranged.GetSerializedValue()}|{places.GetSerializedValue()}")}";
        AtOnce(() =>
        {
            foreach (var (option, to) in changes) option.Entry.BoxedValue = option.Write(to);
            if (layout != null) (places.BoxedValue, arranged.BoxedValue) = (layout, true);
            if (maps) TrainingAuto.ClearMaps(id);
            _undo.Value = maps ? before + ";" + MapsHere : before;
        });
        Back();
    }

    private const string MapsHere = "maps=", HomeHere = "home=";

    private void Undo()
    {
        var before = ReadUndo();
        if (before.FirstOrDefault(p => p.StartsWith(QualityPlus.Option + "=")) is { } plus
            && bool.TryParse(Uri.UnescapeDataString(plus[3..]), out var on))
            QualityPlus.ConfirmMode(on, () => Restore(before), Back);
        else Restore(before);
    }

    private void Restore(List<string> before)
    {
        var id = _undo.Value.Split(';')[0];
        AtOnce(() =>
        {
            var left = "";
            foreach (var part in before)
            {
                var at = part.IndexOf('=');
                if (part == MapsHere)
                {
                    // Only possible in the career they belong to, so this part waits for it.
                    if (!TrainingAuto.RestoreMaps(id)) left = $"{id};{MapsHere}";
                }
                else if (part.StartsWith(HomeHere, StringComparison.Ordinal) && Uri.UnescapeDataString(part[(at + 1)..]).Split('|', 2) is { Length: 2 } home)
                {
                    _file["Home", "Layout"].SetSerializedValue(home[1]);
                    _file["Home", "Arranged"].SetSerializedValue(home[0]);
                }
                else if (OptionTable.All.FirstOrDefault(o => o.Id == part[..at]) is { } option) option.Entry.SetSerializedValue(Uri.UnescapeDataString(part[(at + 1)..]));
            }
            _undo.Value = left;
        });
        Fill();
    }

    private List<string> ReadUndo() => _undo.Value.Split(';').Skip(1).Where(part => part.Contains('=')).ToList();

    /// <summary>Everything that shows an option hears of each change, as it does from the menu. Only the file is written once, and Home drawn once.</summary>
    private void AtOnce(Action write)
    {
        var saves = _file.SaveOnConfigSet;
        _file.SaveOnConfigSet = false;
        try { HomePanels.RefreshOnce(write); }
        finally { _file.SaveOnConfigSet = saves; }
        try { if (saves) _file.Save(); }
        catch (Exception e) { Plugin.Logger.LogError($"The settings could not be saved. They count until the game closes. {e}"); }
        _applied();
        GameParts.Refresh();
        DayAdvance.Refresh();
    }

    // Making a code

    private bool ArrangesHome => _file["Home", "Enabled"].BoxedValue is true && _file["Home", "Arranged"].BoxedValue is true;

    private bool HasLayout => !string.IsNullOrWhiteSpace((string)_file["Home", "Layout"].BoxedValue);

    /// <summary>Which panels are on Home depends on the open career until the player has a layout of their own.</summary>
    private bool KnowsHome => GlobalValues.DataTeam != null || ArrangesHome && HasLayout;

    private void Share()
    {
        (_withMoney, _withCheats, _withHome) = (false, false, true);
        var window = ModMenu.Window(Plugin.Id, T("Share your options"));
        FillShare(window);
        ModMenu.Open(window);
    }

    private void FillShare(MenuPage window)
    {
        _copied = false;
        var options = ShareCode.Changed(_withMoney, _withCheats);
        var home = _withHome && ArrangesHome && KnowsHome ? SharedHome.Now() : null;
        var code = ShareCode.Write(options, home);
        window.Clear()
            .Note(T("Send this code to a friend. They see every change before anything happens."))
            .Note(code)
            .Toggle(T("Add answers that cost money, sign, sell or delete"), () => _withMoney, on => { _withMoney = on; FillShare(window); }, Count(OptionGroup.Money))
            .Toggle(T("Add cheats"), () => _withCheats, on => { _withCheats = on; FillShare(window); }, Count(OptionGroup.Cheat));
        if (!ArrangesHome) window.Note(T("Your Home layout can't be added while \"Arrange Home yourself\" is off."));
        else if (!KnowsHome) window.Note(T("Open a career first to add your Home layout."));
        else window.Toggle(T("Add your Home layout"), () => _withHome, on => { _withHome = on; FillShare(window); }, LeftOut());
        window.Header(T("In the code"))
            .Panel(panel =>
            {
                panel.Table(new(""), new("", 200f, Right: true));
                foreach (var page in options.GroupBy(o => o.Page)) panel.Row(new Cell[] { T(page.Key), new(T(page.Count(), "1 option", $"{page.Count()} options"), Tone.Soft) });
                if (home != null) panel.Row(new Cell[] { T("Home layout"), new(PanelCount(home), Tone.Soft) });
                panel.Note(T("Only options that you changed. The rest is as Quality starts."));
            })
            .Header(T("Not in the code"))
            .Note(T("Not in the code: Quality Plus. It changes how a career plays, so everyone chooses it alone."))
            .Note(T("Your name, your club and your careers. Saved players and scout wishes. Page hotkeys, Style and the budgets that stop a skip. Options of other mods."))
            .Status(() => _copied ? T("Copied. You can paste it now.") : "")
            .WindowAction(T("Copy"), () => { GUIUtility.systemCopyBuffer = code; _copied = true; }, () => true);

        static string Count(OptionGroup group)
        {
            var names = ShareCode.Changed(true, true).Where(o => o.Group == group && o.Under == null).Select(o => o.Title).ToList();
            return names.Count == 0 ? T("You have none.") : T($"You have {names.Count}: {string.Join(", ", names)}. Your friend has to tick them too.");
        }

        static string LeftOut()
        {
            var names = NamesOf(SharedHome.OfOtherMods());
            return names == "" ? T("Which panels you have, where they are and how large.") : T($"Which panels you have, where they are and how large. Left out, because they are from other mods: {names}.");
        }
    }

    /// <summary>A panel whose mod isn't there now has no title, so its id has to do.</summary>
    private static string NamesOf(IEnumerable<HomePlace> panels) => string.Join(", ", panels.Select(p => p.Title != "" ? p.Title : p.Id));
    private static string PanelCount(SharedHome home) => T(home.Spots.Count, "1 panel", $"{home.Spots.Count} panels");

    // Using a code

    private void Paste()
    {
        var code = ShareCode.Read(GUIUtility.systemCopyBuffer);
        if (code.Result == ShareCode.Result.Fine) Confirm(code);
        else Refuse(code.Result);
    }

    private void Refuse(ShareCode.Result result)
    {
        var window = result == ShareCode.Result.Newer
            ? ModMenu.Window(Plugin.Id, T("This code needs a newer Quality")).Choices(380f)
                .Note(T($"Your friend has a newer version than you. You have {QualityLib.Plugin.Version}. Nothing was changed."))
                .Button(T("Update Quality, then paste the code again"), T("Paste again"), Paste, T("Your options are kept when you update."))
            : ModMenu.Window(Plugin.Id, T("This code is damaged")).Choices(380f)
                .Note(T("A letter is missing or wrong. Often only part of the code was copied. Nothing was changed."))
                .Button(T("Copy the whole code and try again"), T("Paste again"), Paste, T("It starts with QUALITY."));
        ModMenu.Open(window);
    }

    private void Confirm(ShareCode.Reading code)
    {
        // The sender had the default for whatever isn't in the code, unless their version didn't have the option yet.
        long To(Option option) => code.Values.TryGetValue(option.Id, out var value) ? value : code.Knows(option) ? option.Default : option.Now ?? option.Default;
        List<Change> Of(OptionGroup group) => OptionTable.All.Where(o => o.Group == group).Select(o => new Change(o, To(o))).ToList();

        // Everything about Home has a tick of its own. What the layout needs is on, whatever the code says about the same options.
        var needed = code.Home?.Options() ?? new List<Option>();
        var home = Of(OptionGroup.Ordinary).Where(c => c.Option.Page == "Home").Select(c => needed.Contains(c.Option) ? c with { To = 1 } : c).Where(IsChange).ToList();
        var ordinary = Of(OptionGroup.Ordinary).Where(c => c.Option.Page != "Home" && IsChange(c)).ToList();
        // An answer goes with its limits, but only with those that do something.
        var money = Of(OptionGroup.Money);
        var answers = money.Where(c => c.Option.Under == null)
            .Select(answer => (Answer: answer, Limits: money.Where(l => BelongsTo(l.Option, answer.Option.Id) && Counts(l.Option)).ToList()))
            .Where(a => IsChange(a.Answer) || a.Limits.Any(IsChange)).ToList();
        var cheats = Of(OptionGroup.Cheat).Where(c => code.Values.ContainsKey(c.Option.Id) && IsChange(c)).ToList();
        var ticked = new HashSet<string>();

        var window = ModMenu.Window(Plugin.Id, T("Code from a friend")).Note(code.Text);
        if (code.Unknown > 0) window.Note(T(code.Unknown, "1 option is newer than your Quality and was left out.", $"{code.Unknown} options are newer than your Quality and were left out."));
        window.Header(ordinary.Count == 0 ? T("No option changes by itself") : T(ordinary.Count, "1 option changes", $"{ordinary.Count} options change"));
        if (ordinary.Count > 0) window.Panel(panel => Table(panel, ordinary, T("From the code")));
        AddNotes(window, ordinary);
        if (answers.Count > 0)
            window.Header(T("Only if you tick them: these spend money, sign, sell or delete")).Panel(panel =>
            {
                TickTable(panel);
                foreach (var (answer, limits) in answers)
                {
                    Tick(panel, answer);
                    foreach (var (option, to) in limits) panel.Row(new Cell[] { "", "", new(T(option.Name), Tone.Soft), new(option.NowText, Tone.Soft), After(option, to) });
                }
            });
        if (cheats.Count > 0)
            window.Header(T("Only if you tick them: cheats")).Note(T("The others only work while Cheats is on.")).Note(T("Money, skill, morale and fitness changes are saved in your career and can't be undone.")).Panel(panel =>
            {
                TickTable(panel);
                foreach (var cheat in cheats) Tick(panel, cheat);
            });

        var takesHome = false;
        string? layout = null;
        if (code.Home != null || home.Count > 0)
        {
            window.Header(T("Only if you tick it: their Home"));
            if (code.Home is not { } theirs)
            {
                window.Note(T("Without the tick, your Home stays as it is."));
                AddNotes(window, home);
                TickHome(T("Use their Home options"), T(home.Count, "1 option", $"{home.Count} options"), "");
            }
            else if (KnowsHome) AddHome(theirs);
            else window.Note(T("Open a career first to use their Home layout."));
        }

        ModMenu.Open(window
            .Status(() => T("Nothing changes until you press Apply. You can undo it on the Modes page."))
            .WindowAction(T("Apply"), () => Apply(Chosen(), maps: false, takesHome ? layout : null), () => takesHome || Chosen().Count > 0)
            .LastButton(T("Cancel"), Back));

        void AddHome(SharedHome theirs)
        {
            var others = SharedHome.OfOtherMods();
            (layout, var lost) = theirs.With(others);
            var (kept, gone) = (NamesOf(others.Except(lost)), NamesOf(lost));
            window.Note(T("Replaces your own arrangement of Home and switches on the panels it needs. Without the tick, your Home stays as it is."));
            if (kept != "") window.Note(T($"From other mods, these stay on Home, in a free place if theirs is taken: {kept}."));
            if (gone != "") window.Note(T($"From other mods, there is no room for these: {gone}. They wait in the bar of Edit Home."));
            if (theirs.Unknown > 0) window.Note(T(theirs.Unknown, "1 panel is newer than your Quality and was left out.", $"{theirs.Unknown} panels are newer than your Quality and were left out."));
            TickHome(T("Use their Home layout"), PanelCount(theirs), theirs.Scrolls ? T("Columns scroll") : T("One screen"));
        }

        void TickHome(string label, string count, string kind)
        {
            window.Panel(panel => panel.Table(new("", 42f), new(""), new("", 200f, Right: true), new("", 200f, Right: true))
                .CheckRow(() => new Cell[] { label, new(count, Tone.Soft), new(kind, Tone.Soft) }, () => takesHome, on => takesHome = on));
            if (home.Count > 0) window.Panel(panel => Table(panel, home, T("From the code")));
        }

        List<Change> Chosen() => ordinary.Concat(takesHome ? home : new List<Change>()).Concat(Ticked()).ToList();

        IEnumerable<Change> Ticked() => answers.Where(a => ticked.Contains(a.Answer.Option.Id)).SelectMany(a => a.Limits.Prepend(a.Answer)).Where(IsChange)
            .Concat(cheats.Where(c => ticked.Contains(c.Option.Id)));

        static Option? Above(Option option) => option.Under is { } under ? OptionTable.All.First(o => o.Id == under.Id) : null;
        static bool BelongsTo(Option option, string answer) => Above(option) is { } above && (above.Id == answer || BelongsTo(above, answer));
        bool Counts(Option option) => option.Under is not { } under || Above(option) is { } above && Counts(above) && (under.Value == OptionTable.NotFirst ? To(above) != 0 : To(above) == under.Value);

        static void TickTable(Panel panel) => panel.Table(new("", 42f), new(T("Page"), 130f), new(T("Option")) { FitText = true }, new(T("Now"), 250f) { FitText = true }, new(T("From the code"), 250f) { FitText = true });
        void Tick(Panel panel, Change change)
        {
            var id = change.Option.Id;
            panel.CheckRow(() => new Cell[] { new(T(change.Option.Page), Tone.Soft), change.Option.Title, new(change.Option.NowText, Tone.Soft), After(change.Option, change.To) },
                () => ticked.Contains(id), on => { if (on) ticked.Add(id); else ticked.Remove(id); });
        }
    }
}
