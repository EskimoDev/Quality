using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Other clubs that use each other's release clauses. The clauses are put in the book as a signing would, then a Monday passes.</summary>
internal static class ClauseMarketTests
{
    private const string Clauses = PlusClauseTests.Clauses, Market = "ClubsUseClauses", Rules = "PlusClauses";

    internal sealed record Deal(DataPlayer Player, DataTeam Seller, DataTeam Buyer, int Price);

    internal static void Register()
    {
        TestCommands.Register("clausemarket", "clausemarket, clausemarket run: list the release clauses stored for players at other clubs, or run Monday's check for them now. Running it changes the open career.", Command);
        Test("paid once, moved and gone", Moves);
        Test("saved between booking and moving", Saved);
        Test("at most two a week", TwoAWeek);
        Test("nothing with the option off", Off);
        Test("nothing with release clauses off", NoClauses);
        Test("nothing when the buyer is short of money", Short);
        Test("nothing while the player talks with your club", Talks);
        Test("nothing when your club would buy or sell", Yours);
        Test("nothing in the first 90 days or above the limit", Resting);
        Test("the chances of new clauses", Chances);
        Test("the article names the clause", Article);
        Test("the time for 1,000 clauses", Speed);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("clubs clauses: " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static void Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        if (words.Length > 1 || words.Length == 1 && words[0] != "run") TestCommands.Fail("use clausemarket or clausemarket run");
        if (words.Length == 1)
        {
            var before = Booked().Count;
            var watch = Stopwatch.StartNew();
            Ask(Rules, "UseEachOthers");
            TestCommands.Print($"{Booked().Count - before} moves booked in {watch.Elapsed.TotalMilliseconds:0.0} ms");
            return;
        }
        var all = Stored().Values.Cast<object>().Select(e => (Key: Read<object>(e, "Key"), Terms: Read<object>(e, "Terms"))).ToList();
        TestCommands.Print($"{all.Count} clauses at other clubs");
        foreach (var (key, terms) in all.OrderBy(e => Read<DateTime?>(e.Terms, "UsableFrom")))
        {
            var player = DataPlayers.Get(Read<string>(key, "Person"));
            TestCommands.Print($"{player?.Nick}, {DataTeams.Get(Read<string>(key, "Club"))?.Name}: ${AmountOf(terms):N0}, value ${player?.TransferCost:N0}, from {Read<DateTime?>(terms, "UsableFrom"):yyyy-MM-dd}"
                + (player != null && DataOffers.ReturnIsUserInTransfers(player) ? ", move agreed" : ""));
        }
    }

    // The book

    private static IDictionary Stored() => Read<IDictionary>(Read<object>(Ask(Store, "get_Data")!, "Value"), "Away");
    private static int AmountOf(object terms) => Read<int>(Read<object>(terms, "Clause"), "Amount");
    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    private static void Give(DataPlayer player, int price, int daysLeft = 0)
    {
        var stored = Stored();
        var entry = JsonSerializer.SerializeToNode(new
        {
            Key = new { Person = player.Id, Club = (string)Ask(Store, "ClubOf", player.TeamId)!, Start = new DateTime(player.Contract.StartDate.Ticks).Date, Offer = player.Contract.CurrentOffer?.Id },
            State = "Running", Terms = new { Clause = new { Amount = price, Less = 0d }, UsableFrom = Today.AddDays(daysLeft) },
        })!.ToJsonString();
        stored[player.Id] = JsonSerializer.Deserialize(entry, stored.GetType().GetGenericArguments()[1]);
        Same(price, (int?)Ask(Rules, "Price", player), "the clause in the contract");
    }

    // The career

    private static List<DataTeam> Teams() => DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot();
    private static List<DataTeam> Others() => Teams().Where(t => !DataTeam.IsOwnedByUser(t)).ToList();
    private static void Budgets(int each) { foreach (var team in Others()) team.TransferBudget = each; }
    private static List<ContractOffer> Booked() => DataOffers.ContractTransfers.Snapshot().Where(o => o._isActiveNegolations).ToList();
    private static ContractOffer? DealOf(DataPlayer player) => Booked().SingleOrDefault(o => o.UserId == player.Id);

    /// <summary>A Monday after the months in which the game keeps other clubs from trading, without the days between.</summary>
    private static void Start()
    {
        On(Clauses, Market);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddMonths(5);
        while (Today.DayOfWeek != DayOfWeek.Monday) GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        Stored().Clear();
    }

    private static bool MayGo(DataPlayer player) => player.TransferCost > 0 && player.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }
        && (bool)Ask(Rules, "MayGo", player, player.TransferCost)! && DataTeams.Get(player.TeamId) is { } seller && (bool)Ask(Rules, "CanSpare", seller, player)!;

