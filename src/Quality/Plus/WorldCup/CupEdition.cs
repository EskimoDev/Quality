using System;
using System.Collections.Generic;
using System.Linq;

namespace Quality;

internal enum CupJob { None, Offered, Accepted, Declined, Expired, MissedField, Chosen }
// The file has the numbers of these, so new ones go last.
internal enum CupEvent { WorldCup, Masters }
internal enum CupGoal { GroupWin, QuarterFinal, SemiFinal, MapWin }
internal enum CupStyle { Balanced, Cautious, Aggressive }
internal enum CupEnd { Playing, Finished, Clash, TooFew, NoSchedule, Lapsed }

/// <summary>
/// One World Cup or one Nations Masters. Both count their days alike: 2 to 4 are the groups, 5 the day before the quarter-finals, then 6, 7 and 8.
/// Those are the dates of a World Cup in January. The Masters starts at 5, the day its squads lock.
/// </summary>
internal sealed class CupEdition
{
    public CupEvent Event;
    /// <summary>Only for the Masters: its first match day. A World Cup always starts on 2 January.</summary>
    public DateTime First;
    public int Year;
    public CupEnd End;
    public List<CupTeam> Provisional = new(), Field = new();
    public List<CupSeries> Results = new();
    /// <summary>A match that was watched or coached to the end. Its day takes it in place of a calculated one.</summary>
    public CupSeries? Live;
    /// <summary>Everyone who played, over the whole Cup. Empty until it is over. Until then each map has its own figures.</summary>
    public List<CupFigures> Players = new();
    public string Offer = "", Coach = "", Keep = "", Champion = "", Mvp = "";
    public CupJob Job;
    public CupGoal Goal;
    public bool Met, Invited, RestReported;
    public int? Pick, Ban, Pick2, Ban2;
    public CupStyle Style;
    public string Leader = "";

    internal bool IsMasters => Event == CupEvent.Masters;
    internal int FirstDay => IsMasters ? 5 : 2;
    internal DateTime Lock => IsMasters ? First.AddDays(-1) : new(Year, 1, 2);
    internal DateTime Last => DateOf(8);
    internal DateTime DateOf(int day) => Lock.AddDays(day - FirstDay);
    internal int DayOf(DateTime date) => (date - Lock).Days + FirstDay;
    internal bool Open => End == CupEnd.Playing && Field.Count == 0;
    internal static int SizeOf(CupEvent ev) => ev == CupEvent.Masters ? 8 : 16;
    /// <summary>For the dice. A World Cup and a Masters of the same year roll differently.</summary>
    internal int Seed(int world) => unchecked((world * 397 ^ Year) + (IsMasters ? 0x4E4D00 : 0));

    // Everyone in the Masters starts in the quarter-finals.
    internal CupGoal Target(int seed) => seed <= 4 ? CupGoal.SemiFinal : IsMasters ? CupGoal.MapWin : seed <= 8 ? CupGoal.QuarterFinal : CupGoal.GroupWin;

    internal void Invite(string home, int rank, CupEdition? last)
    {
        if (Job != CupJob.None || !Open) return;
        var choices = Provisional.Where(t => last == null || last.Met || last.Coach != t.Country);
        var ask = choices.OrderByDescending(t => last?.Met == true && t.Country == last.Coach)
            .ThenByDescending(t => t.Country == home).ThenBy(t => Math.Abs(t.Seed - (rank > 0 ? rank : 16))).FirstOrDefault();
        if (ask != null) (Offer, Goal, Job) = (ask.Country, Target(ask.Seed), CupJob.Offered);
    }

    internal bool Answer(bool yes, DateTime today)
    {
        if (!Open || today >= Lock || Job != CupJob.Offered) return false;
        (Coach, Job) = yes ? (Offer, CupJob.Accepted) : ("", CupJob.Declined);
        return true;
    }

    internal bool Choose(string country, DateTime today)
    {
        if (!Open || today >= Lock || Provisional.Find(t => t.Country == country) is not { } team) return false;
        (Coach, Goal, Job, Keep, Leader, Pick, Ban) = (country, Target(team.Seed), CupJob.Chosen, "", "", null, null);
        (Pick2, Ban2, Style) = (null, null, CupStyle.Balanced);
        return true;
    }

    internal bool Standoff(string id, DateTime today, CupTeam? team)
    {
        if (!Open || today >= Lock || team == null || team.Country != Coach) return false;
        if (id != "" && !team.Players.Exists(p => p.Cut == CupCut.Rival && (p.Id == id || p.Rival == id))) return false;
        Keep = id;
        return true;
    }

    internal void Draw(List<CupTeam> teams, int world)
    {
        if (!Open) return;
        if (teams.Count < SizeOf(Event)) { Cancel(CupEnd.TooFew); return; }
        var dice = new Random(Seed(world));
        for (var pot = 0; pot < 16 && !IsMasters; pot += 4)
        {
            var groups = new[] { 0, 1, 2, 3 };
            for (var i = 0; i < 4; i++)
            {
                var j = dice.Next(i, 4);
                (groups[i], groups[j]) = (groups[j], groups[i]);
                teams[pot + i].Group = groups[i];
            }
        }
        foreach (var team in teams) team.LockTraining();
        Field = teams;
        if (Job == CupJob.Offered) Job = CupJob.Expired;
        if (Coach != "" && !Field.Exists(t => t.Country == Coach) || Job == CupJob.Expired && !Field.Exists(t => t.Country == Offer))
            (Coach, Job) = ("", CupJob.MissedField);
        if (Coach == "") return;
        var ours = Field.Single(t => t.Country == Coach);
        var five = ours.Five.ToList();
        Leader = (five.Find(p => p.Id == Leader) ?? five.Find(p => DataPlayers.Get(p.Id) is { IsIGL: true }) ?? five[0]).Id;
        var pool = ours.RankedMaps();
        if (pool.Length >= 4 && Pick == null && Pick2 == null && Ban == null && Ban2 == null)
            (Pick, Pick2, Ban, Ban2) = ((int)pool[0], (int)pool[1], (int)pool[^1], (int)pool[^2]);
    }

