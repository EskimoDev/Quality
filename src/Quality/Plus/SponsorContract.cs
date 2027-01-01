using System;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;
using static Quality.SponsorLook;

namespace Quality;

internal static partial class SponsorCards
{
    private const float Inside = 1396f;
    private static NativeWindow? _contract;

    internal static void CloseContract() => _contract?.Close();

    internal static string Term(SponsorSight sight) => sight.Leaves ? T($"Leaves on {sight.End:d MMMM yyyy}")
        : sight.GoesOn ? T($"Goes on after {sight.End:d MMMM yyyy}")
        : sight.Asks == SponsorQuestion.Renewal ? T($"Answer by {sight.Until:d MMMM yyyy}")
        : sight.IsNew || sight.Asks == SponsorQuestion.Signing ? T("Safe until you choose") : TimeLeft(sight.DaysLeft);

    internal static void ShowContract(SponsorSight sight)
    {
        try
        {
            CloseContract();
            var window = _contract = NativeUi.Window(sight.Sponsor.Name, 1400f, 752f);
            window.Closed += () => _contract = null;
            // NativeWindow leaves 30 at the sides and 56 above. Keep its title and cross.
            var box = Card(window.Content, "Sponsor contract", Hex(0x283044), Hex(0x151922), -28f, -14f, Inside, 708f).Rect;
            var tint = Picture(box, sight);
            Timeline(box, sight);
            var side = sight.Goals.Count == 3 ? 996f : 832f;
            Goals(box, sight, side - 76f, tint);
            Viewers(box, sight, side, Inside - side - 32f);
            Fill(box, Faint, 32f, 638f, Inside - 64f, 1f);
            Lines(box, T($"Goal bonuses and everything above Safe share a limit of 4% of your income in 12 months. {Deal.Money(Finances.BonusRoom())} is left."),
                15f, Pale, 32f, 644f, 1140f, 58f);
            NativeUi.Button(box, T("Close"), window.Close).Place(1204f, 652f, 160f, 44f).Rect.name = "Close contract";
        }
        catch (Exception e)
        {
            CloseContract();
            Plugin.Logger.LogError($"Could not show the sponsor contract. {e}");
        }
    }

    private static Color Picture(Transform box, SponsorSight sight)
    {
        var club = GlobalValues.DataTeam;
        var (picture, logo) = Card(box, "Contract parties", sight.Sponsor, 0f, 0f, Inside, 296f);
        var on = picture.Rect;
        var badge = NativeUi.Logo(on, club);
        var crest = badge.Rect.GetComponent<Image>().sprite;
        var dark = Hex(0x0d1018);
        SquadCards.Draw(on, SquadCards.Soft("contract middle", 64, 1, (x, _) => (x - 0.12f) * 2f), dark, 0f, 0f, Inside, 296f);
        SquadCards.Draw(on, SquadCards.Soft("contract club", 64, 1, (x, _) => (x - 0.6f) * 2.5f), ColoursOf(crest).To, 0f, 0f, Inside, 296f);
        Logo(on, logo, 32f, 40f, 200f);
        Logo(on, crest, 1070f, 24f, 248f, plate: NeedsLightPlate(crest));
        badge.Remove();
        OneLine(on, sight.Sponsor.Name.ToUpper(Translations.Culture), 50f, White, 262f, 20f, 365f, 62f, bold: true, least: 15f);
        OneLine(on, Tier(sight.Sponsor), 18f, Pale, 262f, 82f, 365f, 28f, least: 15f);
        OneLine(on, club.Name.ToUpper(Translations.Culture), 50f, White, 645f, 20f, 365f, 62f, TextAlignmentOptions.MidlineRight, bold: true, least: 15f);
        OneLine(on, T("Your club"), 18f, Pale, 645f, 82f, 365f, 28f, TextAlignmentOptions.MidlineRight, least: 15f);
        OneLine(on, Deal.Money(sight.Fixed), 118f, White, 256f, 110f, 454f, 122f, bold: true, least: 36f);
        var extra = Finances.MostExtra(sight.Deal, sight.Base);
        Lines(on, extra > 0 ? T($"every month, and up to {Deal.Money(extra)} more") : T("every month, always the same"), 20f, White, 262f, 233f, 448f, 54f);
        OneLine(on, T("Last payment"), 17f, Pale, 722f, 148f, 288f, 28f, TextAlignmentOptions.MidlineRight, least: 15f);
        var last = sight.Paid is { } paid && sight.PaidOn is { } date ? T($"{Deal.Money(paid)} on {date:d MMMM}") : T("Not paid yet");
        OneLine(on, last, 22f, White, 722f, 178f, 288f, 36f, TextAlignmentOptions.MidlineRight, bold: true, least: 15f);
        var next = Finances.NextPayment();
        if (next <= sight.End || sight.GoesOn)
            OneLine(on, T($"The next one is on {next:d MMMM}"), 17f, Pale, 722f, 234f, 288f, 36f, TextAlignmentOptions.MidlineRight, least: 15f);
        return ColoursOf(logo).From;
    }

