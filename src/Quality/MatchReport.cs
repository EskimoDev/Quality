using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>What there is to know about both teams before a match, behind a button in the window before it. It only reads.</summary>
internal sealed class MatchReport
{
    internal const int FewMaps = 5;
    private const int Months = 6, LastResults = 5, LastMeetings = 3;

    private sealed record TeamForm(DataTeam Team, List<string> History, TeamStats Stats, List<(DataPlayer Player, PlayerStats Stats)> Squad, List<DataMatch> Results);
    private sealed record Report(DateTime From, DateTime To, TeamForm Ours, TeamForm Theirs, List<DataMatch> Meetings, WinChance? Chance);

    private readonly ConfigEntry<bool> _button, _byItself, _chance;
    private static ConfigEntry<bool>? _shownButton;

    /// <summary>Whether the window before a match gets the Report button.</summary>
    internal static bool ButtonShown => _shownButton?.Value == true;
    private string? _opened;

    internal MatchReport(ConfigFile file)
    {
        _shownButton = _button = file.Bind("Ratings", "MatchReport", false, "Adds a button to the window before a match that opens a report on both teams.");
        _byItself = file.Bind("Ratings", "OpenMatchReport", false, "Opens the report by itself, once for each match. Needs MatchReport.");
        _chance = file.Bind("Ratings", "WhyThisWinChance", false, "Shows in the report what raises or lowers the game's win chance. Needs MatchReport.");
        MatchPanels.Add(Plugin.Id, () => _button.Value && !CupLive.IsPreview, AddButton, 1);
        GameEvents.CareerOpened += () => _opened = null;
        WinRecord.Start();
    }

    internal void AddRows() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Ratings"))
        .Header(T("Match report"))
        .Toggle(T("Report before a match"), _button, T("A button in the window before a match. It shows how both teams do on each map, their line-ups, last results and earlier meetings."))
        .Group(() => _button.Value, page => page
            .Toggle(T("   Open it by itself"), _byItself, T("Once for each match."))
            .Toggle(T("   Why this win chance"), _chance, T("Starts the report with the points behind the game's percentage, such as form and map training, and how often you really win at each percentage.")));

    private void AddButton(DataMatch match, Panel panel)
    {
        void Open() => Show(Make(match));
        panel.Button(T("Report"), Open);
        // Not over the odds, when the panels are drawn again for them.
        if (!_byItself.Value || ModMenu.IsOpen || MatchPanels.ShowsOdds || _opened == match.Id) return;
        Open();
        _opened = match.Id;
    }

    private Report Make(DataMatch match)
    {
        var to = new DateTime(GlobalValues.CurrentDate.Ticks);
        var from = to.AddMonths(-Months);
        var first = DataTeam.IsOwnedByUser(match.Team1Id);
        var ours = FormOf(first ? match.Team1 : match.Team2, from, to);
        var theirs = FormOf(first ? match.Team2 : match.Team1, from, to);
        return new(from, to, ours, theirs, Newest(ours.History.Intersect(theirs.History), LastMeetings),
            _chance.Value ? WinChance.Of(match, ours.Team, theirs.Team) : null);
    }

    private static TeamForm FormOf(DataTeam team, DateTime from, DateTime to)
    {
        // The game's own list of the team's matches, oldest first. It saves reading everyone's matches month by month.
        var history = TeamStatsDatabase.Get(team.Id)?.OverAll?._matchHistory.Snapshot() ?? new List<string>();
        var squad = team.GetMainSquadPlayers().Snapshot().Select(p => (Player: p, Stats: Ratings.InTournaments(p, from, to))).OrderByDescending(p => p.Stats.Rating).ToList();
        return new(team, history, TeamStats.InTournaments(team.Id, from, to), squad, Newest(history, LastResults));
    }

    private static List<DataMatch> Newest(IEnumerable<string> history, int count) =>
        history.Reverse().Select(id => MatchStorage.Get(id))
            .Where(m => m is { IsMatchOver: true } && m.Type is not (TypeMatch.TRAINING or TypeMatch.QUALIFICATION)).Take(count).ToList();

    private static void Show(Report report)
    {
        // A new window each time, so nothing holds on to the report once it is closed.
        var window = ModMenu.Window(Plugin.Id, Mark("Match report"));
        if (report.Chance is { } chance)
            window
                .Header(T("Why this win chance")).Panel(panel => chance.Draw(panel, report.Ours.Team.Name, report.Theirs.Team.Name))
                .Header(T("How often you really win")).Panel(WinRecord.Draw);
        window
            .Note(T($"Maps and ratings use whole tournaments that ended or were under way from {report.From:d MMMM yyyy} to {report.To:d MMMM yyyy}, excluding qualifiers. Player ratings follow the player across teams. Grey numbers come from fewer than {FewMaps} maps."))
            .Header(T("Maps")).Panel(panel => DrawMaps(panel, report))
            .Header(T("Line-ups")).Panel(panel => DrawSquads(panel, report))
            .Header(T("Last results")).Panel(panel => DrawResults(panel, report))
            .Header(T("Earlier meetings")).Panel(panel => DrawMeetings(panel, report));
        ModMenu.Open(window);
    }

