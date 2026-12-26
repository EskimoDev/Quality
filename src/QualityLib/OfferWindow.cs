using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace QualityLib;

/// <summary>
/// The game's transfer form, while a mod page supplies the controls. <see cref="OfferPages.For"/> has the open one. What the page sets goes into
/// the game's own fields, and Send is the game's own button, so its checks, warnings and emails stay.
/// </summary>
public sealed class OfferWindow : IDisposable
{
    /// <summary>What Send did. After Refused and Question the game shows a window of its own over the page.</summary>
    public enum Result { Sent, Refused, Question }

    /// <summary>What a member of staff says on the form. Texts the game doesn't show are empty. Without that staff only the last two are there.</summary>
    public readonly record struct Card(string Label, string Details, string Summary, string Advice, string NoStaff, string Search);

    private static OfferWindow? _current;
    private readonly ModPage _page;
    private readonly TransferOfferPopup _popup;
    private readonly DataEmail? _email;
    private readonly long _day = DayAdvance.Today;
    private readonly int _opened = Time.frameCount;
    private readonly PopupBgController[] _shades;
    private readonly CanvasGroup _group;
    private readonly bool _addedGroup;
    private readonly (float Alpha, bool Interactable, bool Blocks) _before;
    private (IntPtr User, IntPtr Offer, IntPtr Email, bool IsFirst, bool IsListing) _opensWith;
    private bool _question;

    private OfferWindow(ModPage page, TransferOfferPopup popup, DataEmail? email)
    {
        (_page, _popup, _email) = (page, popup, email);
        _shades = popup.GetComponentsInChildren<PopupBgController>(true).Where(shade => shade.enabled).ToArray();
        _group = popup.GetComponent<CanvasGroup>();
        _addedGroup = _group == null;
        if (_addedGroup) _group = popup.gameObject.AddComponent<CanvasGroup>();
        _before = (_group.alpha, _group.interactable, _group.blocksRaycasts);
    }

    internal static OfferWindow? Current => _current;

    /// <summary>The bid or answer this is a reply to, or null for a new bid.</summary>
    public PendingOffer? Offer { get; private init; }

    internal static OfferWindow? Open(ModPage page, DataPlayer player) =>
        Open(page, player, null, creator => creator.ShowTransferOffer(player, null));

    internal static OfferWindow? Open(ModPage page, DataEmail email)
    {
        // Confirm on an agreed bid can actually finish a deal or open a different form.
        if (PendingOffer.In(email) is not { Kind: OfferKind.Haggling or OfferKind.BidForYours, Person: { } person } pending
            || email.Content.TryCast<TransferOfferContent>() is not { } content
            || DataOffers.ContractTransfers.Contains(pending.Offer)
            || email.Content.Actions?.GetConfirmState() is not { Visible: true, Interactable: true }) return null;
        return Open(page, person, pending, creator => creator.ShowOfferForEditTransfer(content));
    }

    private static OfferWindow? Open(ModPage page, DataUser person, PendingOffer? offer, Action<PopupCreator> show)
    {
        Plugin.Need(Mark("offers on their own page"), typeof(TransferFormTakenPatch));
        if (_current != null || GamePages.Current != page.Name || Passing || GamePages.IsCovered()) return null;
        var creator = PopupCreator.Instance;
        if (creator == null || creator._popupTransferOffer == null || creator._popupTransferOffer.gameObject.activeSelf
            || QuestionOrNotice(creator)) return null;
        var form = new OfferWindow(page, creator._popupTransferOffer, offer?.Email) { Offer = offer };
        try
        {
            // Each PopupBgController acquires its own scene dimmer on enable. Leave the others alone.
            foreach (var shade in form._shades) shade.enabled = false;
            OfferPages.WithGameWindow(() => show(creator));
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
            Plugin.Logger.LogError($"Could not use the transfer window on a page: {e}");
            return null;
        }
        finally
        {
            if (_current != form) form.Restore();
        }
    }

    internal static bool Passing => CalendarController.Instance?.IsDayInProgress != false || Skips.IsSkipping;
    internal ModPage Page => _page;

