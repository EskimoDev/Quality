using System;
using System.Collections.Generic;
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
    private static (string Match, Meetings? Found)? _found; // Worked out once for each opened window.

    /// <summary>Call it where its row belongs on the Ratings page, and after the panels that go above its table.</summary>
    internal static void Add(ConfigFile file)
    {
        _on = file.Bind("Ratings", "HeadToHead", true, "Shows your record against the other team's line-up before a match, and lists your meetings first in the side panels.");
        ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
            .Toggle(T("Head to head before a match"), _on, T("Shows your record against the other team's line-up in the window before a match, and lists your meetings with them first in the side panels."));
        MatchPanels.Add(Plugin.Id, () => _on.Value, Draw);
        try
        {
            var harmony = new Harmony(Plugin.Id + ".head-to-head");
            var opened = AccessTools.Method(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.Init));
            var filled = AccessTools.Method(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.FillHistoryColumn));
            if (OtherMods.HasReplaced(opened, "Head to head") || OtherMods.HasReplaced(filled, "Head to head")) return;
            harmony.Patch(opened, prefix: new HarmonyMethod(typeof(HeadToHead), nameof(Opening)));
            harmony.Patch(filled, new HarmonyMethod(typeof(HeadToHead), nameof(Filling)), new HarmonyMethod(typeof(HeadToHead), nameof(Filled)));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Head to head could not be added to the side panels, probably after a game update: {e}"); }
    }

    private static void Opening() => _found = null;

    private static Meetings? Of(DataMatch match)
    {
        if (_found is { } kept && kept.Match == match.Id) return kept.Found;
        var found = Find(match);
        _found = (match.Id, found);
        return found;
    }

    /// <summary>
    /// A meeting is a finished match that counts, in which our club played one side and at least three of their five the other, for whichever
    /// team. Null if neither team is ours.
    /// </summary>
    private static Meetings? Find(DataMatch match)
    {
        var first = DataTeam.IsOwnedByUser(match.Team1Id);
        if (!first && !DataTeam.IsOwnedByUser(match.Team2Id)) return null;
        var (ours, theirs) = first ? (match.Team1, match.Team2) : (match.Team2, match.Team1);
        var found = new Meetings(ours, new(), new());
        // The players of the window's squad column, and the game's own lists of matches, so that few records have to be read from disk.
        var five = theirs.GetMainSquadPlayers().Snapshot().Select(p => p.Id).ToList();
        var theirMatches = five.Select(id => (PlayerStatsDatabase.Get(id)?.OverAll?._matchHistory?.Snapshot() ?? new List<string>()).ToHashSet()).ToList();
        var history = TeamStatsDatabase.Get(ours.Id)?.OverAll?._matchHistory?.Snapshot() ?? new List<string>(); // Oldest first.
        for (var i = history.Count - 1; i >= 0; i--)
        {
            var id = history[i];
            if (theirMatches.Count(matches => matches.Contains(id)) < Enough) continue;
            if (MatchStorage.Get(id) is not { IsMatchOver: true, ByTechicalIssue: false } past || past.Type is TypeMatch.TRAINING or TypeMatch.QUALIFICATION) continue;
            var date = new DateTime(past.Date.Ticks);
            var thisYear = date.Year == Seasons.ThisYear;
            if (!thisYear && found.Newest.Count >= Listed) break;
            var home = past.Team1Id == ours.Id;
            if (!home && past.Team2Id != ours.Id || !Played(past, five, home ? past.Team2Id : past.Team1Id)) continue;
            var meeting = new Meeting(past, date, past.WinnerId == ours.Id, home ? past.Team1Score : past.Team2Score, home ? past.Team2Score : past.Team1Score);
            if (thisYear) found.ThisYear.Add(meeting);
            if (found.Newest.Count < Listed) found.Newest.Add(meeting);
        }
        return found;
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
        // With the odds shown there isn't room for this and the report's button.
        if (MatchPanels.ShowsOdds && MatchReport.ButtonShown || Of(match) is not { } meetings) return;
        var year = Seasons.ThisYear;
        var now = meetings.ThisYear;
        var last = meetings.Newest.FirstOrDefault();
        var (won, lost) = (now.Count(m => m.Won), now.Count(m => !m.Won));
        panel.Space();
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

    private static void Filled(PopupStartDebugMatch __instance, RectTransform holder, TMP_Text emptyLabel, DataTeam team, int __state)
    {
        var added = new List<GameObject>();
        try
        {
            if (!_on.Value || holder == null || team == null || __instance._currentMatch is not { } match) return;
            if (Of(match) is not { Newest.Count: > 0 } meetings) return;
            var theirs = Enumerable.Range(__state, holder.childCount - __state).Select(i => holder.GetChild(i).gameObject).ToList();
            var ourPanel = team.Id == meetings.Ours.Id;

            var above = Heading(holder, __instance._historyRowPrefab, T("Against this line-up"));
            added.Add(above);
            var rows = meetings.Newest.Select((meeting, i) =>
            {
                var row = UnityEngine.Object.Instantiate(__instance._historyRowPrefab, holder);
                added.Add(row.gameObject);
                Fill(row, i, meeting, team, meetings.Ours, ourPanel);
                return row.gameObject;
            }).ToList();

            var listed = meetings.Newest.Select(m => m.Match.Id).ToHashSet();
            var others = theirs.Where(row => row.GetComponent<HomeMatchObj>() is not { } shown || !listed.Contains(shown.matchId)).ToList();
            var below = others.Count > 0 ? Heading(holder, __instance._historyRowPrefab, T("Other matches")) : null;
            if (below != null) added.Add(below);

            // Nothing of the game's is touched before all of ours is made.
            for (var i = 0; i < __state; i++) holder.GetChild(i).gameObject.SetActive(false); // Not part of the layout any more.
            foreach (var row in theirs.Except(others))
            {
                row.SetActive(false);
                UnityEngine.Object.Destroy(row);
            }
            foreach (var item in rows.Prepend(above).Concat(below == null ? others : others.Prepend(below))) item.transform.SetAsLastSibling();
            if (emptyLabel != null) emptyLabel.gameObject.SetActive(false);
            // The content grows by itself. Without the part that does that, its height is set here, or the list couldn't scroll.
            if (holder.GetComponent<ContentSizeFitter>() == null && holder.GetComponent<VerticalLayoutGroup>() != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(holder);
                holder.sizeDelta = new Vector2(holder.sizeDelta.x, LayoutUtility.GetPreferredHeight(holder));
            }
        }
        catch (Exception e)
        {
            // The game's list stays as it was.
            foreach (var item in added)
            {
                item.SetActive(false);
                UnityEngine.Object.Destroy(item);
            }
            Plugin.Logger.LogError($"Head to head could not be added to a side panel: {e}");
        }
    }

    private static GameObject Heading(RectTransform holder, HomeMatchObj row, string text)
    {
        const float height = 24f;
        var box = new GameObject("QualityHeadToHead").AddComponent<RectTransform>();
        box.SetParent(holder, false);
        box.sizeDelta = new Vector2(row.rt.sizeDelta.x, height);
        var size = box.gameObject.AddComponent<LayoutElement>();
        size.minHeight = size.preferredHeight = height;
        NativeUi.Text(box, text, 14f, Tone.Soft).Place(8f, 3f);
        return box.gameObject;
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
