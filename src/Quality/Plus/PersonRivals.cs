using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

/// <summary>
/// Players who become rivals after defeats, over one place, after a change of IGL or in big finals, at every club. The points come from the same weekly
/// look at the game's results as the friendships. The letters are in PersonRivalMail.
/// </summary>
internal static partial class PersonCharacter
{
    private const string RivalName = "Rivals";

    /// <summary>What counts most comes last.</summary>
    private enum RivalCause { None, Defeats, Place, Role, Finals }

    // A grudge is a row of numbers, like a bond. Loser is 1 or 2: who of the two in the key lost the last finals, as many in a row as Finals says.
    private const int GrudgePoints = 0, GrudgeRise = 1, GrudgeCause = 2, GrudgeFinals = 3, GrudgeLoser = 4, GrudgeTalk = 5, GrudgeLength = 6;

    /// <summary>What one weekly count found for the rivals. It is used up the same morning and never saved.</summary>
    private sealed class RivalCount
    {
        internal readonly List<StandingsMatch> Matches = new(), Finals = new();
        /// <summary>The tournaments that ended, and whether each was a Major or of tier 1.</summary>
        internal readonly Dictionary<string, bool> Ended = new();
    }

    private sealed class Feud : Pair
    {
        /// <summary>Rival or Nemesis, and the first day of that.</summary>
        public Feeling Level { get; set; } = Feeling.Rival;
        public int Since { get; set; }
        /// <summary>Named with the cheat.</summary>
        public bool Chosen { get; set; }
        /// <summary>The day a defeat last cost the two a step, or 0. Written down before the step.</summary>
        public int LastCost { get; set; }
        /// <summary>The day of the letter about the present level, or 0.</summary>
        public int Told { get; set; }

        internal bool Valid(int today) => HasBoth && Level is Feeling.Rival or Feeling.Nemesis && Since > 0 && Since <= today
            && LastCost >= 0 && LastCost <= today && Told >= 0 && Told <= today;
    }

    private sealed class RivalSection : StepSection
    {
        /// <summary>The first day whose results aren't counted yet, or 0 before the first one. Nothing from before the switch went on is judged.</summary>
        public int From { get; set; }
        /// <summary>By both ids: points, day of the last rise, its cause, finals lost in a row, who lost them, and the day you talked to both.</summary>
        public Dictionary<string, int[]> Grudges { get; set; } = new();
        public List<Feud> Feuds { get; set; } = new();
        /// <summary>Pairs that were removed with the cheat. They don't come back by themselves.</summary>
        public HashSet<string> Removed { get; set; } = new();
        /// <summary>The latest letter about new rivals.</summary>
        public RivalNews? News { get; set; }
        public List<Demand> Demands { get; set; } = new();
        /// <summary>The day of the last demand, by club.</summary>
        public Dictionary<string, int> ClubDemands { get; set; } = new();

        internal RivalCount? Count;
        private readonly PairIndex<Feud> _index = new();

        /// <summary>The rivals of this player. Call <see cref="Changed"/> after adding, removing or changing the level of one.</summary>
        internal IReadOnlyList<Feud> Of(string id) => _index.Of(Feuds, id);

        internal void Changed() => _index.Clear();

        internal void Remove(Feud feud)
        {
            Feuds.Remove(feud);
            Changed();
        }

        protected override bool Fits(int today) => base.Fits(today) && From >= 0 && From <= today && Removed != null
            && Grudges != null && Grudges.All(g => g.Key.Split('|').Length == 2 && g.Value is { Length: GrudgeLength } n && n.All(v => v >= 0) && n[GrudgePoints] <= MostGrudge
                && n[GrudgeRise] <= today && n[GrudgeTalk] <= today && n[GrudgeCause] <= (int)RivalCause.Finals && n[GrudgeLoser] <= 2)
            // How many rivals somebody may have is a rule for new ones only.
            && Feuds != null && Feuds.All(f => f?.Valid(today) == true && Grudges.ContainsKey(f.Key)) && UniqueIds(Feuds.Select(f => f.Key))
            && (News == null || News.Subject != null && News.SentTicks >= 0)
            && Demands != null && Demands.All(d => d?.Valid(today) == true) && UniqueIds(Demands.Select(d => d.Id)) && Demands.Count(d => d.Waits) <= 1
            && ClubDemands != null && ClubDemands.Values.All(d => d > 0 && d <= today);

