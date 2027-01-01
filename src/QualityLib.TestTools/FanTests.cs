using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.SponsorDealTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Fans, popularity and stickers of QP Finances. The money in the books, the players' popularity and the game's own payouts decide.</summary>
internal static class FanTests
{
    internal static void Register()
    {
        TestCommands.Register("fanpicture", "fanpicture overview|report: switches QP Finances on and opens your club's Overview with its fans, or a finance report with the merchandise. Changes the open career, but doesn't save it.", Picture);
        Test("fans buy merchandise once a month", () => NotCounted(Merchandise));
        Test("fans come with a title and leave with a star", () => NotCounted(TitleAndStar));
        Test("fans see the players who are watched", Fame);
        Test("fans are on Overview", OnOverview);
        Test("stickers pay by viewers and fans", () => NotCounted(Stickers));

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("finances " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    /// <summary>
    /// Opens the career once more with the option off. The settings go back only after the career was opened, so a test before this one can have left the
    /// option on, and then the fans are counted before the test makes the club known.
    /// </summary>
    internal static IEnumerable<Wait> NotCounted(Func<IEnumerable<Wait>> run)
    {
        Set(Mod, "QPFinances", false);
        foreach (var wait in Fresh(null)) yield return wait;
        foreach (var wait in run()) yield return wait;
    }

    private static IEnumerable<Wait> Picture(string[] words)
    {
        Check(InCareer && words.Length == 1 && words[0] is "overview" or "report", "open a test career first, then use fanpicture overview or fanpicture report");
        ModMenu.Close();
        On();
        if (words[0] == "overview")
        {
            foreach (var wait in TeamPageTests.OpenPage(GlobalValues.DataTeam)) yield return wait;
            yield break;
        }
        Check(DataStaffs.GetMyStaffByRole(StaffRole.CFO, true) != null, "the club has no one who writes the finance report");
        ToThe(1);
        ToThe(1);
        FinancesEventEngine.Instance.SendReport(3); // Monthly, as the game sends it on this day.
        Emails.Open(DataEmails.Emails.Snapshot().Last());
        yield return PageReady("inbox", 0.5f);
    }

    /// <summary>Makes the club known enough for about five million fans. Before the option is on.</summary>
    /// <returns>How many it should start with.</returns>
    internal static double Famous()
    {
        var club = GlobalValues.DataTeam;
        var place = Math.Pow(DataTeams.GetERSPlace(club), -0.7);
        club.PRRating = (int)Math.Round(90 * Math.Sqrt(5_000_000 / (9_000_000 * place)));
        return 9_000_000 * place * Math.Pow(club.PRRating / 90.0, 2);
    }

    /// <summary>What the books have from fans for today.</summary>
    private static List<int> Sold() => DataFinances.Club.Transactions.Snapshot()
        .Where(t => new DateTime(t.Date.Ticks).Date == Now && t.Description?.Contains("[QP:fans:") == true).Select(t => t.Amount).ToList();

    internal static int OneSale() => Sold() is { Count: 1 } one ? one[0] : throw new TestFailed($"{Sold().Count} bookings of merchandise today");

    private static IEnumerable<Wait> Merchandise()
    {
        var fans = Famous();
        On();
        var began = Now;
        do NextDay();
        while (Now.AddDays(1).Day != 1);
        SaveNow();
        var early = File.ReadAllBytes(FileHere);
        var before = DataFinances.Club.TotalBudget;
        NextDay();
        var sum = OneSale();
        // 40% are loyal and spend 2 cents, the others 0.4 cents. Only the days it was on count.
        var month = Now.AddMonths(-1);
        var part = (Now - (began > month ? began : month)).TotalDays / (Now - month).TotalDays;
        Check(Math.Abs(sum - fans * 0.0104 * part) <= 100, $"{fans:0} fans spent {sum} in {part:0.00} of a month");
        Same(before + sum, DataFinances.Club.TotalBudget, "all budgets after the 1st");
        DayAdvance.HasBegun();
        Set(Mod, "QPFinances", false);
        Set(Mod, "QPFinances", true);
        DayAdvance.HasBegun();
        Same(1, Sold().Count, "bookings after the 1st was worked out again");
        SaveNow();
        // With the file from the day before, as after a crash between the game's file and ours.
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllBytes(FileHere, early))) yield return wait;
        DayAdvance.HasBegun();
        Same(1, Sold().Count, "bookings with an older file");
        ToThe(1);
        Same(1, Sold().Count, "bookings a month later");
        Set(Mod, "QPFinances", false);
        ToThe(1);
        Same(0, Sold().Count, "bookings while it was off");
    }

