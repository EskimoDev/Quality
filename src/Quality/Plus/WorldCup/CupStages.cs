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

/// <summary>A World Cup of 32 countries, a tab for each stage: the qualifier, the groups and the knockout. A click on a match opens it.</summary>
internal static class CupStages
{
    private const string Gap = "     /     ";

    /// <summary>The tab of the stage an edition is at.</summary>
    internal static CupTab Of(CupEdition? cup) => cup is not { IsGrouped: true } ? CupTab.Qualifier : cup.IsDone(4) ? CupTab.Knockout : CupTab.Groups;

    /// <summary>The line above each stage, with the years and why an edition was cancelled.</summary>
    private static void Top(Transform into, string name, string[] details, int year, CupEdition? cup, List<int> years)
    {
        var words = string.Join(Gap, details);
        if (cup is { Coach: not "" }) words += $"{Gap}{Tag(Good)}{T($"You coach {NameOf(cup.Coach)}")}</color>";
        Head(into, name, words, years.Count > 1 ? PageWide - 150f : PageWide);
        YearList(into, CupEvent.WorldCup, year, years);
        if (cup != null && CupOverview.ReasonOf(cup) is { } reason) OneLine(into, reason, 18f, Mid, 0f, 50f, PageWide, 26f, least: Least).Rect.name = "Cup reason";
    }

    private static string Between(DateTime first, DateTime last) => T($"{first.Day} to {last:d MMMM yyyy}");

    // The qualifier

    internal static void Qualifier(Transform into, CupBook book, int year, CupEdition? cup, List<int> years)
    {
        var drawn = cup is { Field.Count: > 0 } ? cup : null;
        // Before the squads lock, these are the pairs there would be as of today.
        var event_ = drawn ?? new CupEdition
        {
            Year = year, Format = CupFormat.Wide, OneDay = cup?.OneDay ?? false, Coach = cup?.Coach ?? "",
            Field = book.Seeds(Countries(cup?.Keep ?? "", CupEvent.WorldCup), CupEvent.WorldCup, new(year, 1, 2))
                .Select(t => new CupTeam { Country = t.Country, Seed = t.Seed, Group = -1, Players = t.Players }).ToList()
        };
        var (first, second) = (event_.DateOf(-2), event_.DateOf(-1));
        Top(into, T("CSWC qualifier"), new[]
        {
            first == second ? T($"{first:d MMMM yyyy}") : T($"{first.Day} and {second:d MMMM yyyy}"), T("One map each"), T("Numbers: world ranking")
        }.Append(drawn == null ? T("As of today") : "").Where(t => t != "").ToArray(), year, cup, years);
        if (drawn == null && cup is { End: not CupEnd.Playing }) return; // Cancelled before the squads locked, so there never were any pairs.

        var pairs = event_.Pairs(-2).ToList();
        var again = first == second ? T("Second round") : T($"Plays {second:d MMMM}");
        Round(0, T($"{first:d MMMM}, places 17 to 32"), T("Winners are in. Losers get a second chance."), -2, pairs.Where(p => p.One.Seed <= CupEdition.Places).ToList(),
            (T("In the CSWC"), Good), (T("Second chance"), Orange));
        Round(1, T($"{first:d MMMM}, places 33 to 48"), first == second ? T("Winners play again in the second round. Losers are out.") : T($"Winners play again on {second:d MMMM}. Losers are out."), -2,
            pairs.Where(p => p.One.Seed > CupEdition.Places).ToList(), (again, White), (T("Out"), Soft));
        Round(2, T($"{second:d MMMM}, the last 8 places"), T("Winners are in. Losers are out."), -1, event_.Pairs(-1).ToList(), (T("In the CSWC"), Good), (T("Out"), Soft));

        void Round(int column, string title, string note, int day, List<(CupTeam One, CupTeam? Two)> games, (string Text, Color Ink) won, (string Text, Color Ink) lost)
        {
            const float width = 500f, high = 832f, top = 76f, row = (high - top) / 8f;
            var panel = PanelAt(into, column * 520f, 76f, width, high, title);
            panel.name = "Cup round";
            OneLine(panel, note, 16f, Soft, 18f, 40f, width - 36f, 30f, least: Least);
            if (games.Count == 0)
            {
                Lines(panel, day == -1 ? T("Eight losers of places 17 to 32 meet the eight winners of places 33 to 48. The best meets the lowest.")
                    : T("No countries. These places stay empty."), 18f, Soft, 18f, top + 8f, width - 36f, 70f);
                return;
            }
            for (var i = 0; i < games.Count; i++)
            {
                var (one, two) = games[i];
                var match = two == null ? null : event_.Results.Find(m => m.Day == day && m.Has(one.Country) && m.Has(two.Country));
                var line = RowAt(panel, i, top + i * row, width, row, match == null ? null : () => CupMatch.Open(event_, match));
                line.name = match == null ? "Cup fixture" : "Cup qualifier";
                Side(one, 6f, true);
                if (two != null) Side(two, row / 2f, false);
                else OneLine(line, T("No opponent"), 17f, Soft, 56f, row / 2f, 220f, row / 2f - 6f);

                void Side(CupTeam team, float y, bool isOne)
                {
                    var tall = row / 2f - 6f;
                    var isIn = two == null ? event_.IsDone(day) : match?.Winner == team.Country;
                    var isOut = match != null && !isIn;
                    OneLine(line, $"{team.Seed}", 16f, Soft, 16f, y, 36f, tall);
                    CountryAt(line, team, 56f, y, 214f, tall, team.Country == event_.Coach, 18f, faded: isOut && lost.Ink == Soft);
                    if (match != null)
                    {
                        var score = CupOverview.Score(match);
                        OneLine(line, match.IsWalkover ? "-" : $"{(isOne ? score.One : score.Two)}", 18f, isIn ? White : Soft, 274f, y, 44f, tall, TextAlignmentOptions.Midline, bold: isIn);
                    }
                    var (text, ink) = isIn ? won : isOut ? lost : ("", Soft);
                    if (text != "") OneLine(line, text, 16f, ink, 324f, y, 160f, tall, TextAlignmentOptions.MidlineRight, least: Least).Rect.name = "Cup status";
                }
            }
        }
    }

