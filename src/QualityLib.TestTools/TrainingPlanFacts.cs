using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace QualityLib.TestTools;

/// <summary>
/// Measures what different plans do to a player over some months, with the game's own training and decay. The game draws the skills for decay
/// from the player and the week, so every plan meets the same draws. Skills, plans, date and health are put back after each player.
/// </summary>
internal static class TrainingPlanFacts
{
    private const string Signed = "+0.000;-0.000;0.000";
    private const int Step = 10; // Days between two looks at the forecast while searching for the best plan.
    private static readonly string[] Named = { "zyvox", "mezix", "arxen" };
    private const string AtCeiling = "mezix";

    private static readonly List<AttributeType> Skills = new();

    internal static IEnumerable<Wait> Run(int days)
    {
        ListSkills();
        var players = GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Where(p => p?.Attributes != null).ToList();
        TestCommands.Print($"change after {days} days: rating in the role (what the averages expect), rating without role");
        TestCommands.Print("A our best plan, starting from none; B the best for the role by the expected change; C the skills that count least for the role; D no plan");
        foreach (var name in Named)
        {
            if (players.Find(p => string.Equals(p.Nick, name, StringComparison.OrdinalIgnoreCase)) is not { } player) { TestCommands.Print($"{name}: not in your teams"); continue; }
            Measure(player, days, false);
            yield return Wait.Pause(0f);
            if (name != AtCeiling) continue;
            Measure(player, days, true);
            yield return Wait.Pause(0f);
        }
        var others = players.Where(p => !Named.Contains(p.Nick, StringComparer.OrdinalIgnoreCase)).ToList();
        var young = others.Where(p => p.Age <= 21).OrderByDescending(p => Room(p)).FirstOrDefault() ?? others.OrderBy(p => p.Age).FirstOrDefault();
        if (young == null) TestCommands.Print("nobody young to measure");
        else Measure(young, days, false);
    }

    private static void ListSkills()
    {
        Skills.Clear();
        Skills.AddRange(Training.Roles.SelectMany(r => Training.SkillsFor(r)));
    }

    /// <summary>
    /// What the game makes of a player's rating in the role over some days: with our best plans, with the skills that count most for the role,
    /// and without a plan. Everyone has to be available. Skills, plans and date are put back.
    /// </summary>
    internal static (double Best, double Top, double None) Compare(DataPlayer player, int days)
    {
        ListSkills();
        var trainers = Training.Roles.Select(r => DataStaffs.GetMyStaffByRole(r)).Where(t => t != null).ToList();
        var start = Values(player);
        var trainings = DataTrainings.Trainings.Snapshot();
        try
        {
            DataTrainings.Trainings.Clear();
            var ours = trainers.ToDictionary(t => t.Role, t => (List<AttributeType>)TrainingPageTests.Ask("TrainingAdvice", "BestPlan", player, t.Role, Array.Empty<AttributeType>())!);
            var top = trainers.ToDictionary(t => t.Role, t => Training.SkillsFor(t.Role).OrderByDescending(s => Training.WeightFor(player, s)).ThenBy(s => (int)s).Take(Training.PlanSize).ToList());
            return (Play(player, start, trainers, ours, days).Role, Play(player, start, trainers, top, days).Role, Play(player, start, trainers, new(), days).Role);
        }
        finally
        {
            Put(player, start);
            DataTrainings.Trainings.Clear();
            foreach (var training in trainings) DataTrainings.Trainings.Add(training);
        }
    }

    /// <summary>How far the rating without a role is below the ceiling. The game works a ceiling out once, when it is first read, and keeps it.</summary>
    private static double Room(DataPlayer player) => player.GrowthCeiling * (double)Attributes.MaxValue - RatingEngine.GetRoleFreeRating(player);

