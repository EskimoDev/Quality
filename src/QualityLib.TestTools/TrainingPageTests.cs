using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using BepInEx.Unity.IL2CPP;
using static QualityLib.TestTools.Situation;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingRoleTests;

namespace QualityLib.TestTools;

/// <summary>
/// The automatic training, the recommendations and the maps. They look at the skills and levels that go up when the game trains, not at the plans.
/// What the page's buttons call is called by name here. <see cref="TrainingTabsTests"/> clicks on the page itself.
/// </summary>
internal static class TrainingPageTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Test("nothing happens with everything off", NothingWhenOff);
        Test("each rule and trainer alone", RulesAlone);
        Test("a locked player is left alone", Locked);
        Test("open places in a plan are filled", OpenPlaces);
        Test("plans wait while the trainer is away", TrainerAway);
        Test("the old choice is taken over once", CarriedOver);
        Test("plans don't go back and forth", NoFlipFlop);
        Test("goals", Goals);
        Tests.BuiltIn("training page: the best plan over 180 days", Mod, BestPlanOverTime, fresh: true);
        Test("a plan that harms a skill", Protects);
        Test("the word for a loss", PaceWords);
        Test("sentences with one, two and three skills", Sentences);
        Test("recommendations, apply and undo", Recommendations);
        Test("a recommendation that was waved away", WavedAway);
        Test("undo leaves newer plans alone", UndoKeepsNewer);
        Test("low morale that was waved away", WavedMorale);
        Test("maps of another career", OtherCareer);
        Test("selected maps outside the pool", OutsideThePool);
        Test("maps take turns", MapTurns);
        Test("map rules", MapRules);
        Test("ticking maps", MapTicks);
        Test("weekly record", Record);
        Test("forecast against the real change", ForecastIsRight);
        Test("decay and training alone, against the game's draw", ChancesAreRight);

        static void Test(string name, Action run) =>
            Tests.BuiltIn($"training page: {name}", Mod, () => { run(); return Enumerable.Empty<Wait>(); }, fresh: true);
    }

    // Settings, also for the older tests

    internal static void AllOff()
    {
        foreach (var role in Training.Roles) Set(Mod, $"Training:{role}Auto", false);
    }

    /// <summary>Switches this rule on for these trainers, or for all of them, and off for the others.</summary>
    internal static void Auto(string rule, params StaffRole[] roles)
    {
        foreach (var role in Training.Roles)
        {
            Set(Mod, $"Training:{role}Rule", rule);
            Set(Mod, $"Training:{role}Auto", roles.Length == 0 || roles.Contains(role));
        }
    }

    // Quality's own functions, which the page will use

    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static Type? QualityType(string name) =>
        ((BasePlugin)IL2CPPChainloader.Instance.Plugins[Mod].Instance).GetType().Assembly.GetType($"Quality.{name}");

    internal static object? Ask(string type, string method, params object?[] values)
    {
        var found = QualityType(type)?.GetMethods(Any)
            .Where(m => m.Name == method && m.GetParameters() is var wanted && wanted.Length == values.Length && wanted.Zip(values).All(p => p.Second == null || p.First.ParameterType.IsInstanceOfType(p.Second))).ToList();
        if (found is not { Count: 1 }) throw new TestFailed($"Quality.{type}.{method} is gone, or there are several");
        try { return found[0].Invoke(null, values); }
        catch (TargetInvocationException e) when (e.InnerException != null) { throw new TestFailed($"{type}.{method} failed: {e.InnerException}"); }
    }

    internal static T Read<T>(object from, string property) => (T)(from.GetType().GetProperty(property, Any) ?? throw new TestFailed($"{from.GetType().Name}.{property} is gone")).GetValue(from)!;

    /// <summary>
    /// Gives the Training page the notes of a career in which nobody has touched it, or a copy of the present ones. Run what this returns to put
    /// the present ones back, which nothing has changed in the meantime.
    /// </summary>
    internal static Action SwapNotes(bool copy)
    {
        var notes = ((BasePlugin)IL2CPPChainloader.Instance.Plugins[Mod].Instance).GetType().Assembly.GetType("Quality.Notes") ?? throw new TestFailed("Quality.Notes is gone");
        var kept = notes.GetField("Kept", Any)?.GetValue(null) ?? throw new TestFailed("Quality.Notes.Kept is gone");
        var career = Read<object>(kept, "Value");
        var training = notes.GetProperty("Training", Any) ?? throw new TestFailed("Quality.Notes.Training is gone");
        var present = training.GetValue(career)!;
        var type = training.PropertyType;
        training.SetValue(career, copy ? JsonSerializer.Deserialize(JsonSerializer.Serialize(present, type), type) : Activator.CreateInstance(type, true));
        return () => training.SetValue(career, present);
    }

    internal static object Choice(string type, string value) => Enum.Parse(((BasePlugin)IL2CPPChainloader.Instance.Plugins[Mod].Instance).GetType().Assembly.GetType($"Quality.{type}")!, value);

    /// <summary>The run before a day, without the prompts that could hold a real day up.</summary>
    internal static void RunAuto() => Ask("TrainingAuto", "Run");

    private static List<object> AllRows() => ((IEnumerable)Ask("TrainingAdvice", "All")!).Cast<object>().ToList();

    internal static List<object> Rows() => AllRows().Where(r => Read<bool>(r, "CanApply")).ToList();

    private static object? RowOf(DataPlayer player, StaffRole role) => Rows().FirstOrDefault(r => Read<DataPlayer>(r, "Player").Id == player.Id && Read<StaffRole?>(r, "Trainer") == role);

    // The career

    internal static List<AttributeType> All => Training.Roles.SelectMany(r => Training.SkillsFor(r)).ToList();

    internal static List<AttributeType> Of(StaffRole role) => Training.SkillsFor(role).ToList();

    private static DataStaff TrainerOf(StaffRole role) => DataStaffs.GetMyStaffByRole(role);

    /// <summary>Everyone can train, nobody has a plan, and the first two players are riflers with the same skills.</summary>
    internal static (DataPlayer First, DataPlayer Second) Prepare(Func<int, float>? value = null)
    {
        var team = GlobalValues.DataTeam;
        foreach (var role in Training.Roles) SkipIf(TrainerOf(role) == null, $"the club has no {role}");
        Career.MakeAvailable(team);
        Career.MaxMorale(team);
        DataTrainings.Trainings.Clear();
        var players = team.GetAllPlayers().Snapshot();
        foreach (var player in players.Take(2))
        {
            Give(player, PlayerMainRole.Rifler);
            foreach (var role in Training.Roles) SetSkills(Of(role), value ?? (_ => 10), player);
        }
        return (players[0], players[1]);
    }

    /// <summary>Lets the game train and decay our two teams for some days, as it does when days pass. The date is put back at the end.</summary>
    private static void PassDays(int days, Action<int>? before = null)
    {
        var now = GlobalValues.CurrentDate;
        try
        {
            for (var day = 0; day < days; day++)
            {
                before?.Invoke(day);
                TrainingEventEngine.Instance.BeforeNextDay();
                GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
                var week = AttributeEngine.WeekIndexOf(GlobalValues.CurrentDate);
                foreach (var player in GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot()) AttributeEngine.Instance.ApplyDailyDecay(player, week);
            }
        }
        finally { GlobalValues.CurrentDate = now; }
    }

    // The three lowest when each skill in the list is a bit lower than the one before.
    private static IEnumerable<AttributeType> Weakest(StaffRole role) => Of(role).Where(s => s != AttributeType.Awp).TakeLast(Training.PlanSize);

    // Automatic plans

    private static void NothingWhenOff()
    {
        var (first, second) = Prepare();
        var own = MapPractice.Pool.Where(m => !MapPractice.IsBan(m)).Take(2).ToList();
        MapPractice.Choose(own);
        Check(!DayIsHeld(), "something else held the day up");
        Check(Improved(All, first, second).All(s => s.Count == 0), "someone got a plan");
        Same(Names(own), Names(MapPractice.Practised), "the maps you chose");
        Same(0, Ask("TrainingAdvice", "Undo"), "plans to bring back");
    }

    private static void RulesAlone()
    {
        foreach (var on in Training.Roles)
            foreach (var rule in new[] { "FillEmpty", "Weakest", "BestForRole" })
            {
                var (first, _) = Prepare(i => 14 - i * 0.5f);
                Auto(rule, on);
                Check(!DayIsHeld(), "something else held the day up");
                var trained = Improved(All, first)[0];
                var wrong = trained.Except(Of(on)).ToList();
                Check(wrong.Count == 0, $"with only the {on} on, {string.Join(", ", wrong)} went up too");
                if (rule != "BestForRole") SameSkills(Weakest(on), trained, $"skills trained with {rule} for the {on}");
                else Same(Training.PlanSize, trained.Count, $"skills that went up with {rule} for the {on}");

                // A plan made by hand: only the first rule keeps it.
                var own = Of(on).Where(s => s != AttributeType.Awp).OrderBy(s => Training.WeightFor(first, s)).ThenByDescending(s => first.Attributes.GetValue(s)).Take(Training.PlanSize).ToList();
                Training.SetPlan(first, TrainerOf(on), own);
                DayIsHeld();
                trained = Improved(All, first)[0];
                if (rule == "FillEmpty") SameSkills(own, trained, "skills of a full plan made by hand");
                else if (rule == "Weakest") SameSkills(Weakest(on), trained, "skills after Weakest replaced a plan made by hand");
                else if (on == StaffRole.Coach) Check(trained.Contains(AttributeType.Rifle), "a rifler with a bad plan still doesn't train the rifle");
            }
    }

    private static void Locked()
    {
        var (first, second) = Prepare();
        Ask("TrainingAdvice", "SetLocked", first, true);
        foreach (var rule in new[] { "FillEmpty", "Weakest", "BestForRole" })
        {
            DataTrainings.Trainings.Clear();
            Auto(rule);
            DayIsHeld();
            var trained = Improved(All, first, second);
            Same(0, trained[0].Count, $"skills of the locked player that went up with {rule}");
            Same(Training.PlanSize * Training.Roles.Count, trained[1].Count, $"skills of the other player that went up with {rule}");
        }
        AllOff();
        DataTrainings.Trainings.Clear();
        Ask("TrainingAdvice", "ApplyAll");
        var applied = Improved(All, first, second);
        Same(0, applied[0].Count, "skills of the locked player that went up after APPLY ALL");
        Check(applied[1].Count > 0, "APPLY ALL did nothing for the other player");
        Ask("TrainingAdvice", "SetLocked", first, false);
        Ask("TrainingAdvice", "ApplyAll");
        Check(Improved(All, first)[0].Count > 0, "the player is still left out after unlocking");
    }

    private static void OpenPlaces()
    {
        var (first, second) = Prepare(i => 14 - i * 0.5f);
        foreach (var role in Training.Roles)
        {
            Training.SetPlan(first, TrainerOf(role), Of(role).Take(1));
            Training.SetPlan(second, TrainerOf(role), Of(role).Where(s => s != AttributeType.Awp).Take(2));
        }
        Auto("FillEmpty");
        DayIsHeld();
        var trained = Improved(All, first, second);
        foreach (var role in Training.Roles)
        {
            SameSkills(Of(role).Take(1).Concat(Weakest(role).TakeLast(2)), trained[0].Intersect(Of(role)), $"skills after two open places with the {role}");
            SameSkills(Of(role).Where(s => s != AttributeType.Awp).Take(2).Concat(Weakest(role).TakeLast(1)), trained[1].Intersect(Of(role)), $"skills after one open place with the {role}");
        }
    }

    private static void TrainerAway()
    {
        foreach (var rule in new[] { "FillEmpty", "Weakest", "BestForRole" })
        {
            var (first, _) = Prepare();
            var coach = TrainerOf(StaffRole.Coach);
            coach.PhysicalStatus.SetStatus(PhysicalStatusType.Vacation, PhysicalStatusChangeReason.VacationStart, 7);
            Auto(rule);
            RunAuto();
            Check(!Rows().Any(r => Read<StaffRole?>(r, "Trainer") == StaffRole.Coach), "there is a recommendation for the plans of a coach who is away");
            coach.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.VacationEnd, 0);
            // Without a new run, so this shows what was filled while the coach was away.
            var trained = Improved(All, first)[0];
            Same(0, trained.Intersect(Of(StaffRole.Coach)).Count(), $"technical skills planned with {rule} while the coach was away");
            Same(Training.PlanSize * 2, trained.Count, $"skills planned with {rule} for the other two trainers");
            RunAuto();
            Same(Training.PlanSize, Improved(Of(StaffRole.Coach), first)[0].Count, $"technical skills with {rule} once the coach is back");
        }

        // The day someone is back has to be the first one on which the game lets them train.
        var player = GlobalValues.DataTeam.GetAllPlayers()[0];
        player.PhysicalStatus.SetStatus(PhysicalStatusType.Sick, PhysicalStatusChangeReason.Illness, 3);
        var until = Training.AbsenceOf(player)?.Until;
        Check(until != null, "it isn't known when an ill player is back");
        var now = GlobalValues.CurrentDate;
        try
        {
            GlobalValues.CurrentDate = new(until!.Value.AddDays(-1).Ticks);
            Check(!player.PhysicalStatus.CheckChangeStatus(), "the player is well a day earlier than we say");
            GlobalValues.CurrentDate = new(until.Value.Ticks);
            Check(player.PhysicalStatus.CheckChangeStatus(), "the player isn't well on the day we say");
        }
        finally { GlobalValues.CurrentDate = now; }
    }

    private static void CarriedOver()
    {
        foreach (var (old, expected) in new[] { ("FillEmpty", true), ("WeakestSkills", true), ("RoleSkills", true), ("Off", false) })
        {
            var (first, _) = Prepare(i => 14 - i * 0.5f);
            AllOff();
            Set(Mod, "PlansCarriedOver", false);
            Set(Mod, "TrainingPlans", old);
            var maps = string.Join(", ", MapPractice.Practised);
            RunAuto();
            var trained = Improved(All, first)[0];
            Same(expected ? Training.PlanSize * Training.Roles.Count : 0, trained.Count, $"skills that went up with the old choice on {old}");
            if (old is "FillEmpty" or "WeakestSkills") SameSkills(Training.Roles.SelectMany(r => Weakest(r)), trained, $"skills trained with the old choice on {old}");
            if (old == "RoleSkills") Check(trained.Contains(AttributeType.Rifle), "a rifler doesn't train the rifle with the old choice on RoleSkills");
            Same(maps, string.Join(", ", MapPractice.Practised), "the maps, which the old choice was never about");
            if (!expected) continue;

            // Once only: whoever switches the trainers off afterwards must not get the old choice back.
            AllOff();
            DataTrainings.Trainings.Clear();
            RunAuto();
            Same(0, Improved(All, first)[0].Count, $"skills that went up after switching all trainers off, with the old choice still on {old}");
        }
    }

    private static void NoFlipFlop()
    {
        var (first, second) = Prepare(i => 13 + i % 3 * 0.02f); // Skills that are nearly the same are the ones that would take turns.
        foreach (var role in Training.Roles) SetSkills(Of(role), i => 19.4f + i * 0.08f, second);
        Auto("BestForRole");
        var plans = new Dictionary<string, List<string>>();
        PassDays(28, _ =>
        {
            RunAuto();
            foreach (var player in GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot())
                foreach (var role in Training.Roles)
                {
                    var key = $"{player.Nick}, {role}";
                    var plan = string.Join("+", Training.PlanFor(player, TrainerOf(role)).OrderBy(s => (int)s));
                    if (!plans.TryGetValue(key, out var seen)) plans[key] = seen = new();
                    if (seen.Count == 0 || seen[^1] != plan) seen.Add(plan);
                }
        });
        Check(plans.Count > 0 && plans.All(p => p.Value[0] != ""), "someone has no plan, so this proves nothing");
        var back = plans.Where(p => p.Value.Distinct().Count() < p.Value.Count).Select(p => $"{p.Key}: {string.Join(" > ", p.Value)}").ToList();
        Check(back.Count == 0, "plans went back to what they were: " + string.Join("; ", back));
        var restless = plans.Where(p => p.Value.Count > 2).Select(p => $"{p.Key}: {string.Join(" > ", p.Value)}").ToList();
        Check(restless.Count == 0, "plans changed more than once in four weeks: " + string.Join("; ", restless));
    }

    private static void Goals()
    {
        var (first, second) = Prepare();
        void Goal(string goal) => Ask("TrainingAdvice", "SetGoal", first, Choice("TrainingGoal", goal));
        Auto("BestForRole");

        // The skill that counts most has no room left. Only Hold keeps it.
        foreach (var player in new[] { first, second }) player.Attributes.SetValue(AttributeType.Rifle, 19.9f, false, false);
        Goal("Hold");
        RunAuto();
        var trained = Improved(All, first, second);
        Check(trained[0].Contains(AttributeType.Rifle), "Hold doesn't keep a rifler's rifle");
        Check(!trained[1].Contains(AttributeType.Rifle), "a rifler with the usual goal trains a rifle that is nearly full");

        DataTrainings.Trainings.Clear();
        Goal("LongCareer");
        RunAuto();
        trained = Improved(All, first, second);
        Check(trained[0].Contains(AttributeType.Endurance) && trained[0].Contains(AttributeType.Productivity), "a long career doesn't start with Endurance and Productivity");

        // Without a role Tactic counts more than Pistol, and for a rifler it is the other way round.
        Prepare();
        foreach (var skill in new[] { AttributeType.Skill, AttributeType.Rifle })
            foreach (var player in new[] { first, second }) player.Attributes.SetValue(skill, 20, false, false);
        foreach (var skill in Of(StaffRole.Coach)) TrainerOf(StaffRole.Coach).Attributes.SetValue(skill, 15, false, false);
        Goal("AllRound");
        RunAuto();
        trained = Improved(Of(StaffRole.Coach), first, second);
        Check(trained[0].Contains(AttributeType.Tactic), "an all-round rifler doesn't train Tactic");
        Check(trained[1].Contains(AttributeType.Pistol), "a rifler with the usual goal doesn't train Pistol");
    }

    // Recommendations

    private static IEnumerable<Wait> BestPlanOverTime()
    {
        // A young player gains more than decay takes, also at the ceiling. There the skills that count most are as good as any plan, so ours only
        // must not be worse. At 35 decay takes more than training brings, and then they are clearly the wrong ones.
        const double luck = 0.01; // Two plans meet the same draws, but not with the same skills.
        foreach (var (name, age, atCeiling, isClear) in new[] { ("at the ceiling", 25, true, false), ("at 35 and at the ceiling", 35, true, true), ("still growing", 20, false, true) })
        {
            var (first, _) = Prepare();
            BornBefore(first, age);
            if (atCeiling) TrainingPlanFacts.LiftToCeiling(first);
            else
            {
                // The game keeps the ceiling it has worked out once, so the skills have to be far enough below it.
                first.SetAuthoredPotentialForCurrentAge(0.9f);
                SetSkills(All, _ => Math.Clamp(first.GrowthCeiling * Attributes.MaxValue - 4f, 4f, 14f), first);
                // One of the skills that count most has no room, or those could be the best plan as well.
                first.Attributes.SetValue(AttributeType.Rifle, 19.9f, false, false);
            }
            var (best, top, none) = TrainingPlanFacts.Compare(first, 180);
            var numbers = $"{best:+0.000;-0.000} with the best plan, {top:+0.000;-0.000} with the skills that count most, {none:+0.000;-0.000} without a plan";
            Check(best > none, $"{name}, no plan is better: {numbers}");
            Check(best > top - (isClear ? 0 : luck), $"{name}, the skills that count most are better: {numbers}");
            if (!atCeiling) Check(best > 0, $"{name}, the rating doesn't grow, so this proves nothing: {numbers}");
            yield return Wait.Pause(0f);
        }
    }

    /// <summary>Makes a player this old, without a birthday in the next months.</summary>
    private static void BornBefore(DataPlayer player, int age) => player.BirthDate = GlobalValues.CurrentDate.AddYears(-age).AddDays(-30);

    /// <summary>An older player loses a skill nobody trains fast, and a younger one doesn't.</summary>
    private static void PaceWords()
    {
        var (first, _) = Prepare();
        var plan = Of(StaffRole.Coach).Take(Training.PlanSize).ToList();
        foreach (var (age, expected) in new[] { (35, "FallsFast"), (25, "Falls") })
        {
            BornBefore(first, age);
            foreach (var skill in Of(StaffRole.Coach).Except(plan))
            {
                var month = Training.Forecast(first, skill, plan).PerMonth;
                Same(expected, $"{Ask("TrainingAdvice", "PaceOf", month)}", $"the word for {skill}, untrained at {age}, with {month:0.0000} a month");
            }
        }
    }

    /// <summary>The verb has to fit the skills it is about, whether one, two or three of them are full.</summary>
    private static void Sentences()
    {
        var (first, _) = Prepare();
        // Someone who learns fast, so that all three are worth replacing. None of them counts for a rating.
        BornBefore(first, 20);
        first.SetAuthoredPotentialForCurrentAge(0.9f);
        var plan = new[] { AttributeType.Morale, AttributeType.Conflict, AttributeType.Loyalty };
        Training.SetPlan(first, TrainerOf(StaffRole.Psychologist), plan);
        for (var full = 1; full <= plan.Length; full++)
        {
            first.Attributes.SetValue(plan[full - 1], 20, false, false);
            var row = RowOf(first, StaffRole.Psychologist) ?? throw new TestFailed($"no recommendation with {full} full skills");
            Same("SkillIsFull", $"{Read<object>(row, "Kind")}", $"the reason with {full} full skills");
            foreach (var isOpen in new[] { false, true })
            {
                var sentence = (string)Ask("TrainingPage", "Sentence", row, isOpen)!;
                Check(sentence.EndsWith(full == 1 ? " is full at 20." : " are full at 20."), $"with {full} full skills it says: {sentence}");
            }
        }
        DataTrainings.Trainings.Clear();
        var none = RowOf(first, StaffRole.Coach) ?? throw new TestFailed("no recommendation without a plan");
        Check(((string)Ask("TrainingPage", "Sentence", none, false)!).EndsWith(" fit best."), "three skills \"fits best\"");
    }

    private static void Protects()
    {
        var (first, _) = Prepare(_ => 18);
        BornBefore(first, 35); // A young player at the ceiling still gains more than decay takes, so there is nothing to protect.
        TrainingPlanFacts.LiftToCeiling(first);
        foreach (var each in Training.Roles) Training.SetPlan(first, TrainerOf(each), Of(each).Where(s => s != AttributeType.Awp).OrderByDescending(s => Training.WeightFor(first, s)).Take(Training.PlanSize));
        var row = Rows().FirstOrDefault(r => Read<DataPlayer>(r, "Player").Id == first.Id && $"{Read<object>(r, "Kind")}" == "Protect") ?? throw new TestFailed("nothing protects the skills of a player at the ceiling");
        var about = Read<IReadOnlyList<AttributeType>>(row, "About");
        Check(about.Count > 0 && about.All(s => Read<IReadOnlyList<AttributeType>>(row, "Out").Contains(s)), "the row is about a skill that stays in the plan");
        Check(Read<double>(row, "After") > Read<double>(row, "Now"), "the protected skill does worse than before");
        var plan = Read<IReadOnlyList<AttributeType>>(row, "Plan");
        var role = Read<StaffRole?>(row, "Trainer")!.Value;
        Ask("TrainingAdvice", "Apply", row);
        SetSkills(All, _ => 10, first); // With room to grow again, so that it shows what is trained.
        SameSkills(plan, Improved(Of(role), first)[0], "skills that are trained after it");
        Check(!plan.Intersect(about).Any(), "a protected skill is still trained");
    }

    private static void Recommendations()
    {
        var (first, second) = Prepare();
        foreach (var each in Training.Roles) Training.SetPlan(second, TrainerOf(each), Of(each).OrderBy(s => Training.WeightFor(second, s)).Take(Training.PlanSize));
        var before = Improved(All, first, second);
        Same(0, before[0].Count, "skills the first player trains before");

        var rows = Rows();
        Check(rows.GroupBy(r => (Read<DataPlayer>(r, "Player").Id, Read<StaffRole?>(r, "Trainer"))).All(g => g.Count() == 1), "a player has two recommendations for one trainer");
        var squad = GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Select(p => p.Id).ToList();
        foreach (var kind in rows.GroupBy(r => $"{Read<object>(r, "Kind")}"))
        {
            var places = kind.Select(r => squad.IndexOf(Read<DataPlayer>(r, "Player").Id)).ToList();
            Check(places.SequenceEqual(places.OrderBy(p => p)), $"in words, the rows of {kind.Key} aren't in the squad's own order");
        }

        // One alone.
        var one = RowOf(first, StaffRole.Coach) ?? throw new TestFailed("there is no recommendation for a player without a plan");
        Same("NoPlan", $"{Read<object>(one, "Kind")}", "the reason for a player without a plan");
        var wanted = Read<IReadOnlyList<AttributeType>>(one, "Plan");
        Check(Read<double>(one, "After") > Read<double>(one, "Now"), "the plan brings less than none");
        Ask("TrainingAdvice", "Apply", one);
        SameSkills(wanted, Improved(All, first)[0], "skills that went up after APPLY");
        Same(1, Ask("TrainingAdvice", "Undo"), "plans brought back");
        Same(0, Improved(All, first)[0].Count, "skills that went up after UNDO of a first plan");

        // All of them. Then nothing may be left, for the page or for the rule Best for the role.
        Check((int)Ask("TrainingAdvice", "ApplyAll")! == Rows().Count + rows.Count, "APPLY ALL left something out");
        var after = Improved(All, first, second);
        Same(Training.PlanSize * Training.Roles.Count, after[0].Count, "skills of the first player that went up after APPLY ALL");
        Check(after[1].Contains(AttributeType.Rifle), "a rifler doesn't train the rifle after APPLY ALL");
        Auto("BestForRole");
        RunAuto();
        AllOff();
        foreach (var (player, i) in new[] { first, second }.Select((p, i) => (p, i))) SameSkills(after[i], Improved(All, player)[0], "skills after Best for the role had its turn as well");

        Ask("TrainingAdvice", "Undo");
        var undone = Improved(All, first, second);
        for (var i = 0; i < 2; i++) SameSkills(before[i], undone[i], "skills that went up after UNDO of APPLY ALL");
        Same(0, Ask("TrainingAdvice", "Undo"), "plans brought back by a second UNDO");
    }

    private static void WavedAway()
    {
        var (first, _) = Prepare();
        Training.SetPlan(first, TrainerOf(StaffRole.Coach), new[] { AttributeType.Tactic, AttributeType.Creativity, AttributeType.Grenades });
        var row = RowOf(first, StaffRole.Coach) ?? throw new TestFailed("a rifler with a bad plan has no recommendation");
        Ask("TrainingAdvice", "WaveAway", row);
        Check(RowOf(first, StaffRole.Coach) == null, "the recommendation is still there");
        Check(RowOf(first, StaffRole.Physiotherapist) != null, "the recommendation of another trainer is gone too");
        Training.SetPlan(first, TrainerOf(StaffRole.Coach), new[] { AttributeType.Tactic, AttributeType.Creativity, AttributeType.Pistol });
        Check(RowOf(first, StaffRole.Coach) != null, "it didn't come back with another plan");
    }

    private static void UndoKeepsNewer()
    {
        var (first, second) = Prepare();
        Ask("TrainingAdvice", "ApplyAll");
        Check(Improved(All, first, second).All(s => s.Count > 0), "APPLY ALL set no plans, so this proves nothing");
        var coach = TrainerOf(StaffRole.Coach);
        var own = Of(StaffRole.Coach).Except(Training.PlanFor(second, coach)).Take(Training.PlanSize).ToList();
        Training.SetPlan(second, coach, own);
        Ask("TrainingAdvice", "Undo");
        var trained = Improved(All, first, second);
        Same(0, trained[0].Count, "skills that went up after UNDO of plans nobody had changed");
        SameSkills(own, trained[1], "skills that went up after UNDO with a newer plan made by hand");
    }

    private static void WavedMorale()
    {
        var (first, _) = Prepare();
        var usual = first.MentalStatus._currentStatus;
        object? Row() => AllRows().FirstOrDefault(r => !Read<bool>(r, "CanApply") && Read<DataPlayer?>(r, "Player")?.Id == first.Id);

        first.MentalStatus._currentStatus = MentalStatusType.Burnout;
        Ask("TrainingAdvice", "WaveAway", Row() ?? throw new TestFailed("nothing says that the plans of a player in Burnout rest"));
        RunAuto();
        Check(Row() == null, "the row came back while the player's morale was still low");

        first.MentalStatus._currentStatus = usual;
        RunAuto();
        first.MentalStatus._currentStatus = MentalStatusType.Burnout;
        Check(Row() != null, "the next time the player's morale is low, nothing says so");
    }

    // Maps

    /// <summary>What is chosen in one career must not change the maps of another one, whose player chose them by hand.</summary>
    private static void OtherCareer()
    {
        var pool = PrepareMaps(i => 40 + i * 5);
        var own = pool.TakeLast(MapPractice.MostMaps).ToList(); // The highest, so that no rule picks them.
        foreach (var rule in new[] { "Lowest", "MyPicks" })
        {
            var putBack = SwapNotes(copy: false);
            try
            {
                // The first career: the game chooses, and the player only ticks a map and picks a rule.
                MapPractice.ChooseAuto();
                Ask("TrainingAuto", "ToggleMap", pool[^1]);
                Ask("TrainingAuto", "SetMapsRule", Choice("MapRule", rule));
                RunAuto();
                Check(Practise().Except(own).Any(), $"the rule {rule} does nothing in the first career, so this proves nothing");

                SwapNotes(copy: false); // The second one.
                MapPractice.Choose(own);
                RunAuto();
                Same(Names(own), Names(Practise()), $"maps chosen by hand, after {rule} in another career");
                Ask("TrainingAuto", "SetMapsAuto", true);
                RunAuto();
                Same(Names(own), Names(Practise()), $"maps chosen by hand with Auto on, after {rule} in another career");
            }
            finally { putBack(); }
        }
    }

    private static void OutsideThePool()
    {
        var pool = PrepareMaps(i => 50 + i);
        var outside = MapPractice.All.Where(m => !pool.Contains(m)).Cast<MapType?>().FirstOrDefault();
        SkipIf(outside == null, "every map is in the pool");
        GlobalValues.DataTeam.MapTraining[outside!.Value] = 10; // The lowest of all.

        // The game starts with its three lowest. One more of the pool and the one outside make five.
        foreach (var map in new[] { pool[3], outside.Value }) Same(true, Ask("TrainingAuto", "ToggleMap", map), $"whether {map} could be ticked");
        RunAuto();
        Same(Names(pool.Take(3)), Names(Practise()), "maps with four of the pool selected");

        foreach (var map in pool.Take(2)) Ask("TrainingAuto", "ToggleMap", map);
        RunAuto();
        Same(Names(new[] { pool[2], pool[3], outside.Value }), Names(Practise()), "maps with two of the pool selected");
    }

    /// <summary>A club with these levels, one after another through the pool, and without picks and bans.</summary>
    internal static List<MapType> PrepareMaps(Func<int, float> level)
    {
        SkipIf(!MapPractice.CanChange, "the club has fewer than five players");
        var team = GlobalValues.DataTeam;
        team.PermaPickMaps?.Clear(); // The game makes these lists with the first pick or ban.
        team.PermaBanMaps?.Clear();
        var pool = MapPractice.Pool.ToList();
        foreach (var map in MapPractice.All) team.MapTraining[map] = 50;
        for (var i = 0; i < pool.Count; i++) team.MapTraining[pool[i]] = level(i);
        MapPractice.ChooseAuto();
        return pool;
    }

    /// <summary>Lets the game practise for a day, and returns the maps that lost less than they do without practice.</summary>
    internal static List<MapType> Practise()
    {
        var expected = MapPractice.All.ToDictionary(m => m, m => (With: MapPractice.LevelAfter(m, 1, true), Without: MapPractice.LevelAfter(m, 1, false)));
        MapTrainingEngine.Instance.NextDay();
        var practised = new List<MapType>();
        foreach (var (map, level) in expected)
        {
            var now = MapPractice.LevelOf(map);
            if (Math.Abs(now - level.With) < 0.001) practised.Add(map);
            else Check(Math.Abs(now - level.Without) < 0.001, $"{map} is at {now:0.000} after a day, which is neither {level.With:0.000} nor {level.Without:0.000}");
        }
        return practised;
    }

    internal static string Names(IEnumerable<MapType> maps) => string.Join(", ", maps.OrderBy(m => (int)m));

    private static void MapTurns()
    {
        var pool = PrepareMaps(i => 50 + i * 0.3f); // Close together, so that every map has its turn soon.
        Set(Mod, "Training:MapsAuto", true);
        Set(Mod, "Training:MapsRule", "Lowest");
        // Five maps by hand, starting from the three the game ticks: the lowest.
        foreach (var map in pool.Skip(3).Take(2)) Same(true, Ask("TrainingAuto", "ToggleMap", map), $"whether {map} could be ticked");
        var chosen = pool.Take(5).ToList();
        var days = chosen.ToDictionary(m => m, _ => 0);
        for (var day = 0; day < 15; day++)
        {
            var lowest = chosen.OrderBy(m => MapPractice.LevelOf(m)).ThenBy(m => (int)m).Take(3).ToList();
            RunAuto();
            var practised = Practise();
            Same(Names(lowest), Names(practised), $"the maps practised on day {day + 1}");
            foreach (var map in practised) days[map]++;
        }
        Check(days.Values.All(d => d >= 5), $"some maps hardly had a turn: {string.Join(", ", days.Select(d => $"{d.Key} {d.Value}"))}");
        // The choice outlives another rule.
        Ask("TrainingAuto", "SetMapsRule", Choice("MapRule", "Lowest"));
        RunAuto();
        Ask("TrainingAuto", "SetMapsRule", Choice("MapRule", "Selected"));
        RunAuto();
        Same(0, Practise().Except(chosen).Count(), "maps outside the choice after another rule in between");
    }

    private static void MapRules()
    {
        var team = GlobalValues.DataTeam;
        var pool = PrepareMaps(i => 50 + i);
        Set(Mod, "Training:MapsAuto", true);
        Set(Mod, "Training:MapsRule", "MyPicks");
        var pick = pool[^1]; // The highest, so the game's own choice would leave it out.
        MapPractice.TogglePick(pick);
        MapPractice.ToggleBan(pool[0]);
        RunAuto();
        Same(Names(new[] { pick, pool[1], pool[2] }), Names(Practise()), "maps for the picks");

        foreach (var map in pool) team.MapTraining[map] = 50;
        team.MapTraining[pick] = 70;
        RunAuto();
        Check(!Practise().Contains(pick), "a pick far above the average is still practised");
        Same(true, Ask("TrainingAuto", "Rests", pick), "whether the pick rests");

        PrepareMaps(i => 60 - i);
        MapPractice.Choose(pool.Take(1));
        Set(Mod, "Training:MapsRule", "Lowest");
        RunAuto();
        Same(Names(pool.TakeLast(3)), Names(Practise()), "the lowest maps");

        // Off: what is chosen in the game stays.
        Set(Mod, "Training:MapsAuto", false);
        MapPractice.Choose(pool.Take(2));
        RunAuto();
        Same(Names(pool.Take(2)), Names(Practise()), "maps with the automatic off");
    }

    private static void MapTicks()
    {
        var pool = PrepareMaps(i => 50 + i);
        // Nobody has ever ticked a map, and our own setting is off: the game chooses, and the page has to say so.
        Same(true, Ask("TrainingAuto", "get_MapsAreAuto"), "whether the maps count as automatic while the game chooses");
        Same("Lowest", $"{Ask("TrainingAuto", "get_RuleForMaps")}", "the rule while the game chooses");
        RunAuto();
        Same(Names(pool.Take(3)), Names(Practise()), "the game's own choice");

        Ask("TrainingAuto", "SetMapsAuto", false);
        var kept = Names(MapPractice.Practised);
        foreach (var map in pool) GlobalValues.DataTeam.MapTraining[map] = MapPractice.Practised.Contains(map) ? 80 : 40;
        RunAuto();
        Same(kept, Names(Practise()), "maps after switching off, although others are lower now");

        // Without the automatic a fourth tick takes the place of the first, as in the game.
        var added = pool.First(m => !MapPractice.Practised.Contains(m));
        Ask("TrainingAuto", "ToggleMap", added);
        var practised = Practise();
        Same(3, practised.Count, "maps after a fourth tick");
        Check(practised.Contains(added), "the fourth tick doesn't count");

        MapPractice.ToggleBan(pool[^1]);
        Same(false, Ask("TrainingAuto", "ToggleMap", pool[^1]), "whether a banned map can be ticked");

        // Unticking everything hands the choice back to the game.
        Ask("TrainingAuto", "SetMapsAuto", true);
        Ask("TrainingAuto", "SetMapsRule", Choice("MapRule", "Selected"));
        foreach (var map in ((IEnumerable)Ask("TrainingAuto", "get_SelectedMaps")!).Cast<MapType>().ToList()) Ask("TrainingAuto", "ToggleMap", map);
        RunAuto();
        Check(MapPractice.IsAuto, "the game doesn't choose although no map is ticked");
        Same(3, Practise().Count, "maps the game practises then");
    }

    // The record and the forecast

    private static void Record()
    {
        var (first, second) = Prepare();
        int Count(DataPlayer player) => ((ICollection)Ask("TrainingRecord", "Of", player)!).Count;
        var now = GlobalValues.CurrentDate;
        try
        {
            Same(0, Count(first), "notes before the first day");
            for (var day = 0; day < 14; day++)
            {
                if (day == 7) first.Attributes.SetValue(AttributeType.Rifle, 12, false, false);
                RunAuto();
                GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
            }
            Same(2, Count(first), "notes after two weeks");
            var brought = (Dictionary<AttributeType, double>)Ask("TrainingRecord", "Brought", first, 2)!;
            Check(Math.Abs(brought[AttributeType.Rifle] - 2) < 0.01, $"the rifle went from 10 to 12, and the record says {brought[AttributeType.Rifle]:+0.00;-0.00;0.00}");
            Same(All.Count, brought.Count, "skills on record");

            for (var week = 0; week < 60; week++)
            {
                GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(7);
                RunAuto();
            }
            Same(53, Count(first), "notes after more than a year");

            Check(Count(second) > 0, "the second player has no record, so the next check proves nothing");
            GlobalValues.DataTeam.RemoveUser(second);
            RunAuto();
            Same(0, Count(second), "notes about a player who has left");
            Same(53, Count(first), "notes about the player who stayed");
        }
        finally { GlobalValues.CurrentDate = now; }
    }

    /// <summary>
    /// Which skills decay hits is drawn, but always three of each trainer's list. So the sum over a list has no luck in it, and has to agree.
    /// </summary>
    private static void ForecastIsRight()
    {
        const int days = 5;
        var (first, second) = Prepare(_ => 12);
        // The first player has two plans and trains the third list alone. The second has no plan at all.
        foreach (var role in Training.Roles.Take(2)) Training.SetPlan(first, TrainerOf(role), Of(role).Take(Training.PlanSize));
        var players = new[] { first, second };
        var expected = players.Select(p => Training.Roles.Select(r => Of(r).Sum(s => Training.Forecast(p, s).Over(days))).ToList()).ToList();
        PassDays(days);
        for (var i = 0; i < players.Length; i++)
            for (var n = 0; n < Training.Roles.Count; n++)
            {
                var real = Of(Training.Roles[n]).Sum(s => players[i].Attributes.GetValue(s) - 12.0);
                Check(Math.Abs(real - expected[i][n]) < 0.002, $"{Training.Roles[n]}, {(i == 0 && n < 2 ? "with a plan" : "alone")}: {real:+0.0000;-0.0000} in {days} days, and the forecast was {expected[i][n]:+0.0000;-0.0000}");
            }
        Check(expected[0][0] > expected[1][0], "a plan doesn't bring more than training alone, so this proves nothing");
    }

    private static void ChancesAreRight()
    {
        const int weeks = 600;
        var (first, second) = Prepare(_ => 12);
        var engine = AttributeEngine.Instance;
        var today = AttributeEngine.WeekIndexOf(GlobalValues.CurrentDate);
        for (var n = 0; n < Training.Roles.Count; n++)
        {
            var role = Training.Roles[n];
            var (pool, place) = (Of(role), AttributeEngine.TrainingRoles.ToList().IndexOf(role));
            var plan = pool.Take(Training.PlanSize).ToList();
            var (hits, drawn, hitsAlone) = (pool.ToDictionary(s => s, _ => 0), pool.ToDictionary(s => s, _ => 0), pool.ToDictionary(s => s, _ => 0));
            for (var week = today; week < today + weeks; week++)
            {
                foreach (var skill in engine.BuildKindDecaySet(first.Id, week, role, plan.ToArray(), pool.ToArray())) hits[skill]++;
                var alone = engine.GetWeeklySets(second.Id, week)[place].ToArray();
                foreach (var skill in alone) drawn[skill]++;
                foreach (var skill in engine.BuildKindDecaySet(second.Id, week, role, alone, pool.ToArray())) hitsAlone[skill]++;
            }
            // Every skill is at 12, so the parts of a list only differ by how often each skill has its turn.
            Compare(hits, s => Training.Forecast(first, s, plan).Loss, "decay with a plan");
            Compare(drawn, s => Training.Forecast(second, s, Array.Empty<AttributeType>()).Gain, "training alone");
            Compare(hitsAlone, s => Training.Forecast(second, s, Array.Empty<AttributeType>()).Loss, "decay when training alone");

            void Compare(Dictionary<AttributeType, int> counted, Func<AttributeType, double> forecast, string what)
            {
                var (total, sum) = ((double)counted.Values.Sum(), pool.Sum(forecast));
                Check(total > 0 && sum > 0, $"nothing to compare for {what}");
                foreach (var skill in pool)
                    Check(Math.Abs(counted[skill] / total - forecast(skill) / sum) < 0.03, $"{what}, {skill}: {counted[skill] / total:P1} of the {role}'s, and the forecast has {forecast(skill) / sum:P1}");
            }
        }
    }
}
