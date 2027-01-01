using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>Puts a <see cref="CareerRecord"/> together from the game and from the years the library has read. It changes nothing.</summary>
internal static class Careers
{
    private const int FewTitles = 3, MostPodiums = 6, EnoughOnMap = 10, EnoughSeasons = 3;

    private static DateTime Start => LoanWatch.DateOf(GlobalValues.StartGameDate);

    /// <summary>
    /// All tournaments of this player, or null while some are missing. Asking has those read, a little in every frame. Opening a year holds up the
    /// game for a moment, so the tournaments wait until all seasons are there and begin with the player's first.
    /// </summary>
    internal static List<PlayerEvent>? EventsOf(string id)
    {
        var seasons = Seasons.Of(id);
        if (!Seasons.AllRead) return null;
        if (seasons.Count == 0) return new();
        try
        {
            // One that goes on into the next year counts there, and that season isn't known yet.
            var today = Home.Today.Date;
            var events = Statistics.EventsOf(id, new(new(seasons.Min(s => s.Year), 1, 1), today)).Where(e => e.End.Year <= today.Year).ToList();
            // The seasons are whole or missing, but the tournaments of a year come one after another. All are there once both have the same maps.
            return seasons.All(s => events.Where(e => e.End.Year == s.Year).Sum(e => e.Line.Stats.Maps) == s.All.Maps) ? events : null;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The tournaments of a career could not be read, so some of its numbers are left out: {e.Message}");
            return null;
        }
    }

    /// <summary>A last season's place in the top 20 is announced in January, often after the email. It is looked up each time the card is drawn.</summary>
    internal static CareerRecord WithTop20(CareerRecord career)
    {
        var places = Top20Of(Honours.Of(career.Player));
        return career with
        {
            Seasons = career.Seasons.Select(s => s.Top20 == null && places.TryGetValue(s.Year, out var place) ? s with { Top20 = place } : s).ToList(),
            Cups = CupTitles.Of(career.Player, career.LastDay),
        };
    }

    private static Dictionary<int, int> Top20Of(IEnumerable<Honour> honours) => honours.Where(h => h.Kind == HonourKind.Top20).ToDictionary(h => h.Year, h => h.Place);

    /// <param name="events">From <see cref="EventsOf"/>. Without them the numbers that need them are left out.</param>
    internal static CareerRecord Of(DataPlayer player, DateTime lastDay, List<PlayerEvent>? events)
    {
        var id = player.Id;
        var honours = Honours.Of(id);
        var seasons = Seasons.Of(id).Where(s => s.All.Maps > 0).OrderBy(s => s.Year).ToList();
        var stays = StaysOf(player, lastDay);

        var wins = HallPlayer.ResultsOf(new(0, id, player, honours))
            .Select(r => new CareerWin(r.Year, r.Tier, r.Tournament, r.Logo, r.Place > 0 ? r.Place : null, r.Mvp, TeamAt(r.Year, r.Tier, r.Tournament))).ToList();
        var top20 = Top20Of(honours);
        var best = seasons.Count < EnoughSeasons ? null : HallOfFame.FullSeasons(seasons).FirstOrDefault();
        var rows = seasons.Select(s => s.Year).Concat(wins.Select(w => w.Year)).Concat(top20.Keys).Distinct().OrderBy(y => y).Select(year =>
        {
            var season = seasons.Find(s => s.Year == year);
            return new CareerSeason(year, season?.All.Maps, season == null ? null : Math.Round(season.All.Rating, 2), top20.TryGetValue(year, out var place) ? place : null, season != null && season == best);
        }).ToList();

        var podiums = wins.Count(w => w.IsTitle) >= FewTitles ? new() : seasons.SelectMany(s => Honours.Placings(id, s.Year))
            .Where(p => p.Place is 2 or 3 && !wins.Any(w => w.Year == p.Year && w.Tier == p.Tier && w.Name == p.Tournament))
            .OrderBy(p => HallPlayer.Order(p.Tier)).ThenBy(p => p.Place).ThenByDescending(p => p.Year).Take(MostPodiums)
            .Select(p => new CareerWin(p.Year, p.Tier, p.Tournament, p.LogoKey, p.Place, false, TeamAt(p.Year, p.Tier, p.Tournament))).ToList();

        var read = Seasons.Years;
        var unread = Seasons.AllRead ? new() : Enumerable.Range(Start.Year, lastDay.Year - Start.Year + 1).Where(y => !read.Contains(y)).ToList();

        var birth = LoanWatch.DateOf(player.BirthDate);
        var isWhole = birth.Year > 1 && birth.AddYears(16) > Start; // Nobody plays in the game's tournaments before that.
        int? since = rows.Count == 0 ? null : !isWhole && stays.Count > 0 && stays[0].From == null ? Start.Year : rows[0].Year;
        var left = player.Contract?.Departures.Snapshot().LastOrDefault(d => !string.IsNullOrEmpty(d.TeamOutput))?.TeamOutput ?? stays.LastOrDefault(s => s.Team != "")?.Team;

        return new CareerRecord(id, player.Nick, $"{player.Name} {player.Surname}".Trim(), birth.Year > 1 ? AgeOn(lastDay, birth) : null, lastDay,
            left, stays.Count > 0 && stays[^1].Team == "", NextOf(player), since, isWhole, rows, unread, stays, wins, podiums, NumbersOf(id, seasons, events), HomeOf(stays, wins, events))
            { Cups = CupTitles.Of(id, lastDay) };

        // The game's honours don't say for whom. Without the tournament itself, a season with only one team does.
        string? TeamAt(int year, TournamentType tier, string tournament)
        {
            var team = events?.Find(e => e.End.Year == year && e.Tier == tier && e.Name == tournament)?.Line.TeamId;
            if (string.IsNullOrEmpty(team) && seasons.Find(s => s.Year == year)?.Teams is { Count: 1 } only) team = only[0];
            return string.IsNullOrEmpty(team) ? null : team;
        }
    }

