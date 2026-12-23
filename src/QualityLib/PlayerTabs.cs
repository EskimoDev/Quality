using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>Extra buttons beside Attributes, Contract, Transfer and Statistic on a player's page.</summary>
public static class PlayerTabs
{
    private sealed record Entry(string ModId, string Caption, Action<DataPlayer> OnClick, Func<bool>? IsShown)
    {
        internal string Name => $"{ModId}.{Caption}";
    }

    private static readonly List<Entry> All = new();
    private static Player? _page;

    internal static void Forget() => _page = null;

    /// <summary>Adds a button. Call it when your mod loads.</summary>
    /// <param name="onClick">Gets the player the page is about. Open a <see cref="ModPage"/> for them, for example.</param>
    /// <param name="isShown">Asked each time the page opens. Call <see cref="Refresh"/> after an option behind it changes.</param>
    public static void Add(string modId, string caption, Action<DataPlayer> onClick, Func<bool>? isShown = null)
    {
        Plugin.Need(Mark("buttons on a player's page"), typeof(PlayerTabsPatch));
        All.Add(new(modId, caption, onClick, isShown));
    }

    /// <summary>Shows or hides the buttons again, after an option changed.</summary>
    public static void Refresh()
    {
        if (_page != null) Show(_page); // Gone after leaving the career.
    }

    internal static void Rename()
    {
        if (_page == null || _page._statisticButton == null) return;
        foreach (var entry in All)
            if (_page._statisticButton.transform.parent.Find(entry.Name) is { } tab && tab != null) Ui.Remove(tab.GetComponent<RectTransform>());
        Refresh();
    }

    internal static void Show(Player page) => Ui.Safely("the buttons on a player's page", () =>
    {
        _page = page;
        var model = page._statisticButton;
        if (model == null || model.GetComponentInChildren<Button>(true) is not { } button || button == null) return;
        var row = button.transform.parent;
        foreach (var entry in All)
        {
            var shown = Ask.Any(entry.IsShown ?? (() => true));
            var tab = row.Find(entry.Name);
            // The game keeps its page, so the button is only made once.
            if (tab == null)
            {
                if (!shown) continue;
                tab = Native.Button(button, row, entry.Name, Translations.Of(entry.ModId).Text(entry.Caption), () => { if (page._player is { } player) entry.OnClick(player); });
                // The game lights up the open tab. The copy opens a page of its own, so it never is.
                if (model.Bg != null)
                    foreach (var part in tab.GetComponentsInChildren<Transform>(true).Where(t => t.name == model.Bg.name && t.name != entry.Name)) part.gameObject.SetActive(false);
            }
            tab.gameObject.SetActive(shown);
        }
    });
}

/// <summary>Runs when the page opens for someone and at each click on a tab. By then the page knows its player.</summary>
[HarmonyPatch(typeof(Player), nameof(Player.SwapWindow))]
internal static class PlayerTabsPatch
{
    private static void Postfix(Player __instance) => PlayerTabs.Show(__instance);
}
