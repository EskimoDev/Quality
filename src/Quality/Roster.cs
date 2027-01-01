using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>
/// Who was in a team and when. The game notes the day of every move between clubs, but not a move between a club and its academy. Those are
/// noted by <see cref="SquadMoves"/>, and for the ones it missed there are only the monthly line-ups.
/// </summary>
internal static class Roster
{
    private const int Most = 20;

    /// <summary>How well one end of a stay is known.</summary>
    private enum Edge { Day, Month, CareerStart, Unknown }

    /// <param name="Came">It began with a move from the academy, or for an academy from the first team.</param>
    /// <param name="Went">It ended with a move there.</param>
    private sealed record Stay(DataPlayer Player, DateTime Start, Edge From, DateTime End, Edge To, string? LoanFrom, bool IsNow, bool Came, bool Went);

    /// <summary>A part of a stay in the five or on the bench, or null for months nothing is known about.</summary>
    private sealed record Stretch(DateTime Start, DateTime End, bool? InFive);

    /// <summary>In place of a team's id, for an academy that is gone.</summary>
    internal const string Unknown = "?";

    /// <param name="To">The new team, or empty for someone who left without one.</param>
    /// <param name="Club">For a move to an academy, its club. The game names that one when a loan ends.</param>
    /// <param name="Price">The fee. When a loan ends early, it is what that costs.</param>
    /// <param name="Noted">Between a club and its academy, as Quality saw it.</param>
    private sealed record Move(DateTime Day, string From, string To, bool IsLoan, string? Club, int Price, bool Noted = false);

    /// <summary>The time between two moves, with the team at both ends. They differ if something in between wasn't noted.</summary>
    internal sealed class Part
    {
        internal DateTime From, To;
        internal string? Begin, End; // Without a beginning, it is the start of the career.
        internal string? LoanFrom, Club;
        internal int Price; // Of the move at the beginning.
        internal (DateTime Day, int Price)? Bought; // By the club they were on loan at.
        internal readonly List<(DateTime Month, bool Here)> Seen = new();

        internal void Close(DateTime day, string team)
        {
            (To, End) = (day, team);
            // The club can have another academy by now, or none. The team they left says which one they joined.
            if (Club != null && team != "" && team != Club) Begin = team;
        }
    }

