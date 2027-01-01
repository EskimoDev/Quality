using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>The panel on the right of the Squad page: who needs attention or what was agreed, the facts about the player who is picked, or two of them compared.</summary>
internal static class SquadSide
{
    private const float RowHigh = 42f, Pad = 24f, Title = 52f; // The heading is this far above the panel.
    private const int MostRows = 9;

    /// <param name="Year">The same over twelve months, in a column of its own at the edge.</param>
    /// <param name="Stars">From 0 to 5, in place of the value.</param>
    /// <param name="Hint">What the value says under the mouse.</param>
    internal sealed record Fact(string Label, string Value, Color Ink, string? Year = null, float? Stars = null, string? Hint = null)
    {
        internal Fact(string label, SquadValue value) : this(label, value.Text, value.Ink) { }
        internal Fact(string label, string value) : this(label, value, SquadFacts.Ink) { }
    }

    private static readonly Color Dark = Hex(0x1b1e29), Lighter = Hex(0x212532);

    /// <param name="picked">Nobody, one or two.</param>
    internal static void Draw(Transform into, SquadFacts facts, SquadTab tab, IReadOnlyList<SquadPerson> picked, float x, float y, float width, Action<DataPlayer> pick)
    {
        if (picked.Count == 2)
        {
            SquadComparison.Draw(into, facts, picked[0], picked[1], x, y, width, Title);
            return;
        }
        var player = picked.FirstOrDefault()?.Player;
        if (player == null && facts.IsOwn)
        {
            if (tab == SquadTab.Contracts) DrawAgreed(into, facts, x, y, width);
            else DrawAttention(into, facts, x, y, width, pick);
            return;
        }
        // Nobody at another club needs attention, so its first player is shown.
        player ??= facts.People.FirstOrDefault()?.Player;
        if (player == null)
        {
            TrainingPage.Title(into, T("Player"), x, y - Title, width);
            Row(into, 0, new(T("Nobody"), ""), x, y, width);
            return;
        }
        TrainingPage.Title(into, SquadCards.FullName(player), x, y - Title, width - 130f);
        var link = OneLine(into, T("Player page"), 15f, LinkBlue, x + width - 120f, y - Title, 120f, 36f, TextAlignmentOptions.MidlineRight, least: Least);
        link.Rect.name = "Player page";
        AsLink(link, () => GamePages.OpenPlayer(player));
        var rows = tab switch { SquadTab.Form => FormRows(facts, player), SquadTab.Contracts => ContractRows(facts, player), _ => OverviewRows(facts, player) };
        for (var i = 0; i < rows.Count; i++) Row(into, i, rows[i], x, y, width);
    }

    // Needs attention

    private static void DrawAttention(Transform into, SquadFacts facts, float x, float y, float width, Action<DataPlayer> pick)
    {
        TrainingPage.Title(into, T("Needs attention"), x, y - Title, width);
        var notices = facts.Attention();
        // Form comes last and needs the matches, so the others can be shown before those are there.
        if (notices.Count == 0) Row(into, 0, new(facts.IsReading ? "..." : T("All is well"), ""), x, y, width);
        DrawAttentionRows(into, notices, x, y, width, pick);
    }

    /// <summary>Rows like those of the table: the face, the name, why, and how long.</summary>
    private static void DrawAttentionRows(Transform into, IReadOnlyList<SquadNotice> notices, float x, float y, float width, Action<DataPlayer> pick)
    {
        for (var i = 0; i < notices.Count; i++)
        {
            var (player, text, number, ink) = notices[i];
            AttentionRow(into, i, player, player.Nick ?? "", text, number, ink, x, y, width, () => pick(player)).Rect.name = $"Attention {player.Id}";
        }
    }

