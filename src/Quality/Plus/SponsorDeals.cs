using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

// All three are saved as numbers, so new ones go to the end.
internal enum SponsorDeal { Safe, Audience, Results }
internal enum SponsorGoal { Events, Keep, Country, Places }
internal enum SponsorQuestion { None, Signing, Renewal }

/// <summary>What sponsors pay, when, and whether they come and stay.</summary>
internal static partial class Finances
{
    private const int Short = 6, Long = 12; // Months of a contract.
    private const int PayDay = 20; // The game's own.
    private const int DaysToChoose = 14;
    private const double Limit = 0.04, GoalShare = 0.4; // Of the income of 12 months, and of one monthly payment for a goal of 12 months.
    private const int HalfYear = 182, FewestDays = 60; // Days of viewers, and how many it takes to say anything.
    private const double GoodViewers = 50_000_000, FewViewers = 10_000, StaysFor = 0.5;

    // By tier, from D to S: the factor and the ceiling of a monthly payment, and the reach a sponsor wants.
    private static readonly (double Factor, int Ceiling, int Reach)[] Tiers = { (6, 6_000, 0), (7, 12_000, 25), (8, 22_000, 45), (10, 33_000, 65), (13, 50_000, 80) };

    // One day

    /// <summary>Everything about sponsors for today, once. Only on the main thread.</summary>
    private static void Settle()
    {
        if (_open is not { } book || GlobalValues.DataTeam is not { } club) return;
        if (book.Club == club.Id && book.Counted == Today)
        {
            book.Rests = false; // Off and on again within a day, so nothing was missed.
            return;
        }
        var rested = book.Rests || book.Club != club.Id || Today - book.Counted is > 1 or < 0;
        var passed = MonthOf(Date(Today - 1));
        if (!rested) book.DaysOn[passed] = book.DaysOn.GetValueOrDefault(passed) + 1;

        var sponsors = club.GetSponsors().Snapshot().Where(s => s != null).ToList();
        if (book.Club != club.Id) TakeOver(book, club); // It was off during the move, or our file is older than the game's.
        foreach (var gone in book.Sponsors.Keys.Where(id => !sponsors.Exists(s => s.Id == id)).ToList()) book.Sponsors.Remove(gone);
        if (rested) Resume(book);
        book.Rests = false;
        CountEvents(book, club, counts: !rested);
        if (rested || book.Fans.Count == 0) StartFans(book);
        else if (Date(Today).Day == 1) CountMonth(book, club);

        var bases = Bases(club, sponsors);
        if (rested) KeepDeals(book, club, sponsors);
        foreach (var sponsor in sponsors.Where(s => !book.Sponsors.ContainsKey(s.Id)))
        {
            var deal = NewDeal(SponsorDeal.Safe, Long);
            book.Sponsors.Add(sponsor.Id, deal);
            deal.Offered = GoalsFor(club, sponsor);
            AskSigning(sponsor, deal, bases[sponsor.Id]);
        }

        if (!rested && Date(Today).Day == PayDay) PayAll(book, club, sponsors, bases);
        foreach (var sponsor in sponsors) Look(book, club, sponsor, book.Sponsors[sponsor.Id], bases[sponsor.Id]);
        if (!rested && Date(Today) is { Month: 1, Day: 2 }) PayAudience(book, club);
        if (!rested) CheckRescue(book, club, bases);
        book.Extras.RemoveAll(e => e.Day <= Today - 365);
        foreach (var old in book.DaysOn.Keys.Where(month => month / 100 < Date(Today).Year - 1).ToList()) book.DaysOn.Remove(old);
        book.Counted = Today;
    }

    /// <summary>Sponsors that were there before the option, or before you came, get a Safe deal without a question.</summary>
    private static void KeepDeals(Book book, DataTeam club, List<DataSponsor> sponsors)
    {
        foreach (var sponsor in sponsors.Where(s => !book.Sponsors.ContainsKey(s.Id)))
        {
            var deal = NewDeal(SponsorDeal.Safe, Long);
            deal.Offered = GoalsFor(club, sponsor);
            deal.Goals = Fit(deal.Offered, deal.Deal, Long);
            book.Sponsors.Add(sponsor.Id, deal);
        }
    }

