using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

internal enum SquadTab { Overview, Form, Contracts }

internal enum SquadGroup { Starters, Bench, Academy }

/// <summary>What a card, a column or a row can show about a player.</summary>
internal enum SquadFigure { Rating, InTeam, Trophies, KillsPerDeath, Maps, Ends, Wage }

internal sealed record SquadPerson(DataPlayer Player, SquadGroup Group);

/// <param name="Order">To sort by. Null for what isn't known, which goes last.</param>
internal readonly record struct SquadValue(string Text, Color Ink, double? Order);

/// <summary>Why the player should look at someone.</summary>
/// <param name="Number">The one thing to see from afar.</param>
internal sealed record SquadNotice(DataPlayer Player, string Text, string Number, Color Ink);

/// <summary>
/// Every number on the Squad page, read once each time the page is drawn. It only reads. Numbers that aren't there yet are three dots, and the
/// page is drawn again when they are.
/// </summary>
internal sealed class SquadFacts
{
    internal const int Places = 10;
    private const double GoodRating = 1.095; // Shown as 1.10.
    private const int EndsSoon = 6; // Months.
    internal const int FewDays = 90; // Of a contract.
    private const int MostNotices = 4, EnoughMaps = 10, EnoughInYear = 20;
    internal const double Fall = 0.15; // Of the rating.

    internal static readonly Color Green = Hex(0x45c468), Orange = Hex(0xf0a63a), Red = Hex(0xf0674f), Grey = Hex(0x9da1ad), Ink = Hex(0xe9ebf0), Light = Hex(0xc9ccd4);

    private readonly StatsAnswer _period, _three, _twelve, _year;
    private readonly int _scout;
    private readonly string? _ownAcademy;
    private readonly Dictionary<(string, SquadFigure), SquadValue> _known = new();

    internal DataTeam Team { get; }
    internal DataTeam? Academy { get; }

    /// <summary>The player's own club or its academy.</summary>
    internal bool IsOwn { get; }

    internal IReadOnlyList<SquadPerson> People { get; }

    /// <summary>How many months back Rating, K/D and Maps go.</summary>
    internal int Months { get; }

    /// <summary>Whether numbers from matches are still missing.</summary>
    internal bool IsReading { get; }

    internal SquadFacts(DataTeam team, int months)
    {
        (Team, Months) = (team, months);
        IsOwn = DataTeam.IsOwnedByUser(team);
        Academy = team.IsAcademy ? null : team.GetAcademyTeam();
        var starters = Known(team.GetMainSquadPlayers());
        var bench = Known(team.GetAllPlayers()).Where(p => starters.All(s => s.Id != p.Id));
        var academy = Academy == null ? new() : Known(Academy.GetAllPlayers()).Where(p => p.TeamId != team.Id).ToList();
        People = starters.Select(p => new SquadPerson(p, SquadGroup.Starters)).Concat(bench.Select(p => new SquadPerson(p, SquadGroup.Bench)))
            .Concat(academy.Select(p => new SquadPerson(p, SquadGroup.Academy))).ToList();

        var today = Home.Today.Date;
        (_twelve, _three, _period, _year, var wasShort) = Read();
        IsReading = Statistics.IsReading;
        // Each question reads on a little, so the last one can have finished what the first ones still lacked.
        if (wasShort && !IsReading) (_twelve, _three, _period, _year, _) = Read();

        (StatsAnswer, StatsAnswer, StatsAnswer, StatsAnswer, bool) Read()
        {
            var twelve = Statistics.In(new(today.AddMonths(-12), today));
            var isShort = Statistics.IsReading;
            var three = Statistics.In(new(today.AddMonths(-3), today)); // For falling form, whatever period is chosen.
            return (twelve, three, months switch { 3 => three, 12 => twelve, _ => Statistics.In(new(today.AddMonths(-months), today)) },
                Statistics.In(new(new DateTime(today.Year, 1, 1), today)), isShort);
        }

        if (IsOwn) return;
        (_scout, _ownAcademy) = (ScoutingRow.GetScoutAbilityLevel(), GlobalValues.DataTeam.GetAcademyTeam()?.Id);

        static List<DataPlayer> Known(Il2CppSystem.Collections.Generic.List<DataPlayer> players) =>
            players.Snapshot().Where(p => p != null).GroupBy(p => p.Id).Select(g => g.First()).ToList();
    }

