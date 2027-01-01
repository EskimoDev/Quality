using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>The panel beside the table on the Scouting page: who is picked, with the photo and what matters for an offer, two players compared, or what to look for.</summary>
internal static class ScoutingSide
{
    private const float Title = 50f, PhotoHigh = 268f, Foot = 40f; // The heading is this far above the panel.

    /// <summary>Nobody is picked: what the squad needs, and what is going on with the players who have a star.</summary>
    internal static void DrawNobody(Transform into, ScoutingFacts facts, float x, float y, float width, Action<ScoutingNeed> need, Action<ScoutingPerson> pick)
    {
        const float rowHigh = 42f, between = 74f; // From the last row to the first one of the next list.
        TrainingPage.Title(into, T("What the squad needs"), x, y - Title, width);
        var needs = facts.Needs();
        // Form comes last and needs the matches, so the others can be shown before those are there.
        if (needs.Count == 0) SquadSide.Row(into, 0, new(facts.IsReadingOwn ? "..." : T("The squad is complete"), ""), x, y, width);
        for (var i = 0; i < needs.Count; i++)
        {
            var one = needs[i];
            SquadSide.AttentionRow(into, i, one.Person?.Person, one.Name, one.Text, one.Number, one.Ink, x, y, width, () => need(one)).Rect.name = $"Need {i}";
        }
        y += Math.Max(1, needs.Count) * rowHigh + between;

        TrainingPage.Title(into, T("New on the watchlist"), x, y - Title, width);
        var news = facts.News();
        if (news.Count == 0) SquadSide.Row(into, 0, new(facts.IsReadingOwn ? "..." : T("Nothing new"), ""), x, y, width);
        for (var i = 0; i < news.Count; i++)
        {
            var (person, text, number, ink) = news[i];
            SquadSide.AttentionRow(into, i, person.Person, person.Nick, text, number, ink, x, y, width, () => pick(person)).Rect.name = $"Watched {person.Id}";
        }
    }

    /// <summary>Nobody is picked on the tab Staff: who works for the club, and which job is free.</summary>
    internal static void DrawOurStaff(Transform into, float x, float y, float width, Action<ScoutingNeed> need)
    {
        TrainingPage.Title(into, T("Our staff"), x, y - Title, width);
        var staff = ScoutingFacts.OurStaff();
        for (var i = 0; i < staff.Count; i++)
        {
            var one = staff[i];
            SquadSide.AttentionRow(into, i, one.Person?.Person, one.Name, one.Text, one.Number, one.Ink, x, y, width, () => need(one), why: 300f).Rect.name = $"Need {i}";
        }
    }

    /// <summary>Two players side by side, and what it costs if the second one is ours and the first one takes the place.</summary>
    internal static void DrawTwo(Transform into, ScoutingFacts facts, ScoutingPerson left, ScoutingPerson right, float x, float y, float width)
    {
        var lines = SquadComparison.NumbersOf(facts.InPeriod(left), facts.InPeriod(right), facts.IsReading);
        lines.Insert(1, new(T("Only tier 2 and up"), Strong(left), Strong(right), SquadComparison.FullRating));
        y = SquadComparison.Draw(into, T($"Against {right.Nick}"), lines, Of(left), Of(right), x, y, width, Title);

        var high = SquadComparison.RowHigh;
        OneLine(Fill(into, Hex(0x141721), x, y, width, high).Rect, T("Cost and career"), 15f, White, 24f, 0f, width - 48f, high, bold: true, least: Least);
        y = SquadComparison.DrawLines(into, new SquadComparison.Line[]
        {
            Known(T("Price"), p => facts.Value(p, ScoutingColumn.Price)), Known(T("Wage a month"), WageOf), Known(T("Contract until"), p => facts.Value(p, ScoutingColumn.Until)),
            Known(T("Age"), p => facts.Value(p, ScoutingColumn.Age)), Known(T("Trophies"), p => facts.Trophies(p.Player!)),
        }, x, y + high, width);
        if (!ScoutingFacts.IsOurs(left) && ScoutingFacts.IsOurs(right)) SquadSide.Row(into, 0, new(T($"{left.Nick} for {right.Nick}"), Change()), x, y, width);

        SquadComparison.Side Strong(ScoutingPerson person)
        {
            var rating = facts.StrongRating(person);
            return new(rating.Text, rating.Order);
        }

        // Nobody is better here, so these have no bar.
        SquadComparison.Line Known(string label, Func<ScoutingPerson, SquadValue> read)
        {
            var (one, other) = (read(left), read(right));
            return new(label, new(one.Text, null, one.Ink), new(other.Text, null, other.Ink), 0);
        }

        SquadValue WageOf(ScoutingPerson person)
        {
            if (facts.AdviceOn(person).Wage is not { } guess) return facts.Value(person, ScoutingColumn.Wage);
            return new(T($"about {Deal.Money(guess)}"), SquadFacts.Ink, null);
        }

        SquadValue Change()
        {
            if (left.Price is not { } price || facts.AdviceOn(left).Wage is not { } wage || right.Wage is not { } now) return new("?", LinkBlue, null);
            var (fee, more) = (ScoutingFacts.Short(price), wage - now);
            var sum = Deal.Money(Math.Abs(more));
            return more == 0 ? new(T($"{fee} once, the same wage"), SquadFacts.Ink, null) : more < 0 ? new(T($"{fee} once, {sum} less a month"), SquadFacts.Green, null)
                : new(T($"{fee} once, {sum} more a month"), SquadFacts.Ink, null);
        }

        static ComparedPlayer Of(ScoutingPerson person) => new(person.Player!, person.Team ?? T("Free agent"));
    }

