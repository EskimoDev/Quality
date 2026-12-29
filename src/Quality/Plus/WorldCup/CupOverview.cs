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
    /// <param name="chosen">The year the player picked, or null for the latest one.</param>
    internal static void Draw(Transform into, CupBook book, CupEvent ev, int? chosen)
    {
        var now = Now(ev);
        var next = YearOf(ev);
        var past = book.History.Where(h => h.Event == ev).ToList();
        var years = past.Select(h => h.Year).Append(next).Distinct().OrderByDescending(y => y).ToList();
        var year = chosen is { } picked && years.Contains(picked) ? picked : now?.Year ?? (past.Count > 0 ? past[^1].Year : next);
        var cup = now?.Year == year ? now : past.Find(h => h.Year == year);

        Head(into, EventName(ev), Dates(ev, year, cup), years.Count > 1 ? PageWide - 150f : PageWide);
        if (years.Count > 1)
            SmallList(into, years.Select(y => $"{y}").ToList(), years.IndexOf(year), at => ShowYear(ev, years[at]), PageWide - 130f, 14f, 130f, 36f).Rect.name = "Cup year";
        if (cup is { Field.Count: > 0 }) DrawCup(into, cup);
        else DrawComing(into, book, ev, cup == null ? null : ReasonOf(cup));
    }

    // One that found no free days has no dates either.
    internal static string Dates(CupEvent ev, int year, CupEdition? cup) =>
        ev == CupEvent.WorldCup ? T($"2–8 January {year}     /     Every two years     /     No prize money")
        : cup != null && (cup.Field.Count > 0 || cup.Open) ? T($"{cup.First:d MMMM} to {cup.Last:d MMMM yyyy}     /     Every year     /     No prize money")
        : T($"Late November or early December {year}     /     Every year     /     No prize money");

    /// <summary>Why a World Cup didn't take place.</summary>
    internal static string? ReasonOf(CupEdition cup) => cup.IsMasters ? cup.End switch
    {
        CupEnd.TooFew => T($"The {cup.Year} Nations Masters is cancelled. Fewer than eight countries could field five players."),
        CupEnd.Clash => T($"There was no {cup.Year} Nations Masters, because the club tournaments left no three free days in late November or early December."),
        CupEnd.NoSchedule => T($"There was no {cup.Year} Nations Masters, because the club tournaments had no dates yet."),
        CupEnd.Lapsed => T($"There was no {cup.Year} Nations Masters. It was off when the squads locked, or it couldn't be finished."),
        _ => null
    } : cup.End switch
    {
        CupEnd.TooFew => T($"The {cup.Year} World Cup is cancelled. Fewer than 16 countries could field five players."),
        CupEnd.Clash => T($"There was no {cup.Year} World Cup, because a club tournament needed the same days."),
        CupEnd.NoSchedule => T($"There was no {cup.Year} World Cup, because the club tournaments had no dates yet."),
        CupEnd.Lapsed => T($"There was no {cup.Year} World Cup. It was off on 2 January, or it couldn't be finished."),
        _ => null
    };

    // Before the draw

    private static void DrawComing(Transform into, CupBook book, CupEvent ev, string? reason)
    {
        var (cup, year, masters) = (Now(ev), YearOf(ev), ev == CupEvent.Masters);
        const float row = 78f, half = 500f;
        var top = 76f;
        if (reason != null)
        {
            Lines(into, reason, 19f, Mid, 0f, top, PageWide, 40f).Rect.name = "Cup reason";
            top += 48f;
        }
        var teams = book.Seeds(Countries(cup?.Keep ?? "", ev), ev, RankedOn(ev));
        var field = PanelAt(into, 0f, top, 1000f, 48f + 8f * row, masters ? T("In the Nations Masters as of today") : T("In the World Cup as of today"));
        for (var i = 0; i < teams.Count; i++)
        {
            var team = teams[i];
            var line = RowAt(Fill(field, Color.clear, i / 8 * half, 0f, half, 1f).Rect, i % 8, 44f + i % 8 * row, half, row, () => ShowSquad(team.Country));
            line.name = "Cup entrant";
            OneLine(line, $"{i + 1}", 17f, Soft, 18f, 0f, 34f, row);
            CountryAt(line, team, 56f, 0f, half - 76f, row, team.Country == cup?.Coach, 21f);
        }
        if (teams.Count == 0) Lines(field, T("No country can field five players."), 19f, Soft, 24f, 50f, 900f, 50f);
        var note = masters ? teams.Count < 8 ? T($"Only {teams.Count} countries can field five players now. The Nations Masters needs eight.")
                : T("Transfers, ratings and injuries can still change this. The squads lock the day before the first match.")
            : teams.Count < 16 ? T($"Only {teams.Count} countries can field five players now. The World Cup needs 16.")
            : T("Transfers, ratings and injuries can still change this. The squads lock on 2 January.");
        Lines(into, note, 18f, Soft, 0f, top + 56f + 8f * row, 1000f, 44f);

        var dates = PanelAt(into, 1024f, top, 516f, 48f + 8f * row, T("What happens when"));
        string When(int day, string unknown) => cup == null ? unknown : T($"{cup.DateOf(day):d MMMM}");
        var steps = masters ? new List<(string When, string What)>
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
    private static float Knockout(CupEdition cup) => cup.IsMasters ? Groups : Groups + Below;
    private static float Ties(CupEdition cup) => Knockout(cup) + 76f;
    private static float BracketHigh(CupEdition cup) => cup.IsMasters ? 416f + Below : 416f;

    private static void DrawCup(Transform into, CupEdition cup)
    {
        for (var group = 0; group < 4 && !cup.IsMasters; group++) DrawGroup(PanelAt(into, 390f * group, Groups, 370f, 336f, GroupName(group)), cup, group);

        var knockout = Knockout(cup);
        NativeUi.Heading(into, T("Knockout stage")).Place(0f, knockout);
        var reason = ReasonOf(cup); // It can also end early after the draw.
        if (reason != null || cup.Coach != "") OneLine(into, reason ?? T($"You coach {NameOf(cup.Coach)}"), 19f, reason != null ? Mid : Good, 830f, knockout - 2f, 710f, 42f, TextAlignmentOptions.MidlineRight, least: Least);

        var groupsOver = cup.IsMasters || cup.Results.Count(m => m.Day <= 4) == 24;
        DrawRound(into, cup, 6, 0, groupsOver ? null : new[] { (0, 3), (2, 1), (1, 2), (3, 0) }
            .Select(p => (T($"1st in {GroupName(p.Item1)}"), T($"2nd in {GroupName(p.Item2)}"))).ToArray());
        foreach (var (day, column) in new[] { (7, 1), (8, 2) })
        {
            var known = cup.Results.Exists(m => m.Day == day - 1);
            var open = day == 7 ? T("Quarter-final winner") : T("Semi-final winner");
            DrawRound(into, cup, day, column, known ? null : Enumerable.Repeat((open, open), day == 7 ? 2 : 1).ToArray());
        }
        if (cup.End == CupEnd.Finished) DrawChampions(into, cup);
    }

    internal static string GroupName(int group)
    {
        var letter = "ABCD".Substring(group, 1);
        return T($"Group {letter}");
    }

    internal static string StageOf(CupEdition cup, CupSeries match) => match.Day switch
    {
        6 => T("Quarter-final"), 7 => T("Semi-final"), 8 => T("Final"),
        _ => GroupName(cup.Field.Find(t => t.Country == match.One)?.Group ?? 0)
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

    /// <param name="open">What is known of each match while its teams aren't.</param>
    private static void DrawRound(Transform into, CupEdition cup, int day, int column, (string One, string Two)[]? open)
    {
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
        var panel = PanelAt(into, 1080f, Ties(cup) + (BracketHigh(cup) + TieHigh) / 2f + 16f, 460f, 146f, cup.IsMasters ? T("Nations Masters champions") : T("World champions"));
        panel.name = "Cup champions";
        CountryAt(panel, team, 18f, 42f, 424f, 60f, team.Country == cup.Coach, 27f);
        if (cup.Mvp != "") OneLine(panel, T($"MVP: {NickOf(cup.Mvp)}"), 18f, Soft, 18f, 102f, 424f, 34f, least: Least);
    }
}