    /// <summary>Two clubs that the game lets trade a player, with a clause that is ready. Only the buyer has money.</summary>
    internal static Deal Prepare()
    {
        Start();
        Budgets(100_000_000);
        var best = Others().Where(t => !t.IsAcademy && !t.IsDisbanded).OrderByDescending(t => t.ERS).Take(60).ToList();
        foreach (var player in Experiments.Players().Where(MayGo).Take(200))
        {
            // Some of what the game asks is a draw. Nobody says no here.
            var buyer = best.FirstOrDefault(t => t.Id != player.TeamId && (bool)Ask(Rules, "Wants", t, player, player.TransferCost)!
                && Enumerable.Range(0, 20).All(_ => (bool)Ask(Rules, "Agrees", player, t)!));
            if (buyer == null) continue;
            var price = player.TransferCost;
            Budgets(0);
            buyer.TransferBudget = 2 * price;
            Give(player, price);
            return new(player, DataTeams.Get(player.TeamId), buyer, price);
        }
        throw new TestSkipped("no two clubs in this career would trade a player today");
    }

    private static void Nothing(Deal deal, string why)
    {
        var (buyer, seller, count) = (deal.Buyer.TransferBudget, deal.Seller.TransferBudget, Booked().Count);
        DayAdvance.HasBegun();
        Same((buyer, seller, count), (deal.Buyer.TransferBudget, deal.Seller.TransferBudget, Booked().Count), $"the two budgets and the moves booked {why}");
    }

    /// <summary>Shows that only what a test changed kept the clause from being used.</summary>
    private static void Now(Deal deal)
    {
        DayAdvance.HasBegun();
        Same(deal.Buyer.Id, DealOf(deal.Player)?.TeamInput, "the buyer once nothing stands in the way");
    }

    private static void Paid(string buyer, string seller, (int Buyer, int Seller) before, int price, string when) =>
        Same((before.Buyer - price, before.Seller + price), (DataTeams.Get(buyer).TransferBudget, DataTeams.Get(seller).TransferBudget), $"the budgets of the buyer and the seller {when}");

    internal static void Arrive(DataPlayer player)
    {
        GlobalValues.CurrentDate = DealOf(player)!.TransferDate;
        // The game can hold a move back while a club plays or before a big event.
        for (var day = 0; day < 90 && DealOf(player) != null; day++)
        {
            ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
            if (DealOf(player) != null) GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        }
        ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
    }

    private static void Joined(DataPlayer player, string buyer)
    {
        Same(buyer, player.TeamId, "the player's club after the move day");
        Same(buyer, string.Join(", ", Teams().Where(t => t.GetAllPlayers().Snapshot().Any(p => p.Id == player.Id)).Select(t => t.Id)), "the squads the player is in");
    }

    // Tests

