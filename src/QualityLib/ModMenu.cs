using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;

namespace QualityLib;

/// <summary>
/// A shared options menu, opened from "Quality" on the game's Settings page. Mods are listed on the left, each with its own page and, if it wants, sub-pages.
/// <code>
/// ModMenu.Page(MyPlugin.Id, "My mod")
///     .Header("Matches")
///     .Choice("Speed", speedEntry)
///     .Toggle("Show scores", scoresEntry, "Shown above the map.")
///     .Slider("Volume", volumeEntry, 0, 100);
/// </code>
/// Changes follow the mod's BepInEx saving setting. Sliders wait until the page closes to save.
/// </summary>
public static class ModMenu
{
    internal static readonly List<MenuPage> Pages = new();

    /// <summary>Gets this mod's page, creating it the first time. Call it from your plugin's Load.</summary>
    public static MenuPage Page(string modId, string title)
    {
        var page = Pages.Find(p => p.ModId == modId);
        if (page == null) Pages.Add(page = new MenuPage(modId, title, null));
        return page;
    }

    /// <summary>A separate entry on the left that uses the translations of an existing plugin.</summary>
    public static MenuPage Page(string modId, string title, string translationsFrom)
    {
        var page = Page(modId, title);
        page.Texts = Translations.Of(translationsFrom);
        return page;
    }

    /// <summary>True while the options menu is on screen.</summary>
    public static bool IsOpen => MenuWindow.Current != null;

    /// <summary>Opens the menu over whatever is on screen, on this page or the last one used.</summary>
    public static void Open(MenuPage? page = null)
    {
        if (page == null && Pages.Count == 0) return;
        Ui.Safely("opening the menu", () =>
        {
            Close();
            Ui.Safely("the mod order page", ModOrder.Refresh); // Mods may have named their page since.
            if (!IsOpen) new MenuWindow(page); // OnClosed may already have opened another window.
        });
    }

    /// <summary>
    /// Makes a window of your own. It takes the same rows as an options page, but isn't listed in the menu. Keep it, and show it with
    /// <see cref="Open"/>. Use <see cref="MenuPage.Clear"/> to fill it again each time.
    /// </summary>
    public static MenuPage Window(string modId, string title) => new(modId, title, null) { IsWindow = true };

    /// <summary>Draws the open page or window again, after you have changed its rows or what they show.</summary>
    public static void Refresh() => MenuWindow.Current?.Redraw();

    internal static void Restyle()
    {
        if (MenuWindow.Current is { } open) Open(open.Page);
    }

    public static void Close() => MenuWindow.Current?.Close();
}

/// <summary>A page of options. Rows appear in the order they are added.</summary>
public sealed class MenuPage
{
    internal readonly List<MenuRow> Rows = new();
    internal readonly HashSet<ConfigFile> Files = new();
    internal Action? Opened, Changed, Closed, Reset;
    internal Action<Action>? AskReset;
    internal Translations? Texts;
    internal string Say(string text) => (Texts ?? Parent?.Texts ?? Translations.Of(ModId)).Text(text);
    internal Func<(string Text, Tone? Tone)>? StatusText;
    internal (string Caption, Action Run, Func<bool> Enabled)? FooterAction;
    internal (string Caption, Action Run)? Last;

    internal readonly List<MenuPage> SubPages = new();
    internal readonly MenuPage? Parent;
    private Func<bool>? _onlyIf;

    internal MenuPage(string modId, string title, MenuPage? parent) => (ModId, Title, Parent) = (modId, title, parent);

    public string ModId { get; }
    public string Title { get; }
    internal bool IsWindow { get; init; }
    internal float WindowHeight { get; private set; }
    internal bool IsChoice { get; private set; }
    internal bool HasClose { get; private set; } = true;

    /// <summary>Makes a window of your own a question with a few buttons: lower, and with each button beside the middle of its text.</summary>
    /// <param name="height">From 300 to 820, which is the height of any other window.</param>
    /// <param name="close">False leaves out the Close button, so that nobody presses it by habit. The cross and Escape still close it. The System style has no cross, so it always shows the button.</param>
    public MenuPage Choices(float height, bool close = true)
    {
        if (!IsWindow) throw new InvalidOperationException("Only a window can be a question.");
        (WindowHeight, IsChoice, HasClose) = (height, true, close);
        return this;
    }

    /// <summary>
    /// Gets a sub-page, creating it the first time. Sub-pages are listed under this page while it is open.
    /// If this page has no rows of its own, opening it goes straight to its first sub-page.
    /// </summary>
    public MenuPage SubPage(string title)
    {
        if (Parent != null || IsWindow) throw new InvalidOperationException("Only a mod's main page can have sub-pages.");
        var page = SubPages.Find(p => p.Title == title);
        if (page == null) SubPages.Add(page = new MenuPage(ModId, title, this));
        return page;
    }

