using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using QualityLib;
using UnityEngine;

namespace Quality;

/// <summary>Optional cheats. Nothing here does anything until the player turns cheats on.</summary>
internal sealed class Cheats
{
    private enum Budget { Transfers, Wages, Marketing, Operating }
    private enum Squad { MainTeam, Academy }
    private enum Event { LegalCase, MediaRevenue, ScoutReport, ScoutTip, TournamentInvitation }

    private const string DateFormat = "yyyy-MM-dd";

    private static readonly int[] Amounts = { 100_000, 1_000_000, 10_000_000, 100_000_000 };

    private readonly ConfigEntry<bool> _on, _mode, _inviteMain, _inviteAcademy, _together, _offers, _anyAge, _sponsors, _injuries, _morale, _loyal, _scouted, _free, _unlocked, _form, _fit, _cohesion;
    private readonly ConfigEntry<int> _pointsMain, _pointsAcademy, _skipDays;
    private readonly ConfigEntry<MatchOutcome> _matchesMain, _matchesAcademy;
    private readonly ConfigEntry<string> _skipTo;
    private readonly ConfigEntry<KeyCode> _key;
    private int _amount = 1;
    private Budget _budget;
    private Squad _squad;
    private Event _event;
    private string _result = "";
    private (bool, int, int) _applied;

