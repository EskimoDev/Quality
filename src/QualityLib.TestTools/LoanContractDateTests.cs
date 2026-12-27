using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class LoanContractDateTests
{
    internal static void Register()
    {
        Tests.BuiltIn("native: loans restore exact dates after reload", QualityLib.Plugin.Id, () => WithCleanCareer(() => Plain(ExactDates)), fresh: true);
        Tests.BuiltIn("native: loans keep the game's date outside the fix", QualityLib.Plugin.Id, () => WithCleanCareer(() => Plain(GameDates)), fresh: true);
    }

    internal static IEnumerable<Wait> WithCleanCareer(Func<IEnumerable<Wait>> run)
    {
        // Even a failed assertion must leave the test slot as it was before any of the deals.
        var test = new Steps(run);
        while (!test.Advance()) yield return Wait.Pause(0f);
        foreach (var wait in Fresh(null)) yield return wait;
        if (test.Failure is { } failure) throw new TestFailed(failure);
        if (test.Skipped is { } reason) throw new TestSkipped(reason);
    }

    /// <summary>
    /// Opens the career once more with Quality Plus off. These tests are about the library, so Quality's own settings stay as they are in this copy.
    /// They turn the calendar back a few days, and with QP Personality on the career would save characters from the future.
    /// </summary>
    private static IEnumerable<Wait> Plain(Func<IEnumerable<Wait>> run)
    {
        const string quality = "eskimodev.quality";
        if (BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey(quality)) Set(quality, "QualityPlus", false);
        foreach (var wait in Fresh(null)) yield return wait;
        foreach (var wait in run()) yield return wait;
    }

    private static DateTime LoanDay()
    {
        var today = GlobalValues.CurrentDate;
        return new DateTime(today.Year, today.Month, 15, 16, 0, 0);
    }

    private static DataPlayer[] PlayersAt(DataTeam team, int count) => team.GetAllPlayers().Snapshot()
        .Where(p => !p.Retired && p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }).Take(count).ToArray();

    private static void Lend(DataPlayer player, DataTeam parent, DataTeam borrower, DateTime start, DateTime oldEnd)
    {
        GlobalValues.CurrentDate = new(start.Ticks);
        player.Contract.EndDate = new(oldEnd.Ticks);
        ComingUpTests.Lend(player, parent, borrower);
        Same(borrower.Id, player.TeamId, "the player's club during the loan");
        Check(ContractEngine.IsOnLoan(player), "the game didn't start the loan");
        Same(start.AddMonths(6).Date, new DateTime(player.Contract.EndDate.Ticks).Date, "the end date of the loan itself");
    }

    private static void Return(DataPlayer player, string parent, DateTime day, DateTime expected, bool early = false)
    {
        var due = new DateTime(player.Contract.EndDate.Ticks).Date;
        var wage = player.Contract.CurrentOffer.Salary;
        Check(early ? day.Date < due : day.Date == due, "the test is on the wrong day of the loan");
        GlobalValues.CurrentDate = new(day.Ticks);
        if (early) ContractEngine.Instance.FirePlayer(player);
        else ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired);
        Same(parent, player.TeamId, "the club the game returned the player to");
        Check(player.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }, "the game didn't restore the parent contract");
        Same(wage, player.Contract.Salary, "the wage the game restored");
        Same(expected.Date, new DateTime(player.Contract.EndDate.Ticks).Date, "the end date of the returned player's contract");
    }

    private static IEnumerable<Wait> ExactDates()
    {
        var club = GlobalValues.DataTeam;
        var main = PlayersAt(club, 1).Single();
        var academy = Experiments.Academy();
        var reserve = academy.GetAllPlayers().Snapshot().First(p => !p.Retired && !ContractEngine.IsOnLoan(p));
        if (reserve.Contract is not { IsContract: true }) ComingUpTests.Hire(reserve);
        var borrower = Experiments.Rivals().First(t => t.GetAllPlayers().Count <= 8);
        var start = LoanDay();
        var mainEnd = start.AddMonths(10).AddDays(-9);
        var academyEnd = start.AddMonths(9).AddDays(9);
        Lend(main, club, borrower, start, mainEnd);
        Lend(reserve, academy, borrower, start, academyEnd);
        var (mainId, reserveId, clubId, academyId) = (main.Id, reserve.Id, club.Id, academy.Id);

        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;

        var early = start.AddDays(20).AddHours(-7);
        Return(DataPlayers.Get(reserveId), academyId, early, early.AddDays((academyEnd.Date - start.Date).Days), early: true);
        var due = start.AddMonths(6).AddHours(-7);
        Return(DataPlayers.Get(mainId), clubId, due, due.AddDays((mainEnd.Date - start.Date).Days));
    }

    private static IEnumerable<Wait> GameDates()
    {
        var club = GlobalValues.DataTeam;
        var players = PlayersAt(club, 3);
        Same(3, players.Length, "first-team players with a contract");
        var start = LoanDay();
        var due = start.AddMonths(6);
        var oldEnd = start.AddMonths(10).AddDays(-9);
        var borrower = Experiments.Rivals().First(t => t.GetAllPlayers().Count <= 8);
        var rival = Experiments.Players().First(p => p.TeamId != borrower.Id && !p.Retired
            && p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME } && DataTeams.Get(p.TeamId)?.GetAllPlayers().Count <= 10);
        var rivalClub = DataTeams.Get(rival.TeamId);
        var enabled = LoanContractDates.Enabled;
        try
        {
            LoanContractDates.Enabled = false;
            Lend(players[0], club, borrower, start, oldEnd);
            Lend(players[1], club, borrower, start, oldEnd);
            Return(players[0], club.Id, due, due.AddMonths(10));

            LoanContractDates.Enabled = true;
            Return(players[1], club.Id, due, due.AddMonths(10)); // Started without the fix.
            Lend(players[2], club, borrower, due, due.AddDays(8));
            Lend(rival, rivalClub, borrower, due, due.AddMonths(10).AddDays(-9));
            var later = due.AddMonths(6);
            Return(players[2], club.Id, later, later.AddMonths(1));
            Return(rival, rivalClub.Id, later, later.AddMonths(10));
        }
        finally { LoanContractDates.Enabled = enabled; }
        yield break;
    }
}
