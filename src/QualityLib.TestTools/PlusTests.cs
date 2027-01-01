using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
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
        Test("the file of a career without payment plans", WithoutPlans);
        Test("payment plans saved, loaded and gone again", PlansSaved);
        Test("payment plans that make no sense", BrokenPlans);
        Test("two saves with different payment plans", PlansInBackup);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    internal static DataPlayer[] Players(int count) => GlobalValues.DataTeam.GetAllPlayers().Snapshot()
        .Where(p => !p.Retired && p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME })
        .Take(count).ToArray();

    internal static void Enable()
    {
        PlusAnswer.Yes();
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
        Same("Settings,QP Contracts,QP Personality,QP CSWC,QP Finances", string.Join(",", menu.SubPages.Select(p => p.Title)), "the Plus pages");
        foreach (var page in menu.SubPages.Take(2))
        {
            ModMenu.Open(page);
            var switches = page.Rows.OfType<ToggleRow>().Where(r => r.IsVisible);
            Check(switches.All(r => !r.Get()), "a switch started on");
            var row = switches.First();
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
        menu.SubPages[1].Rows.OfType<ToggleRow>().First(r => r.IsVisible).Set(false);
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
            var row = ModMenu.Pages.Single(p => p.ModId == Plus).SubPages[0].Rows.OfType<ToggleRow>().Single(r => r.IsVisible);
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

    // Payment plans in the file. PlanRuleTests has their arithmetic, and PlanTests pays them.

    private static readonly JsonSerializerOptions AsSaved = new() { WriteIndented = true, IncludeFields = true }; // As CareerData does.

    private static object Book() => Read<object>(Ask(Store, "get_Data")!, "Value");
    internal static IList Plans() => Read<IList>(Book(), "Plans");
    private static string Json(object plan) => JsonSerializer.Serialize(plan, plan.GetType());

    /// <summary>A plan that runs, with one late payment.</summary>
    internal static JsonObject MadeUpPlan(string offer = "offer-1", int players = 1) => JsonSerializer.SerializeToNode(new
    {
        Offer = offer, Seller = "club", IsCore = players > 1,
        Players = Enumerable.Range(1, players).Select(n => new { Id = $"player-{n}", Value = 1_000_000, Settled = false }),
        Total = 2_400_000, First = 600_000, Months = 24, Monthly = 75_000, Worth = 2_040_000, LastWorth = 1_900_000,
        State = "Running", Started = "2028-02-01T00:00:00", Next = "2029-02-25T00:00:00", Seen = "2029-02-07T00:00:00",
        Left = 900_000, Late = new[] { new { Sum = 75_000, Days = 13, Fee = 0 } }, Booked = 11, Sales = new Dictionary<string, int> { ["player-1"] = 500 },
    })!.AsObject();

    internal static object Real(JsonObject plan) => JsonSerializer.Deserialize(plan.ToJsonString(), Plans().GetType().GetGenericArguments()[0])!;

    /// <summary>The properties of the saved file, in their order.</summary>
    private static string Saved(out int format)
    {
        using var file = JsonDocument.Parse(File.ReadAllBytes(PathHere));
        format = file.RootElement.GetProperty("Format").GetInt32();
        return string.Join(",", file.RootElement.EnumerateObject().Select(p => p.Name));
    }

    private const string OldNames = "Format,Entries,Away,Uses,Cores,CoreRefusals,Offers,Matches,CountedTo";

    private static IEnumerable<Wait> WithoutPlans()
    {
        Enable();
        var player = Players(1).Single();
        var id = player.Id;
        Add(player);
        SaveNow();
        Check(File.ReadAllBytes(PathHere).SequenceEqual(FileOf0201()), "the file isn't the one 0.20.1 writes");
        Same((OldNames, 1), (Saved(out var format), format), "the names and the format in the file");

        // A file from before there were plans.
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Check(Terms(DataPlayers.Get(id)) != null, "the terms of an old file were lost");
        Same(0, Plans().Count, "plans in an old file");
        SaveNow();
        Check(File.ReadAllBytes(PathHere).SequenceEqual(FileOf0201()), "the file isn't the one 0.20.1 writes after loading it");

        // Written the way 0.20.1 did it: one object with these names.
        static byte[] FileOf0201()
        {
            var book = Book();
            return JsonSerializer.SerializeToUtf8Bytes(new
            {
                Format = 1, Entries = Part("Entries"), Away = Part("Away"), Uses = Part("Uses"), Cores = Part("Cores"), CoreRefusals = Part("CoreRefusals"), Offers = Part("Offers"),
                Matches = Part("Matches"), CountedTo = Part("CountedTo"),
            }, AsSaved);
            object Part(string name) => Read<object>(book, name);
        }
    }

    private static IEnumerable<Wait> PlansSaved()
    {
        var slot = SlotController.CurrentSlot;
        var day = new DateTime(2030, 2, 8);
        Enable();
        var player = Players(1).Single();
        var id = player.Id;
        Add(player);
        var plans = new[] { Real(MadeUpPlan()), Real(MadeUpPlan("offer-2", 3)) };
        foreach (var plan in plans) Plans().Add(plan);
        SetLateUntil(day);
        SaveNow();
        Same((OldNames + ",Plans,PlanLateUntil", 2), (Saved(out var format), format), "the names and the format with plans");
        foreach (var wait in Load(slot)) yield return wait;
        Check(Terms(DataPlayers.Get(id)) != null, "the terms beside the plans were lost");
        Same(string.Join("\n", plans.Select(Json)), string.Join("\n", Plans().Cast<object>().Select(Json)), "the plans after loading");
        Same(day, Read<DateTime?>(Book(), "PlanLateUntil"), "the day until which plans count for less");

        Plans().Clear();
        SaveNow();
        Same((OldNames + ",PlanLateUntil", 1), (Saved(out format), format), "the names and the format after the last plan");
        foreach (var wait in Load(slot)) yield return wait;
        Same(day, Read<DateTime?>(Book(), "PlanLateUntil"), "that day without a plan");
        SetLateUntil(null);
        SaveNow();
        Same((OldNames, 1), (Saved(out format), format), "the names and the format once nothing is left of the plans");

        static void SetLateUntil(DateTime? day) => Book().GetType().GetProperty("PlanLateUntil")!.SetValue(Book(), day);
    }

    private static IEnumerable<Wait> BrokenPlans()
    {
        var slot = SlotController.CurrentSlot;
        Enable();
        Add(Players(1).Single());
        SaveNow();
        var text = File.ReadAllText(PathHere);
        var type = Book().GetType();

        // Read straight from the text, as loading the career for each of them would take minutes.
        Fine("one player", MadeUpPlan());
        Fine("a core of 3", MadeUpPlan(players: 3));
        Fine("a core of 5", MadeUpPlan(players: 5));
        Fine("three plans", MadeUpPlan(), MadeUpPlan("offer-2"), MadeUpPlan("offer-3"));
        Fine("only late payments left", With(p => (p["Left"], p["Next"]) = (0, null)));
        Fine("a lower bid than the last one", With(p => p["LastWorth"] = 2_500_000));
        Fine("a bid that is out", With(p => (p["State"], p["Started"], p["Next"], p["Seen"]) = ("Open", null, null, null)));

        Broken("four plans", MadeUpPlan(), MadeUpPlan("offer-2"), MadeUpPlan("offer-3"), MadeUpPlan("offer-4"));
        Broken("the same offer twice", MadeUpPlan(), MadeUpPlan());
        Broken("no plan at all", (JsonNode?)null);
        Broken("two players", MadeUpPlan(players: 2));
        Broken("six players", MadeUpPlan(players: 6));
        foreach (var (name, change) in new (string, Action<JsonObject>)[]
        {
            ("no offer", p => p["Offer"] = ""),
            ("no seller", p => p["Seller"] = null),
            ("a core of one", p => p["IsCore"] = true),
            ("no players", p => p["Players"] = null),
            ("a player without an id", p => p["Players"]![0]!["Id"] = ""),
            ("a player without a value", p => p["Players"]![0]!["Value"] = 0),
            ("nothing up front", p => p["First"] = 0),
            ("everything up front", p => p["First"] = 2_400_000),
            ("18 months", p => (p["Months"], p["Monthly"]) = (18, 100_000)),
            ("a wrong monthly payment", p => p["Monthly"] = 74_999),
            ("a worth below zero", p => p["Worth"] = -1),
            ("a worth above the total", p => p["Worth"] = 2_400_001),
            ("a last worth below zero", p => p["LastWorth"] = -1),
            ("an unknown state", p => p["State"] = "Dancing"),
            ("a number for a state", p => p["State"] = 7),
            ("no first day", p => p["Started"] = null),
            ("no next payment", p => p["Next"] = null),
            ("no last day", p => p["Seen"] = null),
            ("less than nothing left", p => p["Left"] = -1),
            ("too much left", p => p["Left"] = 1_800_001),
            ("no list of late payments", p => p["Late"] = null),
            ("a late payment of nothing", p => p["Late"]![0]!["Sum"] = 0),
            ("days below zero", p => p["Late"]![0]!["Days"] = -1),
            ("a fee below zero", p => p["Late"]![0]!["Fee"] = -1),
            ("25 late payments", p => p["Late"] = JsonSerializer.SerializeToNode(Enumerable.Repeat(new { Sum = 1, Days = 1, Fee = 0 }, 25))),
            ("receipts below zero", p => p["Booked"] = -1),
            ("no list of sales", p => p["Sales"] = null),
            ("a sale for nothing", p => p["Sales"]!["player-1"] = 0),
            ("a sale outside the plan", p => p["Sales"]!["another"] = 500),
        }) Broken(name, With(change));
        var same = MadeUpPlan(players: 3);
        same["Players"]![2]!["Id"] = "player-1";
        Broken("a player twice", same);

        // The career itself rests, and its file stays.
        var damaged = Text(With(p => p["Monthly"] = 1));
        foreach (var wait in Load(slot, () => File.WriteAllText(PathHere, damaged))) yield return wait;
        yield return Wait.Until(() => Visible("extra terms in this career are damaged") == 1, "the message about the plan", 4f);
        Same(1, Errors.Take().Count, "errors from a damaged plan");
        Check(Ask(Store, "Start", Players(1).Single()) == null, "terms were added beside a damaged plan");
        SaveNow();
        Same(damaged, File.ReadAllText(PathHere), "the file with a damaged plan");

        static JsonObject With(Action<JsonObject> change)
        {
            var plan = MadeUpPlan();
            change(plan);
            return plan;
        }

        string Text(params JsonNode?[] plans)
        {
            var book = JsonNode.Parse(text)!.AsObject();
            (book["Format"], book["Plans"]) = (2, new JsonArray(plans));
            return book.ToJsonString();
        }

        int FormatOf(JsonNode?[] plans) => Read<int>(JsonSerializer.Deserialize(Text(plans), type, AsSaved)!, "Format");

        void Fine(string name, params JsonNode?[] plans)
        {
            Same(2, FormatOf(plans), $"the format in memory with {name}");
            Same(0, Errors.Take().Count, $"errors with {name}");
        }

        void Broken(string name, params JsonNode?[] plans)
        {
            Same(0, FormatOf(plans), $"the format in memory with {name}");
            Same(1, Errors.Take().Count, $"errors with {name}");
        }
    }

    private static IEnumerable<Wait> PlansInBackup()
    {
        const string backup = "quality-plus-plans-test";
        var slot = SlotController.CurrentSlot;
        Enable();
        Plans().Add(Real(MadeUpPlan()));
        var early = Json(Plans()[0]!);
        SaveNow();
        BackupStorage.Create(backup, BackupType.Manual, slot, GlobalValues.CurrentDate, "Quality test");

        var later = MadeUpPlan();
        (later["Left"], later["Booked"], later["Late"]) = (825_000, 12, new JsonArray());
        Plans()[0] = Real(later);
        Plans().Add(Real(MadeUpPlan("offer-2")));
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        Same((2, 825_000), (Plans().Count, Read<int>(Plans()[0]!, "Left")), "the plans of the later save");
        foreach (var wait in Load(slot, () => Check(BackupStorage.Restore(backup, slot), "the game couldn't restore its backup"))) yield return wait;
        Same(1, Plans().Count, "the plans of the earlier save");
        Same(early, Json(Plans()[0]!), "the plan of the earlier save");
    }
}
