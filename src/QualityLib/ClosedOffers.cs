using System;
using System.Collections.Concurrent;
using System.Threading;
using HarmonyLib;

namespace QualityLib;

/// <summary>
/// If a player's contract ends before their club answers your offer, the game closes the offer on the day of the answer and says nothing.
/// This sends an email then. It changes neither the offer nor the player.
/// </summary>
[HarmonyPatch(typeof(OfferLifecycle), nameof(OfferLifecycle.TryCancelSellerlessTransferOffer))]
internal static class ClosedOffers
{
    // The game works out the transfers away from the main thread, and the player can still sign elsewhere later that day.
    private static readonly ConcurrentQueue<(int Career, ContractOffer Offer)> Closed = new();
    private static int _warned;

    internal static bool Enabled { get; set; } = true; // The tests also look at what the game does without the fix.

    internal static void Attach()
    {
        Plugin.Need(Mark("emails about offers that close without an answer"), typeof(ClosedOffers));
        if (Plugin.IsAttached(typeof(ClosedOffers))) DayAdvance.After(Plugin.Id, Send);
    }

    private static void Warn(Exception e)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0) Plugin.Logger.LogWarning($"Could not tell about an offer that closed without an answer. {e.Message}");
    }

    private static void Postfix(ContractOffer? offer, bool __result)
    {
        if (!__result || !Enabled) return;
        try
        {
            // An offer for the academy has the club here too.
            if (offer != null && GameEvents.IsCareerOpen && DataTeam.IsOwnedByUser(offer.TeamInput)) Closed.Enqueue((GameEvents.Career, offer));
        }
        catch (Exception e) { Warn(e); }
    }

    private static void Send()
    {
        while (Closed.TryDequeue(out var closed))
        {
            try
            {
                if (closed.Career != GameEvents.Career || closed.Offer.User?.TryCast<DataPlayer>() is not { Retired: false } player) continue;
                if (!string.IsNullOrEmpty(player.TeamId) || DataOffers.ReturnIsUserInTransfers(player)) continue;
                Emails.Send(T($"Your offer for {LinkFormatter.DisplayName(player)} is closed"),
                    T($"The contract of {Emails.Link(player)} ended before the club answered your offer. The offer is closed, and the player is a free agent now."));
            }
            catch (Exception e) { Warn(e); }
        }
    }
}
