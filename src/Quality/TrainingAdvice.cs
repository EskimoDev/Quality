using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>Why a plan should change, or why it can't be used now. Protect: training a skill costs it more than it brings, so another one draws the decay.</summary>
internal enum AdviceKind { NoPlan, EmptySlot, NewRole, SkillIsFull, CountsMore, Protect, TrainerAway, PlayerAway }

/// <summary>What a month brings for one skill, in a word. The order is from best to worst.</summary>
internal enum Pace { Fast, Steady, Slow, Holds, Falls, FallsFast }

internal enum Trend { Growing, Holding, Falling }

/// <summary>One row of the recommendations.</summary>
/// <param name="Player">Null if it is about a trainer who is away.</param>
/// <param name="Trainer">Whose plan it is. Null if a player is away, because then every plan rests.</param>
/// <param name="In">The skills that come in, the most useful first. Out are those that leave.</param>
/// <param name="Plan">The whole plan after it. Empty if there is nothing to do.</param>
/// <param name="Now">The change in a month of the skills in <see cref="About"/>, as things are. For several skills it is their average.</param>
/// <param name="After">The same with the new plan.</param>
internal sealed record Advice(AdviceKind Kind, DataPlayer? Player, StaffRole? Trainer, IReadOnlyList<AttributeType> In, IReadOnlyList<AttributeType> Out,
    IReadOnlyList<AttributeType> Plan, double Now, double After, Absence? Absence)
{
    /// <summary>The skills it is good for: those that come in, or those it protects from decay.</summary>
    internal IReadOnlyList<AttributeType> About { get; init; } = In;

    /// <summary>Whether the skills that come in only draw the decay away from those in <see cref="About"/>.</summary>
    internal bool Protects { get; init; }

    /// <summary>Whether there is something to apply. The other rows are only information and don't count as recommendations.</summary>
    internal bool CanApply => Plan.Count > 0;
}

/// <summary>Which skills a plan should have. The recommendations and the rule "Best for the role" both ask <see cref="BestPlan"/>, so they can't disagree.</summary>
internal static class TrainingAdvice
{
    internal const double Full = 19.95; // Shown as 20.0.
    private const int NewRoleDays = 30;

    private static readonly IReadOnlyList<AttributeType> None = Array.Empty<AttributeType>();

    private static TrainingNotes Kept => Notes.Kept.Value.Training;

    private static IEnumerable<DataPlayer> Players => GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot().Where(p => p?.Attributes != null);

    // Locks and goals

    internal static bool IsLocked(DataPlayer player) => Kept.Locked.Contains(player.Id);

    /// <summary>Automatics and APPLY ALL leave a locked player alone.</summary>
    internal static void SetLocked(DataPlayer player, bool locked)
    {
        Kept.Locked.Remove(player.Id);
        if (locked) Kept.Locked.Add(player.Id);
    }

    internal static TrainingGoal GoalOf(DataPlayer player) => Kept.Goals.GetValueOrDefault(player.Id);

    /// <summary>Changes what is suggested and what "Best for the role" does from the next day on. The plan itself stays.</summary>
    internal static void SetGoal(DataPlayer player, TrainingGoal goal)
    {
        if (goal == TrainingGoal.BestForRole) Kept.Goals.Remove(player.Id);
        else Kept.Goals[player.Id] = goal;
    }

    /// <summary>
    /// The plan this trainer should have with a player: the one that changes the rating in the role most over half a year, see
    /// <see cref="TrainingOutlook"/>. It keeps what is there now unless something else is clearly better.
    /// </summary>
    internal static List<AttributeType> BestPlan(DataPlayer player, StaffRole role, IReadOnlyList<AttributeType> now) => new TrainingOutlook(player).PlanFor(role, now);

    // Recommendations

