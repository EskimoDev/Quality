using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QualityLib;
using UnityEngine;

namespace Quality;

/// <summary>
/// The trophy room, which opens at once and gets its trophies from the newest year back. The game looks up every tournament the club ever
/// played before it shows the room, and that opens every past year. Here the room gets the newest year with a trophy as soon as it is read,
/// and all the others together at the end. Each time it is filled the game builds the whole 3D room again, so it isn't done for every year.
/// </summary>
internal static class StagedTrophies
{
    private const string Part = "Trophy room in stages";

    /// <summary>One search through a club's tournaments for a room.</summary>
    /// <param name="Quiet">The room shows everything already, and is only filled again if the number of trophies has changed. So does the game.</param>
    private sealed record Search(TrophyRoomWindow Window, DataTeam Team, bool Quiet)
    {
        internal readonly List<TrophyRoomEntry> Found = new();
        internal readonly Frames.Turn Turn = new();
        internal readonly Frames.World World = Frames.World.Now;
        internal IEnumerator<bool>? Years;
        internal int Shown; // How many of the found ones are in the room, or -1 if it holds those of an earlier search.
        internal View? Opened; // How the room looked right after the first ones came.
        internal (TMPro.TMP_Text Line, string Text)? Label; // What the game wrote where the waiting line is now.

        internal bool IsShown => Window != null && Window.isActiveAndEnabled && Window._panel != null && Frames.InCareer && Window._team?.Pointer == Team.Pointer;
    }

    private static Search? _search;
    private static TrophyRoomWindow? _unfinished; // Its trophies aren't all there, even if the search was given up.
    private static (TrophyRoomWindow Window, DataTeam Team)? _opening;
    private static string? _chosen; // The trophy to show while the room is filled again.

    internal static bool Pending => _search is not null;

    /// <summary>How often a room was filled and how many years were read. For the tests.</summary>
    internal static int Fills { get; private set; }
    internal static int Years { get; private set; }

    internal static void Attach()
    {
        try
        {
            System.Reflection.MethodInfo Of(string name) => AccessTools.DeclaredMethod(typeof(TrophyRoomWindow), name) ?? throw new MissingMethodException(nameof(TrophyRoomWindow), name);
            HarmonyMethod Ours(string name) => new(typeof(StagedTrophies), name);
            var (build, clear, texts) = (Of(nameof(TrophyRoomWindow.BuildIfNeeded)), Of(nameof(TrophyRoomWindow.ClearFilter)), Of(nameof(TrophyRoomWindow.ApplyTexts)));
            var (show, renew, enable) = (Of(nameof(TrophyRoomWindow.Show)), Of(nameof(TrophyRoomWindow.Renew)), Of("OnEnable"));
            if (new[] { build, clear, texts, show, renew, enable }.Any(method => OtherMods.HasReplaced(method, Part))) return;
            var harmony = new Harmony(Plugin.Id + ".staged-trophies");
            Frames.Attach(harmony, typeof(StagedTrophies), nameof(Tick));
            harmony.Patch(clear, prefix: Ours(nameof(Emptied)));
            harmony.Patch(texts, postfix: Ours(nameof(Texts)));
            harmony.Patch(show, prefix: Ours(nameof(Choose)));
            harmony.Patch(enable, postfix: Ours(nameof(Enabled)));
            harmony.Patch(renew, prefix: Ours(nameof(Renewing)));
            // Last, because it needs the first one.
            harmony.Patch(build, postfix: Ours(nameof(Opening)));
        }
        catch (Exception e) { Plugin.Logger.LogError($"{Part} could not be added, probably after a game update: {e}"); }
    }

    // Opening the room. Init calls BuildIfNeeded, Collect(_team?.Id), ClearFilter, CollectFilterOptions and ApplyFilter. Without a team, Collect
    // gives two empty lists and reads nothing. So the team is away just between the two calls around it, and Collect itself stays as it is.

    private static void Opening(TrophyRoomWindow __instance)
    {
        PutTeamBack();
        (_search, _unfinished) = (null, null);
        if (!Speed.FasterTrophies || !Frames.InCareer || __instance._team is not { } team) return;
        _opening = (__instance, team);
        __instance._team = null;
    }

