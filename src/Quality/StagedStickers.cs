using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using QualityLib;

namespace Quality;

/// <summary>
/// Stickers on a club's page, one card after the other. Each card looks up its tournament, which can open a whole past year. The game makes
/// them all before it shows the page. Here it makes everything else at once, and then the same cards in the same order over the next frames.
/// </summary>
internal static class StagedStickers
{
    private const string Part = "Stickers in stages";

    /// <summary>
    /// The game counts the generations of its sticker pictures from 0, and makes a section again whose number isn't the present one. This one
    /// never is, so a section that was left halfway gets all its cards the next time it is opened.
    /// </summary>
    private const int Unfinished = int.MinValue;

    /// <summary>What the game wanted to make a card from.</summary>
    private sealed record Card(StickerPayout Payout, EmailsDatabase Texts, string Caption, Il2CppSystem.Globalization.CultureInfo Culture);

    /// <summary>One Build of the section, and the cards it still needs.</summary>
    private sealed record Shelf(OrganizationStickersSection Section, DataTeam Team)
    {
        internal readonly Queue<Card> Left = new();
        internal readonly Frames.Turn Turn = new();
        internal readonly Frames.World World = Frames.World.Now;
        internal OrganizationWindow? Window;
        internal int Generation;

        internal bool IsShown => Section != null && Section.isActiveAndEnabled && Frames.InCareer
            && (Window is null || Window._team?.Pointer == Team.Pointer);
    }

    private static Shelf? _building, _shelf;
    private static OrganizationStickersSection? _again; // Shown and unfinished, with no Build of the game's on the way.
    private static bool _complete; // The game makes all cards itself.

    internal static bool Pending => _shelf is not null || _again is not null;

    internal static void Attach()
    {
        try
        {
            var type = typeof(OrganizationStickersSection);
            var build = AccessTools.DeclaredMethod(type, nameof(OrganizationStickersSection.Build));
            var card = AccessTools.DeclaredMethod(type, nameof(OrganizationStickersSection.Card));
            var clear = AccessTools.DeclaredMethod(type, nameof(OrganizationStickersSection.ClearRows));
            var enable = AccessTools.DeclaredMethod(type, "OnEnable");
            if (new[] { build, card, clear, enable }.Any(method => OtherMods.HasReplaced(method, Part))) return;
            var harmony = new Harmony(Plugin.Id + ".staged-stickers");
            Frames.Attach(harmony, typeof(StagedStickers), nameof(Tick));
            harmony.Patch(clear, prefix: new HarmonyMethod(typeof(StagedStickers), nameof(Clearing)));
            harmony.Patch(enable, postfix: new HarmonyMethod(typeof(StagedStickers), nameof(Shown)));
            harmony.Patch(card, prefix: new HarmonyMethod(typeof(StagedStickers), nameof(Keep)));
            // Last, because none of the others does anything before it.
            harmony.Patch(build, prefix: new HarmonyMethod(typeof(StagedStickers), nameof(Building)), finalizer: new HarmonyMethod(typeof(StagedStickers), nameof(Built)));
        }
        catch (Exception e) { Plugin.Logger.LogError($"{Part} could not be added, probably after a game update: {e}"); }
    }

    private static void Building(OrganizationStickersSection __instance, DataTeam team)
    {
        (_building, _shelf, _again) = (null, null, null);
        // Outside the career's pages nothing would make the rest.
        if (!_complete && Speed.FasterTrophies && team != null && Frames.InCareer) _building = new Shelf(__instance, team);
    }

    private static bool Keep(OrganizationStickersSection __instance, StickerPayout payout, EmailsDatabase txt, string teamCaption, Il2CppSystem.Globalization.CultureInfo culture)
    {
        if (_building is not { } shelf || shelf.Section.Pointer != __instance.Pointer) return true;
        shelf.Left.Enqueue(new Card(payout, txt, teamCaption, culture));
        return false;
    }

    private static void Built(OrganizationStickersSection __instance, Exception? __exception)
    {
        if (_building is not { } shelf) return;
        _building = null;
        if (__exception != null)
        {
            if (__instance != null) __instance._builtGeneration = Unfinished; // The game sets its number before it is done.
            return;
        }
        if (shelf.Left.Count == 0) return;
        shelf.Generation = __instance._builtGeneration;
        __instance._builtGeneration = Unfinished;
        shelf.Window = __instance.GetComponentInParent<OrganizationWindow>();
        _shelf = shelf;
    }

    /// <summary>Whoever empties the section, the rest of the old cards has no place in it any more.</summary>
    private static void Clearing(OrganizationStickersSection __instance)
    {
        if (_shelf is { } shelf && shelf.Section.Pointer == __instance.Pointer) _shelf = null;
    }

    /// <summary>The game's page builds the section right after switching it on. If the whole page came back instead, nobody else would.</summary>
    private static void Shown(OrganizationStickersSection __instance)
    {
        if (_shelf is null && __instance._builtGeneration == Unfinished) _again = __instance;
    }

    private static void Tick()
    {
        if (_again is not null && _shelf is null) Again(_again);
        if (_shelf is not { } shelf) return;
        try
        {
            if (!shelf.IsShown) { _shelf = null; return; }
            if (Frames.IsBusy) return;
            var now = Frames.World.Now;
            if (now.Teams != shelf.World.Teams) { (_shelf, _again) = (null, null); return; } // Another career. Its page builds its own.
            if (!Speed.FasterTrophies) { Complete(shelf.Section, shelf.Team, null); return; }
            if (Frames.HoldForTests) return;
            if (now.Day != shelf.World.Day || StickerArt.Generation != shelf.Generation)
            {
                // A new day can change what the cards say, and the pictures of the first cards may be gone. Start over instead of mixing.
                (_shelf, _again) = (null, shelf.Section);
                return;
            }
            if (!shelf.Turn.Comes()) return;

            var until = Frames.Budget;
            do
            {
                var card = shelf.Left.Dequeue();
                shelf.Section.Card(card.Payout, card.Texts, card.Caption, card.Culture);
            }
            while (shelf.Left.Count > 0 && !Frames.SingleForTests && Stopwatch.GetTimestamp() < until);
            if (shelf.Left.Count > 0) return;
            shelf.Section._builtGeneration = shelf.Generation;
            _shelf = null;
        }
        catch (Exception e) { Complete(shelf.Section, shelf.Team, e); }
    }

    private static void Again(OrganizationStickersSection section)
    {
        DataTeam? team = null;
        try
        {
            if (section == null || !section.isActiveAndEnabled || !Frames.InCareer) { _again = null; return; }
            if (Frames.IsBusy) return;
            _again = null;
            team = section.GetComponentInParent<OrganizationWindow>()?._team;
            if (section._builtGeneration == Unfinished && team != null) section.Build(team);
        }
        catch (Exception e)
        {
            _again = null;
            if (section != null && team != null) Complete(section, team, e);
            else Plugin.Logger.LogError($"The stickers could not be made again: {e}");
        }
    }

    /// <summary>The game's own Build, with all its cards at once.</summary>
    private static void Complete(OrganizationStickersSection section, DataTeam team, Exception? error)
    {
        (_building, _shelf, _again) = (null, null, null);
        _complete = true;
        try
        {
            if (section != null) section.Build(team);
        }
        catch (Exception e)
        {
            error = error == null ? e : new AggregateException(error, e);
            if (section != null) section._builtGeneration = Unfinished;
        }
        finally { _complete = false; }
        if (error != null) Plugin.Logger.LogError($"The stickers could not be shown in stages. The game was asked to make them all at once: {error}");
    }
}