    /// <param name="asked">The role that is looked for.</param>
    /// <param name="isShown">Whether the page is still open when the flag is ready.</param>
    internal static void Draw(Transform into, ScoutingFacts facts, ScoutingPerson person, PlayerRoles asked, float x, float y, float width, Func<bool> isShown)
    {
        var (club, age) = (person.Team ?? T("Free agent"), T(person.Age, "1 year", $"{person.Age} years"));
        TrainingPage.Title(into, person.Nick, x, y - Title, width,
            person.Country.Length > 0 ? T($"{club}, {Translations.Country(person.Country)}, {age}") : T($"{club}, {age}"));
        var name = person.Name;
        if (person.Player is { } player)
        {
            SquadCards.DrawBust(into, player, x, y, width, PhotoHigh, width / 2f, 520f, 14f, isBanner: true, flagWide: width,
                club: person.TeamId is { } id ? DataTeams.Get(id) : null, isShown: isShown, fades: false);
            name = SquadCards.FullName(player);
        }
        else DrawPhoto(Fill(into, Hex(0x1b1e29), x, y, width, PhotoHigh).Rect, person.Person, width / 2f, PhotoHigh, PhotoHigh - 10f, 1f, open: false);
        var roles = ScoutingFacts.RoleOf(person).Split(", ");
        for (var i = 0; i < roles.Length; i++)
            OneLine(into, i == 0 ? roles[i].ToUpperInvariant() : roles[i], i == 0 ? 17f : 15f, White, x + 24f, y + 18f + i * 26f, 190f, 26f, bold: i == 0, least: Least);
        Fill(into, new Color(0.05f, 0.06f, 0.08f, 0.75f), x, y + PhotoHigh - Foot, width, Foot);
        OneLine(into, name, 19f, White, x + 24f, y + PhotoHigh - Foot, width - 48f, Foot, TextAlignmentOptions.Midline, least: Least);

        var rows = Rows(facts, person, asked);
        for (var i = 0; i < rows.Count; i++) SquadSide.Row(into, i, rows[i], x, y + PhotoHigh, width);
    }

    private static List<SquadSide.Fact> Rows(ScoutingFacts facts, ScoutingPerson person, PlayerRoles asked)
    {
        var rows = new List<SquadSide.Fact> { new(T("Skill"), "", SquadFacts.Ink, Stars: person.RatingStars) };
        if (person.PotentialStars is { } potential) rows.Add(new(T("Potential"), "", SquadFacts.Ink, Stars: potential));
        if (person.Player != null)
        {
            rows.Add(new(T($"Rating ({facts.Period})"), facts.Value(person, ScoutingColumn.Rating)));
            rows.Add(new(T("Rating, only tier 2 and up"), facts.StrongRating(person)));
        }
        var budget = Deal.Money(DataFinances.TransferBudget);
        rows.Add(new(person.Staff != null ? T($"Buyout, we have {budget}") : T($"Price, we have {budget}"), facts.Value(person, ScoutingColumn.Price)));
        rows.Add(new(T("Wage a month"), facts.Value(person, ScoutingColumn.Wage)));
        var advice = facts.AdviceOn(person);
        if (advice.Wage is { } guess) rows.Add(new(T("Our scout's wage guess"), T($"about {Deal.Money(guess)}")));
        var situation = ScoutingFacts.SituationOf(person);
        rows.Add(new(situation is "-" or "?" ? T("Contract until") : T($"Contract until, {situation}"), facts.Value(person, ScoutingColumn.Until)));
        if (advice.WouldJoin is { } joins)
            rows.Add(new(T("Our scout"), joins ? T("Would join us") : T("Would rather not join us"), joins ? SquadFacts.Green : SquadFacts.Orange, Hint: advice.Words));
        if (ScoutingFacts.IsOurs(person)) return rows;
        if (person.Player != null)
        {
            var place = facts.OursOf(ScoutingFacts.PlaceOf(person, asked)).FirstOrDefault();
            rows.Add(new(T("Place in the team"), place == null ? T("Free") : place.ContractEnd is { } end ? T($"For {place.Nick}, from {end.AddDays(1):d MMM yyyy}") : T($"For {place.Nick}")));
        }
        else if (DataStaffs.GetMyStaffByRole(person.Job) is { } ours)
        {
            rows.Add(new(T("Ours in this job"), LinkFormatter.DisplayName(ours)));
            rows.Add(new(T("Skill of ours"), "", SquadFacts.Ink, Stars: ours.Rating / 4f));
        }
        else rows.Add(new(T("Ours in this job"), T("Nobody")));
        return rows;
    }
}
