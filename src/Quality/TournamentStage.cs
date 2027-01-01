using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>The stage at the top of the Tournaments page: one Major or tier 1 tournament, what we have to do with it, and its last champion.</summary>
internal static class TournamentStage
{
    internal const float Wide = 1617f, High = 330f;
    private const float ChampionLeft = 1180f, Columns = 485f;
    internal static readonly Color Ours = Hex(0xe8cf12);
    private static readonly Color Pink = Hex(0xff8f8f);
    private static readonly string[] MajorArt = { "major-arena.jpg", "major-stage.jpg", "major-crystal.jpg" };

    internal static void Draw(Transform into, TournamentFacts facts, YearEvent shown)
    {
        var isMajor = shown.Tier == TournamentType.Major;
        DrawArt(Fill(into, Color.clear, 0f, 0f, Wide, High).Rect, isMajor ? MajorArt[PictureOf(GlobalValues.WorldSeed, facts.MajorsUntil(shown))] : "career-step-tier1.jpg", Wide, High);
        // So that the words can be read on every picture.
        if (isMajor)
        {
            var dark = Shade(0.42f, 0x0c0306);
            NativeUi.Fade(into, dark, solidLeft: false).Place(480f, 0f, 80f, High);
            Fill(into, dark, 560f, 0f, 560f, High);
            NativeUi.Fade(into, dark).Place(1120f, 0f, 120f, High);
        }
        else
        {
            const float middle = Wide * 0.48f;
            Fill(into, Shade(0.3f), 0f, 0f, Wide, High);
            NativeUi.Fade(into, Shade(0.49f), solidLeft: false).Place(0f, 0f, middle, High);
            Fill(into, Shade(0.49f), middle, 0f, Wide - middle, High);
        }
        DrawChampion(into, facts, shown, ChampionLeft, Wide - ChampionLeft, soft: 150f);

        var left = isMajor ? 552f : 460f;
        var room = ChampionLeft - 20f - left;
        if (isMajor)
        {
            // The trophy's shadow on the plinth in the picture.
            SquadCards.Draw(into, SquadCards.Soft("shadow", 64, 16, (across, down) => 1f - 2f * Mathf.Sqrt((across - 0.5f) * (across - 0.5f) + (down - 0.5f) * (down - 0.5f))), Shade(0.6f, 0), 190f, 258f, 220f, 26f);
            DrawTrophy(into, new Honour(HonourKind.Major, 0, 1, shown.Name, shown.LogoKey), 190f, -6f, 220f, 275f);
            DrawLogo(into, shown, 552f, 20f, 132f, 132f);
            Write(into, T("MAJOR"), 19f, Pink, 702f, 44f, 300f, 26f, bold: true, spacing: 20f);
            DrawTitle(into, shown.Name.ToUpperInvariant(), 700f, 70f, ChampionLeft - 720f, 46f);
            DrawLine(into, shown, 702f, 128f, ChampionLeft - 722f, false);
        }
        else
        {
            DrawLogo(into, shown, 20f, 30f, 270f, 270f);
            DrawTrophy(into, new Honour(HonourKind.Tier1, 0, 1, shown.Name, shown.LogoKey), 270f, High - 260f, 208f, 260f);
            DrawTitle(into, shown.Name.ToUpperInvariant(), left, 26f, room, 52f);
            DrawLine(into, shown, left, 90f, room, true);
        }
        DrawLead(into, facts, shown, left, isMajor ? 168f : 132f, room);
        DrawColumns(into, facts, shown, left, room);
    }

    /// <summary>
    /// Which of the three pictures the last of these Majors has. The first one of a career starts anywhere, and each further one moves on by one
    /// or two, so never the same comes twice in a row. Nothing is saved: the same Majors always give the same pictures.
    /// </summary>
    internal static int PictureOf(int seed, IReadOnlyList<(int Year, int Place)> majors)
    {
        var at = (int)(Mix((uint)seed, 0) % 3);
        foreach (var (year, place) in majors.Skip(1)) at = (at + 1 + (int)(Mix((uint)year, (uint)place) % 2)) % 3;
        return at;

        // Always the same number for the same two, unlike GetHashCode.
        static uint Mix(uint a, uint b)
        {
            unchecked
            {
                var mixed = a * 2654435761u + b * 40503u + 2166136261u;
                mixed = (mixed ^ mixed >> 15) * 2246822519u;
                mixed = (mixed ^ mixed >> 13) * 3266489917u;
                return mixed ^ mixed >> 16;
            }
        }
    }

    /// <summary>A dark layer that looks as it does in the design. The game mixes colours in linear light, where the same share of black does much less.</summary>
    internal static Color Shade(float share, int rgb = 0x0a0c12) => Hex(rgb, 1f - Mathf.Pow(1f - share, 2.2f));

