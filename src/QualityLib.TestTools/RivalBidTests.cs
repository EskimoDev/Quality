using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class RivalBidTests
{
    private const string Rules = "RivalBids";

    internal static void Register()
    {
        TestCommands.Register("rivalbid", "rivalbid: set up two offers in the test career and open the letter.", Command);
        Test("win from a club", () => Move(false, true));
        Test("lose from a club", () => Move(false, false));
        Test("win a free agent", () => Move(true, true));
        Test("lose a free agent", () => Move(true, false));
        Test("the game answers a win", Ordinary);
        Test("improve once", Improve);
        Test("the rival runs short", () => Stop("money"));
        Test("switch off during talks", () => Stop(Rules));
        Test("QP Contracts off during talks", () => Stop("QPContracts"));
        Test("off from the start", Off);
        Test("save at each stage", Saves);
        Test("older contracts file", () => Mixed(false));
        Test("older game", () => Mixed(true));
        Test("30 days and six months", Limits);
        Test("no renewals, loans, academy, staff or second rounds", Excluded);
        Test("share of first offers", ShareOfTalks);
        Test("an older contracts file after a win", AfterWin);
        Test("each reason for the choice", Reasons);
        Test("offers always accepted from the start", () => Accepted(false));
        Test("offers always accepted during talks", () => Accepted(true));
        Test("a likely place that has fallen", Place);
        Test("closed before the letter", Unheard);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("clubs rivals: " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static void Command(string[] words)
    {
        Check(InCareer && words.Length == 0, "use rivalbid in a test career");
        var target = Prepare(false);
        On(PlusOfferTests.Signing, Places);
        var offer = First(target, target.Wage);
        var terms = NewTerms(2 * target.Wage, 0);
        Ask(PlusTests.Store, "Offered", offer, terms, null);
        Ask(Rules, "Start", offer, terms);
        Morning();
        foreach (var date in Active<DateController>()) date.UpdateDate();
        Emails.Open(Letter(target));
        TestCommands.Print($"Two offers for {target.Person.Nick}. Choose Improve offer for the contract page.");
    }

    internal sealed record Target(string Id, string From, int Price, int Wage)
    {
        internal DataPlayer Person => DataPlayers.Get(Id);
        internal int Seller => From == "" ? 0 : DataTeams.Get(From).TransferBudget;
    }

    private static List<DataTeam> Teams() => DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot();
    private static ContractOffer Talk(Target t) => DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == t.Id && o._isActiveNegolations);
    internal static ContractOffer? Deal(Target t) => DataOffers.ContractTransfers.Snapshot().SingleOrDefault(o => o.UserId == t.Id && o._isActiveNegolations);
    internal static DataEmail Letter(Target t) => DataEmails.Emails.Snapshot().LastOrDefault(e => e.Subject == $"Two offers for {t.Person.Nick}")
        ?? throw new TestFailed("no letter with the two offers");

    internal static Target Prepare(bool free, bool on = true)
    {
        On();
        Set(PlusTests.Mod, Rules, on);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddMonths(5);
        DataFinances.TransferBudget = 100_000_000;
        DataFinances.WageBudget = 10_000_000;
        foreach (var team in Teams().Where(t => !DataTeam.IsOwnedByUser(t))) team.TransferBudget = 100_000_000;
        return FindTarget(free);
    }

    private static Target FindTarget(bool free, string except = "")
    {
        var teams = Teams().Where(t => !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t)).OrderByDescending(t => t.ERS).ToList();
        var ratings = CaliberGate.BuildActiveRatingsDesc();
        var players = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot();
        foreach (var p in players.Where(p => p.Id != except && free == string.IsNullOrEmpty(p.TeamId) && !p.WillRetire && !p.Retired
            && (p.Age <= 21 || CaliberGate.CaliberRankOf(p.Rating, ratings) < 250)).OrderByDescending(p => p.Rating))
        {
            var seller = free ? null : DataTeams.Get(p.TeamId);
            if (!free && (seller == null || DataTeam.IsOwnedByUser(seller) || p.TransferCost <= 0 || p.Contract is not { IsContract: true })) continue;
            if (ContractEngine.IsContractOfferBlocked(p) || free && PlayerPersonalWillingnessCalculator.FreeAgentRefusesBuyer(p, GlobalValues.DataTeam)) continue;
            var fee = free ? 0 : Math.Max(p.TransferCost, SellingTeamWillingnessCalculator.GetMinAskingPrice(p, seller!));
            if (!(bool)Ask(Rules, "Available", p, seller, fee)!) continue;
            if (!teams.Any(t => (bool)Ask(Rules, "CanBid", p, seller, t, fee)! && Enumerable.Range(0, 12).All(_ => (bool)Ask("PlusClauses", "Crosses", p, t)!))) continue;
            var wage = p.ComputeWage(GlobalValues.TeamId, false);
            if (wage > 0) return new(p.Id, seller?.Id ?? "", fee, wage);
        }
        throw new TestFailed(free ? "no free agent with a possible rival" : "no club would sell to a rival");
    }

    private static ContractOffer First(Target t, int wage)
    {
        ContractEngine.Instance.CreateContractOffer(t.Person, TypeContract.FULLTIME, 24, t.Price, wage, GlobalValues.CurrentDate.AddDays(20), 0, 0, 0, 0, false);
        return Talk(t);
    }

    // Skip only the one-in-four draw in the trials that require a contest.
    private static void Force(ContractOffer offer, int bonus = 0) => Ask(Rules, "Start", offer, NewTerms(bonus, 0));

    private const int SigningBonus = 1_000;

    // Send doesn't put the terms in the contracts file, so after loading they can only come from the game's entry.
    private static void HasBonus(Target t, string when) => Same(SigningBonus,
        Ask(PlusTests.Store, "OpenTerms", Talk(t)) is { } terms ? Read<int>(Read<object>(terms, "Signing"), "Amount") : 0, "the signing bonus " + when);

    internal static void Send(Target t, int wage, int bonus = 0)
    {
        var offer = First(t, wage);
        Force(offer, bonus);
        Same(wage, Talk(t).Salary, "the wage before the letter");
    }

    internal static void Morning()
    {
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        ContractEngine.Instance.TickDueContractOfferReplies();
        DayAdvance.HasBegun();
    }

    private static void WaitForChoice(Target t)
    {
        for (var i = 0; i < 4; i++)
        {
            Check(Deal(t) == null && Talk(t).RoundNumber == 0, $"early decision on day {i + 1}");
            Morning();
        }
    }

    internal static (string Club, int Bonus, int Wage) TheirOffer()
    {
        SaveNow();
        using var json = JsonDocument.Parse(File.ReadAllBytes(PathHere));
        var bid = json.RootElement.GetProperty(Rules).GetProperty("Live");
        var terms = bid.GetProperty("Them");
        return (bid.GetProperty("Rival").GetString()!, terms.GetProperty("Bonus").GetInt32(), terms.GetProperty("Wage").GetInt32());
    }

    private static void Alone(Target t, string club)
    {
        Same(club, t.Person.TeamId, "the player's club");
        Same(club, string.Join(",", Teams().Where(team => team.GetAllPlayers().Snapshot().Any(p => p.Id == t.Id)).Select(team => team.Id)), "all squads");
        Check(!DataOffers.HasActiveNegotiations(t.Person) && !DataOffers.ReturnIsUserInTransfers(t.Person)
            && !Offers.Pending.Any(o => o.Offer.UserId == t.Id), "a talk or transfer is still open");
    }

    private static IEnumerable<Wait> Move(bool free, bool win)
    {
        var t = Prepare(free);
        var wage = win ? 4 * t.Wage : 1;
        if (free) PopupCreator.Instance.ShowOffer(t.Person);
        else
        {
            // Agree only the price. The contract goes through the real page in both cases.
            bool Price(ContractOffer o) => o.UserId == t.Id;
            Negotiations.AlwaysAccepted += Price;
            try
            {
                ContractEngine.Instance.CreateTransferOffer(t.Person, TypeContract.FULLTIME, 0, t.Price, GlobalValues.CurrentDate.AddDays(20), false);
                var bid = DataOffers.TransferOffers.Snapshot().Single(o => o.UserId == t.Id && o._isActiveNegolations);
                ContractEngine.Instance.CreateSigningTransferEmail(bid);
            }
            finally { Negotiations.AlwaysAccepted -= Price; }
            Offers.Pending.Single(o => o.Kind == OfferKind.BidAgreed && o.Offer.UserId == t.Id).Email.Content.Actions.Confirm();
        }
        yield return Opened();
        yield return OfferLetterTests.Clickable("Send");
        Field("Contract wage").text = $"{wage}";
        Field("Contract months").text = "24";
        PlusOfferTests.Press("Send");
        yield return Left();
        var original = Talk(t);
        Same(t.Price, original.TransferPrice, "the agreed fee in the contract");
        Force(original); // No effect when the page already drew a rival.
        Morning();
        Check(EmailCards.NeedsAnswer(Letter(t)), "the letter isn't waiting for an answer");
        var (rival, bonus, theirs) = TheirOffer();
        var buyer = DataTeams.Get(rival);
        var before = (Mine: DataFinances.TransferBudget, Operating, Seller: t.Seller, Rival: buyer.TransferBudget);
        WaitForChoice(t);
        if (win)
        {
            Check(Deal(t) == null && Talk(t).Id == original.Id, "winning bypassed ordinary talks");
            bool Yes(ContractOffer o) => o.Id == original.Id;
            Negotiations.AlwaysAccepted += Yes;
            try { Morning(); }
            finally { Negotiations.AlwaysAccepted -= Yes; }
            Offers.Pending.Single(o => o.Kind == OfferKind.TermsAgreed && o.Offer.Id == original.Id).Email.Content.Actions.Confirm();
        }
        var club = win ? GlobalValues.TeamId : rival;
        var move = Deal(t) ?? throw new TestFailed("no move booked");
        Same((club, t.Price, win ? wage : theirs), (move.TeamInput, move.TransferPrice, move.Salary), "the agreed deal");
        if (!win) Check(!original._isActiveNegolations, "the losing offer is still open");
        Money(false);
        ClauseMarketTests.Arrive(t.Person);
        yield return Wait.Pause(.5f);
        DayAdvance.HasBegun();
        Alone(t, club);
        Money(true);
        for (var i = 0; i < 60; i++)
        {
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(false)) yield return wait;
        }
        Alone(t, club);

        void Money(bool moved)
        {
            var fee = win && !moved ? 0 : t.Price;
            Same((before.Mine - (win ? fee : 0), before.Operating, before.Seller + fee, before.Rival - (win ? 0 : fee + bonus)),
                (DataFinances.TransferBudget, Operating, t.Seller, buyer.TransferBudget), moved ? "budgets on arrival" : "budgets at agreement");
        }
    }

    private static IEnumerable<Wait> Ordinary()
    {
        var t = Prepare(false);
        Send(t, 4 * t.Wage);
        Morning();
        var sent = Talk(t);
        WaitForChoice(t);
        Check(Deal(t) == null && Talk(t).Id == sent.Id && sent.RoundNumber == 0, "a win signed the contract or started a second round");
        Morning();
        Check(sent.RoundNumber == 1 && (Offers.Pending.Any(o => o.Offer.Id == sent.Id) || !sent._isActiveNegolations),
            "the game didn't answer the original offer");
        yield break;
    }

    private static IEnumerable<Wait> Improve()
    {
        var t = Prepare(false);
        Send(t, t.Wage);
        Morning();
        var letter = Letter(t);
        Emails.Open(letter);
        yield return OfferLetterTests.Clickable("Leave it");
        yield return OfferLetterTests.Clickable("Improve offer");
        NativeTests.Press(Active<UnityEngine.RectTransform>().First(r => r.name == "Improve offer"));
        yield return Opened();
        yield return Wait.Pause(.4f);
        yield return OfferLetterTests.Clickable("Send");
        Same(($"{t.Wage}", "24"), (Form.Wage, Form.Months), "the prefilled contract");
        Field("Contract wage").text = "1";
        PlusOfferTests.Press("Send");
        Same(t.Wage, Talk(t).Salary, "wage after trying to lower it");
        Field("Contract wage").text = $"{4 * t.Wage}";
        PlusOfferTests.Press("Send");
        yield return Left();
        Emails.Open(letter);
        yield return Wait.Pause(.4f);
        Check(!EmailCards.NeedsAnswer(letter) && !Active<UnityEngine.RectTransform>().Any(r => r.name == "Improve offer"), "a second improvement is possible");
        foreach (var wait in Reload()) yield return wait;
        Check(!EmailCards.NeedsAnswer(Letter(t)), "the improvement was lost on load");
        WaitForChoice(t);
        foreach (var wait in Reload()) yield return wait;
        var sent = Talk(t);
        Morning();
        Same((4 * t.Wage, t.Price, 1), (sent.Salary, sent.TransferPrice, sent.RoundNumber), "the offer the game answered");
    }

    private static IEnumerable<Wait> Stop(string why)
    {
        var t = Prepare(false);
        Send(t, 1);
        Morning();
        var letter = Letter(t);
        var rival = DataTeams.Get(TheirOffer().Club);
        var sent = Talk(t);
        if (why == "money") { Days(3); rival.TransferBudget = 0; }
        else Set(PlusTests.Mod, why, false);
        var before = (DataFinances.TransferBudget, Operating, t.Seller, rival.TransferBudget);
        if (why == "money") Morning();
        Check(!EmailCards.NeedsAnswer(letter) && Deal(t) == null, "an open question or a transfer after cancellation");
        Morning();
        Same(1, sent.RoundNumber, "the game's reply after cancellation");
        Days(6);
        Same(before, (DataFinances.TransferBudget, Operating, t.Seller, rival.TransferBudget), "budgets after cancellation");
        Same(t.From, t.Person.TeamId, "club after cancellation");
        yield break;
    }

    private static IEnumerable<Wait> Off()
    {
        var t = Prepare(false, false);
        Send(t, t.Wage);
        var sent = Talk(t);
        GlobalValues.CurrentDate = sent.CheckDate;
        ContractEngine.Instance.TickDueContractOfferReplies();
        DayAdvance.HasBegun();
        Same(1, sent.RoundNumber, "round without rival bids");
        Same(0, Mails("Two offers for"), "letters with the option off");
        yield break;
    }

    private static IEnumerable<Wait> Reload()
    {
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
    }

    private static IEnumerable<Wait> Saves()
    {
        var t = Prepare(false);
        Send(t, 1, SigningBonus);
        foreach (var wait in Reload()) yield return wait;
        HasBonus(t, "after loading the first offer");
        Morning();
        Check(EmailCards.NeedsAnswer(Letter(t)), "no question after loading the first offer");
        var (rival, bonus, _) = TheirOffer();
        foreach (var wait in Reload()) yield return wait;
        HasBonus(t, "after loading the letter");
        Check(EmailCards.NeedsAnswer(Letter(t)), "the question was lost");
        Ask(Rules, "Leave", Talk(t).Id);
        foreach (var wait in Reload()) yield return wait;
        HasBonus(t, "after Leave it");
        Check(!EmailCards.NeedsAnswer(Letter(t)), "Leave it was lost");
        var money = (Mine: DataFinances.TransferBudget, Seller: t.Seller, Rival: DataTeams.Get(rival).TransferBudget);
        WaitForChoice(t);
        foreach (var wait in Reload()) yield return wait;
        DayAdvance.HasBegun();
        Same(rival, Deal(t)?.TeamInput, "the booking after loading");
        ClauseMarketTests.Arrive(t.Person);
        foreach (var wait in Reload()) yield return wait;
        Alone(t, rival);
        Same((money.Mine, money.Seller + t.Price, money.Rival - t.Price - bonus),
            (DataFinances.TransferBudget, t.Seller, DataTeams.Get(rival).TransferBudget), "all payments once");
        Same(1, Mails("Two offers for"), "one invitation");
        var result = DataEmails.Emails.Snapshot().Last(e => e.Subject?.Contains("The decision on") == true).BodyBeforeContent;
        Check(result.Contains("The wage and signing bonus made the difference."), $"the letter gives another reason: {result}");
    }

    private static IEnumerable<Wait> AfterWin()
    {
        var t = Prepare(false);
        Send(t, 4 * t.Wage, SigningBonus);
        Morning();
        SaveNow();
        var older = File.ReadAllBytes(PathHere);
        WaitForChoice(t);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllBytes(PathHere, older))) yield return wait;
        HasBonus(t, "after a win and an older file");
    }

    private static object Offer(int wage = 10_000, int bonus = 0, int months = 24, string place = "Rotation", int rank = 50, bool friend = false) =>
        Activator.CreateInstance(QualityType("RivalBids+Offer") ?? throw new TestFailed("Quality has no offer to compare"), wage, bonus, months, Choice("PlusPlace", place), rank, friend)!;

    private static IEnumerable<Wait> Reasons()
    {
        Is(true, "Tie", Offer(), Offer());
        Is(false, "Pay", Offer(), Offer(wage: 11_000));
        Is(true, "Pay", Offer(bonus: 24_000), Offer());
        Is(false, "Place", Offer(), Offer(place: "Starter"));
        Is(true, "Rank", Offer(rank: 20), Offer());
        Is(false, "Rank", Offer(rank: 0), Offer());
        Is(false, "Pay", Offer(rank: 20), Offer(wage: 11_000));
        Is(true, "Rank", Offer(rank: 20), Offer(wage: 11_000), ambitious: true);
        Is(false, "Friends", Offer(), Offer(friend: true));
        Is(true, "Tie", Offer(), Offer(friend: true), personality: false);
        Is(false, "Length", Offer(), Offer(months: 48), loyal: true);
        Is(true, "Tie", Offer(), Offer(months: 48));
        yield break;

        static void Is(bool ours, string why, object us, object them, bool ambitious = false, bool loyal = false, bool personality = true)
        {
            var choice = (System.Runtime.CompilerServices.ITuple)Ask(Rules, "Compare", us, them, ambitious, loyal, personality)!;
            Same((ours, why), ((bool)choice[0]!, choice[1]!.ToString()!), $"the choice between {us} and {them}");
        }
    }

    private static IEnumerable<Wait> Accepted(bool during)
    {
        var t = Prepare(false);
        if (!during) Always();
        Send(t, 1);
        var sent = Talk(t);
        if (during)
        {
            Morning();
            Check(EmailCards.NeedsAnswer(Letter(t)), "no contest before the cheat");
            Days(3);
            Always();
            Morning(); // The day of the decision, with an offer that would lose.
        }
        Check(Deal(t) == null && sent._isActiveNegolations, "a rival won with offers always accepted");
        GlobalValues.CurrentDate = sent.CheckDate;
        ContractEngine.Instance.TickDueContractOfferReplies();
        DayAdvance.HasBegun();
        Check(IsAgreed(sent), "the player didn't accept");
        Same(during ? 1 : 0, Mails("Two offers for"), "letters about another club");
        yield break;

        static void Always()
        {
            Set(PlusTests.Mod, "Cheats:Enabled", true);
            Set(PlusTests.Mod, "OffersAccepted", true);
        }
    }

    private static IEnumerable<Wait> Place()
    {
        var t = Prepare(false);
        Send(t, t.Wage);
        Morning();
        var bid = Ask(Rules, "Question", Talk(t).Id) ?? throw new TestFailed("no open contest");
        // A likely place above any they can have now, as if better players had joined since.
        var place = Read<object>(bid, "Us").GetType().GetProperty("Place")!;
        place.SetValue(Read<object>(bid, "Us"), Enum.ToObject(place.PropertyType, 4));
        Check(!Improve(Promised("Rotation", "Rotation", 0d)), "a lower promise was accepted");
        Same(t.Wage, Talk(t).Salary, "the wage after a lower promise");
        Check(Improve(NewTerms(0, 0)), "a better wage was refused because of a place nobody promised");
        Same(t.Wage + 1, Talk(t).Salary, "the improved wage");
        yield break;

        bool Improve(object terms) => (bool)Ask(Rules, "Improve", bid, t.Person, t.Wage + 1, 24, terms)!;
    }

    private static IEnumerable<Wait> Unheard()
    {
        var t = Prepare(false);
        Send(t, 1);
        var sent = Talk(t);
        Set(PlusTests.Mod, Rules, false);
        Morning();
        Same((0, 0), (Mails("Two offers for"), Mails("The decision on")), "letters about a bid you never heard of");
        Same(1, sent.RoundNumber, "the game's reply");
        yield break;
    }

    private static IEnumerable<Wait> Mixed(bool olderGame)
    {
        var t = Prepare(false);
        Send(t, 1, SigningBonus);
        Morning();
        var (rival, bonus, _) = TheirOffer();
        var before = (Mine: DataFinances.TransferBudget, Seller: t.Seller, Rival: DataTeams.Get(rival).TransferBudget);
        var slot = SlotController.CurrentSlot;
        var backup = Guid.NewGuid().ToString("N");
        var first = File.ReadAllBytes(PathHere);
        if (olderGame) BackupStorage.Create(backup, BackupType.Manual, slot, GlobalValues.CurrentDate, "Quality test");
        WaitForChoice(t);
        Same(rival, Deal(t)?.TeamInput, "the deal before loading");
        SaveNow();
        var other = olderGame ? File.ReadAllBytes(PathHere) : first;
        foreach (var wait in Load(slot, () =>
        {
            if (olderGame) Check(BackupStorage.Restore(backup, slot), "could not load the older game");
            File.WriteAllBytes(PathHere, other);
        })) yield return wait;
        if (olderGame)
        {
            Check(EmailCards.NeedsAnswer(Letter(t)), "the earlier offer didn't come back");
            HasBonus(t, "in the older game");
            WaitForChoice(t);
        }
        DayAdvance.HasBegun();
        Same(rival, Deal(t)?.TeamInput, "one deal after loading the two files");
        ClauseMarketTests.Arrive(t.Person);
        Alone(t, rival);
        Same((before.Mine, before.Seller + t.Price, before.Rival - t.Price - bonus),
            (DataFinances.TransferBudget, t.Seller, DataTeams.Get(rival).TransferBudget), "the game save decides both payments");
    }

    private static IEnumerable<Wait> Limits()
    {
        var t = Prepare(false);
        Send(t, t.Wage);
        Morning();
        Check(EmailCards.NeedsAnswer(Letter(t)), "no first contest");
        Set(PlusTests.Mod, Rules, false);
        Set(PlusTests.Mod, Rules, true);
        ContractEngine.Instance.DeactivatedOffer(Talk(t));
        Days(28);
        var other = FindTarget(false, t.Id);
        Send(other, other.Wage);
        Morning();
        Same(1, Mails("Two offers for"), "invitations after 29 days");
        ContractEngine.Instance.DeactivatedOffer(Talk(other));
        Send(t, t.Wage);
        Morning();
        Same(1, Mails("Two offers for"), "another contest for the same player after one month");
        ContractEngine.Instance.DeactivatedOffer(Talk(t));
        Send(other, other.Wage);
        Morning();
        Same(2, Mails("Two offers for"), "another player after 30 days");
        yield break;
    }

    private static IEnumerable<Wait> Excluded()
    {
        var t = Prepare(false);
        var staff = Experiments.Staff().First();
        foreach (var (person, kind, academy, round) in new (DataUser, TypeContract, bool, int)[]
        {
            (Renewing(), TypeContract.FULLTIME, false, 0), (t.Person, TypeContract.LOAN, false, 0),
            (t.Person, TypeContract.FULLTIME, true, 0), (staff, TypeContract.FULLTIME, false, 0), (t.Person, TypeContract.FULLTIME, false, 1)
        })
        {
            var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(10), 24, person, GlobalValues.TeamId, t.Wage, t.Price, kind, 0)
                { ToAcademy = academy, RoundNumber = round, IsActiveNegolations = true };
            DataOffers.ContractOffers.Add(offer);
            var due = offer.CheckDate;
            Force(offer);
            var today = GlobalValues.CurrentDate;
            GlobalValues.CurrentDate = due;
            Check(offer._isActiveNegolations && OfferLifecycle.IsOfferDue(offer), $"the game can't answer {person.Id}, {kind}, academy {academy}, round {round}");
            GlobalValues.CurrentDate = today;
            ContractEngine.Instance.DeactivatedOffer(offer);
        }
        Morning();
        Same(0, Mails("Two offers for"), "letters for excluded talks");
        yield break;
    }

    private static IEnumerable<Wait> ShareOfTalks()
    {
        var t = Prepare(false);
        const int count = 400;
        var contests = 0;
        // Each trial starts from the same save before any contest, without loading the scene 400 times.
        var books = DataFinances.Club.Transactions;
        for (var i = 0; i < count; i++)
        {
            var sent = First(t, t.Wage);
            var today = GlobalValues.CurrentDate;
            var due = sent.CheckDate;
            Ask("PlusClauses", "Sent", sent, NewTerms(0, 0), null);
            GlobalValues.CurrentDate = due;
            ContractEngine.Instance.TickDueContractOfferReplies();
            GlobalValues.CurrentDate = today;
            if (sent.RoundNumber == 0)
            {
                contests++;
                var note = books.Snapshot().Single(row => row.Description?.Contains("[QP:rivals:") == true);
                books.Remove(note);
                Ask(Rules, "Open");
            }
            ContractEngine.Instance.DeactivatedOffer(sent);
            foreach (var email in DataEmails.Emails.Snapshot().Where(e => e.IsActive)) DataEmails.Deactivate(email);
            if (i % 20 == 0) yield return Wait.Pause(0f);
        }
        Check(contests is >= 68 and <= 132, $"{contests} of {count} first offers got a rival");
    }
}
