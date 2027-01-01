using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.TestCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class ClubMoveTests
{
    private static readonly HashSet<string> Left = new();
    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static void Register()
    {
        GameEvents.CareerOpened += Left.Clear;
        DayAdvance.After(Plugin.Id, () =>
        {
            // Until clears unallocated money to get past the prompt. Keep the receipts in the balance.
            if (!_measuring || DataFinances.UnlocatedBudget <= 0) return;
            DataFinances.TransferBudget += DataFinances.UnlocatedBudget;
            DataFinances.UnlocatedBudget = 0;
        });
        TestCommands.Register("clubs", "clubs [n]: first n clubs by world place, 40 by default.", args =>
        {
            var count = 40;
            if (args.Length > 1 || args.Length == 1 && !int.TryParse(args[0], out count)) Fail("clubs wants a number");
            foreach (var team in Others().OrderBy(t => AnalystEventEngine.WorldPlace(t)).Take(count)) Show(team);
        });
        TestCommands.Register("clubmove", "clubmove <club>: change clubs now by name, short name or id.", args =>
        {
            var key = string.Join(" ", args);
            var teams = Teams();
            var found = teams.Where(t => t.Id == key).ToList();
            if (found.Count == 0) found = teams.Where(t => string.Equals(t.Name, key, StringComparison.OrdinalIgnoreCase)
                || string.Equals(t.Nick, key, StringComparison.OrdinalIgnoreCase)).ToList();
            if (key.Length == 0 || found.Count != 1) Fail("give one unambiguous club name or id");
            var old = GlobalValues.TeamId;
            Move(found[0]);
            Left.Add(old);
            Left.Remove(GlobalValues.TeamId);
            Print($"moved from {old} to {GlobalValues.TeamId}");
            Show(GlobalValues.DataTeam);
        });
        TestCommands.Register("clubcheck", "clubcheck [id...]: current and former clubs and faults in the world.", args =>
        {
            Show(GlobalValues.DataTeam);
            foreach (var id in Left.Concat(args).Distinct())
                if (DataTeams.Get(id) is { } team) Show(team);
                else Print($"missing club {id}");
            var faults = Faults();
            Print($"{faults.Count} world faults");
            foreach (var fault in faults.Take(20)) Print(fault);
        });

        Test("refusals", Refusals);
        Test("money, deals, basecamp and reload", RoundTrip);
        Test("old club plays on", PlaysOn);
        Test("Quality Plus", Plus);
        Test("national job", National);
        Test("academy to academy", () => Academy(true));
        Test("academy to no academy", () => Academy(false));
        Test("income over 60 days", Income);
        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("clubs move " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static List<DataTeam> Teams()
    {
        if (!GameEvents.IsCareerOpen || DataTeams.List == null) Fail("no career is open");
        return DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot()
            .Where(t => t != null && !string.IsNullOrEmpty(t.Id)).ToList();
    }

    private static IEnumerable<DataTeam> Others() => Teams().Where(t => !t.IsAcademy && !t.IsDisbanded && t.Id != GlobalValues.TeamId);
    private static DataStaff Ceo(DataTeam team) => DataStaffs.GetByRoleAndTeam(StaffRole.CEO, team.Id);
    internal static ClubBudget Cash(DataTeam t) => new(t._transferBudget, t.OperationalBudget, t.WageBudget, t.MarketingBudget);
    private static ClubBudget Cash(BudgetLedger b) => new(b.TransferBudget, b.OperationalBudget, b.WageBudget, b.MarketingBudget);

    private static void Show(DataTeam team)
    {
        var mine = team.Id == GlobalValues.TeamId;
        Print($"{AnalystEventEngine.WorldPlace(team)} {team.Name} {team.Id}, CEO {Ceo(team)?.Id ?? "missing"}, squad {team.FullSquad.Count}, staff {team.FullStaff.Count}, quiet {ClubMove.IsQuietDay(team)}, {(mine ? Cash(DataFinances.Club) : Cash(team))}");
        if (team.GetAcademyTeam() is { } a) Print($"academy {a.Name} {a.Id}, {(mine ? Cash(DataFinances.Academy) : Cash(a))}");
    }

    internal static DataTeam Free(Func<DataTeam, bool>? filter = null)
    {
        var team = Others().FirstOrDefault(t => t.MainSquad?.Count >= 5 && Ceo(t) != null && (filter == null || filter(t)) && ClubMove.IsQuietDay(t));
        SkipIf(team == null, "no suitable club free today");
        return team!;
    }

    internal static void Move(DataTeam target)
    {
        var ok = ClubMove.TryMove(target, out var why);
        Check(ok, $"move to {target.Name} failed: {why}");
    }

    private static List<string> Faults()
    {
        var faults = new List<string>();
        var places = new Dictionary<string, string>();
        foreach (var t in Teams())
        {
            foreach (var id in t.FullSquad.Snapshot().Concat(t.FullStaff.Snapshot()))
            {
                if (string.IsNullOrEmpty(id)) { faults.Add($"empty id in {t.Id}"); continue; }
                if (!places.TryAdd(id, t.Id)) faults.Add($"{id} in {places[id]} and {t.Id}");
            }
            var count = t.GetAllStaffs().Snapshot().Count(s => s != null && (s.Role & StaffRole.CEO) != 0);
            if (count > 1 || count == 0 && !t.IsAcademy && !t.IsDisbanded) faults.Add($"{t.Id} has {count} CEOs");
        }
        foreach (var p in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()) Verify(p);
        foreach (var s in DataStaffs.List.Cast<Il2CppSystem.Collections.Generic.List<DataStaff>>().Snapshot()) Verify(s);
        foreach (var id in places.Keys) faults.Add($"unknown person {id}");
        return faults;

        void Verify(DataUser user)
        {
            if (user == null || string.IsNullOrEmpty(user.Id)) return;
            places.Remove(user.Id, out var club);
            if (club != (string.IsNullOrEmpty(user.TeamId) ? null : user.TeamId)) faults.Add($"{user.Id} at {club}, expects {user.TeamId}");
        }
    }

    private static void World()
    {
        var faults = Faults();
        Check(faults.Count == 0, $"{faults.Count} world faults: {string.Join(", ", faults.Take(10))}");
    }

    private static IEnumerable<Wait> Refusals()
    {
        var home = GlobalValues.DataTeam;
        var target = Free();
        var bid = PlusTests.Offer(home.GetAllPlayers().Snapshot().First(), target.Id, 5);
        bid.IsActiveNegolations = true;
        DataOffers.TransferOffers.Add(bid);
        Check(DataOffers.HasActiveNegotiations(bid.User), "test bid did not open");
        var before = State();
        var suspended = GlobalValues.SuspendedUserMatch;
        try
        {
            Refused(home);
            GlobalValues.SuspendedUserMatch = new DataMatch();
            Refused(target);
            GlobalValues.SuspendedUserMatch = suspended;
            var match = new DataMatch { Team1Id = target.Id, Team2Id = home.Id, Date = GlobalValues.CurrentDate };
            GlobalValues.TodayMatches.Add(match);
            try { Refused(target); }
            finally { GlobalValues.TodayMatches.Remove(match); }
            SaveWriter.WaitForPendingSave();
            var file = Path.Combine(BackupStorage.GetSlotPath(SlotController.CurrentSlot), "SlotData.mpack");
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
                Same("could not back up the save", Refused(target), "locked save refusal");
        }
        finally { GlobalValues.SuspendedUserMatch = suspended; }
        yield break;

        string State() => $"{GlobalValues.TeamId} {GlobalValues.DataTeam.Id} {Ceo(home).Id} {Ceo(target).Id} {Cash(home)} {Cash(target)} {Cash(DataFinances.Club)} {Cash(DataFinances.Academy)} {DataTrainings.Trainings.Count} {DataTalks.Promises.Count} {BackupStorage.GetBackups(SlotController.CurrentSlot).Count}";
        string Refused(DataTeam team)
        {
            Check(!ClubMove.TryMove(team, out var reason), "accepted an unsafe move");
            Same(before, State(), "state after refusal");
            Check(DataOffers.TransferOffers.Contains(bid) && DataOffers.HasActiveNegotiations(bid.User), "refusal closed a bid");
            return reason;
        }
    }

    private static string Basecamp() => string.Join(",", DataShopItems.Owned.Snapshot().Select(i => i.Id).OrderBy(id => id))
        + "/" + string.Join(",", DataShopItems.Equipped.Snapshot().Select(i => i.Id).OrderBy(id => id))
        + "/" + BasecampEngine.Instance.ReturnLevelBasecampItem(TypeShopItem.BOOTCAMP)
        + "/" + string.Join(",", Enum.GetValues<AttributeType>().Select(a => DataShopItems.GetTotalBonus(a)));

    private static IEnumerable<Wait> RoundTrip()
    {
        var home = GlobalValues.DataTeam;
        var target = Free();
        var (old, next, manager, other) = (home.Id, target.Id, Ceo(home).Id, Ceo(target).Id);
        var gear = DataShopItems.All.Snapshot().Where(i => i.Type == TypeShopItem.MOUSE && i.Price > 0 && !DataShopItems.Owned.Contains(i))
            .OrderByDescending(i => i.Price).First();
        DataShopItems.AddToOwned(gear);
        BasecampEngine.Instance.Apply(gear);
        var camp = Basecamp();
        Check(HasBonus(home) && !HasBonus(target), "gear did not affect only the starting club");
        var budget = ClubBudget.For(target);
        var grant = AiEconomyPasses.AnnualBudgetGrant(WorldMath.RoundToInt(target.Rating));
        Check(budget.Transfer >= grant / 4 && budget.Transfer <= grant, "transfer money outside the grant limits");
        var history = new List<string>();
        var open = new List<string>();
        var third = Others().First(t => t.Id != next && t.MainSquad?.Count >= 5);
        var unrelated = PlusTests.Offer(third.GetAllPlayers().Snapshot().First(), Others().First(t => t.Id != next && t.Id != third.Id).Id, 7);
        unrelated.IsActiveNegolations = true;
        DataOffers.ContractTransfers.Add(unrelated);
        var untouched = unrelated.Id;
        foreach (var team in new[] { home, target })
        {
            var player = team.GetAllPlayers().Snapshot().First();
            var done = PlusTests.Offer(player, third.Id, -5);
            done.TeamOutput = third.Id;
            done.TeamInput = team.Id;
            done.IsActiveNegolations = false;
            DataOffers.ContractTransfers.Add(done);
            history.Add(done.Id);
            foreach (var list in new[] { DataOffers.ContractTransfers, DataOffers.ContractOffers, DataOffers.TransferOffers })
            {
                var bid = PlusTests.Offer(player, third.Id, 7);
                bid.IsActiveNegolations = true;
                list.Add(bid);
                open.Add(bid.Id);
            }
        }
        DataFinances.TransferBudget = 200_000;
        DataFinances.UnlocatedBudget = 100_000;
        DataFinances.WageBudget = -500_000;
        DataFinances.OperationalBudget = 400_000;
        DataFinances.MarketingBudget = 50_000;
        var slot = SlotController.CurrentSlot;
        var backups = BackupStorage.GetBackups(slot).Snapshot().Select(b => b.Id).ToHashSet();
        Move(target);
        Verify();
        var backup = BackupStorage.GetBackups(slot).Snapshot().Single(b => !backups.Contains(b.Id)).Id;
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        Verify();
        foreach (var wait in Load(slot, () => Check(BackupStorage.Restore(backup, slot), "backup did not restore"))) yield return wait;
        Same(old, GlobalValues.TeamId, "club in the restored save");
        Same(manager, Ceo(GlobalValues.DataTeam).Id, "manager in the restored save");

        static bool HasBonus(DataTeam team) => team.GetAllPlayers().Snapshot().Any(p =>
            Enum.GetValues<AttributeType>().Any(a => p.GetEffectiveAttribute(a, true) > p.GetEffectiveAttribute(a, false)));

        void Verify()
        {
            World();
            Same(next, GlobalValues.TeamId, "player's club");
            Same(manager, DataStaffs.GetMyStaffByRole(StaffRole.CEO).Id, "manager");
            Same(other, Ceo(DataTeams.Get(old)).Id, "replacement");
            Same(budget, Cash(DataFinances.Club), "starting money");
            Same(0, DataFinances.UnlocatedBudget, "unallocated");
            Same(6L * Wages().Sum(), (long)DataFinances.WageBudget, "six months of real wages");
            var cash = Cash(DataTeams.Get(old));
            Same(250_000, cash.Transfer + cash.Wage + cash.Operational + cash.Marketing, "old money");
            Check(cash is { Transfer: >= 0, Wage: >= 0, Operational: >= 0, Marketing: >= 0 }, "debt left behind");
            Same(camp, Basecamp(), "basecamp, equipment and bonuses");
            Check(HasBonus(GlobalValues.DataTeam) && !HasBonus(DataTeams.Get(old)), "equipment still benefits the wrong squad");
            var deals = DataOffers.ContractTransfers.Snapshot();
            Check(deals.Any(d => d.Id == untouched && d.IsActiveNegolations), "another club's deal was cancelled");
            foreach (var id in history) Check(deals.Any(d => d.Id == id && !d.IsActiveNegolations), $"lost finished deal {id}");
            Check(!deals.Concat(DataOffers.ContractOffers.Snapshot()).Concat(DataOffers.TransferOffers.Snapshot()).Any(d => open.Contains(d.Id)), "open deal survived");
        }
    }

    private static IEnumerable<Wait> Plus()
    {
        var pair = BondTests.Friends();
        var player = PlusPlaceTests.WithPromise("Starter");
        var next = Free();
        var seller = Others().First(t => t.Id != next.Id);
        PlanTests.Put(seller, 1_725_000, players: new[] { player });
        var friendship = BondTests.Row(pair[0]);
        Check(friendship.Length > 0 && PlusTests.Terms(player) != null && PlusTests.Plans().Count > 0, "missing old club commitments");
        Move(next);
        var playerId = player.Id;
        CheckClean();
        var cash = Cash(DataFinances.Club);
        var sellerCash = Cash(seller);
        PlusPlaceTests.Days(2); // The instalment was due tomorrow.
        Same(cash, Cash(DataFinances.Club), "payment out of the new club");
        Same(sellerCash, Cash(seller), "payment to the seller");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        CheckClean();

        void CheckClean()
        {
            Check(PlusTests.Terms(DataPlayers.Get(playerId)) == null && PlusTests.Plans().Count == 0, "old terms or plan still running");
            Same(friendship, BondTests.Row(pair[0]), "the two former players' friendship");
        }
    }

    private static IEnumerable<Wait> National()
    {
        var next = Free();
        try
        {
            CupScreens.StageCup(locked: true);
            string Coach() => (string)WorldCupTests.Field(CupScreens.Cup, "Coach");
            var country = Coach();
            var squad = WorldCupTests.Saved(CupScreens.Cup);
            Check(country.Length > 0, "no national job before moving");
            Move(next);
            Same(country, Coach(), "national job");
            Same(squad, WorldCupTests.Saved(CupScreens.Cup), "locked national side");
        }
        finally { CupScreens.Restore(); }
        yield break;
    }

    private static IEnumerable<Wait> Academy(bool arriving)
    {
        var home = GlobalValues.DataTeam;
        var academy = Experiments.Academy();
        var next = Free(t => (t.GetAcademyTeam() != null) == arriving);
        var other = next.GetAcademyTeam();
        var (old, left, found) = (home.Id, academy.Id, other?.Id);
        var expected = other == null ? default : ClubBudget.For(other);
        var members = academy.GetAllPlayers().Snapshot().Select(p => p.Id).ToArray();
        DataFinances.Academy.WageBudget = -9_000_000;
        DataFinances.Academy.TransferBudget = 1_000;
        DataFinances.Academy.OperationalBudget = DataFinances.Academy.MarketingBudget = DataFinances.Academy.UnlocatedBudget = 0;
        var match = new DataMatch { Team1Id = left, Team2Id = Others().First(t => t.Id != next.Id).Id, Date = GlobalValues.CurrentDate };
        GlobalValues.TodayMatches.Add(match);
        try { Check(!ClubMove.TryMove(next, out _), "left while the academy plays"); }
        finally { GlobalValues.TodayMatches.Remove(match); }
        Move(next);
        Verify();
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Verify();

        void Verify()
        {
            var former = DataTeams.Get(old).GetAcademyTeam();
            Same(left, former.Id, "old academy");
            Same(default(ClubBudget), Cash(former), "insolvent academy");
            foreach (var id in members) Same(left, DataPlayers.Get(id).TeamId, $"academy player {id}");
            Same(found, GlobalValues.DataTeam.GetAcademyTeam()?.Id, "new academy");
            Same(expected, Cash(DataFinances.Academy), "new academy ledger");
            Same(0, DataFinances.Academy.UnlocatedBudget, "academy unallocated money");
            World();
        }
    }

    private static IEnumerable<Wait> PlaysOn()
    {
        var old = GlobalValues.TeamId;
        var day = Today;
        var target = Free();
        var replacement = Ceo(target).Id;
        Move(target);
        foreach (var wait in RunTo(day.AddDays(30))) yield return wait;
        var team = DataTeams.Get(old);
        Same(replacement, Ceo(team).Id, "computer manager after a month");
        Check(!team.IsDisbanded && team.MainSquad.Count == 5, "the old club lost its team");
        var matches = DataStandings.Ledger.Matches.Snapshot().Count(m => m.Date.Ticks > day.Ticks && (m.WinnerId == old || m.LoserId == old));
        Print($"old club played {matches} series in 30 days");
        Check(matches > 0, "no result for the old club in 30 days");
        World();
    }

    private static bool _measuring;

    internal static IEnumerable<Wait> RunTo(DateTime end)
    {
        _measuring = true;
        try { foreach (var wait in UntilExact(end)) yield return wait; }
        finally { _measuring = false; }
    }

    // Until presses skip, which can otherwise carry on past the day we need to inspect.
    internal static IEnumerable<Wait> UntilExact(DateTime end)
    {
        bool? Keep(int _) => Today < end;
        DayAdvance.KeepSkipping += Keep;
        try
        {
            foreach (var wait in Until(end)) yield return wait;
            Same(end, Today, "last day");
        }
        finally { DayAdvance.KeepSkipping -= Keep; }
    }

    private static int[] Wages() => UserEventEngine.GetFirstTeamPayroll(GlobalValues.DataTeam).Snapshot()
        .Select(p => p.Contract?.Salary ?? 0).Where(w => w != 0).OrderBy(w => w).ToArray();

    private static IEnumerable<Wait> Income()
    {
        var target = Free(t => t.GetSponsors()?.Count > 0 && t.GetAcademyTeam() == null);
        var id = target.Id;
        var old = GlobalValues.TeamId;
        var slot = SlotController.CurrentSlot;
        var start = Today;
        var end = start.AddDays(60);
        var sponsors = Sponsors(target);
        // Only sponsors with all goals met pay on the 20th. Start both runs with the same eligible deals.
        foreach (var goal in target.GetSponsors().Snapshot().SelectMany(s => s.SponsorQuests.Snapshot()))
            goal.IsCompleted = goal.IsClaimed = true;
        SaveNow();
        var backup = Guid.NewGuid().ToString("N");
        BackupStorage.Create(backup, BackupType.Manual, slot, GlobalValues.CurrentDate, "Club income test");

        // Same save, same club under the computer. No club change has been requested.
        foreach (var wait in RunTo(end)) yield return wait;
        Same(old, GlobalValues.TeamId, "club changed by itself");
        var computer = Cash(DataTeams.Get(id));
        foreach (var wait in Load(slot, () => Check(BackupStorage.Restore(backup, slot), "income comparison could not restore"))) yield return wait;
        Same(start, Today, "comparison start");
        var former = DataFinances.Club.Transactions;
        var count = former.Count;
        Move(DataTeams.Get(id));
        Same(sponsors, Sponsors(GlobalValues.DataTeam), "sponsors at the new club");
        var expected = new Dictionary<DateTime, int[]>();
        for (var date = start.AddDays(1); date <= end; date = date.AddDays(1))
        {
            if (date.Day is not (1 or 15 or 20)) continue;
            foreach (var wait in RunTo(date)) yield return wait;
            Same(id, GlobalValues.TeamId, "club on booking day");
            if (date.Day == 1) expected.Add(date, Wages());
            if (date.Day == 20) Same(sponsors, Sponsors(GlobalValues.DataTeam), "sponsors on pay day");
        }
        foreach (var wait in RunTo(end)) yield return wait;
        Print($"60 days at {id}: manager {DataFinances.TotalBudget}, computer {(long)computer.Wage + computer.Transfer + computer.Marketing + computer.Operational} ({computer})");
        Same(count, former.Count, "charges to the previous ledger");
        var rows = DataFinances.Club.Transactions.Snapshot();
        foreach (var (type, day) in new[] { (FinanceType.WAGE, 1), (FinanceType.YEAR_ORGANIZATION_BONUS, 15), (FinanceType.SPONSOR, 20) })
        {
            var byDate = rows.Where(t => t.TypeTransaction == type).ToLookup(t => new DateTime(t.Date.Ticks).Date);
            Check(byDate.All(g => g.Key > start && g.Key <= end && g.Key.Day == day), $"unexpected {type} date");
            for (var date = start.AddDays(1); date <= end; date = date.AddDays(1))
            {
                if (date.Day != day) continue;
                var booked = byDate[date].ToList();
                if (day == 1) Check(expected[date].SequenceEqual(booked.Select(t => -t.Amount).Where(w => w != 0).OrderBy(w => w)), $"wrong or repeated wages on {date:d}");
                else Check(booked.Count == 1 && booked[0].Amount > 0, $"expected one {type} on {date:d}, got {booked.Count}");
            }
        }
        static string Sponsors(DataTeam team) => string.Join(",", team.GetSponsors().Snapshot().Select(s => s.Id).OrderBy(s => s));
    }
}
