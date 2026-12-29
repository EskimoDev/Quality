using System;
using System.Collections;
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

/// <summary>
/// QP Personality: what a change of IGL costs, with and without an agreement, by morale, money and contracts in the game. Morale is written as five
/// numbers, 7 for Happy: the IGL, who follows, and the other three with Voice +1, 0 and -1 unless a test says otherwise.
/// </summary>
internal static class PersonTalkTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";
    internal const string Same7 = "7 7 7 7 7", Now = "5 6 6 6 7", BrokenWord = "4 6 5 6 7";
    internal const int Budget = 1_000_000;
    private static readonly string[] Names = { "IglTalk", "IglBreak", "IglSwitch", "IglFacts" };

    internal static void Register()
    {
        Test("ticked and back without a match", Ticked);
        Test("nothing with the part off", Off);
        Test("change now, a wage paid and two wins", ChangeNow);
        Test("the role back on the last day", () => RoleBack(28, "6 6 7 6 7"));
        Test("the role back a day too late", () => RoleBack(29, "5 5 5 5 7"));
        Test("an IGL who doesn't mind", Relaxed);
        Test("one match, back in the evening", OneMatch);
        Test("two leaders on one day", TwoLeaders);
        Test("three changes and the floor", Floor);
        Test("agreed, a day too early", () => Agreed(13, BrokenWord, 0));
        Test("agreed, the first day", () => Agreed(14, Same7, 1));
        Test("agreed, the last day", () => Agreed(42, Same7, 1));
        Test("agreed, a day too late", () => Agreed(43, "5 5 6 6 7", 0));
        Test("agreed and never changed", Lapsed);
        Test("agreed with somebody else instead", Replaced);
        Test("agreed, then another one leads", () => Broken(20, false));
        Test("agreed, then one match too early", () => Broken(3, true));
        Test("90 days count from the change", Cover);
        Test("saved and loaded around the day", Saved);
        Test("stopped halfway through a change", Halfway);
        Test("the IGL on the bench", Bench);
        Test("the IGL benched by a roster buyout", Bought);
        Test("the role back, then off and on the same day", BackThenOff);
        foreach (var why in new[] { "injured", "sold", "on loan" }) Test($"the IGL {why}", () => Forced(why));
        Test("two weeks off with an agreement", Pause);
        Test("a file from 0.20 with an open notice", OldFile);
        Test("days in an older Quality with an agreement", Gap);
        foreach (var how in new[] { "skipped", "quick", "watched" }) Test($"a series is written down once, {how}", () => Series(how));
        Test("series in a row and the month", Facts);
        Test("no renewal and a wish to leave, by the setting", Refusal);
        Test("no contract at the next club", NextClub);
        foreach (var ours in new[] { false, true }) Test($"no {(ours ? "core" : "roster buyout")} with someone who refuses", () => Core(ours));
        foreach (var setting in new[] { "Off", "NeverAgain" }) Test($"a yes from before, confirmed with {setting}", () => Confirmed(setting));
        foreach (var end in new[] { "its date", "the wage", "the part off" }) Test($"morale waits until {end}", () => Held(end));
        Test("twelve months to the day", () => Twelve(0, "NeverAgain"));
        Test("twelve months by the setting", () => Twelve(1, "TwelveMonths"));
        Test("a price agreed after a break", Price);

        // After the review
        foreach (var on in new[] { false, true }) Test($"the win report counts with the part {(on ? "on" : "off")}", () => Report(on));
        Test("a paid letter in a file that is behind", Behind);
        Test("two steps back on one day", TwoReturns);
        foreach (var first in new[] { false, true }) Test($"the next IGL released {(first ? "before" : "after")} somebody else leads", () => Released(first));
        foreach (var refuses in new[] { false, true }) Test($"an option to buy someone who {(refuses ? "refuses" : "would sign")}", () => Option(refuses));
        Test("no sale at a price that rests", PriceRests);
        Test("no sale at a price from before they left", () => PriceEnds(false));
        Test("one day in an older Quality with an agreement", OneDayGap);
        foreach (var ill in new[] { false, true }) Test($"the IGL {(ill ? "is well again" : "falls ill")} overnight", () => Overnight(ill));
        Test("a second break after twelve months", SecondBreak);
        Test("a wish to leave follows the switches at once", Wishes);
        foreach (var damage in new[] { "an endless hold", "no loss", "half done", "duplicate loss", "duplicate switch" }) Test($"a damaged change, {damage}", () => Damaged(damage));
        Test("ten more entries while a hold is left", ManyEntries);
        Test("90 days as agreed, neutral since then", () => NeutralCover(false));
        Test("a chat and a paid letter on the same day", ChatThenPay);
        foreach (var part in new[] { "QPPersonality", "QualityPlus" }) Test($"open with {part} off and a wish to leave", () => OffAtLoad(part));
        Test("a pause after a gap", PauseAfterGap);
        Test("no sale after leaving and returning during a pause", () => PriceEnds(true));
        foreach (var played in new[] { false, true }) Test($"an old role notice {(played ? "after a breach" : "without a match")}", () => OldRole(played));
        foreach (var evening in new[] { false, true }) Test($"a bad starter in the {(evening ? "evening" : "series")}", () => BadStarters(evening));
        foreach (var field in new[] { "End", "PriceUntil" }) Test($"an impossible break date, {field}", () => BadDate(field));
        Test("90 days after saving in an older Quality", () => NeutralCover(true));
        Test("one start per series in each open career", StartsOnce);
        Test("a pending change the game has already charged", PendingLoss);
        Test("an agreed wage and a payment plan on the same day", LastMoney);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: talk, " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    // The five

    /// <summary>The IGL and the other four with these answers, all Happy. Nobody resists a fall, so each step can be counted.</summary>
    internal static string[] Start(int old = 1, int next = 0, int third = 1, int fourth = 0, int fifth = -1)
    {
        Enable();
        foreach (var player in GlobalValues.DataTeam.GetAllPlayers().Snapshot()) player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        var five = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().OrderByDescending(p => p.IsIGL).ToList();
        SkipIf(five.Count != 5 || !five[0].IsIGL, "needs five starters and an IGL");
        foreach (var (player, voice) in five.Zip(new[] { old, next, third, fourth, fifth }))
        {
            Lean(player, 3, voice);
            (player.WantsTransfer, player.WillRetire) = (false, false);
            player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(36);
            player.Attributes.SetValue(AttributeType.StressResistance, 0f, false, false);
        }
        var ids = five.Select(p => p.Id).ToArray();
        Cheer(ids);
        DataFinances.Club.OperationalBudget = Budget;
        DayAdvance.HasBegun();
        return ids;
    }

    internal static DataPlayer P(string id) => DataPlayers.Get(id);
    private static void Feel(string id, int mood) => P(id).MentalStatus._currentStatus = (MentalStatusType)mood;
    internal static void Cheer(string[] five) { foreach (var id in five) Feel(id, 7); }
    internal static string Moods(string[] five) => string.Join(" ", five.Select(id => (int)P(id).MentalStatus.CurrentStatus));
    internal static int Money => DataFinances.Get(BudgetType.OPERATIONAL);
    internal static void Days(int count) => PlusPlaceTests.Days(count);

    internal static void Give(string id)
    {
        GlobalValues.DataTeam.SetIGL(id);
        Check(P(id).IsIGL, "the game didn't give the role");
    }

    /// <summary>Agrees to what both say in the talk, as the button does.</summary>
    private static bool CanAgree(string id) => (bool)Ask(Store, "AgreeIgl", P(id), Ask(Store, "TalkIgl", P(id)))!;
    internal static void Agree(string id) => Check(CanAgree(id), "nothing could be agreed");

    /// <summary>A real start of a series, and then its result.</summary>
    private static DataMatch Play(bool won)
    {
        var match = MatchSaveTests.ScheduledMatch();
        MatchesEngine.ResolveSeries(match);
        var map = new MapOverallRecord(MapType.Mirage, GlobalValues.CurrentDate) { Id = $"quality-talk-{Guid.NewGuid():N}" };
        MapStatsStorage.Add(map);
        match.AddMapStats(map);
        (match.Team1Score, match.Team2Score, match.IsMatchOver) = (won ? 1 : 0, won ? 0 : 1, true);
        GlobalValues.TodayMatches.Remove(match);
        return match;
    }

    private static void Win()
    {
        Play(true);
        Days(1);
    }

    private static List<object> News() => ((IEnumerable)Ask(Store, "IglToday")!).Cast<object>().ToList();
    private static bool Reply(string id, bool pay) => (bool)Ask(Store, "AnswerIgl", id, pay)!;

    private static IEnumerable<Wait> Reload(Action? inMenu = null)
    {
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, inMenu)) yield return wait;
    }

    private static IEnumerable<Wait> Reload(JsonNode record)
    {
        var text = record.ToJsonString();
        return Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, text));
    }

    // Without an agreement

    private static IEnumerable<Wait> Ticked()
    {
        var five = Start();
        foreach (var id in Enumerable.Reverse(five)) Give(id);
        Days(3);
        Same(Same7, Moods(five), "morale after ticking through all five");
        Check(P(five[0]).IsIGL, "the role moved by itself");
        yield break;
    }

    private static IEnumerable<Wait> Off()
    {
        var five = Start();
        Set(Mod, "QPPersonality", false);
        Check(!CanAgree(five[1]), "an agreement with the part off");
        Give(five[1]);
        Play(false);
        Days(2);
        Same(Same7, Moods(five), "morale after a change with the part off");
        Enable();
        Days(2);
        Same(Same7, Moods(five), "morale about a change from before switching on");
        Give(five[0]);
        Days(1);
        Check(Moods(five) != Same7, "a change with the part on costs nothing, so this proves nothing");
        yield break;
    }

    private static IEnumerable<Wait> ChangeNow()
    {
        var five = Start();
        Give(five[1]);
        Same(Same7, Moods(five), "morale before the day is over");
        Days(1);
        Same(Now, Moods(five), "morale after the change");
        DayAdvance.HasBegun();
        Same(Now, Moods(five), "morale after the same day again");
        var id = Read<string>(News().Single(), "Id");
        Days(10);
        Same(Now, Moods(five), "morale ten days later");

        var wage = P(five[0]).Salary;
        DataFinances.Club.OperationalBudget = wage - 1;
        Check(!Reply(id, true), "paid without the money");
        DataFinances.Club.OperationalBudget = Budget;
        Check(Reply(id, true) && !Reply(id, true), "the wage can't be paid once");
        Same(Budget - wage, Money, "operating budget after the wage");
        Same("6 6 7 6 7", Moods(five), "morale after the wage");

        Win();
        Same("6 6 7 6 7", Moods(five), "morale after one win");
        Feel(five[3], 7); // Back by other ways already.
        Win();
        Same("6 7 7 7 7", Moods(five), "morale after two wins");
        Win();
        Win();
        Same("6 7 7 7 7", Moods(five), "morale after four wins");
        yield break;
    }

    /// <param name="days">Counted from the day of the letter.</param>
    private static IEnumerable<Wait> RoleBack(int days, string expected)
    {
        var five = Start();
        Give(five[1]);
        Days(1);
        var id = Read<string>(News().Single(), "Id");
        Days(days);
        if (days <= 28)
        {
            Check(Reply(id, false) && P(five[0]).IsIGL, "the letter didn't give the role back");
            Same(Now, Moods(five), "morale before the day is over");
        }
        else
        {
            Check(!Reply(id, false) && !Reply(id, true), "the letter can still be answered");
            Give(five[0]);
        }
        Days(1);
        Same(expected, Moods(five), "morale after the role went back");
        yield break;
    }

    private static IEnumerable<Wait> Relaxed()
    {
        var five = Start(old: -1);
        Give(five[1]);
        Days(1);
        Same("7 6 7 6 7", Moods(five), "morale after the change");
        Check(!Reply(Read<string>(News().Single(), "Id"), true), "a letter from someone who doesn't mind");
        yield break;
    }

    private static IEnumerable<Wait> OneMatch()
    {
        var five = Start();
        Give(five[1]);
        Play(false);
        Give(five[0]);
        Days(1);
        Same("6 6 7 6 7", Moods(five), "morale after one match with another IGL");
        Check(!Reply(Read<string>(News().Single(), "Id"), true), "a letter although the role is back");
        Win();
        Win();
        Same(Same7, Moods(five), "morale after two wins");
        yield break;
    }

    private static IEnumerable<Wait> TwoLeaders()
    {
        var five = Start();
        void Both()
        {
            Give(five[1]);
            Play(false);
            Give(five[2]);
            Play(false);
        }
        Both();
        Give(five[0]);
        Days(1);
        Same("6 6 7 6 7", Moods(five), "morale with the role back in the evening");
        Same(1, News().Count, "changes on one day");
        Days(40); // Past the way back.
        Cheer(five);
        Both();
        Days(1);
        Same("5 6 7 6 7", Moods(five), "morale with the second one in the evening");
        Same(1, News().Count, "changes on one day");
        yield break;
    }

    private static IEnumerable<Wait> Floor()
    {
        var five = Start();
        Give(five[1]);
        Days(1);
        Same(Now, Moods(five), "morale after the first change");
        Give(five[3]);
        Days(1);
        Same("4 5 5 5 7", Moods(five), "morale after the second change");
        Give(five[2]);
        Days(1);
        Same("4 4 5 4 7", Moods(five), "morale after the third change");
        Feel(five[1], 2); // As after lost matches.
        Give(five[4]);
        Days(1);
        Check(Moods(five).StartsWith("4 2 "), $"morale went below Nervous: {Moods(five)}");
        yield break;
    }

    // With an agreement

    private static IEnumerable<Wait> Agreed(int days, string expected, int wages)
    {
        var five = Start();
        Agree(five[1]);
        Same((Budget, Same7), (Money, Moods(five)), "money and morale after agreeing");
        Days(days);
        Give(five[1]);
        DataFinances.Club.OperationalBudget = Budget;
        Same(Budget, Money, "money before the day is over");
        Days(1);
        Same(expected, Moods(five), $"morale after a change on day {days}");
        Same(Budget - wages * P(five[0]).Salary, Money, "operating budget");
        Days(3);
        Same((expected, Budget - wages * P(five[0]).Salary), (Moods(five), Money), "morale and money three days later");
        Same(expected == BrokenWord, P(five[0]).WantsTransfer, "a wish to leave");
        if (expected != BrokenWord) yield break;
        Win();
        Win();
        Same("4 7 6 7 7", Moods(five), "morale after two wins");
    }

    /// <summary>All five budgets have a dollar less than the wage and the payment together, so the plan has to wait, also if the player pays it off by hand.</summary>
    private static IEnumerable<Wait> LastMoney()
    {
        const int payment = 75_000;
        var five = Start();
        PlusTests.Enable();
        Agree(five[1]);
        Days(14);
        Give(five[1]);
        var wage = P(five[0]).Salary;
        var plan = PlanTests.Put(Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t)), payment);
        (DataFinances.TransferBudget, DataFinances.UnlocatedBudget, DataFinances.WageBudget, DataFinances.MarketingBudget) = (payment, 0, 0, 0);
        DataFinances.Club.OperationalBudget = wage - 1;
        bool PayOff() => (bool)Ask("PaymentPlans", "PayOff", plan, payment)!;
        Check(!PayOff(), "the plan took the money for tonight's wage");
        Days(1);
        Same((-1, payment), (Money, DataFinances.TransferBudget), "the operating and the transfer budget after the wage, with a payment due");
        DataFinances.Club.OperationalBudget = 0;
        Check(PayOff(), "the plan can't be paid off with the money there either, so this proves nothing");
        Same(0, DataFinances.TransferBudget, "the transfer budget after paying off");
        yield break;
    }

    private static IEnumerable<Wait> Lapsed()
    {
        var five = Start();
        Agree(five[1]);
        Days(42);
        Same(Same7, Moods(five), "morale on the last day");
        Days(1);
        Same("7 6 7 7 7", Moods(five), "morale after the last day");
        Check(P(five[0]).IsIGL && !P(five[0]).WantsTransfer, "the IGL minds too");
        Win();
        Win();
        Same(Same7, Moods(five), "morale after two wins");
        yield break;
    }

    private static IEnumerable<Wait> Replaced()
    {
        var five = Start();
        Agree(five[1]);
        Days(2);
        Agree(five[2]);
        Days(1);
        Same("7 6 7 7 7", Moods(five), "morale after agreeing with somebody else");
        Days(13);
        Give(five[2]);
        DataFinances.Club.OperationalBudget = Budget;
        Days(1);
        Same("7 6 7 7 7", Moods(five), "morale after the change that was agreed last");
        Same(Budget - P(five[0]).Salary, Money, "operating budget");
        yield break;
    }

    private static IEnumerable<Wait> Broken(int days, bool back)
    {
        var five = Start();
        Agree(five[1]);
        Days(days);
        Give(back ? five[1] : five[3]);
        if (back)
        {
            Play(false);
            Give(five[0]);
        }
        DataFinances.Club.OperationalBudget = Budget;
        Days(1);
        Same((BrokenWord, Budget), (Moods(five), Money), "morale and money after breaking the agreement");
        Check(P(five[0]).WantsTransfer, "no wish to leave");
        yield break;
    }

    private static IEnumerable<Wait> Cover()
    {
        var five = Start(next: -1);
        Agree(five[1]);
        Days(14);
        Give(five[1]);
        Days(89);
        Check(P(five[1]).IsIGL, "the cover ended early");
        Same(Same7, Moods(five), "morale during the cover");
        Days(1);
        Check(P(five[0]).IsIGL, "the role didn't go back 90 days after the change");
        Days(3);
        Same(Same7, Moods(five), "morale after the cover ended by its date");
        yield break;
    }

    // Saves

    private static IEnumerable<Wait> Saved()
    {
        var five = Start();
        Agree(five[1]);
        foreach (var wait in Reload()) yield return wait;
        Days(14);
        Give(five[1]);
        DataFinances.Club.OperationalBudget = Budget;
        // The game's own save of a day is written before Quality hears that the day is over.
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        for (var i = 0; i < 2; i++)
        {
            foreach (var wait in Reload()) yield return wait;
            Same((Same7, Budget - P(five[0]).Salary), (Moods(five), Money), $"morale and money after loading {i + 1} times");
            DayAdvance.HasBegun();
        }
        Days(1);
        Give(five[2]);
        Days(1);
        Same("6 6 7 6 7", Moods(five), "morale after a change without an agreement");
        foreach (var wait in Reload()) yield return wait;
        Days(1);
        Same(("6 6 7 6 7", Budget - P(five[0]).Salary), (Moods(five), Money), "morale and money after loading again");
    }

    private static IEnumerable<Wait> PendingLoss()
    {
        var five = Start();
        Give(five[1]);
        DayAdvance.ShouldStop();
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        SaveNow();
        var pending = Read();
        DayAdvance.HasBegun();
        Same(Now, Moods(five), "the first settlement");
        SaveNow();
        foreach (var wait in Reload(pending)) yield return wait;
        Same(Now, Moods(five), "morale after loading the whole pending file without a begun row");
    }

    private static IEnumerable<Wait> Halfway()
    {
        var five = Start();
        Agree(five[1]);
        Days(14);
        Give(five[1]);
        DataFinances.Club.OperationalBudget = Budget;
        SaveNow();
        var before = Read()["IglTalk"]!.ToJsonString();
        Days(1);
        var paid = Budget - P(five[0]).Salary;
        Same(paid, Money, "operating budget");
        SaveNow();
        var record = Read();
        record["IglTalk"] = JsonNode.Parse(before);
        var change = record["IglSwitch"]!["List"]!.AsArray().Single()!;
        change["Done"] = false;
        change["Booked"] = false;
        // The whole file is from the evening before. Otherwise it looks like a day played in an older Quality.
        record["CountedTo"] = record["Saved"]!.GetValue<int>() - 1;
        record["IglSwitch"]!["Day"] = record["Saved"]!.GetValue<int>() - 1;
        foreach (var wait in Reload(record)) yield return wait;
        Days(2);
        Same((Same7, paid), (Moods(five), Money), "morale and money after a change that was only begun");
    }

    private static IEnumerable<Wait> OldFile()
    {
        var five = Start();
        foreach (var wait in Due(new[] { five[1] }, new[] { 5 }, 0, 28)) yield return wait; // Lost the role before the update.
        SaveNow();
        var record = Read();
        foreach (var name in Names) record.AsObject().Remove(name);
        foreach (var wait in Reload(record)) yield return wait;
        Days(1);
        Same(Same7, Moods(five), "morale after opening the old file");
        SaveNow();
        var (key, wage) = (Key(P(five[1])), P(five[1]).Salary);
        DataFinances.Club.OperationalBudget = Budget;
        PersonMatterTests.Answer(P(five[1]), key, "Pay");
        Same((Budget - wage, Same7), (Money, Moods(five)), "money and morale after the old notice");
        Give(five[1]);
        Days(1);
        Same(Now, Moods(five), "morale after a new change");
    }

    private static IEnumerable<Wait> OldRole(bool played)
    {
        var five = Start();
        foreach (var wait in Due(new[] { five[2] }, new[] { 5 }, 0, 28)) yield return wait;
        Days(1);
        SaveNow();
        Agree(five[1]);
        if (played)
        {
            Give(five[1]);
            Play(false);
        }
        PersonMatterTests.Answer(P(five[2]), Key(P(five[2])), "Role");
        Check(P(five[2]).IsIGL, "the old notice didn't give the role back");
        Days(1);
        Same((played ? BrokenWord : Same7, played), (Moods(five), P(five[0]).WantsTransfer), "the earlier series and the free handover");
    }

    private static IEnumerable<Wait> Gap()
    {
        var five = Start();
        Agree(five[1]);
        SaveNow();
        var early = Read();
        Days(5);
        SaveNow();
        var record = Read();
        foreach (var name in Names) record[name] = JsonNode.Parse(early[name]!.ToJsonString());
        foreach (var wait in Reload(record)) yield return wait;
        Days(1);
        Same(Same7, Moods(five), "morale after the days in between");
        Give(five[1]);
        Days(1);
        Same(Now, Moods(five), "morale after a change, with the agreement gone");
        Check(!P(five[0]).WantsTransfer, "an agreement from before the gap was broken");
    }

    private static IEnumerable<Wait> Pause()
    {
        foreach (var early in new[] { false, true })
        {
            var five = Start();
            Agree(five[1]);
            Days(4);
            Set(Mod, "QPPersonality", false);
            Days(14);
            Enable();
            Days(early ? 9 : 10);
            Give(five[1]);
            Days(1);
            Same(early ? BrokenWord : Same7, Moods(five), $"morale {(early ? 13 : 14)} days after agreeing, without the pause");
            foreach (var wait in Fresh(null)) yield return wait;
        }
    }

    // Nobody's choice

    private static IEnumerable<Wait> Bench()
    {
        foreach (var named in new[] { false, true })
        {
            var five = Start();
            // The game picks by these three.
            foreach (var skill in new[] { 7, 8, 9 })
                foreach (var id in five) P(id).Attributes.SetValue((AttributeType)skill, id == five[1] ? 20 : 1, false, false);
            var team = GlobalValues.DataTeam;
            team.RemovePlayerFromMainSquad(five[0]);
            Check(P(five[1]).IsIGL, "the game picked somebody else");
            Days(3);
            Same(Same7, Moods(five), "morale while the game covers");
            if (named) Give(five[2]);
            else team.AddPlayerToMainSquad(five[0]);
            Days(1);
            Same(named ? "5 6 7 6 7" : Now, Moods(five), named ? "morale after naming somebody else" : "morale after coming back without the role");
            foreach (var wait in Fresh(null)) yield return wait;
        }
    }

    /// <summary>The game chooses the five after a buyout, and who leads them. The IGL from before is back later, without the role.</summary>
    private static IEnumerable<Wait> Bought()
    {
        var (seller, players) = CoreTests.Target(person: true);
        var three = players.Take(3).ToList();
        var old = Start()[0];
        DataFinances.Club.OperationalBudget = 10_000_000;
        var offer = CoreTests.MustSend(seller, three);
        var letter = CoreTests.Letter(offer);
        for (var skill = 1; skill <= 9; skill++) P(old).Attributes.SetValue((AttributeType)skill, 1, false, false); // The game keeps the best.
        CoreTests.Confirm(letter);
        CoreTests.Sold(offer, three);
        yield return Wait.Pause(.3f);

        var team = GlobalValues.DataTeam;
        SkipIf(team.MainSquad.Contains(old), "the game kept the IGL in the five");
        var cover = team.GetMainSquadPlayers().Snapshot().Single(p => p.IsIGL).Id;
        var letters = PlusPlaceTests.Mails(P(old).Nick + PersonMailTests.Notice);
        Feel(old, 7); // The sale can move it by itself.
        Days(1);
        Quiet("the day after the buyout");

        // As the game does it once a starter's contract ends: the first one on the bench comes in, and the role stays where it is.
        team.MainSquad.Remove(team.MainSquad.Snapshot().First(id => id != cover));
        team.MainSquad.Add(old);
        Days(1);
        Check(P(cover).IsIGL && !P(old).IsIGL, "the role moved, so this proves nothing");
        Quiet("back in the five without the role");

        void Quiet(string when) => Same((7, letters), ((int)P(old).MentalStatus.CurrentStatus, PlusPlaceTests.Mails(P(old).Nick + PersonMailTests.Notice)), $"morale and letters of the IGL from before, {when}");
    }

    /// <summary>The pause makes the one who is back the settled IGL before the day is over. The old letter still has to end.</summary>
    private static IEnumerable<Wait> BackThenOff()
    {
        var five = Start();
        Give(five[1]);
        Days(1);
        var id = Read<string>(News().Single(), "Id");
        Give(five[0]);
        Set(Mod, "QPPersonality", false);
        Enable();
        Days(1);
        Same("6 6 7 6 7", Moods(five), "morale after the role went back");
        Give(five[2]);
        Days(1);
        Check(Read<string>(News().Single(), "Id") != id, "the next change wasn't settled");
        Check(!Reply(id, true) && !Reply(id, false), "the letter about the role that was given back can still be answered");
        Same((Budget, true), (Money, P(five[2]).IsIGL), "money and the role after the old letter");
        yield break;
    }

    private static IEnumerable<Wait> Forced(string why)
    {
        var five = Start();
        Agree(five[2]);
        Days(2);
        var (player, rest) = (P(five[0]), five.Skip(1).ToArray());
        if (why == "injured") player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        else if (why == "sold") ContractEngine.CreateNewContractPlayer(PlusTests.Offer(player, PersonRoleTests.Rival()));
        else ComingUpTests.Lend(player, GlobalValues.DataTeam, DataTeams.Get(PersonRoleTests.Rival()));
        yield return Wait.Pause(.3f);
        Cheer(rest); // A sale can move the others by itself.
        Give(five[1]);
        Days(3);
        Same("7 7 7 7", Moods(rest), "morale of the others");
        if (why == "injured") Same(7, (int)player.MentalStatus.CurrentStatus, "morale of the IGL");
        Check(Ask(Store, "BreakWith", five[0]) == null, "an agreement was broken");
    }

    // The quiet records

    private static List<JsonNode> Written(string match)
    {
        SaveNow();
        var facts = Read()["IglFacts"]!;
        return facts["Started"]!.AsArray().Concat(facts["Series"]!.AsArray()).Where(s => s!["Id"]!.GetValue<string>() == match).Select(s => s!).ToList();
    }

    private static IEnumerable<Wait> Series(string how)
    {
        var five = Start();
        Give(five[1]);
        var match = MatchSaveTests.ScheduledMatch();
        var id = match.Id;
        var chance = MatchesEngine.GetTeamOneSeriesChance(match);
        Same(0, Written(id).Count, "a preview was written down");
        if (how == "skipped")
        {
            GlobalValues.CurrentMatch = null;
            CalendarController.Instance.ClickContinue(true);
            yield return Wait.Until(() => CalendarController.Instance?.IsDayInProgress == false, "the skip to stop on the match", 10f);
        }
        else if (how == "quick")
        {
            GlobalValues.CurrentMatch = match;
            MatchesEngine.PrepareSquadsForMatch(match);
            MatchesEngine.Instance.FastSimulation();
            yield return Wait.Pause(.5f);
        }
        else
        {
            foreach (var wait in MatchSaveTests.StartWatched(match)) yield return wait;
            yield return Wait.Pause(2f); // Nobody can leave before the match page has finished opening. The other tests read the save here.
            foreach (var wait in MatchSaveTests.LeaveWatched()) yield return wait;
        }
        foreach (var result in Active<WinLossPopup>()) result.gameObject.SetActive(false);
        yield return AutosaveTests.WriterIdle();
        Check(MatchStorage.Get(id).IsMatchOver, "the match wasn't played");
        var written = Written(id);
        Same(1, written.Count, "times the series was written down");
        Same(five[1], written[0]["Leader"]!.GetValue<string>(), "who led");
        Check(Math.Abs(written[0]["Chance"]!.GetValue<float>() - chance) < .02f, "another chance to win than the game's before the match");
    }

    private static IEnumerable<Wait> StartsOnce()
    {
        Start();
        var first = MatchSaveTests.ScheduledMatch();
        var second = MatchSaveTests.ScheduledMatch();
        var (id, other) = (first.Id, second.Id);
        GlobalValues.CurrentMatch = null;
        SaveNow();
        var calls = new List<string>();
        void Count(DataMatch match) => calls.Add(match.Id);
        GameEvents.MatchStarting += Count;
        try
        {
            MatchesEngine.ResolveSeries(first);
            MatchesEngine.ResolveSeries(first);
            MatchesEngine.ResolveSeries(second);
            Check(calls.SequenceEqual(new[] { id, other }), "a repeated or missing start");
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
            calls.Clear();
            var resumed = MatchStorage.Get(other);
            (resumed.IsMatchOver, resumed.ByTechicalIssue) = (true, true); // As saved by StartSimulation.
            GameEvents.IsStarting(resumed);
            Same(0, calls.Count, "a second start for a watched match on resume");
            MatchesEngine.ResolveSeries(MatchStorage.Get(id));
            Check(calls.SequenceEqual(new[] { id }), "no fresh start after restoring the pre-match save");
        }
        finally { GameEvents.MatchStarting -= Count; }
    }

    private static IEnumerable<Wait> Facts()
    {
        var five = Start();
        var best = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().OrderByDescending(p => RatingEngine.GetRoleFreeRating(p)).First().Id;
        var first = Play(true).Id;
        Days(1);
        Play(false);
        Days(1);
        SaveNow();
        var facts = Read()["IglFacts"]!;
        Same((five[0], 2), (facts["LedBy"]!.GetValue<string>(), facts["Led"]!.GetValue<int>()), "series in a row for the IGL");
        Same("True, False", string.Join(", ", facts["Series"]!.AsArray().Select(s => s!["Won"]!.GetValue<bool>())), "results");
        Same(string.Join(",", five.OrderBy(id => id)), string.Join(",", facts["Series"]![0]!["Five"]!.AsArray().Select(id => id!.GetValue<string>()).OrderBy(id => id)), "the five");
        Check(five.All(id => facts["Starts"]![id] != null), "a first series is missing");
        Same(best, facts["Monthly"]!.AsObject().First().Value!["Best"]!.GetValue<string>(), "the highest rating without the role");
        Give(five[1]);
        Days(1);
        SaveNow();
        Same(0, Read()["IglFacts"]!["Led"]!.GetValue<int>(), "series in a row for a new IGL");
        Same(1, Written(first).Count, "times the first series is there");
        yield break;
    }

    // The break

    /// <summary>An agreement broken three days after it was made, with the day settled.</summary>
    internal static string[] Break(int voice = 1)
    {
        var five = Start(old: voice);
        Agree(five[1]);
        Days(3);
        Give(five[1]);
        Days(1);
        return five;
    }

    private static ContractOffer Offer(string id)
    {
        var player = P(id);
        player.WantsTransfer = false;
        return PlusOfferTests.Offer(player, player.ComputeWage(GlobalValues.TeamId, false) * 3) ?? throw new TestFailed("the game made no offer");
    }

    /// <summary>The offer is asked about with each setting, and answered with the one that refuses.</summary>
    private static void Refused(ContractOffer offer, string what)
    {
        Set(Mod, "PersonBroken", "Off");
        Check(!Negotiations.IsRefused(offer), $"{what} refused with the setting off");
        foreach (var setting in new[] { "TwelveMonths", "NeverAgain" })
        {
            Set(Mod, "PersonBroken", setting);
            Check(Negotiations.IsRefused(offer), $"{what} not refused with {setting}");
        }
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Check(!PlusPlaceTests.IsAgreed(offer), $"{what} agreed at three times the wage");
    }

    private static IEnumerable<Wait> Refusal()
    {
        var five = Break();
        var old = five[0];
        Check(P(old).WantsTransfer, "no wish to leave");
        foreach (var (setting, leaves) in new[] { ("TwelveMonths", false), ("NeverAgain", true), ("Off", false), ("NeverAgain", true) })
        {
            Set(Mod, "PersonBroken", setting);
            Days(1);
            Same(leaves, P(old).WantsTransfer, $"a wish to leave with {setting}");
        }
        Check(!CanAgree(old), "someone who refuses agreed about the role");
        foreach (var wait in Reload()) yield return wait;
        Same(BrokenWord, Moods(five), "morale after loading");
        Refused(Offer(old), "a renewal");
        var other = Offer(five[2]);
        ContractEngine.Instance.CreateSigningContractEmail(other);
        Check(PlusPlaceTests.IsAgreed(other), "a team-mate refuses as well, so this proves nothing");
    }

    private static IEnumerable<Wait> NextClub()
    {
        var old = Break()[0];
        ContractEngine.Instance.FirePlayer(P(old));
        yield return Wait.Pause(.3f);
        P(old).DaysAsFreeAgent = 60;
        DataOffers.ReleasedByUserBans.Clear(); // The game makes no offer to a player you released in the last 30 days.
        var first = Offer(old);
        Check(Negotiations.IsRefused(first), "a free agent who refused came back");
        ContractEngine.Instance.DeactivatedOffer(first);
        GlobalValues.SetTeam(DataTeams.Get(PersonRoleTests.Rival()));
        Days(1);
        Refused(Offer(old), "a contract at the next club");
    }

    /// <summary>The yes is there and only waits for the click, as the setting was off until then.</summary>
    private static IEnumerable<Wait> Confirmed(string setting)
    {
        Set(Mod, "PersonBroken", "Off");
        var old = Break()[0];
        var offer = Offer(old);
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        var mail = Offers.Pending.FirstOrDefault(o => o.Kind == OfferKind.TermsAgreed && o.Offer.Id == offer.Id)?.Email;
        SkipIf(mail == null, "the game asked for no confirmation");
        Set(Mod, "PersonBroken", setting);
        mail!.Content.Actions.Confirm();
        yield return Wait.Pause(.3f);
        Same(setting == "Off", DataOffers.ContractTransfers.Snapshot().Any(o => o.UserId == old), $"a contract booked by the click with {setting}");
    }

    // The game's own recovery

    /// <summary>The game's daily chance to lift low morale, often enough that nobody is left out by luck.</summary>
    private static void Recover(IEnumerable<string> people)
    {
        var users = new Il2CppSystem.Collections.Generic.List<DataUser>();
        foreach (var id in people) users.Add(P(id));
        for (var i = 0; i < 500; i++) UserEventEngine.Instance.ApplyMoraleDrift(users);
    }

    private static IEnumerable<Wait> Held(string end)
    {
        var five = Start();
        var other = Experiments.Rivals().First(t => t.GetMainSquadPlayers().Count == 5).GetMainSquadPlayers().Snapshot()[0].Id;
        Give(five[1]);
        Days(1);
        Feel(other, 5);
        Recover(five.Append(other));
        Same(Now, Moods(five), "morale after the game's own recovery");
        Same(7, (int)P(other).MentalStatus.CurrentStatus, "morale at another club, or this proves nothing");

        if (end == "the wage")
        {
            Check(Reply(Read<string>(News().Single(), "Id"), true), "the wage wasn't paid");
            Recover(five);
            Same("7 6 7 6 7", Moods(five), "morale after the wage and the game's recovery");
            P(five[1]).ApplyMentalShift(1, MentalChangeReason.PositiveDialog);
            Same("7 7 7 6 7", Moods(five), "morale after a talk");
            yield break;
        }
        if (end == "the part off") Set(Mod, "QPPersonality", false);
        else
        {
            Days(28);
            Recover(five);
            Same(Now, Moods(five), "morale on the last day");
            Days(1);
        }
        Recover(five);
        Same(Same7, Moods(five), "morale once nothing holds it");
    }

    private static IEnumerable<Wait> Core(bool ours)
    {
        var (seller, players) = CoreTests.Target(person: true);
        var (club, three) = (seller.Id, players.Take(3).Select(p => p.Id).ToArray());
        Start();
        DataFinances.Club.OperationalBudget = 10_000_000;
        SaveNow();
        var record = Read();
        var today = record["Saved"]!.GetValue<int>();
        record["IglBreak"]!["List"] = new JsonArray(new JsonObject { ["Person"] = three[0], ["Day"] = today, ["Lasting"] = true, ["End"] = today + 365 });
        foreach (var wait in Reload(record)) yield return wait;
        RosterBuyoutOffer? Send() => ours ? RosterBuyouts.Send(DataTeams.Get(club), three.Select(P).ToList(), 1f) : CoreTests.Send(DataTeams.Get(club), three.Select(P));
        Check(Send() == null, "a bid went out for someone who refuses");
        Set(Mod, "PersonBroken", "Off");
        var offer = Send();
        SkipIf(offer == null, "the game itself refuses this bid");
        var letter = CoreTests.Letter(offer!);
        Set(Mod, "PersonBroken", "NeverAgain");
        CoreTests.Confirm(letter);
        yield return Wait.Pause(.3f);
        Check(three.All(id => P(id).TeamId == club), "the sale went through with someone who refuses");
    }

    private static IEnumerable<Wait> Twelve(int voice, string setting)
    {
        var broken = GlobalValues.CurrentDate.AddDays(3);
        var old = Break(voice)[0];
        Set(Mod, "PersonBroken", setting);
        Days(1);
        Check(!P(old).WantsTransfer, "a wish to leave after a break of 12 months");
        GlobalValues.CurrentDate = broken.AddMonths(12);
        DayAdvance.HasBegun();
        var offer = Offer(old);
        Check(Negotiations.IsRefused(offer), "a yes on the last day");
        Days(1);
        Check(!Negotiations.IsRefused(offer), "a no after the last day");
        yield break;
    }

    private static IEnumerable<Wait> Price()
    {
        var old = Break()[0];
        var fee = P(old).TransferCost;
        Check((bool)Ask(Store, "AgreePrice", P(old), fee)!, "no price could be agreed");
        Days(1);
        Check(!P(old).WantsTransfer, "a wish to leave with a price agreed");
        foreach (var wait in Reload()) yield return wait;
        var buyer = PlusClauseTests.Buyer();
        buyer.TransferBudget = fee * 2;
        PlusClauseTests.Bid(P(old), buyer, fee);
        var move = DataOffers.ContractTransfers.Snapshot().SingleOrDefault(o => o.UserId == old && o._isActiveNegolations);
        Same(fee, move?.TransferPrice ?? 0, "the price of the sale");
    }

    // After the review

    /// <summary>The report has a test of its own, which is skipped if another mod changes the results. A hook of ours outside the library looks like one. Start makes no result.</summary>
    private static IEnumerable<Wait> Report(bool on)
    {
        Enable();
        Set(Mod, "QPPersonality", on);
        var ours = HarmonyLib.AccessTools.GetDeclaredMethods(typeof(MatchesEngine)).Where(m => m.Name != "Start" && HarmonyLib.Harmony.GetPatchInfo(m)?.Owners.Any(o => o == Mod || o.StartsWith(Mod + ".")) == true);
        Same("", string.Join(", ", ours.Select(m => m.Name)), "functions for results with a hook of Quality's own");
        foreach (var wait in WinRecordTests.Record()) yield return wait;
    }

    /// <summary>The game was saved after the wage, but our file wasn't.</summary>
    private static IEnumerable<Wait> Behind()
    {
        var five = Start();
        Give(five[1]);
        Days(1);
        var id = Read<string>(News().Single(), "Id");
        SaveNow();
        var open = Read()["IglSwitch"]!.ToJsonString();
        Check(Reply(id, true), "the wage wasn't paid");
        Same("6 6 7 6 7", Moods(five), "morale after the wage");
        SaveNow();
        var record = Read();
        record["IglSwitch"] = JsonNode.Parse(open);
        foreach (var wait in Reload(record)) yield return wait;
        Days(1);
        DataFinances.Club.OperationalBudget = Budget;
        Check(!Reply(id, true) && !Reply(id, false), "a paid letter can be answered again");
        Same(("6 6 7 6 7", Budget, true), (Moods(five), Money, P(five[1]).IsIGL), "morale, money and the role after a second answer");
    }

    private static IEnumerable<Wait> ChatThenPay()
    {
        var five = Start();
        Give(five[1]);
        Days(1);
        var id = Read<string>(News().Single(), "Id");
        foreach (var i in new[] { 0, 2 }) P(five[i]).ApplyMentalShift(1, MentalChangeReason.PositiveDialog);
        Same("6 6 7 6 7", Moods(five), "morale after a chat");
        Check(Reply(id, true) && !Reply(id, true), "the letter wasn't paid exactly once");
        Same((Budget - P(five[0]).Salary, "7 6 7 6 7"), (Money, Moods(five)), "money and morale after the letter");
        yield break;
    }

    private static IEnumerable<Wait> TwoReturns()
    {
        var five = Start();
        Give(five[1]);
        Days(1);
        Give(five[4]);
        Days(1);
        Same("4 5 5 5 6", Moods(five), "morale after two changes");
        Win();
        Win();
        Same("5 7 6 7 7", Moods(five), "morale after two wins, with a step back for each change");
        yield break;
    }

    private static IEnumerable<Wait> Released(bool first)
    {
        var five = Start();
        var old = five[0];
        Agree(five[1]);
        if (!first)
        {
            Give(five[3]);
            Play(false);
            Give(old);
        }
        ContractEngine.Instance.FirePlayer(P(five[1]));
        yield return Wait.Pause(.3f);
        Cheer(five.Where(id => id != five[1]).ToArray()); // The release can move the others by itself.
        if (first) Give(five[3]);
        Days(1);
        Same((first ? 5 : 4, !first), ((int)P(old).MentalStatus.CurrentStatus, P(old).WantsTransfer), "morale of the IGL and the wish to leave");
        Same(!first, Ask(Store, "BreakWith", old) != null, "a broken agreement");
    }

    private static IEnumerable<Wait> Option(bool refuses)
    {
        var (player, owner, budget, _) = PlusLoanTests.Borrowed();
        var (id, home) = (player.Id, owner.Id);
        Enable();
        Set(Mod, "PersonBroken", refuses ? "NeverAgain" : "Off");
        DayAdvance.HasBegun();
        SaveNow();
        var record = Read();
        var today = record["Saved"]!.GetValue<int>();
        record["IglBreak"]!["List"] = new JsonArray(new JsonObject { ["Person"] = id, ["Day"] = today, ["Lasting"] = true, ["End"] = today + 365 });
        foreach (var wait in Reload(record)) yield return wait;
        Ask("PlusLoans", "Choose", P(id), true);
        PlusLoanTests.LastDay(P(id));
        Check(PlusLoanTests.IsAt(P(id), refuses ? DataTeams.Get(home) : GlobalValues.DataTeam), refuses ? "someone who refuses was bought" : "nobody was bought, so this proves nothing");
        Same(refuses, DataFinances.TransferBudget == budget, "whether the transfer budget is untouched");
        Same(refuses ? 1 : 0, PlusPlaceTests.Mails("was not bought"), "letters that say why");
    }

    /// <summary>Whether a bid sells them at once. One that waits for your answer, as usual, is turned down here.</summary>
    private static bool IsSold(string id, int price)
    {
        var buyer = PlusClauseTests.Buyer();
        buyer.TransferBudget = price * 2;
        PlusClauseTests.Bid(P(id), buyer, price);
        if (DataOffers.ContractTransfers.Snapshot().Any(o => o.UserId == id && o._isActiveNegolations)) return true;
        PlusClauseTests.CloseOrdinary(P(id));
        return false;
    }

    private static int AgreePrice(string id)
    {
        var price = P(id).TransferCost;
        Check((bool)Ask(Store, "AgreePrice", P(id), price)!, "no price could be agreed");
        return price;
    }

    private static IEnumerable<Wait> PriceRests()
    {
        var old = Break()[0];
        var price = AgreePrice(old);
        foreach (var setting in new[] { "Off", "TwelveMonths" })
        {
            Set(Mod, "PersonBroken", setting);
            Check(!IsSold(old, price), $"sold at a price nobody sees with {setting}");
        }
        Set(Mod, "PersonBroken", "NeverAgain");
        Check(IsSold(old, price), "not sold with the price back, so this proves nothing");
        yield break;
    }

    private static IEnumerable<Wait> PriceEnds(bool paused)
    {
        var old = Break()[0];
        var price = AgreePrice(old);
        if (paused) Set(Mod, "QPPersonality", false);
        ContractEngine.Instance.FirePlayer(P(old));
        yield return Wait.Pause(.3f);
        if (paused) Days(31);
        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(P(old), GlobalValues.TeamId));
        yield return Wait.Pause(.3f);
        Check(P(old).TeamId == GlobalValues.TeamId, "the player didn't come back");
        if (paused) Enable();
        P(old).TransferLockUntil = GlobalValues.CurrentDate.AddDays(-1);
        Check(!IsSold(old, Math.Max(price, P(old).TransferCost)), "sold at the price from the time before");
        Check(IsSold(old, AgreePrice(old)), "not sold at a new price either, so this proves nothing");
    }

    /// <summary>The older one counted the day and kept our parts as they were.</summary>
    private static IEnumerable<Wait> OneDayGap()
    {
        var five = Start();
        Agree(five[1]);
        Give(five[3]);
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        SaveNow();
        var record = Read();
        record["CountedTo"] = record["Saved"]!.GetValue<int>();
        foreach (var wait in Reload(record)) yield return wait;
        Days(1);
        Same((Same7, false), (Moods(five), P(five[0]).WantsTransfer), "morale and a wish to leave after a day nobody counted");
    }

    private static IEnumerable<Wait> Overnight(bool ill)
    {
        var five = Start();
        void Feels(bool well) => P(five[0]).PhysicalStatus.CurrentStatus = well ? PhysicalStatusType.Active : PhysicalStatusType.Injured;
        Feels(!ill);
        Give(five[1]);
        DayAdvance.ShouldStop(); // The last thing before the day ends. The game heals and injures after that.
        Feels(ill);
        Days(1);
        Same(ill ? Same7 : Now, Moods(five), "morale, by who could play in the evening");
        yield break;
    }

    private static IEnumerable<Wait> SecondBreak()
    {
        Set(Mod, "PersonBroken", "TwelveMonths");
        var old = Break()[0];
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddMonths(12);
        DayAdvance.HasBegun();
        Check(!Negotiations.IsRefused(Offer(old)), "still a no a day after the twelve months");
        ContractEngine.Instance.DeactivatedOffer(DataOffers.ContractOffers.Snapshot().Last(o => o.UserId == old));
        Give(old);
        Days(1);
        Same(old, Break()[0], "the IGL of the second agreement");
        Check(Negotiations.IsRefused(Offer(old)), "a yes right after the second break");
        yield break;
    }

    private static IEnumerable<Wait> Wishes()
    {
        var old = Break()[0];
        foreach (var (setting, leaves) in new[] { ("Off", false), ("NeverAgain", true), ("TwelveMonths", false), ("NeverAgain", true) })
        {
            Set(Mod, "PersonBroken", setting);
            Same(leaves, P(old).WantsTransfer, $"a wish to leave right after choosing {setting}");
        }
        Set(Mod, "QPPersonality", false);
        Check(!P(old).WantsTransfer, "a wish to leave with the part off");
        Enable();
        Check(P(old).WantsTransfer, "no wish to leave with the part on again");
        (P(old).WantsTransferExpiry, P(old).WantsTransferReason) = (GlobalValues.CurrentDate.Date.AddDays(3), TransferRequestReason.MoraleCollapse);
        Set(Mod, "PersonBroken", "Off");
        Check(P(old).WantsTransfer, "somebody else's wish was taken back");
        yield break;
    }

    private static IEnumerable<Wait> OffAtLoad(string part)
    {
        var old = Break()[0];
        Check(P(old).WantsTransfer, "no wish to leave before saving");
        foreach (var wait in Reload(() => Set(Mod, part, false))) yield return wait;
        Check(!P(old).WantsTransfer, "our wish is still there on opening with the part off");
        Enable();
        Check(P(old).WantsTransfer, "the wish didn't come back on enabling");
        P(old).WantsTransferReason = TransferRequestReason.BadStreak;
        foreach (var wait in Reload(() => Set(Mod, part, false))) yield return wait;
        Check(P(old).WantsTransfer, "loading with the part off cleared the game's own wish");
    }

    private static IEnumerable<Wait> PauseAfterGap()
    {
        var five = Start();
        SaveNow();
        var early = Read();
        Days(1);
        SaveNow();
        foreach (var wait in Reload(early)) yield return wait;
        Agree(five[1]);
        Set(Mod, "QPPersonality", false);
        Enable();
        Give(five[1]);
        Days(1);
        Same(BrokenWord, Moods(five), "the agreement made after the gap");
    }

    private static IEnumerable<Wait> BadStarters(bool evening)
    {
        var five = Start();
        Give(five[1]);
        if (!evening) Play(false);
        DayAdvance.ShouldStop();
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        SaveNow();
        var record = Read();
        if (evening) record["IglTalk"]!["Evening"]!["Five"]!.AsArray().Add(five[3]);
        else record["IglFacts"]!["Started"]![0]!["Five"]!.AsArray().Add((JsonNode?)null);
        foreach (var wait in Reload(record)) yield return wait;
        Same(evening ? Same7 : Now, Moods(five), "morale with only the damaged section resting");
    }

    private static IEnumerable<Wait> BadDate(string field)
    {
        var old = Break()[0];
        var price = AgreePrice(old);
        SaveNow();
        var record = Read();
        record["IglBreak"]!["List"]![0]![field] = (int)(DateTime.MaxValue.Ticks / TimeSpan.TicksPerDay);
        foreach (var wait in Reload(record)) yield return wait;
        Check(!IsSold(old, price), "a damaged break sold the player");
        Set(Mod, "PersonBroken", "TwelveMonths");
        Check(!Negotiations.IsRefused(Offer(old)), "a damaged break refused a contract");
        Recover(new[] { old });
        Same(4, (int)P(old).MentalStatus.CurrentStatus, "the hold in the undamaged section");
    }

    private static IEnumerable<Wait> Damaged(string damage)
    {
        var five = Start();
        Give(five[1]);
        Days(1);
        var id = Read<string>(News().Single(), "Id");
        SaveNow();
        var record = Read();
        var change = record["IglSwitch"]!["List"]!.AsArray().Single()!;
        if (damage == "half done") change["Done"] = false;
        else if (damage == "duplicate switch") record["IglSwitch"]!["List"]!.AsArray().Add(JsonNode.Parse(change.ToJsonString()));
        else if (damage == "duplicate loss") change["Losses"]!.AsArray().Add(JsonNode.Parse(change["Losses"]![0]!.ToJsonString()));
        else
            foreach (var loss in change["Losses"]!.AsArray())
            {
                if (damage == "no loss") loss!["Before"] = loss["After"]!.GetValue<int>();
                else if (loss!["HeldUntil"]!.GetValue<int>() > 0) loss["HeldUntil"] = (int)(DateTime.MaxValue.Ticks / TimeSpan.TicksPerDay);
            }
        foreach (var wait in Reload(record)) yield return wait;
        Check(!Reply(id, true) && !Reply(id, false), "a damaged change can be answered");
        Recover(five);
        Same(Same7, Moods(five), "morale after the game's own recovery");
    }

    private static IEnumerable<Wait> ManyEntries()
    {
        var five = Break();
        // Somebody else each day, so the one from the day before minds. That is an entry a day.
        for (var day = 0; day < 12; day++)
        {
            Agree(five[2 + day % 2]);
            Days(1);
        }
        SaveNow();
        Check(Read()["IglSwitch"]!["List"]!.AsArray().Count > 10, "too few entries, so this proves nothing");
        Recover(five.Take(1));
        Same(4, (int)P(five[0]).MentalStatus.CurrentStatus, "morale of the one whose agreement was broken");
        Days(60);
        SaveNow();
        Check(Read()["IglSwitch"]!["List"]!.AsArray().Count <= 10, "old entries stay for good");
        yield break;
    }

    private static IEnumerable<Wait> NeutralCover(bool older)
    {
        var five = Start(next: -1);
        Agree(five[1]);
        Days(14);
        Ask(Store, "SetNeutral", five[1], true);
        Give(five[1]);
        if (older)
        {
            SaveNow();
            var record = Read();
            record["Clubs"]![GlobalValues.TeamId]!["Next"]!.AsObject().Remove("Voice");
            foreach (var wait in Reload(record)) yield return wait;
        }
        Days(89);
        Check(P(five[1]).IsIGL, "the cover ended early");
        Days(1);
        Check(P(five[0]).IsIGL, "the role didn't go back after the 90 days that were agreed");
        yield break;
    }
}
