using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.CupPage;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>One World Cup: its groups, bracket and champions, or what is coming before the draw. A click on a match opens it.</summary>
internal static class CupOverview
{
    internal static void Draw(Transform into, CupBook book, CupEvent ev, int year, CupEdition? cup, List<int> years)
    {
        Head(into, EventName(ev), Dates(ev, year, cup), years.Count > 1 ? PageWide - 150f : PageWide);
        YearList(into, ev, year, years);
        if (cup is { Field.Count: > 0 }) DrawCup(into, cup);
        else DrawComing(into, book, ev, cup == null ? null : ReasonOf(cup));
    }

    // One that found no free days has no dates either.
    internal static string Dates(CupEvent ev, int year, CupEdition? cup) =>
        ev is CupEvent.JanuaryCup or CupEvent.MayCup
            ? cup != null && (cup.Field.Count > 0 || cup.Open)
                ? T($"{DatesOf(cup)}     /     Four countries     /     {(cup.OneDay ? T("One map, then a final of three") : T("Best of three"))}")
                : T($"{DatesOf(CupBook.SmallFirst(ev, year))}     /     Four countries     /     Best of three")
        : ev == CupEvent.WorldCup ? T($"{DatesOf(WorldDays(year, cup))}     /     Every two years     /     No prize money")
        : cup != null && (cup.Field.Count > 0 || cup.Open) ? T($"{cup.First:d MMMM} to {cup.Last:d MMMM yyyy}     /     Every year     /     No prize money")
        : T($"Late November or early December {year}     /     Every year     /     No prize money");

    /// <summary>Why an event didn't take place.</summary>
    internal static string? ReasonOf(CupEdition cup) => cup.IsSmall ? cup.End switch
    {
        CupEnd.TooFew => T($"The {cup.Year} {EventName(cup.Event)} is cancelled. Fewer than four countries could field five players."),
        CupEnd.Clash => T($"There was no {cup.Year} {EventName(cup.Event)}, because the club tournaments needed both of its days."),
        CupEnd.NoSchedule => T($"There was no {cup.Year} {EventName(cup.Event)}, because the club tournaments had no dates yet."),
        CupEnd.Lapsed => T($"There was no {cup.Year} {EventName(cup.Event)}. It was off when the squads locked, or it couldn't be finished."),
        _ => null
    } : cup.IsMasters ? cup.End switch
    {
        CupEnd.TooFew => T($"The {cup.Year} Nations Masters is cancelled. Fewer than eight countries could field five players."),
        CupEnd.Clash => T($"There was no {cup.Year} Nations Masters, because the club tournaments left no three free days in late November or early December."),
        CupEnd.NoSchedule => T($"There was no {cup.Year} Nations Masters, because the club tournaments had no dates yet."),
        CupEnd.Lapsed => T($"There was no {cup.Year} Nations Masters. It was off when the squads locked, or it couldn't be finished."),
        _ => null
    } : cup.End switch
    {
        CupEnd.TooFew => T($"The {cup.Year} CSWC is cancelled. Fewer than 16 countries could field five players."),
        CupEnd.Clash => T($"There was no {cup.Year} CSWC, because a club tournament needed the same days."),
        CupEnd.NoSchedule => T($"There was no {cup.Year} CSWC, because the club tournaments had no dates yet."),
        CupEnd.Lapsed => T($"There was no {cup.Year} CSWC. It was off on 2 January, or it couldn't be finished."),
        _ => null
    };

    // Before the draw

