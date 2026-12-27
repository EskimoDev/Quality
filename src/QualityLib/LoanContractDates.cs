using System;
using System.Collections.Concurrent;
using System.Threading;
using HarmonyLib;

namespace QualityLib;

[HarmonyPatch(typeof(MemberContract), nameof(MemberContract.NewContract))]
internal static class LoanContractDates
{
    internal sealed record Note(string Parent, DateTime OldEnd, DateTime Started);

    private static readonly CareerData<ConcurrentDictionary<string, Note>> Data = new(Plugin.Id + ".loans");
    private static int _warned;

    internal static bool Enabled { get; set; } = true; // The test tools also run the same game functions with the fix off.
    internal static bool Active => Enabled && GameEvents.IsCareerOpen && SceneController.Instance?.CurrentState == GameState.Managing
        && Plugin.IsAttached(typeof(LoanContractDates)) && Plugin.IsAttached(typeof(LoanContractReturnPatch));

    internal static void Attach()
    {
        Plugin.Need(Mark("exact contract dates after loans"), typeof(LoanContractDates), typeof(LoanContractReturnPatch));
        if (!Plugin.IsAttached(typeof(LoanContractDates)) || !Plugin.IsAttached(typeof(LoanContractReturnPatch))) return;
        GameEvents.Left += Left;
        GameEvents.Retired += Forget;
    }

    internal static DateTime Day(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;

    internal static void Warn(string reason)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0) Plugin.Logger.LogWarning($"Could not keep the exact dates for a loan contract. {reason}");
    }

    private static void Prefix(MemberContract __instance, ContractOffer? offer, out (string Id, Note? Note)? __state)
    {
        __state = null;
        try
        {
            if (!__instance.IsContract || !Active) return;
            if (offer == null) { Warn("The new contract has no offer."); return; }
            if (__instance.TypeContract == TypeContract.LOAN)
            {
                // The game has only one parent and replaces it even when a loan replaces another loan.
                if (!DataTeam.IsOwnedByUser(__instance.LoanParentTeamId)) return;
                if (offer.UserId is { Length: > 0 } id) __state = (id, null);
                else Warn("The player or staff member has no ID.");
                return;
            }
            if (offer.TypeContract != TypeContract.LOAN) return;
            var person = offer.User;
            if (person == null) { Warn("The loan has no player or staff member."); return; }
            var parent = person.TeamId;
            if (!DataTeam.IsOwnedByUser(parent)) return;
            var oldEnd = Day(__instance.EndDate);
            var started = Day(offer.TransferDate);
            if (parent != offer.TeamOutput || string.IsNullOrEmpty(person.Id) || oldEnd == default || started == default)
            {
                Warn("The loan is missing its parent club, person ID or contract dates.");
                return;
            }
            __state = (person.Id, new Note(parent, oldEnd, started));
        }
        catch (Exception e) { Warn(e.Message); }
    }

    private static void Postfix(MemberContract __instance, ContractOffer offer, bool __runOriginal, (string Id, Note? Note)? __state)
    {
        if (!__runOriginal || __state is not { } before) return;
        try
        {
            if (!__instance.IsContract || __instance.TypeContract != offer.TypeContract || Day(__instance.StartDate) != Day(offer.TransferDate))
            {
                Warn("The game did not install the expected contract.");
                return;
            }
            if (before.Note == null) { Data.Value.TryRemove(before.Id, out _); return; }
            if (__instance.LoanParentTeamId != before.Note.Parent || Day(__instance.StartDate) != before.Note.Started)
            {
                Warn("The game did not install the expected loan.");
                return;
            }
            Data.Value[before.Id] = before.Note;
        }
        catch (Exception e) { Warn(e.Message); }
    }

    internal static Note? FindReturnNote(DataUser? user)
    {
        if (user == null || user.Contract is not { IsContract: true, TypeContract: TypeContract.LOAN } contract)
        {
            Warn("The returning person has no loan contract.");
            return null;
        }
        var parent = LoanEngine.ResolveLoanParentId(contract);
        if (string.IsNullOrEmpty(parent)) { Warn("The returning loan has no parent club."); return null; }
        if (!DataTeam.IsOwnedByUser(parent)) return null;
        if (string.IsNullOrEmpty(user.Id)) { Warn("The returning person has no ID."); return null; }
        if (!Data.Value.TryGetValue(user.Id, out var note)) return null; // A loan from before the fix has no note.
        if (user.TryCast<DataPlayer>() is { Retired: true }) { Forget(user); return null; }
        if (note != null && note.Parent == parent && note.OldEnd != default && note.Started == Day(contract.StartDate)) return note;
        Warn("The note belongs to a different loan.");
        Data.Value.TryRemove(user.Id, out _);
        return null;
    }

    private static void Left(Departure departure)
    {
        try { if (!ContractEngine.IsOnLoan(departure.Person)) Forget(departure.Person); }
        catch (Exception e) { Warn(e.Message); }
    }

    internal static void Forget(DataUser person)
    {
        try { if (Active) Data.Value.TryRemove(person.Id, out _); }
        catch (Exception e) { Warn(e.Message); }
    }
}

[HarmonyPatch(typeof(LoanEngine), nameof(LoanEngine.ProcessLoanReturn))]
internal static class LoanContractReturnPatch
{
    // A new contract at the parent club is only a return inside ProcessLoanReturn. Independent of the date fix.
    [ThreadStatic] internal static IntPtr Returning;

    private static void Prefix(DataUser? user, out (IntPtr Outer, LoanContractDates.Note? Note) __state)
    {
        __state = (Returning, null);
        try
        {
            Returning = user?.Pointer ?? IntPtr.Zero;
            if (LoanContractDates.Active) __state.Note = LoanContractDates.FindReturnNote(user);
        }
        catch (Exception e) { LoanContractDates.Warn(e.Message); }
    }

    private static void Finalizer((IntPtr Outer, LoanContractDates.Note? Note) __state) => Returning = __state.Outer;

    private static void Postfix(DataUser user, bool __runOriginal, bool __result, (IntPtr Outer, LoanContractDates.Note? Note) __state)
    {
        if (!__runOriginal || __state.Note is not { } note) return;
        try
        {
            if (!LoanContractDates.Active) return;
            LoanContractDates.Forget(user);
            if (!__result) return;
            if (user.TeamId != note.Parent || user.Contract is not { IsContract: true, TypeContract: TypeContract.FULLTIME } contract
                || LoanContractDates.Day(contract.StartDate) != LoanContractDates.Day(GlobalValues.CurrentDate))
            {
                LoanContractDates.Warn("The game did not restore the expected parent contract.");
                return;
            }
            var start = contract.StartDate;
            var end = start.AddDays((note.OldEnd - note.Started).Days);
            if (LoanContractDates.Day(end) >= LoanContractDates.Day(start.AddMonths(1))) contract.EndDate = end;
        }
        catch (Exception e) { LoanContractDates.Warn(e.Message); }
    }
}
