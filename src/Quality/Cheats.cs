using System;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Optional cheats. Nothing here does anything until the player turns cheats on.</summary>
internal sealed class Cheats
{
    private enum Budget { Transfers, Wages, Marketing, Operating }
    private enum Squad { MainTeam, Academy }

    private static readonly int[] Amounts = { 100_000, 1_000_000, 10_000_000, 100_000_000 };

    private readonly ConfigEntry<bool> _on, _inviteMain, _inviteAcademy;
    private readonly ConfigEntry<int> _pointsMain, _pointsAcademy;
    private int _amount = 1;
    private Budget _budget;
    private Squad _squad;
    private string _result = "";
    private (bool, int, int) _applied;

    internal Cheats(ConfigFile file)
    {
        const string s = "Cheats";
        _on = file.Bind(s, "Enabled", false, "Turns the cheats on.");
        _pointsMain = file.Bind(s, "MainTeamRankingPoints", 0, "Fewest ERS ranking points the main team can have. 0 leaves the game's own figure.");
        _pointsAcademy = file.Bind(s, "AcademyRankingPoints", 0, "Fewest ERS ranking points the academy can have. 0 leaves the game's own figure.");
        _inviteMain = file.Bind(s, "MainTeamAlwaysInvited", false, "Invites the main team to every tournament.");
        _inviteAcademy = file.Bind(s, "AcademyAlwaysInvited", false, "Invites the academy to every tournament.");

        _applied = (_on.Value, _pointsMain.Value, _pointsAcademy.Value);
        Career.MinimumRankingPoints += team => _on.Value ? (IsMain(team) ? _pointsMain : _pointsAcademy).Value : 0;
        Career.AlwaysInvited += team => _on.Value && (IsMain(team) ? _inviteMain : IsAcademy(team) ? _inviteAcademy : null)?.Value == true;
    }

    private static bool IsMain(DataTeam team) => team.Id == GlobalValues.TeamId;
    private static bool IsAcademy(DataTeam team) => team.Id == GlobalValues.DataTeam?.GetAcademyTeam()?.Id;

    internal void AddPage() => ModMenu.Page(Plugin.Id, "Quality").SubPage("Cheats")
        .Toggle("Cheats", _on, "Money, skill, morale and fitness changes are saved in your career and can't be undone.")
        .Group(() => _on.Value, page => page
            .Header("Money")
            .Choice("Budget", Enum.GetNames<Budget>(), () => (int)_budget, i => _budget = (Budget)i)
            .Choice("Amount", Array.ConvertAll(Amounts, a => $"${a:N0}"), () => _amount, i => _amount = i)
            .Button("Add money", "Add", AddMoney)
            .Header("People")
            .Choice("Team", new[] { "Main team", "Academy" }, () => (int)_squad, i => _squad = (Squad)i, "Who the buttons below apply to.")
            .Button("Player skills and potential", "Set to maximum", () => ForTeam("players at maximum skill", Career.MaxPlayers))
            .Button("Staff skills", "Set to maximum", () => ForTeam("staff at maximum skill", Career.MaxStaff))
            .Button("Morale", "Set to maximum", () => ForTeam("people at best morale", Career.MaxMorale))
            .Button("Injuries, holidays and events", "Bring everyone back", () => ForTeam("people brought back", Career.MakeAvailable))
            .Header("Ranking and invitations")
            .Note("These apply only while they are on. Turn them off and the game's own ranking returns.")
            .Slider("Main team ranking points", _pointsMain, 0, 2500, Points, "The fewest points the main team can have.")
            .Slider("Academy ranking points", _pointsAcademy, 0, 2500, Points, "The fewest points the academy can have.")
            .Toggle("Invite main team to everything", _inviteMain, "Invitations ignore the ranking.")
            .Toggle("Invite academy to everything", _inviteAcademy, "Invitations ignore the ranking."))
        .Status(() => _result)
        .OnClosed(() =>
        {
            var points = (_on.Value, _pointsMain.Value, _pointsAcademy.Value);
            if (points == _applied) return;
            _applied = points;
            Career.RefreshRanking();
        });

    private static string Points(int points) => points == 0 ? "Off" : points.ToString("N0");

    private void AddMoney()
    {
        if (!InCareer()) return;
        Career.AddMoney(_budget switch
        {
            Budget.Wages => BudgetType.WAGE,
            Budget.Marketing => BudgetType.MARKETING,
            Budget.Operating => BudgetType.OPERATIONAL,
            _ => BudgetType.TRANSFER,
        }, Amounts[_amount]);
        _result = $"Added ${Amounts[_amount]:N0} to {_budget}.";
    }

    private void ForTeam(string what, Func<DataTeam, int> cheat)
    {
        if (!InCareer()) return;
        var team = _squad == Squad.MainTeam ? GlobalValues.DataTeam : GlobalValues.DataTeam.GetAcademyTeam();
        _result = team == null ? "Your club has no academy." : $"{team.Name}: {cheat(team)} {what}.";
    }

    private bool InCareer()
    {
        var inCareer = CalendarController.Instance != null && GlobalValues.DataTeam != null;
        if (!inCareer) _result = "Load a career first.";
        return inCareer;
    }
}