    /// <summary>The short name of a club, as in the game's tables.</summary>
    internal static string ShortOf(DataTeam team) => string.IsNullOrEmpty(team.Nick) ? team.Name : team.Nick;

    internal static void DrawLogo(Transform into, YearEvent shown, float x, float y, float width, float height)
    {
        if (shown.LogoKey != "") NativeUi.Picture(into, Cell.TournamentLogo(shown.LogoKey)).PlaceInMiddle(x, y, width, height);
    }

    internal static string Dates(YearEvent shown) => Dates(shown.Start, shown.End);
    internal static string Dates(DateTime start, DateTime end) => start == end ? T($"{start:d MMM}")
        // Translators: days in one month, such as 7 to 18 Feb. {0} is the first day, {1} the last one, {2} the short name of the month. Add the dots your language has after a day.
        : (start.Year, start.Month) == (end.Year, end.Month) ? T($"{start.Day} to {end.Day} {end:MMM}") : T($"{start:d MMM} to {end:d MMM}");

    internal static string DatesAndPlace(YearEvent shown) =>
        shown.Event.IsLan && !string.IsNullOrEmpty(shown.Event.City) ? T($"{Dates(shown)}, {shown.Event.City}") : T($"{Dates(shown)}, online");

    internal static string TierOf(TournamentType tier) => tier switch
    {
        TournamentType.Major => T("Major"), TournamentType.T1 => T("Tier 1"), TournamentType.T2 => T("Tier 2"), TournamentType.T3 => T("Tier 3"), _ => T("Tier 4"),
    };

    internal static string? BestWords((int Place, int Year)? best) => best switch
    {
        null => null, (1, var year) => T($"Winner, {year}"), (2, var year) => T($"2nd, {year}"), (_, var year) => T($"3rd, {year}"),
    };

    internal static string? PrizeWords(YearEvent shown) => TournamentFacts.FirstPrize(shown) is not { } prize ? null
        : prize.Points > 0 ? T($"{Deal.Money(prize.Money)} and {prize.Points} points") : Deal.Money(prize.Money);

    /// <summary>One line in the game's heaviest letters, smaller if it has to be.</summary>
    internal static NativeText DrawTitle(Transform into, string text, float x, float y, float width, float size, Color? ink = null, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        var heavy = SquadCards.Heavy();
        var title = Label(into, text, size, ink ?? White, bold: heavy == null);
        var words = Tmp(title);
        if (heavy != null) words.font = heavy;
        (words.textWrappingMode, words.overflowMode, words.alignment) = (TextWrappingModes.NoWrap, TextOverflowModes.Overflow, align);
        if (WidthOf(title) is var wide && wide > width) words.fontSize = Mathf.Max(Least, Mathf.Floor(size * width / wide));
        return title.Place(x, y, width, size + 8f);
    }

    /// <summary>When, where, how good and how much.</summary>
    private static void DrawLine(Transform into, YearEvent shown, float x, float y, float width, bool withTier)
    {
        var (at, end) = (x, x + width);
        Add(Dates(shown), false);
        if (!string.IsNullOrEmpty(shown.Event.Country) && shown.Event.IsLan)
        {
            NativeUi.Flag(into, shown.Event.Country).PlaceInMiddle(at, y + 3f, 28f, 18f);
            at += 38f;
            var country = Translations.Country(shown.Event.Country);
            Add(string.IsNullOrEmpty(shown.Event.City) ? country : T($"{shown.Event.City}, {country}"), false);
        }
        else Add(T("Online"), false);
        if (withTier)
        {
            NativeUi.Stars(into, shown.Event.Rating).Place(at, y, 100f, 24f);
            at += 112f;
            Add(TierOf(shown.Tier), false);
        }
        Add(Deal.Money(shown.Event.PrizeFund), true);

        void Add(string text, bool bold)
        {
            if (end - at < 40f) return;
            at += WidthOf(OneLine(into, text, 16f, White, at, y, end - at, 24f, bold: bold, least: Least)) + 24f;
        }
    }

