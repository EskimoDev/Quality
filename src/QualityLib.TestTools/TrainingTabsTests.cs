using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.TrainingRoleTests;

namespace QualityLib.TestTools;

/// <summary>Clicks on Quality's Training page, and looks at what the game trains afterwards.</summary>
internal static class TrainingTabsTests
{
    private const string Mod = "eskimodev.quality", Option = "Training:TrainingPage";

    internal static void Register()
    {
        Test("comes and goes", ComesAndGoes);
        Test("the tab the game asks for", AskedFor);
        Test("a tick changes the plan", Ticks);
        Test("apply, apply all and undo", Applies);
        Test("double clicks", DoubleClicks);
        Test("no undo without anything to bring back", NothingToUndo);
        Test("marks, map names and empty boxes", Looks);
        Test("the lock and the goal", LockAndGoal);
        Test("words and numbers", Forecasts);
        Test("automatic training in both places", Autos);
        Test("quick, and nothing is left behind", Quick);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn($"training tabs: {name}", Mod, run, fresh: true);
    }

    private static TrainingWindow Window => MainWindows._instance._training.Cast<TrainingWindow>();
    internal static Transform? Page => Window.transform.Find("QualityPart");

    internal static RectTransform[] Parts(string name, Transform? inside = null) =>
        (inside ?? Page) is { } place && place != null ? place.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).ToArray() : Array.Empty<RectTransform>();

    internal static RectTransform Part(string name, Transform? inside = null) => Parts(name, inside).FirstOrDefault() ?? throw new TestFailed($"there is no {name} on the page");

    internal static string TextOf(Component part) => Regex.Replace(string.Join(" | ", part.GetComponentsInChildren<TMP_Text>().Select(t => t.text)), "<.*?>", "");

    internal static IEnumerable<Wait> Press(RectTransform part)
    {
        part.GetComponentInChildren<Button>().onClick.Invoke();
        yield return Wait.Pause(Calm);
    }

    // What was removed is gone with the next frame, and a refresh comes with it. And the page ignores a second click on APPLY and the like for 0.3 seconds.
    private const float Calm = 0.4f, Quickly = 0.05f;

    internal static IEnumerable<Wait> Tick(RectTransform part)
    {
        var box = part.GetComponentInChildren<Toggle>();
        box.isOn = !box.isOn;
        yield return Wait.Pause(Calm);
    }

    internal static IEnumerable<Wait> OpenPage()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        Check(GamePages.Open("training"), "Training can't be opened");
        yield return PageReady("training", 0.5f);
        yield return Wait.Until(() => Page != null && Tabs().Length == TabNames.Length, "Quality's Training page", 10f);
        yield return Wait.Pause(0.2f);
    }

    private static readonly string[] TabNames = { "Overview", "Players", "Maps" };

    // A tab is named after its text, which can be in another language.
    private static RectTransform[] Tabs() => Page is { } page && page != null ? page.GetComponentsInChildren<RectTransform>().Where(r => r.name.StartsWith("Tab ")).ToArray() : Array.Empty<RectTransform>();

    /// <summary>Only the chosen row has the blue button. Without this, the choice is the one of the test before.</summary>
    private static IEnumerable<Wait> ChooseFirst() => Press(Parts("TrainingAdvice").First(r => Parts("Apply Grey", r).Length + Parts("Apply Cyan", r).Length > 0));

    internal static IEnumerable<Wait> Tab(string name)
    {
        foreach (var wait in Press(Tabs()[Array.IndexOf(TabNames, name)])) yield return wait;
        Check(Parts($"Training {name}").Length == 1, $"the tab {name} didn't open");
    }

    private static IEnumerable<Wait> PlayersTab(DataPlayer player)
    {
        foreach (var wait in Tab("Players")) yield return wait;
        foreach (var wait in Press(Part($"Squad {player.Id}"))) yield return wait;
        Check(TextOf(Part("TrainingWho")).Contains(player.Nick), $"{player.Nick} isn't the one who is open");
    }

    // The command

    internal static IEnumerable<Wait> Show(string tab, string nick)
    {
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in Tab(char.ToUpperInvariant(tab[0]) + tab[1..])) yield return wait;
        if (nick == "") yield break;
        var player = GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Find(p => string.Equals(p.Nick, nick, StringComparison.OrdinalIgnoreCase)) ?? throw new TestFailed($"nobody at the club is called {nick}");
        if (tab == "players") foreach (var wait in Press(Part($"Squad {player.Id}"))) yield return wait;
    }

    internal static IEnumerable<DataPlayer> FreeAgents() => DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Where(p => string.IsNullOrEmpty(p.TeamId) && !p.Retired && p.Attributes != null);

    /// <summary>
    /// A bench of two, an academy, skills from 8 to 18, ordinary plans, an empty slot, a skill at 20, a player without a plan, one who is injured,
    /// and a physiotherapist on vacation.
    /// </summary>
    internal static void Example()
    {
        var team = GlobalValues.DataTeam;
        foreach (var free in FreeAgents().Take(Math.Max(0, 7 - team.GetAllPlayers().Count)).ToList()) team.AddUser(free);
        var academy = Experiments.Academy();
        foreach (var each in new[] { team, academy })
        {
            Career.MakeAvailable(each);
            Career.MaxMorale(each);
        }
        DataTrainings.Trainings.Clear();
        var players = team.GetAllPlayersAndAcademy().Snapshot().Where(p => p?.Attributes != null).ToList();
        var roles = new[] { (PlayerMainRole.Rifler, PlayerSecondaryRole.None), (PlayerMainRole.AWPer, PlayerSecondaryRole.None), (PlayerMainRole.Rifler, PlayerSecondaryRole.Support) };
        for (var n = 0; n < players.Count; n++)
        {
            var (player, (main, second)) = (players[n], roles[n % roles.Length]);
            Give(player, main, second);
            var all = All;
            SetSkills(all, i => 8f + (i * 37 + n * 23) % 101 / 10f, player);
            if (n == 3) continue; // No plan at all.
            foreach (var role in Training.Roles)
            {
                if (DataStaffs.GetMyStaffByRole(role) is not { } trainer) continue;
                var plan = Of(role).Skip(n % 3).Take(n == 1 && role == StaffRole.Coach ? 2 : Training.PlanSize).ToList();
                if (n == 2 && role == StaffRole.Coach) player.Attributes.SetValue(plan[0], 20f, false, false);
                Training.SetPlan(player, trainer, plan);
            }
        }
        if (players.Count > 4) players[4].PhysicalStatus.SetStatus(PhysicalStatusType.Injured, PhysicalStatusChangeReason.Injury, 12);
        DataStaffs.GetMyStaffByRole(StaffRole.Physiotherapist)?.PhysicalStatus.SetStatus(PhysicalStatusType.Vacation, PhysicalStatusChangeReason.VacationStart, 7);
        GameParts.Refresh();
    }

    // The tests

    private static IEnumerable<Wait> ComesAndGoes()
    {
        foreach (var wait in OpenPage()) yield return wait;
        Check(!GamePartsTests.IsSeen(Window._rowsParent), "the game's own page still shows");
        foreach (var name in new[] { "Players", "Maps", "Overview" })
            foreach (var wait in Tab(name)) yield return wait;

        Set(Mod, Option, false);
        yield return Wait.Pause(0.3f);
        Gone("with the option off");
        foreach (var wait in Again()) yield return wait;
        Gone("after opening it with the option off");
        Set(Mod, Option, true);
        yield return Wait.Until(() => Page != null, "Quality's page with the option on again", 5f);

        try
        {
            GlobalValues.IsTutorial = true;
            GameParts.Refresh();
            yield return Wait.Pause(0.3f);
            Gone("in the tutorial");
        }
        finally
        {
            GlobalValues.IsTutorial = false;
            GameParts.Refresh();
        }
        GamePages.Open("home");

        static void Gone(string when) => Check(Page == null && GamePartsTests.IsSeen(Window._rowsParent), $"the game's own page isn't there {when}");

        static IEnumerable<Wait> Again()
        {
            GamePages.Open("home");
            yield return PageReady("home", 0.5f);
            GamePages.Open("training");
            yield return PageReady("training", 0.5f);
            yield return Wait.Pause(0.3f);
        }
    }

    private static IEnumerable<Wait> AskedFor()
    {
        foreach (var wait in OpenPage()) yield return wait;
        Window.ClickMapTraining();
        yield return Wait.Pause(0.3f);
        Check(Parts("Training Maps").Length == 1, "the game asked for its maps, and the tab Maps isn't open");
        Window.ClickPsychologist();
        yield return Wait.Pause(0.3f);
        Check(Parts("Training Players").Length == 1, "the game asked for a trainer, and the tab Players isn't open");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Ticks()
    {
        var (first, second) = Prepare();
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in PlayersTab(second)) yield return wait;
        var skills = Of(StaffRole.Coach).Take(Training.PlanSize + 1).ToList();
        foreach (var skill in skills.Take(Training.PlanSize))
            foreach (var wait in Tick(Part($"Skill {skill}"))) yield return wait;
        SameSkills(skills.Take(Training.PlanSize), Improved(All, second)[0], "skills that went up after three ticks");

        foreach (var wait in Tick(Part($"Skill {skills[^1]}"))) yield return wait;
        Check(!Part($"Skill {skills[^1]}").GetComponentInChildren<Toggle>().isOn, "the box of a fourth skill stays ticked");
        SameSkills(skills.Take(Training.PlanSize), Improved(All, second)[0], "skills that went up after a fourth tick");

        // A click on the row is the same as one on its box.
        Part($"Skill {skills[0]}").GetComponent<Button>().onClick.Invoke();
        yield return Wait.Pause(0.2f);
        SameSkills(skills.Skip(1).Take(Training.PlanSize - 1), Improved(All, second)[0], "skills that went up after one was unticked");
        Same(0, Improved(All, first)[0].Count, "skills of another player that went up");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Applies()
    {
        var (first, second) = Prepare();
        foreach (var wait in OpenPage()) yield return wait;
        int Plans() => DataTrainings.Trainings.Snapshot().Count(t => t.Attributes.Count > 0);
        var rows = Parts("TrainingAdvice").Length;
        Check(rows > 1, "there is nothing to recommend, although nobody has a plan");
        foreach (var wait in ChooseFirst()) yield return wait;
        foreach (var wait in Press(Part("Apply Cyan"))) yield return wait;
        Same(1, Plans(), "plans after one APPLY");
        foreach (var wait in Press(Part("Undo"))) yield return wait;
        Same(0, Plans(), "plans after UNDO");

        foreach (var wait in Press(Part("ApplyAll"))) yield return wait;
        foreach (var trained in Improved(All, first, second)) Same(Training.PlanSize * Training.Roles.Count, trained.Count, "skills that went up after APPLY ALL");
        Check(Parts("Apply Cyan").Length == 0 && Parts("ApplyAll").Length == 0, "there is still something to apply after APPLY ALL");
        foreach (var wait in Press(Part("Undo"))) yield return wait;
        Check(Improved(All, first, second).All(s => s.Count == 0), "someone still trains after UNDO of APPLY ALL");
        Check(Parts("Undo").Length == 0, "UNDO is still there after it was used");

        // The other APPLY, beside the player's skills.
        foreach (var wait in PlayersTab(second)) yield return wait;
        foreach (var wait in Press(Part("Apply", Part("TrainingPlan")))) yield return wait;
        Same(Training.PlanSize, Improved(All, second)[0].Count, "skills that went up after APPLY beside the player");
        GamePages.Open("home");
    }

    private static int PlanCount => DataTrainings.Trainings.Snapshot().Count(t => t.Attributes.Count > 0);

    /// <summary>The second click lands on whatever is under the mouse by then: the next row, or UNDO in the place of APPLY ALL.</summary>
    private static IEnumerable<Wait> DoubleClicks()
    {
        var (first, second) = Prepare();
        AllOff();
        foreach (var wait in OpenPage()) yield return wait;
        var rows = Rows().Count;
        Check(rows > 2, "there are too few recommendations for this test");
        foreach (var wait in ChooseFirst()) yield return wait;
        foreach (var wait in Twice("Apply Cyan", "Apply Cyan")) yield return wait;
        Same(1, PlanCount, "plans after a double click on APPLY");
        rows = Rows().Count;
        foreach (var wait in Twice("Cross", "Cross")) yield return wait;
        Same(rows - 1, Rows().Count, "recommendations after a double click on a cross");

        foreach (var wait in Twice("ApplyAll", "Undo")) yield return wait;
        Check(PlanCount > 1, "a double click on APPLY ALL took it back at once");

        // A box that ignores the second click must not look unticked either.
        foreach (var each in new[] { 0, 1 })
        {
            var box = Part("Auto Coach", Part("TrainingAuto")).GetComponentInChildren<Toggle>();
            box.isOn = !box.isOn;
            yield return Wait.Pause(each == 0 ? Quickly : Calm);
        }
        Check(Part("Auto Coach", Part("TrainingAuto")).GetComponentInChildren<Toggle>().isOn, "the box of the coach isn't ticked after a double click");
        DataTrainings.Trainings.Clear();
        RunAuto();
        Same(Training.PlanSize, Improved(Of(StaffRole.Coach), first)[0].Count, "technical skills that went up after a double click on the box of the coach");

        AllOff();
        DataTrainings.Trainings.Clear();
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in PlayersTab(second)) yield return wait;
        foreach (var wait in Twice("Apply", "Apply", "TrainingPlan")) yield return wait;
        Same(1, PlanCount, "plans after a double click on APPLY beside the player");
        GamePages.Open("home");

        static IEnumerable<Wait> Twice(string one, string other, string? inside = null)
        {
            Part(one, Inside()).GetComponentInChildren<Button>().onClick.Invoke();
            yield return Wait.Pause(Quickly);
            // The page may be drawn again just now, and then its buttons are gone for a frame.
            yield return Wait.Until(() => Parts(other, Inside()).Length > 0, $"{other} after the first click", 1f);
            Part(other, Inside()).GetComponentInChildren<Button>().onClick.Invoke();
            yield return Wait.Pause(Calm);

            Transform? Inside() => inside == null ? null : Parts(inside).FirstOrDefault();
        }
    }

    private static IEnumerable<Wait> NothingToUndo()
    {
        Prepare();
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in ChooseFirst()) yield return wait;
        foreach (var wait in Press(Part("Apply Cyan"))) yield return wait;
        Same(1, Parts("Undo").Length, "UNDO after APPLY");
        var plan = DataTrainings.Trainings.Snapshot().Single(t => t.Attributes.Count > 0);
        var trainer = Training.Roles.Select(r => DataStaffs.GetMyStaffByRole(r)).First(t => t.Id == plan.StaffId);
        var player = GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().First(p => p.Id == plan.PlayerId);
        Training.SetPlan(player, trainer, Training.PlanFor(player, trainer).Take(1).ToList()); // By hand.
        foreach (var wait in OpenPage()) yield return wait;
        Same(0, Parts("Undo").Length, "UNDO after the only applied plan was changed by hand");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Looks()
    {
        var (first, _) = Prepare();
        var skill = Of(StaffRole.Coach)[0];
        Training.SetPlan(first, DataStaffs.GetMyStaffByRole(StaffRole.Coach), new[] { skill });
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var map in MapPractice.All)
        {
            var tile = Part($"MapTile {map}");
            var name = Part("MapName", tile);
            Same($"{map}".ToUpperInvariant(), TextOf(name), "the name on the picture");
            var color = name.GetComponent<TMP_Text>().color;
            Same(!MapPractice.IsInPool(map), color.r > color.g + 0.2f, $"whether the name of {map} is red");
            Same(MapPractice.IsInPool(map) ? 1 : 0, Parts("MapWings", tile).Length, $"wings below the name of {map}");
            var shade = Around(Part("Shade", tile), name);
            Check(shade.yMin <= name.rect.center.y && shade.yMax >= name.rect.center.y && Part("Shade", tile).GetSiblingIndex() < name.GetSiblingIndex(), $"nothing dark is behind the name of {map}");
        }

        foreach (var wait in PlayersTab(first)) yield return wait;
        var row = Part($"Skill {skill}");
        var mark = Part("SkillMark", row);
        Same(1, row.GetComponentsInChildren<Toggle>().Length, "tick boxes in a ticked row");
        var area = Around(row, row);
        var face = Around(Part("Face", mark), row);
        Check(face.xMin < area.xMin + 2f && face.width >= 200f && face.height >= area.height - 3f, $"the mark is at {face}, and doesn't fill its row {area}");
        foreach (var image in mark.GetComponentsInChildren<Image>())
        {
            var box = Around(image.rectTransform, row);
            Check(box.xMin >= area.xMin - 1f && box.yMin >= area.yMin - 1f && box.yMax <= area.yMax + 1f, $"{image.name} of the mark is at {box}, outside its row {area}");
            Check(box.width > box.height * 2f || box.width * 3f < box.height, $"{image.name} of the mark looks like a tick, {box}");
        }
        Same(0, Parts("Edge", Part("Tick", row)).Length, "edges around a ticked box");
        var empty = Part($"Skill {Of(StaffRole.Coach)[1]}");
        Same(0, Parts("SkillMark", empty).Length, "marks behind a skill that isn't trained");
        Same(1, Parts("Edge", Part("Tick", empty)).Length, "edges around an empty box");
        GamePages.Open("home");

        static Rect Around(RectTransform part, RectTransform inside)
        {
            Vector2 low = inside.InverseTransformPoint(part.TransformPoint(part.rect.min)), high = inside.InverseTransformPoint(part.TransformPoint(part.rect.max));
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }
    }

    private static IEnumerable<Wait> LockAndGoal()
    {
        var (first, second) = Prepare();
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in PlayersTab(first)) yield return wait;
        foreach (var wait in Tick(Part("Lock player"))) yield return wait;
        foreach (var wait in Tab("Overview")) yield return wait;
        foreach (var wait in Press(Part("ApplyAll"))) yield return wait;
        var trained = Improved(All, first, second);
        Same(0, trained[0].Count, "skills of the locked player that went up after APPLY ALL");
        Check(trained[1].Count > 0, "APPLY ALL did nothing for the other player");

        // The skill that counts most has no room left. Only Hold keeps it.
        DataTrainings.Trainings.Clear();
        foreach (var player in new[] { first, second }) player.Attributes.SetValue(AttributeType.Rifle, 19.9f, false, false);
        foreach (var wait in PlayersTab(first)) yield return wait;
        foreach (var wait in Tick(Part("Lock player"))) yield return wait;
        foreach (var wait in Press(Part("Goal Hold"))) yield return wait;
        Auto("BestForRole");
        RunAuto();
        trained = Improved(All, first, second);
        Check(trained[0].Contains(AttributeType.Rifle), "the goal Hold doesn't keep a rifler's rifle, or the player is still locked");
        Check(!trained[1].Contains(AttributeType.Rifle), "a rifler with the usual goal trains a rifle that is nearly full");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Forecasts()
    {
        var (first, _) = Prepare();
        foreach (var style in new[] { "Words", "Numbers", "Words" })
        {
            Set(Mod, "Training:Forecast", style);
            foreach (var wait in OpenPage()) yield return wait;
            foreach (var wait in Tab("Overview")) yield return wait;
            Look(Part("TrainingList"), style);
            foreach (var wait in PlayersTab(first)) yield return wait;
            Look(Part("TrainingSkills"), style);
            Same(style == "Numbers", Regex.IsMatch(TextOf(Part("TrainingWho")), "Fully grown|room to grow"), $"whether the page tells how much {first.Nick} can still grow, with {style}");
        }
        GamePages.Open("home");

        static void Look(Component part, string style)
        {
            var text = TextOf(part);
            Same(style == "Numbers", Regex.IsMatch(text, @"[+-]\d[.,]\d\d"), $"whether there are numbers in {part.name} with {style}");
            Same(style == "Words", Regex.IsMatch(text, @"\| (fast|steady|slow|declines)\b"), $"whether there are words in {part.name} with {style}");
        }
    }

    private static IEnumerable<Wait> Autos()
    {
        var (first, _) = Prepare();
        AllOff();
        foreach (var wait in OpenPage()) yield return wait;
        foreach (var wait in Tick(Part("Auto Coach", Part("TrainingAuto")))) yield return wait;
        RunAuto();
        var trained = Improved(All, first)[0];
        Same(Training.PlanSize, trained.Count, "skills that went up with the coach ticked on Overview");
        Check(!trained.Except(Of(StaffRole.Coach)).Any(), "another trainer sets plans with only the coach ticked");

        foreach (var wait in Tab("Players")) yield return wait;
        var small = Part("TrainingAutoSmall");
        Check(Part("Auto Coach", small).GetComponentInChildren<Toggle>().isOn, "the coach isn't ticked on Players");
        foreach (var wait in Tick(Part("Auto Coach", small))) yield return wait;
        foreach (var wait in Tick(Part("Auto Psychologist", Part("TrainingAutoSmall")))) yield return wait;
        DataTrainings.Trainings.Clear();
        RunAuto();
        trained = Improved(All, first)[0];
        Same(Training.PlanSize, trained.Count, "skills that went up with the psychologist ticked on Players");
        Check(!trained.Except(Of(StaffRole.Psychologist)).Any(), "a trainer who was unticked still sets plans");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Quick()
    {
        const int players = 20, most = 250;
        Example();
        var team = GlobalValues.DataTeam;
        int Count() => team.GetAllPlayersAndAcademy().Count;
        foreach (var free in FreeAgents().Take(Math.Max(0, players - Count())).ToList()) team.GetAcademyTeam().AddUser(free);
        var squad = Count();

        foreach (var wait in OpenPage()) yield return wait;
        var times = new List<string>();
        foreach (var name in new[] { "Overview", "Players" })
        {
            foreach (var wait in Tab(name)) yield return wait;
            GameParts.Refresh(GamePart.Training);
            var watch = Stopwatch.StartNew();
            GameParts.Tick(); // Draws the open page at once.
            times.Add($"{name} {watch.ElapsedMilliseconds} ms");
            Check(watch.ElapsedMilliseconds < most, $"with {squad} players, {name} takes {watch.ElapsedMilliseconds} ms to draw");
            yield return Wait.Pause(0.2f);
        }

        var before = Things();
        for (var i = 0; i < 20; i++)
        {
            GamePages.Open("home");
            yield return PageReady("home", 0.3f);
            GameParts.Refresh(GamePart.Training);
            GamePages.Open("training");
            yield return PageReady("training", 0.3f);
        }
        yield return Wait.Pause(0.3f);
        Same(before, Things(), "parts on the page after opening it 20 times");
        TestCommands.Print(string.Join(", ", times));
        GamePages.Open("home");
        SkipIf(squad < players, $"the game only took {squad} players, so 20 weren't timed. Everything else passed");

        static (int Parts, int Bodies) Things() => (Page!.GetComponentsInChildren<RectTransform>(true).Length, Resources.FindObjectsOfTypeAll<RectTransform>().Count(r => r.name == "Training Players"));
    }
}
