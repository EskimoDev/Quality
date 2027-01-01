using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.SponsorLook;

namespace Quality;

/// <summary>The tab Offers: the sponsor that asks on the stage, its three deals, their goals and the length. It only shows, the page keeps what is picked.</summary>
internal static class SponsorOffers
{
    private const float StageTop = 51f, StageHigh = 330f, ButtonsTop = 911f, Pad = 28f;

    /// <param name="pick">A deal and a length.</param>
    /// <param name="answer">Signs what is picked, or lets the contract end if it is true.</param>
    internal static void Draw(RectTransform box, SponsorSight offer, int sponsors, SponsorDeal kind, int months, Action<SponsorDeal, int> pick, Action<bool> answer)
    {
        var (fans, viewers, star) = Finances.Standing();
        var isRenewal = offer.Asks == SponsorQuestion.Renewal;
        var begin = isRenewal ? offer.End : offer.Start;
        DrawFacts(box, sponsors, fans);

        // The sponsor
        var stage = Stage(box, offer.Sponsor, StageTop, Wide, StageHigh);
        const float left = 602f, room = Wide - left - 40f;
        OneLine(stage, (isRenewal ? T("Wants a new contract") : T("Your new sponsor")).ToUpper(Translations.Culture), 18f, SquadFacts.Orange, left, 32f, room, 28f, bold: true, spacing: 20f, least: Least);
        OneLine(stage, offer.Sponsor.Name.ToUpper(Translations.Culture), 72f, White, left, 60f, room, 88f, bold: true, least: 26f);
        OneLine(stage, isRenewal ? T($"{Tier(offer.Sponsor)}. The contract now ends on {offer.End:d MMMM yyyy}.") : Tier(offer.Sponsor), 18f, Pale, left, 152f, room, 28f, least: Least);
        OneLine(stage, T($"Answer by {offer.Until:d MMMM}. Without an answer it is a Safe deal for 12 months."), 17f, SquadFacts.Orange, left, 182f, room, 28f, least: Least);
        var facts = new List<(string Label, string Value)> { (T("Your fans"), Many(fans)), (T("Viewers in six months"), viewers is { } seen ? Many(seen) : T("Too early to say")) };
        if (star != null) facts.Insert(1, (T("Your best-known player"), T($"{star.Nick}, popularity {star.PrRating:0}")));
        for (var i = 0; i < facts.Count; i++)
        {
            var x = left + i * (room / 3f);
            // Not Midline: that goes by the letters, and one with a "y" would stand higher than its neighbours.
            OneLine(stage, facts[i].Label, 15f, Pale, x, 242f, room / 3f - 20f, 24f, TextAlignmentOptions.Left, least: Least);
            OneLine(stage, facts[i].Value, 25f, White, x, 266f, room / 3f - 20f, 36f, TextAlignmentOptions.Left, bold: true, least: 15f);
        }

        // The three deals
        Head(box, T("Pick a deal"), T("You can't change it later"), 0f, 409f, Wide);
        const float wide = 526f, high = 280f;
        var kinds = Enum.GetValues<SponsorDeal>();
        for (var i = 0; i < kinds.Length; i++)
        {
            var deal = kinds[i];
            DrawDeal(box, offer, deal, i * (Wide - wide) / 2f, 433f, wide, high, deal == kind, () => pick(deal, months));
        }

        // Goals and length
        const float lengths = 1094f, goalsWide = 1073f, gap = 13f;
        var (goals, bonus) = Finances.GoalsIn(offer.Sponsor.Id, kind, months, offer.Base);
        var goalWide = (goalsWide + gap) / Math.Max(2, goals.Count) - gap; // Two or three fill the row.
        Head(box, T("Goals to plan for"), T("Miss one and only its bonus is gone"), 0f, 743f, goalsWide);
        for (var i = 0; i < goals.Count; i++)
        {
            var goal = goals[i];
            var card = Card(box, $"Goal {i + 1}", Hex(0x453a78), Hex(0x17122e), i * (goalWide + gap), 767f, goalWide, 122f).Rect;
            Sign(card, SponsorLook.SignOf(goal.Kind), Faint.a, goalWide - 125f, -6f, 134f);
            OneLine(card, goal.Title.ToUpper(Translations.Culture), 25f, White, 22f, 14f, goalWide - 40f, 34f, bold: true, least: 14f);
            OneLine(card, goal.Detail, 15f, Pale, 22f, 48f, goalWide - 40f, 24f, least: Least);
            OneLine(card, T($"+{Deal.Money(bonus)}"), 20f, SquadFacts.Green, 22f, 80f, goalWide - 40f, 28f, bold: true, least: Least);
        }
        Head(box, T("How long"), "", lengths, 743f, Wide - lengths);
        foreach (var (length, x) in new[] { (6, lengths), (12, lengths + 267f) })
        {
            const float lengthWide = 256f;
            var isOn = length == months;
            var card = Card(box, $"Length {length}", isOn ? Hex(0x6a3fb8) : Hex(0x3b3357), isOn ? Hex(0x1f1440) : Hex(0x171326), x, 767f, lengthWide, 122f).Clickable(() => pick(kind, length));
            OneLine(card.Rect, T($"{length} months"), 34f, White, 22f, 16f, lengthWide - 40f, 46f, bold: true, least: 18f);
            OneLine(card.Rect, T($"until {begin.AddMonths(length):d MMMM yyyy}"), 16f, Pale, 22f, 74f, lengthWide - 40f, 26f, least: Least);
            LightUp(card, Fill(card.Rect, Color.white, 0f, 0f, lengthWide, 122f));
            if (isOn) Frame(card.Rect, lengthWide, 122f);
        }

        // The answer
        NativeUi.Button(box, T("Sign"), () => answer(false)).Place(0f, ButtonsTop, 200f, 46f).Rect.name = "Sign";
        NativeUi.Button(box, T("Not now"), () => SponsorsPage.Show(SponsorTab.Mine), ButtonColor.Cyan).Place(218f, ButtonsTop, 180f, 46f).Rect.name = "Not now";
        var at = 416f;
        if (isRenewal)
        {
            var end = NativeUi.Button(box, T("Let it end"), () => answer(true), ButtonColor.Red).Place(at, ButtonsTop, 180f, 46f);
            end.Rect.name = "Let it end";
            end.Tooltip(T($"They pay until {offer.End:d MMMM yyyy} and then leave."));
            at += 198f;
        }
        var money = Deal.Money(Finances.FixedOf(kind, offer.Base));
        OneLine(box, isRenewal ? T($"{Finances.Name(kind)}, {months} months from {offer.End:d MMMM yyyy}: {money} every month.") : T($"{Finances.Name(kind)}, {months} months: {money} every month."),
            18f, Soft, at + 8f, ButtonsTop, Wide - at - 8f, 46f, least: Least).Rect.name = "What you sign";
    }