    internal Cheats(ConfigFile file)
    {
        const string s = "Cheats";
        _on = file.Bind(s, "Enabled", false, "Turns the cheats on.");
        _mode = file.Bind(s, "CheatMode", false, "Adds a Cheats button and a hotkey to the game screen.");
        _key = file.Bind(s, "CheatModeKey", KeyCode.F8, "Opens and closes the cheats while cheat mode is on.");
        _pointsMain = file.Bind(s, "MainTeamRankingPoints", 0, "Fewest ERS ranking points the main team can have. 0 leaves the game's own figure.");
        _pointsAcademy = file.Bind(s, "AcademyRankingPoints", 0, "Fewest ERS ranking points the academy can have. 0 leaves the game's own figure.");
        _inviteMain = file.Bind(s, "MainTeamAlwaysInvited", false, "Invites the main team to every tournament.");
        _inviteAcademy = file.Bind(s, "AcademyAlwaysInvited", false, "Invites the academy to every tournament.");
        _together = file.Bind(s, "BothTeamsTogether", false, "Lets the main team and the academy enter the same tournament.");
        _matchesMain = file.Bind(s, "MainTeamMatches", MatchOutcome.Normal, "Whether the main team always wins or loses.");
        _matchesAcademy = file.Bind(s, "AcademyMatches", MatchOutcome.Normal, "Whether the academy always wins or loses.");
        _offers = file.Bind(s, "OffersAccepted", false, "Clubs, players and staff accept your offers.");
        _anyAge = file.Bind(s, "AcademyAnyAge", false, "Lets players of any age join your academy.");
        _sponsors = file.Bind(s, "SponsorsAccept", false, "Sponsors sign whatever your rating.");
        _injuries = file.Bind(s, "NoInjuries", false, "Nobody at your club gets injured or ill.");
        _morale = file.Bind(s, "MoraleHeld", false, "Keeps morale at your club at its best.");
        _form = file.Bind(s, "FormHeld", false, "Keeps your players in top form.");
        _fit = file.Bind(s, "FitnessHeld", false, "Keeps everyone at your club fit and available.");
        _cohesion = file.Bind(s, "FullCohesion", false, "Your players understand each other perfectly.");
        _loyal = file.Bind(s, "LoyalPlayers", false, "Your players never ask to leave, for more playing time or for a higher wage.");
        _scouted = file.Bind(s, "FullyScouted", false, "Shows every skill of every player.");
        _free = file.Bind(s, "FreeShop", false, "Basecamps and everything else in the shop are free.");
        _unlocked = file.Bind(s, "ShopUnlocked", false, "Every item in the shop can be bought.");
        _skipDays = file.Bind(s, "LongestSkip", 7, "The most days one skip can cover. The game's own limit is 7.");
        _skipTo = file.Bind(s, "SkipToDate", "", "A date to skip to, written year-month-day. Empty turns it off.");

        _skipTo.SettingChanged += (_, _) => _result = ""; // Makes room for a warning about the new date.

        _applied = (_on.Value, _pointsMain.Value, _pointsAcademy.Value);
        // Subscribing makes the library change the game, so each cheat only does that once it is first turned on.
        WhenOn(() => _pointsMain.Value > 0 || _pointsAcademy.Value > 0, () => Career.MinimumRankingPoints += team => _on.Value ? (IsMain(team) ? _pointsMain : _pointsAcademy).Value : 0);
        WhenOn(() => _inviteMain.Value || _inviteAcademy.Value, () => Career.AlwaysInvited += team => _on.Value && (IsMain(team) ? _inviteMain : IsAcademy(team) ? _inviteAcademy : null)?.Value == true);
        WhenOn(() => _together.Value, () => Invitations.BothTeamsAllowed += _ => _on.Value && _together.Value);
        WhenOn(() => _matchesMain.Value != MatchOutcome.Normal || _matchesAcademy.Value != MatchOutcome.Normal,
            () => Matches.Outcome += team => !_on.Value ? MatchOutcome.Normal : (IsMain(team) ? _matchesMain : IsAcademy(team) ? _matchesAcademy : null)?.Value ?? MatchOutcome.Normal);
        WhenOn(() => _offers.Value, () => Negotiations.AlwaysAccepted += _ => _on.Value && _offers.Value);
        WhenOn(() => _anyAge.Value, () => AcademyRules.AnyAge += () => _on.Value && _anyAge.Value);
        WhenOn(() => _sponsors.Value, () => Negotiations.SponsorAlwaysSigns += _ => _on.Value && _sponsors.Value);
        WhenOn(() => _injuries.Value, () => People.NeverInjured += _ => _on.Value && _injuries.Value);
        WhenOn(() => _morale.Value, () =>
        {
            People.MoraleHeld += _ => _on.Value && _morale.Value;
            GameEvents.Signed += signing =>
            {
                if (_on.Value && _morale.Value && !signing.IsRenewal && signing.To is { } team && (IsMain(team) || IsAcademy(team)))
                    signing.Person.MentalStatus?.ShiftStatus((int)MentalStatusType.Charged, MentalChangeReason.MoraleRecovery);
            };
        });
        WhenOn(() => _loyal.Value, () => People.NeverUnsettled += _ => _on.Value && _loyal.Value);
        WhenOn(() => _scouted.Value, () => People.FullyScouted += () => _on.Value && _scouted.Value);
        WhenOn(() => _cohesion.Value, () => People.FullCohesion += _ => _on.Value && _cohesion.Value);
        WhenOn(() => _free.Value, () => Shop.Free += () => _on.Value && _free.Value);
        WhenOn(() => _unlocked.Value, () => Shop.Unlocked += () => _on.Value && _unlocked.Value);
        file.SettingChanged += (_, _) => StartWanted();
        StartWanted();
        foreach (var held in new[] { _on, _morale, _form, _fit }) held.SettingChanged += (_, _) => KeepCondition();
        DayAdvance.KeepSkipping += KeepSkipping;
    }

    private readonly List<(Func<bool> IsWanted, Action Start)> _waiting = new();

    private void WhenOn(Func<bool> isWanted, Action start) => _waiting.Add((isWanted, start));

    private void StartWanted()
    {
        if (!_on.Value) return;
        foreach (var cheat in _waiting.Where(c => c.IsWanted()).ToList())
        {
            _waiting.Remove(cheat);
            cheat.Start();
        }
    }

    /// <summary>These wear off as days pass and matches are played, so they are topped up each new day and as soon as they are turned on.</summary>
    internal void KeepCondition()
    {
        if (!_on.Value || CalendarController.Instance == null || GlobalValues.DataTeam == null) return;
        foreach (var team in new[] { GlobalValues.DataTeam, GlobalValues.DataTeam.GetAcademyTeam() })
        {
            if (team == null) continue;
            if (_morale.Value) Career.MaxMorale(team);
            if (_form.Value) Career.MaxForm(team);
            if (_fit.Value) Career.MakeAvailable(team);
        }
    }