    private static void DrawComing(Transform into, CupBook book, CupEvent ev, string? reason)
    {
        var (cup, year, masters, small) = (Now(ev), YearOf(ev), ev == CupEvent.Masters, ev is CupEvent.JanuaryCup or CupEvent.MayCup);
        const float row = 78f, half = 500f;
        var top = 76f;
        if (reason != null)
        {
            Lines(into, reason, 19f, Mid, 0f, top, PageWide, 40f).Rect.name = "Cup reason";
            top += 48f;
        }
        var teams = book.Seeds(Countries(cup?.Keep ?? "", ev), ev, RankedOn(ev));
        var field = PanelAt(into, 0f, top, 1000f, 48f + 8f * row, small ? T($"In the {EventName(ev)} as of today") : masters ? T("In the Nations Masters as of today") : T("In the CSWC as of today"));
        for (var i = 0; i < teams.Count; i++)
        {
            var team = teams[i];
            var line = RowAt(Fill(field, Color.clear, i / 8 * half, 0f, half, 1f).Rect, i % 8, 44f + i % 8 * row, half, row, () => ShowSquad(team.Country));
            line.name = "Cup entrant";
            OneLine(line, $"{i + 1}", 17f, Soft, 18f, 0f, 34f, row);
            CountryAt(line, team, 56f, 0f, half - 76f, row, team.Country == cup?.Coach, 21f);
        }
        if (teams.Count == 0) Lines(field, T("No country can field five players."), 19f, Soft, 24f, 50f, 900f, 50f);
        var world = CupBook.IsWorldCupYear(year);
        var barred = !small ? "" : ev == CupEvent.MayCup ? world ? T("The first 16 of the ranking and countries in this year's CSWC or January Cup can't enter.")
                : T("The first 16 of the ranking and countries in this year's January Cup can't enter.")
            : world ? T("The first 16 of the ranking and countries in this year's CSWC can't enter.") : T("The first 16 of the ranking can't enter.");
        var note = small ? (teams.Count < 4 ? T($"Only {teams.Count} countries can enter now. The {EventName(ev)} needs four.")
                : T("Transfers, ratings and injuries can still change this. The squads lock on the first match day.")) + (barred == "" ? "" : " " + barred)
            : masters ? teams.Count < 8 ? T($"Only {teams.Count} countries can field five players now. The Nations Masters needs eight.")
                : T("Transfers, ratings and injuries can still change this. The squads lock the day before the first match.")
            : teams.Count < 16 ? T($"Only {teams.Count} countries can field five players now. The CSWC needs 16.")
            : T("Transfers, ratings and injuries can still change this. The squads lock on 2 January.");
        Lines(into, note, 18f, Soft, 0f, top + 56f + 8f * row, 1000f, 44f);

        var dates = PanelAt(into, 1024f, top, 516f, 48f + 8f * row, T("What happens when"));
        string When(int day, string unknown) => cup == null ? unknown : T($"{cup.DateOf(day):d MMMM}");
        var (semis, final) = (cup?.DateOf(7) ?? RankedOn(ev), cup?.DateOf(8) ?? RankedOn(ev).AddDays(1));
        var steps = small ? new List<(string When, string What)>
        {
            (ev == CupEvent.MayCup ? T("1 May") : world ? T("In January") : T("2 January"), ev == CupEvent.JanuaryCup && world ? T("Job offers go out after the CSWC qualifier") : T("Job offers go out")),
            (T($"{semis:d MMMM}"), T("Squads lock")),
            (T($"{semis:d MMMM}"), cup is { OneDay: true } ? T("Semi-finals, one map a match") : T("Semi-finals, best of three")),
            (T($"{final:d MMMM}"), T("Final, best of three")),
            (T($"{final.AddDays(1):d MMMM}"), T("Players are back at their clubs")),
        } : masters ? new List<(string When, string What)>
        {
            (T("1 November"), T("The dates are set and job offers go out")),
            (When(5, T("Day before")), T("Squads lock")),
            (When(6, T("First day")), T("Quarter-finals, best of three")),
            (When(7, T("Second day")), T("Semi-finals, best of three")),
            (When(8, T("Third day")), T("Final, best of three")),
        } : new List<(string When, string What)>
        {
            (T($"{new DateTime(year, 1, 2):d MMMM}"), T("Squads lock and the groups are drawn")),
            (T("2–4 January"), T("Group stage, one map a match")),
            (T($"{new DateTime(year, 1, 5):d MMMM}"), T("Day off")),
            (T($"{new DateTime(year, 1, 6):d MMMM}"), T("Quarter-finals, best of three")),
            (T($"{new DateTime(year, 1, 7):d MMMM}"), T("Semi-finals, best of three")),
            (T($"{new DateTime(year, 1, 8):d MMMM}"), T("Final, best of three")),
        };
        for (var i = 0; i < steps.Count; i++)
        {
            var line = RowAt(dates, i, 44f + i * row, 516f, row);
            OneLine(line, steps[i].When, 19f, White, 20f, 0f, 140f, row, bold: true, least: Least);
            Lines(line, steps[i].What, 18f, Soft, 168f, 0f, 330f, row);
        }
    }

