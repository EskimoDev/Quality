using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Letters about contracts and loans that end late in a month. The game's own checks run on every day too, so a second letter would show.</summary>
internal static class MissedNoticeTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("native: notices for contracts that end late in a month", Mod, () => LoanContractDateTests.WithCleanCareer(Contracts), fresh: true);
        Tests.BuiltIn("native: notices for loans that end late in a month", Mod, () => LoanContractDateTests.WithCleanCareer(Loans), fresh: true);
        Tests.BuiltIn("native: notices on a new day, without agreed deals and staff", Mod, () => LoanContractDateTests.WithCleanCareer(NewDay), fresh: true);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static List<DataPlayer> OwnPlayers(int count)
    {
        var players = GlobalValues.DataTeam.GetAllPlayers().Snapshot()
            .Where(p => p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME } && !DataOffers.ReturnIsUserInTransfers(p)).Take(count).ToList();
        Same(count, players.Count, "players with a contract and no agreed deal");
        return players;
    }

    /// <summary>Today's letters with this player's contract in them. New ones are at the end of the list.</summary>
    private static List<DataEmail> Letters(DataPlayer player)
    {
        var link = LinkFormatter.FormatPlayerContract(player, LinkDisplayMode.Nick);
        return DataEmails.Emails.Snapshot().AsEnumerable().Reverse().TakeWhile(e => new DateTime(e.Date.Ticks).Date == Today).Where(e => e.Body?.Contains(link) == true).ToList();
    }

    /// <summary>Runs the game's check and then the fix on each of these days. Returns the days with a letter for each player, from the game alone and in total.</summary>
    private static (List<string> Game, List<string> All) Walk(DateTime from, DateTime to, List<DataPlayer> players, Action gameCheck, Action<DataPlayer, DataEmail>? seen = null)
    {
        var (game, all) = (players.Select(_ => new List<DateTime>()).ToList(), players.Select(_ => new List<DateTime>()).ToList());
        try
        {
            for (var day = from; day <= to; day = day.AddDays(1))
            {
                GlobalValues.CurrentDate = new(day.AddHours(9).Ticks);
                MissedNotices.Enabled = false;
                gameCheck();
                MissedNotices.NewDay();
                Note(game, day, null);
                MissedNotices.Enabled = true;
                MissedNotices.NewDay();
                Note(all, day, seen);
            }
        }
        finally { MissedNotices.Enabled = true; }
        return (game.Select(Text).ToList(), all.Select(Text).ToList());

        void Note(List<List<DateTime>> days, DateTime day, Action<DataPlayer, DataEmail>? look)
        {
            for (var i = 0; i < players.Count; i++)
                foreach (var letter in Letters(players[i]))
                {
                    days[i].Add(day);
                    look?.Invoke(players[i], letter);
                }
        }
    }

    private static string Text(IEnumerable<DateTime> days) => string.Join(", ", days.Select(d => $"{d:yyyy-MM-dd}"));

    private static IEnumerable<Wait> Contracts()
    {
        var club = GlobalValues.DataTeam;
        var year = Today.Year + 1;
        var players = OwnPlayers(3);
        var ends = new[] { new DateTime(year, 12, 31), new DateTime(year + 1, 3, 31), new DateTime(year, 12, 28) };
        for (var i = 0; i < 3; i++) players[i].Contract.EndDate = new(ends[i].Ticks);

        var (game, all) = Walk(new(year, 6, 1), new(year + 1, 3, 30), players,
            () => UserEventEngine.CheckContractExpiryNotifications(GlobalValues.CurrentDate, club, CreatorDataEmails.Emails));
        Same("", game[0], "the game's own letters for 31 December");
        Same($"{year}-12-31", game[1], "the game's own letters for 31 March");
        Same($"{year}-06-28, {year}-09-28, {year}-11-28", game[2], "the game's own letters for 28 December");
        Same($"{year}-06-30, {year}-09-30, {year}-11-30", all[0], "all letters for 31 December");
        Same($"{year}-09-30, {year}-12-31, {Text(new[] { new DateTime(year + 1, 3, 1).AddDays(-1) })}", all[1], "all letters for 31 March");
        Same(game[2], all[2], "all letters for 28 December");
        yield break;
    }

    /// <summary>With a full squad at home, the letter one month before warns about it, and the earlier ones don't.</summary>
    private static IEnumerable<Wait> Loans()
    {
        var club = GlobalValues.DataTeam;
        var year = Today.Year + 1;
        var players = OwnPlayers(2);
        var borrower = Experiments.Rivals().First(t => t.GetAllPlayers().Count <= 8);
        foreach (var player in players)
        {
            ComingUpTests.Lend(player, club, borrower);
            Check(ContractEngine.IsOnLoan(player) && player.TeamId == borrower.Id, "the game didn't start the loan");
        }
        players[0].Contract.EndDate = new(new DateTime(year, 12, 31).Ticks);
        players[1].Contract.EndDate = new(new DateTime(year, 12, 28).Ticks);
        foreach (var free in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Where(p => string.IsNullOrEmpty(p.TeamId) && !p.Retired)
                     .Take(LoanEngine.FreeSeatsAtHome(club))) club.AddUser(free);
        Check(LoanEngine.FreeSeatsAtHome(club) <= 0, "the squad at home isn't full");

        // The longest part of the game's warning without a name or number in it.
        var warning = Regex.Split(EmailTexts.Get("LoanReturn_SquadFullWarning"), @"\{.*?\}").OrderByDescending(part => part.Length).First().Trim();
        var warned = players.ToDictionary(p => p.Id, _ => new List<DateTime>());
        var (game, all) = Walk(new(year, 6, 1), new(year, 12, 27), players,
            () => UserEventEngine.CheckLoanReturnNotifications(GlobalValues.CurrentDate, club, CreatorDataEmails.Emails),
            (player, letter) => { if (letter.Body.Contains(warning)) warned[player.Id].Add(Today); });
        Same("", game[0], "the game's own letters for 31 December");
        Same($"{year}-06-28, {year}-09-28, {year}-11-28", game[1], "the game's own letters for 28 December");
        Same($"{year}-06-30, {year}-09-30, {year}-11-30", all[0], "all letters for 31 December");
        Same(game[1], all[1], "all letters for 28 December");
        Same($"{year}-11-28", Text(warned[players[1].Id]), "the game's own warning about the full squad");
        Same($"{year}-11-30", Text(warned[players[0].Id]), "the warning about the full squad for 31 December");
        yield break;
    }

    /// <summary>What runs at the start of a real day, with Quality's reminders about staff on.</summary>
    private static IEnumerable<Wait> NewDay()
    {
        var club = GlobalValues.DataTeam;
        var year = Today < new DateTime(Today.Year, 11, 30) ? Today.Year : Today.Year + 1;
        var player = OwnPlayers(1)[0];
        var staff = club.GetAllStaffs().Snapshot().First(s => s.Contract is { IsContract: true });
        player.Contract.EndDate = staff.Contract.EndDate = new(new DateTime(year, 12, 31).Ticks);
        GlobalValues.CurrentDate = new(new DateTime(year, 11, 30, 9, 0, 0).Ticks);
        Set(Mod, "StaffContractReminders", true);

        var deal = new ContractOffer(GlobalValues.CurrentDate.AddDays(5), 24, player, GlobalValues.TeamId, player.Contract.Salary, 0, TypeContract.FULLTIME, 0);
        DataOffers.ContractTransfers.Add(deal);
        try
        {
            DayAdvance.HasBegun();
            Same(0, Letters(player).Count, "letters about a player who has already agreed");
            Same(1, AboutStaff(), "Quality's reminders about the staff member");

            deal.IsActiveNegolations = false;
            MissedNotices.Enabled = false;
            DayAdvance.HasBegun();
            Same(0, Letters(player).Count, "letters without the fix");
            MissedNotices.Enabled = true;
            DayAdvance.HasBegun();
            var letters = Letters(player);
            Same(1, letters.Count, "letters once the deal was called off");
            Check(!letters[0].Body.Contains(Ends()), "the letter also names the staff member's contract");
            Check(!letters[0].IsActive && !letters[0].IsRead, "the letter holds up the day or is already read");

            GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
            DayAdvance.HasBegun();
            Same(0, Letters(player).Count, "letters on the day after");
        }
        finally
        {
            MissedNotices.Enabled = true;
            DataOffers.ContractTransfers.Remove(deal);
        }
        yield break;

        // The scout signs the player's letter, so look for the name on a line about a contract.
        string Ends() => $"{Emails.Link(staff)}, ";
        int AboutStaff() => DataEmails.Emails.Snapshot().Count(e => new DateTime(e.Date.Ticks).Date == Today && e.Body?.Contains(Ends()) == true);
    }
}
