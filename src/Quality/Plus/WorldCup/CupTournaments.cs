using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using QualityLib;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;
using Page = global::Tournaments;

namespace Quality;

/// <summary>
/// The national events in the game's own list of tournaments and in the calendar beside it. The rows and lines are copies between the game's own, made again
/// each time the game has filled its list or shown a month. The game's lists of tournaments never hold them.
/// </summary>
internal static class CupTournaments
{
    private sealed record Row(CupListed Event, GameObject Part, CanvasGroup Whole, CanvasGroup Mark);

    private static readonly Harmony Hooks = new(QualityPlus.Id + ".tournaments");
    private static readonly List<Row> Shown = new();
    private static readonly List<GameObject> Lines = new();

    internal static void Attach()
    {
        try
        {
            Hooks.Patch(AccessTools.Method(typeof(Page), nameof(Page.StartApplyYearFilter)), new HarmonyMethod(typeof(CupTournaments), nameof(SelectYear)));
            Hooks.Patch(AccessTools.Method(typeof(Page._UpdateRows_d__24), nameof(Page._UpdateRows_d__24.MoveNext)),
                new HarmonyMethod(typeof(CupTournaments), nameof(Filling)), new HarmonyMethod(typeof(CupTournaments), nameof(Filled)));
            Hooks.Patch(AccessTools.Method(typeof(Page), nameof(Page.SetCalendar), new[] { typeof(bool) }), postfix: new HarmonyMethod(typeof(CupTournaments), nameof(Month)));
        }
        catch (Exception e)
        {
            Hooks.UnpatchSelf();
            Plugin.Logger.LogError($"National events aren't among the game's tournaments. {e}");
        }
    }