    /// <summary>What matters most about it now: our next match, what there is to do, or what comes.</summary>
    private static void DrawLead(Transform into, TournamentFacts facts, YearEvent shown, float x, float y, float width)
    {
        if (facts.NextMatch(shown) is { } match && shown.Team is { } team)
        {
            Kicker(match.Date.Date == facts.Today ? T("Next match, today") : T($"Next match, {match.Date:d MMMM}"));
            var at = x;
            NativeUi.Logo(into, team, open: true).PlaceInMiddle(at, y + 26f, 50f, 50f);
            at += 62f;
            at += WidthOf(OneLine(into, ShortOf(team), 25f, White, at, y + 32f, 240f, 38f, bold: true, least: 15f)) + 14f;
            if (match.RivalId is { } id && DataTeams.Get(id) is { } rival)
            {
                at += WidthOf(OneLine(into, T("against"), 16f, SquadFacts.Light, at, y + 32f, 90f, 38f, least: Least)) + 14f;
                at += WidthOf(OneLine(into, ShortOf(rival), 25f, White, at, y + 32f, Mathf.Max(60f, x + width - at - 62f), 38f, bold: true, least: 15f)) + 12f;
                NativeUi.Logo(into, rival, open: true).PlaceInMiddle(at, y + 26f, 50f, 50f);
            }
            else OneLine(into, T("The opponent isn't known yet."), 16f, SquadFacts.Light, at, y + 32f, x + width - at, 38f, least: Least);
            // The next match is always one of the present stage. The game has its name in the player's language.
            if (match.Series is { } series && shown.Event.CurrentStage is { } stage)
            {
                var name = AdvanceToStageQuest.StageLabel(stage.StageType, CreatorDataEmails.Emails);
                Sub(T($"{name}, best of {(int)series}"), 82f);
            }
            return;
        }
        switch (shown)
        {
            case { IsOver: true }:
                Lead(T("This year"), T("It is over"), T($"It ended on {shown.End:d MMMM}."));
                break;
            case { Part: OurPart.Invited }:
                Lead(T("To do now"), shown.Team?.Id == facts.Main?.Id ? T("Answer the invitation") : T("Answer the invitation for the academy"), T($"The tournament starts on {shown.Start:d MMMM}."));
                break;
            case { Part: OurPart.SignedUp }:
                Lead(T("We are in"), shown.State == TournamentState.Registration ? T("Signed up") : T("We have a place"), T($"The tournament starts on {shown.Start:d MMMM}."));
                break;
            case { Part: OurPart.Qualifier }:
                Lead(T("We are in"), T("We play the qualifier"), T($"The tournament starts on {shown.Start:d MMMM}."));
                break;
            case { Part: OurPart.Playing }:
                Lead(T("We are in"), T("We are still in it"), T("The next match isn't known yet."));
                break;
            case { Part: OurPart.Out }:
                Lead(T("On now"), T("We are out"), T($"It ends on {shown.End:d MMMM}."));
                break;
            case var _ when facts.CanRegister(shown): // No invitation waits, or it was declined.
                Lead(T("Coming up"), T("Registration is open"), Clash() ?? T($"The tournament starts on {shown.Start:d MMMM}."));
                break;
            case { State: TournamentState.InProgress }:
                Lead(T("On now"), T("Played without us"), T($"It ends on {shown.End:d MMMM}."));
                break;
            case { State: TournamentState.Registration or TournamentState.Qualification }:
                Lead(T("Coming up"), T($"Starts on {shown.Start:d MMMM}"), Clash() ?? Teams());
                break;
            case var _ when facts.SquadDay(shown) is { } day:
                Lead(T("To do first"), T($"Fix the squad by {day:d MMMM}"), day == facts.Today ? T("Today is the last day, then it is locked.")
                    : T((day - facts.Today).Days, "1 day left, then it is locked.", $"{(day - facts.Today).Days} days left, then it is locked."));
                break;
            default:
                Lead(T("Coming up"), T($"Registration opens on {shown.Opens:d MMMM}"), Clash() ?? Teams());
                break;
        }

        void Kicker(string text) => OneLine(into, text, 16f, SquadFacts.Orange, x, y, width, 22f, least: Least);
        void Sub(string text, float down) => OneLine(into, text, 16f, SquadFacts.Light, x, y + down, width, 24f, least: Least);
        void Lead(string kicker, string text, string sub)
        {
            Kicker(kicker);
            OneLine(into, text, 27f, White, x, y + 24f, width, 36f, bold: true, least: 16f);
            Sub(sub, 60f);
        }
        string? Clash() => facts.ClashOf(shown) is { } other ? T($"It clashes with {other.Name}.") : null;
        string Teams() => TeamsWords(shown);
    }

    internal static string TeamsWords(YearEvent shown) => TournamentFacts.LimitOf(shown.Tier) is { } limit
        ? T($"{shown.Event.ParticipantCountTarget} teams, for the first {limit} of the world ranking.") : T($"{shown.Event.ParticipantCountTarget} teams, open to everyone.");

