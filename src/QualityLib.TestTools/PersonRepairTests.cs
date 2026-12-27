using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>QP Personality: days without it, other careers, and matters that end in an unusual way.</summary>
internal static class PersonRepairTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";

    internal static void Register()
    {
        Test("ten days without Quality are a pause", () => Without(10));
        Test("nine weeks without Quality end a matter", () => Without(63));
        Test("characters are back after an error", AfterError);
        Test("a new career in an old slot", OtherCareer);
        Test("one morale step with a file one save behind", SameDay);
        Test("a file of the first build", () => First(10));
        Test("a file of the second build", () => First(11));
        Test("a renewal agreed before the final no", AgreedBefore);
        Test("a start kept after the final no", () => StartAfterNo(true));
        Test("a start not given after the final no", () => StartAfterNo(false));
        Test("a promised starter sent to the academy", AtAcademy);
        Test("settled by a loan, with a release clause", ByLoan);
        foreach (var what in new[] { "ordinary", "short", "academy" }) Test($"a rival's bid matched with the {what} contract", () => Renewal(what));
        Test("an agreed sale that is called off", CalledOff);
        Test("promised places off and on during a notice", OffDuringNotice);
        Test("QP Contracts off and on during a promised start", OffDuringStart);
        Test("26 weeks with a day without promised places", KeptWithPause);
        foreach (var what in new[] { "agreed", "sold", "loaned", "released", "expired", "price" }) Test($"a named team-mate: {what}", () => Mate(what));
        Test("the loyal players cheat with an open date", Loyal);
        Test("a warning from before characters", OldWarning);
        Test("one cut of a clause with characters off afterwards", OneCut);
        Test("a refused bid waits behind a promise", BidWaits);
        Test("nothing final with the option off", NothingFinal);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    private static IEnumerable<Wait> Reload(string? file = null)
    {
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, file == null ? null : () => File.WriteAllText(FileHere, file))) yield return wait;
    }

    // 1. A file older than the save

    private static IEnumerable<Wait> Without(int days)
    {
        var id = PlusTests.Players(1).Single().Id;
        foreach (var wait in Due(new[] { id }, new[] { 1 }, 0, 7)) yield return wait;
        SaveNow();
        var old = File.ReadAllText(FileHere);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(days);
        foreach (var wait in Reload(old)) yield return wait;
        Check((bool)Ask(Store, "Has", id)!, "the characters didn't come back");
        PlusPlaceTests.Days(7);
        Check(!DataPlayers.Get(id).WantsTransfer, "the missed days counted");
        PlusPlaceTests.Days(1);
        Same(days < 57, DataPlayers.Get(id).WantsTransfer, "transfer request after the date");
    }

    private static IEnumerable<Wait> AfterError()
    {
        var id = PlusTests.Players(1).Single().Id;
        Enable();
        SaveNow();
        Ask(Store, "Stop", new Exception("made up by the test"));
        Same(1, Errors.Take().Count, "errors after the made-up one");
        PlusPlaceTests.Days(3);
        foreach (var wait in Reload()) yield return wait;
        Check((bool)Ask(Store, "Has", id)!, "the characters didn't come back");
        DayAdvance.HasBegun();
        SaveNow();
        Same(GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay, (long)Read()["Saved"]!.GetValue<int>(), "the last day saved");
    }

    private static IEnumerable<Wait> OtherCareer()
    {
        var id = PlusTests.Players(1).Single().Id;
        Enable();
        Ask(Store, "Hide", id, true);
        SaveNow();
        var record = Read();
        foreach (var wait in Reload(record.ToJsonString())) yield return wait;
        Same(true, Ask(Store, "Hidden", id), "whether the player is hidden in the same career");
        record["World"] = GlobalValues.WorldSeed == 1 ? 2 : 1;
        foreach (var wait in Reload(record.ToJsonString())) yield return wait;
        Check((bool)Ask(Store, "Has", id)!, "no characters in the new career");
        Same(false, Ask(Store, "Hidden", id), "whether the player is hidden in the new career");
        SaveNow();
        Same(GlobalValues.WorldSeed, Read()["World"]!.GetValue<int>(), "the career in the file");
    }

    // 2. Files of the first builds

    private static IEnumerable<Wait> First(int numbers)
    {
        var id = PlusTests.Players(1).Single().Id;
        Enable();
        SaveNow();
        var record = Read().AsObject();
        foreach (var added in new[] { "Usual", "World", "Saved", "CountedTo", "CountFrom", "Paused", "Outdated", "Clubs" }) record.Remove(added);
        record["Format"] = 1;
        foreach (var (_, row) in record["People"]!.AsObject())
            while (row!.AsArray().Count > numbers) row.AsArray().RemoveAt(row.AsArray().Count - 1);
        var scores = record["People"]![id]!.AsArray().Take(8).Select(n => n!.GetValue<int>()).ToArray();
        for (var i = 0; i < 2; i++)
        {
            foreach (var wait in Reload(i == 0 ? record.ToJsonString() : null)) yield return wait;
            Check((bool)Ask(Store, "Has", id)!, "the characters weren't read");
            Check(scores.SequenceEqual(((int[])Ask(Store, "Row", id)!).Take(8)), "other scores than in the file");
        }
        DayAdvance.HasBegun();
    }

    // 3. A renewal agreed before the final no

    private static bool IsBooked(ContractOffer offer) => DataOffers.ContractTransfers.Snapshot().Any(o => o.Id == offer.Id && o._isActiveNegolations);

    private static IEnumerable<Wait> AgreedBefore()
    {
        var id = PlusTests.Players(20).First(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p)).Id;
        foreach (var wait in Due(new[] { id }, new[] { 1 }, -1, 2)) yield return wait;
        var player = DataPlayers.Get(id);
        ContractOffer Agree()
        {
            var offer = PlusOfferTests.Offer(player, 3 * player.ComputeWage(GlobalValues.TeamId, false)) ?? throw new TestFailed("the game made no offer");
            ContractEngine.Instance.CreateSigningContractEmail(offer);
            return offer;
        }
        var early = Agree();
        var mail = Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.TermsAgreed && o.Offer.Id == early.Id)?.Email;
        SkipIf(mail == null, "the game asked for no confirmation");
        PlusPlaceTests.Days(3);
        Check(!Offers.Pending.Any(o => o.Offer.Id == early.Id), "the agreed terms still wait after the final no");
        early._isActiveNegolations = true; // As if the mail had stayed open.
        ContractEngine.Instance.AddToTransfer(early);
        Check(!IsBooked(early), "a renewal after the final no");
        early._isActiveNegolations = false;
        Set(Mod, "QPPersonality", false);
        var late = Agree();
        if (!IsBooked(late)) ContractEngine.Instance.AddToTransfer(late);
        Check(IsBooked(late), "no renewal with characters off");
    }

    // 4. "Starter" after a final no

    private static IEnumerable<Wait> StartAfterNo(bool kept)
    {
        PlusOfferTests.On(PlusPlaceTests.Places);
        var id = PlusTests.Players(20).First(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p)).Id;
        foreach (var wait in Due(new[] { id }, new[] { 1 }, -1)) yield return wait;
        PlusPlaceTests.Days(1);
        SaveNow();
        var player = DataPlayers.Get(id);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        Answer(player, Key(player), "Start");
        PlusPlaceTests.Play(12, kept ? player : PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(57);
        SaveNow();
        if (kept)
        {
            var offer = PlusOfferTests.Offer(player, 3 * player.ComputeWage(GlobalValues.TeamId, false)) ?? throw new TestFailed("the game made no offer");
            ContractEngine.Instance.CreateSigningContractEmail(offer);
            Check(PlusPlaceTests.IsAgreed(offer), "still no renewal after the promise was kept");
            yield break;
        }
        var fee = player.TransferCost;
        Answer(player, Key(player), "Price", fee);
        var buyer = PlusClauseTests.Buyer();
        buyer.TransferBudget = fee * 2;
        PlusClauseTests.Bid(player, buyer, fee);
        Check(DataOffers.ReturnIsUserInTransfers(player), "no price could be agreed after the broken promise");
    }

    // 5. The academy

    private static IEnumerable<Wait> AtAcademy()
    {
        Enable();
        PlusOfferTests.On(PlusPlaceTests.Places);
        var player = AcademyPromiseTests.Prepare(1).Single();
        player.WantsTransfer = false;
        PlusTests.Add(player);
        var terms = PlusTests.Terms(player)!;
        HarmonyLib.AccessTools.Method(terms.GetType(), "Take").Invoke(terms, new[] { PlusPlaceTests.Promised("Starter", "Starter", 0d) });
        Lean(player, 2, 0);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(3);
        DayAdvance.HasBegun();
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        AcademyPromiseTests.Card(player).MovePlayerToAcademy();
        AcademyPromiseTests.Settle(player);
        var before = PlusPlaceTests.Mails(PersonMailTests.Notice);
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Same(before + 1, PlusPlaceTests.Mails(PersonMailTests.Notice), "letters about a promise to someone at the academy");
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(29);
        Check(player.WantsTransfer, "the academy hid the broken promise");
    }

    // 6. Settled by a loan

    private static DataPlayer Someone() => PlusTests.Players(20).First(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p));

    private static IEnumerable<Wait> ByLoan()
    {
        PlusOfferTests.On(PlusPlaceTests.Places, PlusClauseTests.Clauses);
        var id = Someone().Id;
        PlusClauseTests.Clause(DataPlayers.Get(id), 60000, 400); // No club may use it during the test.
        foreach (var wait in Due(new[] { id }, new[] { 1 }, 0)) yield return wait;
        PlusPlaceTests.Days(1);
        SaveNow();
        var player = DataPlayers.Get(id);
        int? Price() => (int?)Ask("PlusClauses", "Price", player);
        Same(45000, Price(), "the release clause after the missed date");
        PendingOffer? bid = null;
        foreach (var club in Experiments.Rivals().Where(t => !t.IsAcademy && t.GetAllPlayers().Count <= 7
            && t.GetAllPlayers().Snapshot().Count(p => p.Rating >= player.Rating) < 5).Take(20).ToList())
        {
            club.TransferBudget = 1_000_000;
            ContractEngine.Instance.CreateAIOfferToUserPlayer(club, player, 1000, 6, TypeContract.LOAN, 6,
                GlobalValues.CurrentDate.AddDays(1), BuyerUrgency.Low, player.Salary);
            bid = Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.BidForYours && o.IsLoan && o.Offer.UserId == id);
            if (bid != null) break;
        }
        SkipIf(bid == null, "no club wants to borrow the player");
        Answer(player, Key(player), "Loan", mate: bid!.Offer.Id);
        GlobalValues.CurrentDate = bid.Offer.TransferDate;
        ContractEngine.CreateNewContractPlayer(bid.Offer);
        yield return Wait.Pause(.3f);
        Check(ContractEngine.IsOnLoan(player), "the game didn't start the loan");
        Check(!player.WantsTransfer, "the loan settled nothing");
        GlobalValues.CurrentDate = player.Contract.EndDate;
        ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired);
        yield return Wait.Pause(.3f);
        Same(GlobalValues.TeamId, player.TeamId, "the club after the loan");
        Same(60000, Price(), "the release clause after the loan");
    }

    // 7. A yes only for a contract the game would allow

    private static IEnumerable<Wait> Renewal(string what)
    {
        var id = PlusTests.Players(20).Where(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p)).OrderByDescending(p => p.Rating).First().Id;
        foreach (var wait in Due(new[] { id }, new[] { 3 }, 0, 28)) yield return wait;
        var player = DataPlayers.Get(id);
        var least = NegotiationEngine.GetMinAcceptableContractMonths(player);
        SkipIf(what == "short" && least < 2, "any length will do for this player");
        var wage = Math.Max(30000, 3 * player.ComputeWage(GlobalValues.TeamId, false));
        var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(1), what == "short" ? least - 1 : Math.Max(24, least), player, GlobalValues.TeamId, wage, 0, TypeContract.FULLTIME, 0)
        {
            TeamOutput = player.TeamId, ToAcademy = what == "academy",
        };
        offer._isActiveNegolations = true;
        DataOffers.ContractOffers.Add(offer);
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Same(what == "ordinary", PlusPlaceTests.IsAgreed(offer), $"whether the player takes the {what} contract");
    }

    // 8. An agreed sale the game calls off

    private static IEnumerable<Wait> CalledOff()
    {
        var id = Someone().Id;
        foreach (var wait in Due(new[] { id }, new[] { 1 }, -1)) yield return wait;
        PlusPlaceTests.Days(1);
        SaveNow();
        var player = DataPlayers.Get(id);
        var fee = player.TransferCost;
        Answer(player, Key(player), "Price", fee);
        var buyer = PlusClauseTests.Buyer();
        var second = PlusClauseTests.Buyer(buyer.Id);
        buyer.TransferBudget = second.TransferBudget = fee * 2;
        ContractOffer? Sale() => DataOffers.ContractTransfers.Snapshot().SingleOrDefault(o => o.UserId == id && o._isActiveNegolations);
        PlusClauseTests.Bid(player, buyer, fee);
        var first = Sale() ?? throw new TestFailed("the agreed price didn't sell the player");
        first._isActiveNegolations = false; // What the game's own collapse does to the deal.
        DataOffers.ContractTransfers.Remove(first);
        PlusClauseTests.Bid(player, second, fee);
        Same(second.Id, Sale()?.TeamInput, "the buyer after the first sale fell through");
    }

    // 9. and 12. Switches during a matter

    private static IEnumerable<Wait> OffDuringNotice()
    {
        Enable();
        var player = PlusPlaceTests.WithPromise("Starter");
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Set(Mod, PlusPlaceTests.Places, false);
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(35);
        Set(Mod, PlusPlaceTests.Places, true);
        PlusPlaceTests.Days(1);
        Check((bool)Ask("PlusPlaces", "CanSettle", player)!, "the rotation can't be agreed after the pause");
        PlusPlaceTests.Days(30);
        Check(!player.WantsTransfer, "maps from the pause counted");
    }

    private static IEnumerable<Wait> OffDuringStart()
    {
        PlusOfferTests.On(PlusPlaceTests.Places);
        var id = Someone().Id;
        foreach (var wait in Due(new[] { id }, new[] { 1 }, 0)) yield return wait;
        PlusPlaceTests.Days(1);
        SaveNow();
        var player = DataPlayers.Get(id);
        Answer(player, Key(player), "Start");
        var before = PlusPlaceTests.Mails(player.Nick + PersonMailTests.Passed);
        Set(Mod, "QPContracts", false);
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(60);
        Set(Mod, "QPContracts", true);
        PlusPlaceTests.Days(1);
        Same(before, PlusPlaceTests.Mails(player.Nick + PersonMailTests.Passed), "letters about a start during the pause");
    }

    private static IEnumerable<Wait> KeptWithPause()
    {
        Enable();
        var player = PlusPlaceTests.WithPromise("Starter");
        PlusPlaceTests.Play(12, player);
        player.MentalStatus._currentStatus = MentalStatusType.Focused;
        yield return Wait.Pause(.3f);
        int Steps() => player.MentalStatus._history.Snapshot().Count(c => c.Reason == MentalChangeReason.PromiseFulfilled);
        var before = Steps();
        PlusPlaceTests.Days(100);
        Set(Mod, PlusPlaceTests.Places, false);
        PlusPlaceTests.Days(1);
        Set(Mod, PlusPlaceTests.Places, true);
        PlusPlaceTests.Days(81);
        Same(before, Steps(), "the day without promised places counted");
        PlusPlaceTests.Days(1);
        Same(before + 1, Steps(), "the promise kept for 26 weeks");
    }

    // 10. The named team-mate

    private static IEnumerable<Wait> Mate(string what)
    {
        var ids = PlusTests.Players(20).Where(p => !p.WillRetire && !DataOffers.HasActiveNegotiations(p)).Take(2).Select(p => p.Id).ToArray();
        foreach (var wait in Due(ids, new[] { 1, 1 }, 0, 7)) yield return wait;
        SaveNow();
        var record = Read();
        var members = record["Clubs"]![GlobalValues.TeamId]!["Members"]!;
        var today = record["Saved"]!.GetValue<int>();
        void State(string id, int state, string mate, int price) =>
            (members[id]!["Open"]!["State"], members[id]!["Open"]!["Until"], members[id]!["Open"]!["Mate"], members[id]!["Open"]!["Price"]) = (state, today + 182, mate, price);
        var fee = DataPlayers.Get(ids[1]).TransferCost;
        State(ids[0], 5, ids[1], 0);
        State(ids[1], 4, "", fee);
        foreach (var wait in Reload(record.ToJsonString())) yield return wait;
        var (player, mate) = (DataPlayers.Get(ids[0]), DataPlayers.Get(ids[1]));
        var rival = Experiments.Rivals().First(t => !t.IsAcademy && t.GetAllPlayers().Count <= 7);
        switch (what)
        {
            case "agreed": DataOffers.ContractTransfers.Add(PlusTests.Offer(mate, rival.Id, 20)); break;
            case "sold": ContractEngine.CreateNewContractPlayer(PlusTests.Offer(mate, rival.Id)); break;
            case "loaned": ComingUpTests.Lend(mate, GlobalValues.DataTeam, rival); break;
            case "released": ContractEngine.Instance.FirePlayer(mate); break;
            case "expired": ContractEngine.Instance.EndContract(mate, false, DepartureReason.ContractExpired); break;
            case "price":
                var buyer = PlusClauseTests.Buyer();
                buyer.TransferBudget = fee * 2;
                PlusClauseTests.Bid(mate, buyer, fee);
                Check(!DataOffers.ReturnIsUserInTransfers(mate), "the named team-mate was sold without a question");
                Check(Offers.Pending.Any(o => o.Kind == OfferKind.BidForYours && o.Offer.UserId == mate.Id), "the bid isn't left to the player");
                break;
        }
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(2);
        Same(what is "sold" or "loaned" or "released", player.WantsTransfer, $"transfer request with a team-mate {what}");
        if (what == "sold")
        {
            var gone = new DateTime(GlobalValues.CurrentDate.Date.Ticks).AddDays(-1);
            PersonMailTests.CheckLetter(player, gone, true, $"You agreed that {mate.Nick} would stay. That isn't the case any more.",
                "The deadline has passed. It can still be put right until " + gone.AddDays(56).ToString("d MMMM yyyy", Translations.Culture) + ".");
        }
    }

    // 11. The cheat

    private static IEnumerable<Wait> Loyal()
    {
        var id = PlusTests.Players(1).Single().Id;
        foreach (var wait in Due(new[] { id }, new[] { 1 }, 0, 7)) yield return wait;
        var player = DataPlayers.Get(id);
        Set(Mod, "Cheats:Enabled", true);
        Set(Mod, "LoyalPlayers", true);
        PlusPlaceTests.Days(40);
        Set(Mod, "LoyalPlayers", false);
        PlusPlaceTests.Days(7);
        Check(!player.WantsTransfer, "the days with the cheat counted");
        PlusPlaceTests.Days(1);
        Check(player.WantsTransfer, "the date never came");
    }

    // 12. Smaller ones

    private static IEnumerable<Wait> OldWarning()
    {
        var player = PlusPlaceTests.WithPromise("Starter");
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Same(1, PlusPlaceTests.Mails(PlusPlaceTests.Warning), "the warning from QP Contracts alone");
        Enable();
        Lean(player, 2, 1);
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        var before = PlusPlaceTests.Mails(player.Nick + PersonMailTests.Passed);
        PlusPlaceTests.Days(28);
        Same((0, before + 1), (PlusPlaceTests.Mails(PlusPlaceTests.Broken), PlusPlaceTests.Mails(player.Nick + PersonMailTests.Passed)), "letters about the broken promise");
    }

    private static IEnumerable<Wait> OneCut()
    {
        Enable();
        var player = PlusPlaceTests.WithPromise("Starter");
        PlusOfferTests.On(PlusClauseTests.Clauses);
        PlusClauseTests.Clause(player, 60000, 400); // No club may use it during the test.
        Lean(player, 1, 0);
        Lean(player, 2, 0);
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(29);
        Same(45000, (int?)Ask("PlusClauses", "Price", player), "the release clause after the missed date");
        SaveNow();
        Answer(player, Key(player), "Start");
        Set(Mod, "QPPersonality", false);
        for (var i = 0; i < 2; i++)
        {
            PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
            yield return Wait.Pause(.3f);
            if (i == 0) PlusPlaceTests.ToMonday();
            else PlusPlaceTests.Days(28);
        }
        Same(45000, (int?)Ask("PlusClauses", "Price", player), "the release clause after QP Contracts alone");
    }

    private static IEnumerable<Wait> BidWaits()
    {
        Enable();
        var player = PlusPlaceTests.WithPromise("Starter");
        var id = player.Id;
        SaveNow();
        var record = Read();
        var today = record["Saved"]!.GetValue<int>();
        record["Clubs"]![GlobalValues.TeamId] = new JsonObject
        {
            ["LastNotice"] = today + 3, // No other notice before that Monday.
            ["Members"] = new JsonObject { [id] = new JsonObject { ["Open"] = new JsonObject
            {
                ["Id"] = "waiting", ["Cause"] = 3, ["Began"] = today, ["Until"] = today, ["Wage"] = 9000, ["Price"] = 1000, ["Place"] = "Starter"
            } } }
        };
        foreach (var wait in Reload(record.ToJsonString())) yield return wait;
        player = DataPlayers.Get(id);
        int Letters() => PlusPlaceTests.Mails(player.Nick + PersonMailTests.Notice);
        var before = Letters();
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Same(before + 1, Letters(), "the letter about the promise");
        PlusPlaceTests.Play(12, player);
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(31);
        Same(before + 2, Letters(), "the refused bid after the promise was kept");
    }

    private static IEnumerable<Wait> NothingFinal()
    {
        Set(Mod, "PersonFirm", false);
        var id = Someone().Id;
        foreach (var wait in Due(new[] { id }, new[] { 1 }, -1)) yield return wait;
        PlusPlaceTests.Days(1);
        var player = DataPlayers.Get(id);
        Check(player.WantsTransfer, "no transfer request after the missed date");
        PlusPlaceTests.Days(100);
        Check(player.WantsTransfer, "the wish to leave didn't stand after the eight weeks");
        SaveNow();
        Key(player); // Still open.
        PlusPlaceTests.Days(90);
        SaveNow();
        Check(Read()["Clubs"]![GlobalValues.TeamId]!["Members"]![id]!["Open"] == null, "the matter never closed");
        var offer = PlusOfferTests.Offer(player, 3 * player.ComputeWage(GlobalValues.TeamId, false)) ?? throw new TestFailed("the game made no offer");
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Check(PlusPlaceTests.IsAgreed(offer), "a final no with the option off");
    }

    private static IEnumerable<Wait> SameDay()
    {
        Enable();
        var player = PlusPlaceTests.WithPromise("Starter");
        var id = player.Id;
        PlusPlaceTests.Play(12, player);
        player.MentalStatus._currentStatus = MentalStatusType.Focused;
        yield return Wait.Pause(.3f);
        int Steps() => DataPlayers.Get(id).MentalStatus._history.Snapshot().Count(c => c.Reason == MentalChangeReason.PromiseFulfilled);
        var before = Steps();
        PlusPlaceTests.Days(181);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        SaveNow();
        var old = File.ReadAllText(FileHere);
        DayAdvance.HasBegun();
        Same(before + 1, Steps(), "the promise kept for 26 weeks");
        foreach (var wait in Reload(old)) yield return wait;
        DayAdvance.HasBegun();
        Same(before + 1, Steps(), "the same promise with the older file");
    }
}