    // Another club

    /// <summary>
    /// Right after a move, on a day that was settled for the old club. The next day is then an ordinary one, so no payday is missed and none comes
    /// twice. While it is off, <see cref="Settle"/> notices the other club once it is on again.
    /// </summary>
    internal static void ChangeClub(DataTeam old, DataTeam club)
    {
        Change(book =>
        {
            if (book.Club != old.Id) return;
            if (book.Rescue is { Answer: RescueAnswer.Advance } plan) TakeBack(plan, old);
            TakeOver(book, club);
            // They were asked for the old club, and a yes would sign them for the new one.
            foreach (var sponsor in DataSponsors.List.Cast<Il2CppSystem.Collections.Generic.List<DataSponsor>>().Snapshot())
                if (sponsor is { Status: SponsorStatus.AwaitingResponse }) sponsor.Status = SponsorStatus.Available;
            KeepDeals(book, club, club.GetSponsors().Snapshot().Where(s => s != null).ToList());
        });
        SponsorsPage.Renew();
        FansPage.Renew();
    }

    /// <summary>What belongs to the club before ends here. Fans are kept for every club, so the new one brings its own.</summary>
    private static void TakeOver(Book book, DataTeam club)
    {
        book.Sponsors.Clear();
        book.Extras.Clear();
        book.DaysOn.Clear();
        book.History = book.Fans.GetValueOrDefault(club.Id)?.Curve() ?? new();
        // The plan stays as a date, so that a move doesn't bring the next one sooner.
        if (book.Rescue is { } plan && (plan.Runs || plan.Answer == RescueAnswer.None)) plan.Answer = RescueAnswer.Ended;
        (book.Club, book.Since) = (club.Id, book.Club == "" ? 0 : Today);
    }

    private static int MonthOf(DateTime date) => date.Year * 100 + date.Month;

    /// <summary>From 0 to 1, for how much of these months it was on.</summary>
    private static double PartOn(Book book, DateTime from, int months) => Math.Clamp(
        Enumerable.Range(0, months).Sum(i => book.DaysOn.GetValueOrDefault(MonthOf(from.AddMonths(i)))) / (from.AddMonths(months) - from).TotalDays, 0, 1);

    /// <summary>The deals stood still while it was off, so their dates move by as many days.</summary>
    private static void Resume(Book book)
    {
        var days = book.Counted == 0 ? 0 : Math.Max(0, Today - book.Counted);
        foreach (var deal in book.Sponsors.Values)
        {
            (deal.Start, deal.End, deal.Best) = (deal.Start + days, deal.End + days, 0);
            if (deal.Until > 0) deal.Until += days;
        }
        if (book.Rescue is { } plan) plan.Until += days;
    }

    private static Contract NewDeal(SponsorDeal deal, int months) => new()
    {
        Deal = deal, Start = Today, End = Day(Date(Today).AddMonths(months)), Expected = SixMonths(GlobalValues.DataTeam) ?? 0
    };

