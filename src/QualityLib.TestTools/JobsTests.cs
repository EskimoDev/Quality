using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.TestCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class JobsTests
{
    internal static void Enable(bool on = true) => Set(PlusTests.Mod, "SwitchClubs", on);
    private static JsonElement Book() => JsonSerializer.SerializeToElement(Ask("Jobs", "get_Book"), new JsonSerializerOptions { IncludeFields = true });
    internal static string[] Ids(string field) => Book().GetProperty(field).Deserialize<string[]>()!;
    internal static string Vacancy()
    {
        var book = Book();
        var offers = book.GetProperty("Offers").EnumerateArray().Select(o => o.GetProperty("Club").GetString());
        var pending = book.GetProperty("Applications");
        return book.GetProperty("Open").Deserialize<string[]>()!.FirstOrDefault(id => !offers.Contains(id) && !pending.TryGetProperty(id, out _))
            ?? throw new TestFailed("no vacancy without an offer or a pending application");
    }

    private static DataEmail[] Questions() => EmailCards.Unanswered().Where(e =>
        LibraryData.Now.EmailCards[EmailCards.KeyOf(e)].Name.StartsWith("job-", StringComparison.Ordinal)).ToArray();

    internal static void Register()
    {
        TestCommands.Register("clubjobs", "clubjobs [round | offer <club> | sack]: show jobs. An offer turns on Switch clubs and opens the letter.", Command);
        Test("round and reload", Round);
        Test("deadline and decline", Deadline);
        Test("accept, fixtures and bids", Move);
        Test("bankruptcy", () => End(true, true));
        Test("inactivity", () => End(false, true));
        Test("off, bankruptcy", () => End(true, false));
        Test("off, inactivity", () => End(false, false));
        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("clubs jobs " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    internal static IEnumerable<DataTeam> OfferClubs() => DataTeams.ERSTable().Snapshot()
        .Where(t => !t.IsAcademy && !t.IsDisbanded && t.Id != GlobalValues.TeamId);

    internal static DataTeam FindClub(string name, IEnumerable<DataTeam> clubs)
    {
        var found = clubs.Where(t => t.Id == name || string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(t.Nick, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count != 1) Fail("give one club name, short name or id from clubs");
        return found[0];
    }

    private static IEnumerable<Wait> Command(string[] args)
    {
        if (!GameEvents.IsCareerOpen) Fail("open a career first");
        if (args.Length > 1 && args[0] == "offer")
        {
            var name = string.Join(" ", args.Skip(1));
            var team = FindClub(name, OfferClubs());
            ModMenu.Close(); // Leave the Quality Plus question unanswered.
            Enable();
            yield return Wait.Pause(0.1f);
            var letter = Offer(team);
            Emails.Open(letter);
            yield return Wait.Until(() => Active<EmailView>().Any(v => v._email?.Pointer == letter.Pointer)
                && Active<Button>().Any(b => b.name == "Accept job"), "the job offer in Mail", 5f);
        }
        else if (Ask("Jobs", "get_Book") == null) Fail("turn on Switch clubs");
        else if (args is ["round"]) Ask("Jobs", "Round");
        else if (args is ["sack"])
        {
            if (GlobalValues.ManagerUndismissable) Fail("the career protects the manager from dismissal");
            Ask("Jobs", "Sack");
        }
        else if (args.Length != 0) Fail("clubjobs [round | offer <club> | sack]");
        var book = Book();
        var score = book.GetProperty("Reputation").GetDouble();
        Print($"reputation {score:0.00}, {Ask("Jobs", "Known", score)}, goal {Ask("Jobs", "Goal", book.GetProperty("Goal").GetInt32())}");
        foreach (var id in Ids("Open").Concat(Ids("Choices")).Distinct())
        {
            if (DataTeams.Get(id) is not { } team) continue;
            var place = (int)Ask("Jobs", "Place", team)!;
            var chance = (int)Ask("Jobs", "Chance", score - (double)Ask("Jobs", "Standing", place)!)!;
            Print($"#{place} {team.Name} {id} {Ask("Jobs", "Chances", chance)}");
        }
        foreach (var offer in book.GetProperty("Offers").EnumerateArray())
            Print($"offer {offer.GetProperty("Club")} until {offer.GetProperty("Deadline").GetDateTime():d MMM yyyy}");
        Print(book.GetProperty("Next").GetString() == "" ? "no move agreed" : $"moving to {book.GetProperty("Next")} from {book.GetProperty("Due").GetDateTime():d MMM yyyy}");
    }

    private static IEnumerable<Wait> Round()
    {
        Enable();
        SaveNow();
        Ask("Jobs", "Round");
        var ids = Ids("Open");
        var letters = Questions().Select(e => e.Subject).ToArray();
        Check(letters.Length <= 2, "more than two unsolicited letters");
        JobsRoundTests.CheckRound(ids, Book().GetProperty("Reputation").GetDouble());
        foreach (var (gap, expected) in new[] { (5d, 90), (4.9, 65), (-3d, 65), (-3.1, 25), (-10d, 25), (-10.1, 0) })
            Same(expected, (int)Ask("Jobs", "Chance", gap)!, $"chance at {gap}");
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Ask("Jobs", "Round");
        Check(ids.SequenceEqual(Ids("Open")), "different openings after loading");
        Check(letters.SequenceEqual(Questions().Select(e => e.Subject)), "different clubs wrote after loading");
        var applied = ids.Count(id => Ask("Jobs", "Apply", DataTeams.Get(id)) is true);
        Same(Math.Min(3, ids.Length - letters.Length), applied, "applications taken");
        var before = DataEmails.Emails.Count;
        for (var i = 1; i <= 7; i++)
        {
            GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
            Ask("Jobs", "NewDay");
            if (i < 3) Same(before, DataEmails.Emails.Count, "a reply before day three");
        }
        Check(DataEmails.Emails.Count >= before + applied, "missing application replies");
    }

    internal static DataEmail Offer(DataTeam team)
    {
        var before = Questions().Select(e => e.Pointer).ToHashSet();
        Check(Ask("Jobs", "Offer", team) is true, "could not get an offer");
        return Questions().Single(e => !before.Contains(e.Pointer));
    }

    private static IEnumerable<Wait> Deadline()
    {
        Enable();
        var club = ClubMoveTests.Free();
        var first = Offer(club);
        Emails.Open(first);
        yield return Wait.Pause(0.4f);
        Click("Decline job");
        Check(!EmailCards.NeedsAnswer(first), "declined letter still needs an answer");
        var letter = Offer(club);
        var deadline = new DateTime(GlobalValues.CurrentDate.Ticks).Date.AddDays(6);
        foreach (var wait in ClubMoveTests.UntilExact(deadline)) yield return wait;
        Check(EmailCards.NeedsAnswer(letter), "offer gone on its last day");
        Emails.Open(letter);
        yield return Wait.Pause(0.4f);
        Check(Active<Button>().Any(b => b.name == "Accept job" && b.IsInteractable()), "cannot accept on the last day");
        foreach (var wait in ClubMoveTests.UntilExact(deadline.AddDays(1))) yield return wait;
        Check(!EmailCards.NeedsAnswer(letter), "expired offer still open");
        Emails.Open(letter);
        yield return Wait.Pause(0.4f);
        Check(!Active<Button>().Any(b => b.name == "Accept job"), "can still accept an expired offer");
    }

    internal static void Bid(DataTeam club, bool allowed)
    {
        var player = club.GetAllPlayers().Snapshot().First(p => p.TeamId == club.Id);
        var count = DataOffers.TransferOffers.Count;
        ContractEngine.Instance.CreateTransferOffer(player, TypeContract.FULLTIME, 0, 100000, GlobalValues.CurrentDate.AddDays(10), false);
        Same(count + (allowed ? 1 : 0), DataOffers.TransferOffers.Count, $"bids for {club.Name}");
    }

    private static IEnumerable<Wait> Move()
    {
        Enable();
        Situation.Clear();
        var old = GlobalValues.TeamId;
        var next = ClubMoveTests.Free();
        var destination = next.Id;
        var manager = DataStaffs.GetMyStaffByRole(StaffRole.CEO).Id;
        Emails.Open(Offer(next));
        yield return Wait.Pause(0.4f);
        Check(Active<Button>().Any(b => b.name == "View job club"), "missing club button");
        Click("Accept job");
        Bid(next, false);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        var home = DataTeams.Get(old);
        next = DataTeams.Get(destination);
        Bid(next, false);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(6);
        Check(ClubMove.IsQuietDay(next), "could not check the early move on a quiet day");
        yield return Wait.Pause(0.3f);
        Same(home.Id, GlobalValues.TeamId, "club six days later");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        foreach (var wait in AfterFixture(next)) yield return wait;
        Same(manager, DataStaffs.GetMyStaffByRole(StaffRole.CEO).Id, "manager after the move");
        Bid(home, false);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(179);
        Bid(home, false);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        Bid(home, true);
    }

    internal static IEnumerable<Wait> AfterFixture(DataTeam next, IEnumerable<Wait>? choose = null)
    {
        var old = GlobalValues.TeamId;
        var match = new DataMatch { Team1Id = next.Id, Team2Id = old, Date = GlobalValues.CurrentDate };
        GlobalValues.TodayMatches.Add(match);
        try
        {
            if (choose != null)
                foreach (var wait in choose) yield return wait;
            yield return Wait.Pause(0.3f);
            Same(old, GlobalValues.TeamId, "moved on a match day");
            Bid(next, false);
        }
        finally { GlobalValues.TodayMatches.Remove(match); }
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        Check(ClubMove.IsQuietDay(next), "no quiet day after the fixture");
        yield return Wait.Until(() => GlobalValues.TeamId != old, "the move on the first quiet day", 5f);
        Same(next.Id, GlobalValues.TeamId, "club on the first quiet day");
    }

    private static IEnumerable<Wait> End(bool bankruptcy, bool on)
    {
        if (on) JobsRoundTests.StartWithQuietChoice();
        else Enable(false);
        Situation.Clear();
        GlobalValues.ManagerUndismissable = false;
        var old = GlobalValues.TeamId;
        if (!on)
        {
            var before = DataEmails.Emails.Count;
            Ask("Jobs", "Round");
            var club = ClubMoveTests.Free();
            Ask("Jobs", "Offer", club);
            Same(before, DataEmails.Emails.Count, "job mail with the option off");
            Bid(club, true);
            Situation.Clear();
        }
        Fire(bankruptcy);
        yield return Wait.Pause(0.4f);
        Same(!on, bankruptcy ? BankruptcyEventEngine.Instance.IsCareerEnded : InactivityEventEngine.Instance.IsCareerEnded, "career ended");
        Same(on ? 1 : 0, Questions().Length, "choice letters");
        if (!on) yield break;
        var letter = Questions().Single();
        Emails.Open(letter);
        yield return Wait.Pause(0.4f);
        Check(Situation.DayIsHeld(), "the day passed after just reading the letter");
        yield return JobsPageTests.Ready();
        var next = JobsPageTests.QuietChoice();
        foreach (var wait in JobsPageTests.Choose(next)) yield return wait;
        yield return Wait.Pause(0.3f);
        Check(!EmailCards.NeedsAnswer(letter) && !Situation.DayIsHeld(), "day still held after answering");
        Same(next.Id, GlobalValues.TeamId, "club after dismissal");
        Check(GlobalValues.TeamId != old, "still at the old club");
    }

    internal static void Fire(bool bankruptcy)
    {
        if (bankruptcy)
        {
            DataFinances.TransferBudget -= DataFinances.TotalBudget + 1;
            BankruptcyEventEngine.Instance.RestoreState(new BankruptcySaveData { Stage = 2, LastWarningDate = GlobalValues.CurrentDate.AddDays(-31) });
            BankruptcyEventEngine.Instance.NextDay();
        }
        else
        {
            InactivityEventEngine.Instance.RestoreState(new InactivitySaveData { Stage = 1, LastCompetitiveMatchDate = GlobalValues.CurrentDate.AddDays(-366) });
            InactivityEventEngine.Instance.NextDay();
        }
    }
}
