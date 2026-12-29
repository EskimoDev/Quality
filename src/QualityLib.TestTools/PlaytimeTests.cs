using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>QP Personality: the rotation and the academy on the letter about playing time, by the team, the money and the letters.</summary>
internal static class PlaytimeTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";
    private const string Rotation = "Rotation", Down = "Move to the academy", Back = ": back in the main team";

    internal static void Register()
    {
        Test("a Competitor turns both down", Competitor);
        Test("a Competitor takes the rotation after the date", Late);
        Test("one of the five best and someone too old", FiveAndAge);
        Test("a Builder's rotation and academy", Builder);
        Test("the academy, once, also after loading", Moved);
        Test("a call-up in time brings the rotation", CalledUp);
        Test("a call-up too late or undone brings nothing", NotCalledUp);
        Test("with promised places off", PlacesOff);
        Test("with the part off", Off);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: playing time, " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    private static int Money => DataFinances.Club.OperationalBudget;
    private static string Academy => GlobalValues.DataTeam.GetAcademyTeam().Id;
    private static int Today => (int)(GlobalValues.CurrentDate.Date.Ticks / TimeSpan.TicksPerDay);

    /// <summary>One of your players who is or isn't among the five best, of the given age and aim.</summary>
    private static DataPlayer Player(int aim, int age = 20, bool five = false)
    {
        PlusOfferTests.On(PlusPlaceTests.Places);
        PersonTests.Enable();
        Set(Mod, "NewMailPage", true);
        PlusPlaceTests.Days(3); // Leave any matches from the saved day behind.
        Experiments.Academy();
        var team = GlobalValues.DataTeam;
        // With five players all are among the five best, so one more joins.
        if (team.GetAllPlayers().Count <= 5)
            ContractEngine.CreateNewContractPlayer(PlusTests.Offer(DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
                .Where(p => string.IsNullOrEmpty(p.TeamId) && !p.Retired && !p.WillRetire && !string.IsNullOrEmpty(p.Nick))
                .OrderByDescending(p => p.Rating).First(), team.Id));
        var squad = team.GetAllPlayers().Snapshot().Where(p => !p.IsIGL && !p.WillRetire && p.Contract is { TypeContract: TypeContract.FULLTIME }).OrderBy(p => p.Rating).ToList();
        var player = five ? squad.Last() : squad.First();
        Same(five, Ask("PlusCharacter", "PlaceAt", player, team)!.ToString() == "Starter", "among the five best");
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-age);
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        player.WantsTransfer = false;
        Lean(player, 1, aim);
        DataTalks.Promises.Clear(); // A promise in Talk would bring the game's own question first.
        DataFinances.Club.OperationalBudget = 1_000_000;
        return player;
    }

    /// <summary>The letter about too little playing time.</summary>
    private static object Letter(DataPlayer player)
    {
        var club = Ask(Store, "Here", Ask(Store, "get_Current"))!;
        var matter = Ask(Store, "Queue", club, player, Choice(Store + "+Cause", "Bench")) ?? throw new TestFailed("another matter is open");
        Put(matter, "Maps", 12);
        Ask(Store, "Begin", player, matter);
        return matter;
    }

    private static void Put(object matter, string name, object value) => matter.GetType().GetProperty(name)!.SetValue(matter, value);

    // As after a missed date, when a month's wage comes with every answer.
    private static void Miss(DataPlayer player, object matter)
    {
        Put(matter, "Row", 1);
        Put(matter, "State", Choice(Store + "+Stage", "Remedy"));
        Put(matter, "Missed", Today);
        Put(matter, "Until", Today + 56);
        Put(matter, "Monthly", player.Salary);
        Ask(Store, "Letter", player, matter, Today); // The answers are on the card of the letter a missed date brings.
    }

    private static List<string> Answers() => Active<RectTransform>().Where(r => r.name == "QualityEmailCard")
        .SelectMany(r => r.GetComponentsInChildren<Button>()).Select(b => b.name).ToList();
    private static bool Says(string text) => Active<TMP_Text>().Any(t => t.text == text);

    private static IEnumerable<Wait> Open(object matter)
    {
        GamePages.Open("home");
        yield return Wait.Pause(.3f);
        Ask(Store, "OpenLetter", matter);
        yield return Wait.Until(() => GamePages.Current == "inbox" && Active<RectTransform>().Any(r => r.name == "QualityEmailCard"), "the letter and its card", 10f);
        yield return Wait.Pause(.5f);
    }

    // What the letter's buttons pass on. PersonMatterTests reads it from the file, which is only there after a save.
    private static string KeyOf(object matter) => (string)Ask(Store, "Key", matter)!;

    private static void Refused(DataPlayer player, string key, string choice)
    {
        var (team, money) = (player.TeamId, Money);
        Answer(player, key, choice);
        Same(team, player.TeamId, "the team after a refused " + choice);
        Same(money, Money, "the money after a refused " + choice);
    }

    private static IEnumerable<Wait> Competitor()
    {
        var player = Player(1);
        var matter = Letter(player);
        var key = KeyOf(matter);
        Refused(player, key, "Rotate");
        Refused(player, key, "Academy");
        foreach (var wait in Open(matter)) yield return wait;
        Same("Not now, You'll start, Rotation, Move to the academy, Loan as a starter", string.Join(", ", Answers()), "answers on the letter");
        Check(Says($"{player.Nick} won't agree to this."), "no reason on a refused answer");
    }

    private static IEnumerable<Wait> Late()
    {
        var player = Player(1);
        var matter = Letter(player);
        Miss(player, matter);
        var key = KeyOf(matter);
        Refused(player, key, "Academy");
        DataFinances.Club.OperationalBudget = 0;
        Refused(player, key, "Rotate");
        DataFinances.Club.OperationalBudget = 1_000_000;
        foreach (var wait in Open(matter)) yield return wait;
        Answer(player, key, "Rotate");
        Answer(player, key, "Rotate");
        Same(1_000_000 - player.Salary, Money, "one month's wage for the rotation");
        yield return Wait.Until(() => Answers().Count == 0 && Says($"Agreed: rotation, ${player.Salary.ToString("N0", Translations.Culture)} paid."), "the receipt", 5f);
    }

    private static IEnumerable<Wait> FiveAndAge()
    {
        var best = Player(0, 20, five: true);
        var matter = Letter(best);
        Refused(best, KeyOf(matter), "Academy");
        foreach (var wait in Open(matter)) yield return wait;
        Check(Says($"{best.Nick} is one of your five best."), "no reason for one of the five best");

        var older = GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => p.Id != best.Id && !p.IsIGL).OrderBy(p => p.Rating).First();
        older.BirthDate = GlobalValues.CurrentDate.AddYears(-23);
        older.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        Lean(older, 1, 0);
        matter = Letter(older);
        Refused(older, KeyOf(matter), "Academy");
        foreach (var wait in Open(matter)) yield return wait;
        Check(Answers().Contains(Down), "no academy row at 23");
        older.BirthDate = GlobalValues.CurrentDate.AddYears(-24);
        Refused(older, KeyOf(matter), "Academy");
        foreach (var wait in Open(matter)) yield return wait;
        Check(Answers().Contains(Rotation) && !Answers().Contains(Down), "an academy row at 24");
    }

    private static IEnumerable<Wait> Builder()
    {
        var best = Player(-1, 25, five: true);
        var matter = Letter(best);
        var key = KeyOf(matter);
        Refused(best, key, "Rotate");
        foreach (var wait in Open(matter)) yield return wait;
        Check(Says($"{best.Nick} is one of your five best."), "no reason for a Builder among the five best");
        best.BirthDate = GlobalValues.CurrentDate.AddYears(-21);
        Answer(best, key, "Rotate");
        yield return Wait.Until(() => Answers().Count == 0 && Says("Agreed: rotation."), "the rotation at 21", 5f);

        var other = GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => p.Id != best.Id && !p.IsIGL).OrderBy(p => p.Rating).First();
        other.BirthDate = GlobalValues.CurrentDate.AddYears(-23);
        other.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        Lean(other, 1, -1);
        Answer(other, KeyOf(Letter(other)), "Academy");
        Same(Academy, other.TeamId, "a Builder of 23 at the academy");
    }

    private static IEnumerable<Wait> Moved()
    {
        var player = Player(0);
        var id = player.Id;
        var wage = player.Salary;
        var matter = Letter(player);
        Miss(player, matter);
        var key = KeyOf(matter);
        foreach (var wait in Open(matter)) yield return wait;
        NativeTests.Press(Active<Button>().Single(b => b.name == Down).GetComponent<RectTransform>());
        yield return Wait.Until(() => player.TeamId == Academy, "the move", 5f);
        Check(!GlobalValues.DataTeam.FullSquad.Contains(id), "the player is in both teams");
        Same(wage, player.Salary, "the wage at the academy");
        Same(1_000_000 - wage, Money, "one month's wage for the move");
        yield return Wait.Until(() => Answers().Count == 0, "a settled letter", 5f);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        DayAdvance.HasBegun();
        Answer(player, key, "Academy");
        Answer(player, key, "Rotate");
        Same(Academy, player.TeamId, "the team after loading");
        Same(1_000_000 - wage, Money, "a second payment after loading");
    }

    private static DataPlayer SentDown()
    {
        var player = Player(0);
        Answer(player, KeyOf(Letter(player)), "Academy");
        Same(Academy, player.TeamId, "the team after the answer");
        return player;
    }

    private static void CallUp(DataPlayer player)
    {
        Same(SquadCardAddResult.PromotedToFirstTeam, PlayerSquadCard.TryAdd(GlobalValues.TeamId, player), "the call to the main team");
        player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
    }

    // Letters about a broken promise of the rotation. A new letter about too little playing time reads differently.
    private static int Warnings => DataEmails.Emails.Snapshot().Count(e => e.BodyBeforeContent?.Contains("The agreement was a place in the rotation.") == true);

    private static IEnumerable<Wait> CalledUp()
    {
        var player = SentDown();
        var id = player.Id;
        PlusPlaceTests.Days(55);
        CallUp(player);
        PlusPlaceTests.Days(1);
        Same(1, PlusPlaceTests.Mails(player.Nick + Back), "the letter after the call-up");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(id);
        PlusPlaceTests.Days(1);
        Same(1, PlusPlaceTests.Mails(player.Nick + Back), "a second letter after loading");
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Same(1, Warnings, "no warning about the promised rotation");
    }

    private static IEnumerable<Wait> NotCalledUp()
    {
        var player = SentDown();
        // Up and down again before the day passes.
        var team = GlobalValues.DataTeam;
        CallUp(player);
        Ask(Store, "SendDown", player, team, team.GetAcademyTeam());
        PlusPlaceTests.Days(1);
        Same(0, PlusPlaceTests.Mails(player.Nick + Back), "a promise for a call-up undone the same day");
        PlusPlaceTests.Days(56);
        CallUp(player);
        PlusPlaceTests.Days(1);
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Same(0, PlusPlaceTests.Mails(player.Nick + Back), "a promise after 8 weeks");
        Same(0, Warnings, "something was owed after 8 weeks");
    }

    private static IEnumerable<Wait> PlacesOff()
    {
        var player = Player(0);
        Set(Mod, PlusPlaceTests.Places, false);
        var matter = Letter(player);
        var key = KeyOf(matter);
        Refused(player, key, "Rotate");
        foreach (var wait in Open(matter)) yield return wait;
        Check(!Answers().Contains(Rotation), "a rotation with promised places off");
        Check(Says("Moves today, same wage."), "the academy promises maps with promised places off");
        Answer(player, key, "Academy");
        Same(Academy, player.TeamId, "the team with promised places off");
        CallUp(player);
        PlusPlaceTests.Days(1);
        Same(0, PlusPlaceTests.Mails(player.Nick + Back), "a promise with promised places off");
    }

    private static IEnumerable<Wait> Off()
    {
        var player = Player(0);
        var matter = Letter(player);
        var key = KeyOf(matter);
        foreach (var wait in Open(matter)) yield return wait;
        Check(Answers().Contains(Rotation) && Answers().Contains(Down), "no new answers with the part on");
        Set(Mod, "QPPersonality", false);
        GamePages.Open("home");
        yield return Wait.Pause(.3f);
        var mail = DataEmails.Emails.Snapshot().Single(e => e.Subject?.StartsWith(player.Nick + PersonMailTests.Notice) == true);
        Emails.Open(mail);
        yield return Wait.Until(() => Active<EmailView>().Any(v => v._subject.text == mail.Subject), "the letter", 10f);
        yield return Wait.Pause(.5f);
        Same(0, Answers().Count, "answers with the part off");
        Refused(player, key, "Rotate");
        Refused(player, key, "Academy");
    }
}
