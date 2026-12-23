using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>The card in the game's emails about the yearly top 20.</summary>
public static class TopPlayerEmails
{
    private sealed record Entry(string ModId, string Caption, Action<int> OnClick, Func<bool>? IsShown);

    private const string Mark = "QualityTopPlayerButtons";
    private static readonly List<Entry> All = new();
    private static EmailPlayerOfYearAwardView? _view;
    private static PlayerOfYearAwardContent? _content;
    private static bool _showRating, _changed;

    static TopPlayerEmails() => Seasons.Read += Refresh; // The year's numbers may only be there now.

    internal static void Forget() => (_view, _content, _changed) = (null, null, false);

    /// <summary>
    /// Shows the player's rating and damage per round that year in place of the game's points and match MVPs. The game's own numbers stay until
    /// that year has been read, and for a player without maps.
    /// </summary>
    public static bool ShowRating
    {
        get => _showRating;
        set
        {
            _showRating = value;
            if (value) Attach();
            Refresh();
        }
    }

    /// <summary>Adds a button below the medal. Call it when your mod loads.</summary>
    /// <param name="onClick">Gets the year the email is about.</param>
    /// <param name="isShown">Asked each time such an email opens. Call <see cref="Refresh"/> after an option behind it changes.</param>
    public static void AddButton(string modId, string caption, Action<int> onClick, Func<bool>? isShown = null)
    {
        Attach();
        All.Add(new(modId, caption, onClick, isShown));
    }

    /// <summary>Draws the open email's card again, after an option changed.</summary>
    public static void Refresh() => Ui.Safely("the email about the top 20", () =>
    {
        if (_view != null && _view.gameObject.activeInHierarchy && _content != null) _view.Init(_content); // Gone after leaving the career.
    });

    private static void Attach() => Plugin.Need(Mark("ratings in the email about the top 20"), typeof(TopPlayerEmailPatch));

    private static PlayerStats? StatsFor(PlayerOfYearAwardContent? content) =>
        _showRating && content?.PlayerId is { Length: > 0 } id && Seasons.Of(id, content.Year)?.All is { Maps: > 0 } stats ? stats : null;

    /// <summary>The game doesn't fill in the same card twice, so it has to forget which one it shows before it puts its own numbers back.</summary>
    internal static void Before(EmailPlayerOfYearAwardView view, PlayerOfYearAwardContent? content) => Ui.Safely("the email about the top 20", () =>
    {
        if (!_changed || view != _view || StatsFor(content) != null) return;
        view._shownKey = null;
        _changed = false;
    });

    internal static void After(EmailPlayerOfYearAwardView view, PlayerOfYearAwardContent? content) => Ui.Safely("the email about the top 20", () =>
    {
        if (view != _view) _changed = false;
        (_view, _content) = (view, content);
        if (content?.Player == null) return; // The game hides the card.
        if (StatsFor(content) is { } stats && view._pointsLabel != null && view._pointsValue != null
            && view._matchMvpLabel != null && view._matchMvpValue != null)
        {
            _changed = true;
            (view._pointsLabel.text, view._pointsValue.text) = (T("EMTV rating"), T($"{stats.Rating:0.00}"));
            (view._matchMvpLabel.text, view._matchMvpValue.text) = (T("ADR"), T($"{stats.DamagePerRound:0}"));
        }
        DrawButtons(view, content.Year);
    });

    private static void DrawButtons(EmailPlayerOfYearAwardView view, int year)
    {
        const float width = 120f, height = 32f, gap = 8f;
        var medal = view._medalWrapper;
        if (medal == null) return;
        var card = medal.parent;
        for (var i = card.childCount - 1; i >= 0; i--)
            if (card.GetChild(i) is { } old && old.name == Mark) Ui.Remove(old.GetComponent<RectTransform>());
        var shown = All.Where(e => Ask.Any(e.IsShown ?? (() => true))).ToList();
        if (shown.Count == 0) return;

        Ui.Font ??= view._pointsLabel.font;
        // Beside the medal and not on it, as that grows under the mouse. The space below it is free.
        var bar = Ui.Empty(card, Mark);
        bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        bar.anchorMin = bar.anchorMax = medal.anchorMin;
        bar.pivot = new Vector2(0.5f, 1f);
        bar.sizeDelta = new Vector2(width, shown.Count * (height + gap) - gap);
        bar.localPosition = medal.localPosition + new Vector3(medal.rect.center.x, medal.rect.yMin - 16f, 0f);
        for (var i = 0; i < shown.Count; i++)
        {
            var entry = shown[i];
            var (rect, text) = Ui.Button(bar, $"{entry.ModId}.{entry.Caption}", Translations.Of(entry.ModId).Text(entry.Caption), Ui.Kind.Field, () => entry.OnClick(year));
            text.fontSize = 16f;
            Ui.Place(rect, 0f, i * (height + gap), width, height);
        }
    }
}

/// <summary>Runs whenever the game shows an email about the top 20, also when the same one is drawn again.</summary>
[HarmonyPatch(typeof(EmailPlayerOfYearAwardView), nameof(EmailPlayerOfYearAwardView.Init))]
internal static class TopPlayerEmailPatch
{
    private static void Prefix(EmailPlayerOfYearAwardView __instance, PlayerOfYearAwardContent? content) => TopPlayerEmails.Before(__instance, content);
    private static void Postfix(EmailPlayerOfYearAwardView __instance, PlayerOfYearAwardContent? content) => TopPlayerEmails.After(__instance, content);
}
