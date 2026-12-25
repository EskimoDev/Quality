using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using BepInEx.Unity.IL2CPP;

namespace QualityLib.TestTools;

/// <summary>Prints what the library expects of the main five's training and of the maps, to check numbers seen on a page, and how long the daily run takes. It leaves everything as it was.</summary>
internal static class TrainingFacts
{
    private const string Signed = "+0.000;-0.000;0.000";

    internal static void Register() =>
        TestCommands.Register("trainingfacts", "trainingfacts [plans [days]]: skills, weights and forecasts of your main five, the maps, and how long the automatic training takes before a day with everything on. plans measures what different plans bring some players over that many days, normally 180. It puts everything back.", Run);

    private static IEnumerable<Wait> Run(string[] words)
    {
        if (GlobalValues.DataTeam == null) TestCommands.Fail("no career is open");
        if (words.Length == 0)
        {
            foreach (var player in GlobalValues.DataTeam!.GetMainSquadThenBench().Snapshot().Where(p => p?.Attributes != null).Take(5)) Print(player);
            Maps();
            DailyRun();
            yield break;
        }
        var days = 180;
        if (!words[0].Equals("plans", StringComparison.OrdinalIgnoreCase) || words.Length > 1 && !int.TryParse(words[1], out days) || days is < 1 or > 1000)
            TestCommands.Fail("use trainingfacts, or trainingfacts plans with 1 to 1000 days");
        foreach (var wait in TrainingPlanFacts.Run(days)) yield return wait;
    }

    private static string F(double value, string format = "0.000") => value.ToString(format, CultureInfo.InvariantCulture);

    private static string Away(DataUser person) => Training.AbsenceOf(person) is { } absence ? $", away: {absence.Reason} until {(absence.Until is { } day ? $"{day:yyyy-MM-dd}" : "unknown")}" : "";

    private static void Print(DataPlayer player)
    {
        TestCommands.Print($"{player.Nick}, {player.Age}, {RatingEngine.ResolveRole(player)}{(Training.IsFullyGrown(player) ? ", fully grown" : "")}{Away(player)}");
        foreach (var role in Training.Roles)
        {
            var trainer = DataStaffs.GetMyStaffByRole(role);
            var plan = trainer == null ? Array.Empty<AttributeType>() : Training.PlanFor(player, trainer);
            TestCommands.Print($"  {role}{(trainer == null ? ", nobody employed" : Away(trainer))}; value, weight, a month now{(trainer == null ? "" : ", a month in a plan")}; * is in the plan");
            var skills = Training.SkillsFor(role);
            foreach (var skill in skills)
            {
                var now = Training.Forecast(player, skill);
                // A full plan with this skill: the present one, with the last skill making room if needed.
                var others = plan.Concat(skills).Where(s => s != skill).Distinct().Take(Training.PlanSize - 1);
                var planned = trainer == null ? "" : $", {F(Training.Forecast(player, skill, others.Append(skill).ToList()).PerMonth, Signed)}";
                TestCommands.Print($"    {skill}{(plan.Contains(skill) ? "*" : "")} {F(now.Value, "0.00")}, {F(Training.WeightFor(player, skill))}, {F(now.PerMonth, Signed)} (gain {F(now.Gain * 30)}, decay {F(now.Loss * 30)}){planned}");
            }
        }
    }

    /// <summary>
    /// How long Quality's run before a day takes with all of it on: first for a club without any plan, and then again with nothing left to
    /// change, as on most days of a skip. Settings, notes, plans and maps are put back.
    /// </summary>
    private static void DailyRun()
    {
        const string mod = "eskimodev.quality", section = "Training";
        if (!IL2CPPChainloader.Instance.Plugins.ContainsKey(mod)) return;
        var config = Tests.ConfigOf(mod);
        var settings = config.Keys.Where(k => k.Section == section).Select(k => (Entry: config[k], Value: config[k].BoxedValue)).ToList();
        var trainings = DataTrainings.Trainings.Snapshot();
        var maps = MapPractice.IsAuto ? new List<MapType>() : MapPractice.Practised.ToList(); // Without any the game chooses.
        var putNotesBack = TrainingPageTests.SwapNotes(copy: true);
        try
        {
            var working = Training.Roles.Count(r => DataStaffs.GetMyStaffByRole(r) is { } trainer && Training.AbsenceOf(trainer) == null);
            foreach (var role in Training.Roles)
            {
                config[section, $"{role}Auto"].SetSerializedValue("true");
                config[section, $"{role}Rule"].SetSerializedValue("BestForRole");
            }
            TrainingPageTests.Ask("TrainingAuto", "SetMapsRule", TrainingPageTests.Choice("MapRule", "MyPicks"));
            TrainingPageTests.Ask("TrainingAuto", "SetMapsAuto", true);
            DataTrainings.Trainings.Clear();
            var (first, again) = (Time(), Time());
            TestCommands.Print($"the run before a day with everything on: {F(first, "0.0")} ms without any plan, {F(again, "0.0")} ms with nothing to change; {GlobalValues.DataTeam.GetAllPlayersAndAcademy().Count} players, {working} of {Training.Roles.Count} trainers at work");
        }
        finally
        {
            putNotesBack();
            foreach (var (entry, value) in settings) entry.BoxedValue = value;
            DataTrainings.Trainings.Clear();
            foreach (var training in trainings) DataTrainings.Trainings.Add(training);
            if (MapPractice.CanChange) MapPractice.Choose(maps);
        }

        static double Time()
        {
            var watch = Stopwatch.StartNew();
            TrainingPageTests.RunAuto();
            return watch.Elapsed.TotalMilliseconds;
        }
    }

    private static void Maps()
    {
        var gain = MapPractice.Gain;
        TestCommands.Print($"maps: a day of practice adds {F(gain.Total)} (team {F(gain.Team)}, coach {F(gain.Coach)}, analyst {F(gain.Analyst)}), average {F(MapPractice.Average)}, {(MapPractice.IsAuto ? "the game chooses" : "chosen")}");
        var practised = MapPractice.Practised;
        foreach (var map in MapPractice.All)
        {
            var marks = new List<string>();
            if (!MapPractice.IsInPool(map)) marks.Add("not in the pool");
            if (MapPractice.IsPick(map)) marks.Add("pick");
            if (MapPractice.IsBan(map)) marks.Add("ban");
            if (practised.Contains(map)) marks.Add("practised");
            TestCommands.Print($"  {map} {F(MapPractice.LevelOf(map))}, in 30 days {F(MapPractice.LevelAfter(map, 30, true))} with practice and {F(MapPractice.LevelAfter(map, 30, false))} without, worth {F(MapPractice.WorthInMatch(map), Signed)} points in a match{(marks.Count > 0 ? $"; {string.Join(", ", marks)}" : "")}");
        }
    }
}
