using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace QualityLib;

/// <summary>
/// The game's contract offer window, while a mod page supplies the controls. <see cref="ContractPages.For"/> has the open one. It works like
/// <see cref="OfferWindow"/>: what the page sets goes into the game's own fields, and Send is the game's own button.
/// </summary>
public sealed class ContractForm : IDisposable
{
    private static ContractForm? _current;
    private readonly ModPage _page;
    private readonly ContractOfferPopup _popup;
    private readonly DataEmail? _email;
    private readonly long _day = DayAdvance.Today;
    private readonly int _opened = Time.frameCount;
    private readonly PopupBgController[] _shades;
    private readonly CanvasGroup _group;
    private readonly bool _addedGroup;
    private readonly (float Alpha, bool Interactable, bool Blocks) _before;
    private (IntPtr User, IntPtr Offer, IntPtr Email, bool IsEmail, bool IsAfterTransfer) _opensWith;

    private ContractForm(ModPage page, ContractOfferPopup popup, DataEmail? email)
    {
        (_page, _popup, _email) = (page, popup, email);
        _shades = popup.GetComponentsInChildren<PopupBgController>(true).Where(shade => shade.enabled).ToArray();
        _group = popup.GetComponent<CanvasGroup>();
        _addedGroup = _group == null;
        if (_addedGroup) _group = popup.gameObject.AddComponent<CanvasGroup>();
        _before = (_group.alpha, _group.interactable, _group.blocksRaycasts);
    }

    internal static ContractForm? Current => _current;
    internal ModPage Page => _page;

    /// <summary>The agreed bid or the player's answer this is about. Null for a free agent or a renewal.</summary>
    public PendingOffer? Offer { get; private init; }

    internal static ContractForm? Open(ModPage page, DataPlayer player) => Open(page, player, null, creator => creator.ShowOffer(player));

    internal static ContractForm? Open(ModPage page, DataEmail email)
    {
        if (PendingOffer.In(email) is not { Kind: OfferKind.Haggling or OfferKind.BidAgreed, Person: { } person } pending
            || DataOffers.ContractTransfers.Contains(pending.Offer)
            || email.Content.Actions?.GetConfirmState() is not { Visible: true, Interactable: true }) return null;
        if (email.Content.TryCast<ContractOfferContent>() is { } answer) return Open(page, person, pending, creator => creator.EditContractOffer(answer));
        return pending.Kind == OfferKind.BidAgreed && email.Content.TryCast<TransferOfferContent>() is { } bid
            ? Open(page, person, pending, creator => creator.ShowOfferAfterTransfer(bid)) : null;
    }

    private static ContractForm? Open(ModPage page, DataUser person, PendingOffer? offer, Action<PopupCreator> show)
    {
        if (_current != null || GamePages.Current != page.Name || OfferWindow.Passing || GamePages.IsCovered()) return null;
        var creator = PopupCreator.Instance;
        if (creator == null || creator._popupContractOffer == null || creator._popupContractOffer.gameObject.activeSelf || HasNotice(creator)) return null;
        var form = new ContractForm(page, creator._popupContractOffer, offer?.Email) { Offer = offer };
        try
        {
            foreach (var shade in form._shades) shade.enabled = false;
            ContractPages.WithGameWindow(() => show(creator));
            if (!form._popup.gameObject.activeInHierarchy) return null; // The game refused the opening.
            if (form._popup._user?.Id != person.Id || offer != null && form._popup._offer?.Id != offer.Offer.Id)
            {
                form._popup.gameObject.SetActive(false);
                throw new InvalidOperationException("the game filled it in for something else");
            }
            form._opensWith = Contents(form._popup);
            (form._group.alpha, form._group.interactable, form._group.blocksRaycasts) = (0f, false, false);
            return _current = form;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not use the contract window on a page: {e}");
            return null;
        }
        finally
        {
            if (_current != form) form.Restore();
        }
    }

    private static (IntPtr, IntPtr, IntPtr, bool, bool) Contents(ContractOfferPopup popup) =>
        (popup._user?.Pointer ?? IntPtr.Zero, popup._offer?.Pointer ?? IntPtr.Zero, popup._email?.Pointer ?? IntPtr.Zero, popup._isCreateInEmails, popup._isAfterTransfer);

    /// <summary>Whether the game's window is still about the player and the offer it was opened for here.</summary>
    private bool IsOurs => _popup != null && Contents(_popup) == _opensWith;