    private static void Look(Book book, DataTeam club, DataSponsor sponsor, Contract deal, int sum)
    {
        for (var i = 0; i < deal.Goals.Count; i++)
            if (deal.Goals[i] is { Done: false } goal && IsMet(goal, deal, club)) Reward(book, club, sponsor, deal, i, sum);
        if (deal.Asks == SponsorQuestion.Signing && Today > deal.Until) Close(deal); // It stays Safe for 12 months.
        if (deal.Asks == SponsorQuestion.None && !deal.Told && Today >= Day(Date(deal.End).AddMonths(-1)))
        {
            deal.Told = true;
            // Both have to be known. Without a history nobody is disappointed.
            deal.Leaves = deal.Expected > 0 && SixMonths(club) is { } viewers && viewers < deal.Expected * StaysFor;
            deal.Offered = GoalsFor(club, sponsor);
            AskRenewal(sponsor, deal, sum);
        }
        if (Today < deal.End) return;

        // A reward that waits stays claimable. The game holds the day for it, so this is a matter of a day.
        if (deal.Leaves && sponsor.HasCompletedQuests()) return;
        if (deal.Leaves)
        {
            book.Sponsors.Remove(sponsor.Id);
            SponsorsEventEngine.Instance.FireSponsor(sponsor);
            TellGone(sponsor);
            return;
        }
        var (next, paid) = (deal.Next ?? new() { Deal = SponsorDeal.Safe, Months = Long, Goals = Fit(deal.Offered, SponsorDeal.Safe, Long) }, deal.Paid);
        var fresh = NewDeal(next.Deal, next.Months);
        (fresh.Goals, fresh.Paid) = (next.Goals, paid);
        book.Sponsors[sponsor.Id] = fresh;
    }

    private static void Close(Contract deal)
    {
        if (deal.Asks == SponsorQuestion.Signing && deal.Goals.Count == 0) deal.Goals = Fit(deal.Offered, deal.Deal, Long);
        deal.Asks = SponsorQuestion.None;
    }

    /// <summary>An answer from the email or the Sponsors page. False if there is nothing left to answer.</summary>
    internal static bool Choose(string sponsor, int letter, SponsorDeal kind, int months, bool leaves = false)
    {
        var done = false;
        Change(book =>
        {
            if (book.Sponsors.GetValueOrDefault(sponsor) is not { Asks: not SponsorQuestion.None } deal || deal.Letter != letter) return;
            var goals = Fit(deal.Offered, kind, months);
            if (deal.Asks == SponsorQuestion.Signing) (deal.Deal, deal.End, deal.Goals) = (kind, Day(Date(deal.Start).AddMonths(months)), goals);
            else if (leaves) deal.Leaves = true;
            else deal.Next = new() { Deal = kind, Months = months, Goals = goals };
            deal.Asks = SponsorQuestion.None;
            done = true;
        });
        EmailCards.Refresh();
        SponsorsPage.Renew();
        return done;
    }

    // Money

    private static void PayAll(Book book, DataTeam club, List<DataSponsor> sponsors, Dictionary<string, int> bases)
    {
        var month = MonthOf(Date(Today));
        // After a day without Quality. Rewards for goals are bookings of the same type, so the text decides.
        var gamePaid = DataFinances.Club.Transactions.Snapshot().Any(t => t.TypeTransaction == FinanceType.SPONSOR && Day(LoanWatch.DateOf(t.Date)) == Today
            && t.Description == CreatorDataEmails.Emails.SponsorshipRevenue);
        var paid = new List<(DataSponsor Sponsor, int Sum)>();
        foreach (var sponsor in sponsors)
        {
            var (deal, sum) = (book.Sponsors[sponsor.Id], bases[sponsor.Id]);
            if (deal.Paid == month) continue;
            deal.Paid = month;
            if (gamePaid && sponsor.HasAllCompletedQuests()) continue;
            var wanted = Rounded(sum * Share(deal, club));
            var extra = Math.Min(Math.Max(0, wanted - sum), Room(book, club));
            deal.Best = 0;
            var all = Math.Min(wanted, sum) + extra;
            if (!Pay(all, T($"Sponsor income from {sponsor.Name}"), $"[QP:sponsor:{sponsor.Id}:{month}]")) continue;
            if (extra > 0) book.Extras.Add(new() { Day = Today, Sum = extra });
            paid.Add((sponsor, all));
        }
        if (paid.Count > 0) TellPaid(paid);
    }