    private static int AgeOn(DateTime day, DateTime birth) => day.Year - birth.Year - (birth.AddYears(day.Year - birth.Year) > day ? 1 : 0);

    /// <summary>The plan is only there until the game has made the new staff member.</summary>
    private static StaffRole? NextOf(DataPlayer player) => player.RetirementStaffPlan switch
    {
        RetirementStaffOutcome.Coach => StaffRole.Coach,
        RetirementStaffOutcome.Analyst => StaffRole.Analyst,
        _ => DataStaffs.Get(RetirementRoll.RetirementStaffId(player.Id))?.Role is (StaffRole.Coach or StaffRole.Analyst) and var role ? role : null,
    };

    /// <param name="events">Null if some are missing.</param>
    private static CareerNumbers? NumbersOf(string id, List<PlayerSeason> seasons, List<PlayerEvent>? events)
    {
        if (seasons.Count == 0) return null;
        var total = seasons.Aggregate(default(PlayerStats), (sum, s) => sum + s.All);
        return new(total.Maps, total.Kills, total.Deaths, Math.Round(total.Rating, 2), Known(total.ClutchesWon), Known(events?.Sum(e => e.Line.Headshots)),
            Known(events?.Sum(e => e.Line.MapsWon)), BestMap(PlayerStatsDatabase.Get(id)?.OverAll));
    }

    private static CareerMap? BestMap(GameStats? total)
    {
        var maps = new List<CareerMap>();
        if (total?._mapStatistics is { } all)
            foreach (var map in all)
                if (map.Value?.OverallStats is { Played: >= EnoughOnMap } results) maps.Add(new($"{map.Key}", results.Played, results.GetStat(ResultType.Win)));
        return maps.Where(m => m.Won > 0).OrderByDescending(m => (double)m.Won / m.Maps).ThenByDescending(m => m.Maps).FirstOrDefault();
    }

    private static int? Known(int? count) => count > 0 ? count : null;

    // Clubs

    /// <summary>Whether they were ever at the user's club or its academy, also on loan.</summary>
    internal static bool WasMine(DataPlayer player) => PeriodsAt(GlobalValues.TeamId, StaysOf(player, Home.Today.Date)).Count > 0;

    /// <summary>Since when a player who is or was just now at the user's club or academy had been there. Null if nothing in the game says so.</summary>
    internal static DateTime? JoinedMine(DataPlayer player)
    {
        if (PeriodsAt(GlobalValues.TeamId, StaysOf(player, Home.Today.Date)).LastOrDefault()?.From is { } day) return day;
        // No move on record brought them. The game's own day is right then, unless they have moved since, such as up from the academy.
        return Roster.Parts(player, Start, Home.Today.Date).Any(p => !string.IsNullOrEmpty(p.Begin)) ? null : JoinDateOf(player);
    }

