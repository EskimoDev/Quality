using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Quality;

/// <summary>
/// The record against the other team's line-up in the window before a match: a table between the two logos, and our meetings first in the
/// matches of the side panels. It only reads.
/// </summary>
internal static class HeadToHead
{
    private const int Listed = 3, Enough = 3; // Meetings in a side panel, and how many of their five make one.

    /// <summary>Seen from our club.</summary>
    private sealed record Meeting(DataMatch Match, DateTime Date, bool Won, int Score, int RivalScore);

    /// <param name="Newest">The newest of any year, newest first.</param>
    /// <param name="ThisYear">All of this year.</param>
    private sealed record Meetings(DataTeam Ours, List<Meeting> Newest, List<Meeting> ThisYear);

    private static ConfigEntry<bool> _on = null!;
    private static Opening? _open;

    // One Init, even when the game uses the same popup and the same match again.
    private sealed class Opening
    {
        internal readonly PopupStartDebugMatch Window;
        internal readonly DataMatch Match;
        internal readonly Meetings Found;
        internal readonly bool MayHaveMet;
        internal readonly Dictionary<RectTransform, Side> Sides = new();
        internal RectTransform? Box;
        internal IEnumerator<bool>? Search;
        internal readonly Frames.Turn Turn = new();
        private readonly long _day = Day; // The date is also a clock, so only its day counts.
        private readonly IntPtr _teams = DataTeams.List.Pointer;
        private readonly string _id, _one, _two;

        internal Opening(PopupStartDebugMatch window, DataMatch match, DataTeam ours, DataTeam theirs)
        {
            (Window, Match, Found) = (window, match, new Meetings(ours, new(), new()));
            (_id, _one, _two) = (match.Id, match.Team1Id, match.Team2Id);
            // Take the line-up and our list now. Find is an iterator, so none of the search runs in Init.
            var five = theirs.GetMainSquadPlayers().Snapshot().Select(p => p.Id).ToList();
            var history = (TeamStatsDatabase.Get(ours.Id)?.OverAll?._matchHistory).Snapshot();
            MayHaveMet = five.Count >= Enough && history.Count > 0;
            Search = Find(Found, five, history).GetEnumerator();
        }

        private static long Day => new DateTime(GlobalValues.CurrentDate.Ticks).Date.Ticks;

        internal bool Current => _open == this && _on.Value && Window != null && Window.gameObject.activeInHierarchy
            && Window._canvasGo != null && Window._canvasGo.activeInHierarchy
            && Window._holderCg != null && Window._holderCg.gameObject.activeInHierarchy
            && GameEvents.IsCareerOpen && SceneController.Instance?.CurrentState == GameState.Managing
            && !WorldHandover.InProgress && !CalendarController.IsDayBeingComputed
            && DataTeams.List?.Pointer == _teams && Day == _day
            && Window._currentMatch?.Pointer == Match.Pointer && GlobalValues.CurrentMatch?.Pointer == Match.Pointer && !Match.IsMatchOver;

        // Avoid copying three IL2CPP strings every frame once the result is on screen.
        internal bool SameTeams => Match.Id == _id && Match.Team1Id == _one && Match.Team2Id == _two;
    }

