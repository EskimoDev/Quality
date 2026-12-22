using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;

namespace QualityLib;

/// <summary>
/// A shared options menu, opened from "Quality" on the game's Settings page. Mods are listed on the left, and a mod can add several pages.
/// <code>
/// ModMenu.Page(MyPlugin.Id, "My mod")
///     .Header("Matches")
///     .Choice("Speed", speedEntry)
///     .Toggle("Show scores", scoresEntry, "Shown above the map.")
///     .Slider("Volume", volumeEntry, 0, 100);
/// </code>
/// Changes are saved straight away to the mod's own BepInEx config file, never to a save.
/// </summary>
public static class ModMenu
{
    internal static readonly List<MenuPage> Pages = new();

    /// <summary>Gets the page with this title, creating it the first time. Call it from your plugin's Load.</summary>
    public static MenuPage Page(string modId, string title)
    {
        var page = Pages.Find(p => p.ModId == modId && p.Title == title);
        if (page == null) Pages.Add(page = new MenuPage(modId, title));
        return page;
    }
}

/// <summary>One entry in the list of mods. Rows appear in the order they are added.</summary>
public sealed class MenuPage
{
    internal readonly List<MenuRow> Rows = new();
    internal readonly HashSet<ConfigFile> Files = new();
    internal Action? Changed;

    internal MenuPage(string modId, string title) => (ModId, Title) = (modId, title);

    public string ModId { get; }
    public string Title { get; }

    /// <summary>A section heading.</summary>
    public MenuPage Header(string text) => Add(new HeaderRow(text));

    /// <summary>A line of explanation. Long text wraps.</summary>
    public MenuPage Note(string text) => Add(new NoteRow(text));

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
    /// <param name="quiet">Index of the choice shown in grey, usually the default. Others are highlighted.</param>
    public MenuPage Choice(string label, IReadOnlyList<string> choices, Func<int> get, Action<int> set, string help = "", int quiet = -1) =>
        Add(new ChoiceRow(label, help, choices, get, set, quiet));

    /// <summary>An on/off switch.</summary>
    public MenuPage Toggle(string label, ConfigEntry<bool> setting, string help = "") =>
        Add(new ToggleRow(label, help, () => setting.Value, v => setting.Value = v)).Uses(setting);

    /// <summary>A slider for whole numbers.</summary>
    /// <param name="show">Turns the value into the text shown beside the slider, such as v => $"{v}%".</param>
    public MenuPage Slider(string label, ConfigEntry<int> setting, int min, int max, Func<int, string>? show = null, string help = "") =>
        Add(new SliderRow(label, help, min, max, true, () => setting.Value, v => setting.Value = (int)Math.Round(v),
            v => show?.Invoke((int)Math.Round(v)) ?? Math.Round(v).ToString(CultureInfo.CurrentCulture))).Uses(setting);

    /// <summary>A slider for decimal numbers.</summary>
    public MenuPage Slider(string label, ConfigEntry<float> setting, float min, float max, Func<float, string>? show = null, string help = "") =>
        Add(new SliderRow(label, help, min, max, false, () => setting.Value, v => setting.Value = v,
            v => show?.Invoke(v) ?? v.ToString("0.##", CultureInfo.CurrentCulture))).Uses(setting);

    /// <summary>A text box. Saved when the player presses Enter or clicks elsewhere.</summary>
    public MenuPage Text(string label, ConfigEntry<string> setting, string help = "") =>
        Add(new TextRow(label, help, () => setting.Value, v => setting.Value = v)).Uses(setting);

    /// <summary>A button that runs something.</summary>
    public MenuPage Button(string label, string caption, Action onClick, string help = "") => Add(new ButtonRow(label, help, caption, onClick));

    /// <summary>Runs after the player changes anything on this page.</summary>
    public MenuPage OnChanged(Action run)
    {
        Changed += run;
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
        Rows.Add(row);
        return this;
    }
}

internal abstract record MenuRow;
internal sealed record HeaderRow(string Text) : MenuRow;
internal sealed record NoteRow(string Text) : MenuRow;
internal abstract record ControlRow(string Label, string Help) : MenuRow;
internal sealed record ChoiceRow(string Label, string Help, IReadOnlyList<string> Choices, Func<int> Get, Action<int> Set, int Quiet) : ControlRow(Label, Help);
internal sealed record ToggleRow(string Label, string Help, Func<bool> Get, Action<bool> Set) : ControlRow(Label, Help);
internal sealed record SliderRow(string Label, string Help, float Min, float Max, bool Whole, Func<float> Get, Action<float> Set, Func<float, string> Show) : ControlRow(Label, Help);
internal sealed record TextRow(string Label, string Help, Func<string> Get, Action<string> Set) : ControlRow(Label, Help);
internal sealed record ButtonRow(string Label, string Help, string Caption, Action OnClick) : ControlRow(Label, Help);
