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
    private const int Longest = 45; // Days from the first match of a tournament to its end, with room to spare.

    private readonly List<(MatchResult Result, string TournamentId)> _found = new();
    private (string Id, int Played, long Day, StatsQuestion? Question) _for;
    private int _next;
    private int _older; // Matches before this one aren't too new. The search for the newest is over when it reaches _next.

    internal LastMatches() => GameEvents.CareerOpened += () => _for = default;

    /// <param name="refresh">Draws the page again on the next frame.</param>
    /// <param name="history">The game's own list of their matches, oldest first.</param>
    /// <param name="resultOf">Makes a row of a match, or null to leave it out.</param>
    /// <param name="question">Only looks at matches from around this time. Leave out those of other tournaments with <paramref name="resultOf"/>.</param>
    internal void Draw(Action refresh, Panel panel, string id, Il2CppSystem.Collections.Generic.List<string>? history,
        Func<DataMatch, MatchResult?> resultOf, string note, Func<string, string>? knownTournament = null, int most = Most, StatsQuestion? question = null)
    {
        const int budget = 4;
        var now = (id, history?.Count ?? 0, GlobalValues.CurrentDate.Date.Ticks, question);
        if (now != _for)
        {
            (_for, _next) = (now, now.Item2);
            _older = question != null && question.To.Date.Ticks < now.Item3 ? 0 : _next;
            _found.Clear();
        }
        var watch = Stopwatch.StartNew();
        // Each month is a file of its own, so the way back to a past year goes by halves.
        while (history != null && _older < _next && watch.ElapsedMilliseconds < budget)
        {
            var middle = (_older + _next) / 2;
            if (MatchStorage.Get(history[middle]) is { } match && DateOf(match) > question!.To.AddDays(Longest)) _next = middle;
            else _older = middle + 1;
        }
        while (history != null && _older >= _next && _next > 0 && _found.Count < most && watch.ElapsedMilliseconds < budget)
        {
            if (MatchStorage.Get(history[--_next]) is not { } match) continue;
            if (question != null && DateOf(match) < question.From.AddDays(-Longest)) _next = 0;
            else if (IsFinished(match) && resultOf(match) is { } result) _found.Add((result, match.TournamentId));
        }

        if (_next > 0 && _found.Count < most)
        {
            panel.Note(T("Still reading older matches."));
            refresh();
        }
        else if (_found.Count == 0) { panel.Note(T("No matches yet.")); return; }
        if (_found.Count > 0)
            panel.Results(_found.ConvertAll(row => row.Result.Event == "" && knownTournament != null
                ? row.Result with { Event = knownTournament(row.TournamentId) } : row.Result));
        panel.Note(note);
    }

    private static DateTime DateOf(DataMatch match) => new(match.Date.Ticks);

    /// <summary>Whether a match is over and counts, so no scrim or qualifier.</summary>
    private static bool IsFinished(DataMatch match) => match.IsMatchOver && match.Type is not (TypeMatch.TRAINING or TypeMatch.QUALIFICATION);

    /// <param name="first">Whether it is seen from the first team of the match.</param>
    internal static MatchResult Seen(DataMatch match, bool first)
    {
        var date = DateOf(match);
        // Looking up a tournament from a past year opens that whole year.
        var tournament = date.Year == Seasons.ThisYear ? DataTournaments.Get(match.TournamentId)?.Name ?? "" : "";
        return first
            ? new(date, match.Team2Id, match.Team1Score, match.Team2Score, tournament)
            : new(date, match.Team1Id, match.Team2Score, match.Team1Score, tournament);
    }
}
