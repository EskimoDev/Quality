using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>Why someone can't take part in training.</summary>
public enum AbsenceReason { Injured, Sick, Vacation, Event, Morale }

/// <summary>Someone who can't take part in training now.</summary>
/// <param name="Until">The first day they are back. Null if the game doesn't know, as with low morale.</param>
public sealed record Absence(AbsenceReason Reason, DateTime? Until);

/// <summary>What to expect of one skill, from the game's own numbers. A forecast is for days on which nobody is away.</summary>
/// <param name="Value">The skill today.</param>
/// <param name="Gain">What training adds on an average day.</param>
/// <param name="Loss">What decay takes on an average day.</param>
/// <param name="GainWithRoom">The gain if the player had room to grow. The same as Gain, unless they are close to their ceiling.</param>
/// <param name="Lowest">Decay stops at this value.</param>
public readonly record struct SkillForecast(double Value, double Gain, double Loss, double GainWithRoom, double Lowest)
{
    /// <summary>The change on an average day.</summary>
    public double PerDay => Gain - Loss;

    /// <summary>The change over 30 days.</summary>
    public double PerMonth => Over(30);

    /// <summary>The change over some days. It never leads past the highest value a skill can have, or below the lowest.</summary>
    public double Over(int days) => Math.Clamp(Value + PerDay * days, Math.Min(Lowest, Value), Math.Max(Attributes.MaxValue, Value)) - Value;
}

public static partial class Training
{
    // The game draws this many skills of each trainer's list a week for players without a plan.
    private const int DrawnAWeek = 3;

    private static readonly Dictionary<StaffRole, Dictionary<AttributeType, double>> Drawn = new();

    /// <summary>The kind of trainer who works on this skill. Null if nobody does, as with Leader.</summary>
    public static StaffRole? TrainerFor(AttributeType skill)
    {
        foreach (var role in Roles) if (SkillsFor(role).Contains(skill)) return role;
        return null;
    }

    /// <summary>How much of a player's rating in their role comes from this skill, from 0 to 1. Without a role it is the same as <see cref="WeightWithoutRole"/>.</summary>
    public static float WeightFor(DataPlayer player, AttributeType skill) => RatingEngine.GetAttributeWeight(player, skill);

    /// <summary>How much of a rating comes from this skill if no role is looked at.</summary>
    public static float WeightWithoutRole(AttributeType skill) => RatingEngine.GetAttributeWeight(RatingEngine.EffectiveRole.None, skill);

    /// <summary>Whether a player has a role that uses the AWP.</summary>
    public static bool UsesAwp(DataPlayer player) => player.MainRole == PlayerMainRole.AWPer || (player.SecondaryRole & PlayerSecondaryRole.Sniper) != 0;

    /// <summary>Whether a player has reached their ceiling, so that training adds nothing until decay has made room. The game never shows this.</summary>
    public static bool IsFullyGrown(DataPlayer player) => TrainingEventEngine.GetCeilingHeadroom(player) <= 0;

    /// <summary>Why this player or member of staff can't train today, and until when. Null if they can.</summary>
    public static Absence? AbsenceOf(DataUser person)
    {
        if (person.PhysicalStatus is { } health && health.CurrentStatus != PhysicalStatusType.Active)
        {
            var reason = health.CurrentStatus switch
            {
                PhysicalStatusType.Injured => AbsenceReason.Injured,
                PhysicalStatusType.Sick => AbsenceReason.Sick,
                PhysicalStatusType.Vacation => AbsenceReason.Vacation,
                _ => AbsenceReason.Event,
            };
            var spell = health.Current;
            return new(reason, spell != null && spell.Status == health.CurrentStatus ? new DateTime(spell.Date.Ticks).Date.AddDays(spell.Duration) : null);
        }
        return person.MentalStatus is { } mood && mood.CurrentStatus <= MentalStatusType.Burnout ? new(AbsenceReason.Morale, null) : null;
    }

    /// <summary>
    /// What to expect of a skill. The gain is the game's own. The decay is the average over many weeks, because the game draws every week which
    /// skills it takes from, and prefers those that are trained.
    /// </summary>
    /// <param name="plan">The plan to work it out for, with the trainer you employ. Leave it out for the player's present plan. If it's empty, or nobody is employed, the player trains alone.</param>
    public static SkillForecast Forecast(DataPlayer player, AttributeType skill, IReadOnlyCollection<AttributeType>? plan = null)
    {
        double value = player.Attributes.GetValue(skill);
        if (TrainerFor(skill) is not { } role) return new(value, 0, 0, 0, value);
        var trainer = DataStaffs.GetMyStaffByRole(role);
        plan = trainer == null ? Array.Empty<AttributeType>() : plan ?? PlanFor(player, trainer);

        double gain = 0, withRoom = 0, chance;
        var pool = SkillsFor(role);
        if (trainer != null && plan.Count > 0)
        {
            var planned = plan.Contains(skill);
            if (planned)
            {
                gain = TrainingEventEngine.Instance.GetDailyTrainingDelta(player, trainer, skill);
                withRoom = TrainingEventEngine.ComputeDailyTrainingDelta(player, TrainingEventEngine.GetStaffDailyTrainRate(trainer.GetEffectiveAttribute(TaughtBy(role, skill))),
                    trainer.GetEffectiveAttribute(AttributeType.Productivity), skill, 1f);
            }
            chance = DecayChance(pool.Count, plan.Count, planned);
        }
        else
        {
            var drawn = DrawnChance(role, pool).GetValueOrDefault(skill);
            var (rate, productivity) = (TrainingEventEngine.GetSoloDailyTrainRate(), TrainingEventEngine.SoloTrainerProductivity);
            gain = drawn * TrainingEventEngine.ComputeDailyTrainingDelta(player, rate, productivity, skill);
            withRoom = drawn * TrainingEventEngine.ComputeDailyTrainingDelta(player, rate, productivity, skill, 1f);
            chance = drawn * DecayChance(pool.Count, DrawnAWeek, true) + (1 - drawn) * DecayChance(pool.Count, DrawnAWeek, false);
        }

        var decay = AttributeEngine.Instance;
        double lowest = decay == null ? AttributeEngine.MinimumAbsoluteFloor : Math.Max(decay._minimumFloor, AttributeEngine.MinimumAbsoluteFloor);
        return new(value, gain, value > lowest ? chance * LossWhenHit(player) : 0, withRoom, lowest);
    }

