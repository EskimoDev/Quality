using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Situation;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Who trains what with each training choice. Read from the skills that go up when the game trains the players, not from the plans.</summary>
internal static class TrainingRoleTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Test("training for the role", ForRole);
        Test("the older training choices ignore the role", OlderChoices);

        static void Test(string name, Action run) =>
            Tests.BuiltIn($"skip day: {name}", Mod, () => { run(); return Enumerable.Empty<Wait>(); }, fresh: true);
    }

    private static (DataStaff Coach, DataPlayer First, DataPlayer Second, List<AttributeType> Skills) Prepare()
    {
        var team = GlobalValues.DataTeam;
        var coach = DataStaffs.GetMyStaffByRole(StaffRole.Coach);
        Check(coach != null, "no coach");
        Career.MakeAvailable(team);
        Career.MaxMorale(team);
        var players = team.GetAllPlayers().Snapshot();
        DataTrainings.Trainings.Clear();
        var skills = Training.SkillsFor(StaffRole.Coach).ToList();
        foreach (var skill in skills) coach!.Attributes.SetValue(skill, 15, false, false); // A coach who is much better at one skill would tip the choice.
        return (coach!, players[0], players[1], skills);
    }

    internal static void Give(DataPlayer player, PlayerMainRole main, PlayerSecondaryRole second = PlayerSecondaryRole.None)
    {
        player.IsIGL = false;
        player.MainRole = main;
        player.SecondaryRole = second;
    }

    internal static void SetSkills(List<AttributeType> skills, Func<int, float> value, params DataPlayer[] players)
    {
        foreach (var player in players)
            for (var i = 0; i < skills.Count; i++) player.Attributes.SetValue(skills[i], value(i), false, false);
    }

    /// <summary>Lets the game train everyone for a day, and returns which of these skills went up.</summary>
    internal static List<List<AttributeType>> Improved(List<AttributeType> skills, params DataPlayer[] players)
    {
        var before = players.Select(p => skills.Select(s => p.Attributes.GetValue(s)).ToList()).ToList();
        TrainingEventEngine.Instance.BeforeNextDay();
        return players.Select((p, n) => skills.Where((s, i) => p.Attributes.GetValue(s) > before[n][i]).ToList()).ToList();
    }

    internal static void SameSkills(IEnumerable<AttributeType> expected, IEnumerable<AttributeType> actual, string what) =>
        Same(string.Join(", ", expected.OrderBy(s => (int)s)), string.Join(", ", actual.OrderBy(s => (int)s)), what);

    /// <summary>With every skill equal, no skill left out may add more to the game's rating for the role than one that is trained.</summary>
    private static void AreTheBest(DataPlayer player, List<AttributeType> skills, List<AttributeType> trained)
    {
        float Gain(AttributeType skill)
        {
            var (value, rating) = (player.Attributes.GetValue(skill), RatingEngine.GetRoleRating(player));
            player.Attributes.SetValue(skill, value + 1, false, false);
            var gain = RatingEngine.GetRoleRating(player) - rating;
            player.Attributes.SetValue(skill, value, false, false);
            return gain;
        }
        var worst = trained.Min(s => Gain(s));
        var missed = skills.Where(s => s != AttributeType.Awp && !trained.Contains(s) && Gain(s) > worst + 0.001f).ToList();
        Check(missed.Count == 0, $"{string.Join(", ", missed)} would add more for the role than {string.Join(", ", trained)}");
    }

    private static void ForRole()
    {
        var (coach, first, second, skills) = Prepare();
        Give(first, PlayerMainRole.Rifler);
        Give(second, PlayerMainRole.Rifler, PlayerSecondaryRole.Support);
        SetSkills(skills, _ => 10, first, second);
        DayIsHeld();
        Check(Improved(skills, first, second).All(s => s.Count == 0), "someone trained with the choice on Leave to me");

        // Replaces a plan that is already there, like Train weakest skills.
        Training.SetPlan(first, coach, skills.Take(1));
        TrainingPageTests.Auto("BestForRole");
        Check(!DayIsHeld(), "something else held the day up");
        Check(GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().All(p => Training.PlanFor(p, coach).Count == Training.PlanSize), "someone in the two teams has no full plan");
        var trained = Improved(skills, first, second);
        foreach (var plan in trained) Same(Training.PlanSize, plan.Count, "skills that went up");
        Check(trained[0].Except(trained[1]).Any(), $"a rifler and a support player with the same skills both trained {string.Join(", ", trained[0])}");
        SetSkills(skills, _ => 10, first, second);
        AreTheBest(first, skills, trained[0]);
        AreTheBest(second, skills, trained[1]);
        Check(!trained.Any(s => s.Contains(AttributeType.Awp)), "someone who doesn't use the AWP trains it");

        // Both kinds of AWP player.
        Give(first, PlayerMainRole.AWPer);
        Give(second, PlayerMainRole.Rifler, PlayerSecondaryRole.Sniper);
        DayIsHeld();
        Check(Improved(skills, first, second).All(s => s.Contains(AttributeType.Awp)), "an AWP player doesn't train the AWP");

        // Hardly any room left in the skill that counts most.
        Give(first, PlayerMainRole.Rifler);
        SetSkills(skills, i => skills[i] == AttributeType.Rifle ? 19.5f : 10, first);
        DayIsHeld();
        trained = Improved(skills, first);
        Same(Training.PlanSize, trained[0].Count, "skills that went up with one near its limit");
        Check(!trained[0].Contains(AttributeType.Rifle), "a rifler near the limit still trains the rifle");

        // No role: what counts most for the game's rating without one.
        Give(first, PlayerMainRole.None);
        SetSkills(skills, _ => 10, first);
        DataTrainings.Trainings.Clear();
        DayIsHeld();
        trained = Improved(skills, first);
        Same(Training.PlanSize, trained[0].Count, "skills that went up without a role");
        SetSkills(skills, _ => 10, first);
        AreTheBest(first, skills, trained[0]);
    }

    // Each skill in the list is a point lower than the one before.
    private static IEnumerable<AttributeType> WeakestOf(List<AttributeType> skills) => skills.Where(s => s != AttributeType.Awp).TakeLast(Training.PlanSize);

    private static void OlderChoices()
    {
        var (_, first, second, skills) = Prepare();
        Give(first, PlayerMainRole.Rifler);
        Give(second, PlayerMainRole.Rifler, PlayerSecondaryRole.Support);
        foreach (var choice in new[] { "FillEmpty", "Weakest" })
        {
            TrainingPageTests.AllOff();
            DataTrainings.Trainings.Clear();
            SetSkills(skills, i => 15 - i, first, second);
            DayIsHeld();
            Check(Improved(skills, first, second).All(s => s.Count == 0), "someone trained with the choice on Leave to me");
            TrainingPageTests.Auto(choice);
            DayIsHeld();
            foreach (var trained in Improved(skills, first, second)) SameSkills(WeakestOf(skills), trained, $"skills trained on {choice}");
        }
    }
}