    // From the draw on

    private const float Groups = 72f, Below = 342f, TieHigh = 88f;

    // Without groups the bracket has the whole page.
    private static float Knockout(CupEdition cup) => cup.HasGroups ? Groups + Below : Groups;
    // A small bracket has no heading, only the names of its two rounds.
    private static float Ties(CupEdition cup) => cup.IsSmall ? 120f : Knockout(cup) + 76f;
    private static float BracketHigh(CupEdition cup) => cup.IsSmall ? 240f : cup.IsMasters ? 416f + Below : 416f;
    /// <summary>Where a round is, in columns. The semi-finals are the first round of a small cup.</summary>
    private static int ColumnOf(CupEdition cup, int day) => day - (cup.IsSmall ? 7 : 6);

    private static void DrawSmall(Transform into, CupEdition cup)
    {
        if (ReasonOf(cup) is { } reason) OneLine(into, reason, 19f, Mid, 0f, 52f, PageWide, 34f, least: Least);
        else if (cup.Coach != "") OneLine(into, T($"You coach {NameOf(cup.Coach)}"), 19f, Good, 1080f, 84f, 460f, 34f, TextAlignmentOptions.MidlineRight, least: Least);
        DrawRound(into, cup, 7, null);
        DrawRound(into, cup, 8, cup.Results.Exists(m => m.Day == 7) ? null : new[] { (T("Semi-final winner"), T("Semi-final winner")) });
        if (cup.End == CupEnd.Finished) DrawChampions(into, cup);
        DrawBack(into, cup);
    }