    internal bool IsAbout(DataPlayer player, DataEmail? email) => IsOurs && _popup._user?.Id == player.Id
        && (_email?.Pointer ?? IntPtr.Zero) == (email?.Pointer ?? IntPtr.Zero);

    /// <summary>False once it was sent, or the player left the page or went on to the next day, or the game needed its window for something else.</summary>
    public bool IsOpen => _current == this && IsOurs && _popup.gameObject.activeInHierarchy
        && GamePages.Current == _page.Name && !OfferWindow.Passing && DayAdvance.Today == _day && _email is not { IsActive: false };

    /// <summary>Whether it takes changes: from the frame after it opened, while none of the game's windows is over the page.</summary>
    public bool Ready => IsOpen && Time.frameCount != _opened && !GamePages.IsCovered();

    public OfferWindow.Card Scout => Read(_popup._scout);
    public OfferWindow.Card Lawyer => Read(_popup._lawyer);

    /// <summary>The line about a player who has announced retirement, or empty.</summary>
    public string Retiring => RetiringNotice.TextFor(_popup._user) ?? "";

    private static string Text(TMP_Text? label) => label != null && label.isActiveAndEnabled ? label.text ?? "" : "";
    private static OfferWindow.Card Read(PopupRecomendations? card) => card == null ? new("", "", "", "", "", "") : new(Text(card._imageLable), Text(card._staffDetailsText),
        Text(card._summaryText), Text(card._recomendationText), Text(card._noStaffText), Text(card._searchButton?._text));

    // The game takes a number over when the player leaves the field, not on each key.
    private static void Enter(TMP_InputField field, string value)
    {
        field.text = value;
        field.onEndEdit.Invoke(field.text);
    }

    /// <summary>The monthly wage as it stands in the game's field.</summary>
    public string Wage
    {
        get => _popup._wageTxt.text;
        set { if (Ready && _popup._wageTxt.interactable) Enter(_popup._wageTxt, value); }
    }

    /// <summary>The shortest contract the game sends, in months.</summary>
    public int MinMonths => 3;
    /// <summary>The longest contract the game sends, in months.</summary>
    public int MaxMonths => 60;
    /// <summary>False for a loan, whose length the clubs have agreed.</summary>
    public bool CanSetLength => _popup._durationTxt.interactable;
    /// <summary>The length in months as it stands in the game's field.</summary>
    public string Months
    {
        get => _popup._durationTxt.text;
        set { if (Ready && CanSetLength) Enter(_popup._durationTxt, value); }
    }

    public bool IsLoan => _popup._typeContract == TypeContract.LOAN;
    public DateTime StartDate => new(_popup._startDate.Ticks);

    /// <summary>The first contract offer after a club agreed to your bid.</summary>
    public bool IsAfterTransfer => _popup._isAfterTransfer;

    /// <summary>Whether the player can go to the main team or the academy.</summary>
    public bool CanChooseDestination => _popup._canChooseDestination && _popup._destinationDropdown != null
        && _popup._destinationDropdown.isActiveAndEnabled && _popup._destinationDropdown.interactable;
    public bool Academy
    {
        get => _popup.IsAcademyDestinationChosen();
        set { if (Ready && CanChooseDestination) _popup._destinationDropdown.value = value ? 1 : 0; }
    }

    /// <summary>The wage the player named in the answer this is a reply to, or null.</summary>
    public int? NamedWage => Demand is { Quote: > 0 } asked ? asked.Quote : null;
    /// <summary>The shortest contract the player insists on, or null.</summary>
    public int? NamedMonths => Demand is { Demand: PlayerDemand.ContractLength } ? Offer!.Offer.PlayerDemandValue : null;
    private (PlayerDemand Demand, int Quote) Demand => Offer == null || IsAfterTransfer ? default : Negotiations.DemandIn(Offer.Offer);

    /// <summary>How the wage of the last offer counts in the one being sent, see <see cref="Send"/>.</summary>
    internal static double Scale { get; private set; } = 1d;

