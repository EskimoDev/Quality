using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>
/// Who was in a team and when. The game notes the day of every move between clubs, but not a move between a club and its academy. For those
/// there are only the monthly line-ups.
/// </summary>
internal static class Roster
{
    private const int Most = 20;

    /// <summary>How well one end of a stay is known.</summary>
    private enum Edge { Day, Month, CareerStart, Unknown }

    private sealed record Stay(DataPlayer Player, DateTime Start, Edge From, DateTime End, Edge To, string? LoanFrom, bool IsNow);

    /// <param name="To">The new team, or empty for someone who left without one.</param>
    /// <param name="LoanClub">For a loan to an academy, its club. The game names that one when the loan ends.</param>
    private sealed record Move(DateTime Day, string From, string To, bool IsLoan, string? LoanClub);

    /// <summary>The time between two moves, with the team at both ends. They differ if something in between wasn't noted.</summary>
    private sealed class Part
    {
        internal DateTime From, To;
        internal string? Begin, End; // Without a beginning, it is the start of the career.
        internal string? LoanFrom, LoanClub;
        internal readonly List<(DateTime Month, bool Here)> Seen = new();
    }

    internal static void Draw(Panel panel, DataTeam team, bool all, Action refresh, Action showAll)
    {
        var (start, today) = (Day(GlobalValues.StartGameDate), Day(GlobalValues.CurrentDate));
        var stays = Stays(team, start, today);
        if (Seasons.IsReading) panel.Note(T("Still reading past years, so players and dates can still be missing."));
        if (stays.Count == 0)
        {
            if (!Seasons.IsReading) panel.Note(T($"Nobody is known to have played for {team.Name} since the career began."));
            return;
        }

        var months = ErsHistory.PickSpan(panel, length => today.AddMonths(-length) > start, refresh);
        var from = months == 0 ? start : today.AddMonths(-months);
        var years = Seasons.Years.ToHashSet();
        var players = stays.GroupBy(s => s.Player.Id).Where(p => p.Any(s => s.End >= from))
            .OrderByDescending(p => p.Any(s => s.IsNow)).ThenByDescending(p => p.Max(s => s.End)).ThenBy(p => p.Min(s => s.Start)).ToList();
        if (players.Count == 0)
        {
            panel.Note(T($"Nobody is known to have played for {team.Name} in this time."));
            return;
        }
        var shown = all ? players : players.Take(Most).ToList();
        panel.Timeline(shown.Select(own =>
        {
            var player = own.First().Player;
            return new TimelineRow(Cell.Player(player.Id), player.Nick, own.Select(stay => new TimelineBar(stay.Start, stay.End)
            {
                OpenStart = stay.From != Edge.Day, OpenEnd = stay.To != Edge.Day, Faint = stay.From == Edge.Month || stay.To == Edge.Month,
                Tip = Tip(stay, Maps(stay, own, team.Id, years)),
            }).ToList()) { OnClick = () => GamePages.OpenPlayer(player) };
        }).ToList(), from, today);
        if (shown.Count < players.Count) panel.Button(T($"Show all {players.Count}"), showAll);
        if (shown.Any(own => own.Any(s => s.End >= from && (s.From != Edge.Day || s.To != Edge.Day))))
            panel.Note(T("A bar that fades out has a start or end that isn't known or was before the career, and a paler bar comes from the monthly line-ups, so it is only right to the month."));
    }

