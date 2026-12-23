using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.Averages;

namespace Quality;

/// <summary>The part of a player's career page about maps, sides, pistol rounds, clutches and opening duels. It only reads.</summary>
internal sealed class PlayerInDepth
{
    private const int FewMaps = 5, FewRounds = 20, Columns = 3;
    private static string[] Periods => new[] { T("This year"), T("Whole career") };

    private int _period;

    internal void Draw(ModPage page, Panel panel, DataPlayer player)
    {
        panel.Dropdown(Periods, _period, at => { _period = at; page.Refresh(); });
        var whole = _period == 1;
        var players = InDepth.Of(whole);
        var reading = InDepth.IsReading;
        if (reading) panel.Note(whole
            ? T($"Still reading old maps, the newest first. So far back to {InDepth.ReadBackTo:MMMM yyyy}. The numbers change each time another year is ready.")
            : T("Still reading the maps of this year."));
        if (!players.TryGetValue(player.Id, out var own))
        {
            if (!reading) panel.Note(whole ? T("No maps yet.") : T("No maps yet this year."));
            return;
        }

        var regulars = players.Values.Where(p => p.All.Maps >= EnoughMaps).ToList();
        var everyone = regulars.Count > 1 ? regulars : players.Values.ToList();
        var total = new PlayerDepth();
        foreach (var other in everyone) total.Add(other);

        var all = own.All;
        panel.Numbers((Cell.Rating(all.Rating), T("EMTV rating")), ($"{all.Maps}", T("maps")), ($"{all.Rounds}", T("rounds")),
            (Written(First(own)), T($"first to fight, average {Written(First(total))}")));

        DrawShares(panel, own, total, everyone);
        DrawMaps(panel, own, total);
        DrawClutches(panel, own, total);

        panel.Note((regulars.Count > 1 ? T($"The averages are of everyone with at least {EnoughMaps} maps.") : T("The averages are of everyone who played."))
            + " " + T("First to fight means the first kill or the first death of a round, and the first kill wins that duel."));
        panel.Note(T("Rounds won are the team's, with this player in it. The game keeps kills and damage for a whole map only, so there is no rating for one side, pistol rounds or clutches. Trades and the time to a kill are left out, because skipped matches don't have them or make them up."));
        panel.Note(T("Qualifiers and scrims are left out. A map counts on the day it was played, so a tournament around New Year can make the year differ from the other tabs."));
    }

    /// <summary>A bar for everything with enough rounds. The rest goes in a grey table, as a bar would make luck look like skill.</summary>
    private static void DrawShares(Panel panel, PlayerDepth own, PlayerDepth total, List<PlayerDepth> everyone)
    {
        var parts = new (string Label, Func<PlayerDepth, Tally> Of)[]
        {
            (T("Attack rounds won"), p => p.Rounds(Side.T)), (T("Defence rounds won"), p => p.Rounds(Side.CT)), (T("Pistol rounds won"), p => p.Pistols),
            (T("Opening duels on attack"), p => p.OpeningDuels(Side.T)), (T("Opening duels on defence"), p => p.OpeningDuels(Side.CT)), (T("Clutches won"), AllClutches),
        };
        var bars = Shown(parts.Select(part => Bar(everyone, total, own, part.Label, p => Enough(part.Of(p)), Percent)).ToArray());
        if (bars.Count > 0)
        {
            panel.Space().StatBars(bars, Columns);
            panel.Note(T($"The mark on each line is the average. The ends are the lowest and highest of those with at least {FewRounds} such rounds."));
        }

        var few = parts.Where(part => part.Of(own).Played is > 0 and < FewRounds).ToList();
        if (few.Count == 0) return;
        panel.Space().Table(new(T("Few rounds")), new(T("Rounds"), 100f, Right: true), new(T("Won"), 100f, Right: true), new(T("Average"), 100f, Right: true));
        foreach (var (label, of) in few) ShareRow(panel, label, of(own), of(total));
        panel.Note(T($"These are grey because there are fewer than {FewRounds} rounds of each, so a little luck changes them a lot."));

        static double? Enough(Tally tally) => tally.Played < FewRounds ? null : tally.Share;
    }

    private static void DrawMaps(Panel panel, PlayerDepth own, PlayerDepth total)
    {
        panel.Space().Table(new(T("Map")), new(T("Maps"), 80f, Right: true), new(T("Rounds"), 90f, Right: true), new(T("Rating"), 90f, Right: true), new(T("Average"), 90f, Right: true),
            new(T("Attack won"), 110f, Right: true), new(T("Average"), 90f, Right: true), new(T("Defence won"), 110f, Right: true), new(T("Average"), 90f, Right: true));
        foreach (var (map, stats) in own.Maps.OrderByDescending(m => m.Value.Rounds))
        {
            var few = stats.Maps < FewMaps;
            var tone = few ? Tone.Soft : Tone.Normal;
            var rating = Cell.Rating(stats.Rating);
            panel.Row(new Cell[]
            {
                new($"{map}", tone), new($"{stats.Maps}", tone), new($"{stats.Rounds}", tone), few ? rating with { Tone = tone } : rating,
                new(total.Maps.TryGetValue(map, out var usual) ? Two(usual.Rating) : "-", Tone.Soft),
                new(Written(own.Rounds(Side.T, map).Share), tone), new(Written(total.Rounds(Side.T, map).Share), Tone.Soft),
                new(Written(own.Rounds(Side.CT, map).Share), tone), new(Written(total.Rounds(Side.CT, map).Share), Tone.Soft),
            });
        }
        if (own.Maps.Values.Any(m => m.Maps < FewMaps)) panel.Note(T($"A map played fewer than {FewMaps} times is grey, because one good or bad day decides those numbers."));
    }

    private static void DrawClutches(Panel panel, PlayerDepth own, PlayerDepth total)
    {
        if (AllClutches(own).Played == 0) return;
        panel.Space().Table(new(T("Clutches")), new(T("Rounds"), 100f, Right: true), new(T("Won"), 100f, Right: true), new(T("Average"), 100f, Right: true));
        for (var opponents = 1; opponents <= PlayerDepth.MostOpponents; opponents++)
            if (own.Clutches(opponents) is { Played: > 0 } clutches) ShareRow(panel, T($"1 against {opponents}"), clutches, total.Clutches(opponents));
        if (Enumerable.Range(1, PlayerDepth.MostOpponents).Any(n => own.Clutches(n).Played is > 0 and < FewRounds))
            panel.Note(T($"A kind of clutch played fewer than {FewRounds} times is grey, because one round more or less changes it a lot."));
    }

    private static void ShareRow(Panel panel, string label, Tally own, Tally total)
    {
        var tone = own.Played < FewRounds ? Tone.Soft : Tone.Normal;
        panel.Row(new Cell[] { new(label, tone), new($"{own.Played}", tone), new(Written(own.Share), tone), new(Written(total.Share), Tone.Soft) });
    }

    private static Tally AllClutches(PlayerDepth player) => Enumerable.Range(1, PlayerDepth.MostOpponents).Aggregate(default(Tally), (sum, n) => sum + player.Clutches(n));

    /// <summary>How many of their rounds they opened, whether they won that duel or not.</summary>
    private static double? First(PlayerDepth player) => Share(player.OpeningDuels(Side.T).Played + player.OpeningDuels(Side.CT).Played, player.All.Rounds);

    private static string Written(double? share) => share is { } value ? Percent(value) : "-";
}
