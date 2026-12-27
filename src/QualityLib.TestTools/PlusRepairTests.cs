using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Which contract the terms of Quality Plus follow when a deal is late, someone looks away, or the file is behind the game.</summary>
internal static class PlusRepairTests
{
    private const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;

    internal static void Register()
    {
        Test("a tournament holds a renewal back", HeldBack);
        Test("to the academy and back, with and without a renewal", Academy);
        Test("a change and switching off on the same day", SwitchedOff);
        Test("renewal, loan and return while off", () => Missed(off: true));
        Test("renewal, loan and return with the file one save behind", () => Missed(off: false));
        Test("back at the same club, and two deals on one day", SameClub);
        Test("a real day with a renewal", RealDay);
        Test("one message for a retirement, none for a release", Told);
        Test("a damaged entry and a damaged file", Damaged);
        Test("one payment for each player, and one that fails", Paid);
        Test("a missing game function and an error", Stopped);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static DateTime Day(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;

    private static ContractOffer Agreed(DataPlayer player, int days)
    {
        var deal = Offer(player, player.TeamId, days);
        DataOffers.ContractTransfers.Add(deal);
        Check(Ask(Store, "Agree", deal) != null, "couldn't agree terms for a renewal");
        return deal;
    }

    private static void NotPlaying() =>
        SkipIf(MarketBook.MayDealWhilePlaying(GlobalValues.TeamId) != MarketVerdict.Allowed, "a tournament holds up the club's deals");

    /// <summary>The game's own step for deals that are due.</summary>
    private static void CompleteDeals(Il2CppSystem.DateTime today)
    {
        GlobalValues.CurrentDate = today;
        ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
    }

    private static void Renewed(DataPlayer player, ContractOffer deal)
    {
        Check(!deal.IsActiveNegolations, "the game didn't complete the renewal");
        Same(Day(deal.TransferDate), Day(player.Contract.StartDate), "the start of the renewed contract");
    }

    /// <summary>Someone's saved entries as "state reason", the oldest first.</summary>
    private static string Saved(string id) => string.Join(", ", Entries().Where(e => Id(e) == id)
        .Select(e => $"{e.GetProperty("State").GetString()} {e.GetProperty("Reason").GetString()}".Trim()));

    private static DataTeam Borrower() => Experiments.Rivals().First(t => t.GetAllPlayers().Count <= 7);

    private static IEnumerable<Wait> HeldBack()
    {
        NotPlaying();
        Enable();
        var club = GlobalValues.TeamId;
        var player = Players(1).Single();
        Add(player);
        var old = Terms(player);
        var deal = Agreed(player, 2);
        var due = deal.TransferDate;
        var agreed = Ask(Store, "Agree", deal); // The same deal keeps its terms.
        var tournament = DataTournaments.Instance._activeTournaments.Snapshot()
            .FirstOrDefault(t => t.State != TournamentState.Finished && !t.Participants.ContainsKey(club));
        SkipIf(tournament == null, "no tournament is near");
        tournament!.Participants.Add(club, new TeamTournamentState { TeamId = club, IsActive = true });
        try
        {
            CompleteDeals(due);
            Check(deal.IsActiveNegolations, "the tournament didn't hold the renewal back");
            DayAdvance.HasBegun();
            Check(old != null && Terms(player) == old, "the present terms stopped before the renewal");
        }
        finally { tournament.Participants.Remove(club); }

        CompleteDeals(due.AddDays(3));
        Renewed(player, deal);
        Same(Day(due).AddDays(3), Day(player.Contract.StartDate), "the late start");
        Check(agreed != null && agreed != old && Terms(player) == agreed, "the late renewal lost its terms");
        DayAdvance.HasBegun();
        SaveNow();
        Same("Ended Renewed, Running", Saved(player.Id), "the entries after a late renewal");
        yield break;
    }

    private static IEnumerable<Wait> Academy()
    {
        NotPlaying();
        Enable();
        var players = AcademyPromiseTests.Prepare(2);
        var (plain, renewing) = (players[0], players[1]);
        foreach (var player in players) Add(player);
        var (kept, old) = (Terms(plain), Terms(renewing));
        var deal = Agreed(renewing, 3);
        var agreed = Ask(Store, "Agree", deal);
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        foreach (var player in players)
        {
            AcademyPromiseTests.Card(player).MovePlayerToAcademy();
            AcademyPromiseTests.Settle(player);
            yield return Wait.Pause(0.1f);
        }
        DayAdvance.HasBegun();
        Check(kept != null && Terms(plain) == kept && old != null && Terms(renewing) == old, "a move to the academy ended the terms");

        Same(SquadCardAddResult.PromotedToFirstTeam, PlayerSquadCard.TryAdd(GlobalValues.TeamId, plain), "the call to the main team");
        Same(GlobalValues.TeamId, plain.TeamId, "the player's team after the call");
        DayAdvance.HasBegun();
        Check(Terms(plain) == kept, "a move back to the main team ended the terms");

        CompleteDeals(deal.TransferDate);
        Renewed(renewing, deal);
        Same(GlobalValues.DataTeam.GetAcademyTeam().Id, renewing.TeamId, "the renewed player's team");
        Check(agreed != null && Terms(renewing) == agreed, "the renewal at the academy lost its terms");
        DayAdvance.HasBegun();
        SaveNow();
        Same("Running", Saved(plain.Id), "the entries after both moves");
        Same("Ended Renewed, Running", Saved(renewing.Id), "the entries after the renewal at the academy");
    }

    private static IEnumerable<Wait> SwitchedOff()
    {
        Enable();
        var slot = SlotController.CurrentSlot;
        var players = Players(3);
        var ids = players.Select(p => p.Id).ToArray();
        foreach (var player in players) Add(player);
        SaveNow();
        Agreed(players[0], 5);
        ComingUpTests.Lend(players[1], GlobalValues.DataTeam, Borrower());
        Set(Mod, "QPContracts", false);
        ContractEngine.CreateNewContractPlayer(Offer(players[2], players[2].TeamId, 1));
        DayAdvance.HasBegun();
        SaveNow();
        Same("Running, Waiting", Saved(ids[0]), "the deal agreed just before switching off");
        Same("Parked", Saved(ids[1]), "the loan just before switching off");
        Same("Running", Saved(ids[2]), "the renewal after switching off");
        var file = File.ReadAllBytes(PathHere);
        SaveNow();
        Check(File.ReadAllBytes(PathHere).SequenceEqual(file), "the file still changed while off");
        foreach (var wait in Load(slot)) yield return wait;
        SaveNow();
        Check(File.ReadAllBytes(PathHere).SequenceEqual(file), "the file changed after a restart with QP Contracts off");
        Check(ids.All(id => Terms(DataPlayers.Get(id)) == null), "terms in use while QP Contracts was off");

        Set(Mod, "QPContracts", true);
        yield return Wait.Until(() => Visible("Terms of 1 player ended") == 1, "the message about the renewal nobody saw", 4f);
        Check(Terms(DataPlayers.Get(ids[0])) != null && Terms(DataPlayers.Get(ids[2])) == null, "the wrong terms came back");
        SaveNow();
        Same("Running, Waiting", Saved(ids[0]), "the agreed deal after switching on again");
        Same("Parked", Saved(ids[1]), "the loan after switching on again");
    }

    /// <summary>The game goes on without Quality Plus: switched off, or in the save before a crash. Only the renewal can be told for certain.</summary>
    private static IEnumerable<Wait> Missed(bool off)
    {
        NotPlaying();
        Enable();
        var slot = SlotController.CurrentSlot;
        var players = Players(3);
        var (renewing, leaving, away) = (players[0], players[1], players[2]);
        var ids = players.Select(p => p.Id).ToArray();
        foreach (var player in players) Add(player);
        ComingUpTests.Lend(away, GlobalValues.DataTeam, Borrower());
        var deal = Agreed(renewing, 2);
        SaveNow();
        var early = File.ReadAllBytes(PathHere);

        if (off) Set(Mod, "QPContracts", false);
        CompleteDeals(deal.TransferDate.AddDays(2)); // Two days late, as after a tournament.
        Renewed(renewing, deal);
        ComingUpTests.Lend(leaving, GlobalValues.DataTeam, Borrower());
        ContractEngine.Instance.FirePlayer(away);
        Same(GlobalValues.TeamId, away.TeamId, "the club after the loan");
        SaveNow();
        foreach (var wait in Load(slot, () =>
        {
            if (off) Set(Mod, "QPContracts", true);
            else File.WriteAllBytes(PathHere, early);
        })) yield return wait;

        yield return Wait.Until(() => Visible("Terms of 2 players ended") == 1, "one message about both loans", 4f);
        Check(Terms(DataPlayers.Get(ids[0])) != null, "the renewal lost its terms");
        Check(ids.Skip(1).All(id => Terms(DataPlayers.Get(id)) == null), "terms were guessed for a loan nobody saw");
        SaveNow();
        Same("Ended Renewed, Running", Saved(ids[0]), "the entries of the renewed player");
        Same("Ended No match", Saved(ids[1]), "the entry of the loan that began");
        Same("Ended No match", Saved(ids[2]), "the entry of the loan that ended");
    }

    private static IEnumerable<Wait> SameClub()
    {
        Enable();
        var players = Players(2);
        var (back, busy) = (players[0], players[1]);
        foreach (var player in players) Add(player);
        var club = back.TeamId;
        ContractEngine.Instance.FirePlayer(back);
        Check(string.IsNullOrEmpty(back.TeamId), "the game didn't release the player");
        ContractEngine.CreateNewContractPlayer(Offer(back, club));
        Same(club, back.TeamId, "the club after coming back");
        Check(Terms(back) == null, "the old terms came back with the player");
        yield return Wait.Pause(0.2f);

        var deal = Agreed(busy, 1);
        var agreed = Ask(Store, "Agree", deal);
        GlobalValues.CurrentDate = deal.TransferDate;
        ContractEngine.CreateNewContractPlayer(deal);
        deal.IsActiveNegolations = false; // As the game does after signing.
        Check(agreed != null && Terms(busy) == agreed, "the renewal didn't start");
        ComingUpTests.Lend(busy, GlobalValues.DataTeam, Borrower());
        Check(ContractEngine.IsOnLoan(busy) && Terms(busy) == null, "the borrower got the terms");
        DayAdvance.HasBegun();
        SaveNow();
        Same("Ended Renewed, Parked", Saved(busy.Id), "a renewal and a loan on one day");
        Check(Entries().Where(e => Id(e) == back.Id).All(e => e.GetProperty("State").GetString() == "Ended"), "the released player still has terms");
        ContractEngine.Instance.FirePlayer(busy);
        Same(club, busy.TeamId, "the club after the loan");
        Check(Terms(busy) == agreed, "the terms didn't come back from the loan");
    }

    private static IEnumerable<Wait> RealDay()
    {
        NotPlaying();
        Enable();
        var players = Players(5);
        foreach (var player in players) Add(player);
        var others = players.Skip(1).Select(p => (Player: p, Terms: Terms(p))).ToList();
        var deal = Agreed(players[0], 1);
        var agreed = Ask(Store, "Agree", deal);
        for (var day = 0; day < 2; day++)
            foreach (var wait in ComingUpTests.NextDay()) yield return wait;
        SkipIf(deal.IsActiveNegolations, "the game held the renewal back");
        Renewed(players[0], deal);
        Check(agreed != null && Terms(players[0]) == agreed, "the renewal on a real day lost its terms");
        foreach (var (player, terms) in others)
            Check(player.TeamId != GlobalValues.TeamId || Terms(player) == terms, "a day ended someone else's terms");
        SaveNow();
        Same("Ended Renewed, Running", Saved(players[0].Id), "the entries after real days");
    }

    private static IEnumerable<Wait> Told()
    {
        const string message = "Extra terms ended";
        Enable();
        var players = Players(2);
        foreach (var player in players) Add(player);
        ContractEngine.Instance.FirePlayer(players[0]);
        yield return Wait.Pause(0.5f);
        Check(Terms(players[0]) == null && Visible(message) == 0, "a release by the player was announced");
        RetirementRoll.ForceRetire(players[1]);
        yield return Wait.Until(() => Visible(message) == 1, "the message about the retirement", 4f);
        Same(1, Visible(LinkFormatter.DisplayName(players[1])), "messages with the player's name");
        DayAdvance.HasBegun();
        yield return Wait.Pause(0.5f);
        Same(1, Visible(message), "messages after the next check");
    }

    private static IEnumerable<Wait> Damaged()
    {
        Enable();
        var slot = SlotController.CurrentSlot;
        foreach (var player in Players(2)) Add(player);
        SaveNow();
        var text = File.ReadAllText(PathHere);
        var damaged = text[..text.LastIndexOf("Running", StringComparison.Ordinal)] + "Dancing" + text[(text.LastIndexOf("Running", StringComparison.Ordinal) + 7)..];
        foreach (var wait in Load(slot, () => File.WriteAllText(PathHere, damaged))) yield return wait;
        yield return Wait.Until(() => Visible("extra terms in this career are damaged") == 1, "the message about the entry", 4f);
        Same(1, Errors.Take().Count, "errors from a damaged entry");
        Check(Ask(Store, "Start", Players(1).Single()) == null, "terms were added to a damaged book");
        SaveNow();
        Same(damaged, File.ReadAllText(PathHere), "the file with a damaged entry");
        Check(!File.Exists(PathHere + ".unreadable"), "a damaged entry was treated as an unreadable file");

        foreach (var wait in Load(slot, () => File.WriteAllText(PathHere, "{"))) yield return wait;
        yield return Wait.Until(() => Visible("could not be read, so it starts empty") == 1, "the message about the file", 4f);
        Same(1, Errors.Take().Count, "errors from a damaged file");
    }

    private static IEnumerable<Wait> Paid()
    {
        Enable();
        var players = Players(2);
        foreach (var player in players) Add(player);
        var before = DataFinances.Get(BudgetType.OPERATIONAL);
        Check(!Pay(players[0], _ => { }), "a payment that was never booked counted as paid");
        foreach (var player in players) Check(Pay(player, Book), "the same title didn't pay each player");
        foreach (var player in players) Check(!Pay(player, Book), "a player was paid twice");
        Same(before - 200, DataFinances.Get(BudgetType.OPERATIONAL), "the budget after two bonuses");
        yield break;

        static bool Pay(DataPlayer player, Action<string> book) => (bool)Ask(Store, "TryPay", Terms(player), "title", book)!;
        static void Book(string tag) => FinancesEventEngine.Instance.FinanceOperation(-100, FinanceType.CONTRACT, "Test " + tag, DataFinances.Club);
    }

    private static IEnumerable<Wait> Stopped()
    {
        // It stays off until a restart, so put that back for the tests that follow.
        var mod = ((BasePlugin)IL2CPPChainloader.Instance.Plugins[Mod].Instance).GetType().Assembly.GetType("Quality.QualityPlus") ?? throw new TestFailed("Quality.QualityPlus is gone");
        var unavailable = mod.GetField("_unavailable", Hidden) ?? throw new TestFailed("QualityPlus._unavailable is gone");
        var failed = mod.GetField("_failed", Hidden) ?? throw new TestFailed("QualityPlus._failed is gone");
        var attached = (HashSet<Type>)(typeof(QualityLib.Plugin).GetField("Complete", Hidden)?.GetValue(null) ?? throw new TestFailed("Plugin.Complete is gone"));
        var players = Players(2);
        try
        {
            attached.Remove(typeof(SignedPatch));
            Enable();
            yield return Wait.Until(() => Visible("A game function it needs is unavailable") == 1, "the message about the missing function", 4f);
            Check(Ask(Store, "Start", players[0]) == null, "terms were added without the game function");
            SaveNow();
            Check(!File.Exists(PathHere), "a file was written without the game function");

            attached.Add(typeof(SignedPatch));
            Set(Mod, "QualityPlus", false);
            unavailable.SetValue(null, false);
            Set(Mod, "QualityPlus", true);
            Add(players[0]);
            SaveNow();
            var file = File.ReadAllBytes(PathHere);
            Add(players[1]);
            Ask("QualityPlus", "Stop", new InvalidOperationException("made up by the test"));
            Same(1, Errors.Take().Count, "errors logged");
            yield return Wait.Until(() => Visible("because of an error") == 1, "the message about the error", 4f);
            Check(Terms(players[0]) == null, "terms in use after an error");
            SaveNow();
            Check(File.ReadAllBytes(PathHere).SequenceEqual(file), "a save after an error changed the file");
        }
        finally
        {
            attached.Add(typeof(SignedPatch));
            unavailable.SetValue(null, false);
            failed.SetValue(null, false);
        }
    }
}
