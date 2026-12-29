using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine.Events;

namespace Quality;

internal static partial class PersonCharacter
{
    // Only a sent offer whose price was on screen gets an entry. The game keeps the offer itself.
    private static void Remember(ContractOffer offer, int basis) => Change(book =>
    {
        if (!string.IsNullOrEmpty(offer.Id)) book.Wages[offer.Id] = basis;
    });

    private static void ForgetClosed(Book book)
    {
        if (book.Wages.Count == 0) return;
        var open = DataOffers.ContractOffers.Snapshot().Where(o => o._isActiveNegolations).Select(o => o.Id).ToHashSet();
        foreach (var key in book.Wages.Keys.Where(id => !open.Contains(id)).ToList()) book.Wages.Remove(key);
    }

    private static int Basis(ContractOffer? offer)
    {
        if (!Active || offer == null || string.IsNullOrEmpty(offer.Id)) return 0;
        lock (Gate) return Current?.Wages.GetValueOrDefault(offer.Id) ?? 0;
    }

    private static PlusCharacter.Quote? NativeQuote(ContractOffer offer)
    {
        var basis = Basis(offer);
        if (basis <= 0 || offer.TypeContract != TypeContract.FULLTIME
            || !DataTeam.IsOwnedByUser(offer.TeamInput) || DataPlayers.Get(offer.UserId) is not { } player) return null;
        return Comparing(player.Id) ? null : PlusCharacter.LengthPrice(player, basis, offer.DurationMonth);
    }

    /// <summary>
    /// The wage that what a player says about the contract length, or about a friend or rival here, goes from, with QP Contracts off. Null if they say
    /// nothing and the game's own wage counts.
    /// </summary>
    /// <param name="last">The offer this replies to, or null.</param>
    internal static int? LengthBasis(DataPlayer player, ContractOffer? last)
    {
        if (PlusContracts.IsActive || IsLeading(player.Id) || !Negotiations.CanWatchWindow || !Negotiations.CanAddTerms) return null;
        var basis = Basis(last);
        if (basis <= 0) basis = player.ComputeWage(GlobalValues.TeamId, true);
        return PlusCharacter.LengthPrice(player, basis, PersonNumbers.Long) == null ? null : basis;
    }

    /// <summary>The length they want and its wage, for an offer of this many months. Null if there is nothing to say.</summary>
    /// <returns>Close is the friend or rival who counts, if the line itself is about the length. It is worth showing above it.</returns>
    internal static (string? Close, string Line)? LengthLine(DataPlayer player, int basis, int months)
    {
        if (Comparing(player.Id) || PlusCharacter.LengthPrice(player, basis, months) is not { } price) return null;
        var close = price.Bond == 0d ? null : BondRow(player);
        // Nothing says that somebody hidden counts.
        var length = price.Request.Roots != 0 ? ContractPage.LengthOf(price.Request) : close ?? T("The full wage");
        var line = price.Extra ? T($"{length}  +{PersonNumbers.LengthMore:P0}  ${price.Wage:N0} a month") : T($"{length}  ${price.Wage:N0} a month");
        return (price.Request.Roots != 0 ? close : null, line);
    }

    /// <summary>An offer went out with that line on screen for this many months, so its wage counts.</summary>
    internal static void SentWithLength(ContractOffer offer, int months, int basis)
    {
        if (offer.DurationMonth == months && offer.TypeContract == TypeContract.FULLTIME) Remember(offer, basis);
    }

    private static NativeTalk? _talk;

    private static void AttachTalks()
    {
        Negotiations.WindowOpened += popup =>
        {
            ClearTalk();
            if (popup._typeContract != TypeContract.FULLTIME || popup._user?.TryCast<DataPlayer>() is not { } player || !Has(player.Id)) return;
            LearnTerms(player.Id);
            if (LengthBasis(player, popup._isAfterTransfer ? null : popup._offer) is not { } basis) return;
            _talk = new(popup, player, basis);
            _talk.Show();
        };
        Negotiations.Sending += popup => _talk?.Sending(popup);
        Negotiations.AskedWage += offer => NativeQuote(offer)?.Wage ?? 0;
        Negotiations.AsksLess += offer => NativeQuote(offer)?.Less ?? 0d;
        GameEvents.CareerOpened += ClearTalk;
        NewOnly.SettingChanged += (_, _) => ClearTalk();
    }

    internal static void ClearTalk()
    {
        var old = _talk;
        _talk = null;
        try { old?.Restore(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not restore the contract window: {e}"); }
    }

    private sealed class NativeTalk
    {
        private readonly ContractOfferPopup _window;
        private readonly DataPlayer _player;
        private readonly int _basis;
        private TMP_Text? _label;
        private string _original = "", _shown = "";
        private int _months;

        internal NativeTalk(ContractOfferPopup window, DataPlayer player, int basis)
        {
            (_window, _player, _basis) = (window, player, basis);
            // SetupWindow replaces the listeners each time it fills this popup.
            window._durationTxt.onValueChanged.AddListener((UnityAction<string>)(Action<string>)(_ => Show()));
        }

        internal void Restore()
        {
            if (_label != null && _label.text == _shown) _label.text = _original;
            _label = null;
        }

        internal void Show()
        {
            if (_talk != this) return;
            try
            {
                Restore();
                if (_window._user?.Id != _player.Id || !int.TryParse(_window._durationTxt.text, out _months)
                    || LengthLine(_player, _basis, _months) is not var (close, line)) return;
                // The reason goes above it where both fit. The wage has to be seen in any case.
                if (close != null && Fits(close + "\n" + line)) return;
                Fits(line);
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"Could not show contract length: {e}");
                ClearTalk();
            }

            bool Fits(string line)
            {
                // With scout and lawyer hired no text has room below it. The title has room beside it.
                var title = _window.GetComponentsInChildren<TMP_Text>().FirstOrDefault(t => t.name == "titleTxt");
                foreach (var label in new[] { _window._typeContractTxt, _window._startDateTxt,
                    _window._lawyer?._recomendationText, _window._scout?._recomendationText,
                    _window._lawyer?._noStaffText, _window._scout?._noStaffText, title })
                {
                    if (label == null || !label.isActiveAndEnabled) continue;
                    var rect = label.rectTransform.rect;
                    var words = label.text + (label.name == "titleTxt" ? "  ·  " : "\n") + line;
                    var needs = label.GetPreferredValues(words, rect.width, 0f);
                    if (needs.x > rect.width || needs.y > rect.height) continue;
                    (_label, _original, _shown) = (label, label.text, words);
                    label.text = words;
                    label.ForceMeshUpdate();
                    if (!label.isTextOverflowing) return true;
                    Restore();
                }
                return false;
            }
        }

        internal Action<ContractOffer>? Sending(ContractOfferPopup popup)
        {
            if (popup.Pointer != _window.Pointer || popup._user?.Id != _player.Id || !Has(_player.Id)
                || _label == null || !_label.isActiveAndEnabled || _label.text != _shown || _label.isTextOverflowing
                || !int.TryParse(popup._durationTxt.text, out var months) || months != _months) return null;
            return offer =>
            {
                SentWithLength(offer, months, _basis);
                ClearTalk();
            };
        }
    }
}
