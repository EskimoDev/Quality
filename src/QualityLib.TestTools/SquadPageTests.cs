using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlayerCareerTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Clicks on Quality's Squad page, and looks at the club's lists in the game afterwards.</summary>
internal static class SquadPageTests
{
    private const string Mod = "eskimodev.quality", Option = "Squad:SquadPage";
    private const float Calm = 0.4f; // What was removed is gone with the next frame, and a refresh comes with it.
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static string? _refused; // Nobody can make this player a starter.

    internal static void Register()
    {
        new Harmony(Plugin.Id + ".squadpage").Patch(AccessTools.Method(typeof(PlayerSquadCard), nameof(PlayerSquadCard.ClickAdd)), prefix: new HarmonyMethod(typeof(SquadPageTests), nameof(MayAdd)));
        TestCommands.Register("squadpage", "squadpage [overview|form|contracts] [pick <nick>] [compare <nick> <nick>] [club <name>]: opens Quality's Squad page like that, for a picture. "
            + "squadpage example: gives the club a bench and an academy with something to see. squadpage cost: how long drawing it takes. The first number only counts if the page wasn't open since the game started.", Command);

        Test("every move", Moves);
        Test("why a move can't be done", Reasons);
        Test("swap, cancel and a swap that is refused", Swap);
        Test("one, two and three picked, and one who leaves", Picks);
        Test("another club", OtherClub);
        Test("who needs attention", Attention);
        Test("a promised place needs attention", Promised);
        Test("the colour of the name", Colours);
        Test("comes and goes", ComesAndGoes);
        Test("no bench and no academy", Empty);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn($"squad page: {name}", Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static bool MayAdd(PlayerSquadCard __instance) => _refused == null || __instance._player?.Id != _refused;

    // The page

    private static SquadWindow Window => MainWindows._instance._squad.Cast<SquadWindow>();
    private static Transform? Page => Window.transform.Find("QualityPart");

    private static RectTransform[] Starting(string name, Transform? inside = null)
    {
        var place = inside == null ? Page : inside;
        return place == null ? Array.Empty<RectTransform>() : place.GetComponentsInChildren<RectTransform>().Where(r => r.name.StartsWith(name)).ToArray();
    }

    private static RectTransform[] Parts(string name, Transform? inside = null) => Starting(name, inside).Where(r => r.name == name).ToArray();
    private static RectTransform Part(string name, Transform? inside = null) => Parts(name, inside).FirstOrDefault() ?? throw new TestFailed($"there is no {name} on the page");
    private static RectTransform PlaceOf(DataPlayer player) =>
        Parts($"Card {player.Id}").Concat(Parts($"Row {player.Id}")).FirstOrDefault() ?? throw new TestFailed($"{player.Nick} isn't on the page");

    private static RectTransform Side => Part("SquadSide");
    private static bool SideSays(string text) => Texts(Side).Contains(text);

    /// <summary>What the panel on the right shows in the row with this label, the label included.</summary>
    private static string[] SideRow(string label) =>
        Texts((Side.GetComponentsInChildren<TMP_Text>().FirstOrDefault(t => t.text == label) ?? throw new TestFailed($"the panel has no row {label}")).transform.parent);

    private static IEnumerable<Wait> Press(RectTransform part)
    {
        part.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(Calm);
    }

    private static IEnumerable<Wait> Open(DataTeam? of = null)
    {
        var team = of ?? GlobalValues.DataTeam;
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.OpenTeam(team);
        yield return Wait.Until(() => MainWindows._instance._currentWindow?.TryCast<SquadWindow>()?._team?.Id == team.Id && Page != null, $"Quality's Squad page of {team.Name}", 10f);
        yield return Wait.Pause(Calm);
        yield return Wait.Until(() => !ModPages.IsReading, "the numbers from matches", 60f);
        yield return Wait.Pause(Calm);
    }

    private static IEnumerable<Wait> Redraw()
    {
        GameParts.Refresh(GamePart.Squad);
        yield return Wait.Pause(Calm);
    }

    // By their place, as a tab is named after its text, which can be in another language.
    private static IEnumerable<Wait> Tab(int index) => Press(Starting("Tab ")[index]);
    private const int Overview = 0, Form = 1, Contracts = 2;

    /// <summary>The ids the page keeps, only to know what has to be let go before a test picks someone.</summary>
    private static List<string> Picked
    {
        get
        {
            var page = GameParts.All.First(p => p.Part == GamePart.Squad && p.ModId == Mod).Draw.Target!;
            return (List<string>)(page.GetType().GetField("_picked", Any) ?? throw new TestFailed("SquadPage._picked is gone")).GetValue(page)!;
        }
    }

    private static IEnumerable<Wait> Pick(params DataPlayer[] players)
    {
        foreach (var id in Picked.ToList())
            foreach (var wait in Press(PlaceOf(DataPlayers.Get(id)))) yield return wait;
        foreach (var player in players)
            foreach (var wait in Press(PlaceOf(player))) yield return wait;
    }

    // The club

    private static List<DataPlayer> Starters => GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot();
    private static List<DataPlayer> Bench => GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => !Starts(p)).ToList();
    private static bool Starts(DataPlayer player) => GlobalValues.DataTeam.MainSquad.Contains(player.Id);

    /// <summary>Everything a move could change.</summary>
    private static string Lists()
    {
        var club = GlobalValues.DataTeam;
        var academy = club.GetAcademyTeam();
        return $"five {Of(club.MainSquad)}, club {Of(club.FullSquad)}, academy {(academy == null ? "none" : Of(academy.FullSquad))}, IGL {string.Join(" ", club.GetAllPlayers().Snapshot().Where(p => p.IsIGL).Select(p => p.Id))}";

        static string Of(Il2CppSystem.Collections.Generic.List<string> ids) => string.Join(" ", ids.Snapshot().OrderBy(id => id));
    }

    private static void Fill(DataTeam team, int count)
    {
        foreach (var free in TrainingTabsTests.FreeAgents().Take(Math.Max(0, count - team.FullSquad.Count)).ToList()) team.AddUser(free);
        Check(team.FullSquad.Count >= count, $"{team.Name} has {team.FullSquad.Count} players, and the test needs {count}");
    }

    /// <summary>Five starters, a bench of two at least and an academy with room, all of them well and 20 years old.</summary>
    private static (DataTeam Club, DataTeam Academy) Prepare()
    {
        var (club, academy) = (GlobalValues.DataTeam, Experiments.Academy());
        Fill(club, 7);
        SkipIf(club.FullSquad.Count > 8 || academy.FullSquad.Count > 8, "the club has no free places");
        SkipIf(PlayerSquadCard.RefuseIfLanHolds(club, academy), "a LAN tournament holds the squad");
        Same(5, Starters.Count, "starters before the test");
        foreach (var team in new[] { club, academy }) Career.MakeAvailable(team);
        foreach (var player in club.GetAllPlayersAndAcademy().Snapshot()) player.BirthDate = GlobalValues.CurrentDate.AddMonths(-240);
        foreach (var player in Bench) player.IsIGL = false; // A free agent can still be one from an earlier club.
        if (Starters.All(p => !p.IsIGL)) club.SetIGL(Starters[0].Id);
        return (club, academy);
    }

    private static IEnumerable<Wait> Move(DataPlayer player, SquadStep step)
    {
        foreach (var wait in Pick(player)) yield return wait;
        var button = Part($"Move {step}");
        Check(button.GetComponentInChildren<Button>().interactable, $"{step} is grey for {player.Nick}");
        foreach (var wait in Press(button)) yield return wait;
        if (!CoreBreakWarning.IsOpen) yield break;
        CoreBreakWarning.Confirm(); // The game's own warning about ranking points.
        yield return Wait.Pause(Calm);
    }

    // The moves

    private static IEnumerable<Wait> Moves()
    {
        var (club, academy) = Prepare();
        foreach (var wait in Open()) yield return wait;
        var starter = Starters.First(p => !p.IsIGL);
        // Real clicks, which only count if nothing lies on top.
        NativeTests.Press(PlaceOf(starter));
        yield return Wait.Pause(Calm);
        Check(SideSays("Player page") && Parts($"Move {SquadStep.Bench}").Length == 1, "a click on a card doesn't pick the player");
        NativeTests.Press(Part($"Move {SquadStep.Bench}"));
        yield return Wait.Pause(Calm);
        Check(!Starts(starter) && club.FullSquad.Contains(starter.Id), "the starter isn't on the bench");
        Same(4, Starters.Count, "starters after one went to the bench");
        Check(Parts($"Row {starter.Id}").Length == 1 && Parts($"Card {starter.Id}").Length == 0, "the page still has the player among the five");

        foreach (var wait in Move(starter, SquadStep.Start)) yield return wait;
        Check(Starts(starter), "the player doesn't start again");
        Same(5, Starters.Count, "starters after one came back");
        Check(Parts($"Card {starter.Id}").Length == 1, "the page has no card for the new starter");

        foreach (var wait in Move(starter, SquadStep.MakeIgl)) yield return wait;
        Same(starter.Id, string.Join(" ", club.GetAllPlayers().Snapshot().Where(p => p.IsIGL).Select(p => p.Id)), "the in-game leader");
        Check(!Part($"Move {SquadStep.MakeIgl}").GetComponentInChildren<Button>().interactable, "the leader can be made leader once more");

        var moved = Bench[0];
        foreach (var wait in Move(moved, SquadStep.ToAcademy)) yield return wait;
        Same(academy.Id, moved.TeamId, "the team after the move to the academy");
        Check(academy.FullSquad.Contains(moved.Id) && !club.FullSquad.Contains(moved.Id), "the clubs' lists don't have the move to the academy");

        foreach (var wait in Move(moved, SquadStep.CallUp)) yield return wait;
        Same(club.Id, moved.TeamId, "the team after the call");
        Check(club.FullSquad.Contains(moved.Id) && !academy.FullSquad.Contains(moved.Id) && !Starts(moved), "the called up player isn't on the bench of the main team");
    }

    private static IEnumerable<Wait> Reasons()
    {
        var (club, academy) = Prepare();
        foreach (var wait in Open()) yield return wait;
        var (benched, young) = (Bench[0], academy.GetAllPlayers().Snapshot()[0]);
        foreach (var wait in Blocked(benched, SquadStep.Start, "The team already has five starters. Bench someone first.")) yield return wait;
        foreach (var wait in Blocked(benched, SquadStep.MakeIgl, "Only a starter can be the in-game leader.")) yield return wait;

        benched.BirthDate = GlobalValues.CurrentDate.AddMonths(-360);
        foreach (var wait in Redraw()) yield return wait;
        foreach (var wait in Blocked(benched, SquadStep.ToAcademy, "Too old for the academy.")) yield return wait;
        benched.BirthDate = GlobalValues.CurrentDate.AddMonths(-240);

        Fill(academy, 10);
        foreach (var wait in Redraw()) yield return wait;
        foreach (var wait in Blocked(benched, SquadStep.ToAcademy, "The academy has no free place.")) yield return wait;

        Fill(club, 10);
        foreach (var wait in Redraw()) yield return wait;
        foreach (var wait in Blocked(young, SquadStep.CallUp, "The main team has no free place.")) yield return wait;

        static IEnumerable<Wait> Blocked(DataPlayer player, SquadStep step, string reason)
        {
            foreach (var wait in Pick(player)) yield return wait;
            var button = Part($"Move {step}");
            Check(!button.GetComponentInChildren<Button>().interactable, $"{step} can be clicked");
            Same(reason, button.GetComponent<StatusTooltip>()?._statusText, $"the reason under the mouse for {step}");
            var before = Lists();
            foreach (var wait in Press(button)) yield return wait;
            Same(before, Lists(), $"the club after a click on {step} while it is grey");
        }
    }

    private static IEnumerable<Wait> Swap()
    {
        Prepare();
        foreach (var wait in Open()) yield return wait;
        var (leaves, enters) = (Starters.First(p => p.IsIGL), Bench[0]);
        var before = Lists();
        foreach (var wait in Pick(enters, leaves)) yield return wait;

        foreach (var wait in Answer("Cancel")) yield return wait;
        Same(before, Lists(), "the club after Cancel");

        // The first step is done by then, so the leader has to come back, as the leader.
        _refused = enters.Id;
        try { foreach (var wait in Answer("Swap")) yield return wait; }
        finally { _refused = null; }
        Same(before, Lists(), "the club after the second step was refused");

        enters.PhysicalStatus.CurrentStatus = PhysicalStatusType.Vacation;
        foreach (var wait in Redraw()) yield return wait;
        Check(!Part("Swap the two").GetComponentInChildren<Button>().interactable, "someone on vacation can be swapped in");
        (enters.PhysicalStatus.CurrentStatus, leaves.PhysicalStatus.CurrentStatus) = (PhysicalStatusType.Active, PhysicalStatusType.Vacation);
        foreach (var wait in Redraw()) yield return wait;
        Check(!Part("Swap the two").GetComponentInChildren<Button>().interactable, "a starter on vacation can be swapped out, and couldn't be put back without a question");
        leaves.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        foreach (var wait in Redraw()) yield return wait;

        foreach (var wait in Answer("Swap")) yield return wait;
        Check(Starts(enters) && !Starts(leaves) && GlobalValues.DataTeam.FullSquad.Contains(leaves.Id), "the two haven't changed places");
        Same(5, Starters.Count, "starters after the swap");
        Same(1, Starters.Count(p => p.IsIGL), "leaders among the five after the swap");

        static IEnumerable<Wait> Answer(string button)
        {
            var asked = Lists();
            foreach (var wait in Press(Part("Swap the two"))) yield return wait;
            Check(ModMenu.IsOpen, "there was no question before the swap");
            Same(asked, Lists(), "the club before the answer");
            // By its text, as the last button of a window isn't named after it.
            var answer = Overlay.Root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == button || Texts(b.transform).Any(t => string.Equals(t, button, StringComparison.OrdinalIgnoreCase)));
            (answer != null ? answer : throw new TestFailed($"there is no button {button}, only {string.Join(", ", Overlay.Root.GetComponentsInChildren<Button>().Select(b => b.name))}")).onClick.Invoke();
            yield return Wait.Pause(Calm);
            Check(!ModMenu.IsOpen, $"the question is still open after {button}");
        }
    }