        internal override void Resume(Passed passed, int days)
        {
            if (passed == Passed.Pause)
            {
                if (days > 0) Rest(days);
                return;
            }
            if (From > 0) From = Today;
            foreach (var row in Demands.Where(d => d.Waits)) row.State = DemandState.Over;
            if (Club == GlobalValues.TeamId) return;
            // Points and levels follow the players. Letters and costs belong to the club.
            Demands.Clear();
            News = null;
            foreach (var feud in Feuds) (feud.Told, feud.LastCost) = (0, 0);
        }

        /// <summary>Days that don't count. Nothing cools off in them either.</summary>
        internal void Rest(int days)
        {
            if (From > 0) From = Today;
            foreach (var grudge in Grudges.Values.Where(g => g[GrudgeRise] > 0)) grudge[GrudgeRise] += days;
            foreach (var feud in Feuds.Where(f => f.LastCost > 0)) feud.LastCost += days;
            foreach (var row in Demands.Where(d => d.Waits)) row.Until += days;
        }
    }

    /// <summary>Off, only this part rests.</summary>
    private static bool RivalsActive => PersonSettings.Rivals.Value;

    private static IReadOnlyList<Feud> FeudsOf(string id) => RivalsActive ? AskPart(RivalName, () => Current!.Sections!.Rivals!.Of(id)) ?? Array.Empty<Feud>() : Array.Empty<Feud>();

    /// <summary>Rival or Nemesis, or None.</summary>
    private static Feeling FeudWith(string id, string other) => FeudsOf(id).FirstOrDefault(f => f.Is(other))?.Level ?? Feeling.None;

    private static bool AreBothWith(Pair pair) => IsWith(DataPlayers.Get(pair.A)) && IsWith(DataPlayers.Get(pair.B));

    /// <summary>Once a day, right after the friendships.</summary>
    private static void SettleRivals(Sections sections)
    {
        var part = sections.Rivals!;
        var count = part.Count;
        part.Count = null;
        if (!RivalsActive)
        {
            foreach (var loss in part.Steps.Where(l => l.HeldUntil >= Today - 1)) loss.HeldUntil++;
            foreach (var row in part.Demands.Where(d => d.Waits)) EndDemand(row);
            part.Rest(1);
            return;
        }
        if (part.From == 0) part.From = Today;
        foreach (var feud in part.Feuds.Where(f => AreFriends(f.A, f.B)).ToList()) part.Remove(feud); // They became friends while this rested.
        if (count != null)
        {
            CountRivals(sections, part, count);
            SetLevels(part);
        }
        CostDefeat(sections, part);
        JudgeDemands(part);
        if (Cheats.Loyal) return;
        WriteRivals(part);
        StartDemand(part);
    }

    // The count

    /// <summary>Whether two players can come closer to being rivals now. Who can at all is drawn once, from the career's seed.</summary>
    private static bool MayClash(RivalSection part, string pair)
    {
        if (part.Removed.Contains(pair) || !part.Grudges.ContainsKey(pair) && Roll(Current!.Seed, $"rivals|{pair}") >= 1d / RivalOdds) return false;
        var (a, b) = BothOf(pair);
        return CanFeel(a) && CanFeel(b) && !AreFriends(a, b);
    }

