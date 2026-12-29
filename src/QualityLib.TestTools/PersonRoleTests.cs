using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using TMPro;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PersonMatterTests;
using static QualityLib.TestTools.PersonTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>QP Personality: the IGL, the academy team's leader and stepping back, by who has the role, the team and the wage in the game.</summary>
internal static class PersonRoleTests
{
    private const string Mod = PlusTests.Mod, Store = "PersonCharacter";
    internal const string RoleMail = ": agreed role,", NoticeMail = PersonMailTests.Notice;

    internal static void Register()
    {
        foreach (var voice in new[] { -1, 0, 1 }) Test($"the IGL tick with Voice {voice}", () => Tick(voice));
        Test("90 days as IGL over a save, then not before 90 more", Cover);
        Test("an empty IGL role filled by the game", Filled);
        Test("who would lead the academy team", Leads);
        Test("the academy leader's offer, move, save and sale", Leader);
        Test("a wage under 90% for the academy leader", LowWage);
        Test("the academy leader's contract starts with the part off", LeaderOff);
        Test("the leader's talent waits 16 weeks", Talent);
        Test("stepping back until the talent is sold", StepBack);
        Test("Roles on the Contract tab", Page);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("person: " + name, Mod, () => Run(run), opens: true);

        static IEnumerable<Wait> Run(Func<IEnumerable<Wait>> run)
        {
            Set(Mod, "OfferPage", false); // These look at the game's contract window.
            foreach (var wait in Fresh(null)) yield return wait;
            foreach (var wait in LoanContractDateTests.WithCleanCareer(run)) yield return wait;
        }
    }

    internal static PopupYesNo Question => PopupCreator.Instance._popupYesNo;
    /// <summary>Quality's own window about the IGL, if one is open. The game's question is there when a change costs nobody anything.</summary>
    internal static NativeWindow? IglWindow => (NativeWindow?)Ask("IglWindow", "get_Current");
    private static Button? InWindow(params string[] names) => IglWindow?.Content.GetComponentsInChildren<Button>().FirstOrDefault(b => names.Contains(b.name));
    internal static bool IsAsked => Question.gameObject.activeInHierarchy || InWindow("Cancel") != null;
    internal static string Asked => IglWindow is { } window ? string.Join("\n", window.Rect.GetComponentsInChildren<TMP_Text>().Select(t => t.text)) : Question._description.text;

    internal static void Yes()
    {
        if (InWindow("Yes", "Change now", "Break the agreement") is { } button) button.onClick.Invoke();
        else Question.ClickButtonYes();
    }

    internal static void No()
    {
        if (InWindow("Cancel") is { } button) button.onClick.Invoke();
        else Question.Close();
    }

    internal static void CloseQuestions()
    {
        while (IglWindow is { } window) window.Close();
        Question.gameObject.SetActive(false);
    }

    internal static ContractOfferPopup Window => PlusOfferTests.Popup;

    internal static (DataPlayer First, DataPlayer Other) Five()
    {
        var five = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot();
        return (five.First(p => p.IsIGL), five.First(p => !p.IsIGL));
    }

    internal static void CloseNotice()
    {
        if (PopupCreator.Instance._notification is { } notice) notice.gameObject.SetActive(false);
        if (PopupCreator.Instance._notification_biggerVersion is { } bigger) bigger.gameObject.SetActive(false);
    }

    private static IEnumerable<Wait> Tick(int voice)
    {
        var (first, other) = Five();
        PlayerSquadCard Card(DataPlayer player) => Active<PlayerSquadCard>().First(c => c._content.activeSelf && c._player?.Id == player.Id);
        try
        {
            foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
            Card(other).SetIGL();
            Check(other.IsIGL && !IsAsked, "the game's own tick didn't work with the part off");
            Card(first).SetIGL();
            Check(first.IsIGL, "the role didn't come back");
            var ratings = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().ToDictionary(p => p.Id, p => Shown(p.Rating));

            Enable();
            Lean(first, 3, 0);
            Lean(other, 3, voice);
            Card(other).SetIGL();
            Check(IsAsked && first.IsIGL, "the tick didn't ask first");
            var text = Asked;
            Same(voice < 0, text.Contains($"{other.Nick} would lead until "), "words about 90 days");
            Check(text.Contains($"{first.Nick}: up to two steps."), "the question doesn't name who gives up the role");
            No();
            yield return Wait.Pause(.2f);
            Check(first.IsIGL && !other.IsIGL, "Cancel changed the IGL");
            Card(other).SetIGL();
            Same(text, Asked, "the same question again");
            Yes();
            yield return Wait.Pause(.2f);
            Check(other.IsIGL && !first.IsIGL, "Yes didn't appoint");
            var rating = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Average(p => p.Rating);
            Check(text.Contains($"to {rating:0.0}"), $"the question promised another team rating than {rating:0.0}: {text}");
            var plain = Regex.Replace(text, "<.*?>", "");
            foreach (var p in GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot())
                Same(ratings[p.Id] != Shown(p.Rating), plain.Contains($"{p.Nick}: {ratings[p.Id]} to {Shown(p.Rating)}"), $"a line with the new rating of {p.Nick} in: {plain}");

            foreach (var p in GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot())
                Check(Card(p)._ratingValue.text.Replace(',', '.').Contains($"{p.Rating:0.0}".Replace(',', '.')), $"Squad still shows {Card(p)._ratingValue.text} for {p.Nick}, not {p.Rating:0.0}");

            static string Shown(float rating) => rating.ToString("0.0", Translations.Culture);
        }
        finally { CloseQuestions(); }
    }