    // Who is picked

    private static IEnumerable<Wait> Picks()
    {
        var (club, _) = Prepare();
        foreach (var wait in Open()) yield return wait;
        var (one, two, three) = (Starters[0], Bench[0], Starters[1]);

        foreach (var wait in Pick(one)) yield return wait;
        Check(Texts(Side).Any(t => t.Contains($"\"{one.Nick}\"")) && Starting("Move ").Length > 0, "the facts or the moves for the picked player are missing");

        foreach (var wait in Press(PlaceOf(two))) yield return wait;
        Compared(one, two);
        Check(Starting("Move ").Length == 0 && Parts("Swap the two").Length == 1 && Parts("Full comparison").Length == 1, "the buttons aren't those for two players");

        foreach (var wait in Press(PlaceOf(three))) yield return wait;
        Compared(one, three);
        Check(!SideSays(two.Nick), "the second player is still compared after a third was picked");

        foreach (var wait in Press(PlaceOf(one))) yield return wait;
        Check(!SideSays("Comparison") && Texts(Side).Any(t => t.Contains($"\"{three.Nick}\"")), "the other one isn't shown alone after the first was let go");

        club.RemoveUser(three);
        foreach (var wait in Redraw()) yield return wait;
        Check(Parts($"Card {three.Id}").Length + Parts($"Row {three.Id}").Length == 0, "someone who left is still on the page");
        Check(SideSays("Needs attention") && Starting("Move ").Length == 0, "someone who left is still picked");

        var next = Starters[0];
        foreach (var wait in Pick(next)) yield return wait;
        foreach (var wait in Open(Experiments.Rivals().First())) yield return wait;
        foreach (var wait in Open()) yield return wait;
        Check(SideSays("Needs attention"), "a player stayed picked although another club was open in between");

        static void Compared(DataPlayer left, DataPlayer right) =>
            Check(SideSays("Comparison") && SideSays(left.Nick) && SideSays(right.Nick), $"{left.Nick} and {right.Nick} aren't compared: {string.Join(" | ", Texts(Side))}");
    }

