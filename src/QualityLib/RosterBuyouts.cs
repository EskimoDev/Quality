using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

/// <summary>A roster buyout of the user's club that really happened.</summary>
/// <param name="Offer">The id of the game's offer.</param>
/// <param name="Players">Everyone who was in the bid. All of them are at the user's club now.</param>
/// <param name="LeftBehind">The seller's other starters from before the sale who are still there.</param>
public sealed record RosterPurchase(string Offer, DataTeam Seller, IReadOnlyList<DataPlayer> Players, IReadOnlyList<DataPlayer> LeftBehind);

/// <summary>
/// The game's roster buyout: its window, and the letter in which the seller says yes. The game's price, chance, letter and sale stay as they are,
/// unless a mod sends a bid with a chance of its own or collects a part of the price later.
/// Everything here runs on the main thread, except <see cref="TurnedDown"/>.
/// </summary>
public static class RosterBuyouts
{
    /// <summary>
    /// Return a reason to refuse a bid for these players, or null. Asked with at least three players, when the window opens or the choice changes and
    /// again when the bid is sent. The window shows the reason if the game has nothing to say there. Only decide here.
    /// </summary>
    public static event Func<DataTeam, IReadOnlyList<DataPlayer>, string?>? WhyNot
    {
        add { Watch(); _whyNot += value; }
        remove => _whyNot -= value;
    }
    private static Func<DataTeam, IReadOnlyList<DataPlayer>, string?>? _whyNot;

    /// <summary>A bid went out from the window.</summary>
    public static event Action<RosterBuyoutOffer>? Sent
    {
        add { Watch(); _sent += value; }
        remove => _sent -= value;
    }
    private static Action<RosterBuyoutOffer>? _sent;

    /// <summary>
    /// Return a reason to refuse the sale after a click on Confirm in the seller's letter, or null. Nothing has happened yet. The player sees the
    /// reason, and the letter stays as it is. Only decide here, and use <see cref="Refused"/> for what follows.
    /// </summary>
    public static event Func<RosterBuyoutOffer, string?>? Confirming
    {
        add { Watch(); _confirming += value; }
        remove => _confirming -= value;
    }
    private static Func<RosterBuyoutOffer, string?>? _confirming;

    /// <summary>
    /// Return how much of the price is due at the sale if a mod collects the rest later, or 0 for all of it. Asked after <see cref="Confirming"/>, just
    /// before the game's sale. The game then checks the budget for this part only, books it and gives it to the seller. Afterwards the bid holds its whole
    /// price again. An error, a part that isn't between 0 and the price, or two mods with different parts stop the sale, and nobody moves. Only decide here.
    /// </summary>
    public static event Func<RosterBuyoutOffer, int>? PaysNow
    {
        add { Watch(); _paysNow += value; }
        remove => _paysNow -= value;
    }
    private static Func<RosterBuyoutOffer, int>? _paysNow;

    /// <summary>A sale was refused through <see cref="Confirming"/>. The page is drawn again after this.</summary>
    public static event Action<RosterBuyoutOffer>? Refused
    {
        add { Watch(); _refused += value; }
        remove => _refused -= value;
    }
    private static Action<RosterBuyoutOffer>? _refused;

    /// <summary>The sale is done. Raised once, and only if every player in the bid has moved to the user's club.</summary>
    public static event Action<RosterPurchase>? Bought
    {
        add { Watch(); _bought += value; }
        remove => _bought -= value;
    }
    private static Action<RosterPurchase>? _bought;

    /// <summary>
    /// The seller didn't want to sell, and their email about it went out. Not for a bid that ended for another reason, such as a withdrawal, a freeze,
    /// a player who moved or a letter that ran out. The game answers while a day passes, so this can run on the day thread.
    /// </summary>
    public static event Action<RosterBuyoutOffer>? TurnedDown
    {
        add { Plugin.Need(Mark("roster buyouts"), typeof(BuyoutTurnedDownPatch)); _turnedDown += value; }
        remove => _turnedDown -= value;
    }
    private static Action<RosterBuyoutOffer>? _turnedDown;

    /// <summary>
    /// True if the game could be changed for all of these except <see cref="TurnedDown"/>. Check after subscribing. Without it the game's buyout runs
    /// as always.
    /// </summary>
    public static bool CanWatch => Plugin.IsAttached(typeof(BuyoutNoticePatch)) && Plugin.IsAttached(typeof(BuyoutSentPatch)) && Plugin.IsAttached(typeof(BuyoutConfirmPatch));

