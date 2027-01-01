using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace QualityLib;

/// <summary>
/// Opens a mod's own page where the game would open its transfer form: for the button of a transfer email and the one on a player's page.
/// Staff, agreed deals and every other way to the form keep the game's window, and so does everything that goes wrong.
/// </summary>
public static class OfferPages
{
    private sealed record Asked(string PlayerId, DataEmail? Email, Action<PopupCreator> GameWindow);

    private static ModPage? _page;
    private static Func<bool>? _isOn;
    private static Asked? _asked;
    private static bool _isGames, _failed;

    /// <summary>Uses this page for offers. It is opened for the player the offer is about.</summary>
    /// <param name="isOn">Asked on each click. With false the game's window opens.</param>
    public static void Use(ModPage page, Func<bool> isOn)
    {
        (_page, _isOn) = (page, isOn);
        Plugin.Need(Mark("offers on their own page"), typeof(NewOfferPagePatch), typeof(OfferReplyPagePatch), typeof(TransferFormTakenPatch));
    }

    /// <summary>
    /// The player has sent something from the page, also after a question of the game's: a bid, a price of their own, or a yes to a bid. It comes with
    /// the offer the game goes on with. Automatic replies aren't raised.
    /// </summary>
    public static event Action<OfferWindow, ContractOffer>? Sent
    {
        add { Plugin.Need(Mark("offers on their own page"), typeof(OfferSentPatch), typeof(OfferAcceptedPatch)); _sent += value; }
        remove => _sent -= value;
    }
    private static Action<OfferWindow, ContractOffer>? _sent;

    /// <summary>True if the game could be changed for <see cref="Sent"/>. Check after subscribing.</summary>
    public static bool CanWatchSent => Plugin.IsAttached(typeof(OfferSentPatch)) && Plugin.IsAttached(typeof(OfferAcceptedPatch));

    /// <param name="accepted">The bid that was agreed to, or null to look for the new one.</param>
    internal static void HasSent(ContractOffer? accepted)
    {
        if (_sent == null || Offers.IsSettling || OfferWindow.Current is not { } form || _asked is not { } asked) return;
        var offer = accepted ?? DataOffers.TransferOffers.Snapshot().LastOrDefault(o => o.UserId == asked.PlayerId && o._isActiveNegolations);
        if (offer == null || offer.UserId != asked.PlayerId || accepted != null && !DataOffers.ContractTransfers.Contains(accepted)) return;
        _sent(form, offer);
    }

    /// <summary>
    /// The form behind the page, or null if there is none now. Ask for it each time the page is drawn: after a visit to another page or a new
    /// day it is opened again, as long as the offer still stands.
    /// </summary>
    public static OfferWindow? For(ModPage page)
    {
        if (page != _page || _asked is not { } asked || page.Player is not { } player || player.Id != asked.PlayerId) return null;
        if (OfferWindow.Current is { } open) return open.Page == page && open.IsOpen && open.IsAbout(player, asked.Email) ? open : null;
        if (GamePages.Current != page.Name || OfferWindow.Passing || GamePages.IsCovered()) return null; // Later, perhaps.
        // The player may have sent a bid from somewhere else in the meantime.
        var form = asked.Email != null ? OfferWindow.Open(page, asked.Email) : DataOffers.HasActiveNegotiations(player) ? null : OfferWindow.Open(page, player);
        if (form == null) _asked = null;
        return form;
    }

    /// <summary>
    /// Starts a new offer for a player from a page of your own: on the page for offers if there is one and it is on, otherwise in the game's
    /// window. Check first whether the game allows an offer, for example in its menu on a right-click.
    /// </summary>
    public static void Open(DataPlayer player)
    {
        if (!TakeOver(player, null, creator => creator.ShowTransferOffer(player, null))) PopupCreator.Instance.ShowTransferOffer(player, null);
    }

