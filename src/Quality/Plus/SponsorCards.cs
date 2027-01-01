using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.SponsorLook;

namespace Quality;

/// <summary>The tab My sponsors: a card for each sponsor, the club's shirt, and the offers that wait.</summary>
internal static partial class SponsorCards
{
    private const float Top = 51f, CardWide = 504f, Step = 520f, Room = 808f, Right = 1050f, RightWide = Wide - Right, ButtonsTop = 889f, Pad = 28f;

    /// <returns>Where the shirt goes, or null if there is no room for it or no shirt.</returns>
    internal static RectTransform? Draw(RectTransform box, List<SponsorSight> sights, List<SponsorSight> offers, string? picked, Action<string> pick)
    {
        Facts(box, (T("Last payments"), Deal.Money(sights.Sum(s => (long)(s.Paid ?? 0)))), (T("Every month"), Deal.Money(sights.Sum(s => (long)s.Fixed))));
        if (sights.Count == 0) DrawNone(box);
        else
        {
            // Four large ones, or six lower ones. A free place says so.
            var (places, high, step) = sights.Count <= 4 ? (4, 396f, 412f) : (6, 258f, 275f);
            for (var i = 0; i < places; i++)
            {
                var (x, y) = (i % 2 * Step, Top + i / 2 * step);
                if (i < sights.Count) DrawCard(box, sights[i], x, y, high, places == 4, sights[i].Sponsor.Id == picked, pick);
                else DrawFree(box, i, x, y, high);
            }
            var view = NativeUi.Button(box, T("View contract"), () => ShowContract(sights.First(s => s.Sponsor.Id == picked)), ButtonColor.Cyan).Place(0f, ButtonsTop, 220f, 46f);
            view.Rect.name = "View contract";
            view.Enabled = picked != null;
            if (picked == null) OneLine(box, T("Pick a sponsor to see its contract."), 17f, Soft, 244f, ButtonsTop, 760f, 46f, least: Least);
        }
        return DrawSide(box, offers);
    }

    private static void DrawNone(RectTransform box)
    {
        const float wide = Step + CardWide;
        var stage = Stage(box, Top, wide, Room);
        stage.name = "No sponsors";
        SquadCards.Draw(stage, SquadCards.Soft("sponsor foot", 1, 64, (_, down) => (down - 0.35f) * 2.2f), Hex(0x0a0c12, 0.88f), 0f, 0f, wide, Room);
        OneLine(stage, T("No sponsors yet").ToUpper(Translations.Culture), 60f, White, 60f, 396f, wide - 120f, 76f, TextAlignmentOptions.Midline, bold: true); // All of it above the podium.
        OneLine(stage, T("Every sponsor pays on the 20th of each month. You find them on Overview."), 19f, Pale, 60f, 480f, wide - 120f, 30f, TextAlignmentOptions.Midline, least: Least);
        NativeUi.Button(stage, T("Find sponsors"), () => SponsorsPage.Show(SponsorTab.Overview)).Place((wide - 260f) / 2f, 536f, 260f, 46f);
    }

    private static void DrawFree(Transform box, int index, float x, float y, float high)
    {
        var card = Card(box, $"Free place {index + 1}", Hex(0x2a3142, 0.55f), Hex(0x141824, 0.55f), x, y, CardWide, high).Clickable(() => SponsorsPage.Show(SponsorTab.Overview));
        LightUp(card, Fill(card.Rect, Color.white, 0f, 0f, CardWide, high));
        OneLine(card.Rect, T("Room for a sponsor"), 22f, Soft, Pad, high / 2f - 34f, CardWide - 2f * Pad, 32f, TextAlignmentOptions.Midline, bold: true, least: Least);
        OneLine(card.Rect, T("Find one on Overview"), 16f, LinkBlue, Pad, high / 2f + 2f, CardWide - 2f * Pad, 24f, TextAlignmentOptions.Midline, least: Least);
    }

