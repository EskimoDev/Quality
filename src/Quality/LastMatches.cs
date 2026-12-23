using System;
using System.Collections.Generic;
using System.Diagnostics;
using QualityLib;

namespace Quality;

/// <summary>
/// The last matches of one player or team on a page. The game reads older matches from disk, so they come a few at a time, and the page is
/// drawn again until there are enough.
/// </summary>
internal sealed class LastMatches
{
    internal const int Most = 10;

    private readonly List<(MatchResult Result, string TournamentId)> _found = new();
    private (string Id, int Played, long Day) _for;
    private int _next;

    internal LastMatches() => GameEvents.CareerOpened += () => _for = default;

    /// <param name="history">The game's own list of their matches, oldest first.</param>
    /// <param name="resultOf">Makes a row of a match, or null to leave it out.</param>
    internal void Draw(ModPage page, Panel panel, string id, Il2CppSystem.Collections.Generic.List<string>? history,
        Func<DataMatch, MatchResult?> resultOf, string note, Func<string, string>? knownTournament = null)
    {
        const int budget = 4;
        var now = (id, history?.Count ?? 0, GlobalValues.CurrentDate.Date.Ticks);
        if (now != _for)
        {
            (_for, _next) = (now, now.Item2);
            _found.Clear();
        }
        var watch = Stopwatch.StartNew();
        while (history != null && _next > 0 && _found.Count < Most && watch.ElapsedMilliseconds < budget)
            if (Finished(history[--_next]) is { } match && resultOf(match) is { } result) _found.Add((result, match.TournamentId));

        if (_next > 0 && _found.Count < Most)
        {
            panel.Note(T("Still reading older matches."));
            page.Refresh();
        }
        else if (_found.Count == 0) { panel.Note(T("No matches yet.")); return; }
        if (_found.Count > 0)
            panel.Results(_found.ConvertAll(row => row.Result.Event == "" && knownTournament != null
                ? row.Result with { Event = knownTournament(row.TournamentId) } : row.Result));
        panel.Note(note);
    }

    /// <summary>A match that is over and counts, so no scrim or qualifier. Otherwise null.</summary>
    private static DataMatch? Finished(string id) =>
        MatchStorage.Get(id) is { IsMatchOver: true } match && match.Type is not (TypeMatch.TRAINING or TypeMatch.QUALIFICATION) ? match : null;

    /// <param name="first">Whether it is seen from the first team of the match.</param>
    internal static MatchResult Seen(DataMatch match, bool first)
    {
        var date = new DateTime(match.Date.Ticks);
        // Looking up a tournament from a past year opens that whole year.
        var tournament = date.Year == Seasons.ThisYear ? DataTournaments.Get(match.TournamentId)?.Name ?? "" : "";
        return first
            ? new(date, match.Team2Id, match.Team1Score, match.Team2Score, tournament)
            : new(date, match.Team1Id, match.Team2Score, match.Team1Score, tournament);
    }
}