    private static void DrawFacts(Transform box, int sponsors, double fans)
    {
        var place = TeamPage.PlaceOf(GlobalValues.DataTeam);
        Facts(box, (T("World ranking"), place > 0 ? $"#{place}" : "-"), (T("Your fans"), T($"{fans:N0}")), (T("Your sponsors"), $"{sponsors}"));
    }

    private static void DrawDeal(Transform box, SponsorSight offer, SponsorDeal deal, float x, float y, float wide, float high, bool isOn, Action click)
    {
        var (from, to) = deal switch { SponsorDeal.Audience => (0x1b69b4, 0x081d38), SponsorDeal.Results => (0x9a6414, 0x2d1a05), _ => (0x12744f, 0x07251b) };
        var part = Card(box, $"Deal {deal}", Hex(from), Hex(to), x, y, wide, high).Clickable(click);
        var card = part.Rect;
        var sign = SponsorLook.SignOf(deal);
        Sign(card, sign, Faint.a, 300f, -20f, 280f);
        Sign(card, sign, 1f, 404f, 28f, 90f);
        const float strip = 50f;
        var inner = wide - 2f * Pad;
        OneLine(card, Finances.Name(deal).ToUpper(Translations.Culture), 18f, White, Pad, 22f, 350f, 28f, bold: true, spacing: 20f, least: Least);
        OneLine(card, Deal.Money(Finances.FixedOf(deal, offer.Base)), 58f, White, Pad, 54f, 360f, 70f, bold: true, least: 26f);
        OneLine(card, T("every month"), 17f, Pale, Pad, 122f, 350f, 26f, least: Least);
        var compared = offer.Asks == SponsorQuestion.Renewal ? offer.Viewers : offer.Expected; // A new contract starts from the viewers of its first day.
        var how = deal switch
        {
            SponsorDeal.Audience => compared is { } now and > 0 ? T($"Half of it for {Many(now)} in six months, all of it for {Many(2 * now)}") : T("By the viewers of the last six months"),
            SponsorDeal.Results => T("All of it for a title that month"),
            _ => T("The same every month, whatever happens")
        };
        OneLine(card, Extra(deal, offer.Base), 19f, White, Pad, 160f, inner, 28f, bold: true, least: Least);
        OneLine(card, how, 15f, Pale, Pad, 188f, inner, 26f, least: Least);
        Fill(card, TournamentStage.Shade(0.32f, 0), 0f, high - strip, wide, strip);
        OneLine(card, T("You would probably get"), 16f, Pale, Pad, high - strip, inner * 0.5f, strip, least: Least);
        OneLine(card, Finances.Likely(deal, offer.Base) is { } likely ? T($"{Deal.Money(likely)} a month") : T("Too early to say"), 19f, White, Pad + inner * 0.5f, high - strip, inner * 0.5f, strip,
            TextAlignmentOptions.MidlineRight, bold: true, least: Least);
        LightUp(part, Fill(card, Color.white, 0f, 0f, wide, high));
        if (isOn) Frame(card, wide, high);
    }