    private static void CountRivals(Sections sections, RivalSection part, RivalCount count)
    {
        var from = part.From;
        part.From = Today; // Begun. An error below can lose a week, but never counts one twice.
        var weeks = Math.Max(1, (Today - from + Week - 1) / Week);
        var sums = new Dictionary<string, int[]>(); // By cause. The first one is for titles together.
        int[] In(string pair)
        {
            if (!sums.TryGetValue(pair, out var sum)) sums.Add(pair, sum = new int[(int)RivalCause.Finals + 1]);
            return sum;
        }

        // Defeats and wins together, and who has started for which team.
        var teams = new Dictionary<string, HashSet<string>>();
        foreach (var match in count.Matches)
            foreach (var won in new[] { true, false })
            {
                var side = won ? match.WinnerLineup : match.LoserLineup;
                foreach (var pair in PairsIn(side)) In(pair)[(int)RivalCause.Defeats] += won ? -WinTogether : 1;
                if ((won ? match.WinnerId : match.LoserId) is not { Length: > 0 } team) continue;
                if (!teams.TryGetValue(team, out var starters)) teams.Add(team, starters = new());
                starters.UnionWith(FiveIn(side));
            }
        foreach (var sum in sums.Values) sum[(int)RivalCause.Defeats] = Math.Min(sum[(int)RivalCause.Defeats], MostDefeats * weeks);

        // One place: both started for the team they are in, with the same role and never together.
        foreach (var (team, starters) in teams)
            foreach (var group in starters.Select(id => DataPlayers.Get(id)).Where(p => p is { Retired: false } && p.TeamId == team && p.MainRole != PlayerMainRole.None).GroupBy(p => p.MainRole))
            {
                var same = group.Select(p => p.Id).ToList();
                for (var i = 0; i < same.Count; i++)
                    for (var j = i + 1; j < same.Count; j++)
                        if (PairKey(same[i], same[j]) is var pair && !sums.ContainsKey(pair)) In(pair)[(int)RivalCause.Place] = SamePlace * weeks;
            }

        foreach (var change in sections.Change?.List ?? new())
            if (change is { Done: true, Covered: false, How: How.Without or How.Broken } && change.Day >= from && change.Day < Today)
                In(PairKey(change.Old, change.New))[(int)RivalCause.Role] += LostRole;

        var finals = new Dictionary<string, (int Lost, int Loser)>();
        foreach (var final in count.Finals.OrderBy(f => f.Date.Ticks))
        {
            foreach (var pair in PairsIn(final.WinnerLineup)) In(pair)[(int)RivalCause.None] -= TitleTogether;
            if (!count.Ended[final.TournamentId] || final.LoserId is not { Length: > 0 } second
                || DataTournaments.Get(final.TournamentId)?.FinalList.Snapshot().FirstOrDefault(f => f.Place == 2)?.TeamId != second) continue;
            foreach (var loser in FiveIn(final.LoserLineup))
                foreach (var winner in FiveIn(final.WinnerLineup))
                {
                    if (loser == winner) continue;
                    var pair = PairKey(loser, winner);
                    var who = BothOf(pair).Item1 == loser ? 1 : 2;
                    if (!finals.TryGetValue(pair, out var before) && part.Grudges.TryGetValue(pair, out var old)) before = (old[GrudgeFinals], old[GrudgeLoser]);
                    var again = before.Loser == who;
                    In(pair)[(int)RivalCause.Finals] += again ? LostAgain : LostFinal;
                    finals[pair] = (again ? before.Lost + 1 : 1, who);
                }
        }

        foreach (var pair in part.Grudges.Keys.Union(sums.Keys).ToList())
        {
            var more = sums.TryGetValue(pair, out var sum) && MayClash(part, pair) ? sum.Sum() : 0;
            if (!part.Grudges.TryGetValue(pair, out var grudge))
            {
                if (more <= 0) continue;
                part.Grudges.Add(pair, grudge = new int[GrudgeLength]);
            }
            // By the calendar, also for somebody neutral.
            var cooled = more > 0 ? 0 : Math.Max(0, Today - Math.Max(from, grudge[GrudgeRise] + CoolDays)) / Week;
            grudge[GrudgePoints] = Math.Clamp(grudge[GrudgePoints] + more - cooled, 0, MostGrudge);
            if (more > 0)
            {
                var cause = RivalCause.Defeats;
                for (var c = RivalCause.Place; c <= RivalCause.Finals; c++)
                    if (sum![(int)c] > 0 && sum[(int)c] >= sum[(int)cause]) cause = c;
                (grudge[GrudgeRise], grudge[GrudgeCause]) = (Today, (int)cause);
            }
            if (finals.TryGetValue(pair, out var last)) (grudge[GrudgeFinals], grudge[GrudgeLoser]) = last;
        }
    }

    // The levels