    // Renew resets the year but keeps the calendar's month offset. Both lists need the displayed year before filtering.
    private static void SelectYear(Page __instance)
    {
        try
        {
            if (WorldCup.Book != null) __instance._selectedYear = LoanWatch.DateOf(GlobalValues.CurrentDate.AddMonths(__instance.showingMonth)).Year;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not select the calendar year for the list of tournaments. {e}"); }
    }

    // The list

    /// <summary>The game fills its rows over several frames. Ours go first, as they would be between the wrong ones.</summary>
    private static void Filling(Page._UpdateRows_d__24 __instance)
    {
        try { if (__instance.__1__state == 0) Clear(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not take the national events out of the tournaments. {e}"); }
    }

    private static void Filled(Page._UpdateRows_d__24 __instance, bool __result)
    {
        if (__result) return;
        try
        {
            if (__instance.__4__this is { } page && page != null) Fill(page);
        }
        catch (Exception e)
        {
            Clear();
            Plugin.Logger.LogError($"Could not add the national events to the tournaments. {e}");
        }
    }

    private static void Clear()
    {
        foreach (var row in Shown) if (row.Part != null) UnityEngine.Object.DestroyImmediate(row.Part);
        Shown.Clear();
    }

    private static void Fill(Page page)
    {
        Clear();
        var events = CupLists.Of(page._selectedYear);
        // January's events can already be close while the list still ends in December.
        var date = WorldCup.Today;
        if (date.Month == 12 && page._selectedYear == date.Year)
            events.AddRange(CupLists.Of(date.Year + 1).Where(e => e.First.Month == 1));
        if (events.Count == 0) return;
        var pool = page._rows.Where(r => r != null).ToList();
        if (pool.Count == 0) return;
        var rows = pool.Where(r => r.gameObject.activeSelf && r._tournament != null).ToList();
        var model = rows.FirstOrDefault() ?? pool[0];
        var parent = model.transform.parent;
        if (parent.GetComponent<LayoutGroup>() == null) throw new InvalidOperationException("The list doesn't lay out its rows by itself.");
        foreach (var one in events) Shown.Add(Copy(model, parent, one));

        // The game's rows are sorted by date and have a heading before the first one that is on and the first one to come.
        var (today, now) = (WorldCup.Today, LoanWatch.DateOf(GlobalValues.CurrentDate));
        var all = rows.Select(r => (Date: LoanWatch.DateOf(r._tournament.DateStart), Part: r.transform, IsOn: r._tournament.IsCurrent, IsNext: LoanWatch.DateOf(r._tournament.DateStart) > now))
            .Concat(Shown.Select(r => (Date: r.Event.First, Part: r.Part.transform, IsOn: r.Event.IsOn(today), IsNext: !r.Event.IsOver(today) && r.Event.First > today)))
            .OrderBy(r => r.Date).ToList(); // Equal dates stay in this order.
        var headings = new[] { page.ongoingRt, page.nextRt }.Where(h => h.gameObject.activeSelf && h.parent == parent);
        var at = rows.Select(r => r.transform).Concat(headings).Append(model.transform).Min(t => t.GetSiblingIndex());
        var (isOn, isNext) = (false, false);
        foreach (var row in all)
        {
            if (row.IsOn && !isOn) Head(page.ongoingRt, ref isOn);
            if (row.IsNext && !isNext) Head(page.nextRt, ref isNext);
            row.Part.SetSiblingIndex(at++);
        }

        void Head(RectTransform heading, ref bool found)
        {
            found = true;
            if (heading.parent != parent) return;
            heading.gameObject.SetActive(true);
            heading.SetSiblingIndex(at++);
        }
    }

    private static Color ColorOf(CupEvent ev) => ev switch
    {
        CupEvent.Masters => Hex(0x7fd6e8),
        CupEvent.JanuaryCup => Hex(0xac94f5),
        CupEvent.MayCup => Hex(0x75d992),
        _ => Hex(0xf2b84b)
    };

    private static Row Copy(TournamentsRow model, Transform parent, CupListed one)
    {
        var copy = CupLists.Copy(model.gameObject, "Cup tournament");
        try
        {
            var row = copy.GetComponent<TournamentsRow>();
            var today = WorldCup.Today;
            var (isOn, isOver) = (one.IsOn(today), one.IsOver(today));
            var (whole, mark) = (row._cg, row._calendarColorCg);
            var logo = row._logo._logo != null ? row._logo._logo.transform : row._logo.transform;
            row._name.text = one.Name;
            row._dates.text = !one.HasDates ? T("Nov/Dec") : one.First == one.Last ? Day(one.First)
                : one.Year > today.Year && today.Month == 12 ? T($"{Day(one.First)} - {Day(one.Last)} {one.Year}")
                : $"{Day(one.First)} - {Day(one.Last)}";
            row._country.text = T("National teams");
            row._city.text = "";
            row._prizeFund.text = row._lan.text = "-";
            foreach (var part in new Component[] { row._flag, row._tierView }) if (part != null) CupLists.Fade(part.gameObject);
            HideRating(row);

            row.OffStatus();
            (isOver ? row._statusFinished : isOn ? row._statusCurrent : row._statusNotstarted).SetActive(true);
            row._detailsCurrent.SetActive(isOn);
            row._details.SetActive(!isOn);
            row._calendarColorImg.color = ColorOf(one.Event);
            (whole.alpha, whole.blocksRaycasts, whole.interactable, mark.alpha) = (1f, true, true, 0f);

            var buttons = copy.GetComponentsInChildren<Button>(true);
            if (buttons.Length == 0) throw new InvalidOperationException("The row has no button.");
            foreach (var button in buttons) CupLists.OnClick(button, one.Open);
            CupLists.DropPictures(copy);
            CupLists.Logo(logo, one.Event);
            UnityEngine.Object.DestroyImmediate(row); // Nothing of the game's may take it for a row of its own.
            CupLists.Put(copy, parent);
            return new(one, copy, whole, mark);
        }
        catch
        {
            UnityEngine.Object.DestroyImmediate(copy);
            throw;
        }

        static string Day(DateTime date) => date.ToString("dd.MM", CultureInfo.InvariantCulture);
    }

    /// <summary>The stars say how strong a field of clubs is. The empty ones go too, if they have a place of their own.</summary>
    private static void HideRating(TournamentsRow row)
    {
        if (row._rating == null) return;
        row._rating.fillAmount = 0f;
        var stars = row._rating.transform.parent;
        if (stars != row.transform && !row._name.transform.IsChildOf(stars) && !row._logo.transform.IsChildOf(stars) && !row._details.transform.IsChildOf(stars)
            && !row._dates.transform.IsChildOf(stars) && !row._statusFinished.transform.IsChildOf(stars)) CupLists.Fade(stars.gameObject);
    }

    // The calendar

    private static void Month(Page __instance, bool __0)
    {
        try
        {
            foreach (var line in Lines) if (line != null) UnityEngine.Object.DestroyImmediate(line);
            Lines.Clear();
            if (__0 || __instance == null) return;
            var shown = LoanWatch.DateOf(GlobalValues.CurrentDate.AddMonths(__instance.showingMonth));
            var month = new DateTime(shown.Year, shown.Month, 1);
            var first = month.AddDays(-(((int)month.DayOfWeek + 6) % 7)); // The weeks begin on Monday.
            var dates = __instance._dates;
            var last = first.AddDays(dates.Length - 1);
            var events = CupLists.Between(first, last);
            Light(__instance, first, last);
            foreach (var one in events)
                for (var day = one.First < first ? first : one.First; day <= one.Last && day <= last; day = day.AddDays(1))
                    Mark(dates, dates[(day - first).Days], one, day);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not mark the national events in the calendar. {e}"); }
    }

    /// <summary>The game dims the rows of tournaments that aren't in the month, and gives the others their colour. The rows it lights up still get brighter.</summary>
    private static void Light(Page page, DateTime first, DateTime last)
    {
        if (Shown.Count == 0) return;
        var dim = page._rows.Where(r => r != null && r.gameObject.activeSelf).Select(r => r._cg.alpha).DefaultIfEmpty(0.35f).Min();
        foreach (var row in Shown)
        {
            if (row.Part == null) continue;
            var isIn = row.Event.HasDates && row.Event.First <= last && row.Event.Last >= first;
            (row.Whole.alpha, row.Mark.alpha) = (isIn ? 1f : Mathf.Max(0.2f, dim), isIn ? 1f : 0f);
        }
    }

    /// <summary>One day of an event, below what the game has on that day. Like the game's own, the first day has a name and the last one a cup.</summary>
    private static void Mark(IEnumerable<TourneyCalendarDate> dates, TourneyCalendarDate cell, CupListed one, DateTime day)
    {
        if (cell == null || cell.tourneyLines.FirstOrDefault(l => l != null && !l.gameObject.activeSelf) is not { } free) return; // The game too leaves out what has no room.
        var copy = CupLists.Copy(free.gameObject, "Cup day");
        try
        {
            var line = copy.GetComponent<TourneyLineUi>();
            line.Setup(ColorOf(one.Event), "", "");
            var (isFirst, isLast) = (day == one.First, day == one.Last);
            if (isFirst || isLast)
            {
                foreach (var part in line.linesGos) part.SetActive(false);
                line.linesGos[isFirst ? 3 : 5].SetActive(true); // Where the game has the start and the end of a tournament.
                line.eventTxtGo.SetActive(true);
                line.cupGo.SetActive(isLast);
                line.eventTxtLoader.gameObject.SetActive(false);
                line.eventTxtLg.childAlignment = isFirst ? TextAnchor.MiddleCenter : TextAnchor.MiddleRight;
                line.eventTxt.text = isFirst && isLast ? CupPage.ShortName(one.Event) : isFirst ? T("Start") : T("Final");
                var tall = dates.Where(d => d != null).SelectMany(d => d.tourneyLines).FirstOrDefault(l => l != null && l.gameObject.activeSelf && l.eventTxtGo.activeSelf);
                line.rt.sizeDelta = new Vector2(line.rt.sizeDelta.x, tall != null ? tall.rt.sizeDelta.y : Mathf.Max(line.rt.sizeDelta.y, line.eventTxt.fontSize * 1.35f));
            }
            CupLists.DropPictures(copy);
            UnityEngine.Object.DestroyImmediate(line);
            CupLists.Put(copy, free.transform.parent).SetSiblingIndex(free.transform.GetSiblingIndex());
            Lines.Add(copy);
        }
        catch
        {
            UnityEngine.Object.DestroyImmediate(copy);
            throw;
        }
    }
}