    private static IEnumerable<Wait> Cover()
    {
        Enable();
        var (first, other) = Five();
        Lean(first, 3, 0);
        Lean(other, 3, -1);
        var ids = (First: first.Id, Other: other.Id);
        var mails = PlusPlaceTests.Mails(RoleMail);
        try
        {
            Ask(Store, "Appoint", other);
            Yes();
            yield return Wait.Pause(.2f);
            Check(other.IsIGL, "the cover didn't start");
            PlusPlaceTests.Days(40);
            SaveNow();
            foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
            (first, other) = (DataPlayers.Get(ids.First), DataPlayers.Get(ids.Other));
            PlusPlaceTests.Days(42);
            Same(mails, PlusPlaceTests.Mails(RoleMail), "an early reminder");
            PlusPlaceTests.Days(1);
            Same(mails + 1, PlusPlaceTests.Mails(RoleMail), "the reminder a week before the end");
            PlusPlaceTests.Days(6);
            Check(other.IsIGL, "the role went back too early");
            PlusPlaceTests.Days(1);
            Check(first.IsIGL && !other.IsIGL, "the role didn't go back after 90 days");
            Same(mails + 2, PlusPlaceTests.Mails(RoleMail), "the letter about the end");

            Ask(Store, "Appoint", other);
            Check(!IsAsked, "asked again before 90 more days");
            CloseNotice();
            PlusPlaceTests.Days(90);
            Ask(Store, "Appoint", other);
            Check(IsAsked, "not asked again after 90 more days");
        }
        finally
        {
            CloseNotice();
            CloseQuestions();
        }
    }

    private static IEnumerable<Wait> Filled()
    {
        Enable();
        var team = GlobalValues.DataTeam;
        var (first, _) = Five();
        Lean(first, 3, 1);
        DayAdvance.HasBegun();
        var before = PlusPlaceTests.Mails(first.Nick + NoticeMail);
        // Somebody well who is back in the five without the role is a change you made, see PersonIglTests.Benched.
        first.PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        team.MainSquad.Remove(first.Id);
        first.IsIGL = false;
        team.AssignIGLBySkill();
        var cover = team.GetMainSquadPlayers().Snapshot().Single(p => p.IsIGL);
        Check(cover.Id != first.Id, "the game picked somebody outside the five");
        Lean(cover, 3, 0); // Would have the role for good if you had given it to them. With -1 both are 90 days.
        team.MainSquad.Add(first.Id);
        PlusPlaceTests.Days(1);
        first.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        PlusPlaceTests.Days(88);
        Check(cover.IsIGL, "the cover ended early");
        Same(before, PlusPlaceTests.Mails(first.Nick + NoticeMail), "a notice about a role the game filled");
        PlusPlaceTests.Days(1);
        Check(first.IsIGL && !cover.IsIGL, "the role didn't go back");
        yield break;
    }

    /// <summary>Two of your players aged 32 with a long contract, and an academy with room for them.</summary>
    internal static List<DataPlayer> Veterans()
    {
        var players = AcademyPromiseTests.Prepare(2);
        foreach (var player in players)
        {
            player.BirthDate = GlobalValues.CurrentDate.AddYears(-32);
            player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(24);
            player.WillRetire = false;
        }
        return players;
    }

    internal static bool Opens(DataPlayer player)
    {
        Ask(Store, "OfferLead", player);
        var opened = Window.gameObject.activeSelf;
        if (opened) Window.gameObject.SetActive(false);
        return opened;
    }

    internal static ContractOffer Agreed(DataPlayer player)
    {
        Ask(Store, "OfferLead", player);
        Check(Window.gameObject.activeSelf, "the game's contract window didn't open");
        Window.CreateOffer();
        var offer = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Check(PlusPlaceTests.IsAgreed(offer), "the player didn't agree");
        return offer;
    }

