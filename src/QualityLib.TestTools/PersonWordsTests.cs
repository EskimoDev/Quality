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

internal static class PersonWordsTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";

    internal static void Register()
    {
        Test("one report for both teams, Hide and neutral", Report);
        Test("mixed levels, off, illness and a pending day", Timing);
        Test("a second word after leaving and returning", Return);
        Test("counting starts with the update", Upgrade);
        Test("no preference is looked at again after a change", Changed);
        Test("a newer section rests alone", Newer);
        Test("the game's own fall before an IGL change", Fall);
        Test("an agreed price with only new players", Price);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: words " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    internal static DataStaff Level(int level)
    {
        var staff = DataStaffs.GetMyStaffByRole(StaffRole.Psychologist) ?? throw new TestFailed("needs a psychologist");
        staff.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        staff.MentalStatus._currentStatus = MentalStatusType.Happy;
        // The effective level includes the CEO's help.
        for (var n = 0; n <= 200; n++)
        {
            staff.Attributes.SetValue(AttributeType.Psychology, n / 10f, false, false);
            if (staff.GetAttributeLevel(AttributeType.Psychology) == level) return staff;
        }
        throw new TestFailed($"couldn't set Psychology to {level}");
    }

    internal static List<DataEmail> Reports() => DataEmails.Emails.Snapshot().Where(e => e.Subject == "Player preferences").ToList();

    private static void Traits(DataPlayer player, int aim, int roots, int voice)
    {
        Lean(player, 1, aim);
        Lean(player, 0, roots);
        Lean(player, 3, voice);
        Lean(player, 2, 4); // Even the strongest score here never gives a word.
    }

    internal static bool OnCard(string text) => Active<RectTransform>().Where(r => r.name == "QualityEmailCard")
        .SelectMany(r => r.GetComponentsInChildren<TMP_Text>()).Any(t => t.text.Contains(text));

    private static IEnumerable<Wait> Report()
    {
        var academy = Experiments.Academy().GetAllPlayers().Snapshot();
        Enable();
        var staff = Level(18);
        var players = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Concat(academy).Take(9).ToArray();
        var names = new[] { "Builder", "Competitor", "Planner", "Explorer", "Guide", "Specialist", "No strong preference found" };
        Traits(players[0], -1, 1, 1);
        Traits(players[1], 2, -1, 1);
        Traits(players[2], -1, 2, 0);
        Traits(players[3], 0, -1, 1);
        Traits(players[4], 1, -1, 2);
        Traits(players[5], 0, 0, -1);
        Traits(players[6], 0, 0, 0);
        Ask(Store, "Hide", players[7].Id, true);
        Ask(Store, "SetNeutral", players[8].Id, true);
        Days(48);
        var letter = Reports().Single();
        Same(staff.Id, letter.Author.AuthorId, "who wrote");
        Check(!MailPage.NeedsAnswer(letter) && !letter.BodyBeforeContent.Contains("Builder"), "a question or saved details");
        Ask("AgreedPage", "OpenEmail", letter);
        yield return Wait.Until(() => OnCard("Builder"), "the psychologist's card", 10f);
        for (var i = 0; i < names.Length; i++) Check(OnCard(players[i].Nick) && OnCard(names[i]), $"missing {names[i]}");
        Check(!OnCard(players[7].Nick) && !OnCard(players[8].Nick), "a hidden or neutral player");
        Ask(Store, "Hide", players[0].Id, true);
        Ask(Store, "SetNeutral", players[1].Id, true);
        yield return Wait.Until(() => !OnCard(players[0].Nick) && !OnCard(players[1].Nick)
            && OnCard(players[2].Nick), "Hide and neutral on old mail", 5f);
        Set(Mod, "PersonTexts", false);
        yield return Wait.Until(() => !OnCard("Planner"), "all reports hidden", 5f);
    }

    private static IEnumerable<Wait> Timing()
    {
        Level(6);
        Days(96);
        Same(0, Reports().Count, "reports with Personality off");
        Enable();
        Traits(PlusTests.Players(1).Single(), 1, 1, 1);
        Days(48);
        Set(Mod, "QPPersonality", false);
        Days(10);
        Enable();
        Level(18).PhysicalStatus.CurrentStatus = PhysicalStatusType.Sick;
        Days(10);
        Level(18);
        Days(23);
        Same(0, Reports().Count, "before the second half was worked");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        DayAdvance.HasBegun();
        Same(1, Reports().Count, "one pending report after loading");
        Level(9);
        Days(84);
        Level(10);
        Days(79);
        Same(1, Reports().Count, "a second word below level 10 or too early");
        Days(1);
        Same(2, Reports().Count, "a second word on day 80");
        Days(80);
        Same(2, Reports().Count, "a third word");
    }

    private static ModPage Personality => ModPages.All.Single(p => p.Name.EndsWith(".player-personality"));

    /// <summary>What is written on the open Personality page.</summary>
    internal static TMP_Text[] Words() => Personality.Content is { } content && content != null
        ? content.GetComponentsInChildren<TMP_Text>().ToArray() : Array.Empty<TMP_Text>();

    /// <summary>Opens the Personality page for one player.</summary>
    internal static IEnumerable<Wait> Page(DataPlayer player)
    {
        GamePages.OpenPlayer(player);
        var page = PlayerStatisticsTabTests.Window;
        yield return Wait.Until(() => MainWindows._instance._currentWindow == page && page._player?.Id == player.Id, "the player's page", 10f);
        Personality.Open(player);
        yield return Wait.Until(() => GamePages.Current == Personality.Name && Personality.Player?.Id == player.Id, "the Personality page", 10f);
        yield return Wait.Pause(1f);
    }

    internal static bool Shows(string text) => Words().Any(t => GamePartsTests.IsSeen(t) && t.text.Contains(text));

    private static IEnumerable<Wait> Return()
    {
        var team = GlobalValues.DataTeam;
        var player = Experiments.Academy().GetAllPlayers().Snapshot().First();
        Enable();
        var staff = Level(18);
        Traits(player, 1, -2, 3);
        Traits(PlusTests.Players(1).Single(), 1, 1, 0);
        Days(48);
        var academy = team.GetAcademyTeam();
        academy.RemoveUser(player);
        Days(48);
        foreach (var wait in Page(player)) yield return wait;
        Check(Shows("Guide") && Shows("as of") && !Shows("Explorer"), "the first finding while away");
        academy.AddUser(player);
        Days(23);
        Same(2, Reports().Count, "early word on return");
        Days(1);
        Same(3, Reports().Count, "no word after half the time");
        foreach (var wait in Page(player)) yield return wait;
        Check(Shows("Guide") && Shows("Explorer") && !Shows("Competitor") && !Shows("as of") && Shows(staff.Surname), "both dated findings on return");
    }

    private static IEnumerable<Wait> Changed()
    {
        const string nothing = "No strong preference found";
        Enable();
        Level(18);
        var player = PlusTests.Players(1).Single();
        Traits(player, 0, 0, 0);
        Days(48);
        SaveNow();
        var record = Read();
        // Two titles, and a starting place matters more to them from tomorrow.
        record["Moves"]!["List"]!.AsArray().Add(new JsonObject
        {
            ["Person"] = player.Id, ["Trait"] = 1, ["From"] = 0, ["To"] = 1, ["Cause"] = 0,
            ["Day"] = (int)(GlobalValues.CurrentDate.Ticks / TimeSpan.TicksPerDay)
        });
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        Level(18);
        Days(1);
        foreach (var wait in Page(player)) yield return wait;
        Check(Shows(nothing) && Shows("may have changed"), "the old finding after the change");
        Days(47);
        foreach (var wait in Page(player)) yield return wait;
        Check(Shows("Competitor") && !Shows(nothing), "the new preference wasn't found");
    }

    private static IEnumerable<Wait> Upgrade()
    {
        Enable();
        Level(18);
        Days(47);
        SaveNow();
        var record = Read();
        record.AsObject().Remove("Words");
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        Days(47);
        Same(0, Reports().Count, "days from before the update counted");
        SaveNow();
        record = Read();
        record["Words"]!["Later"] = "kept";
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        Days(1);
        Same(1, Reports().Count, "first report after the update");
        SaveNow();
        Same("kept", Read()["Words"]!["Later"]!.GetValue<string>(), "a field from a later version");
    }

    private static IEnumerable<Wait> Newer()
    {
        var five = Start();
        Level(18);
        Days(47);
        SaveNow();
        var record = Read();
        record["Words"]!["Version"] = 99;
        record["Words"]!["Later"] = "kept";
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;
        Give(five[1]);
        Days(1);
        Same(Now, Moods(five), "ordinary IGL costs with Words resting");
        Same(0, Reports().Count, "a report from a newer section");
        SaveNow();
        Same("kept", Read()["Words"]!["Later"]!.GetValue<string>(), "a newer field after saving");
    }

    private static IEnumerable<Wait> Fall()
    {
        var five = Start();
        Give(five[1]);
        DayAdvance.ShouldStop();
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        P(five[0]).ApplyMentalShift(-1, MentalChangeReason.LockerRoomToxicity);
        Same("6 7 7 7 7", Moods(five), "the game's fall");
        SaveNow();
        var pending = Read().ToJsonString();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        Same("4 6 6 6 7", Moods(five), "the two steps on top of the game's own");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, pending))) yield return wait;
        Same("4 6 6 6 7", Moods(five), "another loss after the count rose");
    }

    private static IEnumerable<Wait> Price()
    {
        var old = Break()[0];
        var price = P(old).TransferCost;
        Check((bool)Ask(Store, "AgreePrice", P(old), price)!, "no price could be agreed");
        Set(Mod, "PersonNewOnly", true);
        Days(1);
        var buyer = PlusClauseTests.Buyer();
        buyer.TransferBudget = price * 2;
        PlusClauseTests.Bid(P(old), buyer, price);
        Check(!DataOffers.ContractTransfers.Snapshot().Any(o => o.UserId == old && o._isActiveNegolations), "a first-day player sold with only new players on");
        PlusClauseTests.CloseOrdinary(P(old));
        Set(Mod, "PersonNewOnly", false);
        PlusClauseTests.Bid(P(old), buyer, price);
        var move = DataOffers.ContractTransfers.Snapshot().SingleOrDefault(o => o.UserId == old && o._isActiveNegolations);
        Same(price, move?.TransferPrice ?? 0, "the agreed sale after switching back");
        yield break;
    }
}
