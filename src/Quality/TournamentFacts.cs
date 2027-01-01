using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>What one of our two teams has to do with a tournament that isn't over.</summary>
internal enum OurPart { None, Invited, SignedUp, Qualifier, Playing, Out }

/// <summary>Who won a tournament in a year. The MVP is only known for Majors, tier 1 and tier 2.</summary>
internal sealed record TournamentChampion(int Year, DataTeam? Team, DataPlayer? Mvp);

/// <summary>One tournament of this year, as it was when the page was drawn.</summary>
internal sealed record YearEvent(DataTournament Event, DateTime Start, DateTime End, DateTime Opens)
{
    internal string Id { get; } = Event.Id;
    internal string Name { get; } = Event.Name ?? "";
    internal string LogoKey { get; } = Event.LogoKey ?? "";
    internal TournamentType Tier { get; } = Event.Tier;
    internal TournamentState State { get; } = Event.State;

    /// <summary>Whether the main team or the academy could enter, going by the world ranking of today.</summary>
    internal bool MainCan { get; init; }
    internal bool AcademyCan { get; init; }

    /// <summary>Our team in it, or the invited one.</summary>
    internal DataTeam? Team { get; init; }
    internal OurPart Part { get; init; }

    internal bool IsOver => State == TournamentState.Finished;
    internal bool IsBig => Tier is TournamentType.Major or TournamentType.T1;
    internal bool IsOurs => Part is OurPart.SignedUp or OurPart.Qualifier or OurPart.Playing;
    /// <summary>Also when we are out, or it is over.</summary>
    internal bool IsWithUs => IsOurs || Part == OurPart.Out || Event.IsParticipant || Event.IsAcademyParticipant;
    internal bool IsOpenToUs => MainCan || AcademyCan || Part != OurPart.None || Event.IsParticipant || Event.IsAcademyParticipant;
}

/// <summary>This year's tournaments for the Tournaments page, and who won them before. It only reads, and nothing of it from disk.</summary>
internal sealed class TournamentFacts
{
    internal readonly DateTime Today = Home.Today.Date;
    internal readonly DataTeam? Main = GlobalValues.DataTeam, Academy;
    /// <summary>All of them, the earliest first.</summary>
    internal readonly IReadOnlyList<YearEvent> Events;
    private readonly List<Invitation> _invitations = Invitations.Pending.OrderBy(i => i.ForAcademy).ToList(); // The main team's first.
    private readonly int _mainPlace;

    internal TournamentFacts()
    {
        Academy = Main?.GetAcademyTeam();
        _mainPlace = Main == null ? 0 : DataTeams.GetFullSquadERSPlace(Main);
        var first = new DateTime(Today.Year, 1, 1);
        // The game only looks at the tier and the place of the team, and counts the place again each time.
        var can = new Dictionary<(TournamentType, bool), bool>();
        Events = DataTournaments.GetByDateRange(new(first.Ticks), new(first.AddYears(1).AddTicks(-1).Ticks), null).Snapshot()
            .Where(t => t is { HasSchedule: true }).Select(Read).OrderBy(e => e.Start).ThenBy(e => e.Name).ToList();
        Renew(Today, Events.Count(e => e.IsOver));

        YearEvent Read(DataTournament tournament)
        {
            var (team, part) = PartOf(tournament);
            return new(tournament, DateOf(tournament.DateStart), DateOf(tournament.DateEnd), DateOf(tournament.DateRegistration))
            {
                MainCan = Can(tournament, Main, false), AcademyCan = Can(tournament, Academy, true), Team = team, Part = part,
            };
        }

        bool Can(DataTournament tournament, DataTeam? team, bool academy)
        {
            if (team == null) return false;
            if (!can.TryGetValue((tournament.Tier, academy), out var known)) can[(tournament.Tier, academy)] = known = TournamentEngine.CanParticipateInTournament(tournament, team);
            return known;
        }
    }

