using System;
using QualityLib;
using UnityEngine;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

internal sealed partial class ContractPage
{
    private static void DrawPromise(RectTransform into, PlusContracts.Terms terms, int wage, int months, ref float y)
    {
        var promise = terms.Promise;
        var share = PlusPlaces.ShareOf(promise.Place);
        if (share == 0) return;
        Lines(into, PlusClauses.Has(terms)
            ? T($"You promise {share}% of the main team's official maps over 8 weeks while available. After a warning you have 4 weeks. Then morale drops and the clause falls by a quarter.")
            : T($"You promise {share}% of the main team's official maps, counted over 8 weeks while they are available. If you fall short, you get a warning and 4 weeks. After that their morale drops and they ask to leave."),
            15f, Ink, Pad, y, SideRoom, 62f);
        y += 66f;
        if (wage <= 0) return;
        Lines(into, T($"After a warning you can settle it once, for up to ${PlusPlaces.WayOut(terms, wage, months).Price:N0}."), 15f, Ink, Pad, y, SideRoom, 26f);
        y += 28f;
    }

    internal static string LengthOf(PlusCharacter.Request ask) => ask.Roots > 0
        ? T($"Contract length: {PersonNumbers.Long} months or more") : T($"Contract length: {ask.LastShort} months or less");

    private void ChoosePlace(ContractForm form, PlusPlace place)
    {
        _terms.Promise = new(place);
        if (Reference > 0 && !TeamFor(form).IsAcademy) PersonCharacter.Learn(_player.Id, PersonTrait.Word);
        Redraw();
    }

    private void DrawDate(RectTransform into, ContractForm form, float y)
    {
        if (Reference <= 0 || TeamFor(form).IsAcademy || _terms.Promise.Place != PlusPlace.Starter) return;
        OneLine(into, PersonPage.Missed(_player.Id), 14f, Muted, Pad, y, Room, 20f, least: Least);
    }

    private void DrawRequest(RectTransform into, ContractForm form, float top)
    {
        var months = MonthsOf(form);
        if (PlusCharacter.Price(_player, Now(form), months) is not { } quote) return;
        var (ask, terms, basis, _, _, bond) = quote;
        var y = top;
        var left = PlusNumbers.MostLess;
        void Show(string name, string value) => Fact(into, name, value, Pad, ref y, SideRoom);
        void Change(string name, double less)
        {
            less = Math.Min(left, less);
            left -= Math.Max(0d, less);
            var sum = (int)Math.Round(-less * basis);
            Show(name, sum == 0 ? T("changes nothing") : sum > 0 ? T($"+${sum:N0}") : Deal.Money(sum));
        }

        if (PlusClauses.BidFor(_player) is { } rival)
        {
            var stay = PlusCharacter.StayWage(_player, rival.Wage, months);
            Show(PlusPlaces.NameOf(rival.Place), T($"${rival.Wage:N0} a month"));
            Show(T($"{months} months"), T($"${stay:N0} a month"));
            Show(T($"{months} months of wages"), Deal.Money((long)stay * months));
            Show(T("Decision"), T($"{rival.Until:d MMMM yyyy}"));
            return;
        }

        if (form.Offer == null && PersonCharacter.LeadWageFor(_player) is { } lead)
        {
            Show(T("Lead the academy team"), T($"${lead:N0} a month"));
            Show(T("Contract length"), T($"to {LoanWatch.DateOf(GlobalValues.CurrentDate).AddMonths(PersonNumbers.LeadMonths):d MMMM yyyy} at most"));
            Show(T($"{months} months of wages"), Deal.Money((long)lead * months));
            return;
        }

        var close = bond == 0d ? null : PersonCharacter.BondRow(_player);
        // Nothing says that somebody hidden counts, so the sum is in the full wage.
        var full = close == null ? (int)Math.Round(basis * (1d + bond)) : basis;
        if (close == null) left -= Math.Max(0d, -bond);
        Show(T("The full wage"), T($"${full:N0} a month"));
        if (ask.Roots != 0)
            Change(LengthOf(ask), -quote.Length);
        if (close != null) Change(close, -bond);
        if (PersonCharacter.WontJoin(_player) && PersonCharacter.BondRow(_player) is { } nemesis) Show(nemesis, T("Says no, whatever the wage"));
        if (HasPlace(form))
        {
            var promise = terms.Promise;
            if (!Cheats.AreOffersAccepted && (ask.NeedsStart(promise) || PlusCharacter.Refuses(promise.Place, promise.Expected)))
                Show(T("A promised starting place"), T("Says no, whatever the wage"));
            else if (ask.Aim > 0 && promise.Expected == PlusPlace.Starter)
                Show(T("A promised starting place"), T("promised"));
            else Change(T("Promised place"), promise.Less);
            DrawPromise(into, terms, Deal.ReadSum(form.Wage) ?? 0, months, ref y);
        }
        if (HasClause(form))
            Change(ask.Aim < 0 ? T($"Release clause up to ${_player.TransferCost * PersonNumbers.ClauseLimit:N0}") : T("Release clause"), terms.Clause.Less);
        foreach (var term in On(form)) Change(T(term.Name), term.In(terms).Less);
        var asked = Wants(form) ?? quote.Wage;
        Show(T("Wage"), T($"${asked:N0} a month"));
        Show(T($"{months} months of wages"), Deal.Money((long)months * asked));
        var area = Fill(into, Color.clear, Pad, 0f, SideRoom, 1f).Rect;
        if (!PersonJoin.Draw(area, _player, y + 8f, SideRoom, terms.Academy, quote))
            Lines(into, T("The answer comes by email, in the next days."), 15f, Muted, Pad, y, SideRoom, 48f);
    }
}
