using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib.TestTools;

/// <summary>Puts the game in a situation Quality can change, and returns what came of it. Used by both the commands and the tests.</summary>
internal static class Experiments
{
    internal enum Reply { No, Haggling, Yes }

    internal static IEnumerable<DataPlayer> Players() => DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
        .Where(p => !string.IsNullOrEmpty(p.TeamId) && p.TeamId != GlobalValues.TeamId && p.TeamId != GlobalValues.DataTeam.GetAcademyTeam()?.Id)
        .OrderBy(_ => Random.Shared.Next());

    internal static IEnumerable<DataUser> Staff() => DataStaffs.List.Cast<Il2CppSystem.Collections.Generic.List<DataStaff>>().Snapshot()
        .Where(p => !string.IsNullOrEmpty(p.TeamId) && p.TeamId != GlobalValues.TeamId).OrderBy(_ => Random.Shared.Next());

    internal static IEnumerable<DataTeam> Rivals() => Players().Select(p => p.TeamId).Distinct().Select(id => DataTeams.Get(id)).Where(t => t?.MainSquad?.Count >= 5);

    internal static ContractOffer? Newest(Il2CppSystem.Collections.Generic.List<ContractOffer> offers) => offers.Snapshot().LastOrDefault();

    /// <summary>Plays best-of-threes against the best and the weakest other teams without saving them, and counts wins from the rounds on each map.</summary>
    internal static int Wins(DataTeam team, int matches)
    {
        var wins = 0;
        // Mostly the best, and a few of the weakest, so that any team would normally win some and lose some.
        var rivals = Rivals().Where(t => t.Id != team.Id).OrderByDescending(t => t.ERS).ToList();
        foreach (var (rival, i) in Opponents(rivals, matches).Select((t, i) => (t, i)))
        {
            var first = i % 2 == 0; // Half as the first team and half as the second.
            var match = new DataMatch { Team1Id = first ? team.Id : rival.Id, Team2Id = first ? rival.Id : team.Id, SeriesType = SeriesType.Bo3, Date = GlobalValues.CurrentDate };
            var maps = MatchesEngine.Instance.GenerateSeriesMaps(match, MatchesEngine.ResolveSeries(match), 0).Snapshot();
            var won = maps.Count(map => map.GetTeamScore(team.Id) > map.GetTeamScore(rival.Id));
            if (won > maps.Count - won) wins++;
        }
        return wins;
    }

    internal static IEnumerable<DataTeam> Opponents(List<DataTeam> rivals, int matches) =>
        rivals.Take(matches - 4).Concat(rivals.TakeLast(Math.Min(4, matches)));

    /// <summary>Bids for people at other clubs and has the clubs answer at once.</summary>
    internal static List<Reply> Bids(int fee, int count, bool loan = false, bool staff = false) => Offers(count, staff, person =>
    {
        ContractEngine.Instance.CreateTransferOffer(person, loan ? TypeContract.LOAN : TypeContract.FULLTIME, loan ? 6 : 0, fee, GlobalValues.CurrentDate.AddDays(3), false);
        return Newest(DataOffers.TransferOffers);
    }, ContractEngine.Instance.CreateSigningTransferEmail);

    /// <summary>Offers people a contract and has them answer at once.</summary>
    internal static List<Reply> Terms(int wage, int months, int count, bool staff = false) => Offers(count, staff, person =>
    {
        ContractEngine.Instance.CreateContractOffer(person, TypeContract.FULLTIME, months, 1, wage, GlobalValues.CurrentDate.AddDays(3), 0, 0, 0, 0, false);
        return Newest(DataOffers.ContractOffers);
    }, ContractEngine.Instance.CreateSigningContractEmail);

