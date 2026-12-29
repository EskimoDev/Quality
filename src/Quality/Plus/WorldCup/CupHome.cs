using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CupPage;

namespace Quality;

/// <summary>
/// The national events on Home: beside the game's tournaments at the top, under its upcoming tournaments, among the latest results, and a button to the page
/// while one is on. All are copies next to the game's own parts, made again each time the game fills them.
/// </summary>
internal static class CupHome
{
    private const int Soon = 60, ButtonDays = 14;

    private static readonly Harmony Hooks = new(QualityPlus.Id + ".home");
    private static readonly List<GameObject> Icons = new(), Rows = new();
    private static GameObject? _strip;
    private static RectTransform? _major; // The game's own part at the end of that line, and how far ours is from it.
    private static Vector3 _beside;
    private static float _added; // What our rows have added to the height of the game's list of results.

    internal static void Attach()
    {
        try
        {
            Hook(nameof(HomeWindow_rd2.SetupTourneys), null, nameof(Strip));
            Hook(nameof(HomeWindow_rd2.SetupMatches), nameof(Before), nameof(Lists));
            Hook(nameof(HomeWindow_rd2.ShowMoreRecentMatches), nameof(Before), nameof(Results));
        }
        catch (Exception e)
        {
            Hooks.UnpatchSelf();
            Plugin.Logger.LogError($"National events aren't among the game's parts of Home. {e}");
        }
        PageButtons.Add(Plugin.Id, "home", T("World Cup"), () => Near(CupEvent.WorldCup)?.Open(), () => Near(CupEvent.WorldCup) != null);
        PageButtons.Add(Plugin.Id, "home", T("Nations Masters"), () => Near(CupEvent.Masters)?.Open(), () => Near(CupEvent.Masters) != null);
        HomePanels.AddResults(Plugin.Id, () => CupLists.LatestResults().Select(Result).ToList());

        static void Hook(string name, string? before, string after) =>
            Hooks.Patch(AccessTools.Method(typeof(HomeWindow_rd2), name) ?? throw new MissingMethodException(nameof(HomeWindow_rd2), name),
                before == null ? null : new HarmonyMethod(typeof(CupHome), before), new HarmonyMethod(typeof(CupHome), after));
    }

    private static CupListed? Near(CupEvent ev) => CupLists.Near(ButtonDays) is { } near && near.Event == ev ? near : null;

    /// <summary>For the results of an arranged Home, which is the library's own list.</summary>
    private static HomeResult Result((CupEdition Cup, CupSeries Match, DateTime Date) one)
    {
        var (cup, match, date) = one;
        var (first, second) = CupOverview.Score(match);
        var score = match.IsWalkover ? "-" : match.Winner == match.One ? $"<b>{first}</b> : {second}" : $"{first} : <b>{second}</b>";
        return new(date, EventName(cup.Event), CupOverview.StageOf(cup, match), Flag(match.One), score, Flag(match.Two), () => CupMatch.Open(cup, match), cup.Coach != "" && match.Has(cup.Coach));

        Cell Flag(string country) => Cell.Flag(cup.Field.Find(t => t.Country == country) is { } team ? FlagOf(team) : country);
    }

    // The tournaments at the top

    private static void Strip(HomeWindow_rd2 __instance)
    {
        try
        {
            if (_strip != null) UnityEngine.Object.DestroyImmediate(_strip);
            _strip = null;
            var major = __instance.majorTourney;
            if (CupLists.Near(Soon) is not { } near || major == null) return;
            _strip = Icon(major, near, "Cup on Home");
            if (!Beside(major, _strip, __instance.GetComponent<RectTransform>()))
            {
                UnityEngine.Object.DestroyImmediate(_strip);
                _strip = null;
                Plugin.Logger.LogInfo($"No room for the {near.Year} {near.Event} beside the tournaments at the top of Home, so it is left out there.");
            }
        }
        catch (Exception e)
        {
            if (_strip != null) UnityEngine.Object.DestroyImmediate(_strip);
            _strip = null;
            Plugin.Logger.LogError($"Could not add the national event to the tournaments at the top of Home. {e}");
        }
    }