    // The groups

    internal static void Groups(Transform into, int year, CupEdition? cup, List<int> years)
    {
        var plan = cup ?? new CupEdition { Year = year, Format = CupFormat.Wide };
        Top(into, T("CSWC groups"), new[] { Between(plan.DateOf(2), plan.DateOf(4)), T("One map each") }, year, cup, years);
        if (cup is not { IsGrouped: true })
        {
            Lines(into, T("The groups are drawn as soon as the qualifier is over."), 20f, Soft, 0f, 90f, PageWide, 50f).Rect.name = "Cup no groups";
            return;
        }
        for (var group = 0; group < 8; group++) Group(PanelAt(into, 390f * (group % 4), 76f + 400f * (group / 4), 370f, 390f, CupOverview.GroupName(group)), cup, group);
        OneLine(into, cup.IsDone(4) ? T("The top two of each group go through.")
            : T($"The top two of each group go through. Countries with no word are decided on {cup.DateOf(4):d MMMM}."), 17f, Soft, 0f, 878f, PageWide, 30f, least: Least);
    }

    private static void Group(RectTransform panel, CupEdition cup, int group)
    {
        const float row = 43f, first = 42f + 4f * row, day = 54f;
        OneLine(panel, T("W"), 16f, Soft, 254f, 0f, 20f, 40f, TextAlignmentOptions.Midline, least: Least);
        OneLine(panel, T("L"), 16f, Soft, 276f, 0f, 20f, 40f, TextAlignmentOptions.Midline, least: Least);
        var table = cup.Table(group);
        for (var i = 0; i < table.Count; i++)
        {
            var team = table[i];
            var played = cup.Results.Where(m => CupEdition.IsGroupDay(m.Day) && m.Has(team.Country)).ToList();
            var won = played.Count(m => m.Winner == team.Country);
            var goesOn = Decided(cup, group, table, i);
            var line = RowAt(panel, i, 42f + i * row, 370f, row, () => ShowSquad(team.Country));
            line.name = "Cup place";
            OneLine(line, $"{i + 1}", 17f, Soft, 16f, 0f, 24f, row);
            CountryAt(line, team, 42f, 0f, 210f, row, team.Country == cup.Coach, faded: goesOn == false);
            OneLine(line, $"{won}", 19f, White, 254f, 0f, 20f, row, TextAlignmentOptions.Midline);
            OneLine(line, $"{played.Count - won}", 19f, White, 276f, 0f, 20f, row, TextAlignmentOptions.Midline);
            if (goesOn is { } through) OneLine(line, through ? T("Through") : T("Out"), 16f, through ? Good : Soft, 298f, 0f, 66f, row, TextAlignmentOptions.MidlineRight, least: Least).Rect.name = "Cup status";
        }
        Fill(panel, Line, 15f, first + 2f, 340f, 1f);

        for (var on = 2; on <= 4; on++)
        {
            var (y, at) = (first + 8f + (on - 2) * day, 0);
            OneLine(panel, T($"{cup.DateOf(on):d MMM}"), 15f, Soft, 14f, y, 58f, day, least: Least);
            // The best country plays first every day. In that order its three matches would stand below each other as if they belonged together.
            var games = cup.Games(on).Where(g => g.One.Group == group).ToList();
            // So no country keeps its place from one day to the next.
            if (on > 2) games.Reverse();
            for (var i = 0; i < games.Count; i++) if (on == 4 || on == 3 && i == 0) games[i] = (games[i].Two, games[i].One);
            foreach (var (one, two) in games)
            {
                if (at == 1) Fill(panel, Line, 219f, y + 12f, 1f, day - 24f);
                var match = cup.Results.Find(m => m.Day == on && m.Has(one.Country) && m.Has(two.Country));
                var game = Fill(panel, Color.clear, 74f + at++ * 154f, y, 136f, day);
                game.Rect.name = match == null ? "Cup fixture" : "Cup game";
                Catching(game);
                FlagAt(game.Rect, one, 3f, 0f, day, 17f);
                FlagAt(game.Rect, two, 102f, 0f, day, 17f);
                OneLine(game.Rect, match == null ? T("vs") : CupOverview.ScoreOf(match, one.Country), 16f, match == null ? Soft : White, 34f, 0f, 68f, day, TextAlignmentOptions.Midline, bold: match != null, least: Least);
                if (match != null)
                {
                    LightUp(game.Clickable(() => CupMatch.Open(cup, match)), Fill(game.Rect, Color.white, 0f, 0f, 136f, day));
                    game.Tooltip(T($"{cup.DateOf(match.Day):d MMM}: {NameOf(one.Country)} against {NameOf(two.Country)}. Click for the figures."));
                }
                else game.Tooltip(T($"{cup.DateOf(on):d MMM}: {NameOf(one.Country)} against {NameOf(two.Country)}"));
            }
        }
    }