    /// <summary>A date still to come decides on its own. Otherwise the longest skip does.</summary>
    private bool? KeepSkipping(int days)
    {
        if (!_on.Value) return null;
        if (SkipTo() is { } date)
        {
            var left = (date - new DateTime(GlobalValues.CurrentDate.Ticks).Date).Days;
            if (left >= 0) return left > 0;
        }
        return _skipDays.Value > 7 ? days < _skipDays.Value : null;
    }

    private DateTime? SkipTo() =>
        DateTime.TryParseExact(_skipTo.Value.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static bool IsMain(DataTeam team) => team.Id == GlobalValues.TeamId;
    private static bool IsAcademy(DataTeam team) => team.Id == GlobalValues.DataTeam?.GetAcademyTeam()?.Id;

    private bool InCheatMode => _on.Value && _mode.Value;

    internal void AddPage()
    {
        var page = ModMenu.Page(Plugin.Id, "Quality").SubPage("Cheats");
        AddRows(page);
        ScreenButtons.Add(Plugin.Id, "Cheats", () => ModMenu.Open(page), () => InCheatMode);
        Hotkeys.Register(Plugin.Id, _key, () => { if (ModMenu.IsOpen) ModMenu.Close(); else ModMenu.Open(page); }, () => InCheatMode);
    }

    private void AddRows(MenuPage cheats) => cheats
        .Toggle("Cheats", _on, "Money, skill, morale and fitness changes are saved in your career and can't be undone.")
        .Group(() => _on.Value, page => page
            .Toggle("Cheat mode", _mode, "Keeps this page one click or key away while you play."))
        .Group(() => InCheatMode, page => page
            .Key("Cheats key", _key, "Opens and closes this page. There is also a Cheats button at the top of the screen."))
        .Group(() => _on.Value, page => page
            .Header("Matches")
            .EnumChoice("Main team matches", _matchesMain, Outcome, "Works for skipped and watched matches.")
            .EnumChoice("Academy matches", _matchesAcademy, Outcome, "Works for skipped and watched matches.")
            .Header("Deals")
            .Toggle("Academy at any age", _anyAge, "Move or sign older players for your academy. You still need room and a deal they accept.")
            .Toggle("Offers always accepted", _offers, "Transfers, loans, contracts and the price you ask when selling. Players who have just moved or agreed to join someone else still refuse."))
        .Group(() => _on.Value && Iamgri.IsHere, page => page
            .Note("With the iamgri mod's Realism Pack, players still refuse a wage far below what they expect."))
        .Group(() => _on.Value, page => page
            .Toggle("Sponsors always sign", _sponsors, "Your rating no longer matters. The game's limit on how many you can have stays.")
            .Toggle("Free shop", _free, "Basecamps, gear and everything else in the shop cost nothing.")
            .Toggle("Unlock the whole shop", _unlocked, "Buy any item, whatever the level of your basecamp."))
        .Group(() => _on.Value && Iamgri.IsHere, page => page
            .Note("The iamgri mod's own shop page keeps items locked, so \"Unlock the whole shop\" does nothing there."))
        .Group(() => _on.Value, page => page
            .Button("Sponsor goals", "Complete all", CompleteGoals)
            .Header("Players and staff")
            .Toggle("See every player's skills", _scouted, "Ignores your scout's level.")
            .Toggle("No injuries or illness", _injuries, "Covers the main team and the academy.")
            .Toggle("Best morale", _morale, "Raises everyone's morale and keeps it there, which also prevents burnout.")
            .Toggle("Top form", _form, "Keeps every player in their best form.")
            .Toggle("Full fitness", _fit, "Everyone is fit every day. Anyone injured, on holiday or at an event comes straight back.")
            .Toggle("Full language cohesion", _cohesion, "Players understand each other perfectly, wherever they are from.")
            .Toggle("Loyal players", _loyal, "Nobody asks to leave, for more playing time or for a higher wage.")
            .Header("Longer skips")
            .Slider("Longest skip", _skipDays, 7, 365, days => days == 7 ? "7 days (normal)" : $"{days} days", "Skips still stop for anything you have to answer.")
            .Text("Skip to date", _skipTo, "Year-month-day, such as 2026-08-31. Leave empty to turn off.")
            .Header("Set off an event")
            .Choice("Event", new[] { "Legal case", "Media revenue", "Scout report", "Scout tip", "Tournament invitation" }, () => (int)_event, i => _event = (Event)i)
            .Button("Selected event", "Send now", SendEvent, "Invitations go to the team chosen below.")
            .Header("Money")
            .Choice("Budget", Enum.GetNames<Budget>(), () => (int)_budget, i => _budget = (Budget)i)
            .Choice("Amount", Array.ConvertAll(Amounts, a => $"${a:N0}"), () => _amount, i => _amount = i)
            .Button("Add money", "Add", AddMoney)
            .Header("Change people now")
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
            .Toggle("Invite academy to everything", _inviteAcademy, "Invitations ignore the ranking.")
            .Toggle("Both teams in one tournament", _together, "Normally only one of them can enter. Sign the second team up with its own invitation in Mail."))
        .Status(() => _result != "" || _skipTo.Value.Trim() == "" || SkipTo() != null ? _result : "Skip to date isn't a date the mod can read. Write it like 2026-08-31.")
        .OnClosed(() =>
        {
            _result = "";
            var points = (_on.Value, _pointsMain.Value, _pointsAcademy.Value);
            if (points == _applied) return;
            _applied = points;
            Career.RefreshRanking();
        });

    private static string Points(int points) => points == 0 ? "Off" : points.ToString("N0");

    private static string Outcome(MatchOutcome outcome) => outcome switch
    {
        MatchOutcome.Win => "Always win",
        MatchOutcome.Lose => "Always lose",
        _ => "Normal",
    };

    private void CompleteGoals()
    {
        if (!InCareer()) return;
        var goals = Trigger.SponsorGoalsMet();
        _result = goals == 0 ? "Your sponsors have no open goals." : $"Completed {goals} sponsor goals.";
    }

    private void SendEvent()
    {
        if (!InCareer()) return;
        _result = _event switch
        {
            Event.LegalCase => Trigger.LegalCase() ? "A legal case has arrived." : "No legal case could be sent.",
            Event.MediaRevenue => Trigger.MediaRevenue() ? "Media revenue has arrived." : "No media revenue could be sent.",
            Event.ScoutReport => Trigger.ScoutReport() ? "Your scout has sent a report." : "You need a scout first.",
            Event.ScoutTip => Trigger.ScoutTip() ? "Your scout has a tip for you." : "You need a scout first.",
            _ => Invite(),
        };
    }

    private string Invite()
    {
        var team = Team();
        if (team == null) return "Your club has no academy.";
        var tournament = Trigger.Invitation(team);
        return tournament == null ? "There is no tournament left to invite you to." : $"{team.Name} is invited to {tournament.Name}.";
    }

    private DataTeam? Team() => _squad == Squad.MainTeam ? GlobalValues.DataTeam : GlobalValues.DataTeam.GetAcademyTeam();

    private void AddMoney()
    {
        if (!InCareer()) return;
        var budget = _budget switch
        {
            Budget.Wages => BudgetType.WAGE,
            Budget.Marketing => BudgetType.MARKETING,
            Budget.Operating => BudgetType.OPERATIONAL,
            _ => BudgetType.TRANSFER,
        };
        var before = DataFinances.Get(budget);
        Career.AddMoney(budget, Amounts[_amount]);
        var added = (long)DataFinances.Get(budget) - before;
        _result = added == 0 ? $"{_budget} is full." : $"Added ${added:N0} to {_budget}.";
    }

    private void ForTeam(string what, Func<DataTeam, int> cheat)
    {
        if (!InCareer()) return;
        var team = Team();
        _result = team == null ? "Your club has no academy." : $"{team.Name}: {cheat(team)} {what}.";
    }

    private bool InCareer()
    {
        var inCareer = CalendarController.Instance != null && GlobalValues.DataTeam != null;
        if (!inCareer) _result = "Load a career first.";
        return inCareer;
    }
}