    internal static string Extra(SponsorDeal deal, int sum)
    {
        var extra = Deal.Money(Finances.MostExtra(deal, sum));
        return deal switch
        {
            SponsorDeal.Audience => T($"Up to {extra} more by viewers"),
            SponsorDeal.Results => T($"Up to {extra} more by places"),
            _ => T("Nothing on top")
        };
    }

    private static void Sign(Transform into, Sprite sign, float alpha, float x, float y, float side) => SquadCards.Draw(into, sign, new Color(1f, 1f, 1f, alpha), x, y, side, side);

    /// <summary>Nobody asks. Then it says who will ask next.</summary>
    internal static void DrawNone(RectTransform box, List<SponsorSight> sights)
    {
        DrawFacts(box, sights.Count, Finances.Standing().Fans);
        // Without any sponsor there is nothing below it, so it fills the page. The arena is larger then, and its podium further to the right.
        var isAlone = sights.Count == 0;
        var (stageHigh, left, down) = isAlone ? (808f, 800f, 239f) : (StageHigh, 602f, 0f);
        var room = Wide - left - 40f;
        var stage = Stage(box, StageTop, Wide, stageHigh);
        stage.name = "No offers";
        var dark = isAlone ? SquadCards.Soft("sponsor dark far", 64, 1, (across, _) => (across - 0.42f) * 6f) : SquadCards.Soft("sponsor dark", 64, 1, (across, _) => (across - 0.26f) * 6f);
        SquadCards.Draw(stage, dark, Hex(0x0a0c12, 0.62f), 0f, 0f, Wide, stageHigh);
        OneLine(stage, T("Nothing to answer").ToUpper(Translations.Culture), 56f, White, left, down + 72f, room, 72f, bold: true, least: 24f);
        TrainingPage.Lines(stage, T("A new sponsor sends its deals by email and asks again a month before its contract ends."), 18f, Pale, left, down + 152f, room, 56f);
        NativeUi.Button(stage, T("Find sponsors"), () => SponsorsPage.Show(SponsorTab.Overview)).Place(left, down + 232f, 260f, 46f);
        if (sights.Count == 0) return;
        Head(box, T("Your contracts"), "", 0f, 409f, Wide);
        var next = sights.OrderBy(s => s.End).ToList();
        for (var i = 0; i < next.Count; i++)
        {
            const float wide = 526f, high = 150f;
            var sight = next[i];
            var (part, logo) = Card(box, $"Next {sight.Sponsor.Id}", sight.Sponsor, i % 3 * (Wide - wide) / 2f, 433f + i / 3 * (high + 20f), wide, high);
            Logo(part.Rect, logo, 20f, 20f, 110f);
            OneLine(part.Rect, sight.Sponsor.Name.ToUpper(Translations.Culture), 28f, White, 154f, 22f, wide - 174f, 38f, bold: true, least: 15f);
            var words = sight.IsNew ? T("Choose a deal when its email arrives") : sight.Leaves ? T($"Leaves on {sight.End:d MMMM yyyy}") : sight.GoesOn ? T($"Goes on after {sight.End:d MMMM yyyy}")
                : T($"Asks again on {sight.End.AddMonths(-1):d MMMM yyyy}");
            OneLine(part.Rect, words, 17f, sight.Leaves ? Warm : White, 154f, 66f, wide - 174f, 26f, least: Least);
            OneLine(part.Rect, T($"{Deal.Money(sight.Fixed)} every month."), 16f, Pale, 154f, 94f, wide - 174f, 26f, least: Least);
        }
    }
}
