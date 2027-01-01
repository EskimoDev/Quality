using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>A page about any team: line-up, rank over the whole career, matches, who played for it and trophies. It only reads.</summary>
internal sealed class TeamPage
{
    private const int Top = 30;
    private static string[] Parts => new[] { T("World ranking"), T("Matches"), T("Roster"), T("Trophies") };

    /// <summary>A match still to be played, or a tournament that hasn't started. Then there is no opponent or format yet.</summary>
    internal sealed record Coming(DateTime Date, string? RivalId, string Tournament, SeriesType? Series, string TournamentId);

    private readonly ConfigEntry<bool> _on;
    private readonly ModPage _page;
    private readonly LastMatches _matches = new();
    private (string Team, long Day, int Place, int Points, int Years, bool Reading) _monthsFor;
    private List<RankingMonth> _months = new();
    private int _part;
    private string? _wholeRosterOf; // The team with everyone on the roster shown.

    internal TeamPage(ConfigFile file)
    {
        GameEvents.CareerOpened += () => { _monthsFor = default; _part = 0; _wholeRosterOf = null; };
        _on = file.Bind("Ratings", "TeamPage", true, "Adds an Overview button on Squad and beside the ERS graphs.");
        _page = ModPages.Add(Plugin.Id, "team", page => T($"{ErsHistory.TeamOf(page).Name}: overview"), Draw);
        TeamButtons.Add(Plugin.Id, T("Overview"), team => _page.Open(team), () => _on.Value, onSquad: true);
        _on.SettingChanged += (_, _) => TeamButtons.Refresh();
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
        .Toggle(T("Team overview"), _on, T("A page about any team, with its line-up, ranking, matches, roster over the years and trophies. Open it with Overview on Squad or beside the ERS graph on Organization and Statistics."));

    /// <summary>Opens the page about a team. With the option off, the game's own.</summary>
    internal void Open(DataTeam team)
    {
        if (_on.Value) _page.Open(team);
        else GamePages.OpenTeam(team);
    }

    /// <summary>The place in the world ranking, or 0. The game gives the highest number there is to a team that isn't in it.</summary>
    internal static int PlaceOf(DataTeam team) => DataTeams.GetERSPlace(team) is var at and < int.MaxValue ? at : 0;

    private void Draw(ModPage page, Panel panel)
    {
        var team = ErsHistory.TeamOf(page);
        var place = PlaceOf(team);
        var months = MonthsOf(team, place);
        var squad = team.GetMainSquadPlayers().Snapshot();
        var honours = Honours.OfTeam(team.Id);

        panel.Profile(Cell.Team(team.Id), team.Name, Facts(team, place, months, squad));
        if (honours.Count == 0) panel.Note(T("No trophies yet."));
        else panel.Trophies(honours.GroupBy(h => h.Kind).Select(PlayerCareer.Trophy).ToList(), _ => { _part = Parts.Length - 1; page.Refresh(); });
        if (squad.Count == 0) panel.Note(T("Nobody is in the line-up."));
        else panel.Photos(squad.Select(Person).ToList());
        panel.Space().Tabs(Parts, _part, part => { _part = part; page.Refresh(); });

        switch (_part)
        {
            case 0:
                ErsHistory.DrawHistory(panel, team, place, months, page.Refresh);
                if (months.Count > 1) panel.Note(T("The game notes the ranking once a month, so the time in the top 30 is in months and not in weeks."));
                break;
            case 1: DrawMatches(page, panel, team); break;
            case 2: Roster.Draw(panel, team, _wholeRosterOf == team.Id, page.Refresh, () => { _wholeRosterOf = team.Id; page.Refresh(); }); break;
            default: DrawTrophies(panel, team, honours); break;
        }
        panel.Buttons((T("Team Squad"), () => GamePages.OpenTeam(team)));
    }

    /// <summary>Kept until something changes, because the page is drawn every frame while it reads older matches.</summary>
    private List<RankingMonth> MonthsOf(DataTeam team, int place)
    {
        var now = (team.Id, GlobalValues.CurrentDate.Date.Ticks, place, team.ERS, Seasons.Years.Count, Seasons.IsReading);
        if (now != _monthsFor) (_monthsFor, _months) = (now, ErsHistory.Months(team, place));
        return _months;
    }

    private static (string, Cell)[] Facts(DataTeam team, int place, List<RankingMonth> months, List<DataPlayer> squad)
    {
        var there = months.Count(m => m.Place <= Top);
        var top = T(months.Count, $"{there} of 1 month", $"{there} of {months.Count} months");
        if (months.Any(m => !m.IsExact)) top = T($"about {top}");
        if (Seasons.IsReading) top = T($"{top} so far");
        // An academy has the staff of its club.
        var coach = OrganizationWindow.ResolveStaffTeamId(team) is { Length: > 0 } club ? DataStaffs.GetByRoleAndTeam(StaffRole.Coach, club) : null;
        var facts = new List<(string, Cell)>
        {
            (T("World rank"), place > 0 ? $"#{place}" : new Cell("-", Tone.Soft)),
            (T($"In the top {Top}"), months.Count == 0 ? new Cell("-", Tone.Soft) : top),
            (T("Average age"), squad.Count == 0 ? new Cell("-", Tone.Soft) : T($"{squad.Average(p => p.Age):0.0}")),
            (T("Coach"), coach == null ? new Cell(T("None"), Tone.Soft) : string.IsNullOrEmpty(coach.Nick) ? $"{coach.Name} {coach.Surname}".Trim() : coach.Nick),
        };
        if (!string.IsNullOrEmpty(team.Country)) facts.Insert(0, (T("Country"), Cell.Flag(team.Country) with { Text = Translations.Country(team.Country) }));
        if (Finances.FansOf(team) is var (fans, loyal)) facts.Add((T("Fans"), T($"{fans:N0} ({100 * loyal / fans:0}% loyal)")));
        return facts.ToArray();
    }

    private static (Cell, string, string, Action?) Person(DataPlayer player)
    {
        var year = Seasons.Of(player.Id, Seasons.ThisYear)?.All ?? default;
        return (Cell.Player(player.Id), player.Nick, $"{PlayerCareer.RoleOf(player)}\n{(year.Maps == 0 ? T("No maps this year") : T($"Rating {year.Rating:0.00} this year"))}", () => GamePages.OpenPlayer(player));
    }

    private void DrawMatches(ModPage page, Panel panel, DataTeam team)
    {
        var coming = ComingFor(team);
        if (coming.Count == 0) panel.Note(T("No coming matches yet. A team that goes through to the next stage of a tournament is listed again once that stage has started."));
        else
        {
            panel.Table(new(T("Date"), 130f), new("", 44f), new(T("Coming match")), new(T("Tournament")), new(T("Format"), 110f, Right: true));
            foreach (var (date, rival, tournament, series, _) in coming)
                panel.Row(new Cell[]
                {
                    new(T($"{date:d MMM yyyy}"), Tone.Soft), rival == null ? "" : Cell.Team(rival), rival == null ? new Cell(T("Not drawn yet"), Tone.Soft) : DataTeams.Get(rival)?.Name ?? "",
                    new(tournament, Tone.Soft), series is { } maps ? T($"Best of {(int)maps}") : "",
                }, onClick: OpenRival(rival));
            panel.Note(T("Without a format, the date is the day the tournament starts."));
        }

        panel.Space();
        _matches.Draw(page.Refresh, panel, team.Id, TeamStatsDatabase.Get(team.Id)?.OverAll?._matchHistory, match =>
        {
            if (match.Team1Id != team.Id && match.Team2Id != team.Id) return null;
            var result = LastMatches.Seen(match, match.Team1Id == team.Id);
            return result with { OnClick = OpenRival(result.RivalId) };
        }, T($"The last {LastMatches.Most} matches. Qualifiers and scrims are left out."), id => Seasons.KnownTournamentName(id, team.Id));
    }

    private Action? OpenRival(string? id) => !string.IsNullOrEmpty(id) && DataTeams.Get(id) != null
        ? () => { if (DataTeams.Get(id) is { } rival) _page.Open(rival); } : null;

    /// <summary>The game makes a match on the day itself, so later ones come from the brackets of the tournaments the team is in.</summary>
    internal static List<Coming> ComingFor(DataTeam team)
    {
        var found = new List<Coming>();
        foreach (var tournament in Invitations.Scheduled)
        {
            if (tournament.State == TournamentState.Finished || !tournament.Participants.TryGetValue(team.Id, out var entry)) continue;
            if (tournament.State != TournamentState.InProgress)
            {
                found.Add(new(new(tournament.DateStart.Ticks), null, entry.EntryState == TournamentEntryState.InQualifier ? T($"{tournament.Name}, if they qualify") : tournament.Name, null, tournament.Id));
                continue;
            }
            if (tournament.CurrentStage is not { Rounds: { } rounds } stage) continue;
            // A Swiss round is drawn again on the day itself, and so is the first round of any stage.
            var drawn = stage.Round > 0 && stage.TryCast<SwissStage>() == null;
            foreach (var round in rounds)
            {
                // Creating matches moves Round on before those matches are played.
                if (round.Key < stage.Round - 1) continue;
                foreach (var bucket in round.Value.Snapshot())
                    foreach (var pair in bucket.Pairs.Snapshot())
                    {
                        if (pair.Team1Id != team.Id && pair.Team2Id != team.Id) continue;
                        var rival = pair.Team1Id == team.Id ? pair.Team2Id : pair.Team1Id;
                        if (string.IsNullOrEmpty(rival)) rival = null;
                        if (pair.HasMatch)
                        {
                            if (MatchStorage.Get(pair.MatchId) is not { IsMatchOver: false } match) continue;
                            if (match.Team1Id == team.Id) found.Add(new(new(match.Date.Ticks), match.Team2Id, tournament.Name, match.SeriesType, tournament.Id));
                            else if (match.Team2Id == team.Id) found.Add(new(new(match.Date.Ticks), match.Team1Id, tournament.Name, match.SeriesType, tournament.Id));
                        }
                        else if (round.Key >= stage.Round)
                            found.Add(new(new(bucket.DateTime.Ticks), drawn && round.Key == stage.Round ? rival : null, tournament.Name, bucket.SeriesType, tournament.Id));
                    }
            }
        }
        return found.OrderBy(m => m.Date).ToList();
    }

    private static void DrawTrophies(Panel panel, DataTeam team, IReadOnlyList<Honour> honours)
    {
        PlayerCareer.DrawAccolades(panel, honours, T("Nothing won yet. This page lists Majors, tier 1 and tier 2 wins, and second places in tier 2."));
        // Careers from before the game kept these only have a count.
        if (TeamStatsDatabase.Get(team.Id) is { } stats && stats.GetTotalPlaces(1) - stats._careerHonours.Snapshot().Count(h => h.Place == 1) is > 0 and var older)
            panel.Note(T(older, "The game doesn't say which tournaments 1 older win was in, so it isn't listed.",
                $"The game doesn't say which tournaments {older} older wins were in, so they aren't listed."));
    }
}