    private static void Measure(DataPlayer player, int days, bool atCeiling)
    {
        Room(player); // Before any skill changes, or the game could keep a ceiling that belongs to the changed skills.
        var original = Values(player);
        var trainings = DataTrainings.Trainings.Snapshot();
        var date = GlobalValues.CurrentDate;
        var putBack = new List<Action>();
        try
        {
            var trainers = Training.Roles.Select(r => DataStaffs.GetMyStaffByRole(r)).Where(t => t != null).ToList();
            var away = new List<string>();
            foreach (var person in trainers.Select(t => (DataUser)t).Append(player))
                if (Training.AbsenceOf(person) is { } absence)
                {
                    away.Add($"{person.Nick} ({absence.Reason})");
                    MakeAvailable(person, putBack);
                }
            DataTrainings.Trainings.Clear();
            if (atCeiling) LiftToCeiling(player);
            var start = Values(player);

            TestCommands.Print($"{player.Nick}{(atCeiling ? ", lifted to the ceiling" : "")}, {player.Age}, {RatingEngine.ResolveRole(player)}: role {F(RatingEngine.GetRoleRating(player))}, without {F(RatingEngine.GetRoleFreeRating(player))}, room to the ceiling {F(Room(player), "0.0000")}, headroom {F(TrainingEventEngine.GetCeilingHeadroom(player), "0.0000")}{(away.Count > 0 ? $"; counted as available: {string.Join(", ", away)}" : "")}");

            var ours = trainers.ToDictionary(t => t.Role, t => (List<AttributeType>)TrainingPageTests.Ask("TrainingAdvice", "BestPlan", player, t.Role, Array.Empty<AttributeType>())!);
            var least = trainers.ToDictionary(t => t.Role, t => Training.SkillsFor(t.Role).OrderBy(s => Training.WeightFor(player, s)).ThenBy(s => Training.WeightWithoutRole(s)).ThenBy(s => (int)s).Take(Training.PlanSize).ToList());
            // One trainer after another can end in a plan that is only better than its neighbours, so search from both ends.
            var best = new[] { Search(player, start, ours, days), Search(player, start, least, days) }.MaxBy(b => b.Expected).Plans;

            Show("A", ours, true);
            Show("B", best, true);
            Show("C", least, false);
            Show("D", new(), false);

            void Show(string name, Dictionary<StaffRole, List<AttributeType>> plans, bool list)
            {
                var expected = Expected(player, start, plans, days);
                var (role, without) = Play(player, start, trainers, plans, days);
                TestCommands.Print($"  {name}: role {F(role, Signed)} ({F(expected, Signed)}), without {F(without, Signed)}{(list ? $"; {string.Join("; ", plans.Select(p => string.Join("+", p.Value)))}" : "")}");
            }
        }
        finally
        {
            GlobalValues.CurrentDate = date;
            Put(player, original);
            DataTrainings.Trainings.Clear();
            foreach (var training in trainings) DataTrainings.Trainings.Add(training);
            foreach (var action in putBack) action();
        }
    }

    /// <summary>Only the state is changed, not its history, so that nothing is left of it afterwards.</summary>
    private static void MakeAvailable(DataUser person, List<Action> putBack)
    {
        if (person.PhysicalStatus is { } health && health.CurrentStatus != PhysicalStatusType.Active)
        {
            var before = health.CurrentStatus;
            putBack.Add(() => health.CurrentStatus = before);
            health.CurrentStatus = PhysicalStatusType.Active;
        }
        if (person.MentalStatus is { } mood && mood.CurrentStatus <= MentalStatusType.Burnout)
        {
            var before = mood._currentStatus;
            putBack.Add(() => mood._currentStatus = before);
            mood._currentStatus = MentalStatusType.Irritated;
        }
    }

    /// <summary>Raises every skill by the same amount until nothing is left to grow. Skills at 20 stay there, so it takes a few rounds.</summary>
    internal static void LiftToCeiling(DataPlayer player)
    {
        ListSkills();
        for (var i = 0; i < 50 && Room(player) is var room && room > 0.00001; i++)
            Put(player, Values(player).ToDictionary(v => v.Key, v => (float)Math.Min(v.Value + room, Attributes.MaxValue)));
    }