    private static void Watch() => Plugin.Need(Mark("roster buyouts"), typeof(BuyoutNoticePatch), typeof(BuyoutSentPatch), typeof(BuyoutConfirmPatch));

    /// <summary>The game's own numbers for a bid: the price, the budget after it, the wages, and who has to leave.</summary>
    /// <param name="multiplier">Where the slider stands, from 1 to 2, or more for a bid with a chance of your own.</param>
    public static RosterBuyoutQuote.Estimate Quote(IReadOnlyList<DataPlayer> players, float multiplier) => RosterBuyoutQuote.Build(GlobalValues.DataTeam,
        ListOf(players).Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<DataPlayer>>(), DataFinances.TransferBudget, DataFinances.WageBudget, multiplier);

    /// <summary>How likely the seller is to say yes, with everything that counts, as the game's window shows it.</summary>
    /// <param name="multiplier">Where the slider stands, from 1 to 2.</param>
    public static RosterBuyoutWillingness Chance(DataTeam seller, IReadOnlyList<DataPlayer> players, float multiplier) => RosterBuyoutWillingness.Estimate(seller,
        ListOf(players).Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<DataPlayer>>(), multiplier, GlobalValues.DataTeam);

    /// <summary>
    /// Why the game's own window wouldn't let you send a bid for these players, in its words, or null. Ask with at least three. A budget that is too
    /// small only gives a warning there, so it isn't a reason here.
    /// </summary>
    public static string? GameSays(DataTeam seller, IReadOnlyList<DataPlayer> players)
    {
        var texts = CreatorDataEmails.Emails;
        if (RosterBuyout.HasPending()) return texts.RosterBuyoutWindowPending;
        return TextOf(RosterBuyout.GetRefusal(seller, ListOf(players.Select(p => p.Id)).Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<string>>(), false), seller)
            ?? (Quote(players, RosterBuyout.PriceMultiplier).SeatsShort > 0 ? texts.RosterBuyoutWindowWarnSeats : null);
    }

    /// <summary>Why the game would refuse a bid that is out if it were settled today, in its words, or null.</summary>
    public static string? GameSays(RosterBuyoutOffer offer) => DataTeams.Get(offer.SellerTeamId) is { } seller ? TextOf(RosterBuyout.GetRefusal(offer), seller) : null;

    private static string? TextOf(RosterBuyoutRefusal refusal, DataTeam seller) => refusal switch
    {
        RosterBuyoutRefusal.None => null,
        RosterBuyoutRefusal.IncompleteSquad => CreatorDataEmails.Emails.RosterBuyoutWindowIncomplete,
        _ => RosterBuyout.RefusalNotice(refusal, seller) ?? "",
    };

    /// <summary>
    /// Sends a bid the way the game's window does, with its message and <see cref="Sent"/>. Returns null, and sends nothing, if
    /// <see cref="GameSays(DataTeam, IReadOnlyList{DataPlayer})"/> or <see cref="WhyNot"/> has a reason.
    /// </summary>
    /// <param name="multiplier">Where the slider stands, from 1 to 2.</param>
    public static RosterBuyoutOffer? Send(DataTeam seller, IReadOnlyList<DataPlayer> players, float multiplier) =>
        Send(seller, players, Math.Min(multiplier, RosterBuyoutWillingness.MaxMultiplier), null);

    /// <summary>
    /// The same with a chance of your own, and also for more than the game's highest price. The game saves both with the bid and doesn't work them out
    /// again.
    /// </summary>
    /// <param name="multiplier">How many times the players' value, from 1. Keep the price, and the seller's budget with it, within the size of an int.</param>
    /// <param name="percent">How likely the seller is to say yes, from 0 to 100.</param>
    public static RosterBuyoutOffer? Send(DataTeam seller, IReadOnlyList<DataPlayer> players, float multiplier, int percent) =>
        Send(seller, players, multiplier, (int?)percent);

    private static RosterBuyoutOffer? Send(DataTeam seller, IReadOnlyList<DataPlayer> players, float multiplier, int? percent)
    {
        if (players.Count < RosterBuyout.MinPlayers || CalendarController.Instance is { IsDayInProgress: true } || !RosterBuyout.CanBid(seller)
            || GameSays(seller, players) != null || Refusal(seller, players) != null) return null;
        var offer = RosterBuyout.CreateOffer(seller, ListOf(players.Select(p => p.Id)).Cast<Il2CppSystem.Collections.Generic.IEnumerable<string>>(),
            Math.Max(multiplier, RosterBuyoutWillingness.MinMultiplier), Rolls(seller));
        if (offer == null) return null;
        if (percent is { } own) offer.WillingnessPercent = Math.Clamp(own, 0, 100); // Before anyone hears of the bid.
        WasSent(offer);
        PopupCreator.Instance.ShowOfferSendedPopup();
        return offer;
    }

