using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Players who come back from loan to a full squad. The game fills the squad, and in the end releases the player.</summary>
internal static class LoanSeatTests
{
    private const string Mod = "eskimodev.quality", Option = "LoanSeatWarnings";
    private const int Seats = 10;

    internal static void Register()
    {
        Clean("an email before the main team loses a player", () => InTime(GlobalValues.DataTeam));
        Clean("an email before the academy loses a player", () => InTime(Experiments.Academy()));
        Clean("arrivals and other loans count", Counted);
        Clean("Loan watch says so", OnHome);
        Clean("a skip stops", SkipStops);

        static void Clean(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn($"native: loan seat, {name}", Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static List<DataEmail> Warnings() => DataEmails.Emails.Snapshot().Where(e => e.Subject?.StartsWith("No seat for ") == true).ToList();

    private static bool Names(DataEmail email, DataPlayer player) => email.Body.Contains(LinkFormatter.GetLinkId(player));

    /// <summary>What there is after another look at the end of a day.</summary>
    private static int WarningsNow()
    {
        DayAdvance.HasBegun();
        return Warnings().Count;
    }

    private static DataPlayer LendOne(DataTeam team, int days)
    {
        var player = team.GetAllPlayers().Snapshot().Last(p => !p.Retired && !ContractEngine.IsOnLoan(p));
        if (player.Contract is not { IsContract: true }) ComingUpTests.Hire(player);
        var borrower = Experiments.Rivals().First(t => t.GetAllPlayers().Count <= 8);
        ComingUpTests.Lend(player, team, borrower);
        Same(borrower.Id, player.TeamId, "the player's club during the loan");
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(days);
        return player;
    }

    /// <summary>Signs free agents until this many seats are taken.</summary>
    private static void Fill(DataTeam team, int count)
    {
        foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
                     .Where(p => string.IsNullOrEmpty(p.TeamId) && !p.Retired).Take(count - team.FullSquad.Count))
            ContractEngine.CreateNewContractPlayer(new ContractOffer(GlobalValues.CurrentDate, 24, player, GlobalValues.TeamId, 1000, 0, TypeContract.FULLTIME, 0) { ToAcademy = team.Id != GlobalValues.TeamId });
        Same(count, team.FullSquad.Count, "players in the squad");
    }

    private static void FreeOne(DataTeam team)
    {
        var before = team.FullSquad.Count;
        ContractEngine.Instance.EndContract(team.GetAllPlayers().Snapshot().Last(p => !ContractEngine.IsOnLoan(p)), false, DepartureReason.ContractExpired);
        Same(before - 1, team.FullSquad.Count, "players after one has left");
    }

    private static IEnumerable<Wait> InTime(DataTeam team)
    {
        var player = LendOne(team, 20);
        Fill(team, Seats);
        Same(0, WarningsNow(), "emails 20 days before the end");
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(10);
        Set(Mod, Option, false);
        Same(0, WarningsNow(), "emails with the option off");

        Set(Mod, Option, true);
        Same(1, WarningsNow(), "emails 10 days before the end");
        var email = Warnings()[0];
        Check(Names(email, player) && email.Body.Contains($"{Today.AddDays(10):d MMMM yyyy}") && email.Body.Contains("leaves for nothing"), $"the email doesn't say who, when and what: {email.Body}");
        Check(!email.IsActive && !email.IsRead, "the email holds up the day or is already read");
        Same(1, WarningsNow(), "emails after another look at the same loan");

        FreeOne(team);
        Same(1, WarningsNow(), "emails with a free seat");
        Fill(team, Seats);
        Same(2, WarningsNow(), "emails once the seat is taken again");
        Same(Seats, team.FullSquad.Count, "players in the squad after the emails");

        // What the email warns of.
        GlobalValues.CurrentDate = player.Contract.EndDate;
        ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired);
        Check(string.IsNullOrEmpty(player.TeamId) && !player.Contract.IsContract, "the game found a seat after all, so the email was wrong");
        yield break;
    }

    private static IEnumerable<Wait> Counted()
    {
        var club = GlobalValues.DataTeam;
        var first = LendOne(club, 10);
        Fill(club, Seats - 1);
        Same(0, WarningsNow(), "emails with one seat for one player");

        var others = Experiments.Players().Where(p => !ContractEngine.IsOnLoan(p) && !DataOffers.ReturnIsUserInTransfers(p)
            && p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }).Take(2).ToList();
        var (bought, guest) = (others[0], others[1]);
        var deal = new ContractOffer(GlobalValues.CurrentDate.AddDays(12), 24, bought, club.Id, 1000, 0, TypeContract.FULLTIME, 0) { TeamOutput = bought.TeamId };
        DataOffers.ContractTransfers.Add(deal);
        try
        {
            Same(0, WarningsNow(), "emails with an arrival after the loan");
            deal.TransferDate = GlobalValues.CurrentDate.AddDays(5);
            Same(1, WarningsNow(), "emails with an arrival before the end of the loan");
        }
        finally { DataOffers.ContractTransfers.Remove(deal); }
        Same(1, WarningsNow(), "emails without the arrival");

        // Two come back to one seat, and the first one gets it.
        var second = LendOne(club, 12);
        Fill(club, Seats - 1);
        Same(2, WarningsNow(), "emails with one seat for two players");
        Check(Names(Warnings()[1], second) && !Names(Warnings()[1], first), $"the email names the wrong player: {Warnings()[1].Body}");

        ComingUpTests.Lend(guest, DataTeams.Get(guest.TeamId), club);
        Same(Seats, club.FullSquad.Count, "players in the squad with a guest");
        guest.Contract.EndDate = GlobalValues.CurrentDate.AddDays(3);
        Same(2, WarningsNow(), "emails while the guest goes home in time");
        guest.Contract.EndDate = GlobalValues.CurrentDate.AddDays(30);
        Same(3, WarningsNow(), "emails once the guest stays longer");
        Check(Names(Warnings()[2], first), $"the email names the wrong player: {Warnings()[2].Body}");

        // A tournament can hold both past their dates. Then they end on the same day, and the guest may still be in the way.
        guest.Contract.EndDate = GlobalValues.CurrentDate.AddDays(3);
        Same(3, WarningsNow(), "emails while the guest goes home in time again");
        guest.Contract.EndDate = GlobalValues.CurrentDate.AddDays(-2);
        first.Contract.EndDate = GlobalValues.CurrentDate.AddDays(-1);
        Same(4, WarningsNow(), "emails once the game holds both loans");
        Check(Names(Warnings()[3], first), $"the email names the wrong player: {Warnings()[3].Body}");
        yield break;
    }