    private static void DrawCard(Transform box, SponsorSight sight, float x, float y, float high, bool isLarge, bool isPicked, Action<string> pick)
    {
        const float inner = CardWide - 2f * Pad;
        var (part, logo) = Card(box, $"Sponsor {sight.Sponsor.Id}", sight.Sponsor, x, y, CardWide, high);
        part.Clickable(() => pick(sight.Sponsor.Id));
        var on = part.Rect;
        var (mood, ink, why) = MoodOf(sight);
        var isOpen = sight.IsNew || sight.Asks == SponsorQuestion.Signing;
        var deal = isOpen ? T("No deal chosen yet") : DealName(sight.Deal);
        var name = sight.Sponsor.Name.ToUpper(Translations.Culture);
        var paid = isOpen ? T("Safe until you choose") : sight.Deal == SponsorDeal.Safe ? T("Always the same") : sight.Paid is { } last ? T($"{Deal.Money(last)} last time") : T("Not paid yet");
        float strip, first, each;
        if (isLarge)
        {
            const float left = 192f, room = CardWide - left - 18f;
            (strip, first, each) = (242f, 248f, 34f);
            Logo(on, logo, 24f, 18f, 142f);
            OneLine(on, name, 38f, White, left, 12f, room, 46f, bold: true, least: 18f);
            OneLine(on, Tier(sight.Sponsor), 16f, Pale, left, 57f, room, 24f, least: Least);
            OneLine(on, deal, 18f, White, left, 82f, room, 26f, bold: true, least: Least);
            OneLine(on, mood, 18f, ink, left, 107f, room, 26f, bold: true, least: Least);
            OneLine(on, why, 15f, Pale, left, 130f, room, 22f, least: Least);
            OneLine(on, Deal.Money(sight.Fixed), 42f, White, Pad, 168f, 236f, 48f, bold: true, least: 22f);
            OneLine(on, T("every month"), 16f, Pale, Pad, 214f, 236f, 24f, least: Least);
            OneLine(on, paid, 17f, White, 270f, 188f, CardWide - Pad - 270f, 26f, TextAlignmentOptions.MidlineRight, bold: sight.Deal != SponsorDeal.Safe, least: Least);
        }
        else
        {
            const float left = 118f, money = 152f, room = CardWide - left - money - Pad - 14f;
            (strip, first, each) = (106f, 110f, 33f);
            Logo(on, logo, 18f, 12f, 84f);
            OneLine(on, name, 25f, White, left, 10f, room, 32f, bold: true, least: 14f);
            OneLine(on, $"{Tier(sight.Sponsor)}  <b>{deal}</b>", 15f, Pale, left, 42f, room + 74f, 22f, least: Least);
            OneLine(on, why == "" ? mood : $"<b>{mood}</b>  {why}", 15f, ink, left, 67f, CardWide - left - 20f, 24f, least: Least);
            OneLine(on, Deal.Money(sight.Fixed), 27f, White, CardWide - money - Pad, 10f, money, 34f, TextAlignmentOptions.MidlineRight, bold: true, least: 16f);
            OneLine(on, T("every month"), 14f, Pale, CardWide - Pad - 86f, 43f, 86f, 20f, TextAlignmentOptions.MidlineRight, least: Least);
        }
        Fill(on, TournamentStage.Shade(0.3f, 0), 0f, strip, CardWide, high - strip);
        // Without a deal there are no goals yet, so it shows what can be chosen.
        var rows = isOpen ? Enum.GetValues<SponsorDeal>().Select(kind => Offered(kind, sight.Base)).ToList() : sight.Goals;
        for (var i = 0; i < rows.Count; i++) DrawGoal(on, rows[i], first + i * each, inner);
        var (words, tone) = sight.Leaves ? (T($"Leaves on {sight.End:d MMMM yyyy}"), Warm) : sight.GoesOn ? (T($"Goes on after {sight.End:d MMMM yyyy}"), White) : (TimeLeft(sight.DaysLeft), White);
        OneLine(on, words, 16f, tone, Pad, high - 36f, inner * 0.55f, 26f, bold: true, least: Least);
        LightUp(part, Fill(on, Color.white, 0f, 0f, CardWide, high));
        // After the light, so that it can be clicked itself.
        if (sight.Asks != SponsorQuestion.None)
            OneLine(on, T("Choose a deal"), 16f, SquadFacts.Orange, Pad + inner * 0.55f, high - 36f, inner * 0.45f, 26f, TextAlignmentOptions.MidlineRight, bold: true, least: Least)
                .Clickable(() => SponsorsPage.OpenOffer(sight.Sponsor.Id)).Rect.name = "Choose";
        if (isPicked) Frame(on, CardWide, high);
    }

    /// <summary>A deal that can be chosen, as a row in the place of a goal.</summary>
    private static SponsorGoalSight Offered(SponsorDeal kind, int sum)
    {
        var extra = Deal.Money(Finances.MostExtra(kind, sum));
        var text = kind switch
        {
            SponsorDeal.Audience => T($"Audience, up to {extra} more by viewers"),
            SponsorDeal.Results => T($"Results, up to {extra} more by places"),
            _ => T("Safe, nothing on top")
        };
        return new(text, T($"{Deal.Money(Finances.FixedOf(kind, sum))} a month"), 0, false, false);
    }

