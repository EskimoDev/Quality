using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>The letter with a club's payment plan, the same offer on its page, and the box on the Finances page.</summary>
internal static partial class ClubPlans
{
    private const float Wide = OfferWidth, Hero = OfferBanner;

    private static void AttachPages() => GameParts.Fill(Plugin.Id, GamePart.Finances, () => Owing().Count > 0, DrawOwing);

    // The letter

    /// <summary>Draws the letter if a plan is offered with this bid. Otherwise the usual card of a bid is drawn.</summary>
    /// <param name="isCard">Whether letters about offers are drawn as cards. The words of the plan are in the letter's text too, so it only needs the buttons then.</param>
    internal static bool DrawLetter(Panel panel, EmailCard card, PendingOffer offer, bool isCard)
    {
        if (OpenFor(offer.Offer.Id) is not { } plan || offer.To is not { } club || offer.Person.TryCast<DataPlayer>() is not { } player) return false;
        card.Frame = Color.clear;
        if (!isCard)
        {
            panel.Buttons((T("Accept the plan"), () => Accept(plan.Offer)), (T("Ask for cash"), () => AskCash(plan.Offer)));
            return true;
        }
        OfferLetter(panel, card, (root, scale) =>
        {
            DrawBanner(root, plan, club, player, scale);

            Write(root, T($"We want {player.Nick}, but we can't pay it all today."), 18f, White, 42f, 330f, 1010f, 28f, bold: true);
            Write(root, T("You get a part when they move and the rest on the 25th of each month."), 18f, Hex(0xdfe2e8), 42f, 358f, 1010f, 28f);
            Write(root, T($"If you would rather have cash, we can pay {Deal.Money(plan.Cash)} now."), 18f, Hex(0xdfe2e8), 42f, 386f, 1010f, 28f);

            var onTime = IsAlwaysOnTime(plan);
            var step = onTime && plan.Last != plan.Monthly ? 240f : 300f;
            Fact(42f, step - 16f, Deal.Money(plan.First), T("when they move"), White);
            Fact(42f + step, step - 16f, Deal.Money(plan.Monthly), T($"a month, {plan.RegularPayments} times"), White);
            var next = 42f + 2 * step;
            if (plan.Last != plan.Monthly)
            {
                Fact(next, step - 16f, Deal.Money(plan.Last), T("Last payment"), White);
                next += step;
            }
            if (onTime) Fact(next, Wide - next - 42f, T("Always on time"), T("their payments so far"), Hex(0x3fd46a));

            NativeUi.Button(root, T("Accept"), () => Accept(plan.Offer), ButtonColor.Green).Place(42f, OfferButtons, 192f, 44f).Rect.name = "Accept plan";
            NativeUi.Button(root, T("Decline"), () => Decline(plan.Offer), ButtonColor.Red).Place(254f, OfferButtons, 192f, 44f).Rect.name = "Decline plan";
            NativeUi.Button(root, T("Ask for cash"), () => AskCash(plan.Offer), ButtonColor.Blue).Place(466f, OfferButtons, 192f, 44f).Rect.name = "Ask for cash";

            // The cash details and the buttons below the scroll area are separate. Hide both last.
            var view = root.GetComponentInParent<EmailView>(true);
            view.FitBodyToFooter(false);
            view._footerContainer.SetActive(false);
            view._contentBlock.gameObject.SetActive(false);

            void Fact(float x, float width, string value, string label, Color ink)
            {
                Write(root, value, 34f, ink, x, 446f, width, 40f, bold: true);
                Write(root, label, 16f, Soft, x, 488f, width, 24f);
            }
        });
        return true;
    }

    /// <summary>Changing an option redraws the card without the game setting up the letter again.</summary>
    internal static void RestoreCashBid(DataEmail email)
    {
        var view = MainWindows._instance?._inbox?.TryCast<InboxWindow>()?._emailView;
        if (view == null || view.GetEmail()?.Pointer != email.Pointer || view._footerContainer.activeSelf) return;
        view._contentBlock.gameObject.SetActive(true);
        view.SetupFooter(email);
    }

    private static void DrawBanner(RectTransform root, Plan plan, DataTeam club, DataPlayer player, float scale)
    {
        var dark = Hex(0x04151b);
        var ink = SquadCards.ColorOf(club.HexColor) ?? Hex(0x15b9bf);
        Color.RGBToHSV(ink, out var hue, out var saturation, out var value);
        ink = Color.HSVToRGB(hue, Mathf.Min(saturation, 0.9f), Mathf.Max(value, 0.76f)); // Dark club colours can't be seen here.

        var stage = Fill(root, dark, 0f, 0f, Wide, Hero).Rect;
        stage.gameObject.AddComponent<RectMask2D>();
        SquadCards.Draw(stage, SquadCards.Soft("Plan light", 128, 2, (x, _) => x * x), Color.Lerp(dark, ink, 0.6f), 0f, 0f, Wide, Hero);
        if (!string.IsNullOrEmpty(club.LogoKey))
        {
            var logo = NativeUi.Logo(stage, club).Place(40f, 18f, 92f, 92f);
            if (logo.Rect.GetComponent<Image>().sprite is { } sprite) Icon(stage, sprite, -70f, -124f, 560f, 560f).color = Hex(0x606f75, 0.1f);
            logo.Rect.SetAsLastSibling();
        }
        Tmp(SquadCards.DrawName(Fill(stage, Color.clear, 520f, 0f, 540f, Hero).Rect, player.Nick, 540f, 62f, 168f)).color = ink;
        DrawPhoto(stage, player, 790f, Hero + 105f, 417f, scale, open: false);
        SquadCards.Draw(stage, SquadCards.Soft("Plan shade", 2, 64, (_, y) => y * y), dark with { a = 0.88f }, 0f, Hero - 142f, Wide, 142f);

        Write(stage, T("BID FOR YOUR PLAYER"), 18f, Hex(0xf7a02d), 42f, 112f, 460f, 28f, bold: true, spacing: 26f);
        Write(stage, Deal.Money(plan.Total), 54f, White, 40f, 140f, 480f, 56f, bold: true);
        Write(stage, plan.Months == 12 ? T("OVER 1 YEAR") : T("OVER 2 YEARS"), 54f, White, 40f, 196f, 480f, 56f, bold: true);
        Write(stage, TeamPage.PlaceOf(club) is > 0 and var place ? T($"{club.Name}, #{place} in the world") : club.Name, 18f, White, 42f, 262f, 480f, 32f);
    }

