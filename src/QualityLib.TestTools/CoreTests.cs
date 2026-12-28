using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>
/// Quality Plus: the game's roster buyout with the players asked. Bids go through the game's window and its letter. Only the seller's yes is certain here,
/// as the game's roll would make the tests random.
/// </summary>
internal static class CoreTests
{
    internal const string Core = "BuyingACore";
    private const string Off = "The roster buyout from";

    internal static void Register()
    {
        foreach (var person in new[] { false, true })
        {
            var with = person ? "with characters" : "without characters";
            Test($"a club too weak for one of them, {with}", () => TooWeak(person));
            Test($"someone who likes to stay, {with}", () => Settled(person));
            Test($"24 months for someone with 9 left, {with}", () => Longer(person));
            Test($"the length shown with the bid, {with}", () => AsShown(person));
        }
        Test("an error while the players are asked", Fails);
        Test("a bid that is now for other players", OtherPlayers);
        Test("severance and bonuses from one budget", FullSquad);
        Test("a no while the bid waits", () => TurnsDown(false));
        Test("a no after the letter", () => TurnsDown(true));
        Test("a move to another club after the letter", MovesElsewhere);
        Test("bonuses and promises once, also after loading", Once);
        Test("an operating budget too small for the bonuses", SmallBudget);
        Test("more than five promised a start", SixthStarter);
        Test("a second buyout within 12 months", Second);
        Test("switched off between the bid and the letter", SwitchedOff);
        Test("never on is the game's own buyout", NeverOn);
        Test("a waiting bid after loading", Loaded);
        Test("no sale for 180 days", NoSale);
        Test("the starters left behind", LeftBehind);

        static void Test(string name, Func<IEnumerable<Wait>> run) => CoreTests.Test(name, run);
    }