    /// <summary>
    /// Presses the game's Send. Once the offer is out, the page from <see cref="ContractPages.Use"/> closes by itself. After a refusal the game's
    /// message is over the page.
    /// </summary>
    /// <param name="asksLess">The share the player asks less because of what comes with this offer, as <see cref="Negotiations.AsksLess"/> will say. 0.1 is 10%. Below 0 they ask more.</param>
    /// <param name="askedLess">The same for the offer this is a reply to. Its wage is converted from one to the other, so that a change of terms isn't taken for a lower offer.</param>
    /// <returns>The offer that was sent, or null if there is none.</returns>
    public ContractOffer? Send(double asksLess = 0d, double askedLess = 0d)
    {
        if (!Ready) throw new InvalidOperationException("The contract form isn't ready.");
        if (asksLess is not (> -1d and < 1d) || askedLess is not (> -1d and < 1d)) throw new ArgumentOutOfRangeException(nameof(asksLess), "Give shares between -1 and 1.");
        var (known, person) = (DataOffers.ContractOffers.Snapshot().Select(o => o.Id).ToHashSet(), _popup._user.Id);
        Scale = (1d - asksLess) / (1d - askedLess);
        try { _popup.CreateOffer(); }
        finally { Scale = 1d; }
        if (_popup.gameObject.activeSelf) return null;
        var sent = DataOffers.ContractOffers.Snapshot().LastOrDefault(o => o.UserId == person && !known.Contains(o.Id));
        Dispose();
        ContractPages.Finished(_page);
        return sent;
    }

    /// <summary>Whether there is something to decline.</summary>
    public bool CanDecline => _email?.Content.Actions?.GetCancelState() is { Visible: true, Interactable: true };

    /// <summary>Presses Decline in the email, and closes the page as <see cref="Send"/> does. False if that isn't possible now.</summary>
    public bool Decline()
    {
        if (!Ready || !CanDecline) return false;
        _email!.Content.Actions.Cancel();
        Dispose();
        ContractPages.Finished(_page);
        return true;
    }

    internal static bool Covers(PopupCreator creator) => _current != null ? HasNotice(creator)
        : creator._popupContractOffer != null && creator._popupContractOffer.gameObject.activeInHierarchy;

    private static bool HasNotice(PopupCreator creator) => creator._notification?.gameObject.activeInHierarchy == true
        || creator._notification_biggerVersion?.gameObject.activeInHierarchy == true;

    internal static void Tick()
    {
        if (_current is not { } form || form.IsOpen) return;
        var isTaken = form._popup != null && !form.IsOurs;
        form.Dispose();
        if (isTaken) ContractPages.Finished(form._page);
    }

    /// <summary>The game is about to fill its window for something else. The page lets go of it and is left, and the window opens as usual.</summary>
    internal static void TakenBy(ContractOfferPopup popup)
    {
        if (_current is not { } form || form._popup == null || form._popup.Pointer != popup.Pointer) return;
        try
        {
            form.Dispose();
            ContractPages.Finished(form._page);
        }
        finally { popup.gameObject.SetActive(true); }
    }

    internal static void Left(Windows page)
    {
        if (_current?._page.Window == page.gameObject) Close();
    }

    internal static void Close() => _current?.Dispose();

    /// <summary>Puts the form away without sending anything. Leaving the page does the same.</summary>
    public void Dispose()
    {
        if (_current != this) return;
        _current = null;
        try
        {
            if (IsOurs) _popup.gameObject.SetActive(false); // Otherwise the player needs it now.
        }
        finally { Restore(); }
    }

    private void Restore()
    {
        if (_group != null)
        {
            if (_addedGroup) UnityEngine.Object.DestroyImmediate(_group);
            else (_group.alpha, _group.interactable, _group.blocksRaycasts) = _before;
        }
        foreach (var shade in _shades) if (shade != null) shade.enabled = true;
    }
}

/// <summary>
/// Opens a mod's own page where the game would open its contract offer window for a player: after a fee is agreed, for a free agent, for a renewal
/// and for the reply to a counter-offer. Staff keep the game's window, and so does everything that goes wrong.
/// </summary>
public static class ContractPages
{
    private sealed record Asked(string PlayerId, DataEmail? Email, Action<PopupCreator> GameWindow);

    private static ModPage? _page;
    private static Func<bool>? _isOn;
    private static Asked? _asked;
    private static bool _isGames, _failed;

    /// <summary>Uses this page for contract talks. It is opened for the player they are about.</summary>
    /// <param name="isOn">Asked on each click. With false the game's window opens.</param>
    public static void Use(ModPage page, Func<bool> isOn)
    {
        (_page, _isOn) = (page, isOn);
        Plugin.Need(Mark("contract talks on their own page"), typeof(NewContractPagePatch), typeof(AgreedBidPagePatch), typeof(ContractReplyPagePatch),
            typeof(ContractFormTakenPatch), typeof(LastWagePatch));
    }