    /// <summary>Whether a country is through or out whatever happens on the last day, or null. Equal wins could still go either way, so they decide nothing.</summary>
    /// <param name="table">The group from the first to the last.</param>
    internal static bool? Decided(CupEdition cup, int group, List<CupTeam> table, int place)
    {
        if (cup.IsDone(4)) return place < 2;
        if (!cup.IsDone(3)) return null;
        var left = cup.Games(4).Where(g => g.One.Group == group).ToList();
        var (alwaysIn, alwaysOut) = (true, true);
        for (var outcome = 0; outcome < 1 << left.Count; outcome++)
        {
            var wins = table.ToDictionary(t => t.Country, t => cup.Results.Count(m => CupEdition.IsGroupDay(m.Day) && m.Winner == t.Country));
            for (var i = 0; i < left.Count; i++) wins[((outcome >> i & 1) == 0 ? left[i].One : left[i].Two).Country]++;
            var own = wins[table[place].Country];
            if (wins.Count(w => w.Key != table[place].Country && w.Value >= own) >= 2) alwaysIn = false;
            if (wins.Count(w => w.Value > own) < 2) alwaysOut = false;
        }
        return alwaysIn ? true : alwaysOut ? false : null;
    }

    // The knockout

    private const float Wide = 340f, Step = 400f, From = 114f, High = 794f, Tall = 84f;

