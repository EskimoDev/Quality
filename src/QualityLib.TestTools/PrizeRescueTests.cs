using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.SponsorDealTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Prize money, the payment for the audience and the rescue plan of QP Finances. The game's budgets, books, emails and morale decide.</summary>
internal static class PrizeRescueTests
{
    private const string Rescue = "A rescue plan for the club", Audience = "Audience payment";

    private static BudgetLedger Purse => DataFinances.Club;

    internal static void Register()
    {
        TestCommands.Register("moneypicture", "moneypicture setting|prize|career|audience|rescue|advance|cut: switches QP Finances on and opens its page, a finance report with a shared prize, the note on a player's Career, or the email about the audience payment or the rescue plan, also after an answer. Changes the open career, but doesn't save it.", Picture);
        Test("prize is shared with the players", Shared);
        Test("prize lifts morale after a good event", Lifted);
        Test("prize for the audience comes once a year", ForTheAudience);
        Test("rescue is offered to a club in need only", Offered);
        Test("rescue by an advance", Advance);
        Test("rescue by lower wages", LowerWages);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("finances " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static IEnumerable<Wait> Picture(string[] words)
    {
        var what = words.Length == 1 ? words[0] : "";
        Check(InCareer && what is "setting" or "prize" or "career" or "audience" or "rescue" or "advance" or "cut",
            "open a test career first, then use moneypicture setting, prize, career, audience, rescue, advance or cut");
        ModMenu.Close();
        var club = GlobalValues.DataTeam;
        switch (what)
        {
            case "setting":
                On();
                ModMenu.Open(ModMenu.Pages.SelectMany(p => p.SubPages).Single(p => p.Title == "QP Finances"));
                yield return Wait.Pause(0.5f);
                yield break;
            case "career":
                On();
                var player = club.GetMainSquadPlayers().Snapshot()[0];
                if (player.CareerEarnings <= 0) player.CareerEarnings = 250_000; // The note stands below a table that needs a row.
                foreach (var wait in PlayerCareerTests.OpenCareer(player, "Years")) yield return wait;
                yield break;
            case "prize":
                Check(DataStaffs.GetMyStaffByRole(StaffRole.CFO, true) != null, "the club has no one who writes the finance report");
                On();
                Pay(club, 1_000_000);
                ToThe(1);
                FinancesEventEngine.Instance.SendReport(3); // Monthly, as the game sends it on this day.
                Emails.Open(DataEmails.Emails.Snapshot().Last());
                break;
            case "audience":
                Watched(club);
                Jump(new(Now.Year, 12, 31));
                On();
                ToThe(2);
                Emails.Open(DataEmails.Emails.Snapshot().Last(e => e.Subject?.Contains(Audience) == true));
                break;
            default:
                Need();
                if (what != "rescue") Check(Choose(Letter(), what == "advance" ? "Advance" : "PayCut"), "the email had nothing to answer");
                Emails.Open(DataEmails.Emails.Snapshot().Last(e => e.Subject == Rescue));
                break;
        }
        yield return PageReady("inbox", 0.5f);
    }

    // Prizes

    /// <summary>The game books a prize.</summary>
    /// <returns>What it added to the budgets.</returns>
    private static int Pay(DataTeam team, int prize)
    {
        var ledger = DataFinances.LedgerOfUserSquad(team);
        var (before, row) = (ledger.TotalBudget, new TournamentFinalData(1, team, prize, 0));
        TournamentEngine.PayUserTournamentPrize(row, "Prize money from Test Cup");
        Same(prize, row.Money, "the prize in the tournament's own list");
        return ledger.TotalBudget - before;
    }

    private static string LastText(DataTeam team) => DataFinances.LedgerOfUserSquad(team).Transactions.Snapshot().Last().Description;

    private static IEnumerable<Wait> Shared()
    {
        var club = GlobalValues.DataTeam;
        foreach (var team in new[] { club, club.GetAcademyTeam() })
        {
            if (team == null) continue;
            Set(Mod, "QPFinances", false);
            Same(100_000, Pay(team, 100_000), "a prize while it was off");
            Same("Prize money from Test Cup", LastText(team), "the game's own text");
            On();
            Set(Mod, "PrizeKept", "Half");
            Same(50_000, Pay(team, 100_000), "half of a prize");
            Check(LastText(team).Contains("$50,000 of $100,000"), $"the booking doesn't say what the players get: {LastText(team)}");
            Set(Mod, "PrizeKept", "Fifth");
            Same(20_000, Pay(team, 100_000), "a fifth of a prize");
            Set(Mod, "PrizeKept", "All");
            Same(100_000, Pay(team, 100_000), "a whole prize");
            Same("Prize money from Test Cup", LastText(team), "the text for a whole prize");
        }
        yield break;
    }

    private static IEnumerable<Wait> Lifted()
    {
        var club = GlobalValues.DataTeam;
        var five = club.GetMainSquadPlayers().Snapshot().Take(5).ToList();
        SkipIf(five.Count < 5, "needs five starters");
        foreach (var player in five)
        {
            player.MentalStatus.ShiftStatus(9, MentalChangeReason.MoraleRecovery);
            player.MentalStatus.ShiftStatus(-6, MentalChangeReason.MatchLoss);
        }
        Set(Mod, "PrizeKept", "Half");
        On();
        Same("0 0 0 0 0", After(5), "morale after a fifth place");
        Same("1 1 0 0 0", After(1), "morale after a title that two of them played in");
        DayAdvance.HasBegun();
        Set(Mod, "QPFinances", false);
        Set(Mod, "QPFinances", true);
        var before = Moods();
        DayAdvance.HasBegun();
        Same(string.Join(" ", before), string.Join(" ", Moods()), "morale after the day was worked out again");
        Set(Mod, "PrizeKept", "All");
        Same("0 0 0 0 0", After(1), "morale when the club keeps everything");
        Set(Mod, "PrizeKept", "Half");
        Set(Mod, "QPFinances", false);
        Same("0 0 0 0 0", After(1), "morale while it was off");
        yield break;

        List<int> Moods() => five.Select(p => (int)p.MentalStatus.CurrentStatus).ToList();

        string After(int place)
        {
            var old = Moods();
            var tournament = new DataTournament
            {
                Id = $"quality-prize-{Guid.NewGuid():N}", Name = "Test Cup", Tier = TournamentType.T2, State = TournamentState.Finished, DateEnd = GlobalValues.CurrentDate, PrizeFund = 100_000,
            };
            tournament.FinalList.Add(new TournamentFinalData(place, club, 100_000, 0));
            var map = new MapOverviewStats(MapType.Dust);
            map.OverallStats.IncrementStat(ResultType.Win, 1);
            var stats = new GameStats();
            stats._mapStatistics[MapType.Dust] = map;
            // The third was there without a map.
            for (var i = 0; i < 3; i++) tournament.PlayersStats[five[i].Id] = new TournamentStats { TeamId = club.Id, Stats = i < 2 ? stats : new GameStats() };
            DataTournaments.Add(tournament);
            NextDay();
            return string.Join(" ", Moods().Zip(old, (now, then) => now - then));
        }
    }

    // The audience

    internal static void Jump(DateTime day) => GlobalValues.CurrentDate = new(day.Ticks);

    private static void Watched(DataTeam club) => MatchStorage.Add(FanTests.Match(club, DataTeams.ERSTable().Snapshot().First(t => t.Id != club.Id && !t.IsAcademy), TypeMatch.GROUP, 100_000_000));

    internal static List<DataTransaction> Booked(string tag) => Purse.Transactions.Snapshot().Where(t => t.Description?.Contains($"[QP:{tag}:") == true).ToList();

    private static IEnumerable<Wait> ForTheAudience()
    {
        var club = GlobalValues.DataTeam;
        Watched(club);
        var year = Now.Year;
        var (first, end) = (new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1));
        var viewers = MatchStorage.GetByDateRange(new(first.Ticks), new(end.Ticks - 1), null).Snapshot().Where(m => m.Team1Id == club.Id || m.Team2Id == club.Id).Sum(m => (double)m.ViewersTotal);
        var expected = 50 * Math.Sqrt(viewers) * 2 / (end - first).Days; // It is on for the last two days of the year.
        Jump(end.AddDays(-2));
        On();
        ToThe(1);
        Same(0, Booked("audience").Count, "payments on 1 January");
        SaveNow();
        var early = File.ReadAllBytes(FileHere);
        var before = Purse.TotalBudget;
        NextDay();
        var sum = Booked("audience").Sum(t => t.Amount);
        Check(sum > 0 && Math.Abs(sum - expected) <= 100, $"{viewers:0} viewers brought {sum}, not about {expected:0}");
        Same(before + sum, Purse.TotalBudget, "all budgets on 2 January");
        SaveNow();
        // With the file from the day before, as after a crash between the game's file and ours.
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllBytes(FileHere, early))) yield return wait;
        DayAdvance.HasBegun();
        for (var i = 0; i < 3; i++) NextDay();
        Same(1, Booked("audience").Count, "payments after loading and three more days");
        Set(Mod, "QPFinances", false);
        Jump(end.AddYears(1).AddDays(-2));
        ToThe(3);
        Same(1, Booked("audience").Count, "payments a year later, while it was off");
    }

    // The rescue plan

    /// <summary>A club that lost money lately and has enough for one month of wages.</summary>
    internal static void Lose()
    {
        FinancesEventEngine.Instance.FinanceOperation(-5_000_000, FinanceType.LAWSUIT, "Test loss", Purse);
        Purse.ZeroAllBaskets();
        Purse.UnlocatedBudget = UserEventEngine.GetFirstTeamPayroll(GlobalValues.DataTeam).Snapshot().Sum(m => m.Contract?.Salary ?? 0);
        Check(Purse.UnlocatedBudget > 0, "nobody at the club has a wage");
    }

    /// <summary>On the 3rd of a month, late enough in the career.</summary>
    private static void Later()
    {
        var day = Now.AddDays(100);
        Jump(new DateTime(day.Year, day.Month, 3));
    }

    /// <summary>Puts the club in need, with the option on and the email there.</summary>
    internal static void Need()
    {
        Later();
        Unfinished();
        On();
        Lose();
        NextDay();
        Same(1, Mails(), "emails with a rescue plan");
    }

    private static int Mails() => PlusPlaceTests.Mails(Rescue);

    internal static string Letter()
    {
        SaveNow();
        return $"{JsonNode.Parse(File.ReadAllText(FileHere))!["Rescue"]!["Letter"]!.GetValue<int>()}";
    }

    internal static bool Choose(string letter, string answer) => (bool)Ask("Finances", "ChooseRescue", letter, Choice("RescueAnswer", answer))!;

    private static IEnumerable<Wait> Offered()
    {
        Later();
        Lose();
        for (var i = 0; i < 3; i++) NextDay();
        Same(0, Mails(), "emails while it was off");
        On();
        Purse.UnlocatedBudget = 50_000_000;
        for (var i = 0; i < 3; i++) NextDay();
        Same(0, Mails(), "emails to a club with money");
        Lose();
        NextDay();
        Same(1, Mails(), "emails to a club in need");
        var (letter, money) = (Letter(), Purse.TotalBudget);
        Check(Choose(letter, "Declined"), "the email had nothing to answer");
        Check(!Choose(letter, "Advance"), "the advance was still there after a no");
        Same(money, Purse.TotalBudget, "all budgets after a no");
        // Two years later it can come again. A jump counts as time that was off, so that day does nothing.
        Lose();
        NextDay();
        Same(1, Mails(), "emails after a no");
        Jump(Now.AddMonths(25));
        DayAdvance.HasBegun();
        Lose();
        NextDay();
        Same(2, Mails(), "emails two years later");
        yield break;
    }

    private static IEnumerable<Wait> Advance()
    {
        Need();
        var letter = Letter();
        var early = File.ReadAllBytes(FileHere);
        var before = Purse.TotalBudget;
        Check(Choose(letter, "Advance"), "the email had nothing to answer");
        var sum = Purse.TotalBudget - before;
        Check(sum > 0, "the advance brought no money");
        Check(!Choose(letter, "Advance") && !Choose(letter, "PayCut"), "a second answer counted");
        SaveNow();
        // With the file from before the answer, as after a crash between the game's file and ours.
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllBytes(FileHere, early))) yield return wait;
        Same(before + sum, Purse.TotalBudget, "all budgets after loading");
        Check(!Choose(letter, "Advance") && !Choose(letter, "PayCut"), "an older file let the club answer again");
        Same(before + sum, Purse.TotalBudget, "all budgets after another try");
        for (var month = 0; month < 14; month++)
        {
            ToThe(20);
            DayAdvance.HasBegun();
        }
        Same(13, Booked("advance").Count, "bookings of the advance and its twelve parts");
        Same(0, Booked("advance").Sum(t => t.Amount), "what the advance brought in the end");
        Lose();
        NextDay();
        Same(1, Mails(), "emails within two years");
    }

    private static IEnumerable<Wait> LowerWages()
    {
        Need();
        var club = GlobalValues.DataTeam;
        var before = Purse.TotalBudget;
        Check(Choose(Letter(), "PayCut"), "the email had nothing to answer");
        Same(before, Purse.TotalBudget, "all budgets after the answer");
        for (var month = 1; month <= 4; month++)
        {
            while (Now.AddDays(1).Day != 1) NextDay();
            Career.MaxMorale(club);
            var moods = Moods();
            GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
            FinancesEventEngine.Instance.FinanceOperation(-100_000, FinanceType.WAGE, "Test wages", Purse); // As the game does, before the mods.
            var paid = Purse.WageBudget;
            DayAdvance.HasBegun();
            DayAdvance.HasBegun();
            Same(month <= 3 ? 20_000 : 0, Purse.WageBudget - paid, $"what came back on payday {month}");
            var steps = Moods().Zip(moods, (now, then) => then - now).ToList();
            Check(steps.All(s => s is 0 or 1), $"somebody lost more than a step on payday {month}");
            Check(steps.Contains(1) == month <= 3, $"{steps.Sum()} people lost morale on payday {month}");
        }
        yield break;

        List<int> Moods() => UserEventEngine.GetFirstTeamPayroll(club).Snapshot().Where(m => m.MentalStatus != null).Select(m => (int)m.MentalStatus.CurrentStatus).ToList();
    }
}