    internal IEnumerable<SquadPerson> In(SquadGroup group) => People.Where(p => p.Group == group);

    internal static SquadFigure[] FiguresOf(SquadTab tab) => tab switch
    {
        SquadTab.Form => new[] { SquadFigure.Rating, SquadFigure.KillsPerDeath, SquadFigure.Maps },
        SquadTab.Contracts => new[] { SquadFigure.Ends, SquadFigure.Wage },
        _ => new[] { SquadFigure.Rating, SquadFigure.InTeam, SquadFigure.Trophies },
    };

    internal static string NameOf(SquadFigure figure) => figure switch
    {
        SquadFigure.Rating => T("Rating"), SquadFigure.InTeam => T("In the team"), SquadFigure.Trophies => T("Trophies"), SquadFigure.KillsPerDeath => T("K/D"),
        SquadFigure.Maps => T("Maps"), SquadFigure.Ends => T("Contract until"), _ => T("Wage a month"),
    };

    internal SquadValue Value(DataPlayer player, SquadFigure figure)
    {
        if (!_known.TryGetValue((player.Id, figure), out var value)) _known[(player.Id, figure)] = value = Read(player, figure);
        return value;
    }

    private SquadValue Read(DataPlayer player, SquadFigure figure)
    {
        switch (figure)
        {
            case SquadFigure.InTeam: return InTeam(player);
            case SquadFigure.Trophies:
                var won = PlayerStatsDatabase.Get(player.Id)?.GetTotalPlaces(1) ?? 0;
                return new($"{won}", Ink, won);
            case SquadFigure.Ends:
                if (EndOf(player) is not { } end) return new("-", Grey, null);
                return new(T($"{end:MMM yyyy}"), IsOwn && end < Home.Today.Date.AddMonths(EndsSoon) ? Orange : Ink, end.Ticks);
            case SquadFigure.Wage:
                // The Scouting page has a question mark there, too.
                if (IsHidden(player)) return new("?", Grey, null);
                return player.Contract is { IsContract: true } paid ? new(Deal.Money(paid.Salary), Ink, paid.Salary) : new("-", Grey, null);
        }
        return Form(InPeriod(player).Stats, figure, IsReading);
    }

    internal static SquadValue Form(PlayerStats stats, SquadFigure figure, bool reading)
    {
        if (reading) return new("...", Grey, null);
        if (figure == SquadFigure.Maps) return new($"{stats.Maps}", Ink, stats.Maps);
        if (stats.Maps == 0) return new("-", Grey, null);
        if (figure == SquadFigure.Rating) return new(Averages.Two(stats.Rating), stats.Rating >= GoodRating ? Green : Ink, stats.Rating);
        var ratio = (double)stats.Kills / Math.Max(1, stats.Deaths);
        return new(Averages.Two(ratio), Ink, ratio);
    }

    internal PlayerLine InPeriod(DataPlayer player) => _period.Players.GetValueOrDefault(player.Id);
    internal PlayerLine InTwelveMonths(DataPlayer player) => _twelve.Players.GetValueOrDefault(player.Id);
    internal int MapsThisYear(DataPlayer player) => _year.Players.GetValueOrDefault(player.Id).Stats.Maps;

    /// <summary>The maps this team played in the chosen period.</summary>
    internal int TeamMaps => _period.Teams.GetValueOrDefault(Team.Id)?.Maps.Played ?? 0;

    /// <summary>What they won with this club, academy included. The game keeps no list of the smaller tournaments, so those aren't in it.</summary>
    internal int TrophiesHere(DataPlayer player)
    {
        var club = Titles(Honours.OfTeam(Team.Id)).Concat(Academy == null ? Array.Empty<(HonourKind, int, string)>() : Titles(Honours.OfTeam(Academy.Id))).ToHashSet();
        return Titles(Honours.Of(player.Id)).Count(club.Contains);

        static IEnumerable<(HonourKind, int, string)> Titles(IEnumerable<Honour> honours) =>
            honours.Where(h => h.Kind is HonourKind.Major or HonourKind.Tier1 or HonourKind.Tier2).Select(h => (h.Kind, h.Year, h.Tournament));
    }

    /// <summary>Whether the scout can't judge this player. Never for the own club.</summary>
    internal bool IsHidden(DataPlayer player) => !IsOwn && ScoutingVisibility.IsHiddenFromScout(player, GlobalValues.TeamId, _scout, _ownAcademy);