    private static List<Reply> Offers(int count, bool staff, Func<DataUser, ContractOffer?> make, Action<ContractOffer> answer)
    {
        var replies = new List<Reply>();
        foreach (var person in (staff ? Staff() : Players()).Take(count).ToList())
        {
            var offer = make(person);
            if (offer?.UserId != person.Id) continue; // Someone the game doesn't let anyone make an offer for, such as after a recent move.
            answer(offer);
            // A refusal closes the offer, and haggling names a price. The score is no use here, because the library raises it.
            replies.Add(!offer._isActiveNegolations ? Reply.No : offer.CounterOffer > 0 ? Reply.Haggling : Reply.Yes);
        }
        return replies;
    }

    /// <summary>A club bids for each of your players and you ask this price. Returns how many were asked and how many clubs paid.</summary>
    internal static (int Asked, int Sold) Sell(int price, int count, bool loan = false)
    {
        var (type, months) = loan ? (TypeContract.LOAN, 6) : (TypeContract.FULLTIME, 0);
        int asked = 0, sold = 0;
        var buyers = Rivals().Take(40).ToList(); // Some clubs aren't allowed to bid, such as those that wouldn't use the player.
        foreach (var player in GlobalValues.DataTeam.GetAllPlayers().Snapshot().Take(count))
        {
            var bid = buyers.Select(buyer =>
            {
                ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, 50_000, 12, type, months, GlobalValues.CurrentDate.AddDays(5), BuyerUrgency.Low, 1000);
                return DataOffers.TransferOffers.Snapshot().LastOrDefault(o => o.UserId == player.Id);
            }).FirstOrDefault(offer => offer != null);
            if (bid == null) continue;
            var before = Deals(player); // Such as a renewal.
            ContractEngine.Instance.SendUserCounterTransferOfferAsSeller(bid, price, GlobalValues.CurrentDate.AddDays(5), type, months);
            OfferResponseEngine.CreateAIResponseToUserCounterEmail(ContractEngine.Instance, DataOffers.TransferOffers.Snapshot().Last(o => o.UserId == player.Id));
            asked++;
            if (Deals(player) > before) sold++;
        }
        return (asked, sold);