    private static void DrawColumns(Transform into, TournamentFacts facts, YearEvent shown, float x, float width)
    {
        const float top = 270f, each = 220f;
        var at = x;
        var road = TournamentFacts.Road(shown);
        if (road.Count > 0)
        {
            Caption(road.Count == 1 ? T("Road so far") : T("Last two matches"));
            var side = at;
            foreach (var match in road.Skip(Math.Max(0, road.Count - 2)))
            {
                if (DataTeams.Get(match.RivalId) is { } rival) NativeUi.Logo(into, rival, open: true).PlaceInMiddle(side, top + 22f, 28f, 28f);
                OneLine(into, T($"{match.Score} - {match.RivalScore}"), 16f, match.Score > match.RivalScore ? SquadFacts.Green : White, side + 36f, top + 24f, 56f, 24f, bold: true, least: Least);
                side += 98f;
            }
            at += each;
        }
        else if (shown.State == TournamentState.Upcoming) Column(T("Register"), T($"{shown.Opens:d MMMM}"), White, 140f);
        if (BestWords(facts.OurBest(shown)) is { } best) Column(T("Our best here"), best, Ours, 160f);
        if (PrizeWords(shown) is { } prize) Column(T("Winner gets"), prize, White, x + width - at);

        void Caption(string text) => OneLine(into, text, 15f, SquadFacts.Light, at, top, each - 12f, 22f, least: Least);
        void Column(string label, string value, Color ink, float wide)
        {
            OneLine(into, label, 15f, SquadFacts.Light, at, top, wide - 12f, 22f, least: Least);
            OneLine(into, value, 16f, ink, at, top + 24f, wide - 12f, 24f, bold: true, least: Least);
            at += wide;
        }
    }

    /// <summary>The last champion with the MVP on the flag, as high as the stage.</summary>
    /// <param name="soft">How wide it runs out to the left, so that it has no edge on the stage.</param>
    internal static void DrawChampion(Transform into, TournamentFacts facts, YearEvent shown, float x, float wide, float soft = 0f)
    {
        var (words, room) = (x + 114f, wide - 126f);
        if (facts.LastChampion(shown) is not { Team: { } team } champion)
        {
            Darken(new Color(0f, 0f, 0f, 0.35f), 0f, High, soft);
            OneLine(into, T("No champion yet"), 18f, SquadFacts.Light, x, 0f, wide, High, TextAlignmentOptions.Midline, least: Least);
            return;
        }
        if (champion.Mvp is { } mvp && HasPhoto(into, mvp))
            SquadCards.DrawBust(into, mvp, x, 0f, wide, High, wide / 2f, 420f, 14f, isBanner: true, flagWide: wide, club: team, isShown: () => TournamentsPage.IsShown, fades: false, soft: soft);
        else
        {
            Darken(new Color(0f, 0f, 0f, 0.35f), 0f, High, soft);
            NativeUi.Logo(into, team, open: true).PlaceInMiddle(x + (wide - 200f) / 2f, 18f, 200f, 200f);
        }
        // Dark enough for the words, without an edge at its top.
        SquadCards.Draw(into, SquadCards.Soft(soft > 0f ? "champion on the stage" : "champion", 64, 65, (across, down) => Mathf.Clamp01(down * 130f / 60f) * (soft > 0f ? Mathf.Clamp01(across * wide / 90f) : 1f)),
            Shade(0.8f, 0x0d0f15), x, High - 130f, wide, 130f);
        NativeUi.Logo(into, team, open: true).PlaceInMiddle(x + 36f, 252f, 64f, 64f);
        OneLine(into, shown.IsOver ? T($"Champion, {champion.Year}") : T($"Last champion, {champion.Year}"), 15f, SquadFacts.Light, words, 244f, room, 22f, least: Least);
        OneLine(into, team.Name, 19f, team.Id == facts.Main?.Id ? Ours : White, words, 266f, room, 28f, bold: true, least: Least).Clickable(() => GamePages.OpenTeam(team));
        if (champion.Mvp is { } best) OneLine(into, T($"MVP {best.Nick}"), 16f, White, words, 294f, room, 24f, least: Least).Clickable(() => GamePages.OpenPlayer(best));

        void Darken(Color color, float y, float high, float edge)
        {
            if (edge > 0f) NativeUi.Fade(into, color, solidLeft: false).Place(x, y, edge, high);
            Fill(into, color, x + edge, y, wide - edge, high);
        }
    }

    /// <summary>Whether the game has a picture of its own for a player, and not only the silhouette.</summary>
    private static bool HasPhoto(Transform into, DataPlayer player)
    {
        var photo = PhotoOf(into, player, open: false);
        var has = photo.Rect.GetComponent<UnityEngine.UI.Image>().sprite != null && !photo.Rect.GetComponent<ImageLoader>().loadedDefault;
        photo.Remove();
        return has;
    }
}