    internal static DateTime? EndOf(DataPlayer player) => player.Contract is { IsContract: true } contract ? LoanWatch.DateOf(contract.EndDate) : null;

    internal static string Days(int days) => T(days, "1 day", $"{days} days");

    // Needs attention

    /// <summary>Who needs a look at the own club, the most urgent first. Each player is there once, for the first reason in this order: health, contract, mood or promise, form.</summary>
    internal IReadOnlyList<SquadNotice> Attention() => People.Select(p => NoticeOf(p.Player)).OfType<(int Kind, double Order, SquadNotice Notice)>()
        .OrderBy(n => n.Kind).ThenBy(n => n.Order).Select(n => n.Notice).Take(MostNotices).ToList();

    private (int Kind, double Order, SquadNotice Notice)? NoticeOf(DataPlayer player)
    {
        var today = Home.Today.Date;
        if (Training.AbsenceOf(player) is { Reason: AbsenceReason.Injured or AbsenceReason.Sick } absence)
        {
            var left = absence.Until is { } until ? Math.Max(0, (until - today).Days) : (int?)null;
            return (0, left ?? 0, new(player, TrainingPage.About(absence), left is { } days ? Days(days) : "", Red));
        }
        if (EndOf(player) is { } end && (end - today).Days is var rest && rest < FewDays)
            return (1, rest, new(player, ContractEngine.IsOnLoan(player) ? T($"Loan ends on {end:d MMMM}") : T($"Contract ends on {end:d MMMM}"), Days(Math.Max(0, rest)), Orange));

        var mood = player.MentalStatus is { } state && state.CurrentStatus < MentalStatusType.Nervous ? StopSkip.NameOf(state.CurrentStatus) : null;
        if (PlusPlaces.ShortOf(player) is { } maps)
        {
            var text = mood == null ? T($"Was promised {maps.Needed} of {maps.Of} maps") : T($"{mood}, was promised {maps.Needed} of {maps.Of} maps");
            return (2, (double)maps.Played / maps.Of, new(player, text, T($"{maps.Played} of {maps.Of}"), Orange));
        }
        if (mood != null) return (2, 1d + (int)player.MentalStatus!.CurrentStatus, new(player, T("The mood is low"), mood, Orange));

        if (RatingsOf(player) is not { } form || form.Year - form.Now < Fall) return null;
        return (3, form.Now - form.Year, new(player, T($"Rating is down, {Averages.Two(form.Year)} over 12 months"), Averages.Two(form.Now), Orange));
    }

    /// <summary>The rating of the last 3 and 12 months, of anyone. Null without enough maps, or while they are read.</summary>
    internal (double Now, double Year)? RatingsOf(DataPlayer player)
    {
        if (IsReading) return null;
        var (now, year) = (_three.Players.GetValueOrDefault(player.Id).Stats, InTwelveMonths(player).Stats);
        return now.Maps < EnoughMaps || year.Maps < EnoughInYear ? null : (now.Rating, year.Rating);
    }

    /// <summary>How long someone has been here. Of those who were here before the career began, the game only knows that it is at least that long.</summary>
    private SquadValue InTeam(DataPlayer player)
    {
        var today = Home.Today.Date;
        var since = IsOwn ? Careers.JoinedMine(player) : Careers.JoinDateOf(player);
        var from = since ?? LoanWatch.DateOf(GlobalValues.StartGameDate);
        var months = (today.Year - from.Year) * 12 + today.Month - from.Month - (today.Day < from.Day ? 1 : 0);
        var (years, order) = (months / 12, (double)(today - from).Days);
        if (since == null) return months < 1 ? new("?", Grey, null) : new(years > 0 ? T(years, "1+ year", $"{years}+ years") : T(months, "1+ month", $"{months}+ months"), Ink, order);
        var days = Math.Max(1, (today - from).Days);
        return new(years > 0 ? ErsHistory.Years(years) : months > 0 ? T(months, "1 month", $"{months} months") : T(days, "1 day", $"{days} days"), Ink, order);
    }

    // Words