    // A new bid leaves the last offer and email in the game's fields, so they are compared with what was there on opening.
    private static (IntPtr, IntPtr, IntPtr, bool, bool) Contents(TransferOfferPopup popup) =>
        (popup._user?.Pointer ?? IntPtr.Zero, popup._offer?.Pointer ?? IntPtr.Zero, popup._email?.Pointer ?? IntPtr.Zero, popup._isFirstOffer, popup._isListingMode);

    /// <summary>Whether the game's window is still about the player and the offer it was opened for here.</summary>
    private bool IsOurs => _popup != null && Contents(_popup) == _opensWith;

    internal bool IsAbout(DataPlayer player, DataEmail? email) => IsOurs && _popup._user?.Id == player.Id
        && (_email?.Pointer ?? IntPtr.Zero) == (email?.Pointer ?? IntPtr.Zero);

    /// <summary>False once it was sent, or the player left the page or went on to the next day, or the game needed its window for something else.</summary>
    public bool IsOpen => _current == this && IsOurs && _popup.gameObject.activeInHierarchy
        && GamePages.Current == _page.Name && !Passing && DayAdvance.Today == _day && _email is not { IsActive: false };

    // Start installs the input listeners the first time Unity shows the form.
    /// <summary>Whether it takes changes: from the frame after it opened, while none of the game's windows is over the page.</summary>
    public bool Ready => IsOpen && Time.frameCount != _opened && !GamePages.IsCovered();

    internal string Title => Text(_popup._titleLocalizer?.GetComponentInChildren<TMP_Text>());

    /// <summary>The game's warning about the date or a price that is no longer valid, or empty.</summary>
    public string Warning => Text(_popup._tournamentWarningTxt);
    public Card Scout => Read(_popup._scoutRecomendation);
    public Card Cfo => Read(_popup._cfoRecomendation);

    /// <summary>The line about a player who has announced retirement, as above the game's own window, or empty.</summary>
    public string Retiring => RetiringNotice.TextFor(_popup._user) ?? "";

    private static string Text(TMP_Text? label) => label != null && label.isActiveAndEnabled ? label.text ?? "" : "";
    private static Card Read(PopupRecomendations card) => new(Text(card._imageLable), Text(card._staffDetailsText),
        Text(card._summaryText), Text(card._recomendationText), Text(card._noStaffText), Text(card._searchButton?._text));

    /// <summary>The fee as it stands in the game's field. Setting it does what leaving that field does.</summary>
    public string Fee
    {
        get => _popup._feeTxt.text;
        set { if (Ready && _popup._feeTxt.interactable) Enter(_popup._feeTxt, value); }
    }

    // The game takes a number over when the player leaves the field, not on each key.
    private static void Enter(TMP_InputField field, string value)
    {
        field.text = value;
        field.onEndEdit.Invoke(field.text);
    }

    private DatePicker Picker => _popup._transferDate;
    /// <summary>The first day the game allows.</summary>
    public DateTime MinDate => new(Picker._minDate.Ticks);
    /// <summary>The last day the game allows.</summary>
    public DateTime MaxDate => new(Picker._maxDate.Ticks);
    /// <summary>The day of the transfer.</summary>
    public DateTime Date
    {
        get => new(Picker.GetSelectedDate().Ticks);
        set { if (Ready) Picker.SetDate(new(value.Ticks)); }
    }

    /// <summary>Whether this kind of deal can be chosen. In a reply only the kind it is about can.</summary>
    public bool Allows(TypeContract type) => (uint)type < _popup._contractType.options.Count
        && (_popup._contractType.interactable || type == Type);

    public TypeContract Type
    {
        get => (TypeContract)_popup._contractType.value;
        set
        {
            if (!Ready || !Allows(value)) return;
            _popup._contractType.value = (int)value;
            // The game counts with 3 months from the start, but leaves the field empty and then refuses to send.
            if (value == TypeContract.LOAN && CanSetLength && string.IsNullOrEmpty(LoanMonths))
                Enter(_popup._loanDurationTxt, $"{Math.Clamp(_popup._loanDuration, MinLoanMonths, MaxLoanMonths)}");
        }
    }

