using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine.UI;
using static QualityLib.TestTools.CupScreens;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

internal static class CupActionTests
{
    internal static void Register()
    {
        Add("accept the federation letter", false, () => Answer(true));
        Add("decline the federation letter", false, () => Answer(false));
        Add("delete the invitation and accept on Match day", false, () => Deleted(true));
        Add("delete the invitation and decline on Match day", false, () => Deleted(false));
        Add("a different federation after a missed save", false, Federation);
        Add("fallback reports survive formatting errors", true, Fallback);
        Add("unanswered at lock", false, Expiry);
        Add("play with the national plan", true, Match);
        Add("skip stops and plays with permission", true, Skip);
        Add("daily mail and champions after replay", true, News);
        Add("one cancellation", false, Cancellation);
        Add("choose a country with cheats", false, Pick);
        Add("national duty on Squad", true, Duty);

        static void Add(string name, bool locked, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("world cup actions: " + name, PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(() => Staged(locked, run)), fresh: true);
    }

    private static IEnumerable<Wait> Staged(bool locked, Func<IEnumerable<Wait>> run)
    {
        try
        {
            StageCup(locked);
            foreach (var wait in run()) yield return wait;
        }
        finally { Restore(); CloseMessages(); }
    }

    private static IEnumerable<Wait> Answer(bool yes)
    {
        Pass();
        AccessTools.Field(Of("CupEdition"), "Invited").SetValue(Cup, false); // Inbox made the save, Cup file didn't.
        Pass();
        Same(1, Letters.Length, "letters");
        var letter = Letter(1);
        Same(MailGroup.ToAnswer, MailPage.GroupOf(letter), "Mail group");
        Check(letter.Author.Name == (string)Ask("CupMail", "Federation", Field(Cup, "Offer"))! && letter.BodyBeforeContent.Contains("Target:"), "sender or target missing");
        foreach (var wait in OpenLetter(1)) yield return wait;
        Same(5, Named("Cup candidate").Length, "provisional players");
        var before = WorldCupSnapshot.Take();
        var stale = Make("CupBook", Saved(Book));
        Named(yes ? "Cup accept" : "Cup decline").Single().GetComponent<Button>().onClick.Invoke();
        var updated = Make("CupBook", Saved(Book));
        Check(Ask("WorldCup", "Newer", stale, updated, GlobalValues.WorldSeed, Date) == updated
            && Ask("WorldCup", "Newer", updated, stale, GlobalValues.WorldSeed, Date) == updated, "lost the answer when only one copy was written");
        Same(yes ? "Accepted" : "Declined", Field(Cup, "Job").ToString(), "the answer");
        Same(yes ? Field(Cup, "Offer") : "", Field(Cup, "Coach"), "national job");
        Check(Ask("WorldCup", "Answer", !yes) is false && !MailPage.NeedsAnswer(letter), "the letter still asks");
        WorldCupSnapshot.CheckAgainst(before);
    }

    private static IEnumerable<Wait> Deleted(bool yes)
    {
        Pass();
        Same(1, Letters.Length, "invitation before Delete All");
        DataEmails.DeleteAllInactive();
        Pass();
        Same(0, Letters.Length, "invitation after Delete All");
        foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
        NativeTests.Press(Named(yes ? "Cup accept" : "Cup decline").Single());
        Same(yes ? "Accepted" : "Declined", Field(Cup, "Job").ToString(), "answer on Match day");
        Check(Ask("WorldCup", "Answer", !yes) is false && Letters.Length == 0, "second answer or letter");
    }

    private static IEnumerable<Wait> Federation()
    {
        Pass();
        var original = Letter(1);
        var team = Rows(Cup, "Provisional").Cast<object>().First(t => !Field(t, "Country").Equals(original.Author.Country));
        var offer = AccessTools.Field(Of("CupEdition"), "Offer");
        var invited = AccessTools.Field(Of("CupEdition"), "Invited");
        offer.SetValue(Cup, Field(team, "Country"));
        invited.SetValue(Cup, false);
        Pass();
        Check(Letters.Length == 1 && MailPage.NeedsAnswer(original), "eligible federation lost its invitation");
        var pool = Rows(Cup, "Provisional");
        pool.Remove(pool.Cast<object>().Single(t => Field(t, "Country").Equals(original.Author.Country)));
        offer.SetValue(Cup, Field(team, "Country"));
        invited.SetValue(Cup, false);
        Pass();
        invited.SetValue(Cup, false);
        Pass();
        Same(2, Letters.Length, "original and one replacement");
        Same(Field(team, "Country"), Letters.Single(MailPage.NeedsAnswer).Author.Country, "only the right federation asks");
        yield break;
    }

    private static IEnumerable<Wait> Fallback()
    {
        // With only one team the quarter-final preview throws. Without a final the detailed news throws too.
        var book = Make("CupBook");
        var broken = Make("CupEdition", Saved(new { Year = 2028, End = 1, Champion = "Sweden", Field = new[] { new { Group = 0 } } }));
        Rows(book, "History").Add(broken);
        Ask("CupMail", "Queue", book, broken, 5);
        Ask("CupMail", "Queue", book, broken, 0);
        Same(2, Rows(book, "Pending").Count, "reports for retry");
        Ask("CupMail", "Deliver", book);
        Ask("CupMail", "Deliver", book);
        Check(Letters.Length == 2 && Letter(5).BodyBeforeContent.Contains("Day off") && Letter(0).Subject.Contains("Sweden"),
            "wrong or duplicate fallback");
        yield break;
    }

    private static IEnumerable<Wait> Expiry()
    {
        Pass();
        Advance(Book, January);
        Date = January.AddDays(1);
        Advance(Book, Date);
        Same("Expired", Field(Cup, "Job").ToString(), "job at lock");
        Check(!MailPage.NeedsAnswer(Letter(1)) && Ask("WorldCup", "Answer", true) is false, "a late acceptance");
        yield break;
    }

    private static IEnumerable<Wait> Match()
    {
        float Chance(string style, float skill, bool first) =>
            (float)Ask("CupSeries", "PlannedChance", .7f, skill, first, Choice("CupStyle", style))!;
        Check(Chance("Aggressive", 10, true) is > .68f and < .7f && Chance("Cautious", 10, true) is > .7f and < .72f, "style and map odds");
        Check(Chance("Balanced", 20, true) > .7f && Chance("Balanced", 20, false) < .7f, "the leader helps the wrong side");
        foreach (var wait in CupPageTests.Open("Match day")) yield return wait;
        Same(10, Named("Cup starter").Length, "both fives");
        var cup = Cup;
        var pool = MapPractice.Pool.Distinct().ToList();
        Same(2 * pool.Count, Named("Cup training").Length, "both countries' map levels");
        var us = Rows(cup, "Field").Cast<object>().Single(t => Field(t, "Country").Equals(Field(cup, "Coach")));
        var levels = (Dictionary<int, float>)Field(us, "Training");
        var ranked = pool.Select(m => levels[(int)m]).OrderByDescending(v => v).ToArray();
        Same(ranked[0], levels[(int)Field(cup, "Pick")], "best map first");
        Same(ranked[1], levels[(int)Field(cup, "Pick2")], "second best map");
        Same(ranked[^1], levels[(int)Field(cup, "Ban")], "weakest map first");
        Same(ranked[^2], levels[(int)Field(cup, "Ban2")], "second weakest map");
        var leader = Field(cup, "Leader");
        var revision = (long)Field(Book, "Revision");
        var control = Named("Cup leader").Single().GetComponent<TMP_Dropdown>();
        control.value = (control.value + 1) % 5;
        Check(!leader.Equals(Field(cup, "Leader")), "the IGL didn't change");
        Check((long)Field(Book, "Revision") > revision, "the saved plan still ties with the old one");
        yield return Wait.Pause(.3f);
        var pick = Field(cup, "Ban");
        Named("Cup map 2").Single().GetComponent<TMP_Dropdown>().value = pool.IndexOf((MapType)(int)pick) + 1;
        Same(pick, Field(cup, "Pick"), "changed pick");
        Check(!pick.Equals(Field(cup, "Ban")), "banned the same map");
        yield return Wait.Pause(.3f);
        Named("Cup style").Single().GetComponent<TMP_Dropdown>().value = 2;
        Same("Aggressive", Field(cup, "Style").ToString(), "style");
        var copy = Make("CupBook", Saved(Book));
        Same(Saved(cup), Saved(Field(copy, "Current")), "saved plan");
        yield return Wait.Pause(.3f);
        var before = WorldCupSnapshot.Take();
        NativeTests.Press(Named("Cup calculate").Single());
        Same(FirstRound(cup), Rows(cup, "Results").Count, "button calculated the day");
        Ask("WorldCup", "Calculate", cup, Date);
        Same(FirstRound(cup), Rows(cup, "Results").Count, "only one match day");
        var game = Rows(cup, "Results").Cast<object>().Single(m => Call(m, "Has", Field(cup, "Coach")) is true);
        var played = Field(Rows(game, "Maps")[0]!, "Map");
        Check(!played.Equals(Field(cup, "Ban")) && !played.Equals(Field(cup, "Ban2")), "a banned map in the best of one");
        Advance(copy, Date, true);
        Same(Saved(Rows(Field(copy, "Current"), "Results")), Saved(Rows(cup, "Results")), "same result on Continue");
        WorldCupSnapshot.CheckAgainst(before);
        yield return Wait.Until(() => Named("Cup score").Length == 1, "the calculated match", 5f);
        (AccessTools.Field(Of("CupMatch"), "_open").GetValue(null) as NativeWindow)?.Close();
    }

    internal static void Skipping(Action run)
    {
        var field = AccessTools.Field(typeof(Skips), "_skipping");
        var was = field.GetValue(null);
        try { field.SetValue(null, true); run(); }
        finally { field.SetValue(null, was); }
    }

    private static IEnumerable<Wait> Skip()
    {
        var row = CupSettings.Rows.OfType<ToggleRow>().Single(r => r.Label == "Skips don't stop for my national matches");
        Check(!row.Get(), "skip on by default");
        // Continue is no skip, so the setting has no say in it.
        foreach (var on in new[] { true, false })
        {
            row.Set(on);
            var plain = new DayAdvancing();
            Pass(plain);
            Check(plain.Stopped && Rows(Cup, "Results").Count == 0, $"Continue passed our match with the setting {(on ? "on" : "off")}");
        }
        Skipping(() =>
        {
            var day = new DayAdvancing();
            Pass(day);
            Check(day.Stopped && Rows(Cup, "Results").Count == 0, "skip passed our fixture");
            row.Set(true);
            day = new DayAdvancing();
            Pass(day);
            Check(!day.Stopped && Rows(Cup, "Results").Count == 0 && Letters.Length == 0, "skip calculated on its landing date");
            day = new DayAdvancing();
            day.Stop(); // Another handler has already stopped the skip.
            Pass(day);
            Check(day.Stopped && Rows(Cup, "Results").Count == 0 && Letters.Length == 0, "skip calculated despite another stop");
            Date = Date.AddDays(1);
            Pass();
            Pass(new DayAdvancing());
            // The second round only waits if our country is in it.
            var waits = Call(Cup, "OurDay", -1) is true;
            Same(FirstRound(Cup) + (waits ? 0 : SecondRound(Cup)), Rows(Cup, "Results").Count, "results on the day after");
            Check(Letters.Length == (waits ? 1 : 2) && Letter(-2).Subject.Contains("qualifier"), "expected only the reports of what was played");
            row.Set(false);
        });
        yield break;
    }

    private static IEnumerable<Wait> News()
    {
        var starter = Starter();
        Set(PlusTests.Mod, "SkipWorldCup", true);
        Skipping(() =>
        {
            foreach (var day in WideDays)
            {
                Date = OnDay(day);
                if (day == 8)
                {
                    BuiltInCommands.SaveNow(); // The last good book has both semi-finals.
                    var pair = ((System.Collections.IEnumerable)Call(Cup, "Games", 8)!).Cast<object>().Single();
                    var seed = unchecked((GlobalValues.WorldSeed * 397 ^ 2028) * 101 + 800);
                    var final = Ask("CupSeries", "Play", Cup, 8, Field(pair, "Item1"), Field(pair, "Item2"), seed)!;
                    AccessTools.Field(Of("CupSeries"), "Winner").SetValue(final, Read<string>(final, "Loser"));
                    foreach (var map in Rows(final, "Maps").Cast<object>())
                    {
                        var a = Field(map, "A");
                        AccessTools.Field(Of("CupMap"), "A").SetValue(map, Field(map, "B"));
                        AccessTools.Field(Of("CupMap"), "B").SetValue(map, a);
                    }
                    AccessTools.Field(Of("CupEdition"), "Live").SetValue(Cup, final);
                }
                Pass();
                var leaving = new DayAdvancing();
                Pass(leaving);
                Check(!leaving.Stopped, $"skip stopped on day {day}");
                if (day == 7) PlayDay(); // Settle both semi-finals before staging the live final above.
            }
        });
        Same(WideDays.Length + 1, Letters.Length, "nine days and one news item");
        Check(Letters.Any(l => l.BodyBeforeContent.Contains(starter.Nick)) && Letter(4).BodyBeforeContent.Contains("Out:"), "club or elimination missing");
        Check(Letter(-2).BodyBeforeContent.Contains("Second chance:") && Letter(-1).BodyBeforeContent.Contains("In the CSWC:") && Letter(8).BodyBeforeContent.Contains("Star:"), "qualifier or final figures missing");
        Check(Letter(0).Subject.Contains("won the 2028 CSWC") && Letter(0).BodyBeforeContent.Contains("MVP:"), "no champion or MVP");
        var before = Saved(Rows(Book, "History"));
        var stale = Make("CupBook", File.ReadAllText(CupPath));
        Check(Ask("WorldCup", "Recover", stale, Make("CupBook"), GlobalValues.WorldSeed, Date) == null,
            "the bracket can be recalculated despite unmatched result mail");
        Check(Ask("WorldCup", "Recover", stale, Make("CupBook", Saved(Book)), GlobalValues.WorldSeed, Date) is { } matched
            && Saved(Rows(matched, "History")) == before, "same-day recovery despite existing news");
        DataEmails.DeleteAllInactive();
        Same(0, Letters.Length, "news after Delete All");
        using (new FileStream(CupPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            BuiltInCommands.SaveNow();
        var errors = Errors.Take();
        Check(errors.Count > 0 && errors.All(e => e.Contains(".worldcup.json could not be saved")), "expected just a failed Cup write");
        Same(Saved(stale), Saved(Make("CupBook", File.ReadAllText(CupPath))), "the locked book");
        var recovery = Make("CupBook", File.ReadAllText(Path.ChangeExtension(CupPath, "recovery.json")));
        var restored = Ask("WorldCup", "Recover", stale, recovery, GlobalValues.WorldSeed, Date.AddDays(1))!;
        Advance(restored, Date.AddDays(1));
        Ask("CupMail", "Deliver", restored);
        Same(before, Saved(Rows(restored, "History")), "the live final survived the missed write");
        Same(0, Letters.Length, "deleted mail after recovery");
        yield break;
    }

    private static IEnumerable<Wait> Cancellation()
    {
        Cancel();
        Pass();
        Same(1, Letters.Length, "news about cancellation");
        Same(1, Rows(Book, "History").Count, "history after cancellation");
        Check(Letter(0).BodyBeforeContent.Contains("club tournament"), "reason missing");
        yield break;
    }

    private static IEnumerable<Wait> Pick()
    {
        var country = (string)Field(Rows(Cup, "Provisional")[0]!, "Country");
        Set(PlusTests.Mod, "Cheats:Enabled", false);
        Check(Ask("WorldCup", "Choose", country) is false, "chose with cheats off");
        Set(PlusTests.Mod, "Cheats:Enabled", true);
        Cheats.Rows.OfType<ButtonRow>().Single(r => r.Caption == "Choose a country").OnClick();
        MenuWindow.Current!.Page.Rows.OfType<ButtonRow>().First(r => r.Caption == "Coach").OnClick();
        Same(country, Field(Cup, "Coach").ToString(), "country chosen in Cheats");
        Date = January.AddDays(1);
        Check(Ask("WorldCup", "Choose", country) is false, "chose after lock");
        yield break;
    }

    private static IEnumerable<Wait> Duty()
    {
        var player = Starter();
        GamePages.Open("squad");
        yield return BuiltInCommands.PageReady("squad", .5f);
        Ask("CupDuty", "Refresh");
        var marks = Named("Cup duty");
        Check(marks.Any(r => r.parent.GetComponent<PlayerSquadCard>()._player.Id == player.Id), "no badge for our starter");
        foreach (var mark in marks)
        {
            var id = mark.parent.GetComponent<PlayerSquadCard>()._player.Id;
            Check(Rows(Cup, "Field").Cast<object>().SelectMany(t => Rows(t, "Players").Cast<object>())
                .Any(p => Field(p, "Id").Equals(id) && Field(p, "Cut").ToString() is "Selected" or "Substitute"), "a player outside the Cup has a badge");
        }
        Date = OnDay(8);
        PlayDay();
        Check(Named("Cup duty").Length > 0, "no badge on the evening of the final");
        Date = OnDay(8).AddDays(1);
        Ask("CupDuty", "Refresh");
        Same(0, Named("Cup duty").Length, "badges on the morning after the final");
    }
}