    /// <summary>What decay takes from each skill it hits, on every day of that week. It depends on the player's age and Endurance.</summary>
    private static double LossWhenHit(DataPlayer player)
    {
        if (AttributeEngine.Instance is not { } e) return 0;
        return e._baseDecayRate * AttributeEngine.GetEnduranceMultiplier(player.Attributes.GetValue(AttributeType.Endurance))
            * AttributeEngine.GetAgeMultiplier(player.Age, e._ageThresholdYouth, e._youthDecayMultiplier, e._ageThresholdPeak, e._ageThresholdBand1, e._ageThresholdBand2);
    }

    private static AttributeType TaughtBy(StaffRole role, AttributeType skill) => role switch
    {
        StaffRole.Psychologist => AttributeType.Psychology,
        StaffRole.Physiotherapist => AttributeType.Fitness,
        _ => skill,
    };

    /// <summary>How likely decay hits a skill in a week. The game takes two thirds of its draw from the trained skills, and the rest from all that are left.</summary>
    private static double DecayChance(int pool, int trained, bool isTrained)
    {
        var hits = Math.Clamp(AttributeEngine.Instance?._activeDecayCount ?? DrawnAWeek, 1, pool);
        var first = Math.Min(hits * 2 / 3, trained);
        var rest = pool > first ? (hits - first) / (double)(pool - first) : 0;
        if (!isTrained) return rest;
        var share = first / (double)trained;
        return share + (1 - share) * rest;
    }

    /// <summary>How likely each skill is among those a player without a plan trains in a week. The game draws them one by one, by the square of a weight.</summary>
    private static Dictionary<AttributeType, double> DrawnChance(StaffRole role, IReadOnlyList<AttributeType> pool)
    {
        if (Drawn.TryGetValue(role, out var known)) return known;
        var weights = pool.Select(s => Math.Pow(AttributeEngine.GetSelectionWeight(s), 2)).ToArray();
        var chances = new double[pool.Count];
        Draw(1, new bool[pool.Count], DrawnAWeek);
        var result = new Dictionary<AttributeType, double>();
        for (var i = 0; i < pool.Count; i++) result[pool[i]] = chances[i];
        if (pool.Count > 0) Drawn[role] = result;
        return result;

        void Draw(double chance, bool[] taken, int left)
        {
            double sum = 0;
            for (var i = 0; i < weights.Length; i++) if (!taken[i]) sum += weights[i];
            if (left == 0 || sum <= 0) return;
            for (var i = 0; i < weights.Length; i++)
            {
                if (taken[i]) continue;
                var now = chance * weights[i] / sum;
                chances[i] += now;
                taken[i] = true;
                Draw(now, taken, left - 1);
                taken[i] = false;
            }
        }
    }

    /// <summary>
    /// Fills in the plans of one trainer, for the main team and the academy. Does nothing while the trainer is away. Returns how many plans changed.
    /// </summary>
    /// <param name="replace">Change every plan to what is picked now. Otherwise only the open places of a plan are filled, and chosen skills stay.</param>
    /// <param name="leaveOut">Return true for a player whose plan must not change.</param>
    /// <param name="choose">The skills to pick for a player, best first. It also gets the plan they have now. Leave it out for the weakest skills, with the AWP only for AWPers.</param>
    public static int Fill(DataStaff trainer, bool replace, Func<DataPlayer, bool>? leaveOut = null, Func<DataPlayer, IReadOnlyList<AttributeType>, IEnumerable<AttributeType>>? choose = null)
    {
        if (TrainingEventEngine.Instance == null || GlobalValues.DataTeam == null || AbsenceOf(trainer) != null) return 0;
        var skills = SkillsFor(trainer.Role);
        if (skills.Count == 0) return 0;
        var changed = 0;
        foreach (var player in GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot())
        {
            if (player?.Attributes == null) continue;
            var now = PlanFor(player, trainer);
            if (!replace && now.Count >= PlanSize || leaveOut?.Invoke(player) == true) continue;
            var picked = choose?.Invoke(player, now) ?? Weakest(player, skills);
            var plan = (replace ? picked : now.Concat(picked)).Distinct().Take(PlanSize).ToList();
            if (plan.Count == now.Count && !now.Except(plan).Any()) continue;
            SetPlan(player, trainer, plan);
            changed++;
        }
        return changed;
    }
}