    /// <summary>Whether the page has taken over from the game's window that is about to open.</summary>
    internal static bool TakeOver(DataUser? person, DataEmail? email, Action<PopupCreator> gameWindow)
    {
        if (_isGames || _page is not { } page) return false;
        try
        {
            if (!Ask.Any(_isOn) || !GamePages.IsOpen || GamePages.IsCovered()
                || person?.TryCast<DataPlayer>() is not { } player || string.IsNullOrEmpty(player.TeamId)) return false;
            if (GamePages.Current == page.Name)
            {
                // It shows another offer. That one goes first, so that Back still leads to where the player came from.
                OfferWindow.Close();
                Finished(page);
            }
            page.Open(player);
            if ((email != null ? OfferWindow.Open(page, email) : OfferWindow.Open(page, player)) != null)
            {
                _asked = new(player.Id, email, gameWindow);
                return true;
            }
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not open the page for an offer: {e}"); }
        Ui.Safely("going back to the game's transfer window", () => Leave(page));
        return false;
    }

    /// <summary>Runs something that opens the game's own window.</summary>
    internal static void WithGameWindow(Action show)
    {
        var before = _isGames;
        _isGames = true;
        try { show(); }
        finally { _isGames = before; }
    }

    /// <summary>The offer is sent or declined, or the form is gone, so the page has nothing left to show.</summary>
    internal static void Finished(ModPage page)
    {
        if (page != _page) return;
        _asked = null;
        Leave(page);
    }

    /// <summary>The page couldn't be drawn. The game's window opens instead, once the drawing is over.</summary>
    internal static void Failed(ModPage page) => _failed |= page == _page && _asked != null;

    internal static void Tick()
    {
        if (!_failed) return;
        _failed = false;
        if (_asked is not { } asked || _page is not { } page) return;
        _asked = null;
        OfferWindow.Close();
        Leave(page);
        WithGameWindow(() => asked.GameWindow(PopupCreator.Instance));
    }

    internal static void Forget() => (_asked, _failed) = (null, false);

    /// <summary>Back to where the player came from, unless the game has already gone on to a page of its own.</summary>
    private static void Leave(ModPage page)
    {
        if (GamePages.Current != page.Name) return;
        var windows = MainWindows._instance;
        if (windows._historyBack.Count > 0) windows.GoBack();
        else windows.SwitchWindows("home");
    }
}

/// <summary>The button on a player's page hands its tab over. The menu on a right-click and the chats don't, and keep the game's window.</summary>
[HarmonyPatch(typeof(PopupCreator), nameof(PopupCreator.ShowTransferOffer))]
internal static class NewOfferPagePatch
{
    private static bool Prefix(DataUser player, PlayerTransferWindow window) =>
        window == null || !OfferPages.TakeOver(player, null, creator => creator.ShowTransferOffer(player, window));
}

/// <summary>The game's Send ends in one of these for a new bid, for another one in the same talks and for a price of your own.</summary>
[HarmonyPatch]
internal static class OfferSentPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        nameof(ContractEngine.CreateTransferOffer), nameof(ContractEngine.SendAgainTransferOffer), nameof(ContractEngine.SendUserCounterTransferOfferAsSeller),
    }.Select(name => AccessTools.Method(typeof(ContractEngine), name));

    private static void Postfix()
    {
        try { OfferPages.HasSent(null); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not note an offer sent from its page: {e}"); }
    }
}

/// <summary>A yes to their bid.</summary>
[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.AddToTransfer))]
internal static class OfferAcceptedPatch
{
    private static void Postfix(ContractOffer offer)
    {
        try { if (offer != null) OfferPages.HasSent(offer); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not note a bid accepted on its page: {e}"); }
    }
}

[HarmonyPatch(typeof(PopupCreator), nameof(PopupCreator.ShowOfferForEditTransfer))]
internal static class OfferReplyPagePatch
{
    private static bool Prefix(TransferOfferContent email) =>
        email?.Email is not { } letter || !OfferPages.TakeOver(email.ContractData?.User, letter, creator => creator.ShowOfferForEditTransfer(email));
}