    internal static void Draw(Panel panel, DataTeam team, bool all, Action refresh, Action showAll)
    {
        SquadMoves.Look(); // So that a move made today shows at once.
        var (start, today) = (Day(GlobalValues.StartGameDate), Day(GlobalValues.CurrentDate));
        var other = team.IsAcademy ? DataTeam.ResolveOwningClub(team) : team.GetAcademyTeam();
        if (other?.Id == team.Id) other = null;
        var otherName = other == null ? "" : team.IsAcademy ? T("In the first team") : T("In the academy");
        var lineUps = Rankings.LineUps(team);
        var (stays, there) = Stays(team, other, lineUps, start, today);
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
        var five = team.GetMainSquadPlayers().Snapshot().Select(p => p.Id).ToHashSet();
        var unsure = false;
        var rows = shown.Select(own =>
        {
            var player = own.First().Player;
            return new TimelineRow(Cell.Player(player.Id), player.Nick, own.Select(stay =>
            {
                var stretches = Stretches(stay, lineUps, five.Contains(player.Id));
                unsure |= stretches.Any(s => s.InFive == null && s.End >= from);
                return new TimelineBar(stay.Start, stay.End)
                {
                    OpenStart = stay.From != Edge.Day, OpenEnd = stay.To != Edge.Day, Faint = stay.From == Edge.Month || stay.To == Edge.Month,
                    // On the first of a month, today has no length yet. A bench that ended then leaves it a day, so that it is drawn.
                    Thin = stretches.Where(s => s.InFive == false).Select(s => (s.Start, s.End < stay.End || s == stretches[^1] ? s.End : s.End.AddDays(-1))).ToList(),
                    Tip = Tip(stay, team.IsAcademy, stretches, Maps(stay, own, team.Id, years)),
                };
            }).Concat(there[player.Id].Select(stay => new TimelineBar(stay.Start, stay.End) // Last, so that a short one is on top.
            {
                Other = true, OpenStart = stay.From != Edge.Day, OpenEnd = stay.To != Edge.Day, Faint = stay.From == Edge.Month || stay.To == Edge.Month,
                Tip = string.Join("\n", player.Nick, otherName, FromText(stay), ToText(stay)),
            })).ToList()) { OnClick = () => GamePages.OpenPlayer(player) };
        }).ToList();
        // Without any line-ups nobody is known to have been in the five, so there is nothing to explain about that.
        var legend = lineUps.Count == 0 ? new TimelineLegend()
            : new TimelineLegend(unsure ? T("In the five, or not known") : T("In the five"), T("On the bench"), T("Only known to the month"));
        panel.Timeline(rows, from, today, legend with { Other = otherName });
        if (shown.Count < players.Count) panel.Button(T($"Show all {players.Count}"), showAll);
        if (shown.Any(own => own.Concat(there[own.Key]).Any(s => s.End >= from && (s.From != Edge.Day || s.To != Edge.Day))))
            panel.Note(T("A bar that fades out has a start or end that isn't known or was before the career, and a paler bar comes from the monthly line-ups, so it is only right to the month."));
        var since = Notes.Kept.Value.Squads.Since;
        if (other != null && since != default) panel.Note(T($"The game doesn't note moves between a team and its academy. Quality notes them from {since:d MMMM yyyy} on."));
    }

