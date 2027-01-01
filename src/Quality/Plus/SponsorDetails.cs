using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.SponsorLook;

namespace Quality;

/// <summary>Only the selected sponsor. The list and both confirmations still belong to the game.</summary>
internal static class SponsorDetails
{
    private const float Width = 552f, Pad = 28f, Inner = Width - 2 * Pad;
    private const int Requests = 5;

    internal static void Draw(Transform box, ChooseOfSponsors chooser, List<SponsorSight> sights)
    {
        var pending = DataSponsors.List.Cast<Il2CppSystem.Collections.Generic.List<DataSponsor>>().Snapshot().Count(s => s.Status == SponsorStatus.AwaitingResponse);
        var viewers = sights.Count > 0 ? sights[0].Viewers : Finances.Standing().Viewers;
        Facts(box, (T("Offers under way"), T($"{pending} of {Requests}")), (T("Signed sponsors"), T($"{sights.Count} of {SponsorsEventEngine.MaxSponsors}")),
            (T("Viewers in six months"), viewers is { } seen ? Many(seen) : T("Too early to say")));
        if (chooser._currentSponsor is not { } sponsor) return;
        var (part, logo) = Card(box, "Sponsor details", sponsor, 0f, 51f, Width, 908f);
        var on = part.Rect;
        on.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
        Logo(on, logo, Pad, 26f, 160f);
        OneLine(on, sponsor.Name.ToUpper(Translations.Culture), 54f, White, 212f, 46f, 312f, 68f, bold: true, least: 26f);
        Lines(on, Tier(sponsor), 18f, Pale, 214f, 114f, 310f, 48f);
        Fill(on, Hex(0x050509, 0.78f), 0f, 212f, Width, 696f);
        Fill(on, Hex(0x08090d, 0.72f), 0f, 786f, Width, 122f);
        if (sights.Find(s => s.Sponsor.Id == sponsor.Id) is { } signed)
        {
            Signed(on, chooser, signed);
            return;
        }

        var preview = Finances.Preview(sponsor);
        var conflict = SponsorsEventEngine.Instance.GetConflictingSponsor(sponsor);
        string? blocked = sponsor.Status switch
        {
            SponsorStatus.AwaitingResponse => T($"Answer by {LoanWatch.DateOf(sponsor.ResponseDate):d MMMM yyyy}"),
            SponsorStatus.Unavailable => T($"You can ask again on {LoanWatch.DateOf(sponsor.NextDateAvailable):d MMMM yyyy}."),
            _ when conflict != null => T($"{conflict.Name} already sponsors you in this category."),
            _ when sights.Count >= SponsorsEventEngine.MaxSponsors => T("You already have six sponsors."),
            _ when pending >= Requests => T("Five sponsors are still deciding."),
            _ => null
        };
        if (blocked != null)
            Status(on, sponsor.Status == SponsorStatus.AwaitingResponse ? T("Already asked") : T("Unavailable"), blocked, Warm);
        else if (preview.Interested)
            Status(on, T("Interested today"), T("It decides when it answers and can still turn you down."), SquadFacts.Green);
        else
            Status(on, T("Not interested today"), preview.Reach.Total < preview.Required ? T("It wants a better-known club.") : T("Your club is big enough. Try again another day."), Warm);

        if (blocked == null && !preview.Interested) Points(on, preview, viewers != null);
        else Terms(on, preview);

        var ask = NativeUi.Button(on, T("Ask sponsor"), () =>
        {
            if (blocked == null && chooser._currentSponsor?.Id == sponsor.Id && sponsor.Status == SponsorStatus.Available) chooser.ClickOffer();
        }, preview.Interested && blocked == null ? ButtonColor.Green : ButtonColor.Grey).Place(Pad, 822f, 214f, 50f);
        ask.Rect.name = "Ask sponsor";
        ask.Enabled = blocked == null;
        Lines(on, blocked ?? (preview.Interested ? T("It answers in a few days. After a no you can't ask again for a year.")
            : T("It would say no today. It decides in a few days. A no costs a year.")), 16f, Pale, 266f, 792f, 258f, 110f);
    }

