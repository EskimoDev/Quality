using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class PersonMatterTests
{
    private const string Mod = PlusTests.Mod;

    internal static void Register()
    {
        Test("characters from after the save", WrongDay);
        Test("pause and resume through saves", Pause);
        Test("own bench and wishes, Contracts off and switching back", Native);
        Test("Monday, deadline, one penalty and one receipt", Broken);
        Test("26 weeks, one morale step across saves", Kept);
        Test("one letter, no saved talk, Contracts off", Bench);
        Test("bid refusal and the player's page", Refusal);
        Test("a wish replaced by the game", Replaced);
        Test("a year with the game's skips", Year);
        Test("first price bid only, save before and after", Price);
        Test("IGL returned and paid", Captain);
        Test("renewal, loan, academy, sale and retirement", Moves);
        Test("one final refusal at a time", Two);
        Test("three monthly falls", Fall);
        Test("five losses on the date, six losses on the date", Streak);
        Test("cut clause, starter maps, restoration and a bid", Clause);
        foreach (var word in new[] { -1, 0, 1 })
            Test($"all missed dates with Word {word}", () => Missed(word));

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    private static IEnumerable<Wait> Native()
    {
        var before = Experiments.Unrest();
        Check(before.Bench > 0 && before.Leave > 0, "no ordinary complaints");
        Enable();
        var on = Experiments.Unrest();
        Same((0, 0), (on.Bench, on.Leave), "duplicate complaints");
        Set(Mod, "QPPersonality", false);
        var after = Experiments.Unrest();
        Same((before.Bench, before.Leave), (after.Bench, after.Leave), "ordinary complaints after switching off");
        yield break;
    }

    private static IEnumerable<Wait> Broken()
    {
        Enable();
        var player = PlusPlaceTests.WithPromise("Starter");
        var id = player.Id;
        Lean(player, 2, 1);
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(28);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        int Drops() => player.MentalStatus._history.Snapshot().Count(c => c.Reason == MentalChangeReason.PromiseFailed);
        var before = Drops();
        DataFinances.Club.OperationalBudget = 1000000;
        PlusPlaceTests.Days(1);
        DayAdvance.HasBegun();
        Check(player.WantsTransfer, "no wish after the missed date");
        Check(Drops() - before is 0 or 1, "duplicate morale loss");
        SaveNow();
        var key = Key(player);
        var wage = player.Salary;
        for (var i = 0; i < 2; i++) Answer(player, key, "Rotate");
        Check(DataFinances.Club.OperationalBudget == 1000000 - wage, "one wage paid");
        Check(!player.WantsTransfer, "wish stayed after settlement");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        DayAdvance.HasBegun();
        Check(DataFinances.Club.OperationalBudget == 1000000 - wage, "second payment after loading");
    }

    private static IEnumerable<Wait> Kept()
    {
        Enable();
        var player = PlusPlaceTests.WithPromise("Starter");
        var id = player.Id;
        PlusPlaceTests.Play(12, player);
        player.MentalStatus._currentStatus = MentalStatusType.Focused;
        yield return Wait.Pause(.3f);
        int Steps() => player.MentalStatus._history.Snapshot().Count(c => c.Reason == MentalChangeReason.PromiseFulfilled);
        var before = Steps();
        PlusPlaceTests.Days(181);
        Same(before, Steps(), "early morale gain");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        PlusPlaceTests.Days(1);
        Same(before + 1, Steps(), "fulfilled promise");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        PlusPlaceTests.Days(7);
        Same(before + 1, Steps(), "second morale gain");
    }

    private static IEnumerable<Wait> Bench()
    {
        var team = GlobalValues.DataTeam;
        var talks = DataTalks.Talks.Count;
        var mails = PlusPlaceTests.Mails(PersonMailTests.Notice);
        Enable();
        PlusPlaceTests.Days(50);
        var squad = team.GetAllPlayers().Snapshot();
        foreach (var p in squad) p.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        PlusPlaceTests.Play(12, squad[0]);
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(6);
        Same(mails + 1, PlusPlaceTests.Mails(PersonMailTests.Notice), "first bench letter");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        PlusPlaceTests.Days(6);
        Same(mails + 1, PlusPlaceTests.Mails(PersonMailTests.Notice), "two letters in a week");
        PlusPlaceTests.Days(1);
        Same(mails + 2, PlusPlaceTests.Mails(PersonMailTests.Notice), "next bench letter");
        Same(talks, DataTalks.Talks.Count, "a mod talk was saved by the game");
        Set(Mod, "QPPersonality", false);
        PlusPlaceTests.Days(35);
        Same(mails + 2, PlusPlaceTests.Mails(PersonMailTests.Notice), "letters while off");
    }

    private static IEnumerable<Wait> Refusal()
    {
        var player = PlusTests.Players(20).First(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p));
        var buyer = PlusClauseTests.Buyer();
        buyer.ERS = GlobalValues.DataTeam.ERS + 1000;
        PlusClauseTests.Bid(player, buyer, player.TransferCost);
        var email = Offers.Pending.Single(o => o.Person.Id == player.Id).Email;
        var actions = email.Content.Actions;
        var ordinary = actions.GetCancelState().Text;
        DataStandings.Ledger.Matches.Clear(); // A friend from the career's own results would keep the notice away.
        Enable();
        Check(actions.GetCancelState().Text.Contains("4 weeks to fix it"), "no notice before declining");
        Set(Mod, "QPPersonality", false);
        Same(ordinary, actions.GetCancelState().Text, "decline button with notices off");
        Enable();
        actions.Cancel();
        DayAdvance.HasBegun();
        GamePages.OpenPlayer(player);
        yield return Wait.Until(() => PlayerStatisticsTabTests.Window?._player?.Id == player.Id, "player page", 10f);
        var tab = PlayerStatisticsTabTests.Window;
        tab._attributesButton.GetComponentInChildren<UnityEngine.UI.Button>(true).onClick.Invoke();
        yield return Wait.Until(() => tab._attributes.GetComponentsInChildren<TMPro.TMP_Text>().ToArray()
            .Any(t => t.text.Contains("Offer refused")), "the refused offer on Attributes", 5f);
    }

    private static IEnumerable<Wait> Replaced()
    {
        var player = PlusPlaceTests.WithPromise("Starter");
        Enable();
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(29);
        Check(player.WantsTransfer, "no transfer request");
        player.WantsTransferReason = TransferRequestReason.LowLoyalty;
        player.WantsTransferExpiry = GlobalValues.CurrentDate.AddDays(20);
        Set(Mod, "QPPersonality", false);
        SaveNow();
        var id = player.Id;
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Enable();
        PlusPlaceTests.Days(57);
        player = DataPlayers.Get(id);
        SaveNow();
        Answer(player, Key(player), "Price", player.TransferCost);
        Check(player.WantsTransfer && player.WantsTransferReason == TransferRequestReason.LowLoyalty, "another request was cleared");
    }

    private static IEnumerable<Wait> Year()
    {
        Enable();
        var end = new DateTime(GlobalValues.CurrentDate.Ticks).AddYears(1);
        foreach (var wait in NewYearFacts.WithoutTournaments(end)) yield return wait;
        SaveNow();
        Same(0, Errors.Take().Count, "errors in a year");
        Same(GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay, (long)Read()["Saved"]!.GetValue<int>(), "last day saved");
    }

    private static IEnumerable<Wait> Captain()
    {
        Enable();
        var team = GlobalValues.DataTeam;
        var first = team.GetAllPlayers().Snapshot().First(p => p.IsIGL);
        first.WantsTransfer = false;
        var other = team.GetMainSquadPlayers().Snapshot().First(p => p.Id != first.Id);
        Lean(first, 3, 1);
        Lean(other, 3, 0);
        var before = PlusPlaceTests.Mails(PersonMailTests.Notice);
        // A change starts no such notice any more. One from 0.20 still ends by its old rule.
        void Open(string otherwise)
        {
            team.SetIGL(other.Id);
            DayAdvance.HasBegun();
            var club = Ask("PersonCharacter", "Here", Ask("PersonCharacter", "get_Current"));
            Ask("PersonCharacter", "Begin", first, Ask("PersonCharacter", "Queue", club, first, Choice("PersonCharacter+Cause", "Role")) ?? throw new TestFailed(otherwise));
        }
        Open("another matter is open already");
        team.SetIGL(first.Id);
        PlusPlaceTests.Days(8);
        Open("giving the role back didn't close the matter");
        Same(before + 2, PlusPlaceTests.Mails(PersonMailTests.Notice), "notices about the role");
        DataFinances.Club.OperationalBudget = 1000000;
        SaveNow();
        var key = Key(first);
        var mail = DataEmails.Emails.Snapshot().Single(e => e.Subject?.Contains(first.Nick + PersonMailTests.Notice) == true && e.Date.Date.Ticks == GlobalValues.CurrentDate.Date.Ticks);
        Ask("PersonCharacter", "OpenLetter", Ask("PersonCharacter", "Live", first.Id));
        yield return Wait.Until(() => Active<UnityEngine.UI.Button>().Any(b => b.name == "Pay one month's wage"), "settlement card", 5f);
        Set(Mod, "PersonTexts", false);
        var due = new DateTime(mail.Date.Date.Ticks).AddDays(28).ToString("d MMMM yyyy", Translations.Culture);
        yield return Wait.Until(() => Active<TMPro.TMP_Text>().Any(t => t.text == $"There is something to settle by {due}.")
            && Active<EmailView>().Any(v => v._subject.text == mail.Subject && !v._bodyBeforeContent.gameObject.activeInHierarchy), "hidden IGL letter", 5f);
        Set(Mod, "PersonTexts", true);
        yield return Wait.Until(() => Active<EmailView>().Any(v => v._subject.text == mail.Subject && v._bodyBeforeContent.gameObject.activeInHierarchy), "visible IGL letter", 5f);
        yield return Wait.Pause(.4f);
        var button = Active<UnityEngine.UI.Button>().Single(b => b.name == "Pay one month's wage");
        NativeTests.Press(button.GetComponent<UnityEngine.RectTransform>());
        Answer(first, key, "Pay");
        Same(1000000 - first.Salary, DataFinances.Get(BudgetType.OPERATIONAL), "one payment for the IGL role");
        var receipt = "Agreed: $" + first.Salary.ToString("N0", Translations.Culture) + " paid.";
        yield return Wait.Until(() => Active<TMPro.TMP_Text>().Any(t => t.text == receipt), "receipt in the IGL email", 5f);
        PlusPlaceTests.Days(40);
        Check(!first.WantsTransfer, "a role became a wish");
        yield break;
    }

    internal static void Lean(DataPlayer player, int index, int value)
    {
        var row = (int[])Ask("PersonCharacter", "Row", player.Id)!;
        row[index] = value * 100;
        row[8] = value == 0 ? row[8] | (1 << index) : row[8] & ~(1 << index);
    }

    internal static string Key(DataPlayer player)
    {
        var m = Read()["Clubs"]![GlobalValues.TeamId]!["Members"]![player.Id]!["Open"]!;
        return m["Id"]!.GetValue<string>() + "-" + m["Row"]!.GetValue<int>();
    }

    internal static void Answer(DataPlayer player, string key, string choice, int price = 0, string mate = "") =>
        Ask("PersonCharacter", "Choose", player, key, Choice("PersonCharacter+Choice", choice), mate, price);

    // Load real players at the end of the notice. Check their mail, mood, contract and transfer requests.
    internal static IEnumerable<Wait> Due(string[] players, int[] causes, int word, int days = 0, bool streak = false)
    {
        Enable();
        foreach (var id in players)
        {
            var p = DataPlayers.Get(id);
            p.WantsTransfer = false;
            Lean(p, 2, word);
            Lean(p, 1, 0);
        }
        SaveNow();
        var record = Read();
        var today = record["Saved"]!.GetValue<int>();
        var members = new JsonObject();
        for (var i = 0; i < players.Length; i++)
            members[players[i]] = new JsonObject { ["Open"] = new JsonObject
            {
                ["Id"] = Guid.NewGuid().ToString("N"), ["State"] = 1, ["Cause"] = causes[i], ["Began"] = today,
                ["Until"] = today + days, ["NextMaps"] = 12, ["Place"] = "Starter", ["Wage"] = 9000,
                ["Reason"] = streak ? (int)TransferRequestReason.BadStreak : 0
            } };
        record["Clubs"]![GlobalValues.TeamId] = new JsonObject { ["Members"] = members, ["LastNotice"] = today };
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
    }

    private static IEnumerable<Wait> Missed(int word)
    {
        PlusOfferTests.On(PlusPlaceTests.Places);
        var ids = PlusTests.Players(5).Select(p => p.Id).ToArray();
        Check(ids.Length == 5, "need five players");
        foreach (var wait in Due(ids, new[] { 0, 1, 2, 3, 4 }, word)) yield return wait;
        var before = PlusPlaceTests.Mails(PersonMailTests.Passed);
        PlusPlaceTests.Days(1);
        Same(before + 5, PlusPlaceTests.Mails(PersonMailTests.Passed), "missed dates");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        var squad = ids.Select(id => DataPlayers.Get(id)).ToArray();
        Check(squad.All(p => p.WantsTransfer), "missing transfer request");
        DataFinances.Club.OperationalBudget = 10000000;
        var expected = 10000000;
        foreach (var player in squad)
        {
            var key = Key(player);
            if (word > 0) expected -= player.Salary;
            Answer(player, key, word > 0 ? "Rotate" : "Price", player.TransferCost);
            Answer(player, key, "Rotate");
        }
        Same(expected, DataFinances.Get(BudgetType.OPERATIONAL), "wages after the dates");
        Check(squad.Take(3).All(p => !p.WantsTransfer), "a settled wish remained");
        if (word <= 0) Check(squad.Skip(3).All(p => p.WantsTransfer), "a rival wage was settled with a price");
    }

    private static IEnumerable<Wait> Price()
    {
        var id = PlusTests.Players(20).First(p => !DataOffers.HasActiveNegotiations(p) && !p.WillRetire).Id;
        foreach (var wait in Due(new[] { id }, new[] { 1 }, -1)) yield return wait;
        PlusPlaceTests.Days(1);
        var p = DataPlayers.Get(id);
        SaveNow();
        var fee = p.TransferCost;
        Answer(p, Key(p), "Price", fee);
        Check(!p.WantsTransfer, "price did not clear the request");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        p = DataPlayers.Get(id);
        var buyer = PlusClauseTests.Buyer();
        buyer.TransferBudget = fee * 2;
        PlusClauseTests.Bid(p, buyer, fee);
        PlusClauseTests.Bid(p, PlusClauseTests.Buyer(buyer.Id), fee + 1000);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        var move = DataOffers.ContractTransfers.Snapshot().Single(o => o.UserId == id && o._isActiveNegolations);
        Same(fee, move.TransferPrice, "the first bid was replaced");
    }

    private static IEnumerable<Wait> Two()
    {
        var ids = PlusTests.Players(2).Select(p => p.Id).ToArray();
        foreach (var wait in Due(ids, new[] { 1, 1 }, -1)) yield return wait;
        PlusPlaceTests.Days(58);
        var before = PlusPlaceTests.Mails(PersonMailTests.Passed);
        ContractEngine.Instance.FirePlayer(DataPlayers.Get(ids[0]));
        PlusPlaceTests.Days(1);
        Same(before + 1, PlusPlaceTests.Mails(PersonMailTests.Passed), "second final decision after the first left");
    }

    private static IEnumerable<Wait> Moves()
    {
        var ids = PlusTests.Players(5).Select(p => p.Id).ToArray();
        foreach (var wait in Due(ids, new[] { 1, 1, 1, 1, 1 }, 0, 7)) yield return wait;
        var rival = Experiments.Rivals().First(t => t.GetAllPlayers().Count <= 7);
        var squad = ids.Select(id => DataPlayers.Get(id)).ToArray();
        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(squad[0], GlobalValues.TeamId));
        ComingUpTests.Lend(squad[1], GlobalValues.DataTeam, rival);
        var academy = Experiments.Academy();
        squad[2].BirthDate = GlobalValues.CurrentDate.AddYears(-20);
        ComingUpTests.Hire(squad[2]);
        Same(academy.Id, squad[2].TeamId, "move to academy");
        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(squad[3], rival.Id));
        squad[4].WillRetire = true; // As the game does it. On loading it takes back a retirement of someone still in a team.
        ContractEngine.Instance.EndContract(squad[4], false, DepartureReason.ContractExpired);
        yield return Wait.Pause(.3f);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        PlusPlaceTests.Days(8);
        Same("True,False,True,False,False", string.Join(",", ids.Select(id => DataPlayers.Get(id)?.WantsTransfer == true)), "wishes after moves");
        var loan = DataPlayers.Get(ids[1]);
        GlobalValues.CurrentDate = loan.Contract.EndDate;
        ContractEngine.Instance.EndContract(loan, false, DepartureReason.ContractExpired);
        DayAdvance.HasBegun();
        PlusPlaceTests.Days(8);
        Check(loan.WantsTransfer, "the loan wiped the notice");
    }

    private static IEnumerable<Wait> Fall()
    {
        Enable();
        var team = GlobalValues.DataTeam;
        var best = team.GetAllPlayers().Snapshot().OrderByDescending(p => p.Rating).First();
        Lean(best, 1, -1);
        team.ERS = DataTeam.MinERS;
        SaveNow();
        var record = Read();
        var now = new DateTime(GlobalValues.CurrentDate.Ticks);
        var month = now.Year * 12 + now.Month;
        var ranks = new JsonObject();
        for (var i = 1; i <= 14; i++) ranks[(month - i).ToString()] = i <= 2 ? 60 : 20;
        record["Clubs"]![team.Id] = new JsonObject { ["Ranks"] = ranks };
        var id = best.Id;
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        DayAdvance.HasBegun();
        Check(DataEmails.Emails.Snapshot().Any(e => e.Subject.Contains(DataPlayers.Get(id).Nick + PersonMailTests.Notice)), "no notice for the fall");
        PlusPlaceTests.Days(29);
        Check(DataPlayers.Get(id).WantsTransfer, "no wish after the fall");
    }

    private static IEnumerable<Wait> Streak()
    {
        foreach (var losses in new[] { 5, 6 })
        {
            var id = PlusTests.Players(1).Single().Id;
            foreach (var wait in Due(new[] { id }, new[] { 4 }, 0, 1, true)) yield return wait;
            var results = GlobalValues.DataTeam.RecentSeriesResults;
            results.Clear();
            for (var i = 0; i < 10; i++) results.Add(i >= losses);
            PlusPlaceTests.Days(2);
            Same(losses == 6, DataPlayers.Get(id).WantsTransfer, "transfer request after " + losses + " losses");
        }
    }

    private static IEnumerable<Wait> Clause()
    {
        PlusOfferTests.On(PlusPlaceTests.Places, PlusClauseTests.Clauses);
        var player = PlusTests.Players(1).Single();
        var id = player.Id;
        PlusClauseTests.Clause(player, 60000, 59); // Usable after the last day below. Otherwise a club could meet the low price on any Monday.
        foreach (var wait in Due(new[] { id }, new[] { 0 }, 0)) yield return wait;
        player = DataPlayers.Get(id);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        PlusPlaceTests.Days(1);
        Check(!player.WantsTransfer, "a clause and a wish");
        SaveNow();
        Answer(player, Key(player), "Start");
        PlusPlaceTests.Play(6, player);
        PlusPlaceTests.Play(4, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        PlusPlaceTests.Days(57);
        player = DataPlayers.Get(id);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        PlusClauseTests.Bid(player, PlusClauseTests.Buyer(), 45000);
        Check(Offers.Pending.Any(o => o.Offer.UserId == id), "a bid at the reduced price still bound the club");
    }

    internal static JsonNode Read() => JsonNode.Parse(File.ReadAllBytes(FileHere))!;

    private static IEnumerable<Wait> WrongDay()
    {
        Enable();
        SaveNow();
        var record = Read();
        record["Saved"] = record["Saved"]!.GetValue<int>() + 1;
        var later = record.ToJsonString();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, later))) yield return wait;
        Check(((string)Ask("PersonCharacter", "get_Status")!).Contains("dates"), "no date warning");
        Set(Mod, "QPPersonality", false);
        Enable();
        DayAdvance.HasBegun();
        SaveNow();
        Same(later, File.ReadAllText(FileHere), "replaced the later file");
    }

    private static IEnumerable<Wait> Pause()
    {
        Enable();
        SaveNow();
        var slot = SlotController.CurrentSlot;
        var record = Read();
        var day = record["Saved"]!.GetValue<int>();
        var player = PlusTests.Players(1).Single().Id;
        JsonObject Entry() => new() { ["Open"] = new JsonObject { ["Id"] = "one", ["Began"] = day,
            ["Until"] = day + 28, ["State"] = 1, ["Cause"] = 1 } };
        var team = GlobalValues.TeamId;
        record["Clubs"]![team] = new JsonObject { ["Members"] = new JsonObject { [player] = Entry(), ["gone"] = Entry() } };
        foreach (var wait in Load(slot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        Set(Mod, "QPPersonality", false);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(9);
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        Enable();
        SaveNow();
        var members = Read()["Clubs"]![team]!["Members"]!;
        Check(members["gone"] == null, "orphan remained");
        Same(day + 37, members[player]!["Open"]!["Until"]!.GetValue<int>(), "notice ran while off");
    }
}
