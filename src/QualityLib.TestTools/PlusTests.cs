using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BepInEx.Unity.IL2CPP;
using TMPro;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class PlusTests
{
    internal const string Mod = "eskimodev.quality", Plus = Mod + ".plus", Store = "PlusContracts";
    internal static string PathHere=> Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "Mods", Plus + ".json");

    internal static void Register()
    {
        TestCommands.Register("plus", "plus sample|state: save sample contracts or compare saved entries with the open career.", Command);
        Test("switches, Cancel and Reset page", Switches);
        Test("future transfer, renewal and cancelled deal", Deals);
        Test("loan out, save, return and transfer", Loan);
        Test("release, expiry and retirement", Departures);
        Test("off keeps the file, then compare on opening", Off);
        Test("another contract and a changed offer id", WrongKey);
        Test("newer format and unreadable file", Formats);
        Test("payments, a late file and a restored backup", Payments);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    internal static DataPlayer[] Players(int count) => GlobalValues.DataTeam.GetAllPlayers().Snapshot()
        .Where(p => !p.Retired && p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME })
        .Take(count).ToArray();

    internal static void Enable()
    {
        Set(Mod, "QualityPlus", true);
        Set(Mod, "QPContracts", true);
    }

    internal static object? Terms(DataUser person) => Ask(Store, "For", person);
    internal static void Add(DataPlayer person) => Check(Ask(Store, "Start", person) != null, "couldn't add terms to a current contract");

    // A real booking in the test career, to see which contract can act. PlusOfferTests has the bonuses.
    private static void Pay(DataPlayer player) => Ask(Store, "TryPay", Terms(player), "test-once", (Action<string>)(tag =>
        FinancesEventEngine.Instance.FinanceOperation(-100, FinanceType.CONTRACT, "Test " + tag, DataFinances.Club)));

    private static void NoPayment(DataPlayer player, string why)
    {
        var before = DataFinances.Get(BudgetType.OPERATIONAL);
        Pay(player);
        Same(before, DataFinances.Get(BudgetType.OPERATIONAL), why);
    }

    internal static JsonElement[] Entries()
    {
        using var file = JsonDocument.Parse(File.ReadAllBytes(PathHere));
        return file.RootElement.GetProperty("Entries").EnumerateArray().Select(e => e.Clone()).ToArray();
    }

    internal static string Id(JsonElement entry) => entry.GetProperty("Key").GetProperty("Person").GetString()!;

    private static void Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        switch (words.SingleOrDefault())
        {
            case "sample":
                Check(ConfigOf(Mod)["Quality Plus", "QualityPlus"].BoxedValue is true && ConfigOf(Mod)["Quality Plus", "QPContracts"].BoxedValue is true,
                    "switch on Quality Plus and QP Contracts first");
                foreach (var player in Players(3)) Add(player);
                SaveNow();
                break;
            case "state": break;
            default: TestCommands.Fail("use plus sample or plus state"); return;
        }
        var data = IL2CPPChainloader.Instance.Plugins.ContainsKey(Mod) ? Ask(Store, "get_Data") : null;
        var active = data != null && Read<bool>(data, "SaveChanges");
        if (!active && !File.Exists(PathHere)) { TestCommands.Print("No saved Plus file."); return; }
        var entries = active ? JsonSerializer.SerializeToElement(Read<object>(data!, "Value")).GetProperty("Entries").EnumerateArray().ToArray() : Entries();
        TestCommands.Print($"{entries.Length} entries ({(active ? "active career" : "saved file")})");
        foreach (var entry in entries)
        {
            var person = DataUsers.Get(Id(entry));
            var actual = person?.Contract is { IsContract: true } c
                ? $"{person.TeamId} {new DateTime(c.StartDate.Ticks):yyyy-MM-dd} to {new DateTime(c.EndDate.Ticks):yyyy-MM-dd} offer {c.CurrentOffer?.Id} {c.TypeContract} parent {c.LoanParentTeamId}"
                : "no contract";
            TestCommands.Print($"{entry.GetProperty("State")} {entry.GetProperty("Reason")} {entry.GetProperty("Key")} loan {entry.GetProperty("Loan")} | game {actual}, retired {person?.TryCast<DataPlayer>()?.Retired}");
        }
    }

    internal static int Visible(string text) => Overlay.Root.GetComponentsInChildren<TMP_Text>().Count(t => t.text.Contains(text));

    private static IEnumerable<Wait> Switches()
    {
        var player = Players(1).Single();
        var menu = ModMenu.Pages.Single(p => p.ModId == Plus);
        Same("Settings,QP Contracts,QP Personality", string.Join(",", menu.SubPages.Select(p => p.Title)), "the Plus pages");
        foreach (var page in menu.SubPages.Take(2))
        {
            ModMenu.Open(page);
            Check(page.Rows.OfType<ToggleRow>().All(r => !r.Get()), "a switch started on");
            var row = page.Rows.OfType<ToggleRow>().First();
            row.Set(true);
            if (page == menu.SubPages[0]) // No part is on yet, so there is nothing to ask.
            {
                Check(row.Get() && Visible("From today") == 0, "Quality Plus asked although no part starts");
                Check(Ask(Store, "Start", player) == null, "the contract switch was off");
                continue;
            }
            Check(!row.Get() && Visible("From today") == 1, "a switch didn't wait for the question");
            ModesTests.Click("Close");
            Check(!row.Get(), "Cancel turned the switch on");
            row.Set(true);
            ModesTests.Click("Switch on");
            Check(row.Get(), "Switch on was ignored");
        }
        Add(player);
        var terms = Terms(player);
        ModesTests.Click("Reset");
        Check(Visible("1 contract with terms") == 1 && Terms(player) == terms, "Reset page didn't wait or count the contract");
        ModesTests.Click("Close");
        Check(terms != null && Terms(player) == terms, "Cancel lost the terms");
        menu.SubPages[1].Rows.OfType<ToggleRow>().First().Set(false);
        Check(Terms(player) == terms, "the terms stopped before confirmation");
        ModesTests.Click("Switch off");
        Check(Terms(player) == null && player.Contract.IsContract, "the contract didn't continue alone");
        NoPayment(player, "a payment while QP Contracts was off");
        ModMenu.Close();
        yield break;
    }

    internal static ContractOffer Offer(DataPlayer player, string club, int days = 0) =>
        new(GlobalValues.CurrentDate.AddDays(days), 24, player, club, 9000, 0, TypeContract.FULLTIME, 0) { TeamOutput = player.TeamId };

    private static IEnumerable<Wait> Deals()
    {
        Enable();
        var player = Experiments.Players().First(p => !p.Retired && !ContractEngine.IsOnLoan(p));
        var id = player.Id;
        var deal = Offer(player, GlobalValues.TeamId, 2);
        DataOffers.ContractTransfers.Add(deal);
        var incoming = Ask(Store, "Agree", deal);
        DayAdvance.HasBegun();
        Check(incoming != null && Terms(player) == null && player.TeamId != GlobalValues.TeamId, "terms started before the move");
        NoPayment(player, "a payment before the move");
        GlobalValues.CurrentDate = deal.TransferDate;
        ContractEngine.CreateNewContractPlayer(deal);
        DataOffers.ContractTransfers.Remove(deal);
        Same(GlobalValues.TeamId, player.TeamId, "the new team");
        Check(Terms(player) == incoming, "the agreed terms didn't start on arrival");
        var original = player.Contract.CurrentOffer.Id;

        var renew = Offer(player, player.TeamId, 5);
        DataOffers.ContractTransfers.Add(renew);
        var replacement = Ask(Store, "Agree", renew);
        DayAdvance.HasBegun();
        Check(Terms(player) == incoming, "a renewal replaced the current terms early");
        GlobalValues.CurrentDate = renew.TransferDate;
        ContractEngine.CreateNewContractPlayer(renew);
        DataOffers.ContractTransfers.Remove(renew);
        Same(original, player.Contract.CurrentOffer.Id, "the game kept the signing id on renewal");
        Same(renew.TransferDate.Date.Ticks, player.Contract.StartDate.Date.Ticks, "the renewed contract's start");
        Check(replacement != null && replacement != incoming && Terms(player) == replacement, "the renewal used the wrong terms");
        var cancelled = Offer(player, player.TeamId, 4);
        DataOffers.ContractTransfers.Add(cancelled);
        Check(Ask(Store, "Agree", cancelled) != null, "no agreement to cancel");
        DataOffers.ContractTransfers.Remove(cancelled);
        DayAdvance.HasBegun();
        SaveNow();
        Same("Renewed,", string.Join(",", Entries().Select(e => e.GetProperty("Reason").GetString())), "the old and live contracts, without the cancelled deal");
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Check(Terms(DataPlayers.Get(id)) != null, "the renewed terms were lost on loading");
    }

    private static IEnumerable<Wait> Loan()
    {
        Enable();
        var club = GlobalValues.DataTeam;
        var player = Players(1).Single();
        var id = player.Id;
        var rival = Experiments.Rivals().First(t => t.GetAllPlayers().Count <= 8);
        var away = rival.Id;
        Add(player);
        ComingUpTests.Lend(player, club, rival);
        Check(ContractEngine.IsOnLoan(player) && player.TeamId == away && Terms(player) == null, "the borrower got the terms");
        NoPayment(player, "a payment during the loan");
        SaveNow(); // No frame between the move and the save.
        Same("Parked", Entries().Single().GetProperty("State").GetString(), "the parent contract");
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        GlobalValues.CurrentDate = player.Contract.EndDate;
        ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired);
        Same(GlobalValues.TeamId, player.TeamId, "the parent club on return");
        Check(!ContractEngine.IsOnLoan(player) && Terms(player) != null, "no terms on the restored contract");
        var budget = DataFinances.Get(BudgetType.OPERATIONAL);
        Pay(player);
        Same(budget - 100, DataFinances.Get(BudgetType.OPERATIONAL), "a payment after returning to the parent club");
        ContractEngine.CreateNewContractPlayer(Offer(player, away));
        Same(away, player.TeamId, "the buyer");
        Check(Terms(player) == null, "the buyer got the parent's terms");
        SaveNow();
        Same("Transferred", Entries().Single().GetProperty("Reason").GetString(), "the sale");
    }

    private static IEnumerable<Wait> Departures()
    {
        Enable();
        var players = Players(3);
        foreach (var player in players) Add(player);
        ContractEngine.Instance.FirePlayer(players[0]);
        players[1].Contract.EndDate = GlobalValues.CurrentDate;
        ContractEngine.Instance.EndContract(players[1], false, DepartureReason.ContractExpired);
        RetirementRoll.ForceRetire(players[2]);
        yield return Wait.Pause(0.2f);
        Check(players.Take(2).All(p => string.IsNullOrEmpty(p.TeamId) && !p.Contract.IsContract), "the game didn't release both players");
        Check(players[2].Retired && players.All(p => Terms(p) == null), "a former player still has terms");
        SaveNow();
        Same("ReleasedByClub,ContractExpired,Retired", string.Join(",", Entries().Select(e => e.GetProperty("Reason").GetString())), "the three departures");
    }

    private static IEnumerable<Wait> Off()
    {
        var slot = SlotController.CurrentSlot;
        Enable();
        var players = Players(2);
        foreach (var player in players) Add(player);
        var ids = players.Select(p => p.Id).ToArray();
        SaveNow();
        var original = File.ReadAllText(PathHere) + "   \n";
        Set(Mod, "QualityPlus", false);
        foreach (var wait in Load(slot, () => File.WriteAllText(PathHere, original))) yield return wait;
        foreach (var id in ids)
        {
            var player = DataPlayers.Get(id);
            Check(Terms(player) == null, "terms in use while off");
            NoPayment(player, "a payment while Quality Plus was off");
            ContractEngine.CreateNewContractPlayer(Offer(player, player.TeamId, 1));
        }
        DayAdvance.HasBegun();
        SaveNow();
        Check(File.ReadAllBytes(PathHere).SequenceEqual(System.Text.Encoding.UTF8.GetBytes(original)), "a save while off rewrote the file");
        foreach (var wait in Load(slot, () =>
        {
            var row = ModMenu.Pages.Single(p => p.ModId == Plus).SubPages[0].Rows.OfType<ToggleRow>().Single();
            row.Set(true);
            Check(row.Get() && !ModMenu.IsOpen, "the switch asked outside a career");
        })) yield return wait;
        yield return Wait.Until(() => Visible("Terms of 2 players ended") == 1, "one summary of the lost terms", 4f);
        Check(ids.All(id => Terms(DataPlayers.Get(id)) == null), "an old contract survived a renewal");
        SaveNow();
        Same(2, Entries().Count(e => e.GetProperty("State").GetString() == "Ended"), "the saved comparison");
    }

    private static IEnumerable<Wait> WrongKey()
    {
        Enable();
        var player = Players(1).Single();
        var id = player.Id;
        Add(player);
        var start = player.Contract.StartDate;
        player.Contract.StartDate = new(new DateTime(start.Ticks).Date.AddHours(1).Ticks);
        Check(Terms(player) != null, "a change of clock time broke the key");
        player.Contract.StartDate = start.AddDays(1);
        Check(Terms(player) == null, "a different start matched");
        NoPayment(player, "a payment on a different start day");
        player.Contract.StartDate = start;
        player.Contract.History.Add(Offer(player, player.TeamId));
        Check(Terms(player) == null, "a different offer matched");
        NoPayment(player, "a payment on another offer");
        DayAdvance.HasBegun();
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Check(Terms(DataPlayers.Get(id)) == null, "the old contract was used on opening");
    }

    private static IEnumerable<Wait> Formats()
    {
        var slot = SlotController.CurrentSlot;
        Enable();
        Add(Players(1).Single());
        SaveNow();
        const string newer = "{ \"Format\": 42, \"Entries\": \"unknown shape\" }";
        foreach (var wait in Load(slot, () => File.WriteAllText(PathHere, newer))) yield return wait;
        Set(Mod, "QPContracts", false);
        Set(Mod, "QPContracts", true);
        yield return Wait.Until(() => Visible("This career needs a newer Quality") == 1, "one newer file warning", 4f);
        Check(Ask(Store, "Start", Players(1).Single()) == null, "terms were added to a newer file");
        SaveNow();
        Same(newer, File.ReadAllText(PathHere), "a newer file");
        Check(!File.Exists(PathHere + ".unreadable"), "a newer file was treated as corrupt");
        foreach (var wait in Load(slot, () => File.WriteAllText(PathHere, "{"))) yield return wait;
        Same("{", File.ReadAllText(PathHere + ".unreadable"), "the damaged file");
        Same(1, Errors.Take().Count, "errors from reading a damaged file");
        SaveNow();
        Same(0, Entries().Length, "the replacement file");
    }

    private static IEnumerable<Wait> Payments()
    {
        const string backup = "quality-plus-test";
        var slot = SlotController.CurrentSlot;
        var player = Players(1).Single();
        var id = player.Id;
        var before = DataFinances.Get(BudgetType.OPERATIONAL);
        NoPayment(player, "a payment while off");
        Enable();
        Add(player);
        SaveNow();
        BackupStorage.Create(backup, BackupType.Manual, slot, GlobalValues.CurrentDate, "Quality test");
        var early = File.ReadAllBytes(PathHere);
        Pay(player);
        Pay(player);
        Same(before - 100, DataFinances.Get(BudgetType.OPERATIONAL), "only one payment");
        SaveNow();
        foreach (var wait in Load(slot, () => File.WriteAllBytes(PathHere, early))) yield return wait;
        Pay(DataPlayers.Get(id));
        Same(before - 100, DataFinances.Get(BudgetType.OPERATIONAL), "the game's own booking prevented a second payment");
        SaveNow();
        Same(1, Entries().Single().GetProperty("Payments").GetArrayLength(), "the recovered receipt");
        foreach (var wait in Load(slot, () => Check(BackupStorage.Restore(backup, slot), "the game couldn't restore its backup"))) yield return wait;
        Same(before, DataFinances.Get(BudgetType.OPERATIONAL), "the restored budget");
        Same(0, Entries().Single().GetProperty("Payments").GetArrayLength(), "the restored receipts");
        Pay(DataPlayers.Get(id));
        Same(before - 100, DataFinances.Get(BudgetType.OPERATIONAL), "the payment in the older career");
    }
}
