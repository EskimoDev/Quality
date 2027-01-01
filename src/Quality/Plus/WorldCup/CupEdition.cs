using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

// The file has the numbers of all of these, so new ones go last.
internal enum CupJob { None, Offered, Accepted, Declined, Expired, MissedField, Chosen }
internal enum CupEvent { WorldCup = 0, Masters = 1, JanuaryCup = 2, MayCup = 3 }
internal enum CupGoal { GroupWin, QuarterFinal, SemiFinal, MapWin, Final, Groups, LastSixteen }
internal enum CupStyle { Balanced, Cautious, Aggressive }
internal enum CupEnd { Playing, Finished, Clash, TooFew, NoSchedule, Lapsed }
/// <summary>How an edition is played. First: squads of five, and 16 countries at a World Cup. An older file has no word of it and means that one.
/// Squads: the same with up to two substitutes. Wide: also with substitutes, a World Cup of 32 countries with a qualifier before it.</summary>
internal enum CupFormat { First = 0, Squads = 1, Wide = 2 }

/// <summary>
/// One national event. All count their days alike: 2 to 4 are the groups, 5 the day before the quarter-finals, then 6, 7 and 8.
/// Those are the dates of a World Cup of 16 countries in January. The Masters starts at 5, the day its squads lock, and the January and May Cups at 7,
/// their semi-finals. With 32 countries, 5 is the round of 16, and -2 and -1 are the two rounds of the qualifier. 0 and 1 stay free, because
/// letters use them for the end of the event and the offer.
/// </summary>
internal sealed class CupEdition
{
    public CupEvent Event;
    public CupFormat Format;
    /// <summary>The first match day of every event but the World Cup, which always starts on 2 January.</summary>
    public DateTime First;
    /// <summary>Two rounds are on one day. In the January and May Cups the final follows the semi-finals, and in a wide World Cup it is the qualifier.</summary>
    public bool OneDay;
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
    /// <summary>The coach's own squad until the lock, by player id: five starters and then the substitutes. Empty for the automatic one. A place that
    /// the coach left empty is "", always after the players.</summary>
    public List<string> Squad = new();
    /// <summary>The map training of every club with a player here, as it was when the squads locked. By the club's id.</summary>
    public Dictionary<string, Dictionary<int, float>>? Clubs;
    /// <summary>Who takes the place of a starter of the player's club in practice matches while that one is away here. By the starter's id.</summary>
    public Dictionary<string, string> StandIns = new();
    /// <summary>The player's club has no practice matches while a starter is away here.</summary>
    public bool NoPractice;

    private static readonly int[] OldDays = { 2, 3, 4, 5, 6, 7, 8 }, WideDays = { -2, -1, 2, 3, 4, 5, 6, 7, 8 }, MastersDays = { 5, 6, 7, 8 }, SmallDays = { 7, 8 };

    internal bool IsMasters => Event == CupEvent.Masters;
    /// <summary>The January Cup or the May Cup.</summary>
    internal bool IsSmall => Event is CupEvent.JanuaryCup or CupEvent.MayCup;
    internal bool HasGroups => Event == CupEvent.WorldCup;
    /// <summary>A World Cup of 32 countries with a qualifier.</summary>
    internal bool IsWide => Event == CupEvent.WorldCup && Format == CupFormat.Wide;
    internal bool HasSubstitutes => Format != CupFormat.First;
    internal int[] Days => IsSmall ? SmallDays : IsMasters ? MastersDays : IsWide ? WideDays : OldDays;
    internal int FirstDay => Days[0];
    internal DateTime Lock => IsSmall ? First : IsMasters ? First.AddDays(-1) : new(Year, 1, 2);
    internal DateTime FirstMatch => IsMasters ? First : Lock;
    internal DateTime Last => DateOf(8);
    internal DateTime DateOf(int day)
    {
        var at = IsWide ? Math.Max(0, Array.IndexOf(WideDays, day)) : day - FirstDay;
        return Lock.AddDays(OneDay ? Math.Max(0, at - 1) : at);
    }

