using System;
using UnityEngine;

namespace QualityLib;

/// <summary>Buttons on one of the game's own pages. They come and go together with that page, and windows cover them like the rest of it.</summary>
public static class PageButtons
{
    /// <summary>Adds a button to a page. Call it when your mod loads.</summary>
    /// <param name="page">One of the names in <see cref="GamePages.Names"/>, such as "squad".</param>
    /// <param name="visible">Checked when the page opens and a few times a second while it is on screen. Leave it out to always show the button.</param>
    /// <param name="at">Where on the page, counted from its top left corner. Leave it out for the bar at the top, beside the title.</param>
    public static void Add(string modId, string page, string caption, Action onClick, Func<bool>? visible = null, ButtonColor color = ButtonColor.Green, Vector2? at = null)
    {
        if (!GamePages.Names.ContainsKey(page)) throw new ArgumentException($"There is no page called {page}. There are: {string.Join(", ", GamePages.Names.Keys)}.", nameof(page));
        ScreenButtons.Add(new(modId, caption, onClick, visible, page, color, at));
    }
}
