using System;
using System.Collections.Generic;
using HarmonyLib;

namespace QualityLib;

/// <summary>
/// Clicking an email or a conversation makes the game draw every row of the list again, and the email that was open before. Only the row that
/// was open and the one that was clicked look different afterwards, so the others are left as they are. Anything else that draws a list,
/// such as a new message, a search or a new day, still draws all of it.
/// </summary>
internal static class FasterLists
{
    /// <summary>For tests: rows and emails that were left as they were.</summary>
    internal static int Kept;

    internal static bool Safely(Func<bool> draw)
    {
        try
        {
            if (draw()) return true;
            Kept++;
            return false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not tell whether a list needs drawing: {e}"); return true; }
    }

    internal static long Today => GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay;
}

[HarmonyPatch(typeof(EmailRow), nameof(EmailRow.OnClick))]
internal static class EmailClickPatch
{
    /// <summary>The email being opened by a click, while the game works on it.</summary>
    internal static IntPtr Opening;

    private static void Prefix(EmailRow __instance) => Opening = Speed.FasterMessages ? __instance._email?.Pointer ?? IntPtr.Zero : IntPtr.Zero;
    private static void Finalizer() => Opening = IntPtr.Zero;
}

[HarmonyPatch(typeof(EmailRow), nameof(EmailRow.Init))]
internal static class EmailRowPatch
{
    // What each row showed when it was drawn. Today's emails show a time instead of a date, so the day is part of it.
    private static readonly Dictionary<IntPtr, (IntPtr Email, bool Read, bool Active, long Day)> Drawn = new();

    private static (IntPtr, bool, bool, long) State(DataEmail email) => (email.Pointer, email.IsRead, email.IsActive, FasterLists.Today);

    // The game switches off the button of the row that is open, so that row has to be drawn to switch it back on.
    private static bool Prefix(EmailRow __instance, DataEmail? email) => EmailClickPatch.Opening == IntPtr.Zero
        || FasterLists.Safely(() => email == null || email.Pointer == EmailClickPatch.Opening || !__instance._btn.interactable
            || __instance._email?.Pointer != email.Pointer || !Drawn.TryGetValue(__instance.Pointer, out var drawn) || drawn != State(email));

    private static void Postfix(EmailRow __instance, DataEmail? email, bool __runOriginal)
    {
        if (__runOriginal && Speed.FasterMessages && email != null) Drawn[__instance.Pointer] = State(email);
    }
}

[HarmonyPatch(typeof(EmailView), nameof(EmailView.Init))]
internal static class EmailViewPatch
{
    private static bool Prefix(DataEmail? email) =>
        EmailClickPatch.Opening == IntPtr.Zero || FasterLists.Safely(() => email == null || email.Pointer == EmailClickPatch.Opening);
}

[HarmonyPatch(typeof(TalkRow), nameof(TalkRow.OnClick))]
internal static class TalkClickPatch
{
    internal static IntPtr Opening, Before;

    private static void Prefix(TalkRow __instance)
    {
        Opening = Before = IntPtr.Zero;
        if (!Speed.FasterMessages) return;
        Before = __instance._content?._dialog?.Pointer ?? IntPtr.Zero;
        Opening = __instance._talk?.Pointer ?? IntPtr.Zero;
    }

    private static void Finalizer() => Opening = Before = IntPtr.Zero;
}

[HarmonyPatch(typeof(TalkRow), nameof(TalkRow.Init))]
internal static class TalkRowPatch
{
    private static readonly Dictionary<IntPtr, (IntPtr Talk, int Messages, int Unread, bool Promise)> Drawn = new();

    private static (IntPtr, int, int, bool) State(DataTalk talk) =>
        (talk.Pointer, talk.Messages?.Count ?? 0, talk.ReturnCountUnreadMessages(), DataTalks.HasPromiseFromUser(talk.UserId));

    private static bool Prefix(TalkRow __instance, DataTalk? talk) => TalkClickPatch.Opening == IntPtr.Zero
        || FasterLists.Safely(() => talk == null || talk.Pointer == TalkClickPatch.Opening || talk.Pointer == TalkClickPatch.Before
            || __instance._talk?.Pointer != talk.Pointer || !Drawn.TryGetValue(__instance.Pointer, out var drawn) || drawn != State(talk));

    private static void Postfix(TalkRow __instance, DataTalk? talk, bool __runOriginal)
    {
        if (__runOriginal && Speed.FasterMessages && talk != null) Drawn[__instance.Pointer] = State(talk);
    }
}