    // Another club

    private static bool IsHidden(DataPlayer player) =>
        ScoutingVisibility.IsHiddenFromScout(player, GlobalValues.TeamId, ScoutingRow.GetScoutAbilityLevel(), GlobalValues.DataTeam.GetAcademyTeam()?.Id);

    private static bool IsPaid(DataPlayer player) => player.Contract is { IsContract: true, Salary: > 0 };
    private static string Digits(string text) => new(text.Where(char.IsDigit).ToArray());

    private static IEnumerable<Wait> OtherClub()
    {
        // An ordinary scout, who can judge some players and not others.
        if (DataStaffs.GetMyStaffByRole(StaffRole.Scout) is { } scout) scout.Attributes.SetValue(AttributeType.Playerability, 13, false, false);
        // Best with someone the scout knows among the five, so that there is an order to give away.
        var rivals = Experiments.Rivals().Where(t => Five(t).Any(p => IsHidden(p) && IsPaid(p))).ToList();
        SkipIf(rivals.Count == 0, "the scout can judge everyone");
        var rival = rivals.FirstOrDefault(t => Five(t).Any(p => !IsHidden(p) && IsPaid(p))) ?? rivals[0];
        var five = Five(rival);
        var hidden = five.First(p => IsHidden(p) && IsPaid(p));
        Set(Mod, "SquadWholeClub", true);
        foreach (var wait in Open(rival)) yield return wait;
        foreach (var tab in new[] { Overview, Form, Contracts })
        {
            foreach (var wait in Tab(tab)) yield return wait;
            Check(!SideSays("Needs attention") && !SideSays("Agreed terms") && Starting("Attention ").Length == 0, "another club has something only the own one has");
            Check(Parts("Renew contracts").Length + Parts("All agreed terms").Length == 0, "another club has the buttons for contracts");
            foreach (var wait in Pick(hidden)) yield return wait;
            Same(0, Starting("Move ").Length, "moves for a player of another club");
            Same(0, SquadActions.For(hidden).Count, "moves the library offers for a player of another club");
            Same(0, Parts("Stars", Side).Length, "stars beside a hidden player");
            Check(Texts(Side).All(t => Digits(t) != $"{hidden.Contract.Salary}"), "the panel gives a hidden wage away");
            if (tab == Overview) Check(SideRow("Potential").Contains("?"), "the potential of a hidden player isn't a question mark");
            if (tab == Contracts) Check(SideRow("Wage a month").Contains("?") && SideRow("Market wage a month").Contains("?"), "a wage of a hidden player isn't a question mark");
            foreach (var wait in Pick()) yield return wait;
        }

        foreach (var wait in Pick(hidden, five.First(p => p != hidden && p.Id != hidden.Id))) yield return wait;
        Check(!Part("Full comparison").GetComponentInChildren<Button>().interactable, "the game's comparison can be opened for a hidden player, and shows the wage and the potential");
        foreach (var wait in Pick()) yield return wait;

        foreach (var player in five.Where(IsHidden))
            foreach (var place in Parts($"Card {player.Id}").Concat(Parts($"Row {player.Id}")))
            {
                Check(Parts("Stars", place).Length == 0 && Texts(place).Contains("?"), $"{place.name} shows how good a hidden player is");
                Check(!IsPaid(player) || Texts(place).All(t => Digits(t) != $"{player.Contract.Salary}"), $"{place.name} shows a hidden wage");
            }

        // Neither way round may the order say who earns more.
        var usual = Order();
        for (var way = 0; way < 2; way++)
        {
            foreach (var wait in Press(Part("Title Wage"))) yield return wait;
            var order = Order();
            var known = five.Count(p => !IsHidden(p) && IsPaid(p));
            Check(order.Take(known).All(p => !IsHidden(p)), "a hidden player stands among those whose wage is known");
            Same(Names(usual.Where(IsHidden)), Names(order.Where(IsHidden)), "the order of the hidden players");
            var wages = order.Take(known).Select(p => p.Contract.Salary).ToList();
            Check(wages.SequenceEqual(way == 0 ? wages.OrderByDescending(w => w) : wages.OrderBy(w => w)), "the wages that are known aren't in order");
        }

        var other = five.First(p => p.Id != hidden.Id);
        foreach (var wait in Pick(hidden, other)) yield return wait;
        Same(0, Parts("Swap the two").Length, "swaps at another club");
        Same("?", SideRow("Skill")[0], "the skill of a hidden player in the comparison");
        Same("?", SideRow("Wage a month")[0], "the wage of a hidden player in the comparison");

        Part("Overview").GetComponentInChildren<Button>().onClick.Invoke();
        yield return Wait.Until(() => GamePages.Current == Mod + ".team" && MainWindows._instance._nameWindow.text.Contains(rival.Name), "Overview for the club on the page", 5f);

        static List<DataPlayer> Five(DataTeam team) => team.GetMainSquadPlayers().Snapshot();
        static string Names(IEnumerable<DataPlayer> players) => string.Join(", ", players.Select(p => p.Nick));
        List<DataPlayer> Order() => five.OrderByDescending(p => Part($"Row {p.Id}").position.y).ToList();
    }