    private static bool IsAlwaysOnTime(Plan plan)
    {
        lock (PlusContracts.Gate) return PlusContracts.ClubsPaid.TryGetValue(plan.Debtor, out var always) && always;
    }

    // The page for an offer

    internal static Plan? OpenFor(Deal deal) => deal.IsSelling && deal.Offer is { } bid ? OpenFor(bid.Offer.Id) : null;

    /// <summary>The plan beside the bid in cash, above the usual hint. Returns the height it took.</summary>
    internal static float DrawOnPage(RectTransform into, Plan plan, float width)
    {
        const float gap = 8f, tall = 56f, button = 34f;
        var tiles = new[]
        {
            (T("Payment plan"), Deal.Money(plan.Total)), (T("When they move"), Deal.Money(plan.First)),
            plan.Last == plan.Monthly ? (T($"A month, {plan.Months} times"), Deal.Money(plan.Monthly))
                : (Payments(plan.RegularPayments, plan.Monthly), Payments(1, plan.Last)),
            (T("Worth to you now"), Deal.Money(plan.Worth)),
        };
        var each = (width - gap * (tiles.Length - 1)) / tiles.Length;
        for (var i = 0; i < tiles.Length; i++)
        {
            var x = i * (each + gap);
            Fill(into, Dim, x, 0f, each, tall);
            OneLine(into, tiles[i].Item1, 14f, Muted, x + 8f, 4f, each - 16f, 22f, least: Least);
            OneLine(into, tiles[i].Item2, 18f, White, x + 8f, 26f, each - 16f, 26f, bold: true, least: Least);
        }
        var half = (width - 12f) / 2f;
        SmallButton(into, T("Accept the plan"), () => Accept(plan.Offer), ButtonColor.Green, 0f, tall + gap, button, 15f, half);
        SmallButton(into, T("Ask for cash"), () => AskCash(plan.Offer), ButtonColor.Blue, half + 12f, tall + gap, button, 15f, half);
        return tall + gap + button + gap;

        static string Payments(int count, int amount) => T($"{count} x {Deal.Money(amount)}");
    }

    // The Finances page

    /// <summary>The plans that are paid to your club, late ones first.</summary>
    private static List<Plan> Owing()
    {
        lock (PlusContracts.Gate)
            return !PlusContracts.IsActive || _damaged ? new() : Plans.Where(plan => plan.State == PaymentPlans.PlanState.Running && plan.Creditor == GlobalValues.TeamId)
                .OrderBy(plan => plan.Late.Count == 0).ThenBy(plan => plan.Next).ToList();
    }

    private static void DrawOwing(FilledPart part, Panel panel) => panel.Box(132f, box =>
    {
        const float width = 1617f, pad = 16f, row = 27f;
        NativeUi.Panel(box).Place(0f, 0f, width, 132f);
        var inside = Fill(box, Color.clear, 0f, 0f, width, 132f).Rect;
        Title(inside, T("Clubs owe you"), pad, 8f, width - 2f * pad);
        var y = 44f;
        foreach (var plan in Owing().Take(ClubPlanRules.MostClubs))
        {
            var (club, player) = (DataTeams.Get(plan.Debtor), DataPlayers.Get(plan.PlayerId));
            var name = OneLine(inside, club?.Name ?? "", 16f, LinkBlue, pad, y, 380f, row, least: Least);
            if (club != null) AsLink(name, () => GamePages.OpenTeam(club));
            OneLine(inside, player?.Nick ?? T("Former player"), 16f, White, 420f, y, 300f, row, least: Least);
            var isLate = plan.Late.Count > 0;
            var next = isLate && plan.Late[0].Days == 0 ? T($"{Deal.Money(plan.Late[0].Sum)} was due today")
                : isLate ? T(plan.Late[0].Days, "1 day late", $"{plan.Late[0].Days} days late") + ", " + Deal.Money((long)plan.Late[0].Sum + plan.Late[0].Fee)
                : plan.Next is { } day ? T($"{Deal.Money(PlanRules.Due(plan.Left, plan.Monthly, plan.Months))} on {day:d MMMM yyyy}") : "";
            OneLine(inside, next, 16f, isLate ? Bad : Ink, 740f, y, 460f, row, least: Least);
            OneLine(inside, T($"{Deal.Money(PlanRules.Owed(plan))} left"), 16f, isLate ? Bad : White, 1220f, y, width - 1220f - pad, row, TextAlignmentOptions.MidlineRight, bold: true, least: Least);
            y += row;
        }
    });
}