    /// <summary>The players of the club who are at a small cup, and when they are back. Of a past one, those who were at the club then.</summary>
    private static void DrawBack(Transform into, CupEdition cup)
    {
        const float row = 68f, top = 454f;
        var (today, back) = (WorldCup.Today, cup.Last.AddDays(1));
        var active = cup.IsAway(today);
        var mine = cup.Field.SelectMany(t => t.Squad.Select(p => (Player: p, Team: t)))
            .Where(p => active ? DataPlayers.Get(p.Player.Id) is { } player && DataTeam.IsOwnedByUser(player.TeamId) && CupLeave.IsAway(player, today)
                : p.Player.Club == GlobalValues.TeamId).OrderByDescending(p => p.Player.Rating).ToList();
        if (mine.Count == 0) return;
        NativeUi.Heading(into, !active ? T("Your players at this cup") : today == cup.Last ? T("Back at your club tomorrow") : T("Away from your club")).Place(0f, 405f);
        // Of a past one only the dates are known, and one that was cancelled ended the leave early.
        if (active || cup.End == CupEnd.Finished)
            OneLine(into, active ? T($"They train and practise with you again from {back:d MMMM}.") : T($"They were due back at their clubs on {back:d MMMM}."),
                18f, Soft, 500f, 400f, PageWide - 500f, 48f, TextAlignmentOptions.MidlineRight, least: Least).Rect.name = "Cup due back";
        var panel = PanelAt(into, 0f, top, PageWide, PageHigh - top);
        ColumnAt(panel, T("Player"), 18f, 300f, 48f);
        ColumnAt(panel, T("Country"), 380f, 300f, 48f);
        ColumnAt(panel, T("Result"), 784f, 200f, 48f);
        ColumnAt(panel, T("National duty"), 1050f, 270f, 48f);
        var list = CupRoad.ListIn(panel, PageWide, 50f, PageHigh - top - 56f, mine.Count * row);
        for (var i = 0; i < mine.Count; i++)
        {
            var (player, team) = mine[i];
            var line = RowAt(list, i, i * row, PageWide - 20f, row, () => ShowSquad(team.Country));
            line.name = "Cup back";
            if (DataPlayers.Get(player.Id) is { } known) NativeUi.Face(line, known, row - 8f).Place(16f, 4f);
            OneLine(line, NickOf(player.Id), 20f, White, 22f + row, 0f, 280f, row, bold: true, least: Least);
            CountryAt(line, team, 380f, 0f, 380f, row, team.Country == cup.Coach);
            var lost = cup.Results.Find(m => m.Has(team.Country) && m.Winner != team.Country);
            OneLine(line, cup.Champion == team.Country ? T("Winners") : lost == null ? cup.End == CupEnd.Playing ? T("Still in") : "-" : lost.Day == 8 ? T("Runners-up") : T("Semi-finals"), 19f, White, 784f, 0f, 240f, row, least: Least);
            OneLine(line, DatesOf(cup), 19f, Soft, 1050f, 0f, 270f, row, least: Least);
            if (active) NativeUi.Badge(line, T($"Back {back:d MMMM}"), ButtonColor.Green).Place(1340f, 20f, 160f);
        }
    }

    private static void DrawCup(Transform into, CupEdition cup)
    {
        if (cup.IsSmall)
        {
            DrawSmall(into, cup);
            return;
        }
        for (var group = 0; group < 4 && cup.HasGroups; group++) DrawGroup(PanelAt(into, 390f * group, Groups, 370f, 336f, GroupName(group)), cup, group);

        var knockout = Knockout(cup);
        NativeUi.Heading(into, T("Knockout stage")).Place(0f, knockout);
        var reason = ReasonOf(cup); // It can also end early after the draw.
        if (reason != null || cup.Coach != "") OneLine(into, reason ?? T($"You coach {NameOf(cup.Coach)}"), 19f, reason != null ? Mid : Good, 830f, knockout - 2f, 710f, 42f, TextAlignmentOptions.MidlineRight, least: Least);

        var groupsOver = cup.IsMasters || cup.Results.Count(m => m.Day <= 4) == 24;
        DrawRound(into, cup, 6, groupsOver ? null : new[] { (0, 3), (2, 1), (1, 2), (3, 0) }
            .Select(p => (T($"1st in {GroupName(p.Item1)}"), T($"2nd in {GroupName(p.Item2)}"))).ToArray());
        foreach (var day in new[] { 7, 8 })
        {
            var known = cup.Results.Exists(m => m.Day == day - 1);
            var open = day == 7 ? T("Quarter-final winner") : T("Semi-final winner");
            DrawRound(into, cup, day, known ? null : Enumerable.Repeat((open, open), day == 7 ? 2 : 1).ToArray());
        }
        if (cup.End == CupEnd.Finished) DrawChampions(into, cup);
    }

    internal static string GroupName(int group)
    {
        var letter = "ABCDEFGH".Substring(group, 1);
        return T($"Group {letter}");
    }

    internal static string StageOf(CupEdition cup, CupSeries match) => match.Day switch
    {
        -2 => T("Qualifier, first round"), -1 => T("Qualifier, second round"),
        5 => T("Round of 16"), 6 => T("Quarter-final"), 7 => T("Semi-final"), 8 => T("Final"),
        _ => GroupName(Math.Max(0, cup.Field.Find(t => t.Country == match.One)?.Group ?? 0))
    };