    internal static void Test(string name, Func<IEnumerable<Wait>> run)
    {
        Tests.BuiltIn("plus: core, " + name, Mod, Run, opens: true);

        IEnumerable<Wait> Run()
        {
            foreach (var wait in Fresh(null)) yield return wait; // After the settings have been reset, as for the characters.
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    // The game's side

    private static List<DataPlayer> Starters(DataTeam team) => RosterBuyout.GetStarters(team).Snapshot();
    internal static int Place(DataPlayer player) => CaliberGate.CaliberRankOf(player.Rating, CaliberGate.BuildActiveRatingsDesc()) + 1;

    private static Il2CppSystem.Collections.Generic.List<string> Ids(IEnumerable<DataPlayer> players)
    {
        var ids = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var player in players) ids.Add(player.Id);
        return ids;
    }

    /// <summary>What the game itself has against a bid for these players. It depends on the set, such as when two AWPers would stay behind.</summary>
    private static RosterBuyoutRefusal GameSays(DataTeam seller, IEnumerable<DataPlayer> players) =>
        RosterBuyout.GetRefusal(seller, Ids(players).Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<string>>(), false);

    /// <summary>The starters with three the game lets you bid for in front, the best sets first. Null if there is no such set.</summary>
    /// <param name="starStays">Whether the best player is the fourth, so not in the bid, instead of the first.</param>
    private static List<DataPlayer>? Order(DataTeam seller, bool starStays)
    {
        var five = Starters(seller).OrderByDescending(p => p.Rating).ToList();
        if (five.Count != 5) return null;
        var sets = from a in Enumerable.Range(0, 3)
                   from b in Enumerable.Range(a + 1, 3 - a)
                   from c in Enumerable.Range(b + 1, 4 - b)
                   where (a > 0) == starStays
                   select new[] { a, b, c };
        var set = sets.FirstOrDefault(s => GameSays(seller, s.Select(i => five[i])) == RosterBuyoutRefusal.None);
        return set?.Concat(Enumerable.Range(0, 5).Except(set)).Select(i => five[i]).ToList();
    }

    /// <summary>
    /// The club with the best starter among those the game lets you bid for. The first three of the five are the bid. All five have long contracts and
    /// no wish to leave, your club has twice the points, and money isn't a problem.
    /// </summary>
    /// <param name="toShow">Only for a picture: also while your club is at a tournament, and then also a club the game refuses.</param>
    /// <param name="fits">Only clubs for which this is true.</param>
    internal static (DataTeam Seller, List<DataPlayer> Five) Target(bool person = false, string except = "", bool starStays = false, bool toShow = false, Func<DataTeam, bool>? fits = null)
    {
        SkipIf(!toShow && RosterBuyout.BuyerPlaying(), "your club is at a tournament");
        var clubs = Experiments.Rivals().ToList().Where(t => !t.IsAcademy && t.Id != except && fits?.Invoke(t) != false && RosterBuyout.CanBid(t) && Starters(t).Count == 5)
            .OrderByDescending(t => Starters(t).Max(p => p.Rating)).ToList();
        var found = clubs.Select(t => (Seller: t, Five: Order(t, starStays))).FirstOrDefault(t => t.Five != null);
        if (found.Five == null && toShow && clubs.Count > 0) found = (clubs[0], Starters(clubs[0]));
        SkipIf(found.Five == null, "no club fits: the game refuses a bid for three starters everywhere today");
        var (seller, five) = (found.Seller, found.Five!);
        if (person) PersonTests.Enable();
        On(Core);
        foreach (var player in five)
        {
            player.WantsTransfer = false;
            player.TransferLockUntil = default; // The game ignores it on a short contract, and the longer one below would bring it back.
            player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(36);
            if (person) PersonOfferTests.Character(player, 0, 0);
        }
        GlobalValues.DataTeam.ERS = seller.ERS * 2;
        DataFinances.TransferBudget = 1_000_000_000;
        DataFinances.WageBudget = 100_000_000;
        DataFinances.Club.OperationalBudget = 10_000_000;
        return (seller, five);
    }

    /// <summary>Far too few points for any star, also for one who would like to leave.</summary>
    internal static void Weaken(DataTeam seller)
    {
        GlobalValues.DataTeam.ERS = DataTeam.MinERS;
        seller.ERS = 20 * DataTeam.MinERS;
    }

    /// <summary>Opens the window, picks these players and presses the button. Null if no bid went out.</summary>
    internal static RosterBuyoutOffer? Send(DataTeam seller, IEnumerable<DataPlayer> players)
    {
        RosterBuyoutWindow.Open(seller);
        RosterBuyoutWindow._chosen.Clear();
        foreach (var player in players) RosterBuyoutWindow._chosen.Add(player.Id);
        RosterBuyoutWindow.Refresh(false);
        RosterBuyoutWindow.OnSend();
        if (RosterBuyoutWindow.IsOpen) RosterBuyoutWindow.Close();
        return RosterBuyout.Pending();
    }

    internal static RosterBuyoutOffer MustSend(DataTeam seller, IEnumerable<DataPlayer> players) =>
        Send(seller, players) ?? throw new TestFailed($"the bid didn't go out. The game itself says {GameSays(seller, players)}");

    /// <summary>A bid that Quality has to stop. It proves nothing if the game refuses it as well.</summary>
    private static void Blocked(DataTeam seller, IEnumerable<DataPlayer> players, string otherwise)
    {
        var refusal = GameSays(seller, players);
        SkipIf(refusal != RosterBuyoutRefusal.None, $"the game itself refuses this bid: {refusal}");
        Check(Send(seller, players) == null, otherwise);
    }

    /// <summary>The seller says yes today, through the game's own roll.</summary>
    internal static DataEmail Letter(RosterBuyoutOffer offer)
    {
        offer.WillingnessPercent = 100;
        offer.ReplyDate = GlobalValues.CurrentDate;
        RosterBuyout.TickDueReplies();
        var letter = DataEmails.Emails.Snapshot().LastOrDefault(e => e.IsActive && e.Content?.TryCast<RosterBuyoutContent>()?._offerId == offer.Id);
        SkipIf(letter == null, "the game held the seller's answer back");
        return letter!;
    }

    internal static void Confirm(DataEmail letter) => letter.Content.Actions.Confirm();

    private static void Buy(DataTeam seller, List<DataPlayer> players)
    {
        var offer = MustSend(seller, players);
        Confirm(Letter(offer));
        Sold(offer, players);
    }

    /// <summary>After a click on Confirm that has to go through. If nobody moved, the game is asked directly, to tell its own no from one by Quality.</summary>
    internal static void Sold(RosterBuyoutOffer offer, IReadOnlyCollection<DataPlayer> players)
    {
        if (players.All(p => p.TeamId == GlobalValues.TeamId)) return;
        Check(players.All(p => p.TeamId == offer.SellerTeamId), "only some of the players came");
        Check(Mails(Off) == 0, "a player said no at the end");
        var result = RosterBuyout.Execute(offer, ContractEngine.Instance);
        Check(result != RosterBuyoutResult.Done, "Quality stopped a sale that the game allows");
        SkipIf(true, $"the game refused the sale: {result}");
    }

    /// <summary>What the game pays to those it releases to make room for these players.</summary>
    internal static (List<DataPlayer> Players, int Sum) Released(IEnumerable<DataPlayer> incoming)
    {
        var players = RosterBuyout.ComputeReleases(GlobalValues.DataTeam, Ids(incoming)).Snapshot().Select(id => DataPlayers.Get(id)).ToList();
        return (players, players.Sum(p => RosterBuyoutQuote.Severance(p)));
    }

    private static List<DataTransaction> Bonuses() => DataFinances.Club.Transactions.Snapshot().Where(t => t.Description?.Contains("[QP:moving:") == true).ToList();
    internal static DateTime Date(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;
    internal static DateTime Today => Date(GlobalValues.CurrentDate);

    private static void NothingMoved(DataTeam seller, List<DataPlayer> players, (int Transfer, int Operating) before, string when)
    {
        Check(players.All(p => p.TeamId == seller.Id), $"someone moved {when}");
        Same(before, (DataFinances.TransferBudget, Operating), $"both budgets {when}");
    }

    // A no

    private static IEnumerable<Wait> TooWeak(bool person)
    {
        var (seller, five) = Target(person);
        SkipIf(Place(five[0]) > 250, "no star at a club you can buy from");
        Weaken(seller);
        var before = (DataFinances.TransferBudget, Operating);
        Blocked(seller, five.Take(3), "the bid went out although a star says no");
        yield return Wait.Pause(0.2f);
        Check(Visible(five[0].Nick) > 0, "no message names the player");
        NothingMoved(seller, five, before, "after a refused bid");
        Set(Mod, Core, false);
        Check(Send(seller, five.Take(3)) != null, "the game's own bid was blocked with the switch off");
    }

    private static IEnumerable<Wait> Settled(bool person)
    {
        var (seller, five) = Target(person);
        var player = five[1];
        GlobalValues.StartGameDate = GlobalValues.CurrentDate.AddMonths(-40); // Loading at the end puts it back.
        player.JoinDate = GlobalValues.CurrentDate.AddMonths(-30);
        player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(12);
        if (person) PersonOfferTests.Character(player, 0, 1);
        if (!person)
        {
            MustSend(seller, five.Take(3));
            yield break;
        }
        Blocked(seller, five.Take(3), "the bid went out although someone wants to stay");
        yield return Wait.Pause(0.2f);
        Check(Visible(player.Nick) > 0, "no message names the player");
        player.JoinDate = GlobalValues.CurrentDate.AddMonths(-10);
        Same(RosterBuyoutRefusal.None, GameSays(seller, five.Take(3)), "what the game says to the same bid");
        Check(Send(seller, five.Take(3)) != null, "someone who came 10 months ago still says no");
    }

    private static IEnumerable<Wait> Longer(bool person)
    {
        var (seller, five) = Target(person);
        var player = five[0];
        player.JoinDate = GlobalValues.CurrentDate;
        player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(9).AddDays(5);
        if (person) PersonOfferTests.Character(player, 0, 1);
        var (wage, others) = (player.Salary, five.Skip(1).Take(2).ToList());
        Buy(seller, five.Take(3).ToList());
        Same(wage, player.Salary, "the wage");
        if (person) Same(Today.AddMonths(24), Date(player.Contract.EndDate), "the end of the longer contract");
        else Check(Date(player.Contract.EndDate) < Today.AddMonths(11), "the contract got longer without a character");
        Check(others.All(p => Date(p.Contract.EndDate) > Today.AddMonths(30)), "someone who didn't ask got another length");
        yield break;
    }

    /// <summary>The characters are switched on or off between the bid and the letter.</summary>
    private static IEnumerable<Wait> AsShown(bool person)
    {
        var (seller, five) = Target(true);
        var (player, three) = (five[0], five.Take(3).ToList());
        player.JoinDate = GlobalValues.CurrentDate;
        player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(9).AddDays(5);
        PersonOfferTests.Character(player, 0, 1);
        Set(Mod, "QPPersonality", person);
        var offer = MustSend(seller, three);
        var letter = Letter(offer);
        Set(Mod, "QPPersonality", !person);
        if (!person)
        {
            foreach (var one in five) PersonOfferTests.Character(one, 0, 0);
            PersonOfferTests.Character(player, 0, 1); // Would ask for 24 months now.
        }
        Confirm(letter);
        Sold(offer, three);
        if (person) Same(Today.AddMonths(24), Date(player.Contract.EndDate), "the end of the contract that was shown as longer");
        else Check(Date(player.Contract.EndDate) < Today.AddMonths(11), "the contract got longer, although the bid didn't show it");
        yield break;
    }

    /// <summary>After an error Quality Plus stays off until a restart. This puts that back for the tests that follow.</summary>
    internal static void Restart()
    {
        var mod = AccessTools.TypeByName("Quality.QualityPlus") ?? throw new TestFailed("Quality.QualityPlus is gone");
        foreach (var name in new[] { "_unavailable", "_failed" })
            (AccessTools.Field(mod, name) ?? throw new TestFailed($"QualityPlus.{name} is gone")).SetValue(null, false);
    }

    private static IEnumerable<Wait> Fails()
    {
        var (seller, five) = Target();
        var letter = Letter(MustSend(seller, five.Take(3)));
        var before = (DataFinances.TransferBudget, Operating);
        var record = ((System.Collections.IEnumerable)Ask(Store, "get_Cores")!).Cast<object>().Single();
        try
        {
            record.GetType().GetProperty("Players")!.SetValue(record, null);
            Confirm(letter);
            Same(1, Errors.Take().Count, "errors logged"); // Also keeps this one from failing the test.
            NothingMoved(seller, five, before, "after an error");
            yield return Wait.Pause(0.3f);
            Check(Visible("could not be asked") > 0, "no message says that nobody was asked");
        }
        finally { Restart(); }
    }

    private static IEnumerable<Wait> OtherPlayers()
    {
        var (seller, five) = Target();
        var offer = MustSend(seller, five.Take(3));
        var letter = Letter(offer);
        var before = (DataFinances.TransferBudget, Operating);
        offer.PlayerIds[2] = five[3].Id;
        foreach (var click in new[] { "first", "second" })
        {
            Confirm(letter);
            NothingMoved(seller, five, before, $"after the {click} click");
        }
        Set(Mod, Core, false);
        Confirm(letter);
        Sold(offer, new[] { five[0], five[1], five[3] }); // So it was Quality that stopped it.
        yield break;
    }

    private static IEnumerable<Wait> TurnsDown(bool afterLetter)
    {
        var (seller, five) = Target();
        SkipIf(Place(five[0]) > 250, "no star at a club you can buy from");
        var before = (DataFinances.TransferBudget, Operating);
        var offer = MustSend(seller, five.Take(3));
        Days(1);
        Check(RosterBuyout.HasPending() && Mails(Off) == 0, "the bid ended although everyone would come");
        var letter = afterLetter ? Letter(offer) : null;
        Weaken(seller);
        if (letter == null) Days(1);
        else
        {
            Confirm(letter);
            Check(!letter.IsActive, "the letter is still open");
        }
        Check(!RosterBuyout.HasPending(), "the bid still waits");
        NothingMoved(seller, five, before, "after a no");
        Same(1, Mails(Off), "emails about the end of the bid");
        Check(DataEmails.Emails.Snapshot().Any(e => e.Subject?.Contains(Off) == true && e.BodyBeforeContent?.Contains(five[0].Nick) == true), "the email doesn't name the player");
        if (letter != null) Confirm(letter);
        Days(2);
        Same(1, Mails(Off), "emails two days later");
        NothingMoved(seller, five, before, "two days after a no");
        yield break;
    }

    private static IEnumerable<Wait> MovesElsewhere()
    {
        var (seller, five) = Target();
        Letter(MustSend(seller, five.Take(3)));
        var other = Experiments.Rivals().First(t => t.Id != seller.Id && !t.IsAcademy);
        DataOffers.ContractTransfers.Add(PlusTests.Offer(five[2], other.Id, 5));
        Days(1);
        Check(!RosterBuyout.HasPending() && Mails(Off) == 1, "a bid for someone who joins another club didn't end with one email");
        yield break;
    }

    // The sale

    private static IEnumerable<Wait> Once()
    {
        var (seller, five) = Target();
        On(Places);
        var three = five.Take(3).ToList();
        var sum = three.Sum(p => 2 * p.Salary);
        var ids = three.Select(p => p.Id).ToList();
        Buy(seller, three);
        Paid("after the sale");
        Days(3); // Past the matches the career really played, which would count too.
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Days(2);
        Paid("after loading");
        Same(0, Mails(Warning), "warnings before a map was played");
        foreach (var id in ids) DataPlayers.Get(id).PhysicalStatus.CurrentStatus = PhysicalStatusType.Active; // Maps during an injury don't count.
        Play(12, Players(20).First(p => !ids.Contains(p.Id)));
        yield return Wait.Pause(0.3f);
        ToMonday();
        var warned = DataEmails.Emails.Snapshot().Where(e => e.Subject?.Contains(Warning) == true).Select(e => e.Subject).ToList();
        Check(ids.All(id => warned.Count(s => s.Contains(DataPlayers.Get(id).Nick)) == 1), "not all three hold you to a promised start");
        Paid("at the end");

        void Paid(string when) => Same((3, -sum), (Bonuses().Count, Bonuses().Sum(t => t.Amount)), $"moving bonuses in the game's books {when}");
    }

    private static IEnumerable<Wait> SmallBudget()
    {
        var (seller, five) = Target();
        var three = five.Take(3).ToList();
        var sum = three.Sum(p => 2 * p.Salary) + Released(three).Sum;
        DataFinances.Club.OperationalBudget = sum - 1;
        Blocked(seller, three, "a bid went out that the operating budget can't cover");
        DataFinances.Club.OperationalBudget = sum;
        var offer = MustSend(seller, three);
        var letter = Letter(offer);
        DataFinances.Club.OperationalBudget = sum - 1;
        var before = (DataFinances.TransferBudget, Operating);
        Confirm(letter);
        NothingMoved(seller, five, before, "without the money for the bonuses");
        Check(letter.IsActive && RosterBuyout.HasPending() && Mails(Off) == 0, "the bid ended, although money can still come in");
        DataFinances.Club.OperationalBudget = 10_000_000;
        Confirm(letter);
        Sold(offer, three);
        Same(3, Bonuses().Count, "moving bonuses after the second try");
        yield break;
    }

    /// <summary>Brings your squad to ten, with players of other clubs than the seller.</summary>
    internal static void Fill(DataTeam seller)
    {
        var club = GlobalValues.DataTeam;
        foreach (var player in Experiments.Players().Where(p => !p.Retired && !p.WillRetire && p.TeamId != seller.Id && !ContractEngine.IsOnLoan(p)
            && !DataOffers.HasActiveNegotiations(p) && DataTeams.Get(p.TeamId) is { IsAcademy: false } team && team.FullSquad.Count > 5).OrderBy(p => p.Rating).Take(Math.Max(0, 10 - club.FullSquad.Count)).ToList())
            ContractEngine.CreateNewContractPlayer(PlusTests.Offer(player, club.Id));
    }

    /// <summary>With ten players the game releases three from the bench, and pays them from the budget of the bonuses.</summary>
    private static IEnumerable<Wait> FullSquad()
    {
        var (seller, five) = Target();
        var three = five.Take(3).ToList();
        var club = GlobalValues.DataTeam;
        Fill(seller);
        var (leaving, severance) = Released(three);
        SkipIf(leaving.Count == 0 || severance == 0, $"the game would release {leaving.Count} players for ${severance:N0}");
        var bonuses = three.Sum(p => 2 * p.Salary);

        DataFinances.Club.OperationalBudget = bonuses;
        Blocked(seller, three, "a bid went out with money for the bonuses alone");
        DataFinances.Club.OperationalBudget = bonuses + severance;
        var offer = MustSend(seller, three);
        var letter = Letter(offer);
        DataFinances.Club.OperationalBudget = bonuses + severance - 1;
        var before = (DataFinances.TransferBudget, Operating);
        Confirm(letter);
        NothingMoved(seller, five, before, "without the money for the severance");
        Check(leaving.All(p => p.TeamId == club.Id), "someone was released for a sale that didn't happen");
        DataFinances.Club.OperationalBudget = bonuses + severance;
        Confirm(letter);
        Sold(offer, three);
        Check(leaving.All(p => p.TeamId != club.Id), "the game didn't release the players it named");
        Same(3, Bonuses().Count, "moving bonuses");
        Check(Operating >= 0, $"the operating budget is at {Operating:N0} after the severance and the bonuses");
        yield break;
    }

    private static IEnumerable<Wait> SixthStarter()
    {
        var (seller, five) = Target();
        On(Places);
        foreach (var player in Players(3))
        {
            Add(player);
            AccessTools.Method(Terms(player)!.GetType(), "Take").Invoke(Terms(player), new[] { Promised("Starter", "Starter", 0d) });
        }
        Blocked(seller, five.Take(3), "a bid went out for a sixth promised start");
        Set(Mod, Places, false);
        Check(Send(seller, five.Take(3)) != null, "promised places blocked a bid while they were off");
        yield break;
    }

    private static IEnumerable<Wait> Second()
    {
        var (seller, five) = Target();
        Buy(seller, five.Take(3).ToList());
        var (other, more) = Target(except: seller.Id);
        Blocked(other, more.Take(3), "a second bid went out on the same day");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddMonths(12).AddDays(-1);
        foreach (var player in more) player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(36);
        Blocked(other, more.Take(3), "a second bid went out a day too early");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        SkipIf(GameSays(other, more.Take(3)) != RosterBuyoutRefusal.None, "the game itself refuses a buyout a year later");
        Check(Send(other, more.Take(3)) != null, "no second bid after 12 months");
        yield break;
    }

    // Off

    private static IEnumerable<Wait> SwitchedOff()
    {
        var (seller, five) = Target();
        SkipIf(Place(five[0]) > 250, "no star at a club you can buy from");
        On(Places);
        var three = five.Take(3).ToList();
        var offer = MustSend(seller, three);
        var letter = Letter(offer);
        Set(Mod, Core, false);
        Weaken(seller); // With the switch on, the star would say no now.
        Days(1);
        Check(RosterBuyout.HasPending() && letter.IsActive, "the bid ended while the switch was off");
        Confirm(letter);
        Sold(offer, three);
        Set(Mod, Core, true);
        Days(2);
        Same((0, 0), (Bonuses().Count, Mails(Off)), "bonuses and emails for the game's own buyout");
        Check(three.All(p => Terms(p) == null), "someone has extra terms from the game's own buyout");
        yield break;
    }

    private static IEnumerable<Wait> NeverOn()
    {
        var (seller, five) = Target();
        Set(Mod, "QualityPlus", false);
        Set(Mod, Core, false);
        var three = five.Take(3).ToList();
        var offer = MustSend(seller, three);
        var letter = Letter(offer);
        Set(Mod, "QualityPlus", true);
        Set(Mod, Core, true); // Not for a bid from before.
        DataFinances.Club.OperationalBudget = 0;
        Confirm(letter);
        Sold(offer, three);
        Days(1);
        Same(0, Bonuses().Count, "bonuses for a bid from before");
        yield break;
    }

    private static IEnumerable<Wait> Loaded()
    {
        var (seller, five) = Target();
        SkipIf(Place(five[0]) > 250, "no star at a club you can buy from");
        var ids = five.Take(3).Select(p => p.Id).ToList();
        var offer = MustSend(seller, five.Take(3)).Id;
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        var letter = Letter(DataOffers.GetRosterBuyout(offer) ?? throw new TestFailed("the game lost the bid"));
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        letter = DataEmails.Emails.Snapshot().Last(e => e.IsActive && e.Content?.TryCast<RosterBuyoutContent>()?._offerId == offer);
        var bid = DataOffers.GetRosterBuyout(offer) ?? throw new TestFailed("the game lost the answered bid");
        Confirm(letter);
        Sold(bid, ids.Select(id => DataPlayers.Get(id)).ToList());
        Same(3, Bonuses().Count, "moving bonuses for a bid that was saved twice");
    }

    // Afterwards

    private static IEnumerable<Wait> NoSale()
    {
        var (seller, five) = Target();
        var player = five[2];
        Buy(seller, five.Take(3).ToList());
        Check(Date(player.TransferLockUntil) >= Today.AddDays(180), "the game's own lock is shorter");
        player.TransferLockUntil = default; // It doesn't cover a contract that is about to run out, so ours has to hold alone.
        Bid("at once", false);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(179);
        Bid("on day 179", false);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        Bid("on day 180", true);
        yield break;

        void Bid(string when, bool comes)
        {
            var buyer = PlusClauseTests.Buyer(seller.Id);
            buyer.TransferBudget = 100_000_000;
            ContractEngine.Instance.CreateAIOfferToUserPlayer(buyer, player, player.TransferCost, 24, TypeContract.FULLTIME, 0,
                GlobalValues.CurrentDate.AddDays(14), BuyerUrgency.Medium, player.Salary);
            Same(comes, Offers.Pending.Any(o => o.Kind == OfferKind.BidForYours && o.Offer.UserId == player.Id), $"whether a bid arrived {when}");
        }
    }

    private static IEnumerable<Wait> LeftBehind()
    {
        var (seller, five) = Target(starStays: true);
        On(Stars);
        var star = five[3];
        SkipIf(Place(star) > 100, "no player of the top 100 at a club you can buy from");
        var steps = Drops();
        Buy(seller, five.Take(3).ToList());
        Check(Drops() - steps is 0 or 1, "morale fell more than once"); // The game can spare a player the drop.
        var after = Drops();
        Check(!Refuses(), "a star left behind asks for as many points as ever");
        SaveNow();
        var id = star.Id;
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        star = DataPlayers.Get(id);
        Days(2);
        Same(after, Drops(), "drops in morale after loading");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(57);
        Check(!Refuses(), "a star left behind says no on day 59");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        Check(Refuses(), "a star left behind is still easier to get after 60 days");

        int Drops() => star.MentalStatus._history.Snapshot().Count(c => c.Reason == MentalChangeReason.LockerRoomToxicity);

        // 45% of the points is enough for half the bar of any star, but not for the whole one of the top 100.
        bool Refuses()
        {
            GlobalValues.DataTeam.ERS = 4_500;
            DataTeams.Get(star.TeamId).ERS = 10_000;
            return Negotiations.IsRefused(new ContractOffer(GlobalValues.CurrentDate.AddDays(1), 24, star, GlobalValues.TeamId, star.Salary, 0, TypeContract.FULLTIME, 0) { TeamOutput = star.TeamId });
        }
    }
}