    /// <summary>Rows that are only shown while a condition holds. It is checked again after every change on the page.</summary>
    public MenuPage Group(Func<bool> visible, Action<MenuPage> addRows)
    {
        if (_onlyIf != null) throw new InvalidOperationException("Groups cannot be placed inside each other.");
        _onlyIf = visible;
        try { addRows(this); }
        finally { _onlyIf = null; }
        return this;
    }

    /// <summary>A picture from your mod's DLL, aligned with the text. A missing picture takes no space.</summary>
    public MenuPage Picture(Assembly from, string name, float height) => Add(new PictureRow(from, name, height));

    /// <summary>A section heading.</summary>
    public MenuPage Header(string text) => Add(new HeaderRow(text));

    /// <summary>A line of explanation. Long text wraps.</summary>
    public MenuPage Note(string text) => Add(new NoteRow(() => text));

    /// <summary>A line of text that is read again each time the page is drawn.</summary>
    public MenuPage Note(Func<string> text) => Add(new NoteRow(text));

    /// <summary>Text shown letter for letter. In a note, parts of a log such as "&lt;b&gt;" or "\n" would change how it looks.</summary>
    internal MenuPage PlainText(string text) => Add(new NoteRow(() => text, IsPlain: true));

    /// <summary>Says why a feature is off, only while the other mod is running. It is a group of its own, so it can't be placed inside another.</summary>
    public MenuPage OffWhile(Conflict conflict) => Group(() => conflict.IsActive, page => page.Note(() => conflict.Say(ModId)));

    /// <summary>A fact with its value on the right, such as a result or an amount.</summary>
    /// <param name="good">False shows the value as bad news, such as a loss.</param>
    public MenuPage Line(string label, string value, string help = "", bool good = true) => Add(new LineRow(label, help, value, good));

    /// <summary>Removes every row, so you can add new ones. If the page is open, call <see cref="ModMenu.Refresh"/> afterwards.</summary>
    public MenuPage Clear()
    {
        Rows.Clear();
        Settings.Clear();
        Files.Clear();
        return this;
    }

    /// <summary>A list to pick one value from. Uses the setting's own acceptable values, or every value of an enum.</summary>
    /// <param name="name">Turns a value into the text shown. Defaults to its name.</param>
    public MenuPage Choice<T>(string label, ConfigEntry<T> setting, Func<T, string>? name = null, string help = "") where T : IEquatable<T> =>
        AddChoice(label, setting, (setting.Description.AcceptableValues as AcceptableValueList<T>)?.AcceptableValues
            ?? throw new ArgumentException($"{setting.Definition.Key} needs an AcceptableValueList.", nameof(setting)), name, help);

    /// <inheritdoc cref="Choice{T}(string, ConfigEntry{T}, Func{T, string}, string)"/>
    public MenuPage EnumChoice<T>(string label, ConfigEntry<T> setting, Func<T, string>? name = null, string help = "") where T : struct, Enum =>
        AddChoice(label, setting, Enum.GetValues<T>(), name, help);

    private MenuPage AddChoice<T>(string label, ConfigEntry<T> setting, T[] values, Func<T, string>? name, string help)
    {
        var comparer = EqualityComparer<T>.Default;
        return Choice(label, values.Select(v => name?.Invoke(v) ?? v?.ToString() ?? "").ToArray(),
            () => Array.FindIndex(values, v => comparer.Equals(v, setting.Value)), i => setting.Value = values[i], help,
            Array.FindIndex(values, v => comparer.Equals(v, (T)setting.DefaultValue))).Uses(setting);
    }

    /// <summary>A list to pick from that you store yourself.</summary>
    /// <param name="quiet">Index of the choice shown in the usual text colour, normally the default, so that any other choice is highlighted. Leave it out to highlight nothing.</param>
    public MenuPage Choice(string label, IReadOnlyList<string> choices, Func<int> get, Action<int> set, string help = "", int quiet = -1) =>
        Add(new ChoiceRow(label, help, choices, get, set, quiet));

    /// <summary>
    /// Lets "Reset page" put these settings back too. Rows that are given a setting do that by themselves; use this for settings you change in
    /// code of your own, such as in the row above.
    /// </summary>
    public MenuPage Resets(params ConfigEntryBase[] settings)
    {
        foreach (var setting in settings) Uses(setting);
        return this;
    }