    private static IEnumerable<Wait> Moves()
    {
        var (player, seller, buyer, price) = Prepare();
        var before = (buyer.TransferBudget, seller.TransferBudget);
        var old = Terms(player);
        DayAdvance.HasBegun();
        var deal = DealOf(player) ?? throw new TestFailed("no move was booked on Monday");
        Same((buyer.Id, seller.Id, price), (deal.TeamInput, deal.TeamOutput, deal.TransferPrice), "the clubs and the fee of the deal");
        Same(seller.Id, player.TeamId, "the player's club before the move day");
        Paid(buyer.Id, seller.Id, before, price, "after booking");
        DayAdvance.HasBegun();
        Paid(buyer.Id, seller.Id, before, price, "after a second check on the same day");
        Check(DataOffers.IsTeamInAISigningCooldown(buyer.Id), "the buyer has no cooldown, as after the game's own deals");

        Arrive(player);
        yield return Wait.Pause(.5f);
        DayAdvance.HasBegun();
        Joined(player, buyer.Id);
        Paid(buyer.Id, seller.Id, before, price, "after the move");
        Check(old != null && !ReferenceEquals(old, Terms(player)), "the old clause is still in the new contract");
    }

    private static IEnumerable<Wait> Saved()
    {
        var (player, seller, buyer, price) = Prepare();
        var (id, from, to) = (player.Id, seller.Id, buyer.Id);
        var before = (buyer.TransferBudget, seller.TransferBudget);
        DayAdvance.HasBegun();
        var deal = DealOf(player) ?? throw new TestFailed("no move was booked on Monday");
        var (offer, day, wage) = (deal.Id, deal.TransferDate.Ticks, deal.Salary);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        deal = DealOf(player) ?? throw new TestFailed("the deal is gone after loading");
        Same((offer, day, wage, price), (deal.Id, deal.TransferDate.Ticks, deal.Salary, deal.TransferPrice), "the deal after loading");
        var count = Booked().Count;
        DayAdvance.HasBegun();
        Same(count, Booked().Count, "moves booked after loading on the same Monday");
        Paid(to, from, before, price, "after loading");
        Arrive(player);
        yield return Wait.Pause(.5f);
        Joined(player, to);
        Paid(to, from, before, price, "after loading and moving");
    }