    /// <summary>With two rounds on one day, it is the second one's as soon as the first is over.</summary>
    internal int DayOf(DateTime date)
    {
        var at = (date - Lock).Days;
        if (OneDay && (at > 0 || at == 0 && IsDone(FirstDay))) at++;
        return !IsWide ? at + FirstDay : at < 0 ? FirstDay + at : at < WideDays.Length ? WideDays[at] : 9 + at - WideDays.Length;
    }

    /// <summary>The day without matches: the day off of a World Cup of 16 countries, or the one before a Masters.</summary>
    internal bool IsRest(int day) => day == 5 && !IsWide;
    internal static bool IsQualifier(int day) => day < 0;
    internal static bool IsGroupDay(int day) => day is >= 2 and <= 4;
    /// <summary>Whether a round is over. With 32 countries that can field five, nobody has a match in the second round of the qualifier.</summary>
    internal bool IsDone(int day) => Results.Exists(m => m.Day == day) || day == -1 && IsWide && Results.Exists(m => m.Day == -2) && !Games(-1).Any();
    internal bool OneMap(int day) => day <= 4 || OneDay && day == 7 && IsSmall;
    internal bool Open => End == CupEnd.Playing && Field.Count == 0;
    /// <summary>The fewest countries an event is played with.</summary>
    internal static int SizeOf(CupEvent ev) => ev switch { CupEvent.WorldCup => 16, CupEvent.Masters => 8, _ => 4 };
    /// <summary>A World Cup with a qualifier: how many are ranked for it, how many play in the groups, and how many of those have no qualifier.</summary>
    internal const int Ranked = 48, Places = 32, Invitees = 16;
    private int Matches => IsSmall ? 3 : IsMasters ? 7 : 31;
    /// <summary>For the dice. Events of the same year roll differently.</summary>
    internal int Seed(int world) => unchecked((world * 397 ^ Year) + Event switch
    {
        CupEvent.WorldCup => 0, CupEvent.Masters => 0x4E4D00, CupEvent.JanuaryCup => 0x4A4300, _ => 0x4D4300
    });
    internal bool IsComplete => IsWide ? IsDone(8) : Results.Count == Matches;

    /// <summary>Whether its players are away from their clubs on a day. Those who were knocked out stay until the final.</summary>
    internal bool IsAway(DateTime day) => Field.Count > 0 && End is CupEnd.Playing or CupEnd.Finished && day >= FirstMatch && day <= Last;

