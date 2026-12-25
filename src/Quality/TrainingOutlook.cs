using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>
/// What plans do to one player over half a year, on average. Two things decide it, and both are the game's: decay prefers trained skills, and
/// close to the ceiling all plans share the little room there is. So at the ceiling, or at 35, the best plan often holds skills that don't
/// count for the role, and draws the decay away from those that do. This was measured in the game with "trainingfacts plans".
/// Everything is read once when this is made, so make a new one when skills, role or goal have changed. The present plans don't matter for it.
/// </summary>
internal sealed class TrainingOutlook
{
    private const int Days = 180, Step = 30;

    /// <summary>
    /// A skill only takes the place of another if that brings a quarter more than the other one was good or bad for. What a skill is worth
    /// changes by a few percent in a month, so a plan that was changed once stays for months, instead of going back and forth every few days.
    /// </summary>
    private const double ClearlyBetter = 0.25;

    /// <summary>And at least this much of the rating in half a year, so that skills which are nearly the same don't take turns.</summary>
    private const double AtLeast = 0.003;

    /// <param name="Weight">How much the skill counts for the player's goal.</param>
    /// <param name="Free">How much it counts for the rating without a role, which is the one the ceiling is about.</param>
    /// <param name="Room">What is left up to the highest value.</param>
    /// <param name="Gain">A day in a plan with full room to grow. The others are the loss of such a day, and both for a day outside the plan.</param>
    /// <param name="Unused">The player doesn't use it, so a gain is worth nothing.</param>
    private sealed record Skill(AttributeType Type, StaffRole Role, double Weight, double Free, double Room, double Gain, double Loss, double GainOutside, double LossOutside, bool Unused, double Value);

    private readonly List<Skill> _skills = new();
    private readonly double _room;
    private readonly bool _onlyLosses;
    private readonly HashSet<AttributeType> _best = new(); // The best plans of all three trainers together.

    internal TrainingOutlook(DataPlayer player)
    {
        var goal = TrainingAdvice.GoalOf(player);
        _onlyLosses = goal == TrainingGoal.Hold;
        _room = player.GrowthCeiling * (double)Attributes.MaxValue - RatingEngine.GetRoleFreeRating(player);
        var awp = Training.UsesAwp(player);
        foreach (var role in Training.Roles)
        {
            var skills = Training.SkillsFor(role);
            foreach (var skill in skills)
            {
                double weight = goal switch
                {
                    TrainingGoal.AllRound => Training.WeightWithoutRole(skill),
                    TrainingGoal.LongCareer when skill is AttributeType.Endurance or AttributeType.Productivity => 1,
                    _ => Training.WeightFor(player, skill),
                };
                var others = skills.Where(s => s != skill).Take(Training.PlanSize).ToList();
                // Without a trainer both are the same: the player trains alone.
                var planned = Training.Forecast(player, skill, others.Take(Training.PlanSize - 1).Append(skill).ToList());
                var outside = Training.Forecast(player, skill, others);
                _skills.Add(new(skill, role, weight, Training.WeightWithoutRole(skill), Math.Max(0, Attributes.MaxValue - planned.Value),
                    planned.GainWithRoom, planned.Loss, outside.GainWithRoom, outside.Loss, skill == AttributeType.Awp && !awp, planned.Value));
            }
        }

        foreach (var role in Training.Roles) Fill(_best, role);
        for (var (round, changed) = (0, true); changed && round < 10; round++)
        {
            changed = false;
            foreach (var role in Training.Roles) changed |= Swap(_best, role, false) != null;
        }
    }

    /// <summary>The plan one trainer should have. It keeps what is there now unless something else is clearly better.</summary>
    internal List<AttributeType> PlanFor(StaffRole role, IReadOnlyList<AttributeType> now)
    {
        var plan = now.Where(s => _skills.Exists(k => k.Role == role && k.Type == s)).ToList();
        var all = With(role, plan);
        plan.AddRange(Fill(all, role));
        for (var i = 0; i < 10 && Swap(all, role, true) is { } swap; i++) plan[plan.IndexOf(swap.Out)] = swap.In;
        return plan;
    }