    internal static void Begin(ContractOffer offer)
    {
        offer.TransferDate = GlobalValues.CurrentDate; // Else the contract starts in some days, and no map counts before that.
        ContractEngine.CreateNewContractPlayer(offer);
        DataOffers.ContractTransfers.Remove(offer);
        offer._isActiveNegolations = false;
    }

    private static IEnumerable<Wait> Leads()
    {
        var player = Veterans()[0];
        Check(!Opens(player), "the offer opened with the part off");
        Enable();
        Lean(player, 3, -1);
        Check(!Opens(player), "Voice -1 would lead");
        Lean(player, 3, 0);
        Check(!Opens(player), "Voice 0 would lead with a place and a long contract");
        player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(3);
        Check(Opens(player), "Voice 0 wouldn't lead with 3 months left");
        player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(24);
        Lean(player, 3, 1);
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-28);
        Check(!Opens(player), "a leader of 28");
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-32);
        Check(Opens(player), "Voice +1 wouldn't lead");
        Same(GlobalValues.TeamId, player.TeamId, "asking moved the player");
        yield break;
    }

    private static IEnumerable<Wait> Leader()
    {
        var players = Veterans();
        var ids = players.Select(p => p.Id).ToArray();
        var academy = GlobalValues.DataTeam.GetAcademyTeam().Id;
        Enable();
        foreach (var each in players) Lean(each, 3, 1);
        var player = players[0];
        var wage = (int)Math.Ceiling(player.Salary * .9m);
        var offer = Agreed(player);
        Same(GlobalValues.TeamId, player.TeamId, "the team before the first day");
        Check(!Opens(players[1]), "a second leader while the first has agreed");
        Begin(offer);
        yield return Wait.Pause(.3f);
        Same(academy, player.TeamId, "the leader's team");
        Same(wage, player.Salary, "the leader's wage");
        Check(new DateTime(player.Contract.EndDate.Ticks) <= new DateTime(GlobalValues.CurrentDate.Ticks).AddMonths(24), "a contract beyond 24 months");
        SaveNow();
        foreach (var wait in Load(SlotController.CurrentSlot)) yield return wait;
        player = DataPlayers.Get(ids[0]);
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-34);
        PlusPlaceTests.Days(35);
        Same(academy, player.TeamId, "the leader's team a month and two birthdays later");
        Check(!Opens(DataPlayers.Get(ids[1])), "a second leader");

        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(player, Rival()));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(1);
        Check(Opens(DataPlayers.Get(ids[1])), "nobody can follow a leader who was sold");
    }

    private static IEnumerable<Wait> LowWage()
    {
        var player = Veterans()[0];
        Enable();
        Lean(player, 3, 1);
        Ask(Store, "OfferLead", player);
        Window._wageTxt.text = $"{player.Salary * 80 / 100}";
        Window.CreateOffer();
        var offer = DataOffers.ContractOffers.Snapshot().Single(o => o.UserId == player.Id && o._isActiveNegolations);
        ContractEngine.Instance.CreateSigningContractEmail(offer);
        Check(!PlusPlaceTests.IsAgreed(offer), "80% of the wage was enough");
        PlusPlaceTests.Days(2);
        Same(GlobalValues.TeamId, player.TeamId, "the team after a no");
        yield break;
    }

    private static IEnumerable<Wait> LeaderOff()
    {
        var player = Veterans()[0];
        Enable();
        Lean(player, 3, 1);
        var offer = Agreed(player);
        Set(Mod, "QPPersonality", false);
        Begin(offer);
        yield return Wait.Pause(.3f);
        Same(GlobalValues.TeamId, player.TeamId, "a move with the part off");
        var wage = player.Salary;
        Enable();
        PlusPlaceTests.Days(3);
        Same(GlobalValues.TeamId, player.TeamId, "a late move after switching back on");
        Same(wage, player.Salary, "the wage after switching back on");
        Ask(Store, "Learn", player.Id, Choice("PersonTrait", "Voice"));
        Same("Offer", Read<string>(Ask(Store, "LeadRole", player)!, "Button"), "the button for asking again");
    }

    internal static string Rival() => Experiments.Rivals().First(t => t.GetAllPlayers().Count <= 7).Id;

    private static IEnumerable<Wait> Talent()
    {
        var leader = AcademyPromiseTests.Prepare(1).Single();
        Enable();
        foreach (var wait in AcademyPromiseTests.OpenSquad()) yield return wait;
        AcademyPromiseTests.Card(leader).MovePlayerToAcademy();
        AcademyPromiseTests.Settle(leader);
        leader.BirthDate = GlobalValues.CurrentDate.AddYears(-32);
        var squad = GlobalValues.DataTeam.GetAllPlayers().Snapshot();
        var talent = squad.OrderByDescending(p => p.Rating).First(); // The first in turn for a notice.
        talent.BirthDate = GlobalValues.CurrentDate.AddYears(-19);
        foreach (var player in squad) player.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        DayAdvance.HasBegun();
        SaveNow();
        var record = Read();
        record["Clubs"]![GlobalValues.TeamId]!["Lead"] = new JsonObject { ["Id"] = leader.Id, ["Offer"] = "test", ["Due"] = true, ["Moved"] = true, ["Talent"] = talent.Id };
        var (id, busy) = (talent.Id, squad.Last(p => p.Id != talent.Id).Id);
        foreach (var wait in Load(SlotController.CurrentSlot, () => File.WriteAllText(FileHere, record.ToJsonString()))) yield return wait;

        int Letters() => PlusPlaceTests.Mails(DataPlayers.Get(id).Nick + NoticeMail);
        void Weeks(int count)
        {
            for (var i = 0; i < count; i++)
            {
                PlusPlaceTests.Play(2, DataPlayers.Get(busy));
                PlusPlaceTests.Days(7);
            }
        }
        var all = PlusPlaceTests.Mails(NoticeMail);
        Weeks(15);
        Check(PlusPlaceTests.Mails(NoticeMail) > all, "nobody else sent a notice, so this proves nothing");
        Same(0, Letters(), "a notice before 16 weeks");
        Weeks(4); // Four more weeks later there would be a second letter, about the missed date.
        Same(1, Letters(), "no notice after 16 weeks");
    }

    private static IEnumerable<Wait> StepBack()
    {
        Enable();
        var player = PlusPlaceTests.WithPromise("Starter");
        var others = GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => p.Id != player.Id && !ContractEngine.IsOnLoan(p)).ToList();
        foreach (var each in others) each.BirthDate = GlobalValues.CurrentDate.AddYears(-25);
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-32);
        var (talent, other) = (others[0], others[1]);
        talent.BirthDate = GlobalValues.CurrentDate.AddYears(-19);
        Lean(player, 3, 1);
        var wage = player.Salary;
        Ask(Store, "AgreeStep", player, talent.Id);
        Same(wage, player.Salary, "the wage after stepping back");

        // A third of the maps is enough for the rotation and not for a start.
        var (notices, roles) = (PlusPlaceTests.Mails(player.Nick + NoticeMail), PlusPlaceTests.Mails(RoleMail));
        void Third()
        {
            PlusPlaceTests.Play(4, player);
            PlusPlaceTests.Play(8, other);
        }
        Third();
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Same(notices, PlusPlaceTests.Mails(player.Nick + NoticeMail), "a notice while the talent is here");

        ContractEngine.CreateNewContractPlayer(PlusTests.Offer(talent, Rival()));
        yield return Wait.Pause(.3f);
        PlusPlaceTests.Days(1);
        Same(roles + 1, PlusPlaceTests.Mails(RoleMail), "a letter about the end");
        Third();
        yield return Wait.Pause(.3f);
        PlusPlaceTests.ToMonday();
        Same(notices + 1, PlusPlaceTests.Mails(player.Nick + NoticeMail), "the promised start didn't come back");
    }

    private static IEnumerable<Wait> Page()
    {
        var (_, player) = Five();
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-32);
        static global::Player Page() => PlayerStatisticsTabTests.Window;
        static int Count(string text) => Page()._contract.GetComponentsInChildren<TMP_Text>().ToArray().Count(w => w.text.Contains(text) && GamePartsTests.IsSeen(w));
        GamePages.OpenPlayer(player);
        yield return Wait.Until(() => MainWindows._instance._currentWindow == MainWindows._instance._player && Page()._player?.Id == player.Id, "player page", 10f);
        Page()._contractButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(1f);
        Same(0, Count("Lead the academy team"), "roles with the part off");
        Enable();
        Lean(player, 3, 0);
        yield return Wait.Until(() => Count("Lead the academy team") == 1, "the roles", 5f);
        Check(GamePartsTests.IsSeen(Page()._contract.Cast<UserContractWindow>()._diagramController), "the game's wage history was hidden");
        Check(Count("Would do it") == 0, "an answer before the question");
        yield return Wait.Pause(.3f);
        var ask = Page()._contract.GetComponentsInChildren<Button>().First(b => Caption(b).Equals("Ask", StringComparison.OrdinalIgnoreCase));
        NativeTests.Press(ask.GetComponent<UnityEngine.RectTransform>());
        yield return Wait.Until(() => Count("Would do it") == 1, "the answer", 5f);
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-25);
        GameParts.Refresh();
        yield return Wait.Until(() => Count("Would do it") == 0, "no roles at 25", 5f);
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-32);
        GameParts.Refresh();
        yield return Wait.Until(() => Count("Would do it") == 1, "the roles again", 5f);
        Set(Mod, "QPPersonality", false);
        yield return Wait.Until(() => Count("Would do it") == 0, "off on the open tab", 5f);
    }
}
