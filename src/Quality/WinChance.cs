using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>
/// The points the game adds up for its win chance, read from the game's own functions. It doesn't work out a chance, and it never asks the
/// game for its plan of the match, because the maps are in there.
/// </summary>
internal sealed class WinChance
{
    /// <summary>What a part is worth to each team, if the game works that out, and the difference from our side.</summary>
    private sealed record Part(string Name, string Ours, string Theirs, double Difference);

    private readonly List<Part> _parts = new();
    private readonly List<(MapType Map, double Training, double Favourite)> _maps = new();
    private readonly double _limit;
    private readonly string? _instead;

    private WinChance(string instead) => _instead = instead;

    private WinChance(DataMatch match, DataTeam ours, DataTeam theirs)
    {
        var (power, rival) = (ours.CalculateTeamPower(), theirs.CalculateTeamPower());
        _parts.Add(new(T("Team power"), T($"{power:0.0}"), T($"{rival:0.0}"), power - rival));
        // The game raises the skills of a team at home before it works out the power.
        Add(T("Home advantage"), ours.CalculateTeamPower(HomeAdvantage.GetAttributeMultiplier(match, ours.Id)) - power,
            theirs.CalculateTeamPower(HomeAdvantage.GetAttributeMultiplier(match, theirs.Id)) - rival);
        Add(T("Form"), MatchOddsCalculator.FormPoints(ours), MatchOddsCalculator.FormPoints(theirs));
        Add(T("Language cohesion"), MatchOddsCalculator.CohesionPoints(ours), MatchOddsCalculator.CohesionPoints(theirs));
        Add(T("Recent results"), MatchOddsCalculator.SeriesPoints(ours), MatchOddsCalculator.SeriesPoints(theirs));
        // The game only has one number for both teams here.
        _parts.Add(new(T("Prestige"), "", "", MatchOddsCalculator.PrestigePoints(ours, theirs, match)));
        foreach (var map in GlobalValues.MapPool)
            _maps.Add((map, MatchOddsCalculator.MapMasteryPoints(ours.Id, theirs.Id, map), MatchOddsCalculator.FavouriteMapPoints(ours, theirs, map)));
        _limit = MatchOddsConfig.MaxAdjustmentDiff;

        void Add(string name, double us, double them) => _parts.Add(new(name, Points(us), Points(them), us - them));
    }

    internal static WinChance Of(DataMatch match, DataTeam ours, DataTeam theirs)
    {
        try
        {
            return Matches.OddsAreChanged(match) ? new(T("A cheat or another mod changes this match, so the game's own numbers wouldn't explain it.")) : new(match, ours, theirs);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not read the parts of the win chance: {e}");
            return new(T("The game's numbers couldn't be read. The log says why."));
        }
    }

    internal void Draw(Panel panel, string ours, string theirs)
    {
        if (_instead != null)
        {
            panel.Note(_instead);
            return;
        }
        panel.Note(T($"The game adds up these points for each map and turns them into the percentage. Plus is good for {ours}. Everything except team power and home advantage counts for at most {_limit:0.#} points together."));
        panel.Table(new("", 220f), new(ours, 230f, Right: true), new(theirs, 230f, Right: true), new(T("Difference"), Right: true));
        foreach (var part in _parts.OrderByDescending(p => Math.Abs(p.Difference)))
            panel.Row(new Cell[] { part.Name, part.Ours, part.Theirs, Difference(part.Difference) });

        panel.Space().Note(T("Added on each map. All maps of the pool are here, because this doesn't tell which ones will be played."));
        panel.Table(new("", 220f), new(T("Map training"), 230f, Right: true), new(T("Favourite map"), 230f, Right: true), new(""));
        foreach (var (map, training, favourite) in _maps.OrderByDescending(m => Math.Abs(m.Training + m.Favourite)))
            panel.Row(new Cell[] { $"{map}", Difference(training), Difference(favourite), "" });
    }

    private static string Points(double points) => T($"{points:+0.0;-0.0;0.0}");

    private static Cell Difference(double points) => new(Points(points), points >= 0.05 ? Tone.Good : points <= -0.05 ? Tone.Bad : Tone.Soft);
}