    public bool CanSetLength => _popup._loanDurationTxt.isActiveAndEnabled && _popup._loanDurationTxt.interactable;
    /// <summary>The shortest loan the game allows, in months.</summary>
    public int MinLoanMonths => 3;
    /// <summary>The longest loan the game allows for this player, in months.</summary>
    public int MaxLoanMonths => Math.Max(MinLoanMonths, _popup.MaxLoanTermForThisDeal());
    /// <summary>How long a loan is. The game puts it back into its limits.</summary>
    public string LoanMonths
    {
        get => _popup._loanDurationTxt.text;
        set { if (Ready && CanSetLength) Enter(_popup._loanDurationTxt, value); }
    }

    /// <summary>Whether the player can go to the main team or the academy.</summary>
    public bool CanChooseDestination => _popup._canChooseDestination && _popup._destinationDropdown != null
        && _popup._destinationDropdown.isActiveAndEnabled && _popup._destinationDropdown.interactable;
    public bool Academy
    {
        get => _popup.IsAcademyDestinationChosen();
        set { if (Ready && CanChooseDestination) _popup._destinationDropdown.value = value ? 1 : 0; }
    }

    /// <summary>
    /// Presses the game's Send. Once the offer is out, also after a question, the page from <see cref="OfferPages.Use"/> closes by itself.
    /// </summary>
    public Result Send()
    {
        if (_question && CoreBreakWarning.IsOpen) return Result.Question;
        if (!Ready) throw new InvalidOperationException("The transfer form isn't ready.");
        _popup.CreateOffer();
        if (_popup.gameObject.activeSelf)
        {
            _question = CoreBreakWarning.IsOpen;
            return _question ? Result.Question : Result.Refused;
        }
        Dispose();
        OfferPages.Finished(_page);
        return Result.Sent;
    }

    /// <summary>Whether there is something to decline.</summary>
    public bool CanDecline => _email?.Content.Actions?.GetCancelState() is { Visible: true, Interactable: true };

    /// <summary>Presses Decline in the email, and closes the page as <see cref="Send"/> does. False if that isn't possible now.</summary>
    public bool Decline()
    {
        if (!Ready || !CanDecline) return false;
        _email!.Content.Actions.Cancel();
        Dispose();
        OfferPages.Finished(_page);
        return true;
    }

    // CoreBreakWarningKeys may have handled Escape earlier this frame. Keep that press off the page too.
    internal static bool Covers(PopupCreator creator) => _current == null
        ? creator._popupTransferOffer != null && creator._popupTransferOffer.gameObject.activeInHierarchy
        : _current._question || QuestionOrNotice(creator);

    private static bool QuestionOrNotice(PopupCreator creator) => CoreBreakWarning.IsOpen
        || creator._notification?.gameObject.activeInHierarchy == true || creator._notification_biggerVersion?.gameObject.activeInHierarchy == true;

    internal static void Tick()
    {
        if (_current is not { } form) return;
        var isTaken = form._popup != null && !form.IsOurs;
        var answered = form._question && !CoreBreakWarning.IsOpen;
        // After Yes the game has sent it and put its window away. After No that is still there.
        var sent = answered && form._popup != null && !form._popup.gameObject.activeSelf;
        if (!form.IsOpen) form.Dispose();
        else if (answered) form._question = false;
        if (sent || isTaken) OfferPages.Finished(form._page);
    }

    /// <summary>The game is about to fill its window for something else. The page lets go of it and is left, and the window opens as usual.</summary>
    internal static void TakenBy(TransferOfferPopup popup)
    {
        if (_current is not { } form || form._popup == null || form._popup.Pointer != popup.Pointer) return;
        try
        {
            form.Dispose();
            OfferPages.Finished(form._page);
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
            if (_question && CoreBreakWarning.IsOpen) Ui.Safely("closing the transfer question", CoreBreakWarning.Cancel);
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

/// <summary>Everything that opens the game's transfer window fills it with one of these three, whoever calls it.</summary>
[HarmonyPatch]
internal static class TransferFormTakenPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        nameof(TransferOfferPopup.Init), nameof(TransferOfferPopup.InitByOffer), nameof(TransferOfferPopup.InitForListing),
    }.Select(name => AccessTools.Method(typeof(TransferOfferPopup), name));

    private static void Prefix(TransferOfferPopup __instance) => Ui.Safely("giving the transfer window back", () => OfferWindow.TakenBy(__instance));
}
