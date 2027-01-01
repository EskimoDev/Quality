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

/// <summary>Who gets into the next World Cup and with which seed, who misses it, and which countries can't field five.</summary>
internal static class CupRoad
{
    private const float Top = 130f, High = 778f, Row = 43f;

    internal static void Draw(Transform into, CupBook book, CupEvent ev)
    {
        var cup = Now(ev);
        var masters = ev == CupEvent.Masters;
        var small = ev is CupEvent.JanuaryCup or CupEvent.MayCup;
        var locked = cup is { Open: false };
        var on = RankedOn(ev);
        var all = Countries(cup?.Keep ?? "", ev);
        var field = locked ? cup!.Field.OrderBy(t => t.Seed).ToList() : book.Seeds(all, ev, on);
        var inside = field.Select(t => t.Country).ToHashSet();
        var barred = book.Barred(all, ev, on);
        var wide = IsWide(ev, cup);
        var old = cup is { Open: false, Format: CupFormat.First }; // Locked by an older version, which took the strongest fives.
        var outside = all.Where(t => HasFive(t) && !inside.Contains(t.Country)).OrderBy(t => barred.Contains(t.Country))
            .ThenByDescending(t => book.Points(t.Country, on)).ThenByDescending(t => t.Strength).ToList();

        if (small) Head(into, T($"Road to the {EventName(ev)}"), locked ? T("The squads are locked. Countries outside the cup are as of today.")
            : T($"As of today. The squads lock on {on:d MMMM yyyy}."));
        else Head(into, masters ? T("Road to the Masters") : T("Road to the Cup"), locked ? masters ? T("The squads are locked. Countries outside the Masters are as of today.") : T("The squads are locked. Countries outside the Cup are as of today.")
            : masters && cup == null ? T("As of today. The dates are set on 1 November.") : T($"As of today. The squads lock on {on:d MMMM yyyy}."));
        var points = field.Exists(t => book.Points(t.Country, on) > 0);
        Lines(into, ev == CupEvent.JanuaryCup ? T("The best four outside the first 16 of the ranking that can field five get in, but none that is in this year's CSWC. Results here count a quarter of those at a CSWC. If points are equal, the stronger five is ahead.")
            : small ? T("The best four outside the first 16 of the ranking that can field five get in, but none that was in this year's CSWC or January Cup. Results here count a quarter of those at a CSWC. If points are equal, the stronger five is ahead.")
            : masters ? points ? T("The winners of this year's January and May Cups have a place, and the best of the ranking get the others. Results count in full for two years and fade over the next four. If points are equal, the stronger five is ahead.")
                : T("The eight strongest fives get in, because no country has ranking points yet.")
            : wide ? T("The first 16 of the ranking have a place, and the next 32 play a qualifier for 16 more. Results count in full for two years and fade over the next four. If points are equal, the stronger five is ahead.")
            : !old ? T("The best 16 of the ranking that can field five get in. Results count in full for two years and fade over the next four. If points are equal, the stronger five is ahead.")
            : points ? T("The 16 strongest fives get in, and ranking points decide the seeds. Results count in full for two years and fade over the next four. If points are equal, the stronger five is ahead.")
                : T("The 16 strongest fives get in. No country has ranking points yet, so their strength also decides the seeds."), 18f, Soft, 0f, 66f, PageWide, 52f).Rect.name = "Cup seeding";

        var five = PanelAt(into, 0f, Top, 960f, High);
        ColumnAt(five, T("Seed"), 18f, 70f, 44f);
        ColumnAt(five, T("Can field five"), 104f, 440f, 44f);
        ColumnAt(five, T("Points"), 560f, 110f, 44f, true);
        ColumnAt(five, T("Five together"), 720f, 180f, 44f, true);
        var list = ListIn(five, 960f, 48f, High - 56f, (field.Count + outside.Count + (outside.Count > 0 ? 1 : 0) + (wide ? 1 : 0)) * Row);
        var at = 0;
        foreach (var team in field)
        {
            if (wide && team.Seed == CupEdition.Invitees + 1) OneLine(list, T("In the qualifier"), 17f, Soft, 18f, at++ * Row, 700f, Row, least: Least);
            Country(team, $"{team.Seed}", "Cup in");
        }
        if (outside.Count > 0) OneLine(list, small ? T("Not among the best four, or can't enter") : masters ? T("Not among the best eight")
                : wide ? T("Not in the qualifier") : old ? T("Not among the 16 strongest") : T("Not among the best 16"), 17f, Soft, 18f, at++ * Row, 700f, Row, least: Least);
        foreach (var team in outside) Country(team, "-", "Cup out");

        var missing = all.Where(t => !HasFive(t) && !inside.Contains(t.Country)).Select(t => (Team: t, Can: Playable(t))).Where(t => t.Can > 0)
            .OrderByDescending(t => t.Can).ThenBy(t => NameOf(t.Team.Country), StringComparer.CurrentCulture).ToList();
        Short(T("One player short"), "Cup one short", missing.Where(t => t.Can == 4).ToList(), Top, 380f);
        Short(T("Two or more short"), "Cup short", missing.Where(t => t.Can < 4).ToList(), Top + 396f, High - 396f);

        void Country(CupTeam team, string seed, string name)
        {
            var line = RowAt(list, at, at * Row, 940f, Row, () => ShowSquad(team.Country));
            at++;
            line.name = name;
            OneLine(line, seed, 19f, Soft, 18f, 0f, 60f, Row);
            CountryAt(line, team, 104f, 0f, 440f, Row, cup != null && team.Country == cup.Coach);
            OneLine(line, $"{book.Points(team.Country, on)}", 19f, White, 560f, 0f, 110f, Row, TextAlignmentOptions.Midline);
            OneLine(line, T($"{team.Strength:0.0}"), 19f, White, 720f, 0f, 180f, Row, TextAlignmentOptions.Midline);
        }

        void Short(string title, string name, List<(CupTeam Team, int Can)> teams, float y, float height)
        {
            var panel = PanelAt(into, 980f, y, 560f, height, title);
            if (teams.Count == 0) OneLine(panel, T("No country"), 18f, Soft, 18f, 44f, 500f, Row);
            var rows = ListIn(panel, 560f, 44f, height - 52f, teams.Count * Row);
            for (var i = 0; i < teams.Count; i++)
            {
                var (team, can) = teams[i];
                var line = RowAt(rows, i, i * Row, 540f, Row, () => ShowSquad(team.Country));
                line.name = name;
                CountryAt(line, team, 18f, 0f, 262f, Row);
                OneLine(line, WhyShort(team, can), 16f, Soft, 288f, 0f, 240f, Row, TextAlignmentOptions.MidlineRight, least: Least);
            }
        }
    }

    /// <summary>A list that scrolls inside a panel. Its rows are 20 narrower, for the bar at the side.</summary>
    internal static Transform ListIn(Transform panel, float width, float y, float height, float content) =>
        NativeUi.Scroll(panel, width, height, content).Place(0f, y).Content;

    /// <summary>How many could play together, with three from one club at most.</summary>
    private static int Playable(CupTeam team) => Math.Min(4, Ready(team).GroupBy(p => p.Club).Sum(g => g.Key == "" ? g.Count() : Math.Min(3, g.Count())));

    private static List<CupPlayer> Ready(CupTeam team) => team.Players.Where(p => p.CanPlay).ToList();

    private static string WhyShort(CupTeam team, int can)
    {
        if (Ready(team).Count > can) return T("Too many from one club");
        var away = team.Players.Count(p => p.Cut == CupCut.Unavailable);
        return away > 0 ? T(away, $"{can} can play, 1 is injured or ill", $"{can} can play, {away} are injured or ill") : T(can, "1 can play", $"{can} can play");
    }
}
