using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>What a poster is about: a tournament of the game or a national event of Quality Plus. One of the two is always there.</summary>
internal sealed record SeasonPoster(YearEvent? Event, CupListed? National)
{
    internal string Id => Event?.Id ?? $"national {National!.Event} {National.Year}";
    internal DateTime Start => Event?.Start ?? National!.First;
    internal DateTime End => Event?.End ?? National!.Last;
}

/// <summary>The row of posters on the Tournaments page. There is room for six, and the unfolded one takes two places.</summary>
internal static class TournamentPosters
{
    internal const int Places = 6;
    internal const float High = 417f;
    private const float Each = 255f, Step = (TournamentStage.Wide - Each) / (Places - 1);

    /// <summary>Draws the row from this place in the list on. Returns how many posters it shows.</summary>
    /// <param name="marked">The one with the line below it: unfolded, or on the stage.</param>
    internal static int Draw(Transform into, TournamentFacts facts, IReadOnlyList<SeasonPoster> row, int from, string? unfolded, string? marked, Action<YearEvent> pick)
    {
        var (place, shown) = (0, 0);
        for (var i = from; i < row.Count; i++)
        {
            var wide = row[i].Id == unfolded ? 2 : 1;
            if (place + wide > Places) break;
            if (row[i].Event is { } one) DrawPoster(into, facts, one, place * Step, wide == 2, one.Id == marked, pick);
            else DrawNational(into, row[i], place * Step);
            place += wide;
            shown++;
        }
        if (place == 0) OneLine(into, T("No more tournaments this year."), 16f, SquadFacts.Grey, 0f, 20f, 800f, 24f, least: Least);
        return shown;
    }

    private static void DrawPoster(Transform into, TournamentFacts facts, YearEvent shown, float x, bool isOpen, bool isMarked, Action<YearEvent> pick)
    {
        var width = isOpen ? Each + Step : Each;
        var on = DrawBase(into, $"Poster {shown.Id}", shown.Tier switch
        {
            TournamentType.Major => "career-step-major.jpg", TournamentType.T1 => "career-step-tier1.jpg", TournamentType.T2 => "career-step-tier2.jpg", _ => "career-step-lower.jpg",
        }, x, width, shown.Name, TournamentStage.DatesAndPlace(shown), T($"{TournamentStage.TierOf(shown.Tier)}, {Deal.Money(shown.Event.PrizeFund)}"), StatusOf(facts, shown), () => pick(shown));
        TournamentStage.DrawLogo(on, shown, 35f, 20f, Each - 70f, 184f);

        // The game remembers no winners of tier 3 and 4.
        if (facts.LastChampion(shown) is { Team: { } team } champion && (shown.IsOver || champion.Year == facts.Today.Year - 1))
        {
            NativeUi.Logo(on, team).PlaceInMiddle(12f, 356f, 46f, 46f);
            var room = CupOf(shown.Tier) == null ? Each - 78f : 116f;
            OneLine(on, shown.IsOver ? T("Won by") : T("Held by"), 14f, SquadFacts.Light, 66f, 358f, room, 20f, least: Least);
            OneLine(on, TournamentStage.ShortOf(team), 15f, team.Id == facts.Main?.Id ? TournamentStage.Ours : White, 66f, 378f, room, 22f, bold: true, least: Least);
        }
        if (CupOf(shown.Tier) is { } cup) DrawTrophy(on, new Honour(cup, 0, 1, "", ""), Each - 66f, 343f, 54f, 68f);

        if (isOpen) DrawFacts(on, facts, shown, Each + 8f, width - Each - 20f);
        if (isMarked) Fill(on, SquadFacts.Orange, 0f, High - 3f, width, 3f);
    }

    /// <summary>The picture and the words that every poster has. Returns the poster, for its logo and the rest.</summary>
    private static Transform DrawBase(Transform into, string id, string art, float x, float width, string title, string dates, string kind, (string Words, Color Ink) status, Action click)
    {
        const float pad = 16f, room = Each - 2f * pad;
        var poster = Fill(into, Color.clear, x, 0f, width, High).Clickable(click); // First, so that the whole poster catches the mouse.
        var on = poster.Rect;
        on.name = id;
        DrawArt(on, art, width, High);
        // Darker as a whole, more so behind the logo and at the foot.
        Fill(on, TournamentStage.Shade(art == "career-step-tier1.jpg" ? 0.36f : 0.3f), 0f, 0f, width, High);
        SquadCards.Draw(on, SquadCards.Soft("poster foot", 1, 64, (_, down) => 2f * down - 1f), TournamentStage.Shade(0.2f), 0f, 0f, width, High);
        SquadCards.Draw(on, SquadCards.Soft("poster logo", 64, 104, (across, down) =>
        {
            var (aside, below) = ((across - 0.5f) * Each / 150f, (down * High - 112f) / 130f);
            return 1f - Mathf.Sqrt(aside * aside + below * below);
        }), TournamentStage.Shade(0.42f), 0f, 0f, Each, High);
        LightUp(poster, Fill(on, Color.white, 0f, 0f, width, High));
        var name = Label(on, title, 18f, White, bold: true);
        var high = Shrink(name, room, 50f);
        name.Place(pad, 262f - high, room, high);
        OneLine(on, dates, 15f, SquadFacts.Light, pad, 265f, room, 21f, least: Least);
        OneLine(on, kind, 15f, SquadFacts.Light, pad, 286f, room, 21f, least: Least);
        if (status.Words != "") OneLine(on, status.Words, 15f, status.Ink, pad, 315f, room, 22f, bold: true, least: Least);
        return on;
    }

