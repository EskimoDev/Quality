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

/// <summary>QP Finances after a move to another club. The books of the new club, the old club's money and the emails decide.</summary>
internal static class ClubFinanceTests
{
    private const string Question = ": choose our deal", Rescue = "A rescue plan for the club";

    internal static void Register()
    {
        Test("the 15th, the 20th and the 1st", PayDays);
        Test("fans and viewers count from the move", FromTheMove);
        Test("its own fans and year", Curve);
        Test("a move with it off", Off);
        Test("a move with an advance", () => InRescue("Advance"));
        Test("a move with lower wages", () => InRescue("PayCut"));
        Test("three moves in a row", ThreeMoves);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("finances clubs " + name, Mod, () => LoanContractDateTests.WithCleanCareer(() => FanTests.NotCounted(run)), fresh: true);
    }

    // Steps

    /// <summary>The best club that could take you today. Days pass until there is one.</summary>
    private static DataTeam Next(params string[] not)
    {
        for (var day = 0; day < 30; day++)
        {
            if (DataTeams.ERSTable().Snapshot().FirstOrDefault(t => !t.IsAcademy && !t.IsDisbanded && t.Id != GlobalValues.TeamId && !not.Contains(t.Id) && t.GetSponsors()?.Count > 0
                && t.MainSquad?.Count >= 5 && DataStaffs.GetByRoleAndTeam(StaffRole.CEO, t.Id) != null && ClubMove.IsQuietDay(t)) is { } team) return team;
            NextDay();
        }
        SkipIf(true, "no club with sponsors is free for a month");
        return null!;
    }

    private static void MoveWhenQuiet(DataTeam team)
    {
        for (var day = 0; day < 15 && !ClubMove.IsQuietDay(team); day++) NextDay();
        SkipIf(!ClubMove.IsQuietDay(team), $"{team.Name} isn't free");
        ClubMoveTests.Move(team);
    }

    /// <summary>A sponsor that was asked and answers much later.</summary>
    private static DataSponsor Asked()
    {
        var sponsor = DataSponsors.List.Cast<Il2CppSystem.Collections.Generic.List<DataSponsor>>().Snapshot().First(s => s.Status == SponsorStatus.Available);
        sponsor.Status = SponsorStatus.AwaitingResponse;
        sponsor.ResponseDate = GlobalValues.CurrentDate.AddDays(300);
        return sponsor;
    }

    private static double FirstFans(DataTeam club) => Math.Clamp(9_000_000 * Math.Pow(DataTeams.GetERSPlace(club), -0.7) * Math.Pow(club.PRRating / 90.0, 2), 2_000, 15_000_000);

    // The tests

    /// <summary>With the game's own days, because it books the bonus itself.</summary>
    private static IEnumerable<Wait> PayDays()
    {
        Unfinished();
        On();
        var target = ClubMoveTests.Free(t => t.GetSponsors()?.Count > 0 && AnalystEventEngine.WorldPlace(t) <= 40);
        var id = target.Id;
        ClubMoveTests.Move(target);
        var (start, paydays, firsts, bonuses) = (Now, 0, 0, 0);
        for (var date = start.AddDays(1); date <= start.AddDays(31); date = date.AddDays(1))
        {
            if (date.Day is not (1 or 15 or 20)) continue;
            var money = FinancesEventEngine.Instance;
            var varies = money._monthlyVariancePercent;
            money._monthlyVariancePercent = new FloatRange { Min = 0f, Max = 0f };
            try { foreach (var wait in ClubMoveTests.RunTo(date)) yield return wait; }
            finally { money._monthlyVariancePercent = varies; }
            if (date.Day == 20) paydays++;
            else if (date.Day == 1) firsts++;
            else
            {
                bonuses++;
                var club = GlobalValues.DataTeam;
                var whole = FinancesEventEngine.ComputeMonthlyBonus(money._monthlyBonusRange, money._monthlyPopularityMultiplier, club.Rating, club.PRRating, 0f);
                var half = Bonuses().Last().Amount;
                Check(whole > 0 && Math.Abs(whole / 2.0 - half) <= whole * 0.05, $"the bonus at the new club is {half}, and the whole one is {whole}");
            }
            Books($"on {date:d}");
            SaveNow();
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
            Same(id, GlobalValues.TeamId, "the club after loading");
            DayAdvance.HasBegun();
            Books($"on {date:d} after loading");
        }
        Check(paydays == 1 && firsts == 1 && bonuses == 1, "a month without one of its three days");

        static List<DataTransaction> Bonuses() => DataFinances.Club.Transactions.Snapshot().Where(t => t.TypeTransaction == FinanceType.YEAR_ORGANIZATION_BONUS).ToList();

        void Books(string when)
        {
            var paid = PrizeRescueTests.Booked("sponsor");
            Same(paydays * Ours().Count, paid.Count, $"sponsor payments {when}");
            if (paydays > 0) foreach (var sponsor in Ours()) Check(paid.Count(t => t.Description.Contains($":{sponsor.Id}:") && t.Amount > 0) == paydays, $"{sponsor.Name} didn't pay once {when}");
            Same(firsts, PrizeRescueTests.Booked("fans").Count, $"bookings of merchandise {when}");
            Same(bonuses, Bonuses().Count, $"monthly bonuses {when}");
        }
    }