    // Needs attention

    private static string Notices() =>
        string.Join(", ", Starting("Attention ").OrderByDescending(r => r.position.y).Select(r => DataPlayers.Get(r.name["Attention ".Length..]).Nick));

    private static string Nicks(params DataPlayer[] players) => string.Join(", ", players.Select(p => p.Nick));

    /// <summary>Nobody has a reason to be on the list.</summary>
    private static List<DataPlayer> AllWell()
    {
        var (club, _) = Prepare();
        foreach (var player in club.GetAllPlayersAndAcademy().Snapshot())
        {
            player.MentalStatus._currentStatus = MentalStatusType.Happy;
            if (player.Contract is { IsContract: true } contract) contract.EndDate = GlobalValues.CurrentDate.AddMonths(24);
        }
        var players = club.GetAllPlayers().Snapshot().Where(p => p.Contract is { IsContract: true }).ToList();
        Check(players.Count >= 5, "the test needs five players with a contract");
        return players;
    }

    /// <summary>Has the library say that only these have played, in the last three and in the last twelve months.</summary>
    private static void Played(params (DataPlayer Player, int Maps, double Rating, int YearMaps, double YearRating)[] lines)
    {
        var answers = (Dictionary<StatsQuestion, StatsAnswer>)(typeof(Statistics).GetField("Answers", Any) ?? throw new TestFailed("Statistics.Answers is gone")).GetValue(null)!;
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        Put(3, lines.ToDictionary(l => l.Player.Id, l => Line(l.Maps, l.Rating)));
        Put(12, lines.ToDictionary(l => l.Player.Id, l => Line(l.YearMaps, l.YearRating)));

        void Put(int months, Dictionary<string, PlayerLine> players)
        {
            var question = new StatsQuestion(today.AddMonths(-months), today);
            answers[question] = Statistics.In(question) with { Players = players };
        }

        static PlayerLine Line(int maps, double rating)
        {
            object stats = new PlayerStats();
            const int rounds = 20;
            foreach (var (name, value) in new[] { ("Maps", (double)maps), ("Rounds", maps * rounds), ("Score", rating * maps * rounds) })
            {
                var property = typeof(PlayerStats).GetProperty(name, Any) ?? throw new TestFailed($"PlayerStats.{name} is gone");
                property.SetValue(stats, Convert.ChangeType(value, property.PropertyType));
            }
            return new((PlayerStats)stats, 0, 0, 0, 1, "");
        }
    }

