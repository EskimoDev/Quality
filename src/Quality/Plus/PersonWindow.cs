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

    private static NativeTalk? _talk;

    private static void AttachTalks()
    {
        Negotiations.WindowOpened += popup =>
        {
            ClearTalk();
            if (popup._typeContract != TypeContract.FULLTIME || popup._user?.TryCast<DataPlayer>() is not { } player || !Has(player.Id)) return;
            LearnTerms(player.Id);
            if (PlusContracts.IsActive || !Negotiations.CanWatchWindow || !Negotiations.CanAddTerms || PlusCharacter.Asks(player) is not { Roots: not 0 }) return;
            var basis = popup._isAfterTransfer ? 0 : Basis(popup._offer);
            _talk = new(popup, player, basis > 0 ? basis : player.ComputeWage(GlobalValues.TeamId, true));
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
                if (_window._user?.Id != _player.Id || Comparing(_player.Id) || !int.TryParse(_window._durationTxt.text, out _months)
                    || PlusCharacter.LengthPrice(_player, _basis, _months) is not { } price) return;
                var length = ContractPage.LengthOf(price.Request);
                var line = price.Extra ? T($"{length}  +{PersonNumbers.LengthMore:P0}  ${price.Wage:N0} a month") : T($"{length}  ${price.Wage:N0} a month");
                foreach (var label in new[] { _window._typeContractTxt, _window._startDateTxt,
                    _window._lawyer?._recomendationText, _window._scout?._recomendationText,
                    _window._lawyer?._noStaffText, _window._scout?._noStaffText })
                {
                    if (label == null || !label.isActiveAndEnabled) continue;
                    var rect = label.rectTransform.rect;
                    var words = label.text + "\n" + line;
                    var needs = label.GetPreferredValues(words, rect.width, 0f);
                    if (needs.x > rect.width || needs.y > rect.height) continue;
                    (_label, _original, _shown) = (label, label.text, words);
                    label.text = words;
                    label.ForceMeshUpdate();
                    if (!label.isTextOverflowing) return;
                    Restore();
                }
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"Could not show contract length: {e}");
                ClearTalk();
            }
        }

        internal Action<ContractOffer>? Sending(ContractOfferPopup popup)
        {
            if (popup.Pointer != _window.Pointer || popup._user?.Id != _player.Id || !Has(_player.Id)
                || _label == null || !_label.isActiveAndEnabled || _label.text != _shown || _label.isTextOverflowing
                || !int.TryParse(popup._durationTxt.text, out var months) || months != _months) return null;
            return offer =>
            {
                if (offer.DurationMonth == months && offer.TypeContract == TypeContract.FULLTIME) Remember(offer, _basis);
                ClearTalk();
            };
        }
    }
}