    private static void Emptied(TrophyRoomWindow __instance)
    {
        if (_opening is not { } opening) return; // The player's own reset of the filter.
        PutTeamBack();
        if (opening.Window.Pointer == __instance.Pointer) Begin(__instance, opening.Team, quiet: false);
    }

    private static void PutTeamBack()
    {
        if (_opening is not { } opening) return;
        _opening = null;
        if (opening.Window != null && opening.Window._team == null) opening.Window._team = opening.Team;
    }

    /// <summary>Only if Init failed halfway or went another way.</summary>
    private static void Recover(TrophyRoomWindow window, DataTeam team)
    {
        PutTeamBack();
        try
        {
            if (window != null && window.isActiveAndEnabled && window._panel != null && window._all is { Featured: not null, Minor: not null }) Begin(window, team, quiet: false);
        }
        catch (Exception e) { Plugin.Logger.LogError($"The trophy room was not opened completely: {e}"); }
    }

    private static bool IsUnfinished(TrophyRoomWindow window) => _unfinished is { } room && room.Pointer == window.Pointer;

    private static int CountIn(TrophyRoomWindow window) => window._all is { } all ? (all.Featured?.Count ?? 0) + (all.Minor?.Count ?? 0) : 0;

    private static void Begin(TrophyRoomWindow window, DataTeam team, bool quiet)
    {
        if (!quiet) _unfinished = window;
        var opened = _search is { } old && old.Window.Pointer == window.Pointer ? old.Opened : null; // A renewed room is still as untouched as before.
        var search = new Search(window, team, quiet) { Shown = quiet || CountIn(window) > 0 ? -1 : 0, Opened = opened };
        search.Years = Read(team.Id, search.Found).GetEnumerator(); // An iterator, so nothing is read yet.
        _search = search;
    }

    /// <summary>The page is Init's whenever the game opens it. This is for a room that was left halfway and comes back in another way.</summary>
    private static void Enabled(TrophyRoomWindow __instance)
    {
        if (_search is null && IsUnfinished(__instance) && __instance._team is { } team) Begin(__instance, team, quiet: false);
    }

    /// <summary>The game reads everything again, and fills the room again if the number of trophies has changed. This does the same over some frames.</summary>
    private static bool Renewing(TrophyRoomWindow __instance)
    {
        if (!Speed.FasterTrophies || !Frames.InCareer)
        {
            (_search, _unfinished) = (null, null); // The game reads all of it now.
            return true;
        }
        if (!__instance.isActiveAndEnabled || __instance._panel == null || __instance._team is not { } team) return true; // It does nothing then.
        try
        {
            Begin(__instance, team, quiet: !IsUnfinished(__instance)); // The texts follow at the end, as in the game.
            return false;
        }
        catch (Exception e)
        {
            (_search, _unfinished) = (null, null);
            Plugin.Logger.LogError($"The trophy room could not be renewed in stages, so the game does it at once: {e}");
            return true;
        }
    }

    private static void Tick()
    {
        if (_opening is { } missed) Recover(missed.Window, missed.Team);
        if (_search is not { } search) return;
        try
        {
            if (!search.IsShown) { _search = null; return; }
            if (Frames.IsBusy) return;
            var now = Frames.World.Now;
            if (now.Teams != search.World.Teams) { (_search, _unfinished) = (null, null); return; } // Another career. Its page opens its own room.
            if (!Speed.FasterTrophies) { Complete(search, null); return; }
            if (Frames.HoldForTests) return;
            if (now.Day != search.World.Day) { Begin(search.Window, search.Team, search.Quiet); return; }
            if (!search.Turn.Comes()) return;

            if (search.Years is { } years)
            {
                if (years.MoveNext())
                {
                    if (search is { Quiet: false, Shown: 0, Found.Count: > 0 })
                    {
                        Fill(search);
                        search.Opened = View.Of(search.Window);
                    }
                    return;
                }
                search.Years = null;
            }

            // Not under an open menu, and not between typing and the game's own search a moment later.
            if (search.Window._menu != null || search.Window._queryAt > 0f) return;
            _search = null;
            if (search.Quiet)
            {
                if (search.Found.Count != CountIn(search.Window)) Fill(search);
                else search.Window.ApplyTexts();
                return;
            }
            _unfinished = null;
            if (search.Found.Count != search.Shown) Fill(search);
            else if (search.Label is { } label && label.Line != null) label.Line.text = label.Text; // ApplyTexts would look the chosen trophy up again, and that can open a year.
            else search.Window.ApplyTexts();
        }
        catch (Exception e) { Complete(search, e); }
    }

