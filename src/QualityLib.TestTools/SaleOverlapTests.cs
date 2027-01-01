using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using HarmonyLib;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.RosterSaleTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Selling the academy roster together with a change of club and with QP Finances. Clubs, budgets, books and emails decide.</summary>
internal static class SaleOverlapTests
{
    private const string Ended = "The academy offer has ended", Done = "Your academy roster was sold", Nobody = "Nobody wants your academy roster";

    internal static void Register()
    {
        Test("an agreed sale waits and a job offer is accepted", () => Leaves(false));
        Test("an agreed sale waits and you resign", () => Leaves(true));
        Test("your own offer ends with a move", () => OwnOffer(false));
        Test("your own offer ends after a move with it off", () => OwnOffer(true));
        Test("a move to the club that bought them", ToTheBuyer);
        Test("a sale with the finances on", () => Money(true));
        Test("a sale with the finances off", () => Money(false));

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("sale overlap " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    // Steps

    internal static void Day()
    {
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        Text("morning");
    }

    private static DataTournament Tournament(string id) => Invitations.Scheduled.First(t => t.Id == id);

    /// <summary>One that neither your club nor your academy is entered for, and that hasn't begun.</summary>
    private static string Upcoming(string home, string academy)
    {
        var found = Invitations.Scheduled.Where(t => t.State is TournamentState.Registration or TournamentState.Upcoming && t.Participants != null
            && !t.Participants.ContainsKey(home) && !t.Participants.ContainsKey(academy)).OrderBy(t => t.Participants.Count).FirstOrDefault();
        SkipIf(found == null, "no tournament for the buyer");
        return found!.Id;
    }

    /// <summary>The buyer plays in it from now on, so the sale waits.</summary>
    private static void Begin(string tournament, string buyer)
    {
        var one = Tournament(tournament);
        if (!one.Participants.ContainsKey(buyer)) one.AddParticipant(buyer);
        one.State = TournamentState.Qualification;
        Check(RosterSales.Playing(DataTeams.Get(buyer)) != null, "the buyer isn't in a tournament");
    }

    internal static string ClubsOf(string id) => string.Join("+", RosterSaleCommands.ClubsOf(id));

    private static int Fees(BudgetLedger ledger, int price) => ledger.Transactions.Snapshot().Count(t => t.TypeTransaction == FinanceType.TRANSFER && t.Amount == price);

    // The tests

    private static IEnumerable<Wait> Leaves(bool resign)
    {
        using var on = new Hold();
        Situation.Clear();
        JobsTests.Enable();
        var ids = FourGo();
        var (home, academy) = (GlobalValues.TeamId, GlobalValues.DataTeam.GetAcademyTeam().Id);
        var (buyer, key, price) = (Text("buyer"), Text("key"), int.Parse(Text("price")));
        var (cash, budget) = ((long)DataFinances.Academy.TotalBudget, DataTeams.Get(buyer)._transferBudget);
        var (ended, sold) = (Mails(Ended).Count, Mails(Done).Count);
        Check(Text("answer yes") == "yes", "the letter took no answer");
        var tournament = Upcoming(home, academy);
        var state = Tournament(tournament).State;
        Begin(tournament, buyer);
        Day();
        Waiting();

        var next = "";
        if (!resign)
        {
            var team = ClubMoveTests.Free(t => t.Id != buyer);
            next = team.Id;
            Emails.Open(JobsTests.Offer(team));
            yield return Wait.Pause(0.4f);
            Click("Accept job");
        }
        foreach (var wait in Reload()) yield return wait;
        using var loaded = new Hold();
        Begin(tournament, buyer);
        Day();
        Waiting();

        if (resign)
        {
            JobsRoundTests.StartWithQuietChoice();
            Ask("Jobs", "Resign");
            yield return JobsPageTests.Ready();
            Waiting(); // Resigning alone isn't leaving yet.
            foreach (var wait in JobsPageTests.Choose(JobsPageTests.QuietChoice())) yield return wait;
            next = GlobalValues.TeamId;
        }
        else
        {
            for (var day = 0; day < 6 || day < 20 && !ClubMove.IsQuietDay(DataTeams.Get(next)); day++) Day();
            SkipIf(!ClubMove.IsQuietDay(DataTeams.Get(next)), "the new club isn't free");
            Waiting();
            yield return Wait.Until(() => GlobalValues.TeamId == next, "the move", 5f);
        }

        var ours = DataTeams.Get(next).GetAcademyTeam()?.FullSquad.Count;
        Over();
        Tournament(tournament).RemoveParticipant(buyer);
        Tournament(tournament).State = state;
        for (var day = 0; day < 3; day++) Day(); // Nothing holds the sale up any more.
        Over();
        foreach (var wait in Reload()) yield return wait;
        using var again = new Hold();
        Day();
        Over();

        void Waiting()
        {
            Same("yes yes 0", $"{Text("open")} {Text("accepted")} {Text("count " + key)}", "the letter, the yes and the sales while it waits");
            foreach (var id in ids) Same(academy, ClubsOf(id), $"{id} while it waits");
        }

        void Over()
        {
            Same("no 0", $"{Text("open")} {Text("count " + key)}", "an open letter and the sales after the move");
            Same((ended + 1, sold), (Mails(Ended).Count, Mails(Done).Count), "emails about the end and a sale");
            foreach (var id in ids) Same(academy, ClubsOf(id), $"{id} after the move");
            var left = ClubMoveTests.Cash(DataTeams.Get(academy));
            Same(cash, (long)left.Transfer + left.Operational + left.Wage + left.Marketing, "the money of the old academy");
            Same(budget, DataTeams.Get(buyer)._transferBudget, "the buyer's budget");
            Same(0, Fees(DataFinances.Club, price) + Fees(DataFinances.Academy, price), "fees in the new books");
            Same(ours, DataTeams.Get(next).GetAcademyTeam()?.FullSquad.Count, "players in the new academy");
        }
    }

    /// <param name="off">Whether the option is off during the move and on again after it.</param>
    private static IEnumerable<Wait> OwnOffer(bool off)
    {
        using var on = new Hold();
        Ready(false);
        Check(Text("putup loose") == "yes", "the roster can't be offered");
        Same("yes", Text("onoffer"), "on offer before the move");
        var nobody = Mails(Nobody).Count;
        if (off) Set(PlusTests.Mod, "SellingTheAcademy", false);
        ClubMoveTests.Move(ClubMoveTests.Free());
        if (off) Set(PlusTests.Mod, "SellingTheAcademy", true);
        Same("no no", $"{Text("onoffer")} {Text("mustwait")}", "on offer and a wait at the new club");
        for (var day = 0; day < 15; day++) Day();
        Same(nobody, Mails(Nobody).Count, "answers to the offer at the old club");
        yield break;
    }

    private static IEnumerable<Wait> ToTheBuyer()
    {
        using var on = new Hold();
        var ids = FourGo();
        var (buyer, key) = (Text("buyer"), Text("key"));
        Check(Text("answer yes") == "yes", "the letter took no answer");
        Day();
        Same("no 1", $"{Text("open")} {Text("count " + key)}", "an open letter and the sales");
        foreach (var id in ids) Same("yes", Text("held " + id), $"{id} can't be bought back");
        for (var day = 0; day < 15 && !ClubMove.IsQuietDay(DataTeams.Get(buyer)); day++) Day();
        SkipIf(!ClubMove.IsQuietDay(DataTeams.Get(buyer)), "the buyer isn't free");
        ClubMoveTests.Move(DataTeams.Get(buyer));
        for (var i = 0; i < 2; i++)
        {
            foreach (var id in ids)
            {
                Same(buyer, ClubsOf(id), id);
                Same("no", Text("held " + id), $"{id} refuses contracts at their own club");
            }
            Same("1", Text("count " + key), "sales");
            if (i > 0) yield break;
            foreach (var wait in Reload()) yield return wait;
            Day();
        }
    }

    private static IEnumerable<Wait> Money(bool finances)
    {
        using var on = new Hold();
        if (finances) SponsorDealTests.On();
        else Set(PlusTests.Mod, "QPFinances", false);
        // So much that the income decides the shared limit, and not the club's place, which the sale can change.
        FinancesEventEngine.Instance.FinanceOperation(100_000_000, FinanceType.STICKERS, "Test income", DataFinances.Club);
        var ids = FourGo();
        var star = DataPlayers.Get(ids[0]);
        star.PrRating = 95;
        var name = star.Nick;
        var (buyer, key, price) = (Text("buyer"), Text("key"), int.Parse(Text("price")));
        var (budget, theirs, club) = (Budget(), DataTeams.Get(buyer)._transferBudget, DataFinances.Club.TotalBudget);
        var fees = Fees(Ledger(), price);
        var rules = Rules();
        Check(Text("answer yes") == "yes", "the letter took no answer");
        Day();
        Same("no 1", $"{Text("open")} {Text("count " + key)}", "an open letter and the sales");
        Same((budget + price, theirs - price, club), (Budget(), DataTeams.Get(buyer)._transferBudget, DataFinances.Club.TotalBudget), "the budgets of the academy, the buyer and the club");
        Same(fees + 1, Fees(Ledger(), price), "bookings of the fee");
        Same(rules, Rules(), "loss, limit and regular income after the sale");

        // The player moves the fee to the club.
        FinancesEventEngine.Instance.FinanceOperation(-price, FinanceType.ACADEMY_TRANSFER, "Test move", Ledger());
        FinancesEventEngine.Instance.FinanceOperation(price, FinanceType.ACADEMY_TRANSFER, "Test move", DataFinances.Club);
        Same(rules, Rules(), "loss, limit and regular income once the club has the fee");

        foreach (var wait in Reload()) yield return wait;
        using var loaded = new Hold();
        Day();
        Same((fees + 1, "1"), (Fees(Ledger(), price), Text("count " + key)), "bookings of the fee and sales after loading");
        foreach (var id in ids) Same(buyer, ClubsOf(id), id);
        if (!finances) yield break;

        SponsorDealTests.ToThe(1);
        SaveNow();
        var months = JsonNode.Parse(File.ReadAllText(SponsorDealTests.FileHere))!["History"]!.AsArray();
        Check(months.Count > 0, "the fans weren't counted");
        Check(!months.SelectMany(m => m!["Why"]!.AsArray()).Any(w => w!["Name"]!.GetValue<string>() == name), "fans left with someone who only played for the academy");

        static BudgetLedger Ledger() => DataFinances.LedgerOfUserSquad(GlobalValues.DataTeam.GetAcademyTeam());

        string Rules() => SaleOverlapTests.Rules(finances);
    }

    /// <summary>What the rescue plan, the shared limit and your own payment plans go by.</summary>
    internal static string Rules(bool finances) => !finances ? "" : $"{Ask("Finances", "Result")} "
        + $"{Ask("Finances", "Room", AccessTools.Field(WorldCupTests.Of("Finances"), "_open").GetValue(null), GlobalValues.DataTeam)} {Ask("PaymentPlans", "Income")}";
}