    /// <param name="isShort">For a narrow column.</param>
    internal static IReadOnlyList<string> RolesOf(DataPlayer player, bool isShort = false)
    {
        var roles = new List<string>();
        if (player.MainRole == PlayerMainRole.AWPer) roles.Add(T("AWPer"));
        else if (player.MainRole == PlayerMainRole.Rifler) roles.Add(T("Rifler"));
        if (!player.HasSecondRole) return roles;
        var second = player.SecondaryRole;
        if ((second & PlayerSecondaryRole.Support) != 0) roles.Add(T("Support"));
        if ((second & PlayerSecondaryRole.Lurker) != 0) roles.Add(T("Lurker"));
        if ((second & PlayerSecondaryRole.Sniper) != 0) roles.Add(isShort ? T("2nd AWPer") : T("Second AWPer"));
        return roles;
    }

    internal static (string Text, Color Ink) StatusOf(DataPlayer player)
    {
        if (CupDuty.WordsFor(player) is { } duty) return (duty, Orange);
        return player.PhysicalStatus is { } health && health.CurrentStatus != PhysicalStatusType.Active && Training.AbsenceOf(player) is { } absence
            ? (TrainingPage.About(absence), Red) : (T("Active"), Light);
    }

    internal static (string Text, Color Ink) MoodOf(DataPlayer player) => player.MentalStatus is { } mood
        ? (StopSkip.NameOf(mood.CurrentStatus), mood.CurrentStatus <= MentalStatusType.Burnout ? Red : mood.CurrentStatus <= MentalStatusType.Nervous ? Orange : Light) : ("-", Grey);

    /// <summary>The game's own windows with what changed someone's health or mood.</summary>
    internal static void OpenStatus(DataPlayer player) => PopupCreator.Instance.OpenPhysicHistory(player.PhysicalStatus);
    internal static void OpenMood(DataPlayer player) => PopupCreator.Instance.OpenMentalHistory(player.MentalStatus);

    // The club

    /// <summary>What stands at the top right, three to a column.</summary>
    internal IReadOnlyList<(string Label, string Value)> Club()
    {
        var squad = People.Where(p => p.Group != SquadGroup.Academy).Select(p => p.Player).ToList();
        var year = _year.Teams.GetValueOrDefault(Team.Id);
        var maps = year?.Maps ?? default;
        return new[]
        {
            (T("Squad places"), Taken(squad.Count, Team)),
            (T("Academy places"), Academy == null ? "-" : Taken(People.Count - squad.Count, Academy)),
            (T("Squad wages a month"), squad.Any(IsHidden) ? "?" : Deal.Money(squad.Sum(p => p.Contract is { IsContract: true } contract ? (long)contract.Salary : 0L))),
            (T("Prize money this year"), IsReading ? "..." : Deal.Money(PrizeMoneyOf(Team))),
            (T("Maps won and lost this year"), IsReading ? "..." : T($"{maps.Won} - {maps.Played - maps.Won}")),
            (T("Titles this year"), IsReading ? "..." : $"{year?.Titles ?? 0}"),
        };
    }

    /// <summary>The places that are taken. Those who have agreed to come count, as they do for the game.</summary>
    internal static string Taken(int here, DataTeam team)
    {
        var coming = AiMarketRules.CountPendingIncomingTransfers(team);
        return coming > 0 ? T($"{here} + {coming} of {Places}") : T($"{here} of {Places}");
    }

    /// <summary>What the team has won in the tournaments that ended this year. <see cref="Statistics"/> has just gone through the same ones, so none is read from disk.</summary>
    internal static long PrizeMoneyOf(DataTeam team)
    {
        var (first, sum) = (new DateTime(Home.Today.Year, 1, 1), 0L);
        foreach (var tournament in DataTournaments.GetByDateRange(new(first.Ticks), new(first.AddYears(1).AddTicks(-1).Ticks), null).Snapshot())
        {
            if (tournament.State != TournamentState.Finished || tournament.DateEnd.Year != first.Year || tournament.FinalList is not { Count: > 0 } places
                || tournament.Participants?.ContainsKey(team.Id) != true) continue;
            foreach (var place in places.Snapshot())
                if (place?.TeamId == team.Id) sum += place.Money;
        }
        return sum;
    }

    /// <summary>The three bars of the game's page, from 0 to 1.</summary>
    internal (float Health, float Morale, float Cohesion) Bars() => (Team.GetTeamPhysicalState(), Team.GetTeamMoraleState(),
        LanguageCohesion.Calculate(Team.GetMainSquadPlayers().Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>()));
}
