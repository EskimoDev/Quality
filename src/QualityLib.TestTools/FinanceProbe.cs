using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.TestCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Measures what clubs earn and spend, with the game's own rules. Only for test careers, which it changes.</summary>
internal static class FinanceProbe
{
    private const string Mod = "eskimodev.quality";
    private const int MostSponsors = 4;
    private const double DaysInMonth = 365.25 / 12;
    private static readonly int[] Ranks = { 1, 3, 5, 10, 20, 30, 50, 80, 120, 200 };

    // The rows of section 6 of the plan, in its order.
    private const string Costs = "costs", Rescue = "rescue plan", Other = "not in section 6";
    private static readonly string[] Incomes = { "monthly bonus", "sponsors", "merchandise", "prizes", "stickers", "audience payment" };

    private static DateTime _stop;
    private static Dictionary<string, Deal>? _deals; // The sponsors of the club in finances own, only while it runs.

    private sealed class Deal
    {
        internal string Name = "";
        internal Tier Tier;
        internal DateTime Signed;
        internal bool FromTheStart;
        internal DateTime? Paid;
    }

    internal static void Register()
    {
        TestCommands.Register("finances", "finances facts|world <days>|own <rank> <days> [game]: shows the game's money settings and ten clubs, or skips that many days and adds up what these clubs earn, or also takes over the club at that rank and adds up its bookings, with QP Finances on or, with game, by the game's own rules. Changes the open test career.", Run);
        DayAdvance.After(Plugin.Id, WatchSponsors);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static bool? Keep(int days) => Today < _stop;

    private static IEnumerable<Wait> Run(string[] words)
    {
        Check(InCareer && GameEvents.IsCareerOpen, "open a test career first");
        ModMenu.Close();
        var game = words.Length == 4 && words[3] == "game";
        var numbers = words.Take(game ? 3 : words.Length).Skip(1).Select(w => int.TryParse(w, out var number) && number > 0 ? number : 0).ToArray();
        Check(!numbers.Contains(0), "ranks and days are whole numbers above 0");
        switch (words.FirstOrDefault(), numbers.Length)
        {
            case ("facts", 0): Facts(); return Array.Empty<Wait>();
            case ("world", 1): return World(numbers[0]);
            case ("own", 2): return Own(numbers[0], numbers[1], game);
            default: throw new TestFailed("use finances facts, finances world <days> or finances own <rank> <days> [game]");
        }
    }

    // ---- Facts

    private static void Facts()
    {
        var money = FinancesEventEngine.Instance;
        var sponsors = SponsorsEventEngine.Instance;
        Part("prices", () => Print($"prices: photo shoot {money._photoshootPrice}, social media {money._socialMediaPrice}, stream {money._streamPrice}, business tickets {money._businessTicketsPrice}, first tickets {money._firstTicketsPrice}, five-star hotel {money._fiveHotelPrice}, four-star hotel {money._fourHotelPrice}, academy {money.AcademyPrice}"));
        Part("monthly bonus", () => Print($"monthly bonus: range {Text(money._monthlyBonusRange)}, variance {Text(money._monthlyVariancePercent)}, popularity {Text(money._monthlyPopularityMultiplier)}"));
        Part("budgets", () => Print("budget of each booking: " + string.Join(", ", Enum.GetValues<FinanceType>().Select(t =>
            $"{t} {money.GetBudgetTypeByFinance(t)}{(money.FinanceToBudgetMap.ContainsKey(t) ? "" : " (not in the map)")}"))));
        Part("sponsor income", () =>
        {
            var income = ByTier<int>(sponsors, "_sponsorPasiveIncome");
            Print($"monthly sponsor income: {string.Join(", ", Enum.GetValues<Tier>().Select(t => $"{t} {(income.TryGetValue(t, out var sum) ? sum.ToString() : "none")}"))}, varies by {Text(sponsors._sponorIncomeDiffPercent)}");
        });
        Part("sponsor goals", () =>
        {
            if (SponsorQuestFactory._sponsorQuestFactorySO == null) SponsorQuestFactory.CreateList(Tier.D); // The first use loads it.
            var goals = ByTier<SponsorQuestConfigSO>(SponsorQuestFactory._sponsorQuestFactorySO!, "_configs");
            foreach (var tier in Enum.GetValues<Tier>()) Part($"goals {tier}", () => Goals(tier, goals.TryGetValue(tier, out var config) ? config : null));
        });

        Print("place\tclub\tpoints\trating\tPR now\tPR by formula\tplayer wages\tstaff wages\ttransfer\twage\tsponsors\taverage player PR\thighest\tmonthly bonus\tAI sponsor income a month\tAI grant a year");
        foreach (var club in Ranks.Select(At).OfType<DataTeam>()) Part(club.Name, () => Facts(club, money));
        Part("prizes", Prizes);
    }

    private static void Goals(Tier tier, SponsorQuestConfigSO? config)
    {
        if (config == null) { Print($"goals {tier}: none"); return; }
        Print($"goals {tier}: {config.QuestCount} of {config.QuestPool.Count}, money {Text(config.MoneyRewardRange)} varied by {Text(config.MoneyRewardPercentDiff)}, gear rating {Text(config.DeviceRatingRange)} varied by {Text(config.DeviceRatingDiff)}, highest weight {Text(config.MaxEconomyWeight)}");
        Print("  " + string.Join("; ", config.QuestPool.Snapshot().Where(q => q != null).Select(q => $"{q.name}, target {Target(q._targetProvider)}, weight {Text(q.EcomonyWeight)}")));
    }

    private static string Target(QuestTargetProvider? target) =>
        target?.TryCast<ConstantQuestTargetProvider>() is { } one ? $"{one._target}"
        : target?.TryCast<RangeQuestTargetProvider>() is { } range ? Text(range._range) : "none";

    private static void Facts(DataTeam club, FinancesEventEngine money)
    {
        var (transfer, wage) = Budgets(club);
        var pr = club.PRRating;
        int formula;
        try { club.InitPR(); formula = club.PRRating; }
        finally { club.PRRating = pr; }
        var fame = club.GetAllPlayers().Snapshot().Select(p => p.PrRating).DefaultIfEmpty().ToList();
        var sponsors = club.GetSponsors().Snapshot().Select(s => s.Tier).OrderByDescending(t => (int)t).ToList();
        Print(string.Join("\t", DataTeams.GetFullSquadERSPlace(club), club.Name, club.ERS, Text(club.Rating), pr, formula, PlayerWages(club), StaffWages(club), transfer, wage,
            $"{sponsors.Count} {string.Join("", sponsors)}", Text(fame.Average()), fame.Max(),
            FinancesEventEngine.ComputeMonthlyBonus(money._monthlyBonusRange, money._monthlyPopularityMultiplier, club.Rating, formula, 0f),
            AiEconomyPasses.ComputeMonthlySponsorIncome(club, DataTeams.ErsShare(club.Id)), AiEconomyPasses.AnnualBudgetGrant((int)club.Rating)));
    }

    /// <summary>The richest, the middle and the poorest tournament of each tier, a year back and ahead.</summary>
    private static void Prizes()
    {
        var all = DataTournaments.GetByDateRange(new(Today.AddYears(-1).Ticks), new(Today.AddYears(1).Ticks), null).Snapshot();
        foreach (var tier in Enum.GetValues<TournamentType>())
        {
            var some = all.Where(t => t.Tier == tier).GroupBy(t => t.Name).Select(g => g.First()).OrderByDescending(t => t.PrizeFund).ToList();
            foreach (var i in new[] { 0, some.Count / 2, some.Count - 1 }.Distinct().Where(i => i >= 0 && i < some.Count))
            {
                var prizes = some[i].PrizeFundList.Snapshot();
                Print($"prizes {tier}, {some[i].Name}: total {some[i].PrizeFund}, first {prizes.ElementAtOrDefault(0)}, second {prizes.ElementAtOrDefault(1)}, 5-8 {string.Join("/", prizes.Skip(4).Take(4))}, last {prizes.LastOrDefault()} ({prizes.Count} places in the list)");
            }
        }
    }

    // ---- The world

    private sealed class Sums
    {
        internal string Id = "", Name = "";
        internal long Prize, Viewers, Pot, Paid; // Since the last lines.
        internal long AllPrize, AllViewers, AllPot, AllPaid;
    }

    /// <summary>What the same clubs win and are watched by, from now on.</summary>
    private sealed class Watch
    {
        private readonly DateTime _from = Today;
        private readonly List<Sums> _clubs;
        private readonly HashSet<string> _counted;

        internal Watch()
        {
            var clubs = Ranks.Select(At).OfType<DataTeam>().ToList();
            if (_deals != null && clubs.All(c => c.Id != GlobalValues.TeamId)) clubs.Add(GlobalValues.DataTeam);
            _clubs = clubs.Select(c => new Sums { Id = c.Id, Name = c.Name }).ToList();
            _counted = Finished().Select(t => t.Id).ToHashSet();
        }

        // Some end a little after their last day, so look back further and count each one once.
        private IEnumerable<DataTournament> Finished() => DataTournaments.GetByDateRange(new(_from.AddDays(-60).Ticks), new(Today.AddDays(60).Ticks), null).Snapshot()
            .Where(t => t.State == TournamentState.Finished);

        internal void Count(DateTime from, DateTime to)
        {
            var byId = _clubs.ToDictionary(c => c.Id);
            foreach (var tournament in Finished().Where(t => _counted.Add(t.Id)).ToList())
                foreach (var place in tournament.FinalList.Snapshot())
                    if (place.TeamId is { } id && byId.TryGetValue(id, out var club)) club.Prize += place.Money;
            foreach (var match in MatchStorage.GetByDateRange(new(from.Ticks), new(to.Ticks - 1), null).Snapshot())
                foreach (var id in new[] { match.Team1Id, match.Team2Id })
                    if (id != null && byId.TryGetValue(id, out var club)) club.Viewers += match.ViewersTotal;
            foreach (var club in _clubs)
            {
                var payouts = DataTeams.Get(club.Id)?.StickerPayouts.Snapshot() ?? new();
                club.Pot = payouts.Where(p => p.PaidDate.Ticks >= _from.Ticks).Sum(p => (long)p.Amount) - club.AllPot;
                club.Paid = payouts.SelectMany(p => p.History.Snapshot()).Where(m => m.Date.Ticks >= _from.Ticks).Sum(m => (long)m.Amount) - club.AllPaid;
                (club.AllPrize, club.AllViewers, club.AllPot, club.AllPaid) = (club.AllPrize + club.Prize, club.AllViewers + club.Viewers, club.AllPot + club.Pot, club.AllPaid + club.Paid);
            }
        }

        internal void Show(bool all)
        {
            Print($"{(all ? $"{_from:yyyy-MM-dd} to " : "")}{Today:yyyy-MM-dd}, {(all ? "everything" : "since the last lines")}");
            Print("club\tplace\tprizes\tsticker money set\tsticker money paid\tplayer wages\tstaff wages\ttransfer\twage\tviewers");
            foreach (var sums in _clubs)
            {
                if (DataTeams.Get(sums.Id) is not { } club) { Print($"{sums.Name}\tgone"); continue; }
                var (transfer, wage) = Budgets(club);
                Print(string.Join("\t", sums.Name, DataTeams.GetFullSquadERSPlace(club), all ? sums.AllPrize : sums.Prize, all ? sums.AllPot : sums.Pot, all ? sums.AllPaid : sums.Paid,
                    PlayerWages(club), StaffWages(club), transfer, wage, all ? sums.AllViewers : sums.Viewers));
            }
            foreach (var sums in _clubs) (sums.Prize, sums.Viewers) = (0, 0);
        }
    }

    private static IEnumerable<Wait> World(int days)
    {
        var watch = new Watch();
        try
        {
            foreach (var wait in Skip(days, null, (from, to) => { watch.Count(from, to); watch.Show(false); })) yield return wait;
        }
        finally { Part("the end", () => watch.Show(true)); }
    }

    /// <summary>Skips the days a week at a time, as cswcrun does, and reports every 30 days. The last report has today in it too.</summary>
    internal static IEnumerable<Wait> Skip(int days, Action? before, Action<DateTime, DateTime> report)
    {
        var (since, end, undismissable) = (Today, Today.AddDays(days), GlobalValues.ManagerUndismissable);
        DayAdvance.KeepSkipping += Keep;
        try
        {
            GlobalValues.ManagerUndismissable = true; // A dismissal would end the measurement.
            while (since < end)
            {
                var next = since.AddDays(Math.Min(30, (end - since).Days));
                while (Today < next)
                {
                    _stop = Today.AddDays(Math.Min(7, (next - Today).Days));
                    foreach (var wait in Until(_stop, before)) yield return wait;
                }
                before?.Invoke();
                report(since, Today >= end ? Today.AddDays(1) : Today);
                since = Today;
            }
        }
        finally
        {
            DayAdvance.KeepSkipping -= Keep;
            GlobalValues.ManagerUndismissable = undismissable;
        }
    }

    // ---- The player's own club

    private static IEnumerable<Wait> Own(int rank, int days, bool game)
    {
        var club = At(rank) ?? throw new TestFailed($"there is no club ranked {rank}");
        foreach (var wait in TakeOver(club)) yield return wait;

        using var settings = new Tests.Settings(); // Puts back what is set from here on.
        QualityTests.AnswerEverything();
        Set(Mod, "Quality Plus:QualityPlus", false);
        if (!game)
        {
            foreach (var part in new[] { "QPContracts", "QPPersonality", "QPWorldCup" }) Set(Mod, part, false); // Only the money is measured.
            Set(Mod, "PrizeKept", "Half");
            SponsorDealTests.On();
        }
        Set(Mod, "Cheats:Enabled", false);
        Set(Mod, "UnallocatedFunds", "Wages");
        foreach (var tier in new[] { "Major", "Tier1", "Tier2", "Tier3", "Tier4" }) Set(Mod, "Main team tournaments:" + tier, "Accept");

        var (from, opening) = (Today, (Club: DataFinances.Club.TotalBudget, Academy: DataFinances.Academy.TotalBudget));
        _deals = new();
        foreach (var sponsor in GlobalValues.DataTeam.GetSponsors().Snapshot()) Add(sponsor, true);
        var bookings = new Dictionary<(bool Academy, int Year, FinanceType Type), (long In, long Out, int Count)>();
        var kinds = new Dictionary<string, long>();
        try
        {
            var watch = new Watch();
            Print($"{GlobalValues.DataTeam.Name}, ranked {DataTeams.GetFullSquadERSPlace(GlobalValues.DataTeam)}, starts with {opening.Club} and {_deals.Count} sponsors, {(game ? "by the game's own rules" : "with QP Finances on")}");
            try
            {
                foreach (var wait in Skip(days, Manage, (since, to) =>
                {
                    Collect(bookings, kinds, since, to);
                    watch.Count(since, to);
                    watch.Show(false);
                    Print($"own club so far: income {bookings.Where(b => !b.Key.Academy).Sum(b => b.Value.In)}, costs {bookings.Where(b => !b.Key.Academy).Sum(b => b.Value.Out)}, all budgets {DataFinances.Club.TotalBudget}, {GlobalValues.DataTeam.GetSponsors().Count} sponsors");
                })) yield return wait;
            }
            finally
            {
                Part("the clubs", () => watch.Show(true));
                Part("the bookings", () => ShowBookings(bookings, (Today - from).Days, opening));
                Part("the split by kind", () => ShowKinds(kinds, (Today - from).Days));
                Part("the sponsors", ShowSponsors);
            }
        }
        finally { _deals = null; }
    }

    /// <summary>
    /// Makes the player the manager of this club the way the game does for a random club, then saves and loads, so that everything
    /// in the game starts over with the new club. Its squad, wages, ranking, results, staff and sponsors are the real ones.
    /// </summary>
    private static IEnumerable<Wait> TakeOver(DataTeam club)
    {
        if (club.Id == GlobalValues.TeamId) yield break;
        var (id, old, purse) = (club.Id, GlobalValues.DataTeam, DataFinances.Club);
        Situation.Clear();
        (old.TransferBudget, old.WageBudget, old.OperationalBudget, old.MarketingBudget) = (purse.TransferBudget, purse.WageBudget, purse.OperationalBudget, purse.MarketingBudget);
        GlobalValues.SetTeam(club);
        club.InitSponsors();
        purse.ZeroAllBaskets();
        (purse.TransferBudget, purse.WageBudget, purse.OperationalBudget, purse.MarketingBudget) = (club.TransferBudget, club.WageBudget, club.OperationalBudget, club.MarketingBudget);
        DataFinances.Academy.ZeroAllBaskets();
        purse.Transactions.Clear();
        DataFinances.Academy.Transactions.Clear();
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Same(id, GlobalValues.TeamId, "the club after loading");
        Print("staff: " + string.Join(", ", GlobalValues.DataTeam.GetAllStaffs().Snapshot().Select(s => s.RawRole)));
    }

    /// <summary>What a manager does between two skips. The skip itself throws away what is left open, so this comes first.</summary>
    private static void Manage()
    {
        SponsorGoals.ClaimAll();
        Money.Allocate(BudgetType.WAGE);
        Invitations.Settle();

        var club = GlobalValues.DataTeam;
        var all = DataSponsors.List.Cast<Il2CppSystem.Collections.Generic.List<DataSponsor>>().Snapshot();
        var taken = club.GetSponsors().Snapshot().Concat(all.Where(s => s.Status == SponsorStatus.AwaitingResponse)).ToList();
        var types = taken.Select(s => s.Type).ToHashSet(); // The game allows one of each.
        var room = MostSponsors - taken.Count;
        foreach (var sponsor in all.Where(s => s.Status == SponsorStatus.Available && SponsorsEventEngine.CanSign(s.Tier, (int)club.Rating)).OrderByDescending(s => (int)s.Tier))
        {
            if (room <= 0) break;
            if (!types.Add(sponsor.Type)) continue;
            SponsorsEventEngine.Instance.SendOffer(sponsor);
            Print($"{Today:yyyy-MM-dd}: asked {sponsor.Name} ({sponsor.Tier})");
            room--;
        }
    }

    private static void Add(DataSponsor sponsor, bool fromTheStart) =>
        _deals![sponsor.Id] = new() { Name = sponsor.Name, Tier = sponsor.Tier, Signed = Today, FromTheStart = fromTheStart };

    /// <summary>The game pays on the 20th, and only sponsors whose goals are all completed. QP Finances pays after the day, so the day after looks for it in the books.</summary>
    private static void WatchSponsors()
    {
        if (_deals == null) return;
        foreach (var sponsor in GlobalValues.DataTeam.GetSponsors().Snapshot())
        {
            if (!_deals.ContainsKey(sponsor.Id)) Add(sponsor, false);
            if (Today.Day == 20 && sponsor.HasAllCompletedQuests()) _deals[sponsor.Id].Paid ??= Today;
            if (Today.Day == 21 && _deals[sponsor.Id].Paid == null && DataFinances.Club.Transactions.Snapshot().Any(t => t.Description?.Contains($"[QP:sponsor:{sponsor.Id}:") == true))
                _deals[sponsor.Id].Paid = Today.AddDays(-1);
        }
    }

    private static void ShowSponsors()
    {
        var now = GlobalValues.DataTeam.GetSponsors().Snapshot();
        foreach (var (id, deal) in _deals!)
        {
            var goals = now.FirstOrDefault(s => s.Id == id)?.SponsorQuests.Snapshot();
            Print($"sponsor {deal.Name} ({deal.Tier}): {(deal.FromTheStart ? "there from the start" : $"signed {deal.Signed:yyyy-MM-dd}")}, "
                + (deal.Paid is { } paid ? $"first paid {paid:yyyy-MM-dd}, after {Text((paid - deal.Signed).Days / DaysInMonth)} months" : $"never paid in {Text((Today - deal.Signed).Days / DaysInMonth)} months")
                + (goals == null ? ", gone" : $", {goals.Count(g => g.IsCompleted)} of {goals.Count} goals completed"));
        }
    }

    private static string KindOf(DataTransaction booking)
    {
        bool Has(string tag) => booking.Description?.Contains($"[QP:{tag}:") == true;
        return booking.TypeTransaction switch
        {
            FinanceType.YEAR_ORGANIZATION_BONUS => "monthly bonus",
            FinanceType.SPONSOR => Has("fans") ? "merchandise" : Has("audience") ? "audience payment" : Has("advance") ? Rescue : "sponsors",
            FinanceType.TOURNAMENT => "prizes",
            FinanceType.STICKERS => "stickers",
            FinanceType.WAGE when Has("cut") => Rescue,
            FinanceType.WAGE or FinanceType.TICKETS or FinanceType.HOTEL or FinanceType.LAWSUIT => Costs,
            _ => Other,
        };
    }

    /// <summary>The average month in the rows and the unit of section 6, in thousands. The club and its academy together.</summary>
    private static void ShowKinds(Dictionary<string, long> kinds, int days)
    {
        var months = Math.Max(days, 1) / DaysInMonth;
        var income = Incomes.Sum(k => kinds.GetValueOrDefault(k));
        Print($"split by kind, average month in thousands, {Text(months)} months");
        foreach (var kind in Incomes) Row(kind, kinds.GetValueOrDefault(kind), income == 0 ? "" : $"{100.0 * kinds.GetValueOrDefault(kind) / income:0}%");
        Row("income", income);
        Row(Costs, -kinds.GetValueOrDefault(Costs));
        Row("result", income + kinds.GetValueOrDefault(Costs));
        Row(Rescue, kinds.GetValueOrDefault(Rescue));
        Row(Other, kinds.GetValueOrDefault(Other), "transfers, shop, ended contracts and the like");

        void Row(string name, long sum, string note = "") => Print($"{name}\t{(sum / months / 1000).ToString("0.0", CultureInfo.InvariantCulture)}\t{note}");
    }

    private static void Collect(Dictionary<(bool Academy, int Year, FinanceType Type), (long In, long Out, int Count)> bookings, Dictionary<string, long> kinds, DateTime from, DateTime to)
    {
        foreach (var academy in new[] { false, true })
            foreach (var booking in (academy ? DataFinances.Academy : DataFinances.Club).Transactions.Snapshot())
            {
                var date = new DateTime(booking.Date.Ticks);
                if (date < from || date >= to) continue;
                var key = (academy, date.Year, booking.TypeTransaction);
                var sum = bookings.GetValueOrDefault(key);
                bookings[key] = (sum.In + Math.Max(booking.Amount, 0), sum.Out + Math.Min(booking.Amount, 0), sum.Count + 1);
                var kind = KindOf(booking);
                kinds[kind] = kinds.GetValueOrDefault(kind) + booking.Amount;
            }
    }

    private static void ShowBookings(Dictionary<(bool Academy, int Year, FinanceType Type), (long In, long Out, int Count)> bookings, int days, (int Club, int Academy) opening)
    {
        var months = Math.Max(days, 1) / DaysInMonth;
        Print("purse\tyear\ttype\tincome\tcosts\tbookings\ta month");
        foreach (var purse in bookings.GroupBy(b => b.Key.Academy).OrderBy(g => g.Key))
        {
            var name = purse.Key ? "academy" : "club";
            foreach (var ((_, year, type), sum) in purse.OrderBy(b => b.Key.Year).ThenBy(b => (int)b.Key.Type))
                Print($"{name}\t{year}\t{type}\t{sum.In}\t{sum.Out}\t{sum.Count}\t");
            foreach (var type in purse.GroupBy(b => b.Key.Type).OrderBy(g => (int)g.Key)) Total(type.Key.ToString(), type);
            Total("everything", purse);
            var (before, now) = purse.Key ? (opening.Academy, DataFinances.Academy.TotalBudget) : (opening.Club, DataFinances.Club.TotalBudget);
            Print($"{name}: from {before} to {now}, of which {now - (long)before - purse.Sum(b => b.Value.In + b.Value.Out)} was never booked");

            void Total(string type, IEnumerable<KeyValuePair<(bool Academy, int Year, FinanceType Type), (long In, long Out, int Count)>> rows)
            {
                var list = rows.ToList();
                var (gained, spent) = (list.Sum(b => b.Value.In), list.Sum(b => b.Value.Out));
                Print($"{name}\tall\t{type}\t{gained}\t{spent}\t{list.Sum(b => b.Value.Count)}\t{Math.Round((gained + spent) / months)}");
            }
        }
    }

    // ---- Shared

    /// <summary>The club at this place, or the next one down that isn't an academy.</summary>
    private static DataTeam? At(int rank) => DataTeams.ERSTable().Snapshot().Where(t => t.MainSquad?.Count >= 5).Skip(rank - 1).FirstOrDefault(t => !t.IsAcademy);

    private static (int Transfer, int Wage) Budgets(DataTeam club) =>
        club.Id == GlobalValues.TeamId ? (DataFinances.Club.TransferBudget, DataFinances.Club.WageBudget) : (club.TransferBudget, club.WageBudget);

    private static long PlayerWages(DataTeam club) => club.GetAllPlayers().Snapshot().Sum(p => (long)p.Salary);
    private static long StaffWages(DataTeam club) => club.GetAllStaffs().Snapshot().Sum(s => (long)s.Salary);

    // The dictionary's own type is in an assembly this project doesn't refer to. It is one of these underneath.
    private static Il2CppSystem.Collections.Generic.Dictionary<Tier, T> ByTier<T>(Il2CppObjectBase owner, string field) =>
        ((Il2CppObjectBase)AccessTools.Property(owner.GetType(), field).GetValue(owner)!).Cast<Il2CppSystem.Collections.Generic.Dictionary<Tier, T>>();

    private static string Text(double number) => number.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Text(FloatRange range) => $"{Text(range.Min)} to {Text(range.Max)}";

    /// <summary>One part that can't be read doesn't cost the others.</summary>
    private static void Part(string name, Action show)
    {
        try { show(); }
        catch (Exception e) { Print($"{name}: could not be read. {e.GetType().Name}: {e.Message}"); }
    }
}
