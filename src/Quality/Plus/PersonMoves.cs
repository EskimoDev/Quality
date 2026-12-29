using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PersonCharacter
{
    private const string MoveName = "Moves";

    private enum MoveCause { Titles, Overtaken, Later }

    private sealed class Move : Unread
    {
        public string Person { get; set; } = "";
        public PersonTrait Trait { get; set; }
        public int From { get; set; }
        public int To { get; set; }
        public int Day { get; set; }
        public MoveCause Cause { get; set; }
        public string Mate { get; set; } = "";
        public int Since { get; set; }

        internal bool Valid(int day)
        {
            if (string.IsNullOrWhiteSpace(Person) || Day <= 0 || Day > day || !IsVoice(From) || !IsVoice(To)) return false;
            if (Cause == MoveCause.Titles) return Mate == "" && Since == 0
                && (Trait == PersonTrait.Aim && To == From + Step || Trait == PersonTrait.Roots && To == From - Step);
            return !string.IsNullOrWhiteSpace(Mate) && Mate != Person && Since > Year && Since <= LookMonth(Date(Day))
                && (Cause == MoveCause.Overtaken && Trait == PersonTrait.Voice && To == From + Step
                    || Cause == MoveCause.Later && Trait == PersonTrait.Aim && From == 1 && To == 0);
        }
    }

    private sealed class MoveSection : PartSection
    {
        public int Judged { get; set; }
        public List<Move> List { get; set; } = new();

        protected override bool Fits(int today)
        {
            if (!base.Fits(today) || Judged < 0 || Judged > LookMonth(Date(Day)) || List == null) return false;
            var last = new Dictionary<string, Move>();
            var answers = new Dictionary<(string, PersonTrait), int>();
            foreach (var move in List)
            {
                if (move == null || !move.Valid(Day)
                    || last.TryGetValue(move.Person, out var before) && Date(before.Day).AddMonths(Year) > Date(move.Day)
                    || answers.TryGetValue((move.Person, move.Trait), out var answer) && answer != move.From) return false;
                last[move.Person] = move;
                answers[(move.Person, move.Trait)] = move.To;
            }
            return true;
        }

        // History stays. A look already in the file at the update or after a gap is not a new look.
        // Resume runs before Current is set and before CountMonth writes a pending look.
        internal override void Resume(Passed passed, int days)
        {
            var month = LookMonth(Date(Today));
            Judged = Data.Value.Book?.Sections?.Facts is { } facts && facts.Club == GlobalValues.TeamId
                && facts.Monthly.ContainsKey(month) ? month : 0;
        }
    }

    private static int LookMonth(DateTime day) => day.Year * Year + day.Month;

    private static void SettleMoves(Sections sections)
    {
        var moves = sections.Moves!;
        var month = LookMonth(Date(Today));
        if (moves.Judged == month || sections.Facts is not { } facts || facts.Club != moves.Club
            || !facts.Monthly.TryGetValue(month, out var look)) return;
        moves.Judged = month;
        var before = moves.List.Count;
        foreach (var id in look.Ratings.Keys)
            if (DataPlayers.Get(id) is { } player && NextMove(facts, player, false) is { } move) moves.List.Add(move);
        if (moves.List.Count != before) GameParts.Refresh();
    }

    // The hint tries the next look with one fewer result. It never writes a look or reserves a move.
    private static Move? NextMove(FactSection facts, DataPlayer player, bool hint)
    {
        var id = player.Id;
        var date = Date(Today);
        var month = LookMonth(date);
        if (!Own(player) || Neutral(id) || !facts.Monthly.TryGetValue(month, out var look) || !look.Ratings.ContainsKey(id)) return null;
        if (hint) date = date.AddDays(1 - date.Day).AddMonths(1);
        var last = LastMove(id);
        var age = player.Age;
        if (hint && LoanWatch.DateOf(player.BirthDate).AddYears(age + 1) <= date) age++;
        if (age > WinningAge && age < OvertakenAge || last != null && Date(last.Day).AddMonths(Year) > date
            || Busy(id) || Named(id) != null
            || BreakWith(id) is { } broke && IsPriced(broke)
            || player.IsIGL && Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId) is { } club && Covers(club, player)
            || DataOffers.HasActiveNegotiations(player) || DataOffers.ReturnIsUserInTransfers(player)
            || DataTalks.Promises.Snapshot().Any(p => p.AuthorId == id && p.FinishDate.Ticks >= date.Ticks)) return null;

        var aim = Trait(id, PersonTrait.Aim);
        var missing = hint ? 1 : 0;
        if (age >= OvertakenAge)
        {
            // After the Voice move it need no longer be the same leader, or even the same club.
            var later = last?.Cause == MoveCause.Overtaken;
            var mate = look.Best;
            for (var i = 0; i < BehindLooks - missing; i++)
            {
                if (!facts.Monthly.TryGetValue(month - i, out var then) || !later && then.Best != mate
                    || !then.Ratings.TryGetValue(id, out var own) || !then.Ratings.TryGetValue(then.Best, out var best)
                    || best - own < RatingGap) return null;
            }
            if (!later && !WasBest(facts, id, month + missing)) return null;
            var since = month;
            while (facts.Monthly.TryGetValue(since - 1, out var previous) && previous.Best == mate
                && previous.Ratings.ContainsKey(id)) since--;
            var voice = Trait(id, PersonTrait.Voice);
            if (!later && voice < 1) return ChangeTo(MoveCause.Overtaken, PersonTrait.Voice, voice, voice + Step, mate, since);
            return aim == 1 ? ChangeTo(MoveCause.Later, PersonTrait.Aim, aim, 0, mate, since) : null;
        }

        // The anniversary itself counts, but a title already used on that day cannot count twice.
        var first = (int)(date.AddMonths(-Year).Ticks / TimeSpan.TicksPerDay);
        var titles = facts.Titles.Count(t => t.Player == id && t.Day >= first && t.Day <= Today && t.Day > (last?.Day ?? 0));
        if (look.Best != id && !hint) return null;
        if (titles < WinningTitles - (look.Best == id ? missing : 0)) return null;
        if (aim < 1) return ChangeTo(MoveCause.Titles, PersonTrait.Aim, aim, aim + Step);
        var roots = Trait(id, PersonTrait.Roots);
        return roots > -1 ? ChangeTo(MoveCause.Titles, PersonTrait.Roots, roots, roots - Step) : null;

        Move ChangeTo(MoveCause cause, PersonTrait trait, int from, int to, string mate = "", int since = 0) =>
            new() { Person = id, Day = (int)(date.Ticks / TimeSpan.TicksPerDay), Cause = cause, Trait = trait, From = from, To = to, Mate = mate, Since = since };
    }

    private static bool WasBest(FactSection facts, string id, int month)
    {
        var run = 0;
        for (var i = 1; i < KeptMonths; i++)
        {
            var look = facts.Monthly.GetValueOrDefault(month - i);
            run = look?.Best == id && look.Ratings.ContainsKey(id) ? run + 1 : 0;
            if (run >= BestLooks) return true;
        }
        return false;
    }

    private static bool MoveBusy(string id) => false;

    private static IEnumerable<Question> MoveQuestions() => Array.Empty<Question>();

    internal static List<(string What, string When)> MoveLines(string id)
    {
        lock (Gate)
        {
            var lines = new List<(string What, string When)>();
            if (!ShowWords(id) || Current?.Sections?.Moves is not { } moves) return lines;
            foreach (var move in moves.List.Where(m => m.Person == id).Reverse())
                if (MoveEvent(move) is { } what) lines.Add((what, T($"{Date(move.Day):d MMMM yyyy}")));
            return lines;
        }
    }

    private static string? MoveEvent(Move move)
    {
        if (move.Cause == MoveCause.Titles) return T("Two titles in 12 months");
        if (!Visible(move.Mate) || DataPlayers.Get(move.Mate) is not { } mate) return null;
        var since = new DateTime((move.Since - 1) / Year, (move.Since - 1) % Year + 1, 1);
        return T($"{mate.Nick} has the highest rating in the five since {since:MMMM yyyy}");
    }

    private static Move? LastMove(string id) => Current?.Sections?.Moves?.List.FindLast(m => m.Person == id);

    // A look changes tomorrow's answers. Even a finding made on the day of the look keeps today's.
    internal static int TraitOn(string id, PersonTrait trait, int day)
    {
        lock (Gate)
        {
            if (Row(id) is not { } row || _open!.Neutral.Contains(id)) return 0;
            var i = (int)trait;
            var answer = (row[Blocked] & (1 << i)) == 0 ? Math.Sign(row[i]) : 0;
            if (trait != PersonTrait.Word && _open.Sections?.Moves is { } moves)
                foreach (var move in moves.List)
                    if (move.Person == id && move.Trait == trait && move.Day < day)
                        answer = Math.Clamp(answer + move.To - move.From, -1, 1);
            return answer;
        }
    }

    internal static bool IsOutdated(string id, PersonTrait trait)
    {
        lock (Gate) return Known(id, trait) is { } date && IsOutdated(id, trait, (int)(date.Ticks / TimeSpan.TicksPerDay));
    }

    internal static bool IsOutdated(string id, PersonTrait trait, int day)
    {
        // A fresh answer can still be used today, even if tomorrow's will differ.
        lock (Gate) return Has(id) && !Neutral(id) && day < Today
            && Current?.Sections?.Moves?.List.Exists(m => m.Person == id && m.Trait == trait && m.Day >= day) == true;
    }

    private static string? AboutToChange(string id) => AskPart<string?>(MoveName, () =>
    {
        if (!ShowWords(id) || Current?.Sections?.Facts is not { } facts || facts.Club != GlobalValues.TeamId
            || DataPlayers.Get(id) is not { } player || !Starts(player) || NextMove(facts, player, true) is not { } move
            || MoveEvent(move) is not { } what) return null;
        return T($"{player.Nick} may be about to change: {what}.");
    });
}