    internal static DateTime DateOf(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;

    private (DataTeam? Team, OurPart Part) PartOf(DataTournament tournament)
    {
        if (tournament.State == TournamentState.Finished) return (null, OurPart.None);
        // Both can be in with a cheat. Then the academy counts once the main team is out.
        var isMainOut = tournament.State == TournamentState.InProgress && Main != null && tournament.Participants.TryGetValue(Main.Id, out var main) && main is { IsActive: false };
        var team = tournament.IsAcademyParticipant && (isMainOut || !tournament.IsParticipant) ? Academy : tournament.IsParticipant ? Main : null;
        if (team != null)
        {
            if (tournament.State == TournamentState.Registration) return (team, OurPart.SignedUp);
            var entry = tournament.Participants.TryGetValue(team.Id, out var found) ? found : null;
            if (tournament.State == TournamentState.Qualification)
                return (team, entry is { EntryState: TournamentEntryState.InQualifier } ? OurPart.Qualifier : OurPart.SignedUp);
            return (team, entry is { IsActive: false } ? OurPart.Out : OurPart.Playing);
        }
        return _invitations.Find(i => i.Tournament.Id == tournament.Id) is { } invite ? (invite.Team, OurPart.Invited) : (null, OurPart.None);
    }

    /// <summary>The invitations to a tournament that wait for an answer. The main team and the academy can both have one.</summary>
    internal IEnumerable<Invitation> InvitationsTo(YearEvent of) => _invitations.Where(i => i.Tournament.Id == of.Id);

    /// <summary>What the game's own calendar would show, and what is open to us.</summary>
    internal IReadOnlyList<YearEvent> ForCalendar()
    {
        var all = new Il2CppSystem.Collections.Generic.List<DataTournament>();
        foreach (var one in Events) all.Add(one.Event);
        var shown = global::Tournaments.FilterForCalendar(all).Snapshot().Select(t => t.Id).ToHashSet();
        return Events.Where(e => e.IsOpenToUs || shown.Contains(e.Id)).ToList();
    }

    // What the stage shows

    /// <summary>The Major or tier 1 tournament for the stage: the one we play in, else one that waits for us, else the next one. After the last one of the year, that one.</summary>
    internal YearEvent? Usual()
    {
        var big = Events.Where(e => e.IsBig).ToList();
        return big.Find(e => e.Part is OurPart.Playing or OurPart.Qualifier) ?? big.Find(e => e.Part == OurPart.Invited || CanRegister(e))
            ?? big.Find(e => !e.IsOver && e.Start >= Today) ?? big.Find(e => !e.IsOver) ?? big.LastOrDefault();
    }

    /// <summary>The next match of our team there, or null if there is none or its day isn't known.</summary>
    internal TeamPage.Coming? NextMatch(YearEvent of) =>
        of is { Part: OurPart.Playing, Team: { } team } ? TeamPage.ComingFor(team).Find(m => m.TournamentId == of.Id && m.Date.Date >= Today && m.Series != null) : null;

    /// <summary>What our team has played there so far, the latest last.</summary>
    internal static IReadOnlyList<MatchResult> Road(YearEvent of)
    {
        var found = new List<MatchResult>();
        if (of.Team is not { } team) return found;
        foreach (var stage in of.Event.Stages.Snapshot())
        {
            if (stage?.Rounds is not { } rounds) continue;
            foreach (var round in rounds)
                foreach (var bucket in round.Value.Snapshot())
                    foreach (var pair in bucket.Pairs.Snapshot())
                        if ((pair.Team1Id == team.Id || pair.Team2Id == team.Id) && pair.HasMatch && MatchStorage.Get(pair.MatchId) is { IsMatchOver: true } match)
                            found.Add(LastMatches.Seen(match, match.Team1Id == team.Id));
        }
        return found.OrderBy(m => m.Date).ToList();
    }

    /// <summary>What the winner gets, or null while the game has no split of it.</summary>
    internal static (long Money, int Points)? FirstPrize(YearEvent of)
    {
        if (of.Event.PrizePlaceCount <= 0) return null;
        var (money, points) = (of.Event.PrizeFundList.Snapshot(), of.Event.ERSList.Snapshot());
        return money.Count == 0 ? null : (money.Max(), points.Count == 0 ? 0 : points.Max());
    }

    /// <summary>The worst place in the world ranking that may enter, as the game has it, or null if everyone may.</summary>
    internal static int? LimitOf(TournamentType tier) => tier switch
    {
        TournamentType.T1 => 24, TournamentType.Major => 32, TournamentType.T2 => 64, TournamentType.T3 => 128, _ => null,
    };

    /// <summary>The last day to change the squad before a Major, or null if that is over or not for us.</summary>
    internal DateTime? SquadDay(YearEvent of) =>
        of is { Tier: TournamentType.Major, IsOver: false, MainCan: true } && of.Start.AddDays(-DataTournaments.MajorSquadFreezeLeadDays - 1) is var day && day >= Today ? day : null;

    /// <summary>A tournament our main team is in at the same time.</summary>
    internal YearEvent? ClashOf(YearEvent of) => of is { MainCan: true, Part: OurPart.None or OurPart.Invited, State: TournamentState.Upcoming or TournamentState.Registration }
        ? Events.FirstOrDefault(e => e.Id != of.Id && e.IsOurs && e.Team?.Id == Main?.Id && e.End >= of.Start && e.Start <= of.End) : null;

    /// <summary>Why a team can't be signed up now, or null if it can. The same checks as on the game's page of the tournament.</summary>
    internal string? WhyNot(YearEvent of, DataTeam team)
    {
        var isMain = team.Id == Main?.Id;
        if (!(isMain ? of.MainCan : of.AcademyCan))
        {
            if (LimitOf(of.Tier) is not { } limit) return T("This team can't enter.");
            return isMain && _mainPlace < int.MaxValue ? T($"Only the first {limit} of the world ranking can enter. Your team is #{_mainPlace}.") : T($"Only the first {limit} of the world ranking can enter.");
        }
        if (of.State == TournamentState.Upcoming) return T($"Registration opens on {of.Opens:d MMMM}.");
        if (of.State != TournamentState.Registration) return T("Registration is over.");
        if (!DataTournaments.IsTeamActiveInAnyTournament(team.Id)) return null;
        return Invitations.SignedUpFor(team) is { } other ? T($"Signed up for {other.Name}. Withdraw there first.") : T("This team is playing another tournament.");
    }

    /// <summary>Whether the main team could be signed up now.</summary>
    internal bool CanRegister(YearEvent of) => of.State == TournamentState.Registration && Main != null && WhyNot(of, Main) == null;

    // Who won before

    private static (DateTime Day, int Over) _readFor;
    private static readonly Dictionary<string, List<(int Year, string Team)>> Winners = new();
    private static readonly Dictionary<int, HashSet<string>> Majors = new();
    private static readonly Dictionary<(string Name, int Year), string> Mvps = new();
    private static List<string>? _players; // Whose MVP awards are looked through.
    private static int _nextPlayer;

    internal static void Forget()
    {
        _readFor = default;
        (_players, _nextPlayer) = (null, 0);
        Winners.Clear();
        Majors.Clear();
        Mvps.Clear();
    }

    /// <summary>The game keeps what every club has won in memory, with the name of the tournament and the year.</summary>
    private static void Renew(DateTime day, int over)
    {
        if (_readFor == (day, over)) return;
        Forget();
        foreach (var stats in TeamStatsDatabase.List.Cast<Il2CppSystem.Collections.Generic.List<EntityStats>>().Snapshot())
        {
            if (stats?._careerHonours is not { Count: > 0 } honours) continue;
            foreach (var honour in honours.Snapshot())
            {
                if (honour.Place != 1 || string.IsNullOrEmpty(honour.TournamentName)) continue;
                if (!Winners.TryGetValue(honour.TournamentName, out var list)) Winners[honour.TournamentName] = list = new();
                list.Add((honour.Year, stats.Id));
                if (honour.Tier != TournamentType.Major) continue;
                if (!Majors.TryGetValue(honour.Year, out var names)) Majors[honour.Year] = names = new();
                names.Add(honour.TournamentName);
            }
        }
        _readFor = (day, over);
    }

    internal static bool HasMvps => _players != null && _nextPlayer >= _players.Count;

    /// <summary>Looks through some more players for MVP awards. There can be a thousand, so it takes a few frames. True if there are more.</summary>
    internal static bool ReadMvps()
    {
        if (_players == null)
        {
            (_players, _nextPlayer) = (Honours.Everyone().ToList(), 0);
            return true;
        }
        var clock = Stopwatch.StartNew();
        while (_nextPlayer < _players.Count && clock.ElapsedMilliseconds < 3)
        {
            var id = _players[_nextPlayer++];
            foreach (var honour in Honours.Of(id))
                if (honour.Kind == HonourKind.Mvp) Mvps[(honour.Tournament, honour.Year)] = id;
        }
        return !HasMvps;
    }

    /// <summary>Who won it last: this year if it is over, else the latest year with a winner. Null if there is none, as always for tier 3 and 4 before the end.</summary>
    internal TournamentChampion? LastChampion(YearEvent of)
    {
        if (of.IsOver)
        {
            var winner = of.Event.FinalList.Snapshot().Find(f => f.Place == 1)?.TeamId;
            return string.IsNullOrEmpty(winner) ? null : new(of.End.Year, DataTeams.Get(winner), PlayerOf(of.Event.MVPId));
        }
        if (!Winners.TryGetValue(of.Name, out var list) || !list.Any(w => w.Year < Today.Year)) return null;
        var (year, team) = list.Where(w => w.Year < Today.Year).MaxBy(w => w.Year);
        return new(year, DataTeams.Get(team), PlayerOf(Mvps.GetValueOrDefault((of.Name, year))));
    }

    private static DataPlayer? PlayerOf(string? id) => string.IsNullOrEmpty(id) ? null : DataPlayers.Get(id);

    /// <summary>Everyone who won the tournament of this name, the latest first.</summary>
    internal IReadOnlyList<TournamentChampion> ChampionsOf(string name)
    {
        var now = Events.Where(e => e.IsOver && e.Name == name).Reverse().Select(LastChampion).OfType<TournamentChampion>();
        var before = (Winners.GetValueOrDefault(name) ?? new()).Where(w => w.Year < Today.Year).OrderByDescending(w => w.Year)
            .Select(w => new TournamentChampion(w.Year, DataTeams.Get(w.Team), PlayerOf(Mvps.GetValueOrDefault((name, w.Year)))));
        return now.Concat(before).ToList();
    }

    /// <summary>The best place of our main team there in any year, first to third. The game keeps no others.</summary>
    internal (int Place, int Year)? OurBest(YearEvent of)
    {
        if (Main == null) return null;
        var places = (TeamStatsDatabase.Get(Main.Id)?._careerHonours.Snapshot() ?? new()).Where(h => h.TournamentName == of.Name && h.Place is >= 1 and <= 3).ToList();
        return places.Count == 0 ? null : places.OrderBy(h => h.Place).ThenByDescending(h => h.Year).Select(h => (h.Place, h.Year)).First();
    }

    /// <summary>Every Major of the career up to this one, as its year and its place in that year.</summary>
    internal IReadOnlyList<(int Year, int Place)> MajorsUntil(YearEvent major)
    {
        var found = new List<(int, int)>();
        for (var year = Statistics.FirstYear; year < Today.Year; year++)
            for (var i = 0; i < (Majors.TryGetValue(year, out var names) ? names.Count : 0); i++) found.Add((year, i));
        var now = Events.Where(e => e.Tier == TournamentType.Major).ToList();
        for (var i = 0; i <= now.IndexOf(major); i++) found.Add((Today.Year, i));
        return found;
    }
}