    private static void SetLevels(RivalSection part)
    {
        foreach (var feud in part.Feuds.ToList())
        {
            var points = part.Grudges[feud.Key][GrudgePoints];
            if (points < RivalOver || IsGone(feud.A) || IsGone(feud.B)) part.Remove(feud);
            else if (points < RivalFrom && feud.Level == Feeling.Nemesis) SetLevel(part, feud, Feeling.Rival);
        }
        foreach (var (pair, grudge) in part.Grudges.OrderByDescending(g => g.Value[GrudgePoints]).ThenBy(g => g.Key, StringComparer.Ordinal).ToList())
        {
            if (grudge[GrudgePoints] < RivalFrom) break;
            if (!MayClash(part, pair)) continue;
            var (a, b) = BothOf(pair);
            if (part.Of(a).FirstOrDefault(f => f.Is(b)) is { } feud)
            {
                if (feud.Level == Feeling.Rival && grudge[GrudgePoints] >= NemesisFrom && Today - feud.Since >= NemesisDays && CountOf(a, Feeling.Nemesis) == 0 && CountOf(b, Feeling.Nemesis) == 0)
                    SetLevel(part, feud, Feeling.Nemesis);
            }
            else if (CountOf(a, Feeling.Rival) < MostRivals && CountOf(b, Feeling.Rival) < MostRivals && !IsGone(a) && !IsGone(b))
            {
                part.Feuds.Add(new() { A = a, B = b, Since = Today });
                part.Changed();
            }
        }
        // Without points nothing is left to know, except that a talk was held.
        foreach (var (pair, grudge) in part.Grudges.ToList())
        {
            var (a, b) = BothOf(pair);
            if ((grudge[GrudgePoints] == 0 && !Recent(grudge[GrudgeTalk], Year) || IsGone(a) || IsGone(b)) && !part.Of(a).Any(f => f.Is(b))) part.Grudges.Remove(pair);
        }

        int CountOf(string id, Feeling level) => part.Of(id).Count(f => f.Level == level);
        static bool IsGone(string id) => DataPlayers.Get(id) is not { Retired: false };
    }

    private static void SetLevel(RivalSection part, Feud feud, Feeling level)
    {
        (feud.Level, feud.Since, feud.Told) = (level, Today, 0);
        part.Changed();
    }

    private static void DropFeuds(Book book, string id) => WithPart(book, RivalName, sections =>
    {
        foreach (var feud in sections.Rivals!.Of(id).ToList()) sections.Rivals.Remove(feud);
        foreach (var pair in sections.Rivals.Grudges.Keys.Where(p => BothOf(p) is var (a, b) && (a == id || b == id)).ToList()) sections.Rivals.Grudges.Remove(pair);
    });

    // What they do

    private static int WaitOf(Feeling level) => level == Feeling.Nemesis ? NemesisWait : RivalWait;

    /// <summary>The morning after an official defeat with both in the five. Nemeses come first, as nobody loses two steps a day.</summary>
    private static void CostDefeat(Sections sections, RivalSection part)
    {
        if (Cheats.Loyal) return;
        foreach (var series in sections.Facts?.Series.Where(s => s.Day == Today - 1 && !s.Won).ToList() ?? new())
            foreach (var feud in part.Feuds.Where(f => series.Five.Contains(f.A) && series.Five.Contains(f.B)).OrderBy(f => f.Level).ThenBy(f => f.Key, StringComparer.Ordinal).ToList())
            {
                if (feud.LastCost > 0 && Today - feud.LastCost < WaitOf(feud.Level) || !CanFeel(feud.A) || !CanFeel(feud.B) || !IsOurs(feud.A) || !IsOurs(feud.B)) continue;
                feud.LastCost = Today; // Begun.
                LoseBoth(feud, RivalHoldDays);
            }

        static bool IsOurs(string id) => DataPlayers.Get(id) is { } player && Ours(player);
    }

    /// <summary>One step for each. Only the game's own recovery brings it back.</summary>
    private static void LoseBoth(Pair pair, int held)
    {
        foreach (var id in new[] { pair.A, pair.B })
            if (LoseStep(id) is { } loss) (loss.Way, loss.HeldUntil) = (Way.Never, Today + held);
    }