    private static IEnumerable<Wait> TitleAndStar()
    {
        var club = GlobalValues.DataTeam;
        Famous();
        var star = club.GetMainSquadPlayers().Snapshot().OrderByDescending(p => p.PrRating).First();
        star.PrRating = 100;
        On();
        ToThe(1);
        ToThe(1); // The first month can be a part of one.
        var start = OneSale();
        NextDay();
        Win(club);
        ToThe(1);
        var after = OneSale();
        Check(after > start, $"merchandise was {start} before a title and {after} after it");
        club.MainSquad.Remove(star.Id);
        club.FullSquad.Remove(star.Id);
        ToThe(1);
        Check(OneSale() < after, $"merchandise was {after} with the star and {OneSale()} without");
        yield break;
    }

    /// <summary>A Major that ended today with this club's title, without prize money. It has the name of the game's nearest Major, for pictures.</summary>
    internal static string Win(DataTeam club)
    {
        var today = GlobalValues.CurrentDate.Ticks;
        var year = TimeSpan.TicksPerDay * 365;
        var name = DataTournaments.GetByDateRange(new(today - year), new(today + year), null).Snapshot()
            .Where(t => t.Tier == TournamentType.Major && !string.IsNullOrEmpty(t.Name) && t.Id?.StartsWith("quality-") != true)
            .OrderBy(t => Math.Abs(t.DateEnd.Ticks - today)).FirstOrDefault()?.Name ?? "Test Major";
        var title = new DataTournament
        {
            Id = $"quality-title-{Guid.NewGuid():N}", Name = name, Tier = TournamentType.Major, State = TournamentState.Finished, DateEnd = GlobalValues.CurrentDate,
        };
        title.FinalList.Add(new TournamentFinalData(1, club, 0, 0));
        DataTournaments.Add(title);
        return name;
    }

    private static IEnumerable<Wait> Fame()
    {
        // With the option off first. These days have none of the game's own changes.
        ToThe(1);
        var (clubs, _) = Watched();
        var off = Everyone();
        ToThe(1);
        Check(off.SequenceEqual(Everyone()), "popularity moved while it was off");

        On();
        (clubs, var top) = Watched();
        var before = Everyone().ToDictionary(p => p.Id, p => p.Fame);
        ToThe(1);
        var now = Everyone().ToDictionary(p => p.Id, p => p.Fame);
        Same(before.Values.Sum(f => (long)f), now.Values.Sum(f => (long)f), "the popularity of the whole world");
        Check(Change(clubs) > 0, $"the players everybody watched changed by {Change(clubs)}");
        Check(Change(top) < 0, $"the best clubs, whom nobody watched, changed by {Change(top)}");
        foreach (var (id, fame) in now)
        {
            if (fame == before[id]) continue;
            Check(fame < before[id] || fame <= DataPlayer.GetPrCeilingByCareer(id), $"{id} went above the game's ceiling");
            Check(fame > before[id] || before[id] < 80 || DataPlayer.GetPrCeilingByCareer(id) < 95, $"{id} has one of the greatest careers and fell");
        }
        yield break;

        int Change(List<DataTeam> of) => of.SelectMany(c => c.GetAllPlayers().Snapshot()).Sum(p => now[p.Id] - before[p.Id]);

        static List<(string Id, int Fame)> Everyone() => DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Select(p => (p.Id, p.PrRating)).ToList();

        // In the middle of a month, clubs further down play before a big crowd.
        static (List<DataTeam> Seen, List<DataTeam> Top) Watched()
        {
            ToThe(10);
            var table = DataTeams.ERSTable().Snapshot().Where(t => !t.IsAcademy && !t.IsDisbanded && t.MainSquad?.Count >= 5 && t.Id != GlobalValues.TeamId).ToList();
            var seen = table.Skip(60).Take(60).ToList();
            Check(seen.Count == 60, "there are too few clubs");
            for (var i = 0; i < seen.Count; i += 2) MatchStorage.Add(Match(seen[i], seen[i + 1], TypeMatch.GROUP, 40_000_000));
            return (seen, table.Take(30).ToList());
        }
    }