    private static IEnumerable<Wait> OnHome()
    {
        var club = GlobalValues.DataTeam;
        var player = LendOne(club, 10);
        Fill(club, Seats);
        try
        {
            Set(Mod, "LoanWatch", true);
            foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
            Check(LoanWatchTests.Shown(player.Nick)?.Contains("no seat") == true, $"the row doesn't say there is no seat: {LoanWatchTests.Shown(player.Nick)}");
            FreeOne(club);
            foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
            Check(LoanWatchTests.Shown(player.Nick)?.Contains("no seat") == false, $"the row is wrong with a free seat: {LoanWatchTests.Shown(player.Nick)}");
        }
        finally { Set(Mod, "LoanWatch", false); } // The next career opens before the settings are reset, and the panel would note that it has seen its loans.
    }

    private static IEnumerable<Wait> SkipStops()
    {
        var club = GlobalValues.DataTeam;
        var player = LendOne(club, 13);
        Fill(club, Seats);
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a match on the first day");
        Situation.Clear();
        var day = Today;
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: true)) yield return wait;
        Check(Today > day, "the skip didn't leave the first day with the option off");
        Check(StopSkipTests.Text() == null, $"the skip stopped with the option off: {StopSkipTests.Text()}");

        SkipIf(GlobalValues.TryGetTodayMatch(out _), "the skip ended on a match day");
        if (club.FullSquad.Count < Seats) Fill(club, Seats);
        Situation.Clear();
        Set(Mod, "StopForLoanSeats", true);
        day = Today;
        Press("LoopContinue");
        yield return Wait.Until(() => StopSkipTests.Text() != null, "the message about the loan", 15f);
        yield return Wait.Until(() => !CalendarController.Instance.IsDayInProgress, "the skip to stop", 10f);
        Same(day, Today, "the day the skip stopped");
        Check(StopSkipTests.Text()!.Contains(LinkFormatter.DisplayName(player)) && StopSkipTests.Text()!.Contains("no seat"), $"the message doesn't say who has no seat: {StopSkipTests.Text()}");
    }
}