    private static void DrawGroup(RectTransform panel, CupEdition cup, int group)
    {
        const float row = 43f, small = 36f, first = 42f + 4f * row;
        OneLine(panel, T("W"), 16f, Soft, 274f, 0f, 34f, 40f, TextAlignmentOptions.Midline, least: Least);
        OneLine(panel, T("L"), 16f, Soft, 318f, 0f, 34f, 40f, TextAlignmentOptions.Midline, least: Least);
        var table = cup.Table(group);
        for (var i = 0; i < table.Count; i++)
        {
            var team = table[i];
            var played = cup.Results.Where(m => m.Day <= 4 && m.Has(team.Country)).ToList();
            var won = played.Count(m => m.Winner == team.Country);
            var line = RowAt(panel, i, 42f + i * row, 370f, row, () => ShowSquad(team.Country));
            line.name = "Cup place";
            OneLine(line, $"{i + 1}", 17f, Soft, 16f, 0f, 24f, row);
            CountryAt(line, team, 42f, 0f, 224f, row, team.Country == cup.Coach);
            OneLine(line, $"{won}", 19f, White, 274f, 0f, 34f, row, TextAlignmentOptions.Midline);
            OneLine(line, $"{played.Count - won}", 19f, White, 318f, 0f, 34f, row, TextAlignmentOptions.Midline);
        }
        Fill(panel, Line, 15f, first + 2f, 340f, 1f);

        // A line for each day, with its two matches.
        for (var day = 2; day <= 4; day++)
        {
            var at = 0;
            foreach (var (one, two) in cup.Games(day).Where(g => g.One.Group == group))
            {
                var (x, y) = (10f + at++ * 176f, first + 6f + (day - 2) * small);
                var match = cup.Results.Find(m => m.Day == day && m.Has(one.Country) && m.Has(two.Country));
                var game = Fill(panel, Color.clear, x, y, 174f, small);
                game.Rect.name = match == null ? "Cup fixture" : "Cup game";
                Catching(game);
                var date = T($"{cup.DateOf(day):d MMM}");
                FlagAt(game.Rect, one, 10f, 0f, small, 17f);
                FlagAt(game.Rect, two, 134f, 0f, small, 17f);
                OneLine(game.Rect, match == null ? date : ScoreOf(match), match == null ? 15f : 17f, match == null ? Soft : White,
                    42f, 0f, 90f, small, TextAlignmentOptions.Midline, bold: match != null, least: Least);
                if (match != null)
                {
                    LightUp(game.Clickable(() => CupMatch.Open(cup, match)), Fill(game.Rect, Color.white, 0f, 0f, 174f, small));
                    game.Tooltip(T($"{date}: {NameOf(one.Country)} against {NameOf(two.Country)}. Click for the figures."));
                }
                else game.Tooltip(T($"{date}: {NameOf(one.Country)} against {NameOf(two.Country)}"));
            }
        }
    }

    /// <summary>Rounds in a match of one map, and maps in a longer one. A technical loss is 0-1, as the game has it.</summary>
    internal static (int One, int Two) Score(CupSeries match) => match.TechnicalLoss ? (match.Winner == match.One ? 1 : 0, match.Winner == match.Two ? 1 : 0)
        : match.Maps.Count == 1 ? (match.Maps[0].A, match.Maps[0].B)
        : (match.Maps.Count(m => m.A > m.B), match.Maps.Count(m => m.B > m.A));

    internal static string ScoreOf(CupSeries match) => match.IsWalkover ? T("No match") : $"{Score(match).One} – {Score(match).Two}";
    /// <param name="first">The country whose score comes first.</param>
    internal static string ScoreOf(CupSeries match, string first) => match.IsWalkover || match.One == first ? ScoreOf(match) : $"{Score(match).Two} – {Score(match).One}";