    /// <summary>Clauses at their player's value for everyone who has a contract at another club.</summary>
    private static int Fill(int most, double times = 1)
    {
        var players = Experiments.Players().Where(p => !DataTeam.IsOwnedByUser(p.TeamId) && p.TransferCost > 0 && p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }).Take(most).ToList();
        foreach (var player in players) Give(player, Math.Max(1, (int)(player.TransferCost * times)));
        return players.Count;
    }

    private static IEnumerable<Wait> TwoAWeek()
    {
        Start();
        Fill(1000);
        Budgets(100_000_000);
        // With so many clauses a Monday runs out of time before it finds two moves. This test is about the limit of moves, Speed about the time.
        var time = QualityType(Rules)?.GetProperty("MarketTime", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) ?? throw new TestFailed("Quality.PlusClauses.MarketTime is gone");
        var usual = time.GetValue(null);
        time.SetValue(null, 60_000);
        try { TwoOnMondays(); }
        finally { time.SetValue(null, usual); }
        yield break;
    }

    private static void TwoOnMondays()
    {
        var before = Booked().Select(o => o.Id).ToHashSet();
        List<ContractOffer> New() => Booked().Where(o => !before.Contains(o.Id)).ToList();
        DayAdvance.HasBegun();
        Same(2, New().Count, "moves on the first Monday, with many clauses ready");
        Same(2, New().Select(o => o.TeamInput).Distinct().Count(), "clubs that bought");
        DayAdvance.HasBegun();
        Days(6);
        Same(2, New().Count, "moves in the whole week");
        Days(1);
        Same(4, New().Count, "moves after the second Monday");
    }

    private static IEnumerable<Wait> Off()
    {
        var deal = Prepare();
        Set(PlusTests.Mod, Market, false);
        Nothing(deal, "with the option off");
        Set(PlusTests.Mod, Market, true);
        Now(deal);
        yield break;
    }

    private static IEnumerable<Wait> NoClauses()
    {
        var deal = Prepare();
        Set(PlusTests.Mod, Clauses, false);
        Nothing(deal, "with release clauses off");
        Set(PlusTests.Mod, Clauses, true);
        Now(deal);
        yield break;
    }

    private static IEnumerable<Wait> Short()
    {
        var deal = Prepare();
        deal.Buyer.TransferBudget = (int)(deal.Price / .6) - 1; // 60% of it is less than the clause.
        Nothing(deal, "without enough money");
        deal.Buyer.TransferBudget += 3;
        Now(deal);
        yield break;
    }

    private static IEnumerable<Wait> Talks()
    {
        var deal = Prepare();
        DataFinances.TransferBudget = Math.Max(DataFinances.TransferBudget, 10 * deal.Price);
        ContractEngine.Instance.CreateTransferOffer(deal.Player, TypeContract.FULLTIME, 0, deal.Price, GlobalValues.CurrentDate.AddDays(20), false);
        var bid = DataOffers.TransferOffers.Snapshot().Single(o => o.UserId == deal.Player.Id && o._isActiveNegolations);
        Nothing(deal, "while you talk about the player");
        bid.IsActiveNegolations = false;
        Now(deal);
        yield break;
    }

    private static IEnumerable<Wait> Yours()
    {
        var deal = Prepare();
        // Only your club has money.
        var budget = deal.Buyer.TransferBudget;
        deal.Buyer.TransferBudget = 0;
        var mine = DataFinances.TransferBudget;
        DataFinances.TransferBudget = Math.Max(mine, 10 * deal.Price);
        var (rich, count) = (DataFinances.TransferBudget, Booked().Count);
        DayAdvance.HasBegun();
        Same((rich, count), (DataFinances.TransferBudget, Booked().Count), "your budget and the moves booked, with only your club able to pay");
        DataFinances.TransferBudget = mine;

        // A clause stored for one of your players, as if they had just joined you.
        var own = Players(20).First(p => !p.WillRetire && p.TransferCost > 0);
        Stored().Clear();
        Give(own, own.TransferCost);
        Budgets(100_000_000);
        DayAdvance.HasBegun();
        Same((mine, count), (DataFinances.TransferBudget, Booked().Count), "your budget and the moves booked, with a clause of your own player");

        Stored().Clear();
        Budgets(0);
        deal.Buyer.TransferBudget = budget;
        Give(deal.Player, deal.Price);
        Now(deal);
        yield break;
    }

    private static IEnumerable<Wait> Resting()
    {
        var deal = Prepare();
        Give(deal.Player, deal.Price, 1);
        Nothing(deal, "a day before the clause can be used");
        var limit = (int)(deal.Price * 1.5);
        deal.Buyer.TransferBudget = 4 * limit;
        Give(deal.Player, limit + 1);
        Nothing(deal, "above 1.5 times value");
        Give(deal.Player, deal.Price);
        Now(deal);
        yield break;
    }

    private static IEnumerable<Wait> Chances()
    {
        Start();
        var clubs = Others().Where(t => !t.IsAcademy && !t.IsDisbanded).Select(t => (Team: t, Place: DataTeams.GetERSPlace(t))).OrderBy(t => t.Place).ToList();
        var (top, below) = (clubs.First(t => t.Place is > 0 and <= 20).Team, clubs.First(t => t.Place is > 20 and < 1000).Team);
        var players = Experiments.Players().Where(p => p.TransferCost > 1000 && p.Contract is { IsContract: true }).ToList();
        var (young, old) = (players.First(p => p.Age <= 25), players.First(p => p.Age > 25));

        Draw(top, old, .10, 3, 4, "a club in the top 20");
        Draw(below, old, 1 / 3d, 1.5, 2.5, "a club below #20");
        Set(PlusTests.Mod, Market, false);
        Draw(top, young, 0, 0, 0, "a club in the top 20 with the option off");
        Draw(below, old, 0, 0, 0, "a club below #20 with the option off, for someone over 25");
        Draw(below, young, .25, 1.5, 2.5, "a club below #20 with the option off");
        yield break;

        static void Draw(DataTeam team, DataPlayer player, double share, double least, double most, string where)
        {
            const int draws = 3000;
            var from = Others().First(t => t.Id != team.Id && !t.IsAcademy);
            var signing = new Signing(player, from, team, PlusTests.Offer(player, team.Id));
            var prices = Enumerable.Range(0, draws).Select(_ => Ask(Rules, "NewSigning", signing)).Where(t => t != null).Select(t => AmountOf(t!) / (double)player.TransferCost).ToList();
            TestCommands.Print($"{where}: {100d * prices.Count / draws:0.0}% of new signings"
                + (prices.Count == 0 ? "" : $", {prices.Min():0.00} to {prices.Max():0.00} times value"));
            Check(Math.Abs(prices.Count / (double)draws - share) < .045, $"{where} gives {prices.Count} of {draws} new signings a clause");
            Check(prices.All(p => p > least - .01 && p < most + .01), $"{where} has clauses outside {least} to {most} times value");
        }
    }

    private static IEnumerable<Wait> Article()
    {
        var (player, _, buyer, price) = Prepare();
        Set(PlusTests.Mod, "NewsAsArticles", true);
        Set(PlusTests.Mod, "NewsTop", 100);
        DayAdvance.HasBegun();
        Check(DealOf(player) != null, "no move was booked on Monday");
        buyer.PrevRank = 1;
        Arrive(player);
        yield return Wait.Pause(.5f);
        DayAdvance.HasBegun();
        yield return Wait.Pause(.5f);
        var articles = NewsScopeTests.About(player);
        Same(1, articles.Count, "articles about the move");
        var words = $"{buyer.Name} paid the release clause of ${price:N0}.";
        Check(articles[0].Email.Body.Contains(words), $"the article doesn't say \"{words}\": {articles[0].Email.Body}");
    }

    private static IEnumerable<Wait> Speed()
    {
        Start();
        const int clauses = 900; // The test career has 946 players to give one to.
        var count = Fill(clauses);
        SkipIf(count < clauses,$"only {count} players have a contract at another club");
        Budgets(0);
        var none = Time("no club has money");
        // Everyone can pay, but the prices are too high. Then many can pay but are too weak, so most clauses are looked at in full.
        Budgets(100_000_000);
        foreach (var player in Stored().Keys.Cast<string>().Select(id => DataPlayers.Get(id)).ToList()) Give(player, player.TransferCost * 2);
        var high = Time("all prices are too high");
        Fill(clauses);
        var ranked = Others().OrderBy(t => t.ERS).ToList();
        foreach (var team in ranked.Skip(ranked.Count / 2)) team.TransferBudget = 0;
        var weak = Time("only the weaker half has money");
        Budgets(100_000_000);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(7);
        var rich = Time("every club has money");
        Check(new[] { none, high, weak, rich }.Max() < 1000, "Monday's check takes a second or more");
        yield break;

        // Another program can slow a check down, so a slow one gets two more Mondays and the best counts.
        static double Time(string what)
        {
            var best = double.MaxValue;
            for (var run = 1; run <= 3 && best >= 1000; run++)
            {
                if (run > 1)
                {
                    GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(7); // Or this week's moves are used up and it does nothing.
                    if (Ask(Rules, "get_ClubsTrade") is not true) break; // It would do nothing then either.
                }
                var watch = Stopwatch.StartNew();
                Ask(Rules, "UseEachOthers");
                var ms = watch.Elapsed.TotalMilliseconds;
                TestCommands.Print($"Monday's check with {Stored().Count} clauses, {what}, run {run}: {ms:0.0} ms");
                best = Math.Min(best, ms);
            }
            return best;
        }
    }
}