    // Everyone in the Masters starts in the quarter-finals, and everyone in a small cup in the semi-finals.
    internal CupGoal Target(int seed) => IsSmall ? seed <= 2 ? CupGoal.Final : CupGoal.MapWin
        : seed <= 4 ? CupGoal.SemiFinal : IsMasters ? CupGoal.MapWin : seed <= 8 ? CupGoal.QuarterFinal
        : !IsWide ? CupGoal.GroupWin : seed <= Invitees ? CupGoal.LastSixteen : CupGoal.Groups;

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
        Squad.Clear();
        return true;
    }

    // The coach's squad

    private bool MayChoose(CupTeam? team, DateTime today) => Open && today < Lock && team != null && team.Country == Coach && Coach != "";

    /// <summary>Puts a candidate in a place: 0 to 4 are the starters and 5 and 6 the substitutes, in the order of <see cref="CupSquads.Places"/>. Someone who is
    /// already in the squad changes places.</summary>
    internal bool Put(string id, int place, DateTime today, CupTeam? team)
    {
        if (!MayChoose(team, today) || !HasSubstitutes || place is < 0 or >= CupSquads.Size) return false;
        var ids = CupSquads.Places(team!);
        if (ids.Count < 5) return false;
        var at = ids.IndexOf(id);
        if (at >= 0)
        {
            if (place >= ids.Count) return false;
            (ids[at], ids[place]) = (ids[place], ids[at]);
        }
        else
        {
            if (place < ids.Count) ids[place] = id;
            else ids.Add(id);
            if (!CupSquads.Fits(team!, ids, CupRelationships.AreRivals)) return false;
        }
        Squad = CupSquads.WithEmpty(ids, Squad);
        return true;
    }

    /// <summary>Leaves a substitute's place empty until the coach puts someone in it. The other substitute, if there is one, then has the first of the two places.</summary>
    internal bool Clear(int place, DateTime today, CupTeam? team)
    {
        if (!MayChoose(team, today) || !HasSubstitutes || place < 5) return false;
        var ids = CupSquads.Places(team!);
        if (place >= ids.Count) return false;
        ids.RemoveAt(place);
        while (ids.Count < CupSquads.Size) ids.Add(""); // Also one that nobody fitted, or the player who had to go would get it.
        Squad = ids;
        return true;
    }

    /// <summary>Back to the five the event picks, also between two rivals.</summary>
    internal bool Automatic(DateTime today)
    {
        if (!Open || today >= Lock || Coach == "") return false;
        Squad.Clear();
        Keep = "";
        return true;
    }

    /// <summary>Whether starters and substitutes can change places now that the squads are locked. Not in a round that is under way or over.</summary>
    internal bool MaySwap(DateTime today)
    {
        if (Coach == "" || Field.Count == 0 || End != CupEnd.Playing || !HasSubstitutes || today > Last) return false;
        var day = DayOf(today);
        return !OurDay(day) || Live?.Day != day && !IsDone(day);
    }

    /// <summary>A starter and a substitute of the coach's country change places after the lock.</summary>
    internal bool Swap(string starter, string substitute, DateTime today)
    {
        if (!MaySwap(today)) return false;
        var team = Field.Single(t => t.Country == Coach);
        if (team.Five.FirstOrDefault(p => p.Id == starter) is not { } one || team.Substitutes.FirstOrDefault(p => p.Id == substitute) is not { } other) return false;
        (one.Cut, other.Cut) = (other.Cut, one.Cut);
        Train(team);
        return true;
    }

    /// <summary>Gives a country the map training of the five who play now.</summary>
    internal void Train(CupTeam team, List<CupPlayer>? five = null)
    {
        if (Clubs == null || !HasSubstitutes) return;
        var clubs = (five ?? CupSquads.Playing(this, team)).Select(p => Clubs.GetValueOrDefault(p.Club)).ToArray();
        if (clubs.Length > 0) team.Training = MapPractice.All.ToDictionary(m => (int)m, m => clubs.Average(levels => levels?.GetValueOrDefault((int)m, 50f) ?? 50f));
    }

    // The draw

    internal void Draw(List<CupTeam> teams, int world)
    {
        if (!Open) return;
        if (teams.Count < (IsWide ? Places : SizeOf(Event))) { Cancel(CupEnd.TooFew); return; }
        if (IsWide) foreach (var team in teams) team.Group = -1; // The groups wait for the qualifier.
        else if (HasGroups) DrawGroups(teams, world);
        Field = teams;
        if (HasSubstitutes)
        {
            Clubs = teams.SelectMany(t => t.Squad).Select(p => p.Club).Where(id => id != "").Distinct()
                .Select(id => (Id: id, Levels: DataTeams.Get(id)?.MapTraining)).Where(c => c.Levels != null)
                .ToDictionary(c => c.Id, c => MapPractice.All.ToDictionary(m => (int)m, m => c.Levels!.TryGetValue(m, out var level) ? level : 50f));
            foreach (var team in teams) Train(team);
        }
        else foreach (var team in teams) team.LockTraining();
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

    /// <summary>Draws the groups of the 32 as soon as the qualifier is over.</summary>
    internal void DrawAfterQualifier(int world)
    {
        if (IsWide && !IsGrouped && IsDone(-1)) DrawGroups(Entrants(), world);
    }

    internal bool IsGrouped => Field.Exists(t => t.Group >= 0);

    /// <param name="teams">From the best seed to the lowest. Each pot has one country for every group.</param>
    private void DrawGroups(List<CupTeam> teams, int world)
    {
        var dice = new Random(Seed(world));
        var count = teams.Count / 4;
        for (var pot = 0; pot < teams.Count; pot += count)
        {
            var groups = Enumerable.Range(0, count).ToArray();
            for (var i = 0; i < count; i++)
            {
                var j = dice.Next(i, count);
                (groups[i], groups[j]) = (groups[j], groups[i]);
                teams[pot + i].Group = groups[i];
            }
        }
    }

    /// <summary>Who is in the event itself, by seed. Until its qualifier is over, the places left go to the best who can still get there.</summary>
    internal List<CupTeam> Entrants()
    {
        if (!IsWide) return Field;
        var ranked = Field.OrderBy(t => t.Seed).ToList();
        if (IsGrouped) return ranked.Where(t => t.Group >= 0).ToList();
        return ranked.OrderBy(t => Status(t) switch { CupStatus.In => 0, CupStatus.Out => 2, _ => 1 }).Take(Places).OrderBy(t => t.Seed).ToList();
    }

    internal enum CupStatus { Waits, SecondChance, PlaysAgain, In, Out }

    /// <summary>Where a country stands in the qualifier.</summary>
    internal CupStatus Status(CupTeam team)
    {
        if (team.Seed <= Invitees) return CupStatus.In;
        if (!IsDone(-2)) return CupStatus.Waits;
        var first = Results.Find(m => m.Day == -2 && m.Has(team.Country));
        var won = first == null || first.Winner == team.Country; // Without a match there was no opponent, and it goes through.
        var upper = team.Seed <= Places;
        if (upper && won) return CupStatus.In;
        if (!upper && !won) return CupStatus.Out;
        if (Results.Find(m => m.Day == -1 && m.Has(team.Country)) is { } second) return second.Winner == team.Country ? CupStatus.In : CupStatus.Out;
        if (Byes(-1).Contains(team)) return CupStatus.In;
        return upper ? CupStatus.SecondChance : CupStatus.PlaysAgain;
    }

    /// <summary>The pairs of a round of the qualifier. The second is null if the event has fewer countries, and the first goes through without a match.</summary>
    internal IEnumerable<(CupTeam One, CupTeam? Two)> Pairs(int day)
    {
        if (!IsWide || Field.Count == 0) yield break;
        var bySeed = Field.ToDictionary(t => t.Seed);
        if (day == -2)
        {
            for (var i = 0; i < 16; i++)
            {
                // 17 meets 32, and 33 meets 48.
                var (low, high) = i < 8 ? (17 + i, 32 - i) : (25 + i, 56 - i);
                if (bySeed.TryGetValue(low, out var one)) yield return (one, bySeed.GetValueOrDefault(high));
            }
            yield break;
        }
        if (day != -1 || !Results.Exists(m => m.Day == -2)) yield break;
        var uppers = new List<CupTeam>();
        var lowers = new List<CupTeam>();
        foreach (var (one, two) in Pairs(-2))
        {
            var match = two == null ? null : Results.Find(m => m.Day == -2 && m.One == one.Country);
            if (one.Seed <= Places)
            {
                if (match != null) uppers.Add(bySeed.Values.Single(t => t.Country == match.Loser));
            }
            else lowers.Add(match == null || match.Winner == one.Country ? one : two!);
        }
        uppers = uppers.OrderBy(t => t.Seed).ToList();
        lowers = lowers.OrderBy(t => t.Seed).ToList();
        // The best loser meets the lowest winner.
        for (var i = 0; i < uppers.Count; i++) yield return (uppers[i], uppers.Count - 1 - i is var other && other < lowers.Count ? lowers[other] : null);
    }

    /// <summary>Who goes through a round of the qualifier without a match.</summary>
    internal List<CupTeam> Byes(int day) => Pairs(day).Where(p => p.Two == null).Select(p => p.One).ToList();

    internal void Cancel(CupEnd reason)
    {
        End = reason;
        if (Job is CupJob.Offered or CupJob.Accepted or CupJob.Chosen) Job = CupJob.MissedField;
        Coach = "";
    }

    internal List<CupTeam> Table(int group)
    {
        var matches = Results.Where(m => IsGroupDay(m.Day)).ToList();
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

    /// <summary>The groups whose first and second meet in the round of 16, from the top of the bracket.</summary>
    internal static readonly (int First, int Second)[] LastSixteen = { (0, 1), (2, 3), (4, 5), (6, 7), (1, 0), (3, 2), (5, 4), (7, 6) };

    internal IEnumerable<(CupTeam One, CupTeam Two)> Games(int day)
    {
        if (Field.Count == 0 || !Days.Contains(day) || IsRest(day)) yield break;
        if (IsQualifier(day))
        {
            foreach (var (one, two) in Pairs(day))
                if (two != null) yield return (one, two);
        }
        else if (day == (IsSmall ? 7 : 6) && !HasGroups)
        {
            // By seed, so that the two best can only meet in the final.
            var teams = Field.OrderBy(t => t.Seed).ToArray();
            foreach (var (one, two) in IsSmall ? new[] { (0, 3), (1, 2) } : new[] { (0, 7), (3, 4), (1, 6), (2, 5) }) yield return (teams[one], teams[two]);
        }
        else if (day <= 4)
        {
            foreach (var group in Field.Where(t => t.Group >= 0).GroupBy(t => t.Group).OrderBy(g => g.Key))
            {
                var four = group.OrderBy(t => t.Seed).ToArray();
                yield return (four[0], four[day - 1]);
                yield return (four[1 + (day - 1) % 3], four[1 + day % 3]);
            }
        }
        else if (day == 5)
        {
            if (!IsGrouped) yield break;
            var tables = Enumerable.Range(0, 8).Select(Table).ToArray();
            foreach (var (first, second) in LastSixteen) yield return (tables[first][0], tables[second][1]);
        }
        else if (day == 6 && !IsWide)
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
                5 => 20, 6 => 40, 7 => 80, 8 => team.Country == Champion ? 200 : 120, _ => 0
            })) / (IsSmall ? 4 : IsMasters ? 2 : 1);
        }
        Met = Coach != "" && Goal switch
        {
            CupGoal.Groups => Field.Exists(t => t.Country == Coach && t.Group >= 0),
            CupGoal.LastSixteen => OurDay(5),
            CupGoal.GroupWin => Results.Any(m => IsGroupDay(m.Day) && m.Winner == Coach),
            // A country that goes on without a match has done what was asked.
            CupGoal.MapWin => Results.Any(m => m.Winner == Coach || m.Has(Coach) && !m.TechnicalLoss && m.Maps.Any(map => m.One == Coach ? map.A > map.B : map.B > map.A)),
            _ => OurDay(Goal switch { CupGoal.QuarterFinal => 6, CupGoal.Final => 8, _ => 7 })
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
        Squad.Clear();
        Live = null;
        Clubs = null;
        foreach (var team in Field)
        {
            team.Players.RemoveAll(p => p.Cut is not (CupCut.Selected or CupCut.Substitute));
            team.Training = null;
            // Who played is only worth keeping where it isn't simply the five.
            var five = team.Five.Select(p => p.Id).ToHashSet();
            foreach (var match in Results.Where(m => m.Has(team.Country)))
                if (five.SetEquals(match.PlayedFor(team.Country))) match.PlayedFor(team.Country).Clear();
        }
        var maps = Results.SelectMany(m => m.Maps).ToList();
        Players = maps.SelectMany(m => m.Players).GroupBy(p => (p.Id, p.Country)).Select(g => CupFigures.Total(g.ToList())).ToList();
        foreach (var map in maps) map.Players.Clear();
        if (IsSmall) return;
        // No page shows these. The file leaves them out too, see CupFileConverter.
        foreach (var team in Field)
        {
            team.Automatic = 0;
            foreach (var p in team.Players) p.Rival = "";
        }
        foreach (var match in Results)
        {
            match.Chance = 0;
            if (match.Day != 8) match.Friends.Clear(); // Those of the final are in the message that follows.
        }
        foreach (var p in Players) p.OpeningKills = p.OpeningDeaths = p.MultiKills = p.Clutches = p.SniperKills = 0;
    }
}
