using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using UnityEngine;

namespace Quality;

/// <summary>Keys that jump straight to one of the game's pages. Off until the player turns them on.</summary>
internal sealed class PageKeys
{
    // F8 is left for cheats, and Steam takes screenshots with F12.
    private static readonly Dictionary<string, KeyCode> Defaults = new()
    {
        ["home"] = KeyCode.F1, ["inbox"] = KeyCode.F2, ["talk"] = KeyCode.F3, ["squad"] = KeyCode.F4, ["training"] = KeyCode.F5,
        ["tactic"] = KeyCode.F6, ["transfers"] = KeyCode.F7, ["tournaments"] = KeyCode.F9, ["finances"] = KeyCode.F10,
    };

    private readonly ConfigEntry<bool> _on;
    private readonly ConfigEntry<bool> _tab;
    private readonly List<(string Title, ConfigEntry<KeyCode> Key)> _keys = new();

    internal PageKeys(ConfigFile file)
    {
        const string s = "Page hotkeys";
        _on = file.Bind(s, "Enabled", false, "Turns the page hotkeys on.");
        _tab = file.Bind(s, "TabBetweenFields", true, "Moves between text boxes with Tab and Shift+Tab.");
        Hotkeys.TabBetweenFields = _tab.Value;
        _tab.SettingChanged += (_, _) => Hotkeys.TabBetweenFields = _tab.Value;
        foreach (var (name, title) in GamePages.Names)
        {
            var key = file.Bind(s, title, Defaults.GetValueOrDefault(name), $"Opens the {title} page.");
            _keys.Add((title, key));
            Hotkeys.Register(Plugin.Id, key, () => GamePages.Open(name),
                () => _on.Value && !ModMenu.IsOpen && _keys.First(k => k.Key.Value == key.Value).Key == key);
        }
    }

    internal void AddPage()
    {
        var page = ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Hotkeys"));
        page.Toggle(T("Tab between text boxes"), _tab, T("While editing, Tab moves to the next box in this window and Shift+Tab to the previous one."))
            .Toggle(T("Page hotkeys"), _on, T("Jump to a page with one key. They work whenever you could click that page yourself."))
            .Group(() => _on.Value, rows =>
            {
                rows.Note(T("Click a key to change it, then press the new one. Backspace clears it and Escape cancels."));
                foreach (var (title, key) in _keys) rows.Key(title, key);
            })
            .Status(() =>
            {
                var twice = _on.Value ? _keys.Where(k => k.Key.Value != KeyCode.None).GroupBy(k => k.Key.Value).FirstOrDefault(g => g.Count() > 1) : null;
                return twice == null ? "" : T($"{twice.Key} is used for {string.Join(T(" and "), twice.Select(k => T(k.Title)))}. Only the first will open.");
            });
    }
}