    /// <summary>Whether a nemesis with you keeps this player from signing. Nobody who is yours already asks, also on the way back from a loan.</summary>
    internal static bool WontJoin(DataPlayer player)
    {
        lock (Gate)
            return !Cheats.AreOffersAccepted && !IsWithYou(player) && !(ContractEngine.IsOnLoan(player) && PlusContracts.ClubOf(player.Contract.LoanParentTeamId) == GlobalValues.TeamId)
                && Strongest(player)?.Level == Feeling.Nemesis;
    }

    // The talk

    /// <summary>What a talk to both does, for the button and the question before it.</summary>
    internal static string TalkWords(Feeling level) => level == Feeling.Nemesis ? T("They become rivals again. Each can lose one step of morale.") : T("It ends the rivalry. Each can lose one step of morale.");

    /// <summary>Empty if you can talk to both now, else from when. Null if they aren't rivals or not both with you.</summary>
    internal static string? TalkState(string one, string other)
    {
        lock (Gate)
        {
            if (FeudWith(one, other) == Feeling.None || !IsWith(DataPlayers.Get(one)) || !IsWith(DataPlayers.Get(other))) return null;
            var talk = AskPart(RivalName, () => Current!.Sections!.Rivals!.Grudges[PairKey(one, other)][GrudgeTalk]);
            return Recent(talk, Year) ? T($"Next talk from {Date(talk).AddMonths(Year):d MMMM yyyy}.") : "";
        }
    }

    /// <param name="level">What the player was asked about. If it has changed since, nothing happens.</param>
    internal static void TalkToBoth(string one, string other, Feeling level)
    {
        if (CalendarController.Instance is { IsDayInProgress: true }) return;
        Change(book => WithPart(book, RivalName, sections =>
        {
            var part = sections.Rivals!;
            if (TalkState(one, other) != "" || part.Of(one).FirstOrDefault(f => f.Is(other)) is not { } feud || feud.Level != level) return;
            var grudge = part.Grudges[feud.Key];
            grudge[GrudgeTalk] = Today; // Begun.
            if (level == Feeling.Nemesis)
            {
                SetLevel(part, feud, Feeling.Rival);
                (feud.Told, grudge[GrudgePoints]) = (Today, RivalFrom); // You know it already.
            }
            else
            {
                part.Remove(feud);
                grudge[GrudgePoints] = 0;
            }
            foreach (var row in part.Demands.Where(d => d.Waits && d.Is(feud))) (row.State, row.Talked) = (DemandState.Over, Today);
            LoseBoth(feud, HoldDays);
        }));
        EmailCards.Refresh();
        PersonTab.Redraw();
    }

    // What the player sees

    private static List<Relation> RivalRelations(DataPlayer player) => FeudsOf(player.Id).Count == 0 ? new() : AskPart(RivalName, () =>
    {
        var part = Current!.Sections!.Rivals!;
        return part.Of(player.Id).Where(f => ShownMate(f.With(player.Id)) != null).OrderByDescending(f => part.Grudges[f.Key][GrudgePoints]).ThenBy(f => f.Key, StringComparer.Ordinal)
            .Select(f => new Relation(f.Level, DataPlayers.Get(f.With(player.Id)), WhyRivals(part, f, player.Id), T($"Since {Date(f.Since):MMMM yyyy}"), GoingOf(part, f))).ToList();
    }) ?? new();

    /// <summary>The cause, as it reads on this player's page.</summary>
    private static string WhyRivals(RivalSection part, Feud feud, string id)
    {
        if (feud.Chosen) return T("Chosen by you");
        var grudge = part.Grudges[feud.Key];
        var (mate, lost) = (Nick(feud.With(id)), grudge[GrudgeFinals]);
        return (RivalCause)grudge[GrudgeCause] switch
        {
            RivalCause.Defeats => T("After a run of defeats"),
            RivalCause.Place => T("Competing for one place"),
            RivalCause.Role => T("After a change of IGL"),
            _ => LostFinals(feud.Key, grudge) == id ? T(lost, $"Lost a final to {mate}", $"Lost the last {lost} finals to {mate}")
                : T(lost, $"Won a final against {mate}", $"Won the last {lost} finals against {mate}")
        };
    }