    internal static DataMatch Match(DataTeam one, DataTeam two, TypeMatch type, int viewers, string tournament = "") => new()
    {
        Id = $"quality-fans-{Guid.NewGuid():N}", Team1Id = one.Id, Team2Id = two.Id, Team1Score = 2, Team2Score = 0, TournamentId = tournament, SeriesType = SeriesType.Bo3, Type = type,
        Date = GlobalValues.CurrentDate, IsMatchOver = true, ViewersBase = viewers / 4, ViewersPeak = viewers / 3, ViewersTotal = viewers,
    };

    private static IEnumerable<Wait> OnOverview()
    {
        On();
        foreach (var wait in TeamPageTests.OpenPage(GlobalValues.DataTeam)) yield return wait;
        Check(Active<TMP_Text>().Any(t => t.text == "Fans") && Active<TMP_Text>().Any(t => t.text?.EndsWith("(40% loyal)") == true), "Overview doesn't say how many fans the club has");
        Set(Mod, "QPFinances", false);
        foreach (var wait in TeamPageTests.OpenPage(GlobalValues.DataTeam)) yield return wait;
        Check(!Active<TMP_Text>().Any(t => t.text == "Fans"), "Overview shows fans while it is off");
    }

    /// <summary>The game makes and pays the payouts here, for a Major that only exists in this test.</summary>
    private static IEnumerable<Wait> Stickers()
    {
        var club = GlobalValues.DataTeam;
        var rival = DataTeams.ERSTable().Snapshot().First(t => t.Id != club.Id && !t.IsAcademy);
        var major = new DataTournament { Id = "quality-major", Name = "Test Major", Tier = TournamentType.Major };
        var matches = new Il2CppSystem.Collections.Generic.List<DataMatch>();
        foreach (var (type, viewers) in new[] { (TypeMatch.QUARTER, 1_000_000), (TypeMatch.SEMI_FINAL, 2_000_000), (TypeMatch.FINAL, 3_000_000) })
            matches.Add(Match(club, rival, type, viewers, major.Id));

        var fans = Famous();
        var (old, theirs) = (Build(club), Build(rival).Amount);
        Same(1_400_000, old.Amount, "the game's own payout for a title"); // 5 cents x 14 x the average match.
        On();
        var fresh = Build(club);
        Check(Math.Abs(fresh.Amount - (0.12 * 2_000_000 + 0.02 * fans) * 1.5) <= 2, $"a title with {fans:0} fans brings {fresh.Amount}");
        Same(fresh.Amount, fresh.Matches.Snapshot().Sum(m => m.Amount), "the money of all matches");
        Same(fresh.Amount, fresh.Stickers.Snapshot().Sum(s => s.Amount), "the money of all stickers");
        Same(theirs, Build(rival).Amount, "another club's payout");
        foreach (var (payout, name) in new[] { (old, "a payout from before"), (fresh, "a new payout") })
        {
            var first = StickerMoney.PayMonth(payout, GlobalValues.CurrentDate, false);
            Check(Math.Abs(first - payout.Amount * 0.55) <= 1, $"{name} of {payout.Amount} starts with {first}");
        }
        Same(1_400_000, old.Amount, "the payout from before");
        Set(Mod, "QPFinances", false);
        Same(1_400_000, Build(club).Amount, "the game's payout after switching off");
        yield break;

        StickerPayout Build(DataTeam team) => StickerMoney.Build(major, team, matches.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataMatch>>(), GlobalValues.CurrentDate)
            ?? throw new TestFailed("the game made no payout");
    }
}