    /// <summary>
    /// Puts ours at half its size under the words of the game's Major, as the page has no room for both names in one line. Without a Major ours takes its
    /// place, as the game then only makes it invisible. See <see cref="Follow"/> for when the line moves.
    /// </summary>
    /// <returns>False if the page has no room for it there.</returns>
    private static bool Beside(HomeTourneyIcon major, GameObject copy, RectTransform page)
    {
        var model = _major = major.GetComponent<RectTransform>();
        var line = model.parent;
        if (line.GetComponent<RectTransform>() is { } lineRect && lineRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(lineRect);
        LayoutRebuilder.ForceRebuildLayoutImmediate(model);
        var shown = major.cg == null || major.cg.alpha > 0f; // The game can't hide one without a group, so that one always shows.

        var rect = CupLists.Put(copy, line);
        var element = copy.GetComponent<LayoutElement>();
        if (element == null) element = copy.AddComponent<LayoutElement>();
        element.ignoreLayout = true;
        rect.anchorMin = rect.anchorMax = rect.pivot = model.pivot;
        rect.sizeDelta = model.rect.size;
        rect.localScale = model.localScale * (shown ? 0.5f : 1f);
        LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        _beside = Vector3.zero;
        Follow();
        var ours = Span(rect, line, false);
        if (shown)
        {
            // If one of them can't be measured, ours is left out rather than drawn over the Major.
            if (ours is not { } all || Span(rect, line, true) is not { } words || Span(model, line, true) is not { } theirs
                || Span(major.titleTxt.rectTransform, line, true) is not { } title) return false;
            _beside = new Vector3(title.Left - all.Left, theirs.Bottom - words.Top, 0f);
            Follow();
        }
        return ours is not { } seen || page.InverseTransformPoint(line.TransformPoint(new Vector3(seen.Right + _beside.x, 0f))).x <= page.rect.xMax;
    }

    /// <summary>Keeps ours at the Major. The game's line can move it later, such as after a change of the resolution.</summary>
    internal static void Follow()
    {
        if (_strip == null || _major == null) return;
        var at = _major.localPosition + _beside;
        if (_strip.transform.localPosition != at) _strip.transform.localPosition = at;
    }

    /// <summary>From where to where a part, or only its words, can be seen. Words can reach over their box. Null if there is nothing to see.</summary>
    private static (float Left, float Right, float Bottom, float Top)? Span(RectTransform part, Transform space, bool onlyWords)
    {
        var (left, right, bottom, top) = (float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
        foreach (var graphic in part.GetComponentsInChildren<Graphic>())
        {
            if (!graphic.enabled || graphic.color.a <= 0f) continue;
            Vector3 from = graphic.rectTransform.rect.min, to = graphic.rectTransform.rect.max;
            if (graphic.TryCast<TMP_Text>() is { } text)
            {
                if (string.IsNullOrWhiteSpace(text.text)) continue;
                text.ForceMeshUpdate(true, false);
                (from, to) = (text.textBounds.min, text.textBounds.max);
            }
            else if (onlyWords) continue;
            foreach (var corner in new[] { from, to })
            {
                var at = space.InverseTransformPoint(graphic.transform.TransformPoint(corner));
                (left, right, bottom, top) = (Mathf.Min(left, at.x), Mathf.Max(right, at.x), Mathf.Min(bottom, at.y), Mathf.Max(top, at.y));
            }
        }
        return left <= right ? (left, right, bottom, top) : null;
    }

    private static GameObject Icon(HomeTourneyIcon model, CupListed one, string name)
    {
        var copy = CupLists.Copy(model.gameObject, name);
        try
        {
            var icon = copy.GetComponent<HomeTourneyIcon>();
            var logo = icon.logo._logo != null ? icon.logo._logo.transform : icon.logo.transform;
            if (icon.titleTxt != null) icon.titleTxt.text = one.Name;
            if (icon.descTxt != null) icon.descTxt.text = CupLists.When(one, WorldCup.Today);
            if (icon.cg != null) (icon.cg.alpha, icon.cg.interactable, icon.cg.blocksRaycasts) = (1f, true, true);
            // The light around it moves by itself in the game's own, and the stars and the tier are about clubs.
            // The shine can be on the logo's own picture, so what holds the logo stays on and only loses its picture.
            foreach (var part in new[] { icon.highlightImg, icon.shineImg })
            {
                if (part == null) continue;
                if (logo.IsChildOf(part.transform)) part.enabled = false;
                else part.gameObject.SetActive(false);
            }
            if (icon._tierView != null) CupLists.Fade(icon._tierView.gameObject);
            if (icon.rankImg != null) icon.rankImg.fillAmount = 0f;
            UnityEngine.Object.DestroyImmediate(icon);
            CupLists.DropPictures(copy);
            CupLists.Logo(logo, one.Event);
            CupLists.Cover(copy, "Cup open", one.Open);
            return copy;
        }
        catch
        {
            UnityEngine.Object.DestroyImmediate(copy);
            throw;
        }
    }

    // The game's lists. An arranged Home shows the first of them as well.

    /// <summary>The game counts on with the height its list has, so ours goes first.</summary>
    private static void Before(HomeWindow_rd2 __instance)
    {
        try
        {
            foreach (var row in Rows) if (row != null) UnityEngine.Object.DestroyImmediate(row);
            Rows.Clear();
            if (_added != 0f && __instance.recentMatchesHolder is { } holder && holder != null) Grow(holder, -_added);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not take the national results off Home. {e}"); }
        _added = 0f;
    }

    private static void Grow(RectTransform rect, float height) => rect.sizeDelta = new Vector2(rect.sizeDelta.x, rect.sizeDelta.y + height);

    private static void Lists(HomeWindow_rd2 __instance)
    {
        try { Upcoming(__instance); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not add the national event to the upcoming tournaments. {e}"); }
        Results(__instance);
    }

    /// <summary>Only there on a day without matches, as the game has it.</summary>
    private static void Upcoming(HomeWindow_rd2 home)
    {
        foreach (var icon in Icons) if (icon != null) UnityEngine.Object.DestroyImmediate(icon);
        Icons.Clear();
        var holder = home.upcomingTourneysHolder;
        if (!holder.gameObject.activeSelf || CupLists.Near(Soon) is not { } near) return;
        var model = home.upcomingTourneys[0];
        var height = model.GetComponent<RectTransform>().rect.height;
        var above = home.upcomingTourneys.Count(i => i != null && i.gameObject.activeSelf);
        var copy = Icon(model, near, "Cup upcoming");
        Icons.Add(copy);
        var rect = CupLists.Put(copy, model.transform.parent);
        if (rect.parent.GetComponent<LayoutGroup>() != null) rect.SetSiblingIndex(model.transform.GetSiblingIndex());
        else rect.anchoredPosition = model.GetComponent<RectTransform>().anchoredPosition - new Vector2(0f, height * above);
        Grow(holder, height); // The game has just set it to the height of its own.
    }

    private static void Results(HomeWindow_rd2 __instance)
    {
        try
        {
            var (home, latest) = (__instance, CupLists.LatestResults());
            if (latest.Count == 0) return;
            var holder = home.recentMatchesHolder;
            var height = home.todayMatchPrefab.rt.rect.height;
            var added = latest.Count * height;
            if (!holder.gameObject.activeSelf || home.noRecentMatches.gameObject.activeSelf)
            {
                // The game has nothing to show here, so this is all there is.
                home.recentMatchesTitle.SetActive(true);
                holder.gameObject.SetActive(true);
                home.noRecentMatches.gameObject.SetActive(false);
                holder.sizeDelta = new Vector2(holder.sizeDelta.x, 0f);
            }
            var game = home.recentMatches.Snapshot().Where(r => r != null && r.gameObject.activeSelf && r.transform.parent == holder)
                .Select(r => (Part: r.transform, Date: MatchStorage.Get(r.matchId) is { } match ? LoanWatch.DateOf(match.Date) : DateTime.MinValue)).ToList();
            for (var i = 0; i < latest.Count; i++)
            {
                var (cup, match, date) = latest[i];
                var row = UnityEngine.Object.Instantiate(home.todayMatchPrefab, holder);
                Rows.Add(row.gameObject);
                row.gameObject.name = "Cup result";
                row.gameObject.SetActive(true);
                CupRows.Fill(row, cup, match, i, cup.Coach != "" && match.Has(cup.Coach) ? cup.Coach : "");
                // The newest is first, also among the game's own.
                var below = game.FindIndex(g => g.Date <= date);
                if (below >= 0) row.transform.SetSiblingIndex(game[below].Part.GetSiblingIndex());
                else if (game.Count > 0) row.transform.SetSiblingIndex(game[^1].Part.GetSiblingIndex() + 1 + Rows.Count(r => r.transform.GetSiblingIndex() > game[^1].Part.GetSiblingIndex() && r != row.gameObject));
            }
            _added = added;
            Grow(holder, added);
            LayoutRebuilder.ForceRebuildLayoutImmediate(holder);
            LayoutRebuilder.ForceRebuildLayoutImmediate(home.centerScrollRect.content);
        }
        catch (Exception e)
        {
            Before(__instance);
            Plugin.Logger.LogError($"Could not add the national results to Home. {e}");
        }
    }
}