    /// <summary>Who of the two lost their last finals.</summary>
    private static string LostFinals(string pair, int[] grudge) => grudge[GrudgeLoser] == 2 ? BothOf(pair).Item2 : BothOf(pair).Item1;

    private static string GoingOf(RivalSection part, Feud feud)
    {
        var grudge = part.Grudges[feud.Key];
        var rise = grudge[GrudgeRise];
        // Naming them or a talk isn't a rise.
        return Today - rise < WorseDays && rise > grudge[GrudgeTalk] && !(feud.Chosen && rise == feud.Since) ? T("Getting worse") : Today - rise >= CoolDays ? T("Cooling off") : T("Steady");
    }

    // The cheat "Choose rivals"

    private static bool HasRivalRoom(string id) => FeudsOf(id).Count(f => f.Level == Feeling.Rival) < MostRivals;

    /// <summary>Whether the link is there. Somebody whose rivals are full or hidden gets the reason in a message.</summary>
    internal static bool CanNameRival(DataPlayer player) => Cheats.Rivals && RivalsActive && CanFeel(player.Id) && TeamOf(player) != "";

    /// <summary>The first-team mates who can be named, or why nobody can.</summary>
    internal static (List<PartnerChoice> Mates, string Problem) RivalChoices(DataPlayer player)
    {
        lock (Gate)
        {
            var team = DataTeams.Get(player.TeamId ?? "");
            var mates = !HasRivalRoom(player.Id) ? new() : (team?.GetAllPlayers()).Snapshot().Where(p => MayName(player, p) && !Hidden(p.Id))
                .Select(p => new PartnerChoice(p, SeriesTogether(player.Id, p.Id), "")).ToList();
            return (mates, mates.Count > 0 ? "" : T("Nobody in this team is free."));
        }
    }

    private static int SeriesTogether(string one, string other) => AskPart(DuoName, () => Current!.Sections!.Duos!.Bonds.GetValueOrDefault(PairKey(one, other))?[BondSeries] ?? 0);

    private static bool MayName(DataPlayer player, DataPlayer other) => player.Id != other.Id && !other.Retired && other.TeamId == player.TeamId
        && CanFeel(player.Id) && CanFeel(other.Id) && !AreFriends(player.Id, other.Id) && FeudWith(player.Id, other.Id) == Feeling.None && HasRivalRoom(player.Id) && HasRivalRoom(other.Id);

    /// <summary>Makes these two rivals from today. It can grow and cool off like any other rivalry.</summary>
    internal static bool ChooseRival(DataPlayer player, DataPlayer other)
    {
        var done = false;
        Change(book => WithPart(book, RivalName, sections =>
        {
            if (!CanNameRival(player) || !MayName(player, other)) return;
            var part = sections.Rivals!;
            if (part.Day == 0) (part.Club, part.Day, part.From) = (GlobalValues.TeamId, Today, Today); // Else it isn't saved before tomorrow.
            var pair = PairKey(player.Id, other.Id);
            var (a, b) = BothOf(pair);
            if (!part.Grudges.TryGetValue(pair, out var grudge)) part.Grudges.Add(pair, grudge = new int[GrudgeLength]);
            (grudge[GrudgePoints], grudge[GrudgeRise]) = (Math.Max(grudge[GrudgePoints], RivalFrom), Today);
            part.Removed.Remove(pair);
            part.Feuds.Add(new() { A = a, B = b, Since = Today, Chosen = true, Told = Today });
            part.Changed();
            done = true;
        }));
        if (done) PersonTab.Redraw();
        return done;
    }

    /// <summary>Ends a rivalry, whatever its level.</summary>
    internal static void RemoveRival(string id, string other)
    {
        Change(book => WithPart(book, RivalName, sections =>
        {
            var part = sections.Rivals!;
            if (!Cheats.Rivals || HasDemand(id, other) || part.Of(id).FirstOrDefault(f => f.Is(other)) is not { } feud) return;
            part.Remove(feud);
            part.Grudges.Remove(feud.Key);
            part.Removed.Add(feud.Key);
        }));
        EmailCards.Refresh();
        PersonTab.Redraw();
    }
}