    // Reading

    /// <summary>
    /// The same as the game's Collect, except for the order in which it reads. No two of its trophies are equal to its sorting, so the order
    /// makes no difference to the shelves. It stops after each year. All of a year's tournaments are in one file, and only the first opens it.
    /// </summary>
    private static IEnumerable<bool> Read(string team, List<TrophyRoomEntry> found)
    {
        if (string.IsNullOrEmpty(team)) yield break; // The game's statistics would make a new entry for it.
        var history = (TeamStatsDatabase.Get(team)?._tournamentHistory).Snapshot();
        var storage = DataTournaments.Instance;
        storage.LoadIndexIfNeeded();
        var files = storage._indexMap;
        string FileOf(string id) => files != null && files.TryGetValue(id, out var file) ? file : ""; // Without a file the game finds nothing.
        var years = history.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal)
            .GroupBy(FileOf, StringComparer.Ordinal).OrderByDescending(year => year.Key, StringComparer.Ordinal).ToList();
        // From the newest back until there is something to show, and then from the oldest on. The game keeps only the last year it opened, and
        // the room ends on its best trophy, which is more often from a late year. So that one needn't be opened again.
        while (years.Count > 0)
        {
            var next = found.Count == 0 ? 0 : years.Count - 1;
            var year = years[next];
            years.RemoveAt(next);
            Years++;
            foreach (var id in year)
            {
                if (DataTournaments.Get(id) is not { } tournament) continue;
                var place = TrophyRoomData.PlaceOf(tournament, team);
                if (place is < 1 or > 3) continue;
                found.Add(new TrophyRoomEntry
                {
                    TournamentId = id, TournamentName = tournament.Name, LogoKey = tournament.LogoKey, Place = place, Tier = tournament.Tier,
                    CupId = tournament.CupId, DateEnd = tournament.DateEnd, IsLan = tournament.IsLan, City = tournament.City, Country = tournament.Country,
                    Money = TrophyRoomData.MoneyOf(tournament, team), MvpId = tournament.MVPId,
                    OpponentTeamId = TrophyRoomData.FinalOpponentOf(tournament, place), Featured = TrophyRoomData.IsFeatured(tournament.Tier),
                });
            }
            yield return true;
        }
    }

    private static List<TrophyRoomEntry> InOrder(IEnumerable<TrophyRoomEntry> found) => found
        .OrderByDescending(entry => TrophyRoomData.Significance(entry))
        .ThenByDescending(entry => entry.DateEnd.Ticks)
        .ThenBy(entry => entry.TournamentId, StringComparer.Ordinal).ToList();

    // Showing

    private static void Fill(Search search)
    {
        search.Shown = search.Found.Count;
        Fill(search.Window, InOrder(search.Found), search.Opened);
    }

    /// <param name="opened">If the room still looks like this, the player has touched nothing, and it opens on its best trophy as the game's does.</param>
    /// <param name="keepView">False after an error, which may have come from there.</param>
    private static void Fill(TrophyRoomWindow window, List<TrophyRoomEntry> trophies, View? opened, bool keepView = true)
    {
        var view = keepView ? View.Of(window) : null;
        if (view != null && view == opened) view = null;
        // The room keeps its two lists. The game copies from them what the filter lets through.
        var (featured, minor) = (window._all.Featured, window._all.Minor);
        featured.Clear();
        minor.Clear();
        foreach (var entry in trophies)
        {
            var row = entry.Featured ? featured : minor;
            entry.Rank = row.Count;
            row.Add(entry);
        }
        Fills++;
        window.CollectFilterOptions();
        _chosen = view?.Id;
        try { window.ApplyFilter(); } // Keeps the filter and the words in the search.
        finally { _chosen = null; }
        view?.Restore(window);
    }

    /// <summary>ApplyFilter always shows the first trophy at its end. Here it shows the one from before, if the filter still lets it through.</summary>
    private static void Choose(TrophyRoomWindow __instance, ref int index)
    {
        if (_chosen is not { } id || index != 0) return;
        var order = __instance._order;
        for (var i = 0; i < order.Count; i++)
            if (order[i].TournamentId == id) { index = i; return; }
    }

    private static void Texts(TrophyRoomWindow __instance)
    {
        if (!IsUnfinished(__instance)) return;
        // Neither "no trophies" nor "nothing matches" is known yet. With trophies in the room, the line below them says that more can come.
        var line = __instance._order is { Count: > 0 } ? __instance._hint : __instance._empty;
        if (line == null) return;
        if (_search is { } search && search.Window.Pointer == __instance.Pointer) search.Label = (line, line.text);
        line.text = T("Still reading past years.");
    }

    /// <summary>The game's own search, in one go.</summary>
    private static void Complete(Search search, Exception? error)
    {
        (_search, _unfinished) = (null, null);
        try
        {
            if (search.IsShown)
            {
                if (search.Window._menu != null) search.Window.CloseMenu();
                var all = TrophyRoomData.Collect(search.Team.Id);
                Fill(search.Window, all.Featured.Snapshot().Concat(all.Minor.Snapshot()).ToList(), search.Opened, keepView: error == null);
            }
        }
        catch (Exception e)
        {
            error = error == null ? e : new AggregateException(error, e);
            _unfinished = search.Window; // It tries again the next time the room comes up.
        }
        if (error != null) Plugin.Logger.LogError($"The trophy room could not be filled in stages. The game was asked to read everything at once: {error}");
    }

    /// <summary>The trophy the player looks at, and where the camera is and goes. It is unknown without a trophy.</summary>
    /// <param name="Slot">Where the trophy stands along the row.</param>
    /// <param name="Middle">Half the height of the trophy and its pedestal, which gets lower when a better trophy comes.</param>
    private sealed record View(string Id, float Slot, float Middle, float X, float Distance, float EyeY, float LookY, float Z)
    {
        private (float X, float Distance, float EyeY, float LookY, float Z) _now; // Still on its way to those.

        // Without the way there, or a room would count as touched just because its camera is still settling.
        public bool Equals(View? other) => other != null && (Id, Slot, X, Distance, EyeY, LookY, Z) == (other.Id, other.Slot, other.X, other.Distance, other.EyeY, other.LookY, other.Z);
        public override int GetHashCode() => Id.GetHashCode();

        internal static View? Of(TrophyRoomWindow window)
        {
            var (stage, order, index) = (window._stage, window._order, window._shown);
            if (stage == null || order == null || index < 0 || index >= order.Count || index >= stage._slots.Count || index >= stage._focus.Count) return null;
            return new View(order[index].TournamentId, SlotOf(stage, index), MiddleOf(stage, index), stage._targetX, stage._targetDistance, stage._targetEyeY, stage._targetLookY, stage._targetZ)
            {
                _now = (stage._currentX, stage._currentDistance, stage._currentEyeY, stage._currentLookY, stage._currentZ),
            };
        }

        private static float SlotOf(TrophyRoomStage stage, int index) => stage._slots[index].transform.localPosition.x;

        private static float MiddleOf(TrophyRoomStage stage, int index)
        {
            var focus = stage._focus[index];
            return (focus.Bottom + focus.Top) / 2f;
        }

        /// <summary>Puts the camera where it was, seen from the trophy, which has moved along if others came before it.</summary>
        internal void Restore(TrophyRoomWindow window)
        {
            var (stage, order, index) = (window._stage, window._order, window._shown);
            if (stage == null || index < 0 || index >= order.Count || index >= stage._slots.Count || index >= stage._focus.Count || order[index].TournamentId != Id) return;
            var along = SlotOf(stage, index) - Slot;
            var up = Mathf.Abs(LookY - Middle) < 0.001f ? MiddleOf(stage, index) - Middle : 0f; // Only up close does it look at the trophy's middle.
            stage._targetX = Mathf.Clamp(X + along, stage._minX, stage._maxX);
            stage._currentX = Mathf.Clamp(_now.X + along, stage._minX, stage._maxX);
            (stage._targetDistance, stage._currentDistance) = (Distance, _now.Distance);
            (stage._targetEyeY, stage._currentEyeY) = (EyeY + up, _now.EyeY + up);
            (stage._targetLookY, stage._currentLookY) = (LookY + up, _now.LookY + up);
            (stage._targetZ, stage._currentZ) = (Z, _now.Z);
            stage.PlaceCamera(false); // Or this frame would still show the whole row.
        }
    }
}