    /// <param name="open">What is known of each match while its teams aren't.</param>
    private static void DrawRound(Transform into, CupEdition cup, int day, (string One, string Two)[]? open)
    {
        var column = ColumnOf(cup, day);
        var x = column * 540f;
        var name = day switch { 6 => T("Quarter-finals"), 7 => T("Semi-finals"), _ => T("Final") };
        OneLine(into, T($"{name}     /     {cup.DateOf(day):d MMMM}"), 18f, Soft, x, Ties(cup) - 36f, 460f, 34f, least: Least);
        var games = open == null ? cup.Games(day).ToList() : new();
        var count = open?.Length ?? games.Count;
        var step = BracketHigh(cup) / count;
        for (var i = 0; i < count; i++)
        {
            var y = Ties(cup) + step * i + (step - TieHigh) / 2f;
            if (column > 0)
            {
                // Joins the middles of the two matches that lead to this one.
                var middle = y + TieHigh / 2f;
                Fill(into, Line, x - 80f, middle - step / 4f, 40f, 2f);
                Fill(into, Line, x - 80f, middle + step / 4f, 40f, 2f);
                Fill(into, Line, x - 41f, middle - step / 4f, 2f, step / 2f + 2f);
                Fill(into, Line, x - 40f, middle, 40f, 2f);
            }
            var panel = PanelAt(into, x, y, 460f, TieHigh);
            var tie = Fill(panel, Color.clear, 0f, 0f, 460f, TieHigh);
            if (open != null)
            {
                OneLine(tie.Rect, open[i].One, 18f, Soft, 18f, 4f, 360f, 40f, least: Least);
                OneLine(tie.Rect, open[i].Two, 18f, Soft, 18f, 44f, 360f, 40f, least: Least);
                continue;
            }
            var (one, two) = games[i];
            var match = cup.Results.Find(m => m.Day == day && m.Has(one.Country) && m.Has(two.Country));
            tie.Rect.name = match == null ? "Cup fixture" : "Cup tie";
            Catching(tie);
            Side(one, 4f, true);
            Side(two, 44f, false);
            if (match == null) continue;
            LightUp(tie.Clickable(() => CupMatch.Open(cup, match)), Fill(tie.Rect, Color.white, 4f, 4f, 452f, TieHigh - 8f));

            void Side(CupTeam team, float top, bool first)
            {
                CountryAt(tie.Rect, team, 18f, top, 360f, 40f, team.Country == cup.Coach);
                if (match == null) return;
                var won = match.Winner == team.Country;
                var score = Score(match);
                var text = !match.IsWalkover ? $"{(first ? score.One : score.Two)}" : won ? T("Through") : "-";
                OneLine(tie.Rect, text, 21f, won ? White : Soft, 384f, top, 66f, 40f, TextAlignmentOptions.Midline, bold: won, least: Least);
            }
        }
    }

    /// <summary>Below the final.</summary>
    private static void DrawChampions(Transform into, CupEdition cup)
    {
        if (cup.Field.Find(t => t.Country == cup.Champion) is not { } team) return;
        // Beside the final of a small cup, which leaves that column empty.
        var y = Ties(cup) + (cup.IsSmall ? (BracketHigh(cup) - 146f) / 2f : (BracketHigh(cup) + TieHigh) / 2f + 16f);
        var panel = PanelAt(into, 1080f, y, 460f, 146f, cup.IsSmall ? T("Winners") : cup.IsMasters ? T("Nations Masters champions") : T("World champions"));
        panel.name = "Cup champions";
        CountryAt(panel, team, 18f, 42f, 424f, 60f, team.Country == cup.Coach, 27f);
        if (cup.Mvp != "") OneLine(panel, T($"MVP: {NickOf(cup.Mvp)}"), 18f, Soft, 18f, 102f, 424f, 34f, least: Least);
    }
}
