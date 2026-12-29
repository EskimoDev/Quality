using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTalkTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class MoveTests
{
    private const string Store = "PersonCharacter", Titles = "Two titles in 12 months", Stale = "may have changed";
    private const string Highest = "has the highest rating in the five since";

    internal static void Register()
    {
        foreach (var why in new[] { "one title", "one day too old", "24", "second", "at the limit", "off" })
            Test("no change with " + why, () => Young(why));
        foreach (var aim in new[] { -1, 0, 1 }) Test($"two titles at 23 with Aim {aim}", () => Young("", aim));
        Test("a look before the update", Upgrade);
        Test("a title used a year ago", UsedTitle);
        foreach (var why in new[] { "three looks", "0.4", "different leaders", "missing month", "five best", "27", "0.5" })
            Test("overtaken, " + why, () => Behind(why));
        foreach (var why in new[] { "still behind", "caught up", "ordinary aim", "one day early", "already a guide" })
            Test("a year later, " + why, () => Later(why));
        foreach (var why in new[] { "neutral", "notice", "agreement", "promise", "cover", "talks", "deal" })
            Test($"wait until after {why}", () => WaitForLook(why));
        foreach (var tomorrow in new[] { false, true }) Test(tomorrow ? "next day's offer" : "offer on the day", () => Offer(tomorrow));
        foreach (var level in new[] { 14, 15 }) Test($"psychologist at {level}", () => Hint(level));

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: moves " + name, PlusTests.Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    // Supply the monthly observations in the facts section. The usual day loop or a pending load judges them.
    private static string[] Evening(int age, int aim, int roots = 0, int voice = -1)
    {
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1 - GlobalValues.CurrentDate.Day).AddMonths(1).AddDays(-1);
        var five = Start(next: voice);
        var p = P(five[1]);
        p.BirthDate = GlobalValues.CurrentDate.AddDays(1).AddYears(-age);
        PersonOfferTests.Character(p, aim, roots);
        return five;
    }

    private static DateTime Tomorrow => new DateTime(GlobalValues.CurrentDate.Ticks).Date.AddDays(1);
    private static int Day(DateTime date) => (int)(date.Ticks / TimeSpan.TicksPerDay);
    private static int Month(DateTime date) => date.Year * 12 + date.Month;

    private static void Look(JsonNode facts, string[] five, int month, string best, float gap = .5f)
    {
        var ratings = new JsonObject();
        foreach (var id in five) ratings[id] = id == best ? 15f : id == five[1] ? 15f - gap : 14.9f;
        facts["Monthly"]![month.ToString()] = new JsonObject { ["Ratings"] = ratings, ["Best"] = best, ["Gap"] = .1f };
    }

    private static void Winning(JsonNode facts, string[] five, string why = "")
    {
        var date = Tomorrow;
        var id = five[1];
        Look(facts, five, Month(date), why == "second" ? five[0] : id);
        var first = date.AddMonths(-12).AddDays(why == "one day too old" ? -1 : 0);
        var titles = facts["Titles"]!.AsArray();
        titles.Add(new JsonObject { ["Player"] = id, ["Event"] = "first", ["Day"] = Day(first) });
        if (why != "one title") titles.Add(new JsonObject { ["Player"] = id, ["Event"] = "second", ["Day"] = Day(date.AddDays(-1)) });
    }

    private static void Overtaken(JsonNode facts, string[] five, string why)
    {
        var month = Month(Tomorrow);
        for (var i = 4; i < (why == "five best" ? 9 : 10); i++) Look(facts, five, month - i, five[1]);
        for (var i = 0; i < 4; i++)
        {
            if (why == "missing month" && i == 2 || why == "three looks" && i == 3) continue;
            Look(facts, five, month - i, why == "different leaders" && i == 1 ? five[2] : five[0], why == "0.4" && i == 2 ? .4f : .5f);
        }
    }

    private static IEnumerable<Wait> Supply(Action<JsonNode, JsonNode> fill, bool pending = false)
    {
        SaveNow();
        var record = Read();
        fill(record["IglFacts"]!, record);
        if (pending)
        {
            GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
            SaveNow();
            record["Saved"] = Day(new DateTime(GlobalValues.CurrentDate.Ticks));
        }
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
    }

    private static global::Player Page => PlayerStatisticsTabTests.Window;
    private static int Count(string text) => PersonWordsTests.Words().Count(t => GamePartsTests.IsSeen(t) && t.text.Contains(text));

    private static IEnumerable<Wait> Young(string why, int aim = 0)
    {
        var five = Evening(why == "24" ? 24 : 23, why == "at the limit" ? 1 : aim, why == "at the limit" ? -1 : 0);
        var id = five[1];
        Ask(Store, "LearnTerms", id);
        foreach (var wait in Supply((facts, _) => Winning(facts, five, why), pending: why == "")) yield return wait;
        if (why == "off") Set(PlusTests.Mod, "QPPersonality", false);
        if (why != "") Days(1);
        if (why == "off") Enable();
        if (why == "" && aim == 0)
        {
            foreach (var wait in PersonWordsTests.Page(P(id))) yield return wait;
            Same(1, Count(Titles), "the event on the day of the look");
            Same(1, Count(Stale), "yesterday's answer on the day of the look");
            Ask(Store, "LearnTerms", id);
            yield return Wait.Until(() => Count("Terms: ordinary rules") == 1 && Count(Stale) == 0, "today's answer", 5f);
        }
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Days(1);
        foreach (var wait in PersonWordsTests.Page(P(id))) yield return wait;
        Same(1, Count("Contract wishes"), "missing page");
        Same(why == "" ? 1 : 0, Count(Titles), "title events after loading");
        Same(why == "" ? 1 : 0, Count(Stale), "dated term after loading");
        if (why != "") yield break;
        var old = aim switch { -1 => "Release clause", 0 => "Terms: ordinary rules", _ => "Contract length: ordinary rules" };
        var next = aim switch { -1 => "Terms: ordinary rules", 0 => "A promised starting place", _ => "Contract length: short term" };
        Check(Count(old) == 1 && Count(next) == 0, "the page gave away the new answer");
        Ask(Store, "Hide", id, true);
        Ask("PersonTab", "Redraw");
        yield return Wait.Until(() => Count("Hidden") == 1 && Count(Titles) + Count(Stale) == 0, "hidden history", 5f);
        Ask(Store, "Hide", id, false);
        Ask(Store, "SetNeutral", id, true);
        Ask("PersonTab", "Redraw");
        yield return Wait.Until(() => Count("Undo neutral") == 1 && Count(Titles) == 0, "neutral history", 5f);
        Ask(Store, "SetNeutral", id, false);
        Ask("PersonTab", "Redraw");
        yield return Wait.Until(() => Count(Titles) == 1 && Count(Stale) == 1, "history after undo", 5f);
        PopupCreator.Instance.ShowOffer(P(id)); // The offer opens on a page of its own, so look at the player's page again.
        yield return Wait.Pause(1f);
        foreach (var wait in PersonWordsTests.Page(P(id))) yield return wait;
        yield return Wait.Until(() => Count(next) == 1 && Count(Stale) == 0, "new terms after opening talks", 5f);
    }

    private static IEnumerable<Wait> Behind(string why)
    {
        var five = Evening(why == "27" ? 27 : 28, 1);
        var id = five[1];
        var since = Tomorrow.AddMonths(-3).ToString("MMMM yyyy", Translations.Culture);
        Ask(Store, "Learn", id, Choice("PersonTrait", "Voice"));
        foreach (var wait in Supply((facts, record) =>
        {
            Overtaken(facts, five, why);
            record["Words"]!["Clubs"]![GlobalValues.TeamId] = new JsonObject
            {
                [id] = new JsonObject { ["Found"] = new JsonArray(new JsonObject
                {
                    ["Word"] = 6, ["Day"] = Day(Tomorrow) - 1, ["By"] = "Psychologist"
                }) }
            };
        })) yield return wait;
        Days(2);
        foreach (var wait in PersonWordsTests.Page(P(id))) yield return wait;
        Same(1, Count("Contract wishes"), "missing page");
        Same(why == "0.5" ? 1 : 0, Count(Highest), "a change of leader");
        Same(2, Count("Specialist"), "the psychologist's original finding, at the top and in the history");
        Same(why == "0.5" ? 2 : 0, Count(Stale), "date of the finding and of the role answer");
        if (why != "0.5") yield break;
        Same(1, Count($"{P(five[0]).Nick} {Highest} {since}"), "the start of the run");
        P(id).BirthDate = GlobalValues.CurrentDate.AddYears(-29);
        GamePages.OpenPlayer(P(id));
        yield return Wait.Until(() => MainWindows._instance._currentWindow == Page && Page._player?.Id == id, "the player's page", 10f);
        Page._contractButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(.7f);
        bool Says(string text) => Page._contract.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains(text) && GamePartsTests.IsSeen(t));
        Check(!Says("Would do it") && !Says("Would cover"), "a definite answer from the earlier talk");
        var ask = Page._contract.GetComponentsInChildren<Button>().First(b => Caption(b).Equals("Ask", StringComparison.OrdinalIgnoreCase));
        NativeTests.Press(ask.GetComponent<RectTransform>());
        yield return Wait.Until(() => Says("Would do it"), "willing to lead after asking again", 5f);
        foreach (var wait in PersonWordsTests.Page(P(id))) yield return wait;
        yield return Wait.Until(() => Count("Specialist") == 2 && Count(Stale) == 1, "the earlier finding after asking", 5f);
    }

    private static IEnumerable<Wait> Upgrade()
    {
        var five = Evening(22, 0);
        foreach (var wait in Supply((facts, record) =>
        {
            Winning(facts, five);
            Look(facts, five, Month(Tomorrow) - 1, five[1]);
            record.AsObject().Remove("Moves");
        })) yield return wait;
        foreach (var wait in PersonWordsTests.Page(P(five[1]))) yield return wait;
        Same(0, Count(Titles), "a move for an old look");
        Days(1);
        yield return Wait.Until(() => Count(Titles) == 1, "the first new look with the old titles", 5f);
    }

    private static IEnumerable<Wait> UsedTitle()
    {
        var five = Evening(22, 0);
        foreach (var wait in Supply((facts, record) =>
        {
            Winning(facts, five);
            record["Moves"]!["List"]!.AsArray().Add(new JsonObject
            {
                ["Person"] = five[1], ["Trait"] = 1, ["From"] = 0, ["To"] = 1, ["Cause"] = 0,
                ["Day"] = Day(Tomorrow.AddMonths(-12))
            });
        })) yield return wait;
        Days(2);
        foreach (var wait in PersonWordsTests.Page(P(five[1]))) yield return wait;
        Same(1, Count(Titles), "one title used twice");
    }

    private static IEnumerable<Wait> Later(string why)
    {
        var guide = why == "already a guide";
        var five = Evening(30, why == "ordinary aim" ? 0 : 1, voice: guide ? 1 : -1);
        var id = five[1];
        Ask(Store, "LearnTerms", id);
        foreach (var wait in Supply((facts, record) =>
        {
            if (guide) { Overtaken(facts, five, ""); return; }
            var before = Tomorrow.AddMonths(-12).AddDays(why == "one day early" ? 1 : 0);
            record["Moves"]!["List"]!.AsArray().Add(new JsonObject
            {
                ["Person"] = id, ["Trait"] = 3, ["From"] = -1, ["To"] = 0, ["Cause"] = 1,
                ["Day"] = Day(before), ["Mate"] = five[2], ["Since"] = Month(before) - 3
            });
            for (var i = 0; i < 4; i++) Look(facts, five, Month(Tomorrow) - i, five[0], why == "caught up" && i == 0 ? .4f : .5f);
        })) yield return wait;
        Days(2);
        foreach (var wait in PersonWordsTests.Page(P(id))) yield return wait;
        var changed = guide || why == "still behind";
        Same((guide ? 0 : 1) + (changed ? 1 : 0), Count(Highest), "events a year apart");
        Same(changed ? 1 : 0, Count(Stale), "the starting place");
    }

    private static IEnumerable<Wait> WaitForLook(string why)
    {
        var five = Evening(22, 0, voice: why == "cover" ? -1 : 0);
        var id = five[1];
        var next = Tomorrow.AddMonths(1);
        foreach (var wait in Supply((facts, _) =>
        {
            Winning(facts, five);
            facts["Titles"]![0]!["Day"] = Day(Tomorrow.AddMonths(-2));
            Look(facts, five, Month(next), id);
        })) yield return wait;
        var player = P(id);
        object? notice = null;
        DataTalkPromise? promise = null;
        ContractOffer? offer = null;
        switch (why)
        {
            case "neutral": Ask(Store, "SetNeutral", id, true); break;
            case "notice": notice = Ask(Store, "Notify", player) ?? throw new TestFailed("no notice"); break;
            case "agreement": Agree(id); break;
            case "promise": promise = ComingUpTests.Promise(player); break;
            case "cover": Give(id); break;
            case "talks": offer = PlusOfferTests.Offer(player, 10000) ?? throw new TestFailed("no offer"); break;
            case "deal":
                offer = PlusTests.Offer(player, PlusClauseTests.Buyer().Id, 20);
                DataOffers.ContractTransfers.Add(offer);
                break;
        }
        Days(2);
        switch (why)
        {
            case "neutral": Ask(Store, "SetNeutral", id, false); break;
            case "notice":
                Ask(Store, "OpenLetter", notice);
                yield return Wait.Until(() => Card("Agree a price"), "the original terms on the open notice", 10f);
                Ask(Store, "Close", player, notice, null);
                break;
            case "agreement": Days(12); Give(id); break;
            case "promise": DataTalks.Promises.Remove(promise!); break;
            case "cover": Give(five[0]); break;
            case "talks": ContractEngine.Instance.DeactivatedOffer(offer!); break;
            case "deal": DataOffers.ContractTransfers.Remove(offer!); break;
        }
        Days(1);
        foreach (var wait in PersonWordsTests.Page(P(id))) yield return wait;
        Same(0, Count(Titles), "changed while blocked or between looks");
        Days(Day(next) - Day(new DateTime(GlobalValues.CurrentDate.Ticks)));
        yield return Wait.Until(() => Count(Titles) == 1, "still eligible at the next look", 5f);
    }

    private static IEnumerable<Wait> Offer(bool tomorrow)
    {
        var five = Evening(22, 0);
        foreach (var wait in Supply((facts, _) => Winning(facts, five))) yield return wait;
        Days(tomorrow ? 2 : 1);
        PlusOfferTests.On(PlusPlaceTests.Places);
        var player = P(five[1]);
        var offer = PlusOfferTests.Offer(player, Math.Max(30000, 3 * player.ComputeWage(GlobalValues.TeamId, false)))!;
        var terms = PlusPlaceTests.Promised("Rotation", "Starter", -.25);
        terms.GetType().GetProperty("Reference")!.SetValue(terms, 10000);
        Ask("PlusContracts", "Offered", offer, terms, null);
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Same(!tomorrow, PlusPlaceTests.IsAgreed(offer), "rotation instead of a start after two titles");
    }

    private static bool Card(string text) => Active<RectTransform>().Where(r => r.name == "QualityEmailCard")
        .SelectMany(r => r.GetComponentsInChildren<TMP_Text>()).Any(t => t.text.Contains(text));

    private static IEnumerable<Wait> Hint(int level)
    {
        var five = Evening(22, -1);
        var id = five[1];
        foreach (var wait in Supply((facts, record) =>
        {
            Winning(facts, five, "one title");
            facts["Titles"]![0]!["Day"] = Day(Tomorrow.AddDays(-1));
            // Leave less than a day's work on the first finding.
            record["Words"]!["Clubs"]![GlobalValues.TeamId] = new JsonObject
            {
                [id] = new JsonObject { ["Progress"] = 9_300_000_000_000L }
            };
        })) yield return wait;
        var staff = DataStaffs.GetMyStaffByRole(StaffRole.Psychologist) ?? throw new TestFailed("needs a psychologist");
        staff.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        staff.MentalStatus._currentStatus = MentalStatusType.Happy;
        for (var i = 0; i <= 200 && staff.GetAttributeLevel(AttributeType.Psychology) != level; i++)
            staff.Attributes.SetValue(AttributeType.Psychology, i / 10f, false, false);
        Same(level, staff.GetAttributeLevel(AttributeType.Psychology), "psychologist level");
        Days(1);
        var letter = DataEmails.Emails.Snapshot().Single(e => e.Subject == "Player preferences");
        var hint = $"{P(id).Nick} may be about to change: {Titles}.";
        Check(!letter.BodyBeforeContent.Contains(hint), "hint saved in the email");
        Ask("AgreedPage", "OpenEmail", letter);
        yield return Wait.Until(() => Card(P(id).Nick) && Card("Builder"), "the finding", 10f);
        Same(level == 15, Card(hint), "hint with one title left");
        Ask(Store, "Hide", id, true);
        yield return Wait.Until(() => !Card(hint) && !Card($"{P(id).Nick}: Builder"), "hidden player in the letter", 5f);
    }
}