    /// <param name="person">Whose face and flag it has, or null.</param>
    /// <param name="y">Where the first row is.</param>
    /// <param name="why">Where the text begins, further right for full names.</param>
    internal static NativePart AttentionRow(Transform into, int at, DataUser? person, string name, string text, string number, Color ink, float x, float y, float width, Action onClick, float why = 220f)
    {
        const float left = 104f, room = 140f;
        var row = Fill(into, at % 2 == 0 ? Dark : Lighter, x, y + at * RowHigh, width, RowHigh);
        row.Clickable(onClick);
        if (person != null) NativeUi.Face(row.Rect, person, RowHigh, why - 20f).Place(10f, 0f);
        if (!string.IsNullOrEmpty(person?.Country)) NativeUi.Flag(row.Rect, person.Country).PlaceInMiddle(62f, 12f, 28f, 18f);
        // Not Midline, or a text with a tail stands higher than the one beside it.
        OneLine(row.Rect, name, 15f, White, left, 0f, why - left - 8f, RowHigh, TextAlignmentOptions.Left, bold: true, least: Least);
        OneLine(row.Rect, text, 15f, SquadFacts.Light, why, 0f, width - why - room - Pad, RowHigh, TextAlignmentOptions.Left, least: Least);
        OneLine(row.Rect, number, 15f, ink, width - Pad - room, 0f, room, RowHigh, TextAlignmentOptions.Right, bold: true, least: Least);
        return row;
    }

    // Agreed terms

    /// <summary>What was agreed at the club. Without anything, the contracts that end next.</summary>
    private static void DrawAgreed(Transform into, SquadFacts facts, float x, float y, float width)
    {
        const int most = 8;
        var rows = AgreedPage.InShort().Take(most).Select(term => new Fact(term.Label, term.Value)).ToList();
        TrainingPage.Title(into, rows.Count > 0 ? T("Agreed terms") : T("Next contract ends"), x, y - Title, width);
        if (rows.Count == 0)
            rows = facts.People.Select(p => (p.Player, End: facts.Value(p.Player, SquadFigure.Ends))).Where(p => p.End.Order != null).OrderBy(p => p.End.Order).Take(most)
                .Select(p => new Fact(p.Player.Nick ?? "", p.End)).ToList();
        if (rows.Count == 0) rows.Add(new(T("Nobody"), ""));
        for (var i = 0; i < rows.Count; i++) Row(into, i, rows[i], x, y, width);
    }

    // One player

    private static List<Fact> OverviewRows(SquadFacts facts, DataPlayer player) => new()
    {
        new(T("Age"), AgeOf(player)), new(T("Country"), string.IsNullOrEmpty(player.Country) ? "-" : Translations.Country(player.Country)),
        new(SquadFacts.NameOf(SquadFigure.InTeam), facts.Value(player, SquadFigure.InTeam)), new(T("Trophies here, tier 2 and up"), $"{facts.TrophiesHere(player)}"),
        new(T("Maps this year"), facts.IsReading ? "..." : $"{facts.MapsThisYear(player)}"),
        // The game only shows stars, and never a number.
        facts.IsHidden(player) ? new(T("Potential"), "?", SquadFacts.Grey) : new(T("Potential"), "", SquadFacts.Ink, Stars: player.Potential * 5f),
    };

    private static List<Fact> FormRows(SquadFacts facts, DataPlayer player)
    {
        var (now, year) = (facts.InPeriod(player), facts.InTwelveMonths(player));
        // Over twelve months both would be the same.
        string? Year(string text) => facts.Months == 12 ? null : facts.IsReading ? "..." : text;
        var rows = new List<Fact> { new("", PeriodName(facts.Months), SquadFacts.Grey, facts.Months == 12 ? null : PeriodName(12)) };
        foreach (var number in new[] { StatNumber.Rating, StatNumber.KillsToDeaths, StatNumber.Damage, StatNumber.Kast, StatNumber.OpeningDuels, StatNumber.Clutches, StatNumber.MapsWon })
            rows.Add(new(number.Label, facts.IsReading ? "..." : number.Text(now), SquadFacts.Ink, Year(number.Text(year))));
        rows.Add(new(SquadFacts.NameOf(SquadFigure.Maps), facts.IsReading ? "..." : $"{now.Stats.Maps}", SquadFacts.Ink, Year($"{year.Stats.Maps}")));
        return rows;
    }

