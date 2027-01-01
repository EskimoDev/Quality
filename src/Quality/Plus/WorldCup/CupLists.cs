using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;
using static Quality.CupPage;

namespace Quality;

/// <summary>A national event as one of the game's lists shows it.</summary>
/// <param name="First">Its first match day. Only a guess while it has no dates.</param>
/// <param name="Cup">Null for one that nobody has begun to prepare.</param>
internal sealed record CupListed(CupEvent Event, int Year, DateTime First, DateTime Last, bool HasDates, CupEdition? Cup)
{
    internal bool IsOver(DateTime today) => Cup is { End: not CupEnd.Playing } || HasDates && today > Last;
    internal bool IsOn(DateTime today) => HasDates && today >= First && !IsOver(today);
    internal string Name => EventName(Event);
    internal void Open() => International.Open();
}

/// <summary>The national events for the game's lists, and what the copies of its rows and icons share. Nothing here is added to the game's data.</summary>
internal static class CupLists
{
    private static bool _refresh;

    // A result and the end of the event can arrive together, even while a click is still being handled.
    internal static void QueueRefresh() => _refresh = true;

    internal static void RefreshIfNeeded()
    {
        if (!_refresh) return;
        try
        {
            if (Skips.IsSkipping || WorldHandover.InProgress || CupLive.IsPreview || CalendarController.Instance is { IsDayInProgress: true }) return;
            _refresh = false;
            if (GamePages.Current == "home") GamePages.Refresh();
            else if (GamePages.Current == "tournaments")
            {
                MainWindows._instance._currentWindow?.TryCast<global::Tournaments>()?.StartApplyYearFilter();
                TournamentsPage.Renew(); // Quality's own page in front of it.
            }
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not refresh the national events on the open page. {e}"); }
    }

    /// <summary>The events of a year, first the World Cup in January. One that never took place isn't among them.</summary>
    internal static List<CupListed> Of(int year)
    {
        var list = new List<CupListed>();
        if (WorldCup.Book is not { } book) return list;
        foreach (var ev in EventsOf(book))
        {
            if (CupRows.EditionOf(ev, year) is { } cup)
            {
                if (cup.End == CupEnd.Playing && !WorldCup.IsOn(ev)) continue;
                if (cup.End is CupEnd.Playing or CupEnd.Finished || cup.Field.Count > 0) list.Add(Listed(cup));
            }
            else if (year == CupBook.Following(ev, WorldCup.Today) && WorldCup.IsOn(ev))
                list.Add(Coming(ev));
        }
        return list.OrderBy(e => e.First).ToList();
    }

    internal static CupListed Listed(CupEdition cup) =>
        new(cup.Event, cup.Year, cup.FirstMatch, cup.Last, true, cup);

    internal static CupListed Coming(CupEvent ev)
    {
        var year = CupBook.Following(ev, WorldCup.Today);
        if (ev is CupEvent.JanuaryCup or CupEvent.MayCup)
        {
            // The advertised window until the club calendar fixes the actual match days.
            var first = CupBook.SmallFirst(ev, year);
            return new(ev, year, first, first.AddDays(1), true, null);
        }
        var world = WorldDays(year, null);
        return ev == CupEvent.WorldCup ? new(ev, year, world.First, world.Last, true, null)
            : new(ev, year, new(year, 11, 21), new(year, 12, 10), false, null); // Dates set on 1 November.
    }

    /// <summary>The events with a day in this time.</summary>
    internal static List<CupListed> Between(DateTime from, DateTime to) =>
        Enumerable.Range(from.Year, to.Year - from.Year + 1).SelectMany(Of).Where(e => e.HasDates && e.First <= to && e.Last >= from).ToList();

    /// <summary>This year's events, and next January's in December or once they start within so many days.</summary>
    internal static List<CupListed> Season(int days)
    {
        var today = WorldCup.Today;
        return Of(today.Year).Concat(Of(today.Year + 1).Where(e => e.First.Month == 1 && (today.Month == 12 || e.First <= today.AddDays(days)))).ToList();
    }

    /// <summary>The event that is on, or else the next one if it starts soon.</summary>
    internal static CupListed? Near(int days)
    {
        var today = WorldCup.Today;
        return Between(today, today.AddDays(days)).Where(e => !e.IsOver(today)).OrderBy(e => e.First).FirstOrDefault();
    }

    internal static string When(CupListed one, DateTime today) => one.IsOn(today) ? T("On now")
        : T((one.First - today).Days, "Starts in 1 day", $"Starts in {(one.First - today).Days} days");

    /// <summary>What goes among the latest results: the player's own matches of the last days, and the finals. The newest is first.</summary>
    internal static List<(CupEdition Cup, CupSeries Match, DateTime Date)> LatestResults()
    {
        const int days = 7;
        var today = WorldCup.Today;
        if (WorldCup.Book is not { } book) return new();
        return book.History.Append<CupEdition?>(WorldCup.Current).OfType<CupEdition>().Distinct().Where(c => c.Last >= today.AddDays(-days))
            .SelectMany(c => c.Results.Where(m => m.Day == 8 || c.Coach != "" && m.Has(c.Coach)).Select(m => (Cup: c, Match: m, Date: c.DateOf(m.Day))))
            .Where(r => r.Date <= today && r.Date >= today.AddDays(-days)).OrderByDescending(r => r.Date).ThenByDescending(r => r.Match.Day).ToList();
    }

    // Copies of the game's parts

    private static Transform? _workshop;

    /// <summary>A copy that isn't awake yet, so nothing in it has run. Give it a place with <see cref="Put"/>.</summary>
    internal static GameObject Copy(GameObject source, string name)
    {
        if (_workshop == null)
        {
            var holder = new GameObject("Quality cup copies");
            holder.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(holder);
            _workshop = holder.transform;
        }
        var copy = UnityEngine.Object.Instantiate(source, _workshop);
        copy.name = name;
        return copy;
    }

    internal static RectTransform Put(GameObject copy, Transform parent)
    {
        var rect = copy.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        copy.SetActive(true);
        return rect;
    }

    /// <summary>The game's pictures load by an id and open its page on a click. It has neither for a national event.</summary>
    internal static void DropPictures(GameObject copy)
    {
        foreach (var loader in copy.GetComponentsInChildren<ImageLoader>(true)) UnityEngine.Object.DestroyImmediate(loader);
    }

    /// <summary>Hides a part but keeps its place in the line.</summary>
    internal static void Fade(GameObject part)
    {
        var group = part.GetComponent<CanvasGroup>();
        if (group == null) group = part.AddComponent<CanvasGroup>();
        (group.alpha, group.blocksRaycasts) = (0f, false);
    }

    internal static void OnClick(Button button, Action run)
    {
        button.onClick = new Button.ButtonClickedEvent(); // The copied one still calls what the original was set up with.
        button.interactable = true;
        button.onClick.AddListener((UnityEngine.Events.UnityAction)(() =>
        {
            try { run(); }
            catch (Exception e) { Plugin.Logger.LogError($"Could not open a national event. {e}"); }
        }));
    }

    /// <summary>Catches every click on a copy, in front of all that is in it.</summary>
    internal static void Cover(GameObject copy, string name, Action run)
    {
        var cover = NativeUi.Box(copy.transform, Color.clear).Rect;
        cover.name = name;
        Stretch(cover);
        cover.GetComponent<Graphic>().raycastTarget = true;
        OnClick(cover.gameObject.AddComponent<Button>(), run);
    }

    internal static Cell LogoOf(CupEvent ev) => ev switch
    {
        CupEvent.WorldCup => Cell.Embedded(typeof(CupLists).Assembly, "world-cup.png"),
        CupEvent.Masters => Cell.Embedded(typeof(CupLists).Assembly, "nations-masters.png"),
        CupEvent.JanuaryCup => Cell.Embedded(typeof(CupLists).Assembly, "january-cup.png"),
        _ => Cell.Embedded(typeof(CupLists).Assembly, "may-cup.png")
    };

    /// <summary>Replace the game's logo with the event's.</summary>
    internal static void Logo(Transform place, CupEvent ev)
    {
        if (place.GetComponent<Image>() is { } picture && picture != null) picture.enabled = false;
        var logo = NativeUi.Picture(place, LogoOf(ev));
        logo.Rect.name = "Cup logo";
        Stretch(logo.Rect);
        if (logo.Rect.GetComponent<Image>() is { } shown && shown != null) (shown.preserveAspect, shown.raycastTarget) = (true, false);
    }

    private static void Stretch(RectTransform rect)
    {
        (rect.anchorMin, rect.anchorMax, rect.pivot) = (Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        (rect.offsetMin, rect.offsetMax) = (Vector2.zero, Vector2.zero);
        rect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
    }
}