        static int Deals(DataPlayer player) => DataOffers.ContractTransfers.Snapshot().Count(o => o.UserId == player.Id);
    }

    /// <summary>Has the most demanding sponsors turn the club down for its rating, and counts those that signed anyway.</summary>
    internal static int AskSponsors(int count)
    {
        var sponsors = DataSponsors.List.Cast<Il2CppSystem.Collections.Generic.List<DataSponsor>>().Snapshot()
            .Where(s => s.Status == SponsorStatus.Available).OrderByDescending(s => (int)s.Tier).Take(count).ToList();
        foreach (var sponsor in sponsors) SponsorsEventEngine.Instance.UnavailableSponsor(sponsor, ReasonForRefusal.minRating);
        return sponsors.Count(s => SponsorsEventEngine.Instance.IsMySponsor(s));
    }

    /// <summary>Gives everyone at the club a certain chance of an injury, and counts who got one.</summary>
    internal static int Injuries()
    {
        var certain = new UserEventEngine.EventChance { MinDailyChance = 1, MaxDailyChance = 1, MaxPerYear = 1000 };
        return GlobalValues.DataTeam.GetAllMembers().Snapshot().Count(m => UserEventEngine.TryStartUserClubSpell(m, certain, certain));
    }

    /// <summary>Lowers everyone's morale by one step, and counts whose dropped.</summary>
    internal static int Sadden()
    {
        var members = GlobalValues.DataTeam.GetAllMembers().Snapshot().Where(m => m.MentalStatus != null).ToList();
        var before = members.Select(m => m.MentalStatus.CurrentStatus).ToList();
        foreach (var member in members) member.MentalStatus.ShiftStatus(-1, MentalChangeReason.MoraleRecovery);
        return members.Where((m, i) => m.MentalStatus.CurrentStatus != before[i]).Count();
    }

    /// <summary>Makes your players ambitious, underpaid, benched and disloyal, then counts the complaints.</summary>
    internal static (int Raises, int Bench, int Leave) Unrest()
    {
        var today = GlobalValues.CurrentDate;
        var team = GlobalValues.DataTeam;
        var players = team.GetAllPlayers().Snapshot().Where(p => p.Contract?.Wage != null).ToList();
        team.LastTeamWageDemandDate = default;
        Career.MaxPlayers(team);
        foreach (var player in players)
        {
            player.Contract.Wage.CurrentValue = 1;
            player.Contract.StartDate = today.AddMonths(-12);
            player.Contract.EndDate = today.AddMonths(6);
            player.BenchRestlessnessWeeks = player.Age < 22 ? 3 : 4; // The game complains in exactly these weeks.
            player.WageDemandPending = false;
            player.WageDemandCooldownStart = default;
        }
        int raises = 0, bench = 0;
        Il2CppSystem.Func<float> always = (Func<float>)(() => 0f);
        TransferTriggerEngine.CheckWageDemands(today, team, (Action<DataPlayer, int, int>)((_, _, _) => raises++));
        TransferTriggerEngine.CheckBenchSitting(today, team, (Action<DataPlayer>)(_ => bench++), (Action<DataPlayer>)(_ => bench++));
        foreach (var player in players) player.Attributes.SetValue(AttributeType.Loyalty, 1, false, false);
        return (raises, bench, players.Count(p => TransferTriggerEngine.CheckTransferRequest(p, today, always) != TransferRequestReason.None));
    }

    /// <summary>Ruins the main team's form, morale, fitness and cohesion.</summary>
    internal static void SpoilCondition()
    {
        var players = GlobalValues.DataTeam.GetAllPlayers().Snapshot();
        foreach (var player in players)
        {
            player.Form = 20;
            player.MentalStatus._currentStatus = MentalStatusType.Burnout;
            player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Vacation;
            player.Country = new[] { "Japan", "Brazil", "Finland", "Turkey", "Mongolia" }[players.IndexOf(player) % 5];
            player.JoinDate = GlobalValues.CurrentDate; // People understand each other better the longer they are together.
        }
    }

    internal static float Cohesion() => LanguageCohesion.Calculate(GlobalValues.DataTeam.GetMainSquadPlayers().Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataPlayer>>());

    /// <summary>Of 200 players at other clubs: whose top skills the scout can't show, and who is missing from the scouting list.</summary>
    internal static (int SkillsHidden, int Missing) Hidden()
    {
        var players = Players().Take(200).ToList();
        return (players.Count(p => ScoutAttributeGate.For(p).IsHidden(19.9f)), players.Count(p => ScoutingVisibility.IsHiddenFromScout(p, GlobalValues.TeamId, 0, "")));
    }

    /// <summary>Puts the best basecamp and mouse in the cart and buys them if the game allows it. Returns the bill, what was paid, and whether they arrived.</summary>
    internal static (int Bill, int Paid, bool Bought) Shopping()
    {
        var items = new[] { TypeShopItem.BOOTCAMP, TypeShopItem.MOUSE }.Select(t => DataShopItems.GetBestOf(t)).ToList();
        foreach (var item in items) DataShopItems.AddToCart(item);
        var (bill, before) = (DataShopItems.GetCartTotal(), DataFinances.Get(BudgetType.OPERATIONAL));
        if (DataShopItems.CanAffordCart()) ShopEngine.Instance.BuyBucket();
        DataShopItems.ClearCart();
        return (bill, before - DataFinances.Get(BudgetType.OPERATIONAL), items.All(i => DataShopItems.Owned.Contains(i)));
    }

    /// <summary>Gives the club an academy with five free agents if it has none.</summary>
    internal static DataTeam Academy()
    {
        var team = GlobalValues.DataTeam.GetAcademyTeam();
        // The game's own window doesn't allow an academy without a Nick, and emails to its players need one.
        if (team == null) FinancesEventEngine.Instance.CreateOwnAcademy(team = new DataTeam { Name = "Test Academy", Nick = "Test Academy", Description = "" });
        foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
                     .Where(p => string.IsNullOrEmpty(p.TeamId)).Take(Math.Max(0, 5 - team.MainSquad.Count))) team.AddUser(player);
        return team;
    }
}
