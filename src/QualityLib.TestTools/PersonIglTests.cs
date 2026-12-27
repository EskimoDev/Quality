using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonRoleTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>QP Personality: the IGL moved through several players on one day. Only who has the role when the day passes counts.</summary>
internal static class PersonIglTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";

    internal static void Register()
    {
        foreach (var between in new[] { "", ", saved and loaded", ", switched off and on" })
        {
            Test("A to B to C on one day" + between, () => Through(between));
            Test("only covering in the middle, asked again" + between, () => Middle(between));
        }
        Test("A to B to A on one day", Back);
        Test("A to B to C on two days", TwoDays);
        Test("benched, so the game fills the role", Benched);
        Test("taken away, then the new one benched", TakenThenBenched);
        Test("Roles on the same day", SameDay);
        Test("moved with the part off", Off);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: IGL " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(() => Closing(run))) yield return wait;
        }

        static IEnumerable<Wait> Closing(Func<IEnumerable<Wait>> run)
        {
            try
            {
                foreach (var wait in run()) yield return wait;
            }
            finally
            {
                CloseNotice();
                Question.gameObject.SetActive(false);
            }
        }
    }

    /// <summary>The IGL and two others of the five, with these answers. The IGL would always do it, and so would the rest.</summary>
    private static (string A, string B, string C) Start(int b, int c)
    {
        Enable();
        var five = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().OrderByDescending(p => p.IsIGL).ToList();
        foreach (var player in five) Lean(player, 3, 1);
        Lean(five[1], 3, b);
        Lean(five[2], 3, c);
        DayAdvance.HasBegun();
        return (five[0].Id, five[1].Id, five[2].Id);
    }

    private static bool IsIgl(string id) => DataPlayers.Get(id).IsIGL;
    private static int Notices(string id) => PlusPlaceTests.Mails(DataPlayers.Get(id).Nick + NoticeMail);
    private static string In90Days => new DateTime(GlobalValues.CurrentDate.Ticks).AddDays(90).ToString("d MMMM yyyy", Translations.Culture);
    private static void Tick(string id) => Active<PlayerSquadCard>().First(c => c._content.activeSelf && c._player?.Id == id).SetIGL();

    private static IEnumerable<Wait> Give(string id)
    {
        Tick(id);
        Check(IsAsked, "the tick didn't ask");
        Question.ClickButtonYes();
        yield return Wait.Pause(.2f);
        Check(IsIgl(id), "Yes didn't appoint");
    }

    private static IEnumerable<Wait> Between(string what)
    {
        if (what.Contains("saved"))
        {
            SaveNow();
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
            foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        }
        else if (what.Contains("switched"))
        {
            Set(Mod, "QPPersonality", false);
            Enable();
        }
    }

    private static IEnumerable<Wait> Through(string between)
    {
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        var (a, b, c) = Start(1, -1);
        var (before, middle) = (Notices(a), Notices(b));
        foreach (var wait in Give(b)) yield return wait;
        foreach (var wait in Give(c)) yield return wait;
        foreach (var wait in Between(between)) yield return wait;
        PlusPlaceTests.Days(1);
        Same(before + 1, Notices(a), "notices from the one who lost the role");
        PlusPlaceTests.Days(88);
        Check(IsIgl(c), "the cover ended early");
        Same(before + 1, Notices(a), "notices from the one who lost the role, 89 days later");
        Same(middle, Notices(b), "notices from the one in between");
        PlusPlaceTests.Days(1);
        Check(IsIgl(a) && !IsIgl(c), "the role didn't go back to the first one 90 days after the tick");
    }

    private static IEnumerable<Wait> Middle(string between)
    {
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        var (_, b, c) = Start(-1, 0);
        foreach (var wait in Give(b)) yield return wait;
        foreach (var wait in Give(c)) yield return wait;
        foreach (var wait in Between(between)) yield return wait;
        for (var day = 0; day < 2; day++)
        {
            Tick(b);
            Check(IsAsked, $"not asked again after {day} days");
            Check(Question._description.text.Contains($"Would cover until {In90Days}."), $"another date after {day} days: {Question._description.text}");
            Question.Close();
            yield return Wait.Pause(.2f);
            PlusPlaceTests.Days(1);
        }
        PlusPlaceTests.Days(90);
        Check(IsIgl(c), "someone willing lost the role");
    }

    private static IEnumerable<Wait> Back()
    {
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        var (a, b, _) = Start(1, 0);
        var (first, middle) = (Notices(a), Notices(b));
        foreach (var wait in Give(b)) yield return wait;
        foreach (var wait in Give(a)) yield return wait;
        PlusPlaceTests.Days(100);
        Check(IsIgl(a), "the role moved by itself");
        Same((first, middle), (Notices(a), Notices(b)), "notices although nothing changed");
    }

    private static IEnumerable<Wait> TwoDays()
    {
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        var (a, b, c) = Start(1, 0);
        var (first, second) = (Notices(a), Notices(b));
        foreach (var wait in Give(b)) yield return wait;
        PlusPlaceTests.Days(1);
        Same(first + 1, Notices(a), "notices after the first day");
        foreach (var wait in Give(c)) yield return wait;
        PlusPlaceTests.Days(8); // At most one notice a week.
        Same((first + 1, second + 1), (Notices(a), Notices(b)), "notices after the second change");
    }

    private static IEnumerable<Wait> Benched()
    {
        var (a, _, _) = Start(1, 1);
        var before = Notices(a);
        var team = GlobalValues.DataTeam;
        team.RemovePlayerFromMainSquad(a);
        var cover = team.GetMainSquadPlayers().Snapshot().Single(p => p.IsIGL).Id;
        Check(cover != a, "the game left the role on the bench");
        team.AddPlayerToMainSquad(a);
        PlusPlaceTests.Days(89);
        Check(IsIgl(cover), "the cover ended early");
        Same(before, Notices(a), "notices about a role the game filled");
        PlusPlaceTests.Days(1);
        Check(IsIgl(a) && !IsIgl(cover), "the role didn't go back");
        yield break;
    }

    private static IEnumerable<Wait> TakenThenBenched()
    {
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        var (a, b, c) = Start(1, 1);
        // The game picks by these three, and it must not be the first one again.
        foreach (var skill in new[] { 7, 8, 9 })
        {
            DataPlayers.Get(a).Attributes.SetValue((AttributeType)skill, 1, false, false);
            DataPlayers.Get(c).Attributes.SetValue((AttributeType)skill, 20, false, false);
        }
        var (first, middle) = (Notices(a), Notices(b));
        foreach (var wait in Give(b)) yield return wait;
        GlobalValues.DataTeam.RemovePlayerFromMainSquad(b);
        Check(IsIgl(c), "the game picked somebody else");
        PlusPlaceTests.Days(1);
        Same((first + 1, middle), (Notices(a), Notices(b)), "notices");
        PlusPlaceTests.Days(88);
        Check(IsIgl(c), "the cover ended early");
        PlusPlaceTests.Days(1);
        Check(IsIgl(a) && !IsIgl(c), "the role didn't go back to the first one");
    }

    private static IEnumerable<Wait> SameDay()
    {
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        var (_, b, c) = Start(-1, -1);
        foreach (var wait in Give(b)) yield return wait;
        foreach (var wait in Give(c)) yield return wait;
        string Shown(string id, string part) => Read<string>(Ask(Store, "IglRole", DataPlayers.Get(id))!, part);
        var covers = $"Covers as IGL until {In90Days}.";
        Same(covers, Shown(c, "Text"), "the new IGL on the same day");
        Same("Appoint", Shown(b, "Button"), "the button of the one in between");
        PlusPlaceTests.Days(1);
        Same(covers, Shown(c, "Text"), "the new IGL a day later");
        Same("Appoint", Shown(b, "Button"), "the button of the one in between a day later");
    }

    private static IEnumerable<Wait> Off()
    {
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        var (a, b, c) = Start(1, -1);
        var (first, middle) = (Notices(a), Notices(b));
        Set(Mod, "QPPersonality", false);
        Tick(b);
        Tick(c);
        Check(IsIgl(c) && !IsAsked, "the game's own tick didn't work with the part off");
        PlusPlaceTests.Days(100);
        Enable();
        PlusPlaceTests.Days(8);
        Check(IsIgl(c), "the role moved by itself");
        Same((first, middle), (Notices(a), Notices(b)), "notices about changes with the part off");
    }
}