    // Without the last two, a form could be about someone else, or the wage of the last offer would count wrongly.
    private static bool IsAttached => Plugin.IsAttached(typeof(ContractFormTakenPatch)) && Plugin.IsAttached(typeof(LastWagePatch));

    /// <summary>
    /// The form behind the page, or null if there is none now. Ask for it each time the page is drawn: after a visit to another page or a new
    /// day it is opened again, as long as there is still something to offer.
    /// </summary>
    public static ContractForm? For(ModPage page)
    {
        if (page != _page || _asked is not { } asked || page.Player is not { } player || player.Id != asked.PlayerId) return null;
        if (ContractForm.Current is { } open) return open.Page == page && open.IsOpen && open.IsAbout(player, asked.Email) ? open : null;
        if (GamePages.Current != page.Name || OfferWindow.Passing || GamePages.IsCovered()) return null; // Later, perhaps.
        // The player may have sent an offer from somewhere else in the meantime.
        var form = asked.Email != null ? ContractForm.Open(page, asked.Email) : DataOffers.HasActiveNegotiations(player) ? null : ContractForm.Open(page, player);
        if (form == null) _asked = null;
        return form;
    }

    /// <summary>Whether the page has taken over from the game's window that is about to open.</summary>
    internal static bool TakeOver(DataUser? person, DataEmail? email, Action<PopupCreator> gameWindow)
    {
        if (_isGames || _page is not { } page) return false;
        try
        {
            if (!Ask.Any(_isOn) || !IsAttached || !GamePages.IsOpen || GamePages.IsCovered() || person?.TryCast<DataPlayer>() is not { Retired: false } player) return false;
            if (GamePages.Current == page.Name)
            {
                // It shows another offer. That one goes first, so that Back still leads to where the player came from.
                ContractForm.Close();
                Finished(page);
            }
            page.Open(player);
            if ((email != null ? ContractForm.Open(page, email) : ContractForm.Open(page, player)) != null)
            {
                _asked = new(player.Id, email, gameWindow);
                return true;
            }
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not open the page for a contract: {e}"); }
        Ui.Safely("going back to the game's contract window", () => Leave(page));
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
        ContractForm.Close();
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

/// <summary>Free agents and renewals, from every button, menu and chat.</summary>
[HarmonyPatch(typeof(PopupCreator), nameof(PopupCreator.ShowOffer))]
internal static class NewContractPagePatch
{
    private static bool Prefix(DataUser player) => !ContractPages.TakeOver(player, null, creator => creator.ShowOffer(player));
}

[HarmonyPatch(typeof(PopupCreator), nameof(PopupCreator.ShowOfferAfterTransfer))]
internal static class AgreedBidPagePatch
{
    private static bool Prefix(TransferOfferContent email) =>
        email?.Email is not { } letter || !ContractPages.TakeOver(email.ContractData?.User, letter, creator => creator.ShowOfferAfterTransfer(email));
}

[HarmonyPatch(typeof(PopupCreator), nameof(PopupCreator.EditContractOffer))]
internal static class ContractReplyPagePatch
{
    private static bool Prefix(ContractOfferContent email) =>
        email?.Email is not { } letter || !ContractPages.TakeOver(email.ContractData?.User, letter, creator => creator.EditContractOffer(email));
}

/// <summary>Everything that opens the game's contract window fills it with one of these, whoever calls it.</summary>
[HarmonyPatch]
internal static class ContractFormTakenPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        nameof(ContractOfferPopup.Init), nameof(ContractOfferPopup.InitRecontract), nameof(ContractOfferPopup.InitAfterTransfer), nameof(ContractOfferPopup.InitByOffer),
    }.Select(name => AccessTools.Method(typeof(ContractOfferPopup), name));

    private static void Prefix(ContractOfferPopup __instance) => Ui.Safely("giving the contract window back", () => ContractForm.TakenBy(__instance));
}

/// <summary>
/// The game marks down an offer below the last one. If this offer comes with more or less beside the wage than the last one, that wage is converted
/// first. The wage the player named is already kept without terms, see <see cref="NamedWagePatch"/>.
/// </summary>
[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.CreateContractOffer))]
internal static class LastWagePatch
{
    private static void Prefix(ref int prevWage)
    {
        if (ContractForm.Scale != 1d) prevWage = (int)Math.Round(prevWage * ContractForm.Scale);
    }
}