    internal static void DrawGoal(Transform on, SponsorGoalSight goal, float y, float wide, float least = Least)
    {
        const float most = 180f;
        var ink = goal.Done ? SquadFacts.Green : goal.Behind ? Warm : White;
        var now = OneLine(on, goal.Now, 15f, ink, Pad + wide - most, y, most, 23f, TextAlignmentOptions.Right, bold: true, least: least);
        var text = OneLine(on, goal.Text, 15f, Pale, Pad, y, wide - Mathf.Min(most, WidthOf(now)) - 12f, 23f, TextAlignmentOptions.Left, least: least);
        if (least > Least) text.Tooltip(goal.Text);
        Fill(on, Faint, Pad, y + 25f, wide, 3f);
        if (goal.Share > 0) Fill(on, goal.Done ? SquadFacts.Green : Bar, Pad, y + 25f, wide * Mathf.Clamp01((float)goal.Share), 3f);
    }

    internal static string DealName(SponsorDeal deal) => deal switch { SponsorDeal.Audience => T("Audience deal"), SponsorDeal.Results => T("Results deal"), _ => T("Safe deal") };

    private static string TimeLeft(int days)
    {
        if (days <= 31) return T(Math.Max(0, days), "1 day left", $"{Math.Max(0, days)} days left");
        var months = (int)Math.Round(days / 30.4);
        return T(months, "1 month left", $"{months} months left");
    }

    /// <summary>A sponsor only looks at viewers: below half of those at the signing it doesn't renew. The words in between say how near that is.</summary>
    private static (string Mood, Color Ink, string Why) MoodOf(SponsorSight sight)
    {
        if (sight.IsNew) return (T("Signed today"), White, T("Choose a deal when its email arrives"));
        if (sight.Reached is not { } reached) return (T("Too early to say"), White, T("It will look at your viewers"));
        var why = T($"{100 * reached:0}% of the viewers at the signing");
        return reached >= 1.25 ? (T("Very happy"), SquadFacts.Green, why) : reached >= 0.75 ? (T("Happy"), SquadFacts.Green, why)
            : reached >= 0.5 ? (T("Worried"), SquadFacts.Orange, why) : (T("Not happy"), Warm, why);
    }

    // The right side

    private static RectTransform? DrawSide(RectTransform box, List<SponsorSight> offers)
    {
        RectTransform? shirt = null;
        var top = Top + 14f;
        if (offers.Count <= 2 && SponsorShirt.Exists)
        {
            var area = Fill(box, Color.clear, 0f, 0f, 0f, 0f);
            area.PlaceInMiddle(Right, Top - 28f, RightWide, 404f); // The game's shirt hangs a little below the middle.
            (shirt, area.Rect.name) = (area.Rect, "Shirt");
            top = 487f;
        }
        Head(box, T("Offers waiting"), "", Right, top, RightWide);
        if (offers.Count == 0)
        {
            var none = Card(box, "No offers", Hex(0x2a3142, 0.75f), Hex(0x141824, 0.75f), Right, top + 26f, RightWide, 162f).Rect;
            OneLine(none, T("Nothing to answer"), 24f, White, Pad, 22f, RightWide - 2f * Pad, 34f, bold: true, least: Least);
            TrainingPage.Lines(none, T("A new sponsor sends its deals by email and asks again a month before its contract ends."), 16f, Pale, Pad, 62f, RightWide - 2f * Pad, 76f);
            return shirt;
        }
        var step = Mathf.Min(178f, (Top + Room - top - 26f) / offers.Count);
        for (var i = 0; i < offers.Count; i++) DrawOffer(box, offers[i], top + 26f + i * step, step - 14f);
        return shirt;
    }

    private static void DrawOffer(Transform box, SponsorSight offer, float y, float high)
    {
        const float button = 138f;
        var (part, logo) = Card(box, $"Offer {offer.Sponsor.Id}", offer.Sponsor, Right, y, RightWide, high);
        var on = part.Rect;
        var side = high - 36f;
        Logo(on, logo, 18f, 18f, side);
        var left = side + 40f;
        var room = RightWide - left - 20f;
        OneLine(on, offer.Sponsor.Name.ToUpper(Translations.Culture), 28f, White, left, high * 0.09f, room, 34f, bold: true, least: 15f);
        OneLine(on, T($"Answer by {offer.Until:d MMMM}"), 15f, SquadFacts.Orange, left, high * 0.09f + 33f, room, 22f, least: Least);
        OneLine(on, Deal.Money(offer.Base), 30f, White, left, high - 68f, room - button - 12f, 34f, bold: true, least: 18f);
        OneLine(on, offer.Asks == SponsorQuestion.Renewal ? T("a month on a Safe deal, as a renewal") : T("a month on a Safe deal"), 16f, Pale, left, high - 34f, room - button - 12f, 22f, least: Least);
        Fill(on, Hex(0x0a0c12, 0.62f), RightWide - button - 20f, high - 62f, button, 44f); // The game's button is half clear, and grey on a red card.
        NativeUi.Button(on, T("Open"), () => SponsorsPage.OpenOffer(offer.Sponsor.Id), ButtonColor.Cyan).Place(RightWide - button - 20f, high - 62f, button, 44f);
    }
}