    private static void Status(Transform on, string title, string why, Color ink)
    {
        OneLine(on, title, 30f, ink, Pad, 223f, Inner, 40f, bold: true, least: 15f);
        Lines(on, why, 17f, White, Pad, 263f, Inner, 46f);
    }

    private static void Terms(Transform on, SponsorPreview offer)
    {
        OneLine(on, T("If it signed today"), 18f, White, Pad, 317f, 262f, 30f, bold: true, least: 15f);
        OneLine(on, T("Sure every month"), 16f, Pale, 300f, 317f, 224f, 30f, TextAlignmentOptions.MidlineRight, least: 15f);
        var most = Math.Max(1, Finances.FixedOf(SponsorDeal.Results, offer.Base) + Finances.MostExtra(SponsorDeal.Results, offer.Base));
        var y = 356f;
        foreach (var kind in Enum.GetValues<SponsorDeal>())
        {
            var sum = Finances.FixedOf(kind, offer.Base);
            OneLine(on, Finances.Name(kind), 21f, White, Pad, y, 298f, 28f, bold: true, least: 15f);
            OneLine(on, SponsorOffers.Extra(kind, offer.Base), 16f, Pale, Pad, y + 28f, 298f, 26f, least: 15f);
            OneLine(on, Deal.Money(sum), 34f, White, 336f, y, 188f, 54f, TextAlignmentOptions.MidlineRight, bold: true, least: 15f);
            Fill(on, Faint, Pad, y + 60f, Inner * (sum + Finances.MostExtra(kind, offer.Base)) / most, 7f);
            Fill(on, White, Pad, y + 60f, Inner * sum / most, 7f);
            y += offer.Goals.Count == 3 ? 74f : 84f;
        }
        OneLine(on, T("Goals on a 12-month Safe deal"), 18f, White, Pad, y, Inner, 30f, bold: true, least: 15f);
        y += 32f;
        foreach (var goal in offer.Goals)
        {
            OneLine(on, goal, 17f, White, Pad, y, Inner, 32f, least: 15f).Tooltip(goal);
            Fill(on, Faint, Pad, y + 33f, Inner, 1f);
            y += 36f;
        }
        var bonus = Deal.Money(offer.Bonus);
        Lines(on, offer.Goals.Count == 3 ? T($"Each goal pays up to {bonus} once. Results replaces the last goal with a top-four goal.")
            : T($"Each goal pays up to {bonus} once. Results adds a top-four goal."), 16f, Pale, Pad, y, Inner, 782f - y);
    }

