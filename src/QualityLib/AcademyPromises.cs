using System;
using System.Linq;
using System.Threading;
using HarmonyLib;

namespace QualityLib;

/// <summary>
/// Asks before a click sends a player to the academy who still has a promise from you. The move deletes their promises without a word.
/// Only the click on the squad card is hooked, so a direct call to MovePlayerToAcademy goes on unasked.
/// </summary>
[HarmonyPatch(typeof(PlayerSquadCard), nameof(PlayerSquadCard.ClickAddToAcademy))]
internal static class AcademyPromises
{
    private static bool _confirmed;
    private static int _warned;

    internal static bool Enabled { get; set; } = true; // The test tools also click with the fix off.

    private static bool Prefix(PlayerSquadCard __instance, bool __runOriginal)
    {
        if (!__runOriginal || !Enabled || _confirmed) return true;
        try
        {
            var player = __instance._player;
            if (player == null) { Warn("The card has no player."); return true; }
            if (QuestionFor(player) is not { } question) return true;
            // The game's own first two checks. They tell the player why it can't be done, and then there is nothing to ask.
            if (__instance.RefuseSendDownIfLanHolds() || !__instance.HasAcademyRoomNow()) return false;
            var id = player.Id;
            NativeUi.Ask(Title, question, () => Continue(__instance, id));
            return false;
        }
        catch (Exception e) { Warn(e.Message); return true; }
    }

    private static string Title => T("Move to the academy?");

    /// <summary>The same question before a mod moves someone. False if there is nothing to ask.</summary>
    internal static bool Ask(DataPlayer player, Action move)
    {
        if (QuestionFor(player) is not { } question) return false;
        NativeUi.Ask(Title, question, move);
        return true;
    }

    /// <summary>The same click again. The game can still ask its own questions, about a holiday or the core of the team.</summary>
    private static void Continue(PlayerSquadCard card, string id)
    {
        if (card == null || card._player?.Id != id) { Warn("The card shows someone else now."); return; }
        _confirmed = true;
        try { card.ClickAddToAcademy(); }
        finally { _confirmed = false; }
    }

    private static string? QuestionFor(DataPlayer player)
    {
        if (player.TeamId != GlobalValues.TeamId) return null; // Only a move out of the main team deletes them.
        var promises = DataTalks.GetAllPromisesFromUser(player.Id).Snapshot();
        if (promises.Count == 0) return null;
        return T($"Moving {LinkFormatter.DisplayName(player)} to the academy cancels what you promised:") + "\n\n" + string.Join("\n", promises.Select(Line));
    }

    private static string Line(DataTalkPromise promise)
    {
        var what = PromiseExtention.GetDescription(promise);
        return promise.FinishDate.Ticks > 0 ? T($"{what} (until {new DateTime(promise.FinishDate.Ticks):d MMM yyyy})") : what; // The game shows some without a date.
    }

    private static void Warn(string reason)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0) Plugin.Logger.LogWarning($"Could not ask about promises before a move to the academy. {reason}");
    }
}
