using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>What a card of your own gets from the game's email about the yearly top 20.</summary>
/// <param name="View">The game's own card, filled in but out of sight.</param>
/// <param name="Buttons">From <see cref="TopPlayerEmails.AddButton"/>, for you to place.</param>
/// <param name="FourthsReady">False while <see cref="Honours.Placings"/> can still lack fourth places for that year.</param>
public sealed record TopPlayerCard(EmailPlayerOfYearAwardView View, PlayerOfYearAwardContent Award,
    IReadOnlyList<(string Caption, Action Click)> Buttons, bool FourthsReady)
{
    /// <summary>The colour of the line around the card. It starts as the game's, and you can change it while you draw.</summary>
    public Color Frame { get; set; }
}

/// <summary>The card in the game's emails about the yearly top 20.</summary>
public static class TopPlayerEmails
{
    private sealed record Entry(string ModId, string Caption, Action<int> OnClick, Func<bool>? IsShown);

    private const string Mark = "QualityTopPlayerButtons";
    private static readonly List<Entry> All = new();
    private static EmailPlayerOfYearAwardView? _view;
    private static PlayerOfYearAwardContent? _content;
    private static bool _showRating, _changed;

    private static Action<Panel, TopPlayerCard>? _draw;
    private static readonly EmailCardHost Host = new("QualityTopPlayer");
    private static Vector2? _place;
    private static bool _ignored, _failed;
    private static (bool, IntPtr) _caster;

    static TopPlayerEmails()
    {
        Seasons.Read += Refresh;
        GameEvents.CareerOpened += Forget;
    }

    /// <summary>
    /// Draws in place of the game's card, and again when a year it asked for has been read. Set to null to return to the game's card, which is
    /// also shown if yours fails.
    /// </summary>
    public static Action<Panel, TopPlayerCard>? Draw
    {
        get => _draw;
        set
        {
            if (value != null) Attach();
            (_draw, _failed) = (value, false);
            Refresh();
        }
    }

    internal static void Forget() => Ui.Safely("closing the top 20 email", () =>
    {
        Restore();
        Host.Forget();
        if (_changed && _view != null) _view._shownKey = null;
        (_view, _content, _changed) = (null, null, false);
    });

    internal static void Closed(EmailPlayerOfYearAwardView view)
    {
        if (view == _view) Forget();
    }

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

    private static void Attach() => Plugin.Need(Mark("ratings in the email about the top 20"), typeof(TopPlayerEmailPatch), typeof(TopPlayerClosePatch));

    private static PlayerStats? StatsFor(PlayerOfYearAwardContent? content) =>
        _showRating && content?.PlayerId is { Length: > 0 } id && Seasons.Of(id, content.Year)?.All is { Maps: > 0 } stats ? stats : null;

    /// <summary>The game doesn't fill in the same card twice, so it has to forget which one it shows before it puts its own numbers back.</summary>
    internal static void Before(EmailPlayerOfYearAwardView view, PlayerOfYearAwardContent? content) => Ui.Safely("the email about the top 20", () =>
    {
        Restore();
        if (!_changed || view != _view || (_draw == null && StatsFor(content) != null)) return;
        view._shownKey = null;
        _changed = false;
    });

    internal static void After(EmailPlayerOfYearAwardView view, PlayerOfYearAwardContent? content) => Ui.Safely("the email about the top 20", () =>
    {
        if (view != _view) _changed = false;
        (_view, _content) = (view, content);
        if (content?.Player == null || !view.gameObject.activeSelf) return; // The game hides the card.
        var shown = All.Where(e => Ask.Any(e.IsShown ?? (() => true))).ToList();
        if (_draw != null)
        {
            try
            {
                var year = content.Year;
                var buttons = shown.Select(e => (Translations.Of(e.ModId).Text(e.Caption), (Action)(() => e.OnClick(year)))).ToList();
                Replace(new(view, content, buttons, year == Seasons.ThisYear || SeasonArchive.Now.Years.GetValueOrDefault(year)?.Fourths != null), _draw);
                return;
            }
            catch (Exception e)
            {
                Restore();
                if (!_failed) Plugin.Logger.LogError($"Could not draw the card in the email about the top 20, so the game's own is shown: {e}");
                _failed = true;
            }
        }
        if (StatsFor(content) is { } stats && view._pointsLabel != null && view._pointsValue != null
            && view._matchMvpLabel != null && view._matchMvpValue != null)
        {
            _changed = true;
            (view._pointsLabel.text, view._pointsValue.text) = (T("EMTV rating"), T($"{stats.Rating:0.00}"));
            (view._matchMvpLabel.text, view._matchMvpValue.text) = (T("ADR"), T($"{stats.DamagePerRound:0}"));
        }
        DrawButtons(view, content.Year, shown);
    });

    private static void Replace(TopPlayerCard card, Action<Panel, TopPlayerCard> draw)
    {
        const float away = 20000f;
        Canvas.ForceUpdateCanvases(); // An email that has just opened doesn't have its width yet.
        var view = card.View;
        var layout = view._rootLayout;
        var root = layout.GetComponent<RectTransform>();
        var parent = root.parent.GetComponent<RectTransform>();
        Ui.Font ??= view._pointsLabel.font;
        card.Frame = view._frame.color;
        _caster = Caster(view);
        var shown = Host.Show(parent, root.GetSiblingIndex(), parent.rect.width - root.rect.width, Mathf.Max(layout.minHeight, layout.preferredHeight), panel =>
        {
            draw(panel, card);
            return card.Frame;
        });
        if (!shown) throw new InvalidOperationException("nothing was drawn");

        // Moved away and not hidden, as the game's intro keeps changing how visible it is.
        (_ignored, _place) = (layout.ignoreLayout, root.anchoredPosition);
        layout.ignoreLayout = true;
        root.anchoredPosition += new Vector2(away, 0f);
    }

    private static void Restore()
    {
        if (_place is { } place && _view != null && _view._rootLayout is { } layout && layout != null)
        {
            layout.ignoreLayout = _ignored;
            layout.GetComponent<RectTransform>().anchoredPosition = place;
        }
        Host.Remove();
        (_place, _caster) = (null, default);
    }

    /// <summary>The game loads the caster's name and picture after the rest of the card.</summary>
    private static (bool, IntPtr) Caster(EmailPlayerOfYearAwardView view) =>
        (view._verdictCasterName != null && view._verdictCasterName.isActiveAndEnabled,
            view._verdictCasterIcon != null && view._verdictCasterIcon.sprite is { } icon ? icon.Pointer : IntPtr.Zero);

    /// <summary>Runs every frame. Draws the card again if the caster is there now or the email changed its width.</summary>
    internal static void Tick()
    {
        if (Host.IsShown && _view != null && (Host.HasChanged() || Caster(_view) != _caster)) Refresh();
    }

    private static void DrawButtons(EmailPlayerOfYearAwardView view, int year, List<Entry> shown)
    {
        const float width = 120f, height = 32f, gap = 8f;
        var medal = view._medalWrapper;
        if (medal == null) return;
        var card = medal.parent;
        for (var i = card.childCount - 1; i >= 0; i--)
            if (card.GetChild(i) is { } old && old.name == Mark) Ui.Remove(old.GetComponent<RectTransform>());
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

[HarmonyPatch(typeof(EmailPlayerOfYearAwardView), nameof(EmailPlayerOfYearAwardView.OnDisable))]
internal static class TopPlayerClosePatch
{
    private static void Prefix(EmailPlayerOfYearAwardView __instance) => TopPlayerEmails.Closed(__instance);
}