    private static DateTime Day(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;

    /// <param name="other">The academy, or for an academy the first team.</param>
    /// <returns>The stays in the team, and by player the time those players spent in the other one.</returns>
    private static (List<Stay> Here, ILookup<string, Stay> There) Stays(DataTeam team, DataTeam? other, IReadOnlyDictionary<DateTime, IReadOnlyList<string>> lineUps,
        DateTime start, DateTime today)
    {
        var otherLineUps = other == null ? null : Rankings.LineUps(other);
        var noted = Notes.Kept.Value.Squads.Moves.ToLookup(m => m.Player);
        var seen = new Dictionary<string, List<(DateTime Month, bool Here)>>();
        Note(lineUps, true);
        if (otherLineUps != null) Note(otherLineUps, false);

        var stays = new List<Stay>();
        var there = new List<Stay>();
        foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot())
        {
            if (string.IsNullOrEmpty(player.Nick)) continue;
            var parts = Parts(player, start, today, noted[player.Id]);
            foreach (var month in seen.GetValueOrDefault(player.Id) ?? new()) Place(month, parts, month.Here ? team.Id : other!.Id);
            var own = Enumerable.Range(0, parts.Count).SelectMany(i => In(parts, i, player, true)).ToList();
            stays.AddRange(own);
            if (other == null || own.Count == 0) continue;
            // Without a day for the move over there, it was some time after the stay here before it.
            there.AddRange(Enumerable.Range(0, parts.Count).SelectMany(i => In(parts, i, player, false))
                .Select(s => s.From != Edge.Unknown ? s : s with { Start = own.Where(o => o.End < s.Start).Select(o => o.End).DefaultIfEmpty(s.Start).Max() }));
        }
        return (stays, there.ToLookup(s => s.Player.Id));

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

        // The stays in the team, or with ours false in the other one.
        IEnumerable<Stay> In(List<Part> parts, int index, DataPlayer player, bool ours)
        {
            var part = parts[index];
            var (id, sibling) = ours ? (team.Id, other?.Id) : (other!.Id, team.Id);
            var months = ours ? lineUps : otherLineUps!;
            // Without an academy or a club above it, someone who was here at the first move was here from the start. With one, the
            // line-up of the career's first month has to say so.
            var inFirstMonth = part.Seen.Contains((new DateTime(start.Year, start.Month, 1), ours));
            var sinceStart = part.Begin == null && (part.End == id ? other == null || inFirstMonth : inFirstMonth && part.End == sibling);
            var (begins, ends) = (part.Begin == id || sinceStart, part.End == id);
            var points = new List<(DateTime Start, DateTime End, bool Here, bool IsMonth)>();
            if (begins) points.Add((part.From, part.From, true, false));
            foreach (var (month, here) in part.Seen.OrderBy(s => s.Month))
            {
                var last = month.AddMonths(1).AddDays(-1);
                points.Add((Within(month), Within(last), here == ours, true));
            }
            if (ends) points.Add((part.To, part.To, true, false));
            var whole = begins && ends && points.All(p => p.Here);
            var (firstHere, lastHere) = (points.FindIndex(p => p.Here), points.FindLastIndex(p => p.Here));

            for (var i = 0; i < points.Count; i++)
            {
                if (!points[i].Here) continue;
                var first = i;
                while (i + 1 < points.Count && points[i + 1].Here && (whole || !IsGap(points[i], points[i + 1], months))) i++;
                var (fromMove, toMove) = (first == 0 && begins, i == points.Count - 1 && ends);
                // With a day for the move, the parts around it say where from or to. Without one, the team or line-up next to the stay does.
                var came = sibling != null && (fromMove ? !sinceStart && index > 0 && parts[index - 1].End == sibling
                    : first > 0 && !points[first - 1].Here || first == firstHere && part.Begin == sibling);
                var went = sibling != null && (toMove ? index < parts.Count - 1 && parts[index + 1].Begin == sibling
                    : i + 1 < points.Count && !points[i + 1].Here || i == lastHere && part.End == sibling);
                yield return new(player,
                    points[first].Start, fromMove ? sinceStart ? Edge.CareerStart : Edge.Day : points[first].IsMonth ? Edge.Month : Edge.Unknown,
                    points[i].End, toMove ? Edge.Day : points[i].IsMonth ? Edge.Month : Edge.Unknown,
                    part.LoanFrom, index == parts.Count - 1 && toMove, came, went);
            }

            DateTime Within(DateTime day) => day < part.From ? part.From : day > part.To ? part.To : day;
        }

        // Three line-ups in a row without someone: nothing says that they were still there.
        bool IsGap((DateTime Start, DateTime End, bool Here, bool IsMonth) one, (DateTime Start, DateTime End, bool Here, bool IsMonth) next,
            IReadOnlyDictionary<DateTime, IReadOnlyList<string>> months) =>
            one.IsMonth && next.IsMonth && months.Keys.Count(month => month > one.End && month.AddMonths(1) <= next.Start) >= 3;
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

    /// <param name="noted">The player's moves between a club and its academy. Without them the parts are the game's contract moves alone.</param>
    internal static List<Part> Parts(DataPlayer player, DateTime start, DateTime today, IEnumerable<SquadMove>? noted = null)
    {
        var all = Moves(player);
        if (noted != null) all = all.Concat(noted.Select(m => new Move(m.Day, m.From, m.To, false, null, 0, true)));
        var moves = all.Where(m => m.Day >= start && m.Day <= today && m.From != m.To).OrderBy(m => m.Day).ToList();
        var parts = new List<Part> { new() { From = start } };
        while (moves.Count > 0)
        {
            var now = parts[^1];
            // Several on one day go in the order in which each starts where the one before ended.
            // A move between a club and its academy comes after the contract move that brought them there, and before any other that day.
            var sameDay = moves.Where(m => m.Day == moves[0].Day).ToList();
            var inside = sameDay.Where(m => m.Noted).Select(m => m.From).ToList();
            var move = sameDay.OrderBy(m => inside.Count == 0 ? 0 : m.Noted ? 1 : inside.Contains(m.To) ? 0 : 2)
                .ThenBy(m => m.From == now.Begin ? 0 : 1).ThenBy(m => m.To == "" ? 0 : 1).First();
            moves.Remove(move);
            if (move.Noted)
            {
                now.Close(move.Day, move.From);
                // A loan goes on in the other team. The game names the club when it ends.
                parts.Add(new() { From = move.Day, Begin = move.To, LoanFrom = now.LoanFrom, Club = now.LoanFrom == null ? null : now.Club ?? move.From });
                continue;
            }
            if (now.LoanFrom != null && now.LoanFrom == move.From && now.Begin == move.To) // Bought after a loan, so they stayed.
            {
                now.Bought ??= (move.Day, move.Price);
                continue;
            }
            now.Close(move.Day, now.Begin == "" ? "" : now.LoanFrom != null && now.Club != null && now.Club == move.From ? now.Begin! : move.From);
            parts.Add(new() { From = move.Day, Begin = move.To, LoanFrom = move.IsLoan ? move.From : null, Club = move.Club, Price = move.Price });
        }
        parts[^1].Close(today, player.TeamId ?? "");
        return parts;
    }

    /// <summary>Every contract and noted move up to a day, the newest first. On one day a noted move is the last, and leaving a club the first.</summary>
    internal static IEnumerable<(DateTime Day, string From, string To)> Steps(DataPlayer player, DateTime today, IEnumerable<SquadMove> noted) =>
        Moves(player).Concat(noted.Where(m => m.Player == player.Id).Select(m => new Move(m.Day, m.From, m.To, false, null, 0, true)))
            .Where(m => m.Day <= today).Reverse().OrderByDescending(m => m.Day).ThenBy(m => m.Noted ? 0 : m.To == "" ? 2 : 1).Select(m => (m.Day, m.From, m.To));

    private static IEnumerable<Move> Moves(DataPlayer player)
    {
        if (player.Contract is not { } contract) yield break;
        foreach (var offer in contract.History.Snapshot())
        {
            var to = offer.ToAcademy ? MemberContract.ResolveDestinationTeamId(offer) : offer.TeamInput;
            // Without an academy, the game answers with the club itself.
            if (offer.ToAcademy && to == offer.TeamInput) to = Unknown;
            yield return new(Day(offer.TransferDate), offer.TeamOutput ?? "", to ?? "", offer.TypeContract == TypeContract.LOAN, offer.ToAcademy ? offer.TeamInput : null, offer.TransferPrice);
        }
        foreach (var offer in contract.Departures.Snapshot()) yield return new(Day(offer.TransferDate), offer.TeamOutput ?? "", "", false, null, 0);
    }

    /// <summary>When someone was in the five during a stay, by the line-up of each month and today's. Empty if there is nothing to go by.</summary>
    private static List<Stretch> Stretches(Stay stay, IReadOnlyDictionary<DateTime, IReadOnlyList<string>> lineUps, bool inFiveNow)
    {
        var stretches = new List<Stretch>();
        // Someone who is only known from line-ups was in the five by definition.
        if (lineUps.Count == 0 || stay.From == Edge.Month && stay.To == Edge.Month) return stretches;

        var months = new List<Stretch>();
        for (var month = new DateTime(stay.Start.Year, stay.Start.Month, 1); month < stay.End || month == stay.End && stay.IsNow; month = month.AddMonths(1))
        {
            var next = month.AddMonths(1);
            bool? inFive = lineUps.TryGetValue(month, out var players) ? players.Contains(stay.Player.Id) : null;
            // In the month they came or left, the tournament can have been without them for that reason.
            if (inFive == false && (stay.From != Edge.CareerStart && stay.Start > month || stay.End < next.AddDays(-1))) inFive = null;
            if (stay.IsNow && next > stay.End) inFive = inFiveNow;
            months.Add(new(stay.Start > month ? stay.Start : month, stay.End < next ? stay.End : next, inFive));
        }

        // One or two months without a line-up go with the months around them, if those agree.
        for (var i = 1; i < months.Count; i++)
        {
            if (months[i].InFive != null || months[i - 1].InFive is not { } before) continue;
            var after = months.FindIndex(i, m => m.InFive != null);
            if (after < 0 || after - i > 2 || months[after].InFive != before) continue;
            for (; i < after; i++) months[i] = months[i] with { InFive = before };
        }

        foreach (var month in months)
            if (stretches.Count > 0 && stretches[^1].InFive == month.InFive) stretches[^1] = stretches[^1] with { End = month.End };
            else stretches.Add(month);
        return stretches;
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

    private static string FromText(Stay stay) => T("From:") + " " + stay.From switch
    {
        Edge.Day => T($"{stay.Start:d MMMM yyyy}"),
        Edge.Month => T($"not known, in the line-up in {stay.Start:MMMM yyyy}"),
        Edge.CareerStart => T("before the career"),
        _ => T("not known"),
    };

    private static string ToText(Stay stay) => T("To:") + " " + stay.To switch
    {
        _ when stay.IsNow => T("today"),
        Edge.Day => T($"{stay.End:d MMMM yyyy}"),
        Edge.Month => T($"not known, in the line-up in {stay.End:MMMM yyyy}"),
        _ => T("not known"),
    };

    private static string Tip(Stay stay, bool isAcademy, List<Stretch> stretches, int? maps)
    {
        var lines = new List<string> { stay.Player.Nick, FromText(stay), ToText(stay) };
        if (stay.From != Edge.Unknown && stay.To != Edge.Unknown) lines.Add(stay.From == Edge.Day && stay.To == Edge.Day ? Length(stay.Start, stay.End) : T($"at least {Length(stay.Start, stay.End)}"));
        if (Time(false) is { } bench)
        {
            if (Time(true) is { } five) lines.Add(T($"In the five: {five}"));
            lines.Add(T($"On the bench: {bench}"));
            if (Time(null) is { } unknown) lines.Add(T($"Not known: {unknown}"));
        }
        if (stay.Came) lines.Add(isAcademy ? T("Came from the first team") : T("Came from the academy"));
        if (stay.Went) lines.Add(isAcademy ? T("Moved to the first team") : T("Moved to the academy"));
        if (stay.LoanFrom != null && DataTeams.Get(stay.LoanFrom)?.Name is { Length: > 0 } club) lines.Add(T($"Came on loan from {club}"));
        if (maps is { } played) lines.Add(T(played, "1 map in tournaments", $"{played} maps in tournaments"));
        return string.Join("\n", lines);

        // All stretches of one kind together, or null if there are none.
        string? Time(bool? inFive)
        {
            var spans = stretches.Where(s => s.InFive == inFive).Select(s => Span(s.Start, s.End)).ToList();
            var (months, days) = (spans.Sum(s => s.Months), spans.Sum(s => s.Days));
            return months + days == 0 ? null : Length(months + days / 30, days % 30);
        }
    }

    private static (int Months, int Days) Span(DateTime from, DateTime to)
    {
        var months = (to.Year - from.Year) * 12 + to.Month - from.Month - (to.Day < from.Day ? 1 : 0);
        return (months, (to - from.AddMonths(months)).Days);
    }

    private static string Length(DateTime from, DateTime to)
    {
        var (months, days) = Span(from, to);
        return Length(months, days);
    }

    private static string Length(int months, int days)
    {
        if (months < 1) return Days(Math.Max(1, days));
        var (years, rest) = (months / 12, months % 12);
        return years == 0 ? Months(rest) : rest == 0 ? ErsHistory.Years(years) : $"{ErsHistory.Years(years)}, {Months(rest)}";

        static string Days(int days) => T(days, "1 day", $"{days} days");
        static string Months(int months) => T(months, "1 month", $"{months} months");
    }
}
