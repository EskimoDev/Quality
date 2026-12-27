using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

internal static class PersonMailTests
{
    internal const string Notice = ": let's settle this by ", Passed = ": the deadline passed on ";
    private const string Store = "PersonCharacter";

    internal static void Register()
    {
        Tests.BuiltIn("person: letters about places and rank", PlusTests.Mod, () => Run(true), opens: true);
        Tests.BuiltIn("person: letters about bids, requests and roles", PlusTests.Mod, () => Run(false), opens: true);
        Tests.BuiltIn("person: the letter of an open matter, kept and sent again", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(Deleted), fresh: true);
    }

    private static IEnumerable<Wait> Run(bool places)
    {
        foreach (var wait in Fresh(null)) yield return wait;
        foreach (var wait in LoanContractDateTests.WithCleanCareer(() => Letters(places))) yield return wait;
    }

    private static string Day(DateTime day) => day.ToString("d MMMM yyyy", Translations.Culture);
    private static string Money(int amount) => amount.ToString("N0", Translations.Culture);

    internal static void CheckLetter(DataPlayer p, DateTime deadline, bool after, string what, string next)
    {
        var subject = p.Nick + (after ? Passed : Notice) + Day(deadline);
        var mail = DataEmails.Emails.Snapshot().Single(e => e.Subject == subject);
        Same(what + "\n\n" + next + "\n\n" + Emails.Link(p), mail.BodyBeforeContent, subject);
    }

    /// <summary>The answers are on the letter's card. Deleting read emails leaves it, and one the player deleted comes again, also with Mail open already.</summary>
    private static IEnumerable<Wait> Deleted()
    {
        Set(PlusTests.Mod, "NewMailPage", true);
        PersonTests.Enable();
        PlusPlaceTests.Days(3);
        var player = PlusTests.Players(5).First(p => !p.IsIGL);
        Lean(player, 2, 0);
        var m = Ask(Store, "Queue", Ask(Store, "Here", Ask(Store, "get_Current"))!, player, Choice(Store + "+Cause", "Request"))!;
        Ask(Store, "Begin", player, m);
        DataEmail? Find() => DataEmails.Emails.Snapshot().SingleOrDefault(e => e.Subject?.StartsWith(player.Nick + Notice) == true);
        var first = Find() ?? throw new TestFailed("no letter");
        DataEmails.MarkAsRead(first);
        Set(PlusTests.Mod, "DeleteReadAfter", 1);
        PlusPlaceTests.Days(4);
        Check(Find()?.Pointer == first.Pointer, "a letter that can still be answered was deleted");

        for (var i = 0; i < 2; i++)
        {
            Same(1, Emails.Delete(e => e.Pointer == Find()!.Pointer), "emails deleted");
            Ask(Store, "OpenLetter", m);
            yield return Wait.Until(() => GamePages.Current == "inbox" && Active<EmailView>().Any(v => v._subject.text == Find()?.Subject), i == 0 ? "the letter sent again" : "the letter sent again with Mail open", 10f);
        }
        yield return Wait.Pause(.5f); // The letter before it had the same subject and answers.
        var answers = Active<UnityEngine.RectTransform>().Where(r => r.name == "QualityEmailCard").SelectMany(r => r.GetComponentsInChildren<UnityEngine.UI.Button>()).Select(b => b.name).ToList();
        Same("Not now, Open the player page, New contract", string.Join(", ", answers), "answers in the letter sent again");
    }

