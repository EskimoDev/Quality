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

    private static ConfigEntry<bool> _on = null!, _offers = null!, _loyal = null!, _partners = null!, _rivals = null!, _neutral = null!, _sponsors = null!;
    internal static bool Enabled => _on.Value;
    internal static bool SponsorsSign => _on.Value && _sponsors.Value;
    internal static bool AreOffersAccepted => _on.Value && _offers.Value;
    internal static bool Loyal => _on.Value && _loyal.Value;
    internal static bool Partners => _on.Value && _partners.Value;
    internal static bool Rivals => _on.Value && _rivals.Value;
    internal static bool SetsNeutral => _on.Value && _neutral.Value;

    private readonly ConfigEntry<bool> _mode, _inviteMain, _inviteAcademy, _together, _anyAge, _injuries, _morale, _scouted, _free, _unlocked, _form, _fit, _cohesion;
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
        _partners = file.Bind(s, "ChoosePartners", false, "Name, change or remove a player's partner on their page. Needs QP Personality.");
        _rivals = file.Bind(s, "ChooseRivals", false, "Name or remove a rival on a player's page. Needs Rivalries.");
        _neutral = file.Bind(s, "SetNeutral", false, "Adds Set to neutral to the player page. Needs QP Personality.");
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
        WhenOn(() => _offers.Value, () => Negotiations.AlwaysAccepted += _ => AreOffersAccepted);
        WhenOn(() => _anyAge.Value, () => AcademyRules.AnyAge += () => _on.Value && _anyAge.Value);
        WhenOn(() => _sponsors.Value, () => Negotiations.SponsorAlwaysSigns += _ => SponsorsSign);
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
        WhenOn(() => _loyal.Value, () => People.NeverUnsettled += _ => Loyal);
        WhenOn(() => _scouted.Value, () => People.FullyScouted += () => _on.Value && _scouted.Value);
        WhenOn(() => _cohesion.Value, () => People.FullCohesion += _ => _on.Value && _cohesion.Value);
        WhenOn(() => _free.Value, () => Shop.Free += () => _on.Value && _free.Value);
        WhenOn(() => _unlocked.Value, () => Shop.Unlocked += () => _on.Value && _unlocked.Value);
        file.SettingChanged += (_, _) => StartWanted();
        foreach (var known in new[] { _on, _scouted }) known.SettingChanged += (_, _) => GameParts.Refresh(); // A page may only go on showing what the scout knows.
        StartWanted();
        foreach (var held in new[] { _on, _morale, _form, _fit }) held.SettingChanged += (_, _) => KeepCondition();
        foreach (var link in new[] { _on, _partners, _rivals, _neutral }) link.SettingChanged += (_, _) => PersonTab.Redraw(); // The links on the player page.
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
        var page = ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Cheats"));
        AddRows(page);
        ScreenButtons.Add(Plugin.Id, T("Cheats"), () => ModMenu.Open(page), () => InCheatMode);
        Hotkeys.Register(Plugin.Id, _key, () => { if (ModMenu.IsOpen) ModMenu.Close(); else ModMenu.Open(page); }, () => InCheatMode);
    }

    private static void ChooseCountry()
    {
        if (!Enabled || WorldCup.Coming is not { Provisional.Count: > 0 } cup || WorldCup.Today >= cup.Lock)
        {
            Messages.Show(WorldCup.Cups.Value ? T("No country can be chosen now. The CSWC opens on 1 December, the Nations Masters on 1 November, the January Cup on 2 January, or after the qualifier in a CSWC year, and the May Cup on 1 May, each until its squads lock.")
                : WorldCup.Masters.Value ? T("Choose a country for the CSWC in December or on 1 January, or for the Nations Masters from 1 November until its squads lock.")
                : T("Choose a country in December or on 1 January with the CSWC on."));
            return;
        }
        var window = ModMenu.Window(Plugin.Id, cup.IsSmall ? T($"Choose a country for the {CupPage.EventName(cup.Event)}") : cup.IsMasters ? T("Choose a country for the Nations Masters") : T("Choose a country"));
        foreach (var team in cup.Provisional)
            window.Button(CupPage.NameOf(team.Country), T("Coach"), () =>
            {
                if (WorldCup.Coming != cup || !WorldCup.Choose(team.Country)) return;
                ModMenu.Close();
                Messages.Show(T($"You coach {CupPage.NameOf(team.Country)}"));
            });
        ModMenu.Open(window);
    }

    private void AddRows(MenuPage cheats) => cheats
        .Toggle(T("Cheats"), _on, T("Money, skill, morale and fitness changes are saved in your career and can't be undone."))
        .Group(() => _on.Value, page => page
            .Toggle(T("Cheat mode"), _mode, T("Keeps this page one click or key away while you play.")))
        .Group(() => InCheatMode, page => page
            .Key(T("Cheats key"), _key, T("Opens and closes this page. There is also a Cheats button at the top of the screen.")))
        .Group(() => _on.Value, page => page
            .Header(T("Matches"))
            .EnumChoice(T("Main team matches"), _matchesMain, Outcome, T("Works for skipped and watched matches."))
            .EnumChoice(T("Academy matches"), _matchesAcademy, Outcome, T("Works for skipped and watched matches."))
            .Button(T("CSWC"), T("Choose a country"), ChooseCountry, T("Choose from the provisional field before the squads lock. This works for every national event."))
            .Header(T("Deals"))
            .Toggle(T("Academy at any age"), _anyAge, T("Move or sign older players for your academy. You still need room and a deal they accept."))
            .Toggle(T("Offers always accepted"), _offers, T("Transfers, loans, contracts and the price you ask when selling. Players who have just moved or agreed to join someone else still refuse."))
            .Toggle(T("Sponsors always sign"), _sponsors, T("Your rating no longer matters. The game's limit on how many you can have stays."))
            .Toggle(T("Free shop"), _free, T("Basecamps, gear and everything else in the shop cost nothing."))
            .Toggle(T("Unlock the whole shop"), _unlocked, T("Buy any item, whatever the level of your basecamp."))
            .Button(T("Sponsor goals"), T("Complete all"), CompleteGoals)
            .Header(T("Players and staff"))
            .Toggle(T("See every player's skills"), _scouted, T("Ignores your scout's level."))
            .Toggle(T("No injuries or illness"), _injuries, T("Covers the main team and the academy."))
            .Toggle(T("Best morale"), _morale, T("Raises everyone's morale and keeps it there, which also prevents burnout."))
            .Toggle(T("Top form"), _form, T("Keeps every player in their best form."))
            .Toggle(T("Full fitness"), _fit, T("Everyone is fit every day. Anyone injured, on holiday or at an event comes straight back."))
            .Toggle(T("Full language cohesion"), _cohesion, T("Players understand each other perfectly, wherever they are from."))
            .Toggle(T("Loyal players"), _loyal, T("Nobody asks to leave, for more playing time or for a higher wage."))
            .Toggle(T("Choose partners"), _partners, T("Name, change or remove a player's partner on their page. Needs QP Personality."))
            .Toggle(T("Choose rivals"), _rivals, T("Name or remove a rival on a player's page. Needs Rivalries."))
            .Toggle(T("Set players to neutral"), _neutral, T("Adds Set to neutral to the player page. The ordinary rules then apply to that player. Needs QP Personality."))
            .Header(T("Longer skips"))
            .Slider(T("Longest skip"), _skipDays, 7, 365, days => days == 7 ? T("7 days (normal)") : T(days, "1 day", $"{days} days"), T("Skips still stop for anything you have to answer."))
            .Text(T("Skip to date"), _skipTo, T("Year-month-day, such as 2026-08-31. Leave empty to turn off."))
            .Header(T("Set off an event"))
            .Choice(T("Event"), new[] { T("Legal case"), T("Media revenue"), T("Scout report"), T("Scout tip"), T("Tournament invitation") }, () => (int)_event, i => _event = (Event)i)
            .Button(T("Selected event"), T("Send now"), SendEvent, T("Invitations go to the team chosen below."))
            .Header(T("Money"))
            .Choice(T("Budget"), Enum.GetValues<Budget>().Select(NameOf).ToArray(), () => (int)_budget, i => _budget = (Budget)i)
            .Choice(T("Amount"), Array.ConvertAll(Amounts, a => T($"${a:N0}")), () => _amount, i => _amount = i)
            .Button(T("Add money"), T("Add"), AddMoney)
            .Header(T("Change people now"))
            .Choice(T("Team"), new[] { T("Main team"), T("Academy") }, () => (int)_squad, i => _squad = (Squad)i, T("Who the buttons below apply to."))
            .Button(T("Player skills and potential"), T("Set to maximum"), () => ForTeam((team, n) => T(n, $"{team}: 1 player at maximum skill.", $"{team}: {n} players at maximum skill."), Career.MaxPlayers))
            .Button(T("Staff skills"), T("Set to maximum"), () => ForTeam((team, n) => T(n, $"{team}: 1 staff member at maximum skill.", $"{team}: {n} staff at maximum skill."), Career.MaxStaff))
            .Button(T("Morale"), T("Set to maximum"), () => ForTeam((team, n) => T(n, $"{team}: 1 person at best morale.", $"{team}: {n} people at best morale."), Career.MaxMorale))
            .Button(T("Injuries, holidays and events"), T("Bring everyone back"), () => ForTeam((team, n) => T(n, $"{team}: 1 person brought back.", $"{team}: {n} people brought back."), Career.MakeAvailable))
            .Header(T("Ranking and invitations"))
            .Note(T("These apply only while they are on. Turn them off and the game's own ranking returns."))
            .Slider(T("Main team ranking points"), _pointsMain, 0, 2500, Points, T("The fewest points the main team can have."))
            .Slider(T("Academy ranking points"), _pointsAcademy, 0, 2500, Points, T("The fewest points the academy can have."))
            .Toggle(T("Invite main team to everything"), _inviteMain, T("Invitations ignore the ranking."))
            .Toggle(T("Invite academy to everything"), _inviteAcademy, T("Invitations ignore the ranking."))
            .Toggle(T("Both teams in one tournament"), _together, T("Normally only one of them can enter. Sign the second team up with its own invitation in Mail.")))
        .Status(() => _result != "" || _skipTo.Value.Trim() == "" || SkipTo() != null ? _result : T("Skip to date isn't a date the mod can read. Write it like 2026-08-31."))
        .OnClosed(() =>
        {
            _result = "";
            RefreshPoints();
        });

    /// <summary>Works the ranking out again if the points for it have changed. Not for every step of a slider, because it takes a moment.</summary>
    internal void RefreshPoints()
    {
        var points = (_on.Value, _pointsMain.Value, _pointsAcademy.Value);
        if (points == _applied) return;
        _applied = points;
        Career.RefreshRanking();
    }

    private static string Points(int points) => points == 0 ? T("Off") : points.ToString("N0");

    private static string NameOf(Budget budget) => budget switch
    {
        Budget.Transfers => T("Transfers"), Budget.Wages => T("Wages"), Budget.Marketing => T("Marketing"), _ => T("Operating"),
    };

    private static string Outcome(MatchOutcome outcome) => outcome switch
    {
        MatchOutcome.Win => T("Always win"),
        MatchOutcome.Lose => T("Always lose"),
        _ => T("Normal"),
    };

    private void CompleteGoals()
    {
        if (!InCareer()) return;
        var goals = Trigger.SponsorGoalsMet();
        _result = goals == 0 ? T("Your sponsors have no open goals.") : T(goals, "Completed 1 sponsor goal.", $"Completed {goals} sponsor goals.");
    }

    private void SendEvent()
    {
        if (!InCareer()) return;
        _result = _event switch
        {
            Event.LegalCase => Trigger.LegalCase() ? T("A legal case has arrived.") : T("No legal case could be sent."),
            Event.MediaRevenue => Trigger.MediaRevenue() ? T("Media revenue has arrived.") : T("No media revenue could be sent."),
            Event.ScoutReport => Trigger.ScoutReport() ? T("Your scout has sent a report.") : T("You need a scout first."),
            Event.ScoutTip => Trigger.ScoutTip() ? T("Your scout has a tip for you.") : T("You need a scout first."),
            _ => Invite(),
        };
    }

    private string Invite()
    {
        var team = Team();
        if (team == null) return T("Your club has no academy.");
        var tournament = Trigger.Invitation(team);
        return tournament == null ? T("There is no tournament left to invite you to.") : T($"{team.Name} is invited to {tournament.Name}.");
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
        _result = added == 0 ? T("The game can't handle more money than this.") : T($"Added ${added:N0} to {NameOf(_budget)}.");
    }

    private void ForTeam(Func<string, int, string> say, Func<DataTeam, int> cheat)
    {
        if (!InCareer()) return;
        var team = Team();
        _result = team == null ? T("Your club has no academy.") : say(team.Name, cheat(team));
    }

    private bool InCareer()
    {
        var inCareer = CalendarController.Instance != null && GlobalValues.DataTeam != null;
        if (!inCareer) _result = T("Load a career first.");
        return inCareer;
    }
}