    private static DateTime Day(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;

    private static List<Stay> Stays(DataTeam team, DateTime start, DateTime today)
    {
        var other = team.IsAcademy ? DataTeam.ResolveOwningClub(team) : team.GetAcademyTeam();
        if (other?.Id == team.Id) other = null;
        var lineUps = Rankings.LineUps(team);
        var seen = new Dictionary<string, List<(DateTime Month, bool Here)>>();
        Note(lineUps, true);
        if (other != null) Note(Rankings.LineUps(other), false);

        var stays = new List<Stay>();
        foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot())
        {
            if (string.IsNullOrEmpty(player.Nick)) continue;
            var parts = Parts(player, start, today);
            foreach (var month in seen.GetValueOrDefault(player.Id) ?? new()) Place(month, parts, month.Here ? team.Id : other!.Id);
            foreach (var part in parts) stays.AddRange(In(part, player, part == parts[^1]));
        }
        return stays;

        void Note(IReadOnlyDictionary<DateTime, IReadOnlyList<string>> months, bool here)
        {
            foreach (var (month, players) in months.OrderBy(m => m.Key))
            {
                if (month.AddMonths(1) <= start) continue;
                foreach (var id in players)
                {
                    if (!seen.TryGetValue(id, out var own)) seen[id] = own = new();
                    if (!own.Contains((month, true))) own.Add((month, here)); // Someone in both line-ups moved in that month.
                }
            }
        }

        IEnumerable<Stay> In(Part part, DataPlayer player, bool isLast)
        {
            // Without an academy or a club above it, someone who was here at the first move was here from the start.
            var sinceStart = part.Begin == null && other == null && part.End == team.Id;
            var (begins, ends) = (part.Begin == team.Id || sinceStart, part.End == team.Id);
            var points = new List<(DateTime Start, DateTime End, bool Here, bool IsMonth)>();
            if (begins) points.Add((part.From, part.From, true, false));
            foreach (var (month, here) in part.Seen.OrderBy(s => s.Month))
            {
                var last = month.AddMonths(1).AddDays(-1);
                points.Add((Within(month), Within(last), here, true));
            }
            if (ends) points.Add((part.To, part.To, true, false));
            var whole = begins && ends && points.All(p => p.Here);

            for (var i = 0; i < points.Count; i++)
            {
                if (!points[i].Here) continue;
                var first = i;
                while (i + 1 < points.Count && points[i + 1].Here && (whole || !IsGap(points[i], points[i + 1]))) i++;
                yield return new(player,
                    points[first].Start, first == 0 && begins ? sinceStart ? Edge.CareerStart : Edge.Day : points[first].IsMonth ? Edge.Month : Edge.Unknown,
                    points[i].End, i == points.Count - 1 && ends ? Edge.Day : points[i].IsMonth ? Edge.Month : Edge.Unknown,
                    part.LoanFrom, isLast && i == points.Count - 1 && ends);
            }

            DateTime Within(DateTime day) => day < part.From ? part.From : day > part.To ? part.To : day;
        }

        // Three line-ups in a row without someone: nothing says that they were still there.
        bool IsGap((DateTime Start, DateTime End, bool Here, bool IsMonth) one, (DateTime Start, DateTime End, bool Here, bool IsMonth) next) =>
            one.IsMonth && next.IsMonth && lineUps.Keys.Count(month => month > one.End && month.AddMonths(1) <= next.Start) >= 3;
    }

    /// <summary>Gives a month in a line-up to the part it belongs to. A tournament can also end just after someone left.</summary>
    private static void Place((DateTime Month, bool Here) month, List<Part> parts, string team)
    {
        bool Fits(Part part) => part.Begin == team || part.End == team;
        var during = parts.Where(p => p.From < month.Month.AddMonths(1) && p.To >= month.Month).ToList();
        var part = during.FirstOrDefault(Fits)
            ?? parts.LastOrDefault(p => p.To < month.Month && p.To >= month.Month.AddMonths(-1) && Fits(p))
            ?? during.LastOrDefault();
        part?.Seen.Add(month);
    }

    private static List<Part> Parts(DataPlayer player, DateTime start, DateTime today)
    {
        var moves = Moves(player).Where(m => m.Day >= start && m.Day <= today && m.From != m.To).OrderBy(m => m.Day).ToList();
        var parts = new List<Part> { new() { From = start } };
        while (moves.Count > 0)
        {
            var now = parts[^1];
            // Several on one day go in the order in which each starts where the one before ended.
            var move = moves.Where(m => m.Day == moves[0].Day).OrderBy(m => m.From == now.Begin ? 0 : 1).ThenBy(m => m.To == "" ? 0 : 1).First();
            moves.Remove(move);
            if (now.LoanFrom != null && now.LoanFrom == move.From && now.Begin == move.To) continue; // Bought after a loan, so they stayed.
            now.To = move.Day;
            now.End = now.Begin == "" ? "" : now.LoanClub != null && now.LoanClub == move.From ? now.Begin : move.From;
            parts.Add(new() { From = move.Day, Begin = move.To, LoanFrom = move.IsLoan ? move.From : null, LoanClub = move.LoanClub });
        }
        (parts[^1].To, parts[^1].End) = (today, player.TeamId ?? "");
        return parts;
    }

