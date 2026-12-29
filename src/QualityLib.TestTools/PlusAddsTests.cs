using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using BepInEx;
using HarmonyLib;
using TMPro;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusPlaceTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>
/// Four things QP Contracts shows: the world ranking before a player goes, what payment plans take a month, promised places on the Squad page and the
/// core reminder. The command takes their pictures.
/// </summary>
internal static class PlusAddsTests
{
    private const string Reminder = "CoreReminder", Subject = "Our ranking core is at risk", CardMark = "Quality card mark";

    internal static void Register()
    {
        TestCommands.Register("pluspictures", "pluspictures sale|agreed|contract|plan|marks|email: sets the case up and takes shot-plus-<word>.png. Changes the open career, so don't save afterwards.", Pictures);
        Test("the world ranking when the core holds and when it breaks", Ranking);
        Test("the plan of an offer counts once", CountedOnce);
        Test("the offer page says what all plans take a month", PlanLine);
        Test("marks for promised places on the Squad page", Marks);
        Test("the core reminder, once in each window", Reminded);
        Test("parts of the file that aren't known stay", UnknownParts);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("plus adds: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    // The core

    private static List<DataPlayer> Squad() => GlobalValues.DataTeam.GetAllPlayers().Snapshot();

    /// <summary>Those of your main team who are in its ranking core.</summary>
    private static List<DataPlayer> InCore()
    {
        var core = StandingsCore.CoreOf(GlobalValues.DataTeam)?.Cast<Il2CppSystem.Collections.Generic.ICollection<string>>();
        SkipIf(core == null, "your club has no ranking core in this career");
        var players = Squad().Where(p => core!.Contains(p.Id)).ToList();
        SkipIf(players.Count < 3, "your ranking core is broken already");
        return players;
    }

    /// <summary>Takes core players out of the club until three are left, so that the next one to go breaks the core.</summary>
    private static DataPlayer LastThree()
    {
        var (club, core) = (GlobalValues.DataTeam, InCore());
        foreach (var player in core.Skip(3))
        {
            club.MainSquad.Remove(player.Id);
            club.FullSquad.Remove(player.Id);
            player.TeamId = "";
        }
        SkipIf(!StandingsCore.SingleDealBreaksCore(club, core[0].Id), "selling one of three doesn't break the core here");
        return core[0];
    }

    // The sale

    private static IEnumerable<Wait> OpenSale(DataPlayer player)
    {
        PlusClauseTests.Bid(player, PlusClauseTests.Buyer(), 100_000);
        var bid = Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.BidForYours && o.Offer.UserId == player.Id) ?? throw new TestFailed("no bid arrived");
        bid.Email.Content.Actions.Confirm();
        yield return DealPageTests.Opened();
        yield return Wait.Pause(0.5f);
    }

    private static string Row()
    {
        var row = DealPageTests.Part("World ranking") ?? throw new TestFailed("there is no row for the world ranking");
        return string.Join(" | ", row.GetComponentsInChildren<TMP_Text>().Select(t => t.text));
    }

    private static IEnumerable<Wait> Ranking()
    {
        Enable();
        var core = InCore();
        // With four core players any one of them can go, and so can someone outside the core.
        var holds = Squad().FirstOrDefault(p => !StandingsCore.SingleDealBreaksCore(GlobalValues.DataTeam, p.Id) && !DataOffers.HasActiveNegotiations(p) && !ContractEngine.IsOnLoan(p));
        if (holds != null)
        {
            foreach (var wait in OpenSale(holds)) yield return wait;
            Check(Row().Contains("no change"), $"the core holds, but the row says: {Row()}");
            MainWindows._instance.GoBack();
            yield return Wait.Pause(0.5f);
        }
        var leaving = LastThree();
        foreach (var wait in OpenSale(leaving)) yield return wait;
        var facts = CoreBreakWarning.Collect(leaving, GlobalValues.DataTeam);
        Check(Row().Contains("your core breaks"), $"the core breaks, but the row says: {Row()}");
        Check(Row().Contains($"#{facts.PlaceAfter}, {facts.ErsAfter.ToString("N0", Translations.Culture)} points"), $"not the numbers of the game's warning: {Row()}");
    }

    // Monthly costs

    /// <summary>A plan like the made-up one that runs, but still waiting for its offer.</summary>
    private static object Waiting(ContractOffer offer, string player)
    {
        var plan = MadeUpPlan(offer.Id);
        plan["Players"]![0]!["Id"] = player;
        (plan["State"], plan["Started"], plan["Next"], plan["Seen"]) = ("Open", null, null, null);
        (plan["Late"], plan["Sales"], plan["Booked"], plan["Left"]) = (new JsonArray(), new JsonObject(), 0, 1_800_000);
        return Real(plan);
    }

    private static (long Now, long With)? Monthly(ContractOffer? offer, string player, bool isAfterTransfer) =>
        ((long, long)?)Ask("PaymentPlans", "MonthlyWith", offer, player, isAfterTransfer);

    private static string PageText() => string.Join("\n", (Page ?? throw new TestFailed("the page for the contract is gone")).GetComponentsInChildren<TMP_Text>().Select(t => t.text));

    private static IEnumerable<Wait> CountedOnce()
    {
        Enable();
        var player = Renewing();
        var offer = Offer(player, player.Salary) ?? throw new TestFailed("the game made no offer");
        Check(Monthly(offer, player.Id, false) == null, "a row without any plan");

        Plans().Add(Real(MadeUpPlan())); // Runs, $75,000 a month.
        Plans().Add(Waiting(offer, player.Id)); // Waits for this offer, $75,000 more.
        Same((75_000L, 150_000L), Monthly(offer, player.Id, false)!.Value, "with the plan of this offer");
        Same((75_000L, 150_000L), Monthly(null, player.Id, true)!.Value, "in the talks after a transfer");

        PopupCreator.Instance.ShowOffer(Renewing()); // Someone else.
        yield return Opened();
        yield return Wait.Pause(0.5f);
        Check(PageText().Contains("Payment plans a month") && PageText().Contains("$150,000"), "the contract page doesn't show the plans");
    }

    private static IEnumerable<Wait> PlanLine()
    {
        PlanDealTests.Ready(2_000_000);
        Plans().Add(Real(MadeUpPlan()));
        foreach (var wait in PlanDealTests.OpenFor(PlanDealTests.Target())) yield return wait;
        foreach (var wait in PlanDealTests.ChoosePlan(1_800_000)) yield return wait;
        var line = DealPageTests.Part("Plan month")?.GetComponentInChildren<TMP_Text>().text ?? throw new TestFailed("there is no line about all plans");
        Check(line.StartsWith("All plans a month with this one: $135,000. You can pay at most $"), $"the line says: {line}");
    }

    // Promised places

    private static string? MarkOn(DataPlayer player)
    {
        var card = Active<PlayerSquadCard>().FirstOrDefault(c => c._content.activeSelf && c._player?.Id == player.Id) ?? throw new TestFailed($"{player.Nick} has no card");
        var mark = card._content.transform.Find(CardMark);
        return mark == null ? null : string.Join(" | ", mark.GetComponentsInChildren<TMP_Text>().Select(t => t.text));
    }

    private static IEnumerable<Wait> Marks()
    {
        var player = WithPromise("Starter");
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        Same("STARTER | no maps yet", MarkOn(player), "the mark before any map");
        Check(MarkOn(Other(player)) == null, "a mark without a promise");

        Play(10, player);
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        Same("STARTER | 10 of 10 maps", MarkOn(player), "a kept promise");

        Play(30, Other(player));
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        var mark = MarkOn(player);
        Check(mark != null && mark.StartsWith("STARTER | 10 of 40, ") && mark.EndsWith(" short"), $"a promise that is short says: {mark}");

        Set(Mod, Places, false);
        yield return Wait.Pause(0.3f);
        Check(MarkOn(player) == null, "the mark stayed although promised places are off");
    }

    // The reminder

    /// <summary>Every contract of the main team ends on the same day.</summary>
    private static Il2CppSystem.DateTime EndAll(int months)
    {
        var end = GlobalValues.CurrentDate.AddMonths(months);
        var ids = new Il2CppSystem.Collections.Generic.HashSet<string>();
        foreach (var player in Squad().Where(p => p.Contract is { IsContract: true }))
        {
            player.Contract.EndDate = end;
            ids.Add(player.Id);
        }
        SkipIf(!StandingsCore.BreaksCore(GlobalValues.DataTeam, ids.Cast<Il2CppSystem.Collections.Generic.IEnumerable<string>>()), "your club has no ranking core to break");
        return end;
    }

    private static IEnumerable<Wait> Reminded()
    {
        Enable();
        InCore();
        var end = EndAll(5);
        Days(1);
        Same(0, Mails(Subject), "emails with the switch off");

        Set(Mod, Reminder, true);
        yield return Wait.Pause(0.3f);
        Same(1, Mails(Subject), "emails after switching on within 6 months");
        var body = DataEmails.Emails.Snapshot().Last(e => e.Subject?.Contains(Subject) == true).BodyBeforeContent ?? "";
        Check(System.Text.RegularExpressions.Regex.IsMatch(body, @"about #\d+ instead of #\d+\.|lose our place at #\d+\."), $"the email doesn't name the places: {body}");
        Days(1);
        Set(Mod, Reminder, false);
        Set(Mod, Reminder, true);
        Same(1, Mails(Subject), "emails after another day and switching on again");

        GlobalValues.CurrentDate = end.AddDays(-20);
        DayAdvance.HasBegun();
        yield return Wait.Pause(0.3f);
        Same(2, Mails(Subject), "emails within 1 month");
        Days(1);
        Same(2, Mails(Subject), "emails a day later");
    }

    private static IEnumerable<Wait> UnknownParts()
    {
        var book = AccessTools.TypeByName("Quality.PlusContracts+Book") ?? throw new TestFailed("Quality has no book");
        const string warned = "\"CoreWarned\":{\"2030-06-30T00:00:00\":6}", later = "\"Later\":{\"a\":1}";
        var read = JsonSerializer.Deserialize($"{{\"Format\":1,\"Entries\":[],{warned},{later}}}", book) ?? throw new TestFailed("nothing was read");
        var written = JsonSerializer.Serialize(read, book);
        Check(written.Contains(warned) && written.Contains(later), $"parts of the file were lost: {written}");
        yield break;
    }

    // Pictures

    /// <summary>The made-up income of the plan tests is far too high for a picture.</summary>
    private static void Earn(int amount)
    {
        foreach (var booking in DataFinances.Club.Transactions.Snapshot().Where(t => t.Description == "Test")) booking.Amount = amount;
    }

    private static IEnumerable<Wait> Pictures(string[] words)
    {
        Check(InCareer, "open a test career first");
        var which = words.SingleOrDefault() ?? "";
        // With the switches left on, the career asks about Quality Plus. That window would cover the picture and keep pages from opening.
        PlusAnswer.Yes();
        ModMenu.Close();
        yield return Wait.Pause(0.5f);
        switch (which)
        {
            case "sale":
                Enable();
                foreach (var wait in OpenSale(LastThree())) yield return wait;
                break;
            case "agreed":
                On(PlusClauseTests.Clauses);
                var wanted = LastThree();
                PlusClauseTests.Clause(wanted);
                PlusClauseTests.Bid(wanted, PlusClauseTests.Buyer());
                Ask("AgreedPage", "Show", wanted);
                break;
            case "contract":
                // Talks after a fee that is paid monthly, while another plan runs, so that the two sums differ.
                PlanDealTests.Ready(2_000_000);
                Earn(900_000);
                var bid = PlanDealTests.SendDirectly(PlanDealTests.Target(), 400_000);
                PlanDealTests.WithPlan(bid, 600_000);
                Plans().Add(Real(MadeUpPlan()));
                var (agreed, _) = PlanDealTests.Agree(bid);
                // The game's note about the bid covers the pages for two seconds.
                yield return Wait.Until(() => !PopupCreator.Instance._offerSendedPopup.gameObject.activeInHierarchy, "the note that the offer was sent to close", 8f);
                agreed.Email.Content.Actions.Confirm();
                yield return Opened();
                break;
            case "plan":
                PlanDealTests.Ready(2_000_000);
                Earn(900_000);
                Plans().Add(Real(MadeUpPlan()));
                foreach (var wait in PlanDealTests.OpenFor(PlanDealTests.Target())) yield return wait;
                foreach (var wait in PlanDealTests.ChoosePlan(1_800_000)) yield return wait;
                break;
            case "marks":
                // A kept promise, one that is short, and a place in the rotation.
                var starter = WithPromise("Starter");
                var others = Players(20).Where(p => p.Id != starter.Id && GlobalValues.DataTeam.MainSquad.Contains(p.Id)).Take(2).ToList();
                foreach (var (player, place) in others.Zip(new[] { "Starter", "Rotation" }))
                {
                    Add(player);
                    AccessTools.Method(Terms(player)!.GetType(), "Take").Invoke(Terms(player), new[] { Promised(place, place, 0d) });
                }
                Play(16, starter);
                Play(6, others[^1]);
                foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
                break;
            case "email":
                Enable();
                // Three of the core, as most often only some contracts end together.
                var soon = GlobalValues.CurrentDate.AddMonths(5);
                foreach (var player in InCore().Take(3)) player.Contract.EndDate = soon;
                Set(Mod, Reminder, false); // Left on by an earlier run, switching it on wouldn't send anything.
                Set(Mod, Reminder, true);
                var email = DataEmails.Emails.Snapshot().LastOrDefault(e => e.Subject?.Contains(Subject) == true) ?? throw new TestFailed("no reminder arrived");
                Set(Mod, "NewMailPage", true);
                foreach (var wait in MailPageTests.OpenMail()) yield return wait;
                Emails.Open(email);
                break;
            default: throw new TestFailed("give sale, agreed, contract, plan, marks or email");
        }
        yield return Wait.Pause(1.5f); // Photos and cards load by themselves.
        foreach (var wait in Capture(Path.Combine(Paths.BepInExRootPath, $"shot-plus-{which}.png"))) yield return wait;
    }
}
