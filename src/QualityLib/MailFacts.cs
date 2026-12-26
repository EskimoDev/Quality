using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kind = QualityLib.MailPage.Kind;

namespace QualityLib;

internal static class MailFacts
{
    internal static bool Enabled { get; private set; }
    private static bool _attached, _warned, _added;
    [ThreadStatic] private static Kind? _sending;

    internal static void Enable(bool enabled)
    {
        if (enabled && !_attached)
        {
            Plugin.Need(Mark("mail groups"), typeof(MailFacts), typeof(MailFactPatch));
            DayAdvance.After(Plugin.Id, Prune);
            _attached = true;
        }
        Enabled = enabled;
        MailPage.Forget();
    }

    // No id on a letter. Include sender and body to distinguish reminders with the same subject and time.
    internal static string Key(DataEmail email)
    {
        var identity = $"{EmailCards.KeyOf(email)}\n{email.Author.AuthorId}\n{email.BodyBeforeContent}";
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(identity)), 0, 16);
    }

    internal static void Remember(DataEmail email, Kind kind)
    {
        if (!Enabled || !GameEvents.IsCareerOpen) return;
        try
        {
            LibraryData.Now.MailKinds[Key(email)] = kind;
            _added = true;
            MailPage.Forget(email);
        }
        catch (Exception e) { Warn(e); }
    }

    private static void Prune()
    {
        // Every email has to be read for this, so not on days without a new fact.
        if (!Enabled || !_added || LibraryData.Now.MailKinds is not { Count: > 64 } kinds) return;
        _added = false;
        var live = DataEmails.Emails.Snapshot().Where(e => e != null).Select(Key).ToHashSet();
        foreach (var key in kinds.Keys.Where(k => !live.Contains(k)).ToList()) kinds.Remove(key);
    }

    internal static void Warn(Exception e)
    {
        if (_warned) return;
        _warned = true;
        Plugin.Logger.LogWarning($"Could not sort mail. Keeping the game's display. {e.Message}");
    }

    private static IEnumerable<MethodBase> TargetMethods()
    {
        // Not SendActivityLetter: it takes a Nullable, and hooking such a function closes the game.
        yield return AccessTools.Method(typeof(UserEventEngine), nameof(UserEventEngine.CheckContractExpiryNotifications));
        foreach (var name in new[] { nameof(FinancesEventEngine.SendTravelLetter), nameof(FinancesEventEngine.SendNoEventManagerEmail),
            nameof(FinancesEventEngine.SendWageWarning), nameof(FinancesEventEngine.SendStickerRevivalLetter),
            nameof(FinancesEventEngine.CoverAcademyWageDebt), nameof(FinancesEventEngine.CheckOperationStatus) })
            yield return AccessTools.Method(typeof(FinancesEventEngine), name);
    }

    private static void Prefix(MethodBase __originalMethod, out Kind? __state)
    {
        __state = _sending;
        try
        {
            if (Enabled) _sending = __originalMethod.Name switch
            {
                nameof(UserEventEngine.CheckContractExpiryNotifications) => Kind.Contract,
                nameof(FinancesEventEngine.SendTravelLetter) or nameof(FinancesEventEngine.SendNoEventManagerEmail) => Kind.Match,
                _ => Kind.Money,
            };
        }
        catch (Exception e) { Warn(e); }
    }

    private static void Finalizer(Kind? __state) => _sending = __state;

    [HarmonyPatch(typeof(DataEmails), nameof(DataEmails.Add))]
    private static class MailFactPatch
    {
        private static void Prefix(DataEmail? email)
        {
            try
            {
                if (_sending is not { } kind || email == null || !Enabled) return;
                if (MainThreadGuard.IsMainThread) Remember(email, kind);
                else GameEvents.NextFrame("the kind of a letter", () => Remember(email, kind));
            }
            catch (Exception e) { Warn(e); }
        }
    }
}
