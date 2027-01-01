using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using UnityEngine;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>The card in a transfer email that waits for an answer: the sum, and bars on one scale for what it is measured against.</summary>
internal static class OfferCard
{
    internal static void Register(ConfigEntry<bool> on)
    {
        EmailCards.RegisterFor(Plugin.Id, "offer", email => Find(email) != null, (panel, card) =>
        {
            if (Find(card.Email) is not { } offer) return;
            ClubPlans.RestoreCashBid(card.Email);
            if (ClubPlans.DrawLetter(panel, card, offer, on.Value) || !on.Value) return;
            card.Frame = Color.clear; // The game's own boxes have no line around them.
            panel.Box(box => Draw(box, offer, offer.Person.Cast<DataPlayer>()));
        });
        on.SettingChanged += (_, _) => EmailCards.Refresh();
    }

    /// <summary>A bid for your player, or a club's price for your bid. Null for every other email.</summary>
    private static PendingOffer? Find(DataEmail email)
    {
        if (!email.IsActive || email.Content?.TryCast<TransferOfferContent>() == null) return null;
        return Offers.Pending.FirstOrDefault(o => o.Email.Pointer == email.Pointer) is { Kind: OfferKind.BidForYours or OfferKind.Haggling } offer
            && offer.Person?.TryCast<DataPlayer>() != null && SumOf(offer) > 0 ? offer : null;
    }

    /// <summary>What is on the table now. After the first round it is the other club's latest price.</summary>
    private static int SumOf(PendingOffer offer) => offer.Offer.CounterOffer > 0 || offer.Kind == OfferKind.Haggling ? offer.Offer.CounterOffer : offer.Price;

    private static float Draw(RectTransform into, PendingOffer offer, DataPlayer player)
    {
        const float high = 190f, photo = 150f, pad = 16f, row = 40f;
        var (width, isSelling, sum, value) = (into.rect.width, offer.Kind == OfferKind.BidForYours, SumOf(offer), MarketValue.Of(player));
        var club = (isSelling ? offer.To : offer.From)?.Name ?? "";
        var isNarrow = width < 760f; // The bars then go below.

        Fill(into, Dim, 0f, 0f, photo, high);
        DrawPhoto(into, player, photo / 2f, high, high - 8f, 1f);
        const float left = photo + pad;
        var words = isNarrow ? width - left - pad : (width - left) * 0.42f;
        DealSides.Short(into, player.Nick, 26f, White, left, 12f, words, 34f, bold: true);
        DealSides.Short(into, DealSides.About(player), 15f, Muted, left, 46f, words, 24f);
        OneLine(into, Deal.LabelOf(club, isSelling, offer.IsLoan), 15f, Muted, left, 82f, words, 22f, least: Least);
        OneLine(into, Deal.Money(sum), 38f, White, left, 104f, words, 46f, bold: true);
        OneLine(into, Deal.Compare(sum, value, offer.IsLoan), 15f, Ink, left, 152f, words, 24f, least: Least);

        var bars = new List<(string Label, string Text, double Size)> { (isSelling ? T("Their offer") : T("Their price"), Deal.Money(sum), sum) };
        if (!offer.IsLoan && value is { } worth) bars.Add((T("Market value"), Deal.Money(worth), worth));
        if (EstimateFor(offer, player, isSelling) is { Length: > 0 } estimate && Deal.SizeOf(estimate) is > 0 and var guess) bars.Add((T("Our scout's estimate"), estimate, guess));
        if (isSelling && Deal.PaidFor(player) is { } paid) bars.Add((T($"You paid, {paid.Day:MMMM yyyy}"), Deal.Money(paid.Fee), paid.Fee));
        if (!isSelling && PaymentPlans.OfferedIn(offer.Offer) is var last) bars.Add((T("Your last offer"), Deal.Money(last), last));

        var most = bars.Max(b => b.Size);
        var (x, y) = isNarrow ? (pad, high + 4f) : (left + words + pad, (high - bars.Count * row) / 2f);
        var room = width - x - pad;
        var (label, number) = (room * 0.38f, 104f);
        var full = room - label - number - 20f;
        for (var i = 0; i < bars.Count; i++, y += row)
        {
            var thick = i == 0 ? 14f : 8f;
            OneLine(into, bars[i].Label, 15f, i == 0 ? White : Muted, x, y, label, row, bold: i == 0, least: Least);
            Fill(into, Line, x + label + 10f, y + (row - thick) / 2f, full, thick);
            Fill(into, i == 0 ? White : Muted, x + label + 10f, y + (row - thick) / 2f, (float)(full * bars[i].Size / most), thick);
            OneLine(into, bars[i].Text, 16f, White, x + room - number, y, number, row, TMPro.TextAlignmentOptions.MidlineRight, bold: true, least: Least);
        }
        return isNarrow ? y + 8f : high;
    }

    /// <summary>The estimate on the scout's card in the game's window, which is as far off as the scout is. Empty without a scout.</summary>
    private static string EstimateFor(PendingOffer offer, DataPlayer player, bool isSelling)
    {
        if (DataStaffs.GetMyStaffByRole(StaffRole.Scout) is not { } scout) return "";
        return Deal.EstimateIn(new ScoutAdvisor().GetSummary(new OfferContext
        {
            User = player, Staff = scout, OfferType = OfferType.Transfer, IsUserSeller = isSelling, ContractType = offer.Offer.TypeContract, LoanDuration = offer.Offer.LoanDuration,
        }) ?? "");
    }
}