    // Plans

    private static (Dictionary<StaffRole, List<AttributeType>> Plans, double Expected) Search(DataPlayer player, Dictionary<AttributeType, float> start, Dictionary<StaffRole, List<AttributeType>> first, int days)
    {
        var plans = new Dictionary<StaffRole, List<AttributeType>>(first);
        var best = Expected(player, start, plans, days);
        for (var (round, changed) = (0, true); changed && round < 5; round++)
        {
            changed = false;
            foreach (var role in first.Keys)
                foreach (var plan in Combinations(Training.SkillsFor(role)))
                {
                    var other = new Dictionary<StaffRole, List<AttributeType>>(plans) { [role] = plan };
                    var expected = Expected(player, start, other, days);
                    if (expected <= best + 0.00001) continue;
                    (plans, best, changed) = (other, expected, true);
                }
        }
        return (plans, best);
    }

    private static IEnumerable<List<AttributeType>> Combinations(IReadOnlyList<AttributeType> skills)
    {
        for (var a = 0; a < skills.Count; a++)
            for (var b = a + 1; b < skills.Count; b++)
                for (var c = b + 1; c < skills.Count; c++) yield return new() { skills[a], skills[b], skills[c] };
    }

    /// <summary>The change of the rating in the role with average decay instead of drawn decay. The gain is worked out again every few days.</summary>
    private static double Expected(DataPlayer player, Dictionary<AttributeType, float> start, Dictionary<StaffRole, List<AttributeType>> plans, int days)
    {
        Put(player, start);
        var before = RatingEngine.GetRoleRating(player);
        for (var left = days; left > 0; left -= Step)
        {
            var next = new Dictionary<AttributeType, float>();
            foreach (var role in Training.Roles)
            {
                IReadOnlyCollection<AttributeType> plan = plans.TryGetValue(role, out var chosen) ? chosen : Array.Empty<AttributeType>();
                foreach (var skill in Training.SkillsFor(role))
                {
                    var forecast = Training.Forecast(player, skill, plan);
                    next[skill] = (float)(forecast.Value + forecast.Over(Math.Min(left, Step)));
                }
            }
            Put(player, next);
        }
        return RatingEngine.GetRoleRating(player) - before;
    }

    /// <summary>Lets the game train and decay this one player, as it does when days pass.</summary>
    private static (double Role, double Without) Play(DataPlayer player, Dictionary<AttributeType, float> start, List<DataStaff> trainers, Dictionary<StaffRole, List<AttributeType>> plans, int days)
    {
        Put(player, start);
        var (role, without) = (RatingEngine.GetRoleRating(player), RatingEngine.GetRoleFreeRating(player));
        DataTrainings.Trainings.Clear();
        foreach (var trainer in trainers)
            if (plans.TryGetValue(trainer.Role, out var plan)) Training.SetPlan(player, trainer, plan);
        var date = GlobalValues.CurrentDate;
        try
        {
            for (var day = 0; day < days; day++)
            {
                TrainingEventEngine.Instance.BeforeNextDay(); // Nobody else has a plan now.
                GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
                AttributeEngine.Instance.ApplyDailyDecay(player, AttributeEngine.WeekIndexOf(GlobalValues.CurrentDate));
            }
            return (RatingEngine.GetRoleRating(player) - role, RatingEngine.GetRoleFreeRating(player) - without);
        }
        finally
        {
            GlobalValues.CurrentDate = date;
            DataTrainings.Trainings.Clear();
        }
    }

    private static Dictionary<AttributeType, float> Values(DataPlayer player) => Skills.ToDictionary(s => s, s => player.Attributes.GetValue(s));

    private static void Put(DataPlayer player, Dictionary<AttributeType, float> values)
    {
        foreach (var (skill, value) in values) player.Attributes.SetValue(skill, value, false, false);
    }

    private static string F(double value, string format = "0.000") => value.ToString(format, CultureInfo.InvariantCulture);
}