    /// <summary>What a deal pays this month, as a part of the sponsor's base.</summary>
    private static double Share(Contract deal, DataTeam club)
    {
        switch (deal.Deal)
        {
            case SponsorDeal.Audience:
                var viewers = SixMonths(club);
                if (deal.Expected <= 0) deal.Expected = viewers ?? 0;
                return 0.75 + 0.25 * (deal.Expected > 0 && viewers is { } now ? Math.Min(2, now / deal.Expected) : 1);
            case SponsorDeal.Results: return 0.6 + 0.8 * deal.Best;
            default: return 1;
        }
    }

    /// <summary>
    /// One booking in the game's books, once for each tag. The books are asked first: the game writes its file before ours, so after a crash they can
    /// know more than we do. Below zero the club pays.
    /// </summary>
    private static bool Pay(int sum, string text, string tag, FinanceType type = FinanceType.SPONSOR)
    {
        if (sum == 0 || PlusContracts.IsBooked(tag)) return false;
        FinancesEventEngine.Instance.FinanceOperation(sum, type,$"{text} {tag}", DataFinances.Club);
        if (PlusContracts.IsBooked(tag)) return true;
        Plugin.Logger.LogError($"A payment could not be booked. {tag}");
        return false;
    }

    private static int Rounded(double sum) => (int)Math.Round(sum / 100) * 100;

    /// <summary>What each sponsor pays in a month on a Safe deal: a part for its tier, and a quarter of the bonus the club gave up for the best four.</summary>
    private static Dictionary<string, int> Bases(DataTeam club, IEnumerable<DataSponsor> sponsors)
    {
        var place = Place(club);
        var (root, moved) = (Math.Sqrt(Fans(club)), HalfOfBonus(club));
        return sponsors.OrderByDescending(s => (int)s.Tier).ThenBy(s => s.Id, StringComparer.Ordinal).Select((s, i) =>
        {
            var tier = Tiers[(int)s.Tier];
            var share = i >= 4 ? 0 : s.Tier == Tier.D && place <= 20 || s.Tier == Tier.C && place <= 10 ? 0.125 : 0.25;
            return (s.Id, Sum: Rounded(Math.Min(tier.Factor * root, tier.Ceiling) + share * moved));
        }).ToDictionary(s => s.Id, s => s.Sum);
    }

    private static int Place(DataTeam club) => TeamPage.PlaceOf(club) is > 0 and var place ? place : 200;

    private static double HalfOfBonus(DataTeam club)
    {
        var money = FinancesEventEngine.Instance;
        return FinancesEventEngine.ComputeMonthlyBonus(money._monthlyBonusRange, money._monthlyPopularityMultiplier, club.Rating, club.PRRating, 0f) / 2.0;
    }

    /// <summary>What goal bonuses and deals above 100% may still pay. All of them share it.</summary>
    private static int Room(Book book, DataTeam club)
    {
        var income = DataFinances.Club.Transactions.Snapshot().Where(t => t.Amount > 0 && Day(LoanWatch.DateOf(t.Date)) > Today - 365
            && t.TypeTransaction is not (FinanceType.TRANSFER or FinanceType.LOAN or FinanceType.CREDIT or FinanceType.ACADEMY_TRANSFER or FinanceType.WAGE)
            && !IsAdvance(t)).Sum(t => (long)t.Amount);
        // A young career has no year of books yet.
        var regular = 12 * (HalfOfBonus(club) + Bases(club, club.GetSponsors().Snapshot().Where(s => s != null)).Values.Sum());
        return (int)Math.Max(0, Limit * Math.Max(income, regular) - book.Extras.Where(e => e.Day > Today - 365).Sum(e => (long)e.Sum));
    }

    // Goals

    // Search selects the same sponsor again for every letter. Only the two long lists can be reused.
    private sealed class GoalPool
    {
        internal readonly int Day = Today;
        internal readonly string Club;
        internal readonly int Played;
        private List<DataPlayer>? _players;
        private readonly Dictionary<string, bool> _countries = new();

        internal GoalPool(DataTeam club) => (Club, Played) = (club.Id, Finished(365).Count(t => Took(t, club)));