    /// <summary>Runs after "Reset page" has put the settings back, for something you don't keep in a setting. The page needs at least one setting.</summary>
    public MenuPage OnReset(Action run)
    {
        Reset += run;
        return this;
    }

    /// <summary>Ask before Reset page. Call the supplied action only if the player agrees.</summary>
    public MenuPage ConfirmReset(Action<Action> ask)
    {
        AskReset = ask;
        return this;
    }

    /// <summary>An on/off switch.</summary>
    public MenuPage Toggle(string label, ConfigEntry<bool> setting, string help = "") =>
        Add(new ToggleRow(label, help, () => setting.Value, v => setting.Value = v)).Uses(setting);

    /// <summary>An on/off switch whose value you store yourself.</summary>
    public MenuPage Toggle(string label, Func<bool> get, Action<bool> set, string help = "") => Add(new ToggleRow(label, help, get, set));

    /// <summary>A slider for whole numbers.</summary>
    /// <param name="show">Turns the value into the text shown beside the slider, such as v => $"{v}%".</param>
    public MenuPage Slider(string label, ConfigEntry<int> setting, int min, int max, Func<int, string>? show = null, string help = "") =>
        Add(new SliderRow(label, help, min, max, true, () => setting.Value, v => setting.Value = (int)Math.Round(v),
            v => show?.Invoke((int)Math.Round(v)) ?? Math.Round(v).ToString(Translations.Culture))).Uses(setting);

    /// <summary>A slider for decimal numbers.</summary>
    public MenuPage Slider(string label, ConfigEntry<float> setting, float min, float max, Func<float, string>? show = null, string help = "") =>
        Add(new SliderRow(label, help, min, max, false, () => setting.Value, v => setting.Value = v,
            v => show?.Invoke(v) ?? v.ToString("0.##", Translations.Culture))).Uses(setting);

    /// <summary>A text box. Saved when the player presses Enter or clicks elsewhere.</summary>
    public MenuPage Text(string label, ConfigEntry<string> setting, string help = "") =>
        Text(label, () => setting.Value, v => setting.Value = v, help).Uses(setting);

    /// <summary>A text box whose value you store yourself.</summary>
    public MenuPage Text(string label, Func<string> get, Action<string> set, string help = "") =>
        Add(new TextRow(label, help, get, set));

    /// <summary>Rows for a <see cref="QualityLib.OnlyIf{T}"/>: what to look at, above or below, and the amount. The last two only show when they are needed.</summary>
    /// <param name="shown">When to show it at all, usually while the answer it belongs to is chosen.</param>
    public MenuPage OnlyIf<T>(string label, OnlyIf<T> condition, Func<bool> shown, string help = "") => this
        .Group(shown, page => page.AddChoice(label, condition.Fact, condition.Choices, null, help))
        .Group(() => shown() && condition.IsSet, page => page
            // Translators: two rows below each other, such as "is: At least" and "this amount: 200K", after a row such as "Accept only if: Wage budget"
            .Choice(Words.T("   is"), new[] { Words.T("At least"), Words.T("At most") }, () => condition.Above.Value ? 0 : 1, i => condition.Above.Value = i == 0)
            .Resets(condition.Above)
            // Translators: two rows below each other, such as "is: At least" and "this amount: 200K", after a row such as "Accept only if: Wage budget"
            .Text(Words.T("   this amount"), condition.Amount, Words.T("Such as 50000, 200K or 1.5M.")))
        .Group(() => shown() && !condition.IsReadable, page => page
            .Note(() => Conditions.Read(condition.Amount.Value) == null
                ? Words.T($"\"{condition.Amount.Value}\" isn't an amount Quality can read, so you will be asked every time.")
                : Words.T($"\"{condition.Fact.Value}\" isn't one of the choices, so you will be asked every time.")));

    /// <summary>A button that runs something.</summary>
    public MenuPage Button(string label, string caption, Action onClick, string help = "") => Add(new ButtonRow(label, help, caption, onClick));

    /// <summary>Tables, numbers, bars and graphs, over the full width of the page.</summary>
    /// <param name="draw">Fills the panel. Runs each time the page is drawn, so work out anything slow beforehand. After a change on the page only the check rows are read again.</param>
    public MenuPage Panel(Action<Panel> draw) => Add(new PanelRow(draw));

    /// <summary>A key the player can change by clicking it and pressing another. Backspace clears it. Use it with <see cref="Hotkeys.Register"/>.</summary>
    public MenuPage Key(string label, ConfigEntry<UnityEngine.KeyCode> setting, string help = "") =>
        Add(new KeyRow(label, help, () => setting.Value, key => setting.Value = key)).Uses(setting);