    /// <summary>The day the game keeps for the current club, and still has right after they left. Null if it has none, or only the day the career began.</summary>
    internal static DateTime? JoinDateOf(DataPlayer player) => LoanWatch.DateOf(player.JoinDate) is { Year: > 1 } day && day.Date != Start.Date ? day : null;

    private static List<CareerStay> StaysOf(DataPlayer player, DateTime lastDay)
    {
        var stays = new List<CareerStay>();
        foreach (var part in Roster.Parts(player, Start, lastDay))
        {
            var team = ClubOf(part.Begin ?? part.End ?? "", part.Club);
            if (part.LoanFrom == null) { Add(team, part.Begin == null ? null : part.From, part.To, part.Price); continue; }

            var (owner, end) = (ClubOf(part.LoanFrom, null), part.Bought?.Day ?? part.To);
            if (stays.Count == 0 || stays[^1].Team != owner) stays.Add(new(owner, null, end, null, new()));
            else stays[^1] = stays[^1] with { To = end };
            if (team != owner) stays[^1].Loans.Add(new(team, part.From, end));
            if (part.Bought is { } deal) Add(team, deal.Day, part.To, deal.Price);
        }
        return stays;

        void Add(string team, DateTime? from, DateTime to, int price)
        {
            // Back from a loan, or a move between the club and its academy. The price is then what ending the loan early cost.
            if (stays.Count > 0 && stays[^1].Team == team) { stays[^1] = stays[^1] with { To = to }; return; }
            // Nothing says where someone was before their first club, and who leaves on the last day wasn't without one.
            if (team == "" && (from is not { } day || (to - day).Days < 2) || from == to) return;
            stays.Add(new(team, from, to, Known(price), new()));
        }
    }

    /// <summary>The user's main team or academy, also one that has closed. Nothing links that to the club any more, but the game disbands no other team.</summary>
    private static bool IsMine(string? team) => !string.IsNullOrEmpty(team) && (DataTeam.IsOwnedByUser(team) || DataTeams.Get(team) is { IsDisbanded: true });

    /// <param name="club">The club above it, if the move named one.</param>
    private static string ClubOf(string team, string? club)
    {
        if (team == Roster.Unknown) return club ?? "";
        if (IsMine(team)) return GlobalValues.TeamId;
        return team != "" && DataTeams.Get(team) is { IsAcademy: true } academy && DataTeam.ResolveOwningClub(academy) is { } owner ? owner.Id : team;
    }

    private static List<CareerPeriod> PeriodsAt(string team, List<CareerStay> stays)
    {
        var periods = new List<CareerPeriod>();
        foreach (var stay in stays)
        {
            foreach (var loan in stay.Loans.Where(l => l.Team == team)) Add(loan.From, loan.To);
            if (stay.Team == team) Add(stay.From, stay.To);
        }
        return periods;

        void Add(DateTime? from, DateTime to)
        {
            if (periods.Count > 0 && periods[^1].To == from) periods[^1] = periods[^1] with { To = to }; // Bought after a loan.
            else periods.Add(new(from, to));
        }
    }

    /// <param name="events">Null if some are missing.</param>
    private static CareerHome? HomeOf(List<CareerStay> stays, List<CareerWin> wins, List<PlayerEvent>? events)
    {
        var periods = PeriodsAt(GlobalValues.TeamId, stays);
        if (periods.Count == 0) return null;
        var own = (events ?? new()).Where(e => IsMine(e.Line.TeamId)).ToList();
        var stats = own.Aggregate(default(PlayerStats), (sum, e) => sum + e.Line.Stats);
        return new(GlobalValues.TeamId, periods, Known(own.Select(e => e.End.Year).Distinct().Count()), Known(stats.Maps), stats.Maps > 0 ? Math.Round(stats.Rating, 2) : null, Count(w => w.IsTitle),
            Count(w => w.IsTitle && w.Tier == TournamentType.Major), Count(w => w.Mvp));

        int? Count(Func<CareerWin, bool> which)
        {
            var some = wins.Where(which).ToList();
            return some.Any(w => w.Team == null) ? null : Known(some.Count(w => IsMine(w.Team)));
        }
    }
}