    /// <summary>The seller's sponsors, and which of them would follow this many players, as the game's window lists them.</summary>
    public static List<RosterBuyoutSponsors.Entry> Sponsors(DataTeam seller, int players) => RosterBuyoutSponsors.Plan(seller, GlobalValues.DataTeam, players, Rolls(seller)).Snapshot();

    // The same all month, so a bid sent now has the sponsors that were shown.
    private static Il2CppSystem.Collections.Generic.IReadOnlyDictionary<string, float> Rolls(DataTeam seller) =>
        RosterBuyoutSponsors.MonthRolls(seller).Cast<Il2CppSystem.Collections.Generic.IReadOnlyDictionary<string, float>>();

    private static Il2CppSystem.Collections.Generic.List<T> ListOf<T>(IEnumerable<T> items)
    {
        var list = new Il2CppSystem.Collections.Generic.List<T>();
        foreach (var item in items) list.Add(item);
        return list;
    }

    private static string? Refusal(DataTeam seller, IReadOnlyList<DataPlayer> players) => Ask.First(_whyNot, ask => ask(seller, players), (string?)null);

    /// <summary>Why the players chosen in the window can't be bid for, or null.</summary>
    internal static string? Refusal()
    {
        if (!CanWatch || _whyNot == null || RosterBuyoutWindow._seller is not { } seller || RosterBuyoutWindow._chosen is not { } chosen) return null;
        var players = RosterBuyoutWindow._starters.Snapshot().Where(p => p != null && chosen.Contains(p.Id)).ToList();
        return players.Count < RosterBuyout.MinPlayers ? null : Refusal(seller, players);
    }

    internal static string? Refusal(RosterBuyoutOffer offer) => CanWatch ? Ask.First(_confirming, ask => ask(offer), (string?)null) : null;

    internal static bool AsksForParts => _paysNow != null;

    /// <summary>The part of the price that is due at the sale, or 0 for all of it. Not through Ask.First, which takes an error for no answer: here it has to stop the sale.</summary>
    internal static int DueNow(RosterBuyoutOffer offer)
    {
        var due = 0;
        foreach (var ask in _paysNow?.GetInvocationList().Cast<Func<RosterBuyoutOffer, int>>() ?? Enumerable.Empty<Func<RosterBuyoutOffer, int>>())
        {
            var part = ask(offer);
            if (part < 0 || part > offer.Price) throw new InvalidOperationException($"A mod wants {part} now for a roster buyout of {offer.Price}.");
            if (part == 0) continue;
            if (due != 0 && due != part) throw new InvalidOperationException($"Two mods want different parts now for a roster buyout: {due} and {part}.");
            due = part;
        }
        return due;
    }

    internal static void WasSent(RosterBuyoutOffer offer) => Tell(_sent, offer);
    internal static void WasRefused(RosterBuyoutOffer offer) => Tell(_refused, offer);
    internal static void WasBought(RosterPurchase purchase) => Tell(_bought, purchase);
    internal static void WasTurnedDown(RosterBuyoutOffer offer) => Tell(_turnedDown, offer);

    private static void Tell<T>(Action<T>? handlers, T about) => Ask.First(handlers, one =>
    {
        one(about);
        return false; // So that the next one hears of it too.
    }, false);
}

/// <summary>The line above the button in the window. The game fills it in with everything else and leaves it empty if nothing is wrong.</summary>
[HarmonyPatch(typeof(RosterBuyoutWindow), nameof(RosterBuyoutWindow.Refresh))]
internal static class BuyoutNoticePatch
{
    private static string? _last;