    private static void Timeline(Transform box, SponsorSight sight)
    {
        const float wide = Inside - 64f;
        Fill(box, Hex(0x0e1119), 0f, 296f, Inside, 98f);
        OneLine(box, DealName(sight.Deal), 19f, White, 32f, 302f, 624f, 30f, bold: true, least: 15f);
        OneLine(box, Term(sight), 19f, sight.Leaves ? Warm : White, 680f, 302f, 684f, 30f, TextAlignmentOptions.MidlineRight, bold: true, least: 15f);
        var today = LoanWatch.DateOf(GlobalValues.CurrentDate);
        float At(DateTime date) => wide * Mathf.Clamp01((date - sight.Start).Days / (float)Math.Max(1, (sight.End - sight.Start).Days));
        Fill(box, Faint, 32f, 340f, wide, 8f);
        Fill(box, Bar, 32f, 340f, At(today), 8f);
        Fill(box, Soft, 31f + At(sight.Renewal), 336f, 3f, 16f);
        Fill(box, White, 30f + At(today), 334f, 4f, 20f);
        var start = OneLine(box, T($"{sight.Start:d MMMM yyyy}"), 16f, Pale, 32f, 354f, 208f, 32f, least: 15f);
        var end = OneLine(box, T($"{sight.End:d MMMM yyyy}"), 16f, Pale, 1152f, 354f, 212f, 32f, TextAlignmentOptions.MidlineRight, least: 15f);
        const float gap = 12f;
        var left = WidthOf(start) + gap;
        var right = wide - WidthOf(end) - gap;
        Mark(today, T($"Today, {today:d MMMM}"), true);
        Mark(sight.Renewal, T($"Renewal, {sight.Renewal:d MMMM}"), false);

        void Mark(DateTime date, string text, bool current)
        {
            var at = At(date);
            if (at <= 0f || at >= wide) return;
            var label = Label(box, text, 16f, current ? White : Pale, current);
            var width = WidthOf(label);
            if (width > right - left) { label.Remove(); return; }
            var x = Mathf.Clamp(at - width / 2f, left, right - width);
            Tmp(label).alignment = TextAlignmentOptions.Midline;
            label.Place(32f + x, 354f, width, 32f);
            // Leave room for renewal on the correct side of today.
            if (date <= sight.Renewal) left = x + width + gap;
            else right = x - gap;
        }
    }

    private static void Goals(Transform box, SponsorSight sight, float wide, Color tint)
    {
        OneLine(box, T("Goals"), 20f, White, 32f, 404f, 216f, 34f, bold: true, least: 15f);
        if (sight.Goals.Count == 0)
        {
            Lines(box, sight.IsNew ? T("No deal chosen yet") : T($"Choose a deal by {sight.Until:d MMMM yyyy}."), 24f, Pale, 32f, 454f, wide, 106f);
            return;
        }
        OneLine(box, T($"Each pays up to {Deal.Money(sight.Bonus)} once"), 17f, Pale, 258f, 404f, wide - 226f, 34f, TextAlignmentOptions.MidlineRight, least: 15f);
        var room = (wide - (sight.Goals.Count - 1) * 28f - (sight.Goals.Any(g => g.Player != null) ? 178f : 0f)) / sight.Goals.Count;
        var x = 32f;
        foreach (var goal in sight.Goals)
        {
            if (goal.Player is { } player)
            {
                SquadCards.Draw(box, SquadCards.Soft("goal photo", 64, 1, (across, _) => 1f - across), tint, x, 444f, 178f + room, 172f);
                SquadCards.DrawBustPhoto(box, player, x + 8f, 446f, 152f, 170f, 76f, 210f, 0f, nobody: Pale);
                x += 178f;
            }
            OneLine(box, goal.Now, 38f, goal.Behind ? Warm : White, x, 446f, room, 50f, bold: true, least: 15f);
            Lines(box, goal.Text, 18f, Pale, x, 504f, room, 98f, TextAlignmentOptions.TopLeft);
            Fill(box, Faint, x, 610f, room, 6f);
            Fill(box, Bar, x, 610f, room * Mathf.Clamp01((float)goal.Share), 6f);
            x += room + 28f;
        }
    }

    private static void Viewers(Transform box, SponsorSight sight, float x, float wide)
    {
        OneLine(box, T("Viewers in six months"), 20f, White, x, 404f, wide, 34f, bold: true, least: 15f);
        var (mood, ink, _) = MoodOf(sight);
        var known = sight.Reached != null;
        OneLine(box, known ? mood : T("Too early to say"), 38f, ink, x, 446f, wide, 50f, bold: true, least: 15f);
        if (!known || sight.Viewers is not { } now) return;
        var scale = wide / Math.Max(now, sight.Expected);
        Row(T("Now"), now, Bar, 526f);
        Row(T("When you signed"), sight.Expected, Soft, 572f);
        var limit = sight.Expected / 2;
        Fill(box, SquadFacts.Orange, x + (float)(limit * scale), 520f, 3f, 72f);
        if (!sight.Leaves && !sight.GoesOn && sight.Asks != SponsorQuestion.Renewal)
            OneLine(box, T($"Below {Many(limit)} it won't renew"), 16f, SquadFacts.Orange, x, 592f, wide, 32f, TextAlignmentOptions.Midline, least: 15f);

        void Row(string label, double amount, Color color, float y)
        {
            OneLine(box, label, 17f, Pale, x, y - 28f, wide * 0.53f, 26f, least: 15f);
            OneLine(box, Many(amount), 19f, White, x + wide * 0.54f, y - 28f, wide * 0.46f, 26f, TextAlignmentOptions.MidlineRight, bold: true, least: 15f);
            Fill(box, color, x, y, (float)(amount * scale), 12f);
        }
    }
}
