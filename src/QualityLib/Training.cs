using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>Individual training plans: up to three skills that a coach, psychologist or physiotherapist works on with a player.</summary>
public static class Training
{
    /// <summary>The most skills one plan can have.</summary>
    public const int PlanSize = 3;

    /// <summary>The staff who can train players.</summary>
    public static readonly IReadOnlyList<StaffRole> Roles = new[] { StaffRole.Coach, StaffRole.Psychologist, StaffRole.Physiotherapist };

    /// <summary>The skills this kind of trainer can work on, as listed on the game's Training page.</summary>
    public static IReadOnlyList<AttributeType> SkillsFor(StaffRole role) =>
        TrainingWindow._attributesPair.TryGetValue(role, out var skills) ? skills.ToArray() : Array.Empty<AttributeType>();

    /// <summary>The skills a player is training with this member of staff. Empty if there is no plan.</summary>
    public static IReadOnlyList<AttributeType> PlanFor(DataPlayer player, DataStaff trainer) =>
        DataTrainings.Trainings.Snapshot().Find(t => t.PlayerId == player.Id && t.StaffId == trainer.Id)?.Attributes.Snapshot() ?? new();

    /// <summary>Replaces a player's plan with these skills.</summary>
    public static void SetPlan(DataPlayer player, DataStaff trainer, IEnumerable<AttributeType> skills)
    {
        var plan = new Il2CppSystem.Collections.Generic.HashSet<AttributeType>();
        foreach (var skill in skills.Distinct().Take(PlanSize)) plan.Add(skill);
        TrainingEventEngine.Instance.UpdateTrainPlan(plan, player, trainer);
    }

    /// <summary>
    /// Gives players in the main team and academy a plan with each trainer you employ, on their weakest skills. The Auto button on the
    /// game's Training page picks the same way, except that this leaves the AWP to AWPers. Returns how many plans changed.
    /// </summary>
    /// <param name="replace">Also change existing plans that are no longer on the weakest skills. Otherwise only empty plans are filled.</param>
    public static int Fill(bool replace) => Fill(replace, forRole: false);

    /// <summary>The same, but can pick the skills that count most for each player's role instead of the weakest ones.</summary>
    /// <param name="replace">Also change existing plans that no longer have the skills this picks. Otherwise only empty plans are filled.</param>
    /// <param name="forRole">Pick by the game's own weight for the role times the room left to improve. Players without a role still train their weakest skills.</param>
    public static int Fill(bool replace, bool forRole)
    {
        if (TrainingEventEngine.Instance == null || GlobalValues.DataTeam == null) return 0;
        var changed = 0;
        foreach (var role in Roles)
        {
            var trainer = DataStaffs.GetMyStaffByRole(role);
            var skills = SkillsFor(role);
            if (trainer == null || skills.Count == 0) continue;
            foreach (var player in GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot())
            {
                if (player?.Attributes == null) continue;
                var now = PlanFor(player, trainer);
                if (now.Count > 0 && !replace) continue;
                var best = (forRole && RatingEngine.ResolveRole(player) != RatingEngine.EffectiveRole.None ? ForRole(player, skills) : Weakest(player, skills)).Take(PlanSize).ToList();
                if (now.Count == best.Count && !now.Except(best).Any()) continue;
                SetPlan(player, trainer, best);
                changed++;
            }
        }
        return changed;
    }

    private static IEnumerable<AttributeType> Weakest(DataPlayer player, IEnumerable<AttributeType> skills) =>
        skills.Where(s => s != AttributeType.Awp || player.MainRole == PlayerMainRole.AWPer).OrderBy(s => player.Attributes.GetValue(s));

    /// <summary>
    /// The game's weight is what one more point of a skill adds to the player's rating in their role. It is 0 for skills the rating leaves
    /// out, so those come after the others, weakest first. Skills less than a point from the maximum come last.
    /// </summary>
    private static IEnumerable<AttributeType> ForRole(DataPlayer player, IEnumerable<AttributeType> skills)
    {
        float Room(AttributeType skill) => Attributes.MaxValue - player.Attributes.GetValue(skill);
        var usesAwp = player.MainRole == PlayerMainRole.AWPer || (player.SecondaryRole & PlayerSecondaryRole.Sniper) != 0;
        return skills.Where(s => s != AttributeType.Awp || usesAwp)
            .OrderBy(s => Room(s) < 1)
            .ThenByDescending(s => RatingEngine.GetAttributeWeight(player, s) * Room(s))
            .ThenByDescending(s => Room(s));
    }
}