    /// <summary>A national event of Quality Plus. A click opens its own page.</summary>
    private static void DrawNational(Transform into, SeasonPoster poster, float x)
    {
        var (one, today) = (poster.National!, WorldCup.Today);
        // The Nations Masters has no days before 1 November, so there is nothing to count down to.
        var status = one.IsOver(today) ? (one.Cup is { End: not (CupEnd.Playing or CupEnd.Finished) } ? T("Not played") : T("Finished"), SquadFacts.Light)
            : one.HasDates ? (CupLists.When(one, today), SquadFacts.Orange) : ("", SquadFacts.Light);
        var on = DrawBase(into, $"Poster {poster.Id}", "career-step-major.jpg", x, Each, one.Name, one.HasDates ? TournamentStage.Dates(one.First, one.Last) : T("Nov/Dec"), T("National teams"), status, one.Open);
        DrawNationalLogo(on, one, 35f, 20f, Each - 70f, 184f);
    }

    internal static void DrawNationalLogo(Transform into, CupListed national, float x, float y, float width, float height) =>
        NativeUi.Picture(into, CupLists.LogoOf(national.Event)).PlaceInMiddle(x, y, width, height);

    internal static HonourKind? CupOf(TournamentType tier) => tier switch
    {
        TournamentType.Major => HonourKind.Major, TournamentType.T1 => HonourKind.Tier1, TournamentType.T2 => HonourKind.Tier2, _ => null,
    };

    private static void DrawFacts(Transform on, TournamentFacts facts, YearEvent shown, float x, float width)
    {
        var y = 24f;
        if (facts.NextMatch(shown) is { } match)
            Add(T("Next match"), match.RivalId is { } id && DataTeams.Get(id) is { } rival ? T($"{match.Date:d MMMM}, against {rival.Name}") : T($"{match.Date:d MMMM}"), TournamentStage.Ours);
        if (TournamentFacts.Road(shown) is { Count: > 0 } road)
            Add(T("Won and lost there"), T($"{road.Count(m => m.Score > m.RivalScore)} - {road.Count(m => m.Score < m.RivalScore)}"));
        if (shown.State is TournamentState.Upcoming or TournamentState.Registration) Add(T("Registration opens"), T($"{shown.Opens:d MMMM}"));
        Add(T("Where"), shown.Event.IsLan && !string.IsNullOrEmpty(shown.Event.City)
            ? string.IsNullOrEmpty(shown.Event.Country) ? shown.Event.City : T($"{shown.Event.City}, {Translations.Country(shown.Event.Country)}") : T("Online"));
        Add(T("Teams"), TournamentFacts.LimitOf(shown.Tier) is { } limit ? T($"{shown.Event.ParticipantCountTarget}, for the first {limit}") : $"{shown.Event.ParticipantCountTarget}");
        if (TournamentStage.PrizeWords(shown) is { } prize) Add(T("Winner gets"), prize);
        if (TournamentStage.BestWords(facts.OurBest(shown)) is { } best) Add(T("Our best here"), best, TournamentStage.Ours);

        void Add(string label, string value, Color? ink = null)
        {
            OneLine(on, label, 14f, SquadFacts.Light, x, y, width, 20f, least: Least);
            OneLine(on, value, 16f, ink ?? White, x, y + 20f, width, 24f, bold: true, least: Least);
            y += 54f;
        }
    }

    /// <summary>The one line about what is going on: ours in yellow, what needs a look in orange.</summary>
    private static (string Words, Color Ink) StatusOf(TournamentFacts facts, YearEvent shown)
    {
        var isAcademy = shown.Team != null && shown.Team.Id == facts.Academy?.Id;
        switch (shown.Part)
        {
            case OurPart.Playing:
                if (facts.NextMatch(shown) is not { } match) return (isAcademy ? T("The academy is playing") : T("We are playing"), TournamentStage.Ours);
                return (match.Date.Date == facts.Today ? T("Next match today") : T($"Next match {match.Date:d MMM}"), TournamentStage.Ours);
            case OurPart.Qualifier: return (isAcademy ? T("The academy is in the qualifier") : T("We are in the qualifier"), TournamentStage.Ours);
            case OurPart.SignedUp: return (isAcademy ? T("The academy is in") : T("We are in"), TournamentStage.Ours);
            case OurPart.Out: return (T("We are out"), SquadFacts.Light);
            case OurPart.Invited: return (isAcademy ? T("The academy is invited") : T("You are invited"), SquadFacts.Orange);
        }
        if (shown.IsOver) return (T("Finished"), SquadFacts.Light);
        if (facts.ClashOf(shown) is { } other) return (T($"Clashes with {other.Name}"), SquadFacts.Orange);
        return (shown.State switch
        {
            TournamentState.Registration => T("Registration is open"), TournamentState.Qualification => T("The qualifier is on"), TournamentState.InProgress => T("On now"),
            _ => T($"Opens {shown.Opens:d MMM}"),
        }, White);
    }
}