    /// <summary>
    /// Runs each time the player opens this page, before it is drawn. Fill the page again here if its rows depend on something that changes
    /// elsewhere. It doesn't run when an open page is only drawn again.
    /// </summary>
    public MenuPage OnOpened(Action run)
    {
        Opened += run;
        return this;
    }

    /// <summary>Runs after the player changes anything on this page.</summary>
    public MenuPage OnChanged(Action run)
    {
        Changed += run;
        return this;
    }

    /// <summary>Runs when the player leaves this page or closes the menu.</summary>
    public MenuPage OnClosed(Action run)
    {
        Closed += run;
        return this;
    }

    /// <summary>Text at the bottom of the window, such as the result of a button. It wraps and is read again after every change and click.</summary>
    public MenuPage Status(Func<string> text)
    {
        StatusText = () => (text(), null);
        return this;
    }

    /// <summary>Shows status text with a colour chosen each time it is read.</summary>
    public MenuPage StatusWithTone(Func<(string Text, Tone Tone)> status)
    {
        StatusText = () => status();
        return this;
    }

    /// <summary>Puts an action beside Close, where it stays visible while the window scrolls.</summary>
    public MenuPage WindowAction(string caption, Action run, Func<bool> enabled)
    {
        if (!IsWindow) throw new InvalidOperationException("Use a button row on an options page.");
        FooterAction = (caption, run, enabled);
        return this;
    }

    /// <summary>
    /// Gives the last button of a window something else to do than close it, such as "Cancel" that goes back to a page. The cross and Escape
    /// still close the window.
    /// </summary>
    public MenuPage LastButton(string caption, Action run)
    {
        if (!IsWindow) throw new InvalidOperationException("The last button of an options page is always Close.");
        Last = (caption, run);
        return this;
    }

    internal List<ConfigEntryBase> Settings { get; } = new();

    private MenuPage Uses(ConfigEntryBase setting)
    {
        Settings.Add(setting);
        Files.Add(setting.ConfigFile);
        return this;
    }

    private MenuPage Add(MenuRow row)
    {
        row.VisibleIf = _onlyIf;
        Rows.Add(row);
        return this;
    }
}

internal abstract record MenuRow
{
    internal Func<bool>? VisibleIf { get; set; }
    internal bool IsVisible
    {
        get
        {
            try { return VisibleIf?.Invoke() ?? true; }
            catch (Exception e)
            {
                // One mod's mistake must not take the whole page away.
                Plugin.Logger.LogError($"Could not check whether to show {this}: {e.Message}");
                return false;
            }
        }
    }
}

internal sealed record PictureRow(Assembly From, string Name, float Height) : MenuRow;
internal sealed record HeaderRow(string Text) : MenuRow;
internal sealed record NoteRow(Func<string> Text, bool IsPlain = false) : MenuRow;
internal sealed record PanelRow(Action<Panel> Draw) : MenuRow
{
    /// <param name="changed">Runs after a click on a button or check box in the panel.</param>
    internal Panel Show(UnityEngine.RectTransform content, float y, Action changed)
    {
        var box = Ui.Empty(content, "Panel");
        var width = content.sizeDelta.x;
        Ui.Place(box, 0f, y, width, 0f);
        var panel = new Panel(box, width, changed);
        try { Draw(panel); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not draw a panel in the menu: {e}");
            panel.Note(T("This part could not be drawn. The log has the details."));
        }
        Ui.SetHeight(box, panel.Height);
        return panel;
    }
}
internal abstract record ControlRow(string Label, string Help) : MenuRow;
internal sealed record ChoiceRow(string Label, string Help, IReadOnlyList<string> Choices, Func<int> Get, Action<int> Set, int Quiet) : ControlRow(Label, Help);
internal sealed record ToggleRow(string Label, string Help, Func<bool> Get, Action<bool> Set) : ControlRow(Label, Help);
internal sealed record SliderRow(string Label, string Help, float Min, float Max, bool Whole, Func<float> Get, Action<float> Set, Func<float, string> Show) : ControlRow(Label, Help);
internal sealed record TextRow(string Label, string Help, Func<string> Get, Action<string> Set) : ControlRow(Label, Help);
internal sealed record KeyRow(string Label, string Help, Func<UnityEngine.KeyCode> Get, Action<UnityEngine.KeyCode> Set) : ControlRow(Label, Help);
internal sealed record LineRow(string Label, string Help, string Value, bool Good) : ControlRow(Label, Help);
internal sealed record ButtonRow(string Label, string Help, string Caption, Action OnClick) : ControlRow(Label, Help);