    private static void DrawMaps(Panel panel, Report report)
    {
        var (ours, theirs) = (report.Ours, report.Theirs);
        var (ourMaps, theirMaps) = (ours.Stats.Maps, theirs.Stats.Maps);
        panel.Numbers(Total(ours), Total(theirs));
        panel.Table(new("", 200f), new(ours.Team.Name, 260f, Right: true), new(theirs.Team.Name, 260f, Right: true), new("", 60f), new(T("Better on it")));
        foreach (var (map, us, them, gap) in GlobalValues.MapPool.Select(Compare).OrderByDescending(m => m.Gap ?? -2))
            panel.Row(new Cell[]
            {
                $"{map}", Share(us), Share(them), "",
                gap == null ? new(T("Too few maps"), Tone.Soft) : gap >= 0.1m ? new(ours.Team.Name, Tone.Good) : gap <= -0.1m ? new(theirs.Team.Name, Tone.Bad) : new(T("About even"), Tone.Soft),
            });

        (MapType Map, (int Played, int Won) Us, (int Played, int Won) Them, decimal? Gap) Compare(MapType map)
        {
            var (us, them) = (On(ourMaps, map), On(theirMaps, map));
            var difference = (long)us.Won * them.Played - (long)them.Won * us.Played;
            return (map, us, them, Math.Min(us.Played, them.Played) < FewMaps ? null : (decimal)difference / ((long)us.Played * them.Played));
        }

        static (int Played, int Won) On(IReadOnlyList<(MapType Map, int Played, int Won)> maps, MapType map)
        {
            var found = maps.FirstOrDefault(m => m.Map == map);
            return (found.Played, found.Won);
        }

        static Cell Share((int Played, int Won) map) =>
            map.Played == 0 ? new("-", Tone.Soft) : new(T($"{(double)map.Won / map.Played:P0} of {map.Played}"), map.Played < FewMaps ? Tone.Soft : Tone.Normal);

        static (Cell, string) Total(TeamForm team)
        {
            var (played, won) = (team.Stats.MapsPlayed, team.Stats.MapsWon);
            return (played == 0 ? new("-", Tone.Soft) : new(T($"{(double)won / played:P0}"), played < FewMaps ? Tone.Soft : Tone.Normal), T($"of {played} maps won by {team.Team.Name}"));
        }
    }

    private static void DrawSquads(Panel panel, Report report)
    {
        SideBySide(panel, report, T("Maps"), T("Rating"), team => team.Squad.Select(p => new Cell[]
        {
            Cell.Player(p.Player.Id), p.Player.Nick, new($"{p.Stats.Maps}", p.Stats.Maps < FewMaps ? Tone.Soft : Tone.Normal),
            p.Stats.Maps == 0 ? new("-", Tone.Soft) : p.Stats.Maps < FewMaps ? new(T($"{p.Stats.Rating:0.00}"), Tone.Soft) : Cell.Rating(p.Stats.Rating),
        }).ToList());
    }

    private static void DrawResults(Panel panel, Report report)
    {
        if (report.Ours.Results.Count + report.Theirs.Results.Count == 0)
        {
            panel.Note(T("Neither team has played a match yet."));
            return;
        }
        SideBySide(panel, report, T("Date"), T("Score"), team => team.Results.Select(match =>
        {
            var rival = match.Team1Id == team.Team.Id ? match.Team2Id : match.Team1Id;
            return new Cell[] { Cell.Team(rival), DataTeams.Get(rival)?.Name ?? "", new(T($"{DateOf(match):d MMM}"), Tone.Soft), Score(match, team.Team.Id) };
        }).ToList());
    }

    private static void DrawMeetings(Panel panel, Report report)
    {
        if (report.Meetings.Count == 0)
        {
            panel.Note(T("They haven't met before."));
            return;
        }
        var ours = report.Ours.Team;
        panel.Table(new(T("Date"), 160f), new(T("Tournament")), new(T("Winner"), 290f), new(T("Score"), 90f, Right: true));
        foreach (var match in report.Meetings)
            panel.Row(new Cell[]
            {
                new(T($"{DateOf(match):d MMM yyyy}"), Tone.Soft), DataTournaments.Get(match.TournamentId)?.Name ?? "",
                match.WinnerId == ours.Id ? ours.Name : report.Theirs.Team.Name, Score(match, ours.Id),
            });
    }

    /// <summary>Our team on the left and theirs on the right, each with a picture, a name and two more columns.</summary>
    private static void SideBySide(Panel panel, Report report, string third, string fourth, Func<TeamForm, List<Cell[]>> rowsOf)
    {
        var (left, right) = (rowsOf(report.Ours), rowsOf(report.Theirs));
        panel.Table(new("", 44f), new(report.Ours.Team.Name, 290f), new(third, 80f, Right: true), new(fourth, 90f, Right: true), new(""),
            new("", 44f), new(report.Theirs.Team.Name, 290f), new(third, 80f, Right: true), new(fourth, 90f, Right: true));
        for (var i = 0; i < Math.Max(left.Count, right.Count); i++)
            panel.Row(At(left, i).Append(new Cell("")).Concat(At(right, i)).ToArray());

        static Cell[] At(List<Cell[]> rows, int i) => i < rows.Count ? rows[i] : new Cell[] { "", "", "", "" };
    }

    private static DateTime DateOf(DataMatch match) => new(match.Date.Ticks);

    /// <summary>The score with this team's maps first, green if it won.</summary>
    private static Cell Score(DataMatch match, string teamId) =>
        new(match.Team1Id == teamId ? $"{match.Team1Score}-{match.Team2Score}" : $"{match.Team2Score}-{match.Team1Score}", match.WinnerId == teamId ? Tone.Good : Tone.Bad);
}