    private static IEnumerable<Wait> FromTheMove()
    {
        var home = GlobalValues.DataTeam;
        var target = Next();
        var rival = DataTeams.ERSTable().Snapshot().First(t => t.Id != home.Id && t.Id != target.Id && !t.IsAcademy);
        // Before the first whole month, so that they bring no fans.
        MatchStorage.Add(FanTests.Match(target, rival, TypeMatch.GROUP, 100_000_000));
        MatchStorage.Add(FanTests.Match(home, rival, TypeMatch.GROUP, 1_600_000_000));
        var (id, year) = (target.Id, Now.Year);
        var (first, end) = (new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1));
        PrizeRescueTests.Jump(new(year, 12, 5));
        var fans = FirstFans(target);
        On();
        for (var i = 0; i < 5; i++) NextDay(); // These count for the old club.
        MoveWhenQuiet(target);
        var days = (end - Now).TotalDays;
        ToThe(1);
        Same(end, Now, "the first count at the new club");
        var sold = FanTests.OneSale();
        Check(Math.Abs(sold - fans * 0.0104 * days / 31) <= 100, $"{fans:0} fans spent {sold} in {days} of 31 days");
        NextDay();
        var viewers = MatchStorage.GetByDateRange(new(first.Ticks), new(end.Ticks - 1), null).Snapshot().Where(m => m.Team1Id == id || m.Team2Id == id).Sum(m => (double)m.ViewersTotal);
        var expected = 50 * Math.Sqrt(viewers) * days / (end - first).TotalDays;
        for (var i = 0; i < 2; i++)
        {
            var paid = PrizeRescueTests.Booked("audience");
            Same(1, paid.Count, "audience payments");
            Check(Math.Abs(paid[0].Amount - expected) <= 100, $"{viewers:0} viewers brought {paid[0].Amount} for {days} days, not about {expected:0}");
            NextDay();
        }
        yield break;
    }

    private static IEnumerable<Wait> Curve()
    {
        var target = Next();
        var fans = FirstFans(target);
        On();
        ToThe(1);
        ToThe(1);
        MoveWhenQuiet(target);
        for (var i = 0; i < 2; i++)
        {
            foreach (var wait in FansPageTests.Visit()) yield return wait;
            Check(FansPageTests.Dots() > 0, "the new club has no curve");
            var numbers = FansPageTests.TextsOf("Fans curve").Select(FansPageTests.Number).ToList();
            Check(numbers.Any(n => Math.Abs(n - fans) <= 1), $"the curve doesn't begin with the club's own {fans:0} fans: {string.Join(", ", numbers)}");
            if (i > 0) yield break;
            SaveNow();
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        }
    }

    private static IEnumerable<Wait> Off()
    {
        SponsorsEventEngine._lastPassiveIncomeStamp = 0; // The game keeps it from test to test.
        var asked = Asked();
        ClubMoveTests.Move(Next());
        Same(SponsorStatus.AwaitingResponse, asked.Status, "a sponsor that was asked before a move with it off");
        Trigger.SponsorGoalsMet();
        ToThe(20);
        Same(0, Income("sponsor").Count, "payments by deals while it is off");
        Same(1, Income().Count, "the game's own payments at the new club");
        SaveNow();
        Check(!File.Exists(FileHere), "a career that never had it on got its file");

        On();
        Same(1, Income().Count, "payments after switching on, the same day");
        ToThe(20);
        Same(Ours().Count, Income("sponsor").Count, "payments a month after switching on");
        Same(0, PlusPlaceTests.Mails(Question), "questions from sponsors that were there");
        yield break;
    }

    private static IEnumerable<Wait> InRescue(string answer)
    {
        PrizeRescueTests.Need();
        Check(PrizeRescueTests.Choose(PrizeRescueTests.Letter(), answer), "the email had nothing to answer");
        if (answer == "Advance")
        {
            for (var month = 0; month < 3 && PrizeRescueTests.Booked("advance").Count < 2; month++) ToThe(20);
            Same(2, PrizeRescueTests.Booked("advance").Count, "bookings of the advance and its first part");
        }
        var target = Next();
        var old = GlobalValues.DataTeam;
        var owed = PrizeRescueTests.Booked("advance").Sum(t => (long)t.Amount);
        Check(owed > 0 == (answer == "Advance"), $"the club owes {owed}");
        var money = DataFinances.Club.TotalBudget;
        ClubMoveTests.Move(target);
        var cash = ClubMoveTests.Cash(old);
        Same(Math.Max(0, money - owed), (long)cash.Transfer + cash.Operational + cash.Wage + cash.Marketing, "what the old club has left");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;

        while (Now.AddDays(1).Day != 1) NextDay();
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        FinancesEventEngine.Instance.FinanceOperation(-100_000, FinanceType.WAGE, "Test wages", DataFinances.Club); // As the game does, before the mods.
        var wages = DataFinances.Club.WageBudget;
        DayAdvance.HasBegun();
        Same(wages, DataFinances.Club.WageBudget, "the wage budget after payday at the new club");
        for (var month = 0; month < 3; month++) ToThe(20); // Long enough for a new plan, if a move brought one.
        Same(0, PrizeRescueTests.Booked("advance").Count + PrizeRescueTests.Booked("cut").Count, "bookings of the old plan at the new club");
        PrizeRescueTests.Lose();
        NextDay();
        Same(1, PlusPlaceTests.Mails(Rescue), "emails with a rescue plan within two years");
    }

    private static IEnumerable<Wait> ThreeMoves()
    {
        On();
        var home = GlobalValues.TeamId;
        var sponsor = Sign();
        NextDay();
        SaveNow();
        var letter = JsonNode.Parse(File.ReadAllText(FileHere))!["Sponsors"]![sponsor.Id]!["Letter"]!.GetValue<int>();
        var mail = DataEmails.Emails.Snapshot().Last(e => e.Subject == sponsor.Name + Question);
        Check(EmailCards.NeedsAnswer(mail), "the new sponsor asks nothing");
        var (asked, letters) = (Asked(), PlusPlaceTests.Mails(Question));

        var first = Next();
        var one = first.Id;
        ClubMoveTests.Move(first);
        Same(SponsorStatus.Available, asked.Status, "a sponsor that was asked for the old club");
        Check(!EmailCards.NeedsAnswer(mail), "the old club's email still wants an answer");
        Check(!(bool)Ask("Finances", "Choose", sponsor.Id, letter, Choice("SponsorDeal", "Results"), 12, false)!, "the old club's offer could still be signed");
        ClubMoveTests.Move(Next(home, one));
        MoveWhenQuiet(DataTeams.Get(home));

        Same(home, GlobalValues.TeamId, "the club after three moves");
        Same(0, PrizeRescueTests.Booked("sponsor").Count, "payments in the new books on the first day");
        ToThe(19);
        var before = PrizeRescueTests.Booked("sponsor").Count;
        NextDay();
        Same(Ours().Count, Income("sponsor").Count, "payments on the 20th");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        DayAdvance.HasBegun();
        Same(before + Ours().Count, PrizeRescueTests.Booked("sponsor").Count, "all payments after loading");
        Same(letters, PlusPlaceTests.Mails(Question), "questions from sponsors that were there");
    }
}