    internal static void Knockout(Transform into, int year, CupEdition? cup, List<int> years)
    {
        var plan = cup ?? new CupEdition { Year = year, Format = CupFormat.Wide };
        Top(into, T("CSWC knockout"), new[] { Between(plan.DateOf(5), plan.DateOf(8)), T("Best of three") }, year, cup, years);
        for (var day = 5; day <= 8; day++)
        {
            var column = day - 5;
            var x = column * Step;
            var name = day switch { 5 => T("Round of 16"), 6 => T("Quarter-finals"), 7 => T("Semi-finals"), _ => T("Final") };
            OneLine(into, T($"{name}     /     {plan.DateOf(day):d MMMM}"), 18f, Soft, x, 76f, Wide, 34f, least: Least);
            var count = 8 >> column;
            var step = High / count;
            var games = plan.Results.Exists(m => m.Day == day - 1) ? plan.Games(day).ToList() : new();
            for (var i = 0; i < count; i++)
            {
                var y = From + step * i + (step - Tall) / 2f;
                if (column > 0)
                {
                    // Joins the middles of the two matches that lead to this one.
                    var middle = y + Tall / 2f;
                    Fill(into, Line, x - 60f, middle - step / 4f, 30f, 2f);
                    Fill(into, Line, x - 60f, middle + step / 4f, 30f, 2f);
                    Fill(into, Line, x - 31f, middle - step / 4f, 2f, step / 2f + 2f);
                    Fill(into, Line, x - 30f, middle, 30f, 2f);
                }
                Tie(plan, PanelAt(into, x, y, Wide, Tall), day, i, i < games.Count ? games[i] : null);
            }
        }
        if (cup is not { End: CupEnd.Finished } || cup.Field.Find(t => t.Country == cup.Champion) is not { } winner) return;
        var panel = PanelAt(into, 3 * Step, From + (High + Tall) / 2f + 16f, Wide, 146f, T("World champions"));
        panel.name = "Cup champions";
        CountryAt(panel, winner, 18f, 42f, Wide - 36f, 60f, winner.Country == cup.Coach, 27f);
        if (cup.Mvp != "") OneLine(panel, T($"MVP: {NickOf(cup.Mvp)}"), 18f, Soft, 18f, 102f, Wide - 36f, 34f, least: Least);
    }

    private static void Tie(CupEdition cup, Transform panel, int day, int number, (CupTeam One, CupTeam Two)? game)
    {
        var match = game is { } pair ? cup.Results.Find(m => m.Day == day && m.Has(pair.One.Country) && m.Has(pair.Two.Country)) : null;
        var tie = Fill(panel, Color.clear, 0f, 0f, Wide, Tall);
        tie.Rect.name = match != null ? "Cup tie" : game == null ? "Cup open tie" : "Cup fixture";
        Catching(tie);
        Side(true, 2f);
        Side(false, Tall / 2f);
        if (match != null) LightUp(tie.Clickable(() => CupMatch.Open(cup, match)), Fill(tie.Rect, Color.white, 4f, 4f, Wide - 8f, Tall - 8f));

        void Side(bool first, float y)
        {
            const float tall = Tall / 2f - 2f;
            if (game is not { } sides)
            {
                var (one, two) = CupEdition.LastSixteen[Math.Min(number, 7)];
                OneLine(tie.Rect, day switch
                {
                    5 => first ? T($"1st in {CupOverview.GroupName(one)}") : T($"2nd in {CupOverview.GroupName(two)}"),
                    6 => T("Round of 16 winner"), 7 => T("Quarter-final winner"), _ => T("Semi-final winner")
                }, 17f, Soft, 18f, y, Wide - 36f, tall, least: Least);
                return;
            }
            var team = first ? sides.One : sides.Two;
            var won = match?.Winner == team.Country;
            CountryAt(tie.Rect, team, 14f, y, 256f, tall, team.Country == cup.Coach, faded: match != null && !won);
            if (match == null) return;
            var score = CupOverview.Score(match);
            OneLine(tie.Rect, !match.IsWalkover ? $"{(first ? score.One : score.Two)}" : won ? T("Through") : "-", 20f, won ? White : Soft, 272f, y, 60f, tall, TextAlignmentOptions.Midline, bold: won, least: Least);
        }
    }
}