        internal bool Enough(string country)
        {
            const int enough = 10;
            if (_countries.TryGetValue(country, out var found)) return found;
            _players ??= DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot();
            return _countries[country] = _players.Where(p => !p.Retired && p.Country == country).Take(enough).Count() == enough;
        }
    }

    /// <summary>The goals of a contract for 12 months: events, your best-known player, and a player from the sponsor's country if there are enough of them.</summary>
    private static List<Goal> GoalsFor(DataTeam club, DataSponsor sponsor, GoalPool? pool = null)
    {
        pool ??= new(club);
        var goals = new List<Goal> { new() { Kind = SponsorGoal.Events, Target = Math.Clamp((int)Math.Round(pool.Played * 0.8), 6, 12) } };
        if (club.GetMainSquadPlayers().Snapshot().Where(p => p.Contract is { IsContract: true } && !ContractEngine.IsOnLoan(p)).OrderByDescending(p => p.PrRating).FirstOrDefault() is { } star)
            goals.Add(new() { Kind = SponsorGoal.Keep, Who = star.Id });
        if (!string.IsNullOrEmpty(sponsor.Country) && pool.Enough(sponsor.Country))
            goals.Add(new() { Kind = SponsorGoal.Country, Who = sponsor.Country });
        return goals;
    }

    private static List<Goal> Fit(List<Goal> offered, SponsorDeal deal, int months)
    {
        var goals = offered.Select(g => new Goal { Kind = g.Kind, Who = g.Who, Target = g.Kind == SponsorGoal.Events ? (int)Math.Ceiling(g.Target * months / (double)Long) : g.Target }).ToList();
        if (deal != SponsorDeal.Results) return goals;
        if (goals.Count > 2) goals.RemoveAt(2); // Never more than three.
        goals.Add(new() { Kind = SponsorGoal.Places, Target = months == Long ? 2 : 1 });
        return goals;
    }

    /// <summary>Events and places count as soon as they are reached. Who is at the club counts on the last day.</summary>
    private static bool IsMet(Goal goal, Contract deal, DataTeam club) => goal.Kind switch
    {
        SponsorGoal.Events => deal.Events >= goal.Target,
        SponsorGoal.Places => deal.TopFours >= goal.Target,
        _ => Today >= deal.End && IsHere(goal, club)
    };

    /// <summary>For a goal about who is at the club, whether that is so today.</summary>
    private static bool IsHere(Goal goal, DataTeam club) => goal.Kind == SponsorGoal.Keep
        ? DataPlayers.Get(goal.Who) is { Retired: false } player && player.TeamId == club.Id
        : club.GetMainSquadPlayers().Snapshot().Any(p => p.Country == goal.Who);

    private static int BonusOf(int sum, int months) => Rounded(sum * GoalShare * months / Long);

    private static int GoalBonus(int sum, Contract deal) => BonusOf(sum, deal.End - deal.Start > 270 ? Long : Short);

    private static void Reward(Book book, DataTeam club, DataSponsor sponsor, Contract deal, int index, int sum)
    {
        var goal = deal.Goals[index];
        goal.Done = true;
        var bonus = Math.Min(GoalBonus(sum, deal), Room(book, club));
        var tag = $"[QP:goal:{sponsor.Id}:{deal.Start}:{index}]";
        if (bonus > 0 ? !Pay(bonus, T($"Sponsor goal of {sponsor.Name}"), tag) : PlusContracts.IsBooked(tag)) return;
        if (bonus > 0) book.Extras.Add(new() { Day = Today, Sum = bonus });
        TellGoal(sponsor, goal, bonus);
    }

    private static List<DataTournament> Finished(int days) => DataTournaments.GetByDateRange(new(Date(Today - days).Ticks), new(Date(Today + 1).Ticks), null).Snapshot()
        .Where(t => t is { State: TournamentState.Finished }).ToList();

    private static int? PlaceIn(DataTournament tournament, DataTeam club) => tournament.FinalList.Snapshot().FirstOrDefault(f => f?.TeamId == club.Id)?.Place;