    private static IEnumerable<Wait> Attention()
    {
        var players = AllWell();
        var (first, second, third, fourth, fifth) = (players[0], players[1], players[2], players[3], players[4]);
        foreach (var wait in Open()) yield return wait;
        Played();
        foreach (var wait in Redraw()) yield return wait;
        Same("", Notices(), "the list with nothing to say");
        Check(SideSays("All is well"), "the page doesn't say that all is well");

        // Just inside every limit.
        first.Contract.EndDate = GlobalValues.CurrentDate.AddDays(90);
        second.MentalStatus._currentStatus = MentalStatusType.Nervous;
        third.PhysicalStatus.SetStatus(PhysicalStatusType.Vacation, PhysicalStatusChangeReason.VacationStart, 7);
        Played((first, 10, 1.00, 20, 1.14), (fourth, 9, 0.80, 20, 1.20), (fifth, 10, 0.80, 19, 1.20));
        foreach (var wait in Redraw()) yield return wait;
        Same("", Notices(), "the list with everyone just inside the limits");

        // Health, contracts from the shortest, mood, form. The first one also has little time left, and is there once.
        first.PhysicalStatus.SetStatus(PhysicalStatusType.Sick, PhysicalStatusChangeReason.Illness, 5);
        first.Contract.EndDate = GlobalValues.CurrentDate.AddDays(5);
        second.MentalStatus._currentStatus = MentalStatusType.Happy;
        second.Contract.EndDate = GlobalValues.CurrentDate.AddDays(89);
        third.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.VacationEnd, 0);
        third.Contract.EndDate = GlobalValues.CurrentDate.AddDays(10);
        fourth.MentalStatus._currentStatus = MentalStatusType.Depressed;
        Played((fifth, 10, 0.95, 20, 1.15));
        foreach (var wait in Redraw()) yield return wait;
        Same(Nicks(first, third, second, fourth), Notices(), "the four most urgent");