    /// <summary>The contract, and then what else was agreed. If that is too much, the last row leads to all of it.</summary>
    private static List<Fact> ContractRows(SquadFacts facts, DataPlayer player)
    {
        var rows = new List<Fact>();
        if (SquadFacts.EndOf(player) is { } end)
        {
            var left = Math.Max(0, (end - Home.Today.Date).Days);
            rows.Add(new(T("Contract ends"), T($"{end:d MMM yyyy}")));
            rows.Add(new(T("Time left"), SquadFacts.Days(left), facts.IsOwn && left < SquadFacts.FewDays ? SquadFacts.Orange : SquadFacts.Ink));
        }
        else rows.Add(new(T("Contract ends"), "-", SquadFacts.Grey));
        rows.Add(new(SquadFacts.NameOf(SquadFigure.Wage), facts.Value(player, SquadFigure.Wage)));
        rows.Add(facts.IsHidden(player) ? new(T("Market wage a month"), "?", SquadFacts.Grey)
            : new(T("Market wage a month"), Deal.Money(player.ComputeWage(facts.IsOwn ? GlobalValues.TeamId : player.TeamId, false))));
        rows.Add(new(T("Market value"), MarketValue.TextOf(player)));
        if (ContractEngine.IsOnLoan(player)) rows.Add(new(T("On loan"), T("Yes")));
        if (!facts.IsHidden(player) && DataOffers.IsInPriceList(player)) rows.Add(new(T("Listed"), DataOffers.IsPricelistLoanListing(player.Id) ? T("up for loan") : T("up for sale")));
        if (!facts.IsOwn) return rows;
        if (DataOffers.HasActiveNegotiations(player)) rows.Add(new(T("Offers"), T("in talks")));

        var agreed = AgreedPage.TermsOf(player).Where(term => rows.All(row => row.Label != term.Label)).ToList();
        var fits = rows.Count + agreed.Count <= MostRows;
        rows.AddRange(agreed.Take(fits ? agreed.Count : MostRows - 1 - rows.Count).Select(term => new Fact(term.Label, term.Value)));
        if (!fits) rows.Add(new(T("More in all agreed terms"), ""));
        return rows;
    }

    /// <summary>Such as "Last 3 months".</summary>
    internal static string PeriodName(int months) => months switch { 1 => T("Last month"), 3 => T("Last 3 months"), 6 => T("Last 6 months"), _ => T("Last 12 months") };

    private static string AgeOf(DataPlayer player) => player.BirthDate.Year > 1 ? $"{player.Age}" : "-";

    internal static void Row(Transform into, int at, Fact fact, float x, float y, float width)
    {
        const float column = 130f, stars = 80f;
        var row = Fill(into, at % 2 == 0 ? Dark : Lighter, x, y + at * RowHigh, width, RowHigh).Rect;
        var right = width - Pad;
        if (fact.Stars is { } filled) NativeUi.Stars(row, filled).Place(right - stars, (RowHigh - 20f) / 2f, stars, 20f);
        if (fact.Year is { } year)
        {
            OneLine(row, year, 15f, SquadFacts.Grey, right - column, 0f, column, RowHigh, TextAlignmentOptions.Right, least: Least);
            right -= column + 12f;
        }
        var room = fact.Value == "" && fact.Stars == null ? right - Pad : width * 0.55f - Pad;
        if (fact.Year != null) room = right - column - Pad;
        OneLine(row, fact.Label, 15f, SquadFacts.Grey, Pad, 0f, room, RowHigh, TextAlignmentOptions.Left, least: Least);
        if (fact.Value == "") return;
        var value = OneLine(row, fact.Value, 15f, fact.Ink, Pad + room, 0f, right - room - Pad, RowHigh, TextAlignmentOptions.Right, bold: true, least: Least);
        if (!string.IsNullOrEmpty(fact.Hint)) value.Tooltip(fact.Hint);
    }
}