    private static IEnumerable<Wait> Letters(bool places)
    {
        if (places) PlusOfferTests.On(PlusPlaceTests.Places, PlusClauseTests.Clauses);
        PersonTests.Enable();
        PlusPlaceTests.Days(3); // Leave any matches from the saved day behind.
        var squad = PlusTests.Players(5).OrderBy(p => p.IsIGL).ToArray();
        var club = Ask(Store, "Here", Ask(Store, "get_Current"))!;
        var today = new DateTime(GlobalValues.CurrentDate.Date.Ticks);
        var deadline = today.AddDays(28);
        var later = Day(deadline.AddDays(57));
        var expected = new List<(DataPlayer Player, string What, string Next)>();

        // Start each notice with known match figures. Let the day loop judge the next set of maps.
        void Begin(DataPlayer p, string cause, string what, string? after = null, int word = 0, string place = "Starter", bool returned = false)
        {
            Lean(p, 2, word);
            var m = Ask(Store, "Queue", club, p, Choice(Store + "+Cause", cause))!;
            void Field(string name, object value) => m.GetType().GetProperty(name)!.SetValue(m, value);
            Field("Place", Choice("PlusPlace", place));
            Field("Maps", returned ? 0 : cause == "Rank" ? 64 : 15);
            Field("Played", returned ? 0 : 1);
            Field("Required", returned ? 0 : cause == "Rank" ? 22 : place == "Starter" ? 9 : 3);
            Field("Price", 1234000);
            Field("NextMaps", 16);
            Field("NextPlayed", 2);
            Ask(Store, "Begin", p, m);
            var before = $"We can settle this until {Day(deadline)}.";
            if (cause == "Role")
            {
                CheckLetter(p, deadline, false, what, before);
                return;
            }
            var wage = Money(p.Salary);
            before += word == 1 ? $" After that it costs ${wage}." : word == -1
                ? " After that I won't sign a new contract here." : " After that you have 8 more weeks.";
            var next = "The deadline has passed. " + (word == 1 ? $"We can still agree until {later}. It costs ${wage} now."
                : word == -1 ? "I won't sign a new contract here." : $"It can still be put right until {later}.");
            if (cause == "Bench")
            {
                before += " My release clause would fall to $46,000.";
                next += " My release clause is now $46,000, down from $61,000.";
            }
            CheckLetter(p, deadline, false, what, before);
            expected.Add((p, after ?? what, next));
        }

        if (places)
        {
            const string start = "The agreement was a starting place. I could have played 16 maps, and I played 2. It should be 10.";
            Begin(squad[0], "Promise", "The agreement was a starting place. I could have played 15 maps, and I played 1. It should be 9.", start);
            Begin(squad[1], "Promise", "The agreement was a place in the rotation. I could have played 15 maps, and I played 1. It should be 3.",
                "The agreement was a place in the rotation. I could have played 16 maps, and I played 2. It should be 4.", place: "Rotation");
            Begin(squad[2], "Promise", "The agreement was a starting place, and I don't have one.", start, returned: true);
            PlusClauseTests.Clause(squad[3], 61000, 100);
            Begin(squad[3], "Bench", "I played 1 of the last 15 maps. I'd like that to change.", word: 1);
            Begin(squad[4], "Rank", "We were #22 in the world a year ago and are #64 now. I'd like to talk about that.", word: -1);
        }
        else
        {
            Begin(squad[0], "Role", "I was the IGL, and now I'm not. I'd like the role back, or one month's wage.");
            Begin(squad[1], "Bid", "You turned down an offer of $1,234,000 for me. I'd like to talk about my contract.", word: 1);
            Begin(squad[2], "Request", "I'd like to talk about my future here.");
        }

        var count = PlusPlaceTests.Mails(Passed);
        PlusPlaceTests.Days(28);
        Same(count, PlusPlaceTests.Mails(Passed), "letter before the last day was over");
        PlusPlaceTests.Days(1);
        Same(count + expected.Count, PlusPlaceTests.Mails(Passed), "follow-ups, excluding the IGL role");
        foreach (var (player, what, next) in expected) CheckLetter(player, deadline, true, what, next);
        Set(PlusTests.Mod, "QPPersonality", false);
        count = PlusPlaceTests.Mails(Passed) + PlusPlaceTests.Mails(Notice);
        PlusPlaceTests.Days(57);
        Same(count, PlusPlaceTests.Mails(Passed) + PlusPlaceTests.Mails(Notice), "mail while switched off");
        yield break;
    }
}
