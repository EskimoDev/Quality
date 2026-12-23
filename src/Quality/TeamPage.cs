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
    private static readonly string[] Parts = { "World ranking", "Matches", "Roster", "Trophies" };

    /// <summary>A match still to be played, or a tournament that hasn't started. Then there is no opponent or format yet.</summary>
    private sealed record Coming(DateTime Date, string? RivalId, string Tournament, SeriesType? Series);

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
        _page = ModPages.Add(Plugin.Id, "team", page => $"{ErsHistory.TeamOf(page).Name}: overview", Draw);
        TeamButtons.Add(Plugin.Id, "Overview", team => _page.Open(team), () => _on.Value, onSquad: true);
        _on.SettingChanged += (_, _) => TeamButtons.Refresh();
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage("Ratings")
        .Toggle("Team overview", _on, "A page about any team, with its line-up, ranking, matches, roster over the years and trophies. Open it with Overview on Squad or beside the ERS graph on Organization and Statistics.");

    private void Draw(ModPage page, Panel panel)
    {
        var team = ErsHistory.TeamOf(page);
        // The game gives the highest number there is to a team that isn't in the ranking.
        var place = DataTeams.GetERSPlace(team) is var at and < int.MaxValue ? at : 0;
        var months = MonthsOf(team, place);
        var squad = team.GetMainSquadPlayers().Snapshot();
        var honours = Honours.OfTeam(team.Id);

        panel.Profile(Cell.Team(team.Id), team.Name, Facts(team, place, months, squad));
        if (honours.Count == 0) panel.Note("No trophies yet.");
        else panel.Trophies(honours.GroupBy(h => h.Kind).Select(PlayerCareer.Trophy).ToList(), _ => { _part = Parts.Length - 1; page.Refresh(); });
        if (squad.Count == 0) panel.Note("Nobody is in the line-up.");
        else panel.Photos(squad.Select(Person).ToList());
        panel.Space().Tabs(Parts, _part, part => { _part = part; page.Refresh(); });

        switch (_part)
        {
            case 0:
                ErsHistory.DrawHistory(panel, team, place, months, page.Refresh);
                if (months.Count > 1) panel.Note("The game notes the ranking once a month, so the time in the top 30 is in months and not in weeks.");
                break;
            case 1: DrawMatches(page, panel, team); break;
            case 2: Roster.Draw(panel, team, _wholeRosterOf == team.Id, page.Refresh, () => { _wholeRosterOf = team.Id; page.Refresh(); }); break;
            default: DrawTrophies(panel, team, honours); break;
        }
        panel.Buttons(("Team Squad", () => GamePages.OpenTeam(team)));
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
        var top = $"{(months.Any(m => !m.IsExact) ? "about " : "")}{months.Count(m => m.Place <= Top)} of {months.Count} months{(Seasons.IsReading ? " so far" : "")}";
        // An academy has the staff of its club.
        var coach = OrganizationWindow.ResolveStaffTeamId(team) is { Length: > 0 } club ? DataStaffs.GetByRoleAndTeam(StaffRole.Coach, club) : null;
        var facts = new List<(string, Cell)>
        {
            ("World rank", place > 0 ? $"#{place}" : new Cell("-", Tone.Soft)),
            ($"In the top {Top}", months.Count == 0 ? new Cell("-", Tone.Soft) : top),
            ("Average age", squad.Count == 0 ? new Cell("-", Tone.Soft) : $"{squad.Average(p => p.Age):0.0}"),
            ("Coach", coach == null ? new Cell("None", Tone.Soft) : string.IsNullOrEmpty(coach.Nick) ? $"{coach.Name} {coach.Surname}".Trim() : coach.Nick),
        };
        if (!string.IsNullOrEmpty(team.Country)) facts.Insert(0, ("Country", Cell.Flag(team.Country) with { Text = team.Country }));
        return facts.ToArray();
    }

    private static (Cell, string, string, Action?) Person(DataPlayer player)
    {
        var year = Seasons.Of(player.Id, Seasons.ThisYear)?.All ?? default;
        return (Cell.Player(player.Id), player.Nick, $"{PlayerCareer.RoleOf(player)}\n{(year.Maps == 0 ? "No maps this year" : $"Rating {year.Rating:0.00} this year")}", () => GamePages.OpenPlayer(player));
    }

    private void DrawMatches(ModPage page, Panel panel, DataTeam team)
    {
        var coming = ComingFor(team);
        if (coming.Count == 0) panel.Note("No coming matches yet. A team that goes through to the next stage of a tournament is listed again once that stage has started.");
        else
        {
            panel.Table(new("Date", 130f), new("", 44f), new("Coming match"), new("Tournament"), new("Format", 110f, Right: true));
            foreach (var (date, rival, tournament, series) in coming)
                panel.Row(new Cell[]
                {
                    new($"{date:d MMM yyyy}", Tone.Soft), rival == null ? "" : Cell.Team(rival), rival == null ? new Cell("Not drawn yet", Tone.Soft) : DataTeams.Get(rival)?.Name ?? "",
                    new(tournament, Tone.Soft), series is { } maps ? $"Best of {(int)maps}" : "",
                }, onClick: OpenRival(rival));
            panel.Note("Without a format, the date is the day the tournament starts.");
        }

        panel.Space();
        _matches.Draw(page, panel, team.Id, TeamStatsDatabase.Get(team.Id)?.OverAll?._matchHistory, match =>
        {
            if (match.Team1Id != team.Id && match.Team2Id != team.Id) return null;
            var result = LastMatches.Seen(match, match.Team1Id == team.Id);
            return result with { OnClick = OpenRival(result.RivalId) };
        }, $"The last {LastMatches.Most} matches. Qualifiers and scrims are left out.", id => Seasons.KnownTournamentName(id, team.Id));
    }

    private Action? OpenRival(string? id) => !string.IsNullOrEmpty(id) && DataTeams.Get(id) != null
        ? () => { if (DataTeams.Get(id) is { } rival) _page.Open(rival); } : null;

    /// <summary>The game makes a match on the day itself, so later ones come from the brackets of the tournaments the team is in.</summary>
    private static List<Coming> ComingFor(DataTeam team)
    {
        var found = new List<Coming>();
        foreach (var tournament in Invitations.Scheduled)
        {
            if (tournament.State == TournamentState.Finished || !tournament.Participants.TryGetValue(team.Id, out var entry)) continue;
            if (tournament.State != TournamentState.InProgress)
            {
                found.Add(new(new(tournament.DateStart.Ticks), null, tournament.Name + (entry.EntryState == TournamentEntryState.InQualifier ? ", if they qualify" : ""), null));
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
                            if (match.Team1Id == team.Id) found.Add(new(new(match.Date.Ticks), match.Team2Id, tournament.Name, match.SeriesType));
                            else if (match.Team2Id == team.Id) found.Add(new(new(match.Date.Ticks), match.Team1Id, tournament.Name, match.SeriesType));
                        }
                        else if (round.Key >= stage.Round)
                            found.Add(new(new(bucket.DateTime.Ticks), drawn && round.Key == stage.Round ? rival : null, tournament.Name, bucket.SeriesType));
                    }
            }
        }
        return found.OrderBy(m => m.Date).ToList();
    }

    private static void DrawTrophies(Panel panel, DataTeam team, IReadOnlyList<Honour> honours)
    {
        PlayerCareer.DrawAccolades(panel, honours, "Nothing won yet. This page lists Majors, tier 1 and tier 2 wins, and second places in tier 2.");
        // Careers from before the game kept these only have a count.
        if (TeamStatsDatabase.Get(team.Id) is { } stats && stats.GetTotalPlaces(1) - stats._careerHonours.Snapshot().Count(h => h.Place == 1) is > 0 and var older)
            panel.Note($"The game doesn't say which tournaments {older} older {(older == 1 ? "win was" : "wins were")} in, so {(older == 1 ? "it isn't" : "they aren't")} listed.");
    }
}