    private static void Postfix(bool premiumOnly)
    {
        try
        {
            if (!premiumOnly) _last = RosterBuyouts.Refusal(); // The slider for the price calls this many times and doesn't change the players.
            if (_last != null && RosterBuyoutWindow._notice is { } line && string.IsNullOrEmpty(line.text)) line.text = _last;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not add to the roster buyout window: {e}"); }
    }
}

[HarmonyPatch(typeof(RosterBuyoutWindow), nameof(RosterBuyoutWindow.OnSend))]
internal static class BuyoutSentPatch
{
    private static bool Prefix(out bool __state)
    {
        __state = false;
        var refused = false;
        try
        {
            if (RosterBuyout.HasPending()) return true; // The game does nothing then.
            if (RosterBuyouts.Refusal() is { } reason)
            {
                refused = true;
                Messages.Show(reason, 12f);
                return false;
            }
            __state = true;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check a roster buyout: {e}"); }
        return !refused;
    }

    // Also after an error in the game, which can come once the bid is out.
    private static void Finalizer(bool __state)
    {
        try { if (__state && RosterBuyout.Pending() is { } offer) RosterBuyouts.WasSent(offer); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not tell mods about a roster buyout: {e}"); }
    }
}

/// <summary>
/// Only TickDueReplies calls this. A failed roll comes as NotWilling. A bid the game can't settle any more comes with its own reason, and withdrawn is
/// true if the seller had already said yes. RosterBuyout.Withdraw and a letter that runs out send nothing.
/// </summary>
[HarmonyPatch(typeof(RosterBuyout), nameof(RosterBuyout.SendDeclineEmail))]
internal static class BuyoutTurnedDownPatch
{
    private static void Postfix(RosterBuyoutOffer offer, RosterBuyoutRefusal refusal, bool withdrawn)
    {
        try { if (refusal == RosterBuyoutRefusal.NotWilling && !withdrawn) RosterBuyouts.WasTurnedDown(offer); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not tell mods about a refused roster buyout: {e}"); }
    }
}

/// <summary>
/// The only place that calls RosterBuyout.Execute. That function takes the offer off its list before anyone moves and only returns a result, so the
/// clubs of the players show whether it worked.
/// </summary>
[HarmonyPatch(typeof(RosterBuyoutEmailActions), nameof(RosterBuyoutEmailActions.Confirm))]
internal static class BuyoutConfirmPatch
{
    /// <param name="Swapped">The bid, if it holds only the part that is due now. Null if the whole price is due.</param>
    /// <param name="Total">Its whole price.</param>
    internal sealed record Before(string Offer, DataTeam Seller, List<string> Players, List<DataPlayer> Starters, RosterBuyoutOffer? Swapped, int Total);

    private static bool Prefix(RosterBuyoutEmailActions __instance, out Before? __state)
    {
        __state = null;
        var refused = false;
        var mayGo = !RosterBuyouts.AsksForParts; // With a part of the price due, the game would otherwise take all of it.
        try
        {
            if (!__instance.IsOpen || __instance.LiveOffer is not { } offer) return true; // The game does nothing then.
            var seller = DataTeams.Get(offer.SellerTeamId);
            if (seller != null && RosterBuyouts.Refusal(offer) is { } reason)
            {
                refused = true; // An error after this must not let the sale go through.
                Messages.Show(reason, 12f);
                RosterBuyouts.WasRefused(offer);
                GamePages.Refresh();
                return false;
            }
            var (total, now) = (offer.Price, RosterBuyouts.DueNow(offer));
            mayGo = now == 0;
            if (seller == null) return mayGo ? true : throw new InvalidOperationException("The seller of a bid that is paid in parts is gone.");
            var before = new Before(offer.Id, seller, offer.PlayerIds.Snapshot(), RosterBuyout.GetStarters(seller).Snapshot(), now == 0 ? null : offer, total);
            __state = before; // Before the price changes, so that it is put back whatever happens.
            if (now == 0) return true;
            offer.Price = now;
            mayGo = offer.Price == now;
            if (!mayGo) throw new InvalidOperationException("The part that is due now could not be set.");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not check a roster buyout before the sale: {e}");
            if (!mayGo && !refused) Ui.Safely("the message about a stopped roster buyout", () => Messages.Show(T("The payment could not be checked. Nobody has moved."), 12f));
        }
        return mayGo && !refused;
    }

    // Also after an error in the game, which still closes the letter and draws the page once everyone has moved.
    private static void Finalizer(Before? __state)
    {
        if (__state is not { } before) return;
        try { if (before.Swapped is { } swapped) swapped.Price = before.Total; } // First of all: a bid that is still out has to hold its whole price.
        catch (Exception e) { Plugin.Logger.LogError($"Could not put the price of a roster buyout back: {e}"); }
        try
        {
            if (DataOffers.GetRosterBuyout(before.Offer) != null) return; // The game refused and the bid is still open.
            var players = before.Players.Select(id => DataPlayers.Get(id)).ToList();
            if (players.Count == 0 || players.Any(p => p == null || p.TeamId != GlobalValues.TeamId)) return;
            RosterBuyouts.WasBought(new(before.Offer, before.Seller, players,
                before.Starters.Where(p => p != null && !before.Players.Contains(p.Id) && p.TeamId == before.Seller.Id).ToList()));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not tell mods about a finished roster buyout: {e}"); }
    }
}