    internal void Cancel(CupEnd reason)
    {
        End = reason;
        if (Job is CupJob.Offered or CupJob.Accepted or CupJob.Chosen) Job = CupJob.MissedField;
        Coach = "";
    }

    internal List<CupTeam> Table(int group)
    {
        var matches = Results.Where(m => m.Day <= 4).ToList();
        int Wins(CupTeam t) => matches.Count(m => m.Winner == t.Country);
        int Among(CupTeam t)
        {
            var tied = Field.Where(other => other.Group == group && Wins(other) == Wins(t));
            return matches.Count(m => m.Winner == t.Country && tied.Any(other => other.Country == m.Loser));
        }
        int Rounds(CupTeam t, bool won) => matches.Where(m => m.Has(t.Country) && !m.TechnicalLoss)
            .Sum(m => m.Maps.Sum(map => (m.One == t.Country) == won ? map.A : map.B));
        return Field.Where(t => t.Group == group).OrderByDescending(Wins).ThenByDescending(Among)
            .ThenByDescending(t => Rounds(t, true) - Rounds(t, false)).ThenByDescending(t => Rounds(t, true))
            .ThenBy(t => t.Seed).ToList();
    }

    internal IEnumerable<(CupTeam One, CupTeam Two)> Games(int day)
    {
        if (Field.Count == 0 || day < FirstDay || day is 5 or > 8) yield break;
        if (day == 6 && IsMasters)
        {
            // By seed, so that the two best can only meet in the final.
            var eight = Field.OrderBy(t => t.Seed).ToArray();
            foreach (var (one, two) in new[] { (0, 7), (3, 4), (1, 6), (2, 5) }) yield return (eight[one], eight[two]);
        }
        else if (day <= 4)
        {
            foreach (var group in Field.GroupBy(t => t.Group).OrderBy(g => g.Key))
            {
                var four = group.OrderBy(t => t.Seed).ToArray();
                yield return (four[0], four[day - 1]);
                yield return (four[1 + (day - 1) % 3], four[1 + day % 3]);
            }
        }
        else if (day == 6)
        {
            var tables = Enumerable.Range(0, 4).Select(Table).ToArray();
            foreach (var first in new[] { 0, 2, 1, 3 }) yield return (tables[first][0], tables[3 - first][1]);
        }
        else
        {
            var winners = Results.Where(m => m.Day == day - 1).Select(m => Field.Single(t => t.Country == m.Winner)).ToList();
            for (var i = 0; i < winners.Count; i += 2) yield return (winners[i], winners[i + 1]);
        }
    }

    internal bool OurDay(int day) => Coach != "" && Games(day).Any(g => g.One.Country == Coach || g.Two.Country == Coach);

    internal bool PlayedLive(int day) => Live is { } live && live.Day == day
        && Games(day).Any(g => live.One == g.One.Country && live.Two == g.Two.Country);

    internal void Finish()
    {
        Champion = Results.Single(m => m.Day == 8).Winner;
        foreach (var team in Field)
        {
            var matches = Results.Where(m => m.Has(team.Country)).ToList();
            team.Points = (matches.Count(m => m.Winner == team.Country) * 10 + (matches.Max(m => m.Day) switch
            {
                6 => 40, 7 => 80, 8 => team.Country == Champion ? 200 : 120, _ => 0
            })) / (IsMasters ? 2 : 1);
        }
        Met = Coach != "" && Goal switch
        {
            CupGoal.GroupWin => Results.Any(m => m.Day <= 4 && m.Winner == Coach),
            // A country that goes on without a match has done what was asked.
            CupGoal.MapWin => Results.Any(m => m.Winner == Coach || m.Has(Coach) && !m.TechnicalLoss && m.Maps.Any(map => m.One == Coach ? map.A > map.B : map.B > map.A)),
            _ => OurDay(Goal == CupGoal.QuarterFinal ? 6 : 7)
        };
        Mvp = Results.SelectMany(m => m.Maps).SelectMany(m => m.Players)
            .Where(p => p.Country == Champion).GroupBy(p => p.Id)
            .OrderByDescending(g => g.Sum(p => p.Rating * p.Rounds) / g.Sum(p => p.Rounds))
            .ThenBy(g => g.Key, StringComparer.Ordinal).FirstOrDefault()?.Key ?? "";
        End = CupEnd.Finished;
    }

    /// <summary>Keeps what is shown of a past Cup: scores, squads, points and each player's figures over the whole Cup. The rest would stay in every save.</summary>
    internal void Archive()
    {
        Provisional.Clear();
        Live = null;
        foreach (var team in Field)
        {
            team.Players.RemoveAll(p => p.Cut != CupCut.Selected);
            team.Training = null;
        }
        var maps = Results.SelectMany(m => m.Maps).ToList();
        Players = maps.SelectMany(m => m.Players).GroupBy(p => (p.Id, p.Country)).Select(g => CupFigures.Total(g.ToList())).ToList();
        foreach (var map in maps) map.Players.Clear();
    }
}