    /// <summary>Whether training this skill costs the role more than it brings, next to the other plans that are best.</summary>
    internal bool IsHarmed(AttributeType skill, StaffRole role, IEnumerable<AttributeType> plan) => _skills.Find(s => s.Type == skill) is { } found && Worth(found, Headroom(With(role, plan))) < 0;

    /// <summary>This plan, and the best ones of the other two trainers.</summary>
    private HashSet<AttributeType> With(StaffRole role, IEnumerable<AttributeType> plan) =>
        _skills.Where(s => s.Role != role && _best.Contains(s.Type)).Select(s => s.Type).Concat(plan).ToHashSet();

    /// <summary>Fills the open places of a trainer with the most useful skills, and returns those.</summary>
    private List<AttributeType> Fill(HashSet<AttributeType> plans, StaffRole role)
    {
        var skills = _skills.Where(s => s.Role == role).ToList();
        var headroom = Headroom(plans);
        var added = skills.Where(s => !plans.Contains(s.Type))
            .OrderByDescending(s => Worth(s, headroom)).ThenByDescending(s => s.Unused ? 0 : s.Weight).ThenBy(s => s.Value).ThenBy(s => (int)s.Type)
            .Take(Math.Max(0, Training.PlanSize - skills.Count(s => plans.Contains(s.Type)))).Select(s => s.Type).ToList();
        plans.UnionWith(added);
        return added;
    }

    /// <summary>Makes the one swap that helps most, if there is any.</summary>
    private (AttributeType Out, AttributeType In)? Swap(HashSet<AttributeType> plans, StaffRole role, bool clearly)
    {
        var skills = _skills.Where(s => s.Role == role).ToList();
        var (headroom, before) = (Headroom(plans), Change(plans));
        (AttributeType Out, AttributeType In)? best = null;
        var most = 0.0;
        foreach (var leaves in skills.Where(s => plans.Contains(s.Type)).ToList())
        {
            var needed = clearly ? AtLeast + ClearlyBetter * Math.Abs(Worth(leaves, headroom)) : 0.000001;
            foreach (var comes in skills.Where(s => !plans.Contains(s.Type)).ToList())
            {
                plans.Remove(leaves.Type);
                plans.Add(comes.Type);
                var more = Change(plans) - before - needed;
                plans.Remove(comes.Type);
                plans.Add(leaves.Type);
                if (more > most) (most, best) = (more, (leaves.Type, comes.Type));
            }
        }
        if (best is not { } swap) return null;
        plans.Remove(swap.Out);
        plans.Add(swap.In);
        return swap;
    }

    /// <summary>The change of the rating with these plans.</summary>
    private double Change(HashSet<AttributeType> plans)
    {
        var headroom = Headroom(plans);
        return _skills.Sum(s => s.Weight * ChangeOf(s, plans.Contains(s.Type), headroom));
    }

    /// <summary>What it changes for the rating that this skill is in a plan.</summary>
    private double Worth(Skill skill, double headroom) => skill.Weight * (ChangeOf(skill, true, headroom) - ChangeOf(skill, false, headroom));

    private double ChangeOf(Skill skill, bool planned, double headroom)
    {
        var gain = skill.Unused ? 0 : (planned ? skill.Gain : skill.GainOutside) * headroom;
        var change = Math.Min(skill.Room, Days * (gain - (planned ? skill.Loss : skill.LossOutside)));
        return _onlyLosses ? Math.Min(0, change) : change;
    }

    /// <summary>Which part of the full gain is left on average, from 0 to 1. Decay makes room, and what is trained takes it again.</summary>
    private double Headroom(HashSet<AttributeType> plans)
    {
        double gain = 0, loss = 0;
        foreach (var skill in _skills)
        {
            var planned = plans.Contains(skill.Type);
            gain += skill.Free * (planned ? skill.Gain : skill.GainOutside);
            loss += skill.Free * (planned ? skill.Loss : skill.LossOutside);
        }
        var (room, sum) = (_room, 0.0);
        for (var day = 0; day < Days; day += Step)
        {
            var start = Math.Clamp(room, 0, 1);
            room += Step * (loss - gain * start);
            sum += (start + Math.Clamp(room, 0, 1)) / 2;
        }
        return sum / (Days / Step);
    }
}