    private static void Points(Transform on, SponsorPreview offer, bool knowsViewers)
    {
        var reach = offer.Reach;
        // Round the running totals so the four rows add up. Never round a near miss up to the threshold.
        var have = (int)Math.Floor(reach.Total);
        var missing = offer.Required - have;
        if (missing > 0)
        {
            OneLine(on, T(missing, "1 point short", $"{missing} points short"), 46f, White, Pad, 314f, Inner, 62f, bold: true, least: 15f);
            Fill(on, Faint, Pad, 390f, Inner, 14f);
            Fill(on, White, Pad, 390f, Inner * have / 100, 14f);
            Fill(on, SquadFacts.Orange, Pad + Inner * have / 100, 390f, Inner * missing / 100, 14f);
            var left = Label(on, T($"You have {have}"), 17f, White, true);
            var right = Label(on, T($"It wants {offer.Required}"), 17f, SquadFacts.Orange, true);
            var a = Mathf.Min(WidthOf(left), 238f);
            var b = Mathf.Min(WidthOf(right), 238f);
            var x = Mathf.Min(Inner * offer.Required / 100, Inner - b);
            var end = Inner * have / 100;
            left.Place(Pad + (end > x - 12f ? 0f : Mathf.Max(0f, end - a)), 408f, a, 30f);
            right.Place(Pad + Mathf.Max(a + 12f, x), 408f, b, 30f);
            foreach (var label in new[] { Tmp(left), Tmp(right) })
                (label.textWrappingMode, label.overflowMode) = (TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
        }
        else OneLine(on, T($"{have} of 100 points"), 40f, White, Pad, 330f, Inner, 72f, bold: true, least: 15f);
        OneLine(on, T("Where your points come from"), 18f, White, Pad, 465f, Inner, 30f, bold: true, least: 15f);
        double total = 0;
        var y = 504f;
        Row(T("Fans"), reach.Fans, 30);
        Row(knowsViewers ? T("Viewers in six months") : T("Player fame until viewers are known"), reach.Viewers, 30);
        Row(T("Your three best-known players"), reach.Stars, 25);
        Row(T("Club rating"), reach.Rating, 15);
        OneLine(on, T("If it signed today"), 17f, Pale, Pad, 702f, Inner, 26f, least: 15f);
        OneLine(on, T($"{Deal.Money(offer.Base)} a month on a Safe deal"), 19f, White, Pad, 732f, Inner, 32f, bold: true, least: 15f);

        void Row(string label, double part, int max)
        {
            var before = (int)total;
            total += part;
            var count = (int)total - before;
            OneLine(on, label, 17f, White, Pad, y, 358f, 28f, least: 15f);
            OneLine(on, T($"{count} of {max}"), 17f, White, 396f, y, 128f, 28f, TextAlignmentOptions.MidlineRight, bold: true, least: 15f);
            Fill(on, Faint, Pad, y + 31f, Inner, 3f);
            Fill(on, White, Pad, y + 31f, Inner * count / max, 3f);
            y += 44f;
        }
    }

    private static void Signed(Transform on, ChooseOfSponsors chooser, SponsorSight sight)
    {
        Status(on, SponsorCards.DealName(sight.Deal), SponsorCards.Term(sight), White);
        OneLine(on, Deal.Money(sight.Fixed), 62f, White, Pad, 326f, Inner, 76f, bold: true, least: 24f);
        OneLine(on, T("every month"), 18f, White, Pad, 402f, Inner, 30f, least: 15f);
        OneLine(on, SponsorOffers.Extra(sight.Deal, sight.Base), 18f, Pale, Pad, 436f, Inner, 32f, least: 15f);
        for (var i = 0; i < sight.Goals.Count; i++) SponsorCards.DrawGoal(on, sight.Goals[i], 488f + i * 48f, Inner, 15f);
        if (sight.Asks != SponsorQuestion.None)
            NativeUi.Button(on, T("Choose a deal"), () => SponsorsPage.OpenOffer(sight.Sponsor.Id), ButtonColor.Cyan).Place(Pad, 644f, 250f, 44f);
        if (chooser._questViews.Snapshot().FirstOrDefault(v => v._quest is { IsCompleted: true, IsClaimed: false } earned && sight.Sponsor.SponsorQuests.Contains(earned)) is { } view)
        {
            OneLine(on, T("Reward earned under the old rules"), 16f, Pale, Pad, 718f, 330f, 40f, least: 15f);
            NativeUi.Button(on, T("Claim"), () =>
            {
                if (chooser._currentSponsor?.Id != sight.Sponsor.Id || view._quest is not { IsCompleted: true, IsClaimed: false }) return;
                view.Claim();
                SponsorsPage.Renew();
            }, ButtonColor.Grey).Place(372f, 718f, 152f, 40f).Rect.name = "Claim reward";
        }
        NativeUi.Button(on, T("View contract"), () => SponsorCards.ShowContract(sight), ButtonColor.Cyan).Place(Pad, 822f, 260f, 50f).Rect.name = "View contract";
        NativeUi.Button(on, T("Fire"), () =>
        {
            if (chooser._currentSponsor?.Id == sight.Sponsor.Id && sight.Sponsor.Status == SponsorStatus.ContractSigned) chooser.ClickFireSponsor();
        }, ButtonColor.Red).Place(324f, 822f, 200f, 50f).Rect.name = "Fire sponsor";
    }
}