    private static IEnumerable<Move> Moves(DataPlayer player)
    {
        if (player.Contract is not { } contract) yield break;
        foreach (var offer in contract.History.Snapshot())
        {
            var loan = offer.TypeContract == TypeContract.LOAN;
            yield return new(Day(offer.TransferDate), offer.TeamOutput ?? "", (offer.ToAcademy ? MemberContract.ResolveDestinationTeamId(offer) : offer.TeamInput) ?? "",
                loan, loan && offer.ToAcademy ? offer.TeamInput : null);
        }
        foreach (var offer in contract.Departures.Snapshot()) yield return new(Day(offer.TransferDate), offer.TeamOutput ?? "", "", false, null);
    }

    /// <summary>Maps in tournaments during a stay, or null if the seasons that have been read don't say.</summary>
    private static int? Maps(Stay stay, IEnumerable<Stay> all, string team, HashSet<int> years)
    {
        if (stay.From is Edge.Month or Edge.Unknown || stay.To != Edge.Day) return null;
        var maps = 0;
        for (var year = stay.Start.Year; year <= stay.End.Year; year++)
        {
            // A season is one number, so it can't be split between two stays or two teams.
            if (!years.Contains(year) || all.Any(s => s != stay && s.Start.Year <= year && s.End.Year >= year)) return null;
            if (Seasons.Of(stay.Player.Id, year) is not { } season || !season.Teams.Contains(team)) continue;
            if (season.Teams.Count > 1) return null;
            maps += season.All.Maps;
        }
        return maps;
    }

    private static string Tip(Stay stay, int? maps)
    {
        var lines = new List<string>
        {
            stay.Player.Nick,
            T("From:") + " " + stay.From switch
            {
                Edge.Day => T($"{stay.Start:d MMMM yyyy}"),
                Edge.Month => T($"not known, in the line-up in {stay.Start:MMMM yyyy}"),
                Edge.CareerStart => T("before the career"),
                _ => T("not known"),
            },
            T("To:") + " " + stay.To switch
            {
                _ when stay.IsNow => T("today"),
                Edge.Day => T($"{stay.End:d MMMM yyyy}"),
                Edge.Month => T($"not known, in the line-up in {stay.End:MMMM yyyy}"),
                _ => T("not known"),
            },
        };
        if (stay.From != Edge.Unknown && stay.To != Edge.Unknown) lines.Add(stay.From == Edge.Day && stay.To == Edge.Day ? Length(stay.Start, stay.End) : T($"at least {Length(stay.Start, stay.End)}"));
        if (stay.LoanFrom != null && DataTeams.Get(stay.LoanFrom)?.Name is { Length: > 0 } club) lines.Add(T($"Came on loan from {club}"));
        if (maps is { } played) lines.Add(T(played, "1 map in tournaments", $"{played} maps in tournaments"));
        return string.Join("\n", lines);
    }

    private static string Length(DateTime from, DateTime to)
    {
        var months = (to.Year - from.Year) * 12 + to.Month - from.Month - (to.Day < from.Day ? 1 : 0);
        if (months < 1) return Days(Math.Max(1, (to - from).Days));
        var (years, rest) = (months / 12, months % 12);
        return years == 0 ? Months(rest) : rest == 0 ? ErsHistory.Years(years) : $"{ErsHistory.Years(years)}, {Months(rest)}";

        static string Days(int days) => T(days, "1 day", $"{days} days");
        static string Months(int months) => T(months, "1 month", $"{months} months");
    }
}