        first.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
        first.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(24);
        foreach (var wait in Redraw()) yield return wait;
        Same(Nicks(third, second, fourth, fifth), Notices(), "the list once the first one is well");
        Check(Texts(Part($"Attention {fifth.Id}")).Contains("0.95"), "the rating of the last three months isn't there");

        // Falling form isn't about the period in the list.
        foreach (var choice in new[] { 3, 0 }) // Twelve months and one.
        {
            Part("Period").GetComponentInChildren<TMP_Dropdown>().value = choice;
            yield return Wait.Pause(Calm);
            Same(Nicks(third, second, fourth, fifth), Notices(), "the list with another period");
        }

        foreach (var wait in Press(Part($"Attention {fifth.Id}"))) yield return wait;
        Check(Texts(Side).Any(t => t.Contains($"\"{fifth.Nick}\"")) && Starting("Move ").Length > 0, "a click on the list doesn't pick the player");
    }

    private static IEnumerable<Wait> Promised()
    {
        AllWell();
        var player = PlusPlaceTests.WithPromise("Starter");
        PlusPlaceTests.Play(12, PlusPlaceTests.Other(player));
        yield return Wait.Pause(0.3f);
        foreach (var wait in Open()) yield return wait;
        Played();
        foreach (var wait in Redraw()) yield return wait;
        Same(player.Nick, Notices(), "the list with a promise that isn't kept");
        Check(Texts(Part($"Attention {player.Id}")).Contains("0 of 12"), "the maps of the promise aren't there");
    }

    // The colour of the name

    /// <summary>The five cases the guard was drawn for, on the game's own flags. The numbers are worked out here once more.</summary>
    private static IEnumerable<Wait> Colours()
    {
        foreach (var (country, club, what) in new[]
        {
            ("Japan", "#c8202e", "a red club on a white flag"), ("Turkey", "#d0182a", "a red club on a red flag"), ("Germany", "#141416", "a black club on black in the flag"),
            ("Poland", "#f2f2f2", "a white club on white in the flag"), ("Netherlands", "#ef7d1a", "an orange club on red, white and blue"),
        })
        {
            FlagCloth? cloth = null;
            FlagCloth.Get(country, made => cloth = made);
            yield return Wait.Until(() => cloth != null, $"the cloth of {country}", 20f);
            // Behind the letters on both sides of the player: 10 to 85 and 200 to 272 across the card, 80 to 170 down. The card begins at 34, 26.
            var (left, right) = (cloth!.Average(44, 106, 75, 90), cloth.Average(234, 106, 72, 90));
            var own = Of(club);
            var ink = Ink(own, null, left, right);
            var contrast = Math.Min(Contrast(ink, left), Contrast(ink, right));
            Check(contrast >= 1.35 && Bright(ink) >= 0.08, $"{what}: the name has a contrast of {contrast:0.00} and a brightness of {Bright(ink):0.00}");
            if (club == "#141416") Check(ink != own, "a black name stays black");
        }

        var (dark, white) = (Of("#12151d"), Of("#f5f6f8"));
        Check(Ink(Of("#ef7d1a"), null, dark, dark) == Of("#ef7d1a"), "a colour that can be read was changed");
        Check(Ink(Of("#0b1030"), Of("#f0c419"), dark, dark) == Of("#f0c419"), "the second colour isn't used in place of one that is too dark");
        Check(Ink(null, null, dark, dark) == white, "a club without colours doesn't get white");
        Check(Ink(Of("#a02020"), null, Of("#a02020"), Of("#a02020")) != Of("#a02020"), "the name has the colour of what is behind it");

        static Color Of(string hex) => ColorUtility.TryParseHtmlString(hex, out var color) ? color : throw new TestFailed($"{hex} is no colour");
        static Color Ink(Color? first, Color? second, Color left, Color right) => (Color)TrainingPageTests.Ask("SquadCards", "InkFor", first, second, left, right)!;
        static double Part(float value) => value <= 0.04045f ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        static double Bright(Color color) => 0.2126 * Part(color.r) + 0.7152 * Part(color.g) + 0.0722 * Part(color.b);
        static double Contrast(Color a, Color b) => (Math.Max(Bright(a), Bright(b)) + 0.05) / (Math.Min(Bright(a), Bright(b)) + 0.05);
    }

    // The game's own page

    private static bool HasButton(string name) => Active<Button>().Any(b => b.name == name);

    private static IEnumerable<Wait> ComesAndGoes()
    {
        PlusOfferTests.On(); // For Agreed terms.
        foreach (var wait in Open()) yield return wait;
        Check(!GamePartsTests.IsSeen(GameCard()), "the game's own cards still show");
        Check(!HasButton("Contracts") && !HasButton("Agreed terms"), "the bar at the top has buttons that are on the page");
        foreach (var wait in Tab(Contracts)) yield return wait;
        Check(Parts("Renew contracts").Length == 1 && Parts("All agreed terms").Length == 1, "the tab Contracts lacks a button");

        Set(Mod, Option, false);
        yield return Wait.Pause(Calm);
        Gone("with the option off");
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("squad");
        yield return PageReady("squad", 0.5f);
        yield return Wait.Pause(Calm);
        Gone("after opening it with the option off");

        Set(Mod, Option, true);
        yield return Wait.Until(() => Page != null, "Quality's page with the option on again", 5f);
        yield return Wait.Pause(Calm);
        Check(!HasButton("Contracts") && !HasButton("Agreed terms"), "the bar at the top kept its buttons with the option on again");

        try
        {
            GlobalValues.IsTutorial = true;
            GameParts.Refresh();
            yield return Wait.Pause(Calm);
            Check(Page == null && GamePartsTests.IsSeen(GameCard()), "the game's own cards aren't there in the tutorial"); // The game has no renewals then, so neither has the bar.
        }
        finally
        {
            GlobalValues.IsTutorial = false;
            GameParts.Refresh();
        }

        static PlayerSquadCard GameCard() => Active<PlayerSquadCard>().FirstOrDefault(c => c._content.activeSelf && c._player?.Id == Starters[0].Id) ?? throw new TestFailed("the game has no card for a starter");

        static void Gone(string when)
        {
            Check(Page == null && GamePartsTests.IsSeen(GameCard()), $"the game's own cards aren't there {when}");
            Check(HasButton("Contracts") && HasButton("Agreed terms"), $"the bar at the top lacks Contracts or Agreed terms {when}");
        }
    }

    private static IEnumerable<Wait> Empty()
    {
        var club = GlobalValues.DataTeam;
        foreach (var player in Bench) club.RemoveUser(player);
        Same(5, Starters.Count, "starters before the test");
        if (club.GetAcademyTeam() is { } academy) academy.OriginTeamId = ""; // The game finds it by this.
        SkipIf(club.GetAcademyTeam() != null, "the academy can't be taken away here");
        Career.MakeAvailable(club);
        foreach (var wait in Open()) yield return wait;
        var table = Part("SquadTable");
        Same(1, Texts(table).Count(t => t == "Nobody"), "groups with nobody in them");
        Check(Starting("Row ").Length == 0 && Texts(table).All(t => !t.StartsWith("Academy")), "the table has an academy, or a player on the bench");

        var starter = Starters[0];
        foreach (var wait in Pick(starter)) yield return wait;
        Check(Parts($"Move {SquadStep.ToAcademy}").Length == 0 && Parts($"Move {SquadStep.Bench}").Length == 1, "the moves aren't those of a club without an academy");
        foreach (var wait in Press(Part($"Move {SquadStep.Bench}"))) yield return wait;
        Check(!Starts(starter), "the starter isn't on the bench");
        Check(Parts($"Row {starter.Id}").Length == 1 && Texts(Page).Contains("Free place"), "the page doesn't show the free place and who is on the bench");
    }

    // The command

    private static IEnumerable<Wait> Command(string[] words)
    {
        if (words.FirstOrDefault() == "cost")
        {
            foreach (var wait in Cost()) yield return wait;
            yield break;
        }
        if (words.FirstOrDefault() == "example")
        {
            var (club, academy) = (GlobalValues.DataTeam, Experiments.Academy());
            Fill(club, 8);
            foreach (var one in new[] { club, academy }) Career.MakeAvailable(one);
            var (five, bench) = (Starters, Bench);
            foreach (var player in five.Concat(bench))
            {
                player.MentalStatus._currentStatus = MentalStatusType.Happy;
                if (player.Contract is { IsContract: true } contract) contract.EndDate = GlobalValues.CurrentDate.AddMonths(22);
            }
            five[2].Contract.EndDate = GlobalValues.CurrentDate.AddDays(52);
            bench[0].MentalStatus._currentStatus = MentalStatusType.Depressed;
            bench[1].PhysicalStatus.SetStatus(PhysicalStatusType.Sick, PhysicalStatusChangeReason.Illness, 4);
            five[4].Contract.EndDate = GlobalValues.CurrentDate.AddDays(80);
            TestCommands.Print($"five {string.Join(" ", five.Select(p => p.Nick))}, bench {string.Join(" ", bench.Select(p => p.Nick))}, academy {string.Join(" ", academy.GetAllPlayers().Snapshot().Select(p => p.Nick))}");
            yield break;
        }
        var (tab, team, nicks) = (Overview, GlobalValues.DataTeam, new List<string>());
        for (var i = 0; i < words.Length; i++)
            switch (words[i])
            {
                case "overview": tab = Overview; break;
                case "form": tab = Form; break;
                case "contracts": tab = Contracts; break;
                case "pick" when i + 1 < words.Length: nicks.Add(words[++i]); break;
                case "compare" when i + 2 < words.Length: nicks.AddRange(new[] { words[++i], words[++i] }); break;
                case "club" when i + 1 < words.Length: // A name can have several words, so it comes last.
                    var name = string.Join(' ', words[(i + 1)..]);
                    team = DataTeams.ERSTable().Snapshot().Find(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) ?? throw new TestFailed($"no team is called {name}");
                    i = words.Length;
                    break;
                default: throw new TestFailed("use squadpage [overview|form|contracts] [pick <nick>] [compare <nick> <nick>] [club <name>] or squadpage cost");
            }
        foreach (var wait in Open(team)) yield return wait;
        foreach (var wait in Tab(tab)) yield return wait;
        var people = team.GetAllPlayers().Snapshot().Concat(team.GetAcademyTeam()?.GetAllPlayers().Snapshot() ?? new()).ToList();
        foreach (var wait in Pick(nicks.Select(nick => people.Find(p => string.Equals(p.Nick, nick, StringComparison.OrdinalIgnoreCase)) ?? throw new TestFailed($"nobody at {team.Name} is called {nick}")).ToArray())) yield return wait;
    }

    private static readonly List<double> Spent = new();
    private static bool _isTimed;

    private static void Began(out long __state) => __state = Stopwatch.GetTimestamp();
    private static void Ended(long __state) => Spent.Add((Stopwatch.GetTimestamp() - __state) * 1000d / Stopwatch.Frequency);

    /// <summary>Only what Quality draws. The game fills its own page before that, with or without ours.</summary>
    private static IEnumerable<Wait> Cost()
    {
        const int times = 10;
        if (!_isTimed)
        {
            var draw = AccessTools.Method(AccessTools.TypeByName("Quality.SquadPage"), "Draw") ?? throw new TestFailed("Quality.SquadPage.Draw is gone");
            new Harmony(Plugin.Id + ".squadpagecost").Patch(draw, prefix: new HarmonyMethod(typeof(SquadPageTests), nameof(Began)), postfix: new HarmonyMethod(typeof(SquadPageTests), nameof(Ended)));
            _isTimed = true;
        }
        var later = new List<double>();
        for (var i = 0; i <= times; i++)
        {
            Spent.Clear();
            foreach (var wait in Open()) yield return wait;
            Check(Spent.Count > 0, "the page wasn't drawn");
            if (i == 0) TestCommands.Print($"first opening {Spent[0]:0.0} ms, drawn {Spent.Count} times");
            else later.Add(Spent[0]);
        }
        later.Sort();
        TestCommands.Print($"{times} later openings: {later[times / 2]:0.0} ms in the middle, {later[^1]:0.0} ms at most");
    }
}