    /// <summary>
    /// Everything to recommend now, and who is away. Locked players are in it too, because APPLY on their own row still works. It works out
    /// every plan of both teams, so call it when the page is drawn and keep the answer.
    /// </summary>
    internal static List<Advice> All()
    {
        var found = new List<Advice>();
        if (GlobalValues.DataTeam == null) return found;
        var words = TrainingAuto.Forecast.Value == ForecastStyle.Words;
        var players = Players.ToList();
        var away = players.Select(p => (Player: p, Absence: Training.AbsenceOf(p))).Where(p => p.Absence != null).ToList();
        var gone = away.Select(p => p.Player.Id).ToHashSet();
        var information = away.Select(p => new Advice(AdviceKind.PlayerAway, p.Player, null, None, None, None, 0, 0, p.Absence)).ToList();
        foreach (var auto in TrainingAuto.Trainers)
            if (DataStaffs.GetMyStaffByRole(auto.Role) is { } trainer && Training.AbsenceOf(trainer) is { } absence)
                information.Add(new(AdviceKind.TrainerAway, null, auto.Role, None, None, None, 0, 0, absence));
        information.RemoveAll(a => Kept.Waved.GetValueOrDefault(AwayKey(a)) == AwaySituation(a));
        var trainers = Working().ToList();
        if (trainers.Count > 0) foreach (var player in players.Where(p => !gone.Contains(p.Id))) found.AddRange(Of(player, trainers));
        // In words, nothing about the order may give away the number. The sort is stable, so the squad's own order remains.
        var place = players.Select((p, i) => (p.Id, i)).GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First().i);
        found = (words ? found.OrderBy(a => a.Kind).ThenBy(a => place[a.Player!.Id]) : found.OrderByDescending(a => a.After - a.Now).ThenBy(a => place[a.Player!.Id])).ToList();
        return found.Concat(information).ToList();
    }

    /// <summary>The trainers whose plans there can be something to recommend for: employed, not away, and not on the automatic that would undo any other plan with the next day.</summary>
    internal static IEnumerable<(DataStaff Staff, StaffRole Role)> Working()
    {
        foreach (var auto in TrainingAuto.Trainers)
            if (DataStaffs.GetMyStaffByRole(auto.Role) is { } trainer && Training.AbsenceOf(trainer) == null && !(auto.On.Value && auto.Rule.Value == TrainerRule.Weakest))
                yield return (trainer, auto.Role);
    }

    /// <summary>What there is to recommend for one player now, at most one for each trainer. Empty while the player is away.</summary>
    internal static List<Advice> Of(DataPlayer player) => Training.AbsenceOf(player) != null ? new() : Of(player, Working().ToList());

    private static List<Advice> Of(DataPlayer player, IReadOnlyList<(DataStaff Staff, StaffRole Role)> trainers)
    {
        if (trainers.Count == 0) return new();
        var outlook = new TrainingOutlook(player);
        return trainers.Select(t => For(player, t.Staff, t.Role, outlook)).OfType<Advice>().ToList();
    }

    private static Advice? For(DataPlayer player, DataStaff trainer, StaffRole role, TrainingOutlook outlook)
    {
        var now = Training.PlanFor(player, trainer);
        var plan = outlook.PlanFor(role, now);
        var (come, leave) = (plan.Except(now).ToList(), now.Except(plan).ToList());
        if (come.Count == 0 || Kept.Waved.GetValueOrDefault(KeyOf(player, role)) == Situation(player, now, plan)) return null;
        double Before(AttributeType s) => Training.Forecast(player, s, now).PerMonth;
        double Then(AttributeType s) => Training.Forecast(player, s, plan).PerMonth;

        // What the change is good for: a skill that leaves because training harms it, or without one, a skill outside the plan that is spared.
        var spared = leave.Where(s => outlook.IsHarmed(s, role, plan) && Then(s) > Before(s)).ToList();
        var protects = spared.Count > 0;
        if (!protects && come.Average(Then) <= come.Average(Before))
        {
            spared = Training.SkillsFor(role).Where(s => !plan.Contains(s) && Then(s) > Before(s)).OrderByDescending(s => Training.WeightFor(player, s)).Take(1).ToList();
            if (spared.Count == 0) spared = come;
        }
        var kind = now.Count == 0 ? AdviceKind.NoPlan
            : leave.Count == 0 ? AdviceKind.EmptySlot
            : HasNewRole(player) ? AdviceKind.NewRole
            : protects ? AdviceKind.Protect
            : leave.Any(s => player.Attributes.GetValue(s) >= Full) ? AdviceKind.SkillIsFull
            : AdviceKind.CountsMore;
        var about = spared.Count > 0 ? spared : come;
        return new(kind, player, role, come, leave, plan, about.Average(Before), about.Average(Then), null) { About = about, Protects = !ReferenceEquals(about, come) };
    }

    /// <summary>Takes over one recommendation. Returns whether the plan changed.</summary>
    internal static bool Apply(Advice advice) => Apply(new[] { advice }) > 0;

    /// <summary>Takes over every recommendation, except for locked players. Returns how many plans changed.</summary>
    internal static int ApplyAll() => Apply(All().Where(a => a.CanApply && !IsLocked(a.Player!)).ToList());

    private static int Apply(IReadOnlyList<Advice> rows)
    {
        var before = new List<PlanNote>();
        foreach (var row in rows)
        {
            if (!row.CanApply || row.Player == null || row.Trainer is not { } role || DataStaffs.GetMyStaffByRole(role) is not { } trainer) continue;
            before.Add(new() { Player = row.Player.Id, Trainer = trainer.Id, Skills = Training.PlanFor(row.Player, trainer).Select(s => $"{s}").ToList(), Applied = row.Plan.Select(s => $"{s}").ToList() });
            Training.SetPlan(row.Player, trainer, row.Plan);
        }
        if (before.Count > 0) (Kept.Undo, Kept.Applied) = (before, Home.Today.Date);
        return before.Count;
    }

    /// <summary>When UNDO's plans were replaced and how many it would bring back now. Null if there is nothing to take back.</summary>
    internal static (DateTime Day, int Plans)? LastApplied => Kept.Applied is { } day && ToBringBack().Count is var plans && plans > 0 ? (day, plans) : null;

    /// <summary>
    /// The plans from before the last APPLY or APPLY ALL. Without those of someone who has left since, and without a plan that isn't the applied
    /// one any more: whoever changed it, by hand or with an automatic, wanted something newer.
    /// </summary>
    private static List<(DataPlayer Player, DataStaff Trainer, List<AttributeType> Skills)> ToBringBack()
    {
        var found = new List<(DataPlayer Player, DataStaff Trainer, List<AttributeType> Skills)>();
        if (Kept.Undo.Count == 0) return found;
        var players = Players.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
        var trainers = Training.Roles.Select(role => DataStaffs.GetMyStaffByRole(role)).Where(t => t != null).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var plan in Kept.Undo)
        {
            if (!players.TryGetValue(plan.Player, out var player) || !trainers.TryGetValue(plan.Trainer, out var trainer)) continue;
            if (!Training.PlanFor(player, trainer).Select(s => $"{s}").ToHashSet().SetEquals(plan.Applied)) continue;
            found.Add((player, trainer, plan.Skills.Where(s => Enum.TryParse<AttributeType>(s, out _)).Select(s => Enum.Parse<AttributeType>(s)).ToList()));
        }
        return found;
    }

    /// <summary>Brings back the plans that <see cref="LastApplied"/> counts. Returns how many.</summary>
    internal static int Undo()
    {
        var plans = ToBringBack();
        foreach (var (player, trainer, skills) in plans) Training.SetPlan(player, trainer, skills);
        (Kept.Undo, Kept.Applied) = (new(), null);
        return plans.Count;
    }

    // Why there is nothing to recommend

    /// <summary>Why there is no recommendation, for the whole club or for one player. Only ask while there is none.</summary>
    internal static string WhyNothing(DataPlayer? player = null)
    {
        var employed = TrainingAuto.Trainers.Select(auto => (Auto: auto, Staff: DataStaffs.GetMyStaffByRole(auto.Role))).Where(t => t.Staff != null).ToList();
        if (employed.Count == 0) return T("You have no trainers, so everyone trains alone at half speed.");
        if (employed.All(t => Training.AbsenceOf(t.Staff) != null)) return T("All your trainers are away, so their plans rest.");
        var working = Working().ToList();
        if (working.Count == 0) return T("Auto takes care of the plans. Nothing to do today.");
        if ((player != null ? new List<DataPlayer> { player } : Players.ToList()).Any(p => working.Any(t => IsWaved(p, t.Staff, t.Role)))) return T("You have put away every recommendation.");
        return player != null ? T("Every plan is right as it is.") : T("Every plan is right. Nothing to do today.");
    }

    /// <summary>Whether there would be a recommendation if the player hadn't waved it away.</summary>
    internal static bool IsWaved(DataPlayer player, DataStaff trainer, StaffRole role)
    {
        if (!Kept.Waved.TryGetValue(KeyOf(player, role), out var situation) || Training.AbsenceOf(player) != null) return false;
        var now = Training.PlanFor(player, trainer);
        var plan = BestPlan(player, role, now);
        return plan.Except(now).Any() && situation == Situation(player, now, plan);
    }

    /// <summary>Leaves a recommendation out until the player's plan, role or goal changes, or something else becomes better.</summary>
    internal static void WaveAway(Advice advice)
    {
        if (advice.Absence != null) { Kept.Waved[AwayKey(advice)] = AwaySituation(advice); return; }
        if (advice.Player == null || advice.Trainer is not { } role || DataStaffs.GetMyStaffByRole(role) is not { } trainer) return;
        Kept.Waved[KeyOf(advice.Player, role)] = Situation(advice.Player, Training.PlanFor(advice.Player, trainer), advice.Plan);
    }

    /// <summary>
    /// The next time someone is away is another situation, because it ends on another day. Low morale has no such day, so
    /// <see cref="WatchPeople"/> forgets what was waved away once someone is back.
    /// </summary>
    private static string AwayKey(Advice advice) => advice.Player != null ? $"{advice.Player.Id} away" : $"{advice.Trainer} away";
    private static string AwaySituation(Advice advice) => FormattableString.Invariant($"{advice.Absence?.Reason} {advice.Absence?.Until:yyyy-MM-dd}");

    private static string KeyOf(DataPlayer player, StaffRole role) => $"{player.Id} {role}";

    private static string Situation(DataPlayer player, IEnumerable<AttributeType> now, IEnumerable<AttributeType> plan)
    {
        return $"{RatingEngine.ResolveRole(player)}, {GoalOf(player)}: {Sorted(now)} to {Sorted(plan)}";
        static string Sorted(IEnumerable<AttributeType> skills) => string.Join("+", skills.OrderBy(s => (int)s));
    }

    // Every day

    /// <summary>
    /// Notes everyone's role with each day, and who is back, so that their next absence shows again. Forgets what was kept about players who have
    /// left. Players out on loan are kept.
    /// </summary>
    internal static void WatchPeople()
    {
        var today = Home.Today.Date;
        var ours = new HashSet<string>();
        foreach (var role in Training.Roles)
            if (DataStaffs.GetMyStaffByRole(role) is not { } trainer || Training.AbsenceOf(trainer) == null) Kept.Waved.Remove($"{role} away");
        foreach (var player in Players)
        {
            ours.Add(player.Id);
            if (Training.AbsenceOf(player) == null) Kept.Waved.Remove($"{player.Id} away");
            var role = $"{RatingEngine.ResolveRole(player)}";
            if (!Kept.Roles.TryGetValue(player.Id, out var note)) Kept.Roles[player.Id] = new() { Role = role };
            else if (note.Role != role) (note.Role, note.Since) = (role, today);
        }
        foreach (var id in Kept.Roles.Keys.Where(id => !ours.Contains(id)).ToList())
        {
            if (DataPlayers.Get(id) is { } player && ContractEngine.IsOnLoan(player)) continue;
            Kept.Roles.Remove(id);
            Kept.Goals.Remove(id);
            Kept.Locked.Remove(id);
            Kept.Waved.Remove($"{id} away");
            foreach (var role in Training.Roles) Kept.Waved.Remove($"{id} {role}");
        }
    }

    private static bool HasNewRole(DataPlayer player) => Kept.Roles.GetValueOrDefault(player.Id) is { } note
        && (note.Role != $"{RatingEngine.ResolveRole(player)}" || note.Since is { } since && (Home.Today.Date - since).Days < NewRoleDays);

    // Forecast

    /// <summary>The word for the change of one skill in a month. Pass the number as it is, not rounded.</summary>
    /// <remarks>
    /// Falls fast starts where a 35-year-old loses a skill nobody trains: from -0.026 to -0.044 with the coach, more with the other two. The low
    /// skills in their plans lose less than that, and high ones often more, because decay prefers what is trained.
    /// </remarks>
    internal static Pace PaceOf(double month) =>
        month >= 0.20 ? Pace.Fast : month >= 0.10 ? Pace.Steady : month >= 0.02 ? Pace.Slow : month >= -0.005 ? Pace.Holds : month > -0.025 ? Pace.Falls : Pace.FallsFast;

    internal static string NameOf(Pace pace) => pace switch
    {
        Pace.Fast => T("fast"), Pace.Steady => T("steady"), Pace.Slow => T("slow"), Pace.Holds => T("holds"), Pace.Falls => T("declines"), _ => T("declines fast"),
    };

    /// <summary>Whether a player's skills grow, hold or fall, all of them together over a month with the plans they have.</summary>
    internal static Trend TrendOf(DataPlayer player)
    {
        var sum = 0.0;
        foreach (var role in Training.Roles)
        {
            var plan = DataStaffs.GetMyStaffByRole(role) is { } trainer ? Training.PlanFor(player, trainer) : None; // Looked up once for all its skills.
            sum += Training.SkillsFor(role).Sum(s => Training.Forecast(player, s, plan).PerMonth);
        }
        return sum switch { > 0.1 => Trend.Growing, < -0.1 => Trend.Falling, _ => Trend.Holding };
    }
}