    /// <summary>Call it where its row belongs on the Ratings page, and after the panels that go above its table.</summary>
    internal static void Add(ConfigFile file)
    {
        _on = file.Bind("Ratings", "HeadToHead", true, "Shows your record against the other team's line-up before a match, and lists your meetings first in the side panels.");
        ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
            .Toggle(T("Head to head before a match"), _on, T("Shows your record against the other team's line-up in the window before a match, and lists your meetings with them first in the side panels."));
        MatchPanels.Add(Plugin.Id, () => _on.Value, Draw);
        var harmony = new Harmony(Plugin.Id + ".head-to-head");
        try
        {
            var opened = AccessTools.Method(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.Init));
            if (OtherMods.HasReplaced(opened, "Head to head")) return;
            Frames.Attach(harmony, typeof(HeadToHead), nameof(Tick));
            harmony.Patch(opened, prefix: new HarmonyMethod(typeof(HeadToHead), nameof(Begin)));
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Head to head could not be added, probably after a game update: {e}");
            return;
        }
        try
        {
            // Without this one, Tick notices a frame later that the window is gone.
            var closed = AccessTools.Method(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.Close));
            if (!OtherMods.HasReplaced(closed, "Head to head")) harmony.Patch(closed, prefix: new HarmonyMethod(typeof(HeadToHead), nameof(Closing)));
            var filled = AccessTools.Method(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.FillHistoryColumn));
            if (!OtherMods.HasReplaced(filled, "Head to head"))
                harmony.Patch(filled, new HarmonyMethod(typeof(HeadToHead), nameof(Filling)), new HarmonyMethod(typeof(HeadToHead), nameof(Filled)));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Head to head could not be added to the side panels, probably after a game update: {e}"); }
    }

    private static void Begin(PopupStartDebugMatch __instance)
    {
        try
        {
            Drop();
            (Reads, MostReads) = (0, 0);
            if (!_on.Value || GlobalValues.CurrentMatch is not { } match) return;
            var first = DataTeam.IsOwnedByUser(match.Team1Id);
            if (!first && !DataTeam.IsOwnedByUser(match.Team2Id)) return;
            var (ours, theirs) = first ? (match.Team1, match.Team2) : (match.Team2, match.Team1);
            _open = new Opening(__instance, match, ours, theirs);
        }
        catch (Exception e) { Drop(e); }
    }

    private static void Closing(PopupStartDebugMatch __instance)
    {
        if (_open?.Window == __instance) Drop();
    }

    private static void Drop(Exception? error = null)
    {
        var old = _open;
        _open = null;
        if (old != null)
        {
            try
            {
                if (old.Box != null) old.Box.gameObject.SetActive(false);
                foreach (var side in old.Sides.Values) side.Restore();
            }
            catch (Exception e) { error ??= e; }
        }
        if (error != null) Plugin.Logger.LogError($"Could not show head to head: {error}");
    }

    internal static bool Pending => _open?.Search != null;
    internal static bool HoldForTests { get; set; }
    internal static int Reads { get; private set; } // Of matches and their maps, since the window opened. For the tests.
    internal static int MostReads { get; private set; } // In one frame.

    // After input and the popup's fade. Wait until a frame with the holder visible has actually been rendered.
    private static void Tick()
    {
        if (_open is not { } opening) return;
        try
        {
            if (!opening.Current) { Drop(); return; }
            if (opening.Search is not { } search) return;
            if (!opening.SameTeams) { Drop(); return; }
            if (HoldForTests || opening.Window._holderCg.alpha <= 0f) return;
            if (SaveWriter._writer is { IsAlive: true }) return; // A read from disk would wait until the whole save is written.
            if (!opening.Turn.Comes()) return;

            var until = Frames.Budget;
            var before = Reads;
            var more = false;
            while (search.MoveNext())
                if (search.Current || Stopwatch.GetTimestamp() >= until) { more = true; break; }
            MostReads = Math.Max(MostReads, Reads - before);
            if (more) return;

            opening.Search = null;
            if (!opening.Current || !opening.SameTeams) { Drop(); return; }
            if (opening.Box != null)
            {
                var box = opening.Box;
                for (var i = box.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(box.GetChild(i).gameObject);
                Panel.DrawIn(box, panel => Table(panel, opening.Found));
            }
            foreach (var side in opening.Sides.Values) TryAddMeetings(opening, side);
        }
        catch (Exception e) { Drop(e); }
    }

    /// <summary>
    /// A meeting is a finished match that counts, in which our club played one side and at least three of their five the other, for whichever
    /// team. Yield true immediately after reading a match or its maps, false at the other places where a frame's work can end.
    /// </summary>
    private static IEnumerable<bool> Find(Meetings found, List<string> five, List<string> history)
    {
        var ours = found.Ours;
        var theirMatches = new List<HashSet<string>>(five.Count);
        foreach (var player in five)
        {
            var games = PlayerStatsDatabase.Get(player)?.OverAll?._matchHistory;
            var count = games?.Count ?? 0;
            var ids = new HashSet<string>(count);
            for (var i = 0; i < count; i++)
            {
                ids.Add(games![i]);
                yield return false;
            }
            theirMatches.Add(ids);
        }
        for (var i = history.Count - 1; i >= 0; i--)
        {
            yield return false;
            var id = history[i];
            if (!Candidate(theirMatches, id)) continue;
            Reads++;
            var past = MatchStorage.Get(id);
            yield return true; // This can open a file too.
            if (past is not { IsMatchOver: true, ByTechicalIssue: false } || past.Type is TypeMatch.TRAINING or TypeMatch.QUALIFICATION) continue;
            var date = new DateTime(past.Date.Ticks);
            var thisYear = date.Year == Seasons.ThisYear;
            if (!thisYear && found.Newest.Count >= Listed) break;
            var home = past.Team1Id == ours.Id;
            if (!home && past.Team2Id != ours.Id) continue;
            Reads++;
            var played = Played(past, five, home ? past.Team2Id : past.Team1Id);
            yield return true;
            if (!played) continue;
            var meeting = new Meeting(past, date, past.WinnerId == ours.Id, home ? past.Team1Score : past.Team2Score, home ? past.Team2Score : past.Team1Score);
            if (thisYear) found.ThisYear.Add(meeting);
            if (found.Newest.Count < Listed) found.Newest.Add(meeting);
        }
    }

    // No predicate or enumerator allocation for each match in the club's history.
    private static bool Candidate(List<HashSet<string>> histories, string id)
    {
        var needed = Enough;
        for (var i = 0; histories.Count - i >= needed; i++)
            if (histories[i].Contains(id) && --needed == 0) return true;
        return false;
    }

    private static bool Played(DataMatch match, List<string> five, string side)
    {
        var played = new HashSet<string>();
        foreach (var map in match.MapStats.Snapshot())
            foreach (var id in five)
                if (map?._playerStats != null && map._playerStats.ContainsKey(id) && map.GetPlayerTeam(id) == side) played.Add(id);
        return played.Count >= Enough;
    }

    private static void Draw(DataMatch match, Panel panel)
    {
        if (_open is not { } opening || opening.Match.Pointer != match.Pointer) return;
        try
        {
            opening.Box = null; // An odds change has removed the old box.
            if (!opening.Current || !opening.SameTeams) { Drop(); return; }
            if (MatchPanels.ShowsOdds && MatchReport.ButtonShown) return;
            panel.Box(box =>
            {
                opening.Box = box;
                box.name = "QualityHeadToHeadTable";
                // Box leaves its ten-pixel gap after the content. The original table had that gap before it.
                box.anchoredPosition += Vector2.down * 10f;
                return Panel.DrawIn(box, part =>
                {
                    if (opening.Search == null)
                    {
                        Table(part, opening.Found);
                        // The room kept while reading stays, or Report would jump at the next change of the odds.
                        if (!MatchPanels.ShowsOdds && opening.MayHaveMet && opening.Found.Newest.Count == 0) part.Space(40f);
                    }
                    else if (MatchPanels.ShowsOdds)
                        part.Table(new(T("Head to head")), new(T("still reading"), 160f, Right: true));
                    else
                    {
                        part.Table(new Column(T("Head to head"))).Row(new Cell[] { new(T("Still reading older matches."), Tone.Soft) });
                        if (opening.MayHaveMet) part.Space(40f); // Reserve the second row so Report stays still.
                    }
                });
            });
        }
        catch (Exception e) { Drop(e); }
    }

    private static void Table(Panel panel, Meetings meetings)
    {
        var year = Seasons.ThisYear;
        var now = meetings.ThisYear;
        var last = meetings.Newest.FirstOrDefault();
        var (won, lost) = (now.Count(m => m.Won), now.Count(m => !m.Won));
        // With the odds shown the game's VS is higher up, so only the titles are left.
        if (MatchPanels.ShowsOdds)
        {
            var brief = now.Count > 0 ? T($"{won} : {lost}") : last != null ? T($"Last {last.Score} : {last.RivalScore}") : T("First meeting");
            panel.Table(new(T($"Head to head · {year}")), new(brief, 130f, Right: true));
        }
        else if (last == null)
            panel.Table(new Column(T("Head to head"))).Row(new Cell[] { new(T("First meeting with this line-up"), Tone.Soft) });
        else if (now.Count == 0)
        {
            panel.Table(new(T($"Head to head · {year}")), new("", 90f, Right: true));
            panel.Row(new Cell[] { new(T("No meetings yet this year"), Tone.Soft), "" });
            panel.Row(new Cell[] { T($"Last meeting, {last.Date:dd.MM.yyyy}"), new(T($"{last.Score} : {last.RivalScore}"), last.Won ? Tone.Good : Tone.Bad) });
        }
        else
        {
            panel.Table(new(T($"Head to head · {year}")), new(T("Won"), 90f, Right: true), new(T("Lost"), 90f, Right: true));
            Row(T("Series"), won, lost);
            Row(T("Maps"), now.Sum(m => m.Score), now.Sum(m => m.RivalScore));
        }

        void Row(string label, int w, int l) => panel.Row(new Cell[] { label, new($"{w}", w > 0 ? Tone.Good : Tone.Normal), new($"{l}", l > 0 ? Tone.Bad : Tone.Normal) });
    }

    /// <summary>The game destroys the rows that are there at the end of the frame, and adds its own after them.</summary>
    private static void Filling(RectTransform holder, out int __state) => __state = holder != null ? holder.childCount : 0;

    private sealed record Side(RectTransform Holder, ScrollRect Scroll, TMP_Text Empty, DataTeam Team, List<GameObject> Rows)
    {
        internal readonly List<GameObject> Added = new();
        internal readonly List<GameObject> Hidden = new();
        private readonly bool _empty = Empty != null && Empty.gameObject.activeSelf;

        // Keep the original matches in their original order, including any displaced by a meeting.
        internal void Restore()
        {
            if (Added.Count == 0 || Holder == null) return;
            foreach (var item in Added)
            {
                if (item == null) continue;
                item.SetActive(false);
                UnityEngine.Object.Destroy(item);
            }
            foreach (var row in Hidden)
                if (row != null) row.SetActive(true);
            if (Empty != null) Empty.gameObject.SetActive(_empty);
            Resize(Holder);
        }
    }

    private static void Filled(PopupStartDebugMatch __instance, RectTransform holder, ScrollRect scroll, TMP_Text emptyLabel, DataTeam team, int __state)
    {
        if (_open is not { } opening || opening.Window != __instance || holder == null || team == null) return;
        try
        {
            if (!opening.Current || !opening.SameTeams) { Drop(); return; }
            // The index of the first new row will be wrong next frame. Keep the actual rows of this fill.
            for (var i = 0; i < __state; i++) holder.GetChild(i).gameObject.SetActive(false);
            var rows = Enumerable.Range(__state, holder.childCount - __state).Select(i => holder.GetChild(i).gameObject).ToList();
            var side = new Side(holder, scroll, emptyLabel, team, rows);
            opening.Sides[holder] = side;
            if (opening.Search == null) TryAddMeetings(opening, side);
        }
        catch (Exception e) { Drop(e); }
    }

    // An error in one list leaves the table and the other list alone.
    private static void TryAddMeetings(Opening opening, Side side)
    {
        try { AddMeetings(opening, side); }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Head to head could not be added to a side panel: {e}");
            try { side.Restore(); }
            catch (Exception again) { Plugin.Logger.LogError($"A side panel could not be put back: {again}"); }
        }
    }

    private static void AddMeetings(Opening opening, Side side)
    {
        var (holder, scroll, emptyLabel, team, theirs) = side;
        var meetings = opening.Found;
        if (meetings.Newest.Count == 0 || holder == null || !opening.Current) return;
        var prefab = opening.Window._historyRowPrefab;
        var added = side.Added;
        var ourPanel = team.Id == meetings.Ours.Id;

        Heading(side, prefab, T("Against this line-up"));
        for (var i = 0; i < meetings.Newest.Count; i++)
        {
            var row = UnityEngine.Object.Instantiate(prefab, holder);
            added.Add(row.gameObject);
            Fill(row, i, meetings.Newest[i], team, meetings.Ours, ourPanel);
        }

        var listed = meetings.Newest.Select(m => m.Match.Id).ToHashSet();
        var others = theirs.Where(row => row.GetComponent<HomeMatchObj>() is not { } shown || !listed.Contains(shown.matchId)).ToList();
        if (others.Count > 0) Heading(side, prefab, T("Other matches"));

        // Nothing of the game's is touched before all of ours is made.
        // Leave the top at the top. Further down, keep the first surviving visible row in place.
        var position = holder.anchoredPosition;
        var anchor = position.y > 1f ? others.Select(row => row.GetComponent<RectTransform>())
            .FirstOrDefault(row => position.y + row.anchoredPosition.y - row.rect.height * row.pivot.y < 0f) : null; // Its lower edge is below the top of the view.
        var before = anchor != null ? anchor.anchoredPosition.y : 0f;
        foreach (var row in theirs.Except(others))
        {
            side.Hidden.Add(row);
            row.SetActive(false);
        }
        for (var i = added.Count - 1; i >= 0; i--) added[i].transform.SetAsFirstSibling();
        if (emptyLabel != null) emptyLabel.gameObject.SetActive(false);
        Resize(holder);
        if (anchor != null) position.y += before - anchor.anchoredPosition.y;
        holder.anchoredPosition = position;
        // The game's end-of-frame check may already have detached the scrollbar for a short list.
        if (scroll != null && scroll.verticalScrollbar == null)
        {
            var view = scroll.viewport != null ? scroll.viewport : scroll.GetComponent<RectTransform>();
            if (view != null && holder.rect.height > view.rect.height) PopupStartDebugMatch.ReattachHistoryScrollbar(scroll);
        }
    }

    private static void Resize(RectTransform holder)
    {
        if (holder.GetComponent<VerticalLayoutGroup>() == null) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(holder);
        if (holder.GetComponent<ContentSizeFitter>() == null)
            holder.sizeDelta = new Vector2(holder.sizeDelta.x, LayoutUtility.GetPreferredHeight(holder));
    }

    private static void Heading(Side side, HomeMatchObj row, string text)
    {
        const float height = 24f;
        var box = new GameObject("QualityHeadToHead").AddComponent<RectTransform>();
        side.Added.Add(box.gameObject);
        box.SetParent(side.Holder, false);
        box.sizeDelta = new Vector2(row.rt.sizeDelta.x, height);
        var size = box.gameObject.AddComponent<LayoutElement>();
        size.minHeight = size.preferredHeight = height;
        NativeUi.Text(box, text, 14f, Tone.Soft).Place(8f, 3f);
    }

    /// <summary>The same as the game does for the rows of this list.</summary>
    private static void Fill(HomeMatchObj row, int number, Meeting meeting, DataTeam panel, DataTeam ours, bool ourPanel)
    {
        var match = meeting.Match;
        // Looking up a tournament from a past year opens that whole year, and so would the row's logo.
        var isRecent = meeting.Date.Year == Seasons.ThisYear;
        var name = isRecent ? DataTournaments.Get(match.TournamentId)?.Name ?? "" : Seasons.KnownTournamentName(match.TournamentId, ours.Id);
        var stage = CreatorDataEmails.Emails?.GetMatchTypeName(match.Type) ?? "";
        if (name.Length == 0) (name, stage) = (stage, ""); // Or the line would start with the game's separator.
        var (one, two) = (match.Team1Score, match.Team2Score);
        var color = Color.white;
        if (ColorUtility.TryParseHtmlString(panel.HexColor, out var parsed)) color = parsed;
        row.Setup(match.Id, isRecent ? match.TournamentId : "", name, stage,
            match.Team1Id, one > two ? $"<b>{one}</b> : {two}" : $"{one} : <b>{two}</b>", match.Team2Id, number, !ourPanel,
            ColorDatabase.GetHightlightColor(color), one > two ? 0 : 1);
        row.SetDate(meeting.Date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture));
        row.SetResultTint(true, meeting.Won == ourPanel);
    }
}