    private static bool Took(DataTournament tournament, DataTeam club) => PlaceIn(tournament, club) != null || tournament.TeamsStats?.ContainsKey(club.Id) == true;

    /// <summary>Some tournaments end a little after their last day, so this looks back further and counts each one once.</summary>
    private static void CountEvents(Book book, DataTeam club, bool counts)
    {
        var finished = Finished(90);
        foreach (var tournament in finished.Where(t => book.Events.Add(t.Id) && counts))
        {
            Cheer(tournament, club);
            if (club.GetAcademyTeam() is { } academy) Cheer(tournament, academy);
            if (!Took(tournament, club)) continue;
            var place = PlaceIn(tournament, club) ?? 0;
            var worth = Worth(place);
            foreach (var deal in book.Sponsors.Values)
            {
                deal.Events++;
                if (place is >= 1 and <= 4) deal.TopFours++;
                deal.Best = Math.Max(deal.Best, worth);
            }
        }
        book.Events.IntersectWith(finished.Select(t => t.Id));
    }

    private static double Worth(int place) => place switch { 1 => 1, 2 => 0.75, 3 or 4 => 0.5, >= 5 and <= 8 => 0.25, _ => 0 };

    // Reach

    private static (int Day, string Club, double? Viewers) _viewers;

    /// <summary>The viewers of six months, worked out from fewer days early in a career, or null while there are too few.</summary>
    private static double? SixMonths(DataTeam club)
    {
        if (_viewers.Day == Today && _viewers.Club == club.Id) return _viewers.Viewers;
        var days = Math.Min(HalfYear, Today - (int)(GlobalValues.StartGameDate.Ticks / TimeSpan.TicksPerDay));
        double? viewers = days < FewestDays ? null : MatchStorage.GetByDateRange(new(Date(Today - days).Ticks), new(Date(Today + 1).Ticks - 1), null).Snapshot()
            .Where(m => m.Team1Id == club.Id || m.Team2Id == club.Id).Sum(m => (double)m.ViewersTotal) * HalfYear / days;
        _viewers = (Today, club.Id, viewers);
        return viewers;
    }

    /// <summary>From 0 to 100. Fans and viewers count 30% each, the three best-known players 25% and the rating 15%.</summary>
    private static SponsorReach ReachOf(DataTeam club)
    {
        var fame = club.GetMainSquadPlayers().Snapshot().Select(p => (double)p.PrRating).OrderByDescending(p => p).Take(3).DefaultIfEmpty().Average();
        var seen = SixMonths(club) is { } viewers ? Math.Min(100, 100 * Math.Log(1 + viewers / FewViewers) / Math.Log(1 + GoodViewers / FewViewers)) : fame;
        var fans = Math.Clamp(100 * Math.Log(Math.Max(1, Fans(club)) / 2_000) / Math.Log(MostFans / 2_000), 0, 100);
        return new(0.3 * fans, 0.3 * seen, 0.25 * fame, 0.15 * Math.Clamp(club.Rating * 5.0, 0, 100));
    }

    private static bool IsReached(DataSponsor sponsor) => ReachOf(GlobalValues.DataTeam).Total >= Tiers[(int)sponsor.Tier].Reach;

    /// <summary>
    /// Whether a sponsor says yes today. The luck and the help of your event manager are the game's, but the draw is the same however often it is
    /// asked. It must only decide.
    /// </summary>
    private static bool Wants(DataSponsor sponsor)
    {
        if (!IsReached(sponsor)) return false;
        var skill = DataStaffs.GetMyStaffByRole(StaffRole.EventManager)?.GetAttributeLevel(AttributeType.Eventorganization) ?? 0;
        var draw = (uint)PersonCharacter.Seed(GlobalValues.WorldSeed ^ Today, sponsor.Id) % 1000 / 1000.0;
        return draw >= 0.4 - skill / 50.0;
    }
}
