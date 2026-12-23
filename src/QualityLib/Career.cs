using System;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

/// <summary>Changes the career directly, for cheats and for setting up tests. Skills, morale and fitness are saved with the career.</summary>
public static class Career
{
    /// <summary>Adds money to one of the club's budgets. A negative amount takes it away.</summary>
    public static void AddMoney(BudgetType budget, int amount)
    {
        // The game keeps budgets as 32-bit numbers, and so is their sum, which ends the career once it has been below zero for two months.
        // Stop short of overflowing either.
        var all = new[] { BudgetType.TRANSFER, BudgetType.WAGE, BudgetType.OPERATIONAL, BudgetType.MARKETING, BudgetType.UNALLOCATED }.Sum(b => (long)DataFinances.Get(b));
        var room = int.MaxValue / 2 - Math.Max(all, DataFinances.Get(budget));
        DataFinances.Club.Add(budget, (int)Math.Min(amount, Math.Max(room, 0)));
        DataFinances.OnChangeBudget?.Invoke();
    }

    /// <summary>Raises every skill of a team's players to the maximum, and their potential with it. Returns how many players.</summary>
    public static int MaxPlayers(DataTeam team)
    {
        var players = team.GetAllPlayers().Snapshot();
        foreach (var player in players)
        {
            MaxSkills(player);
            player.SetAuthoredPotentialForCurrentAge(1f); // Potential drops with age, so set it as of today.
        }
        return players.Count;
    }

    /// <summary>Raises every skill of a team's staff to the maximum. Returns how many staff.</summary>
    public static int MaxStaff(DataTeam team)
    {
        var staff = team.GetAllStaffs().Snapshot();
        foreach (var member in staff) MaxSkills(member);
        return staff.Count;
    }

    /// <summary>Gives everyone in a team the best morale. Returns how many people.</summary>
    public static int MaxMorale(DataTeam team)
    {
        var members = team.GetAllMembers().Snapshot().Where(m => m.MentalStatus != null).ToList();
        foreach (var member in members) member.MentalStatus.ShiftStatus((int)MentalStatusType.Charged, MentalChangeReason.MoraleRecovery);
        return members.Count;
    }

    /// <summary>Puts every player in a team in the best form. It drifts again after their next maps. Returns how many players.</summary>
    public static int MaxForm(DataTeam team)
    {
        var players = team.GetAllPlayers().Snapshot();
        foreach (var player in players) player.Form = 100;
        return players.Count;
    }

    /// <summary>Makes everyone in a team available: heals them and calls them back from holidays and events. Returns how many people changed.</summary>
    public static int MakeAvailable(DataTeam team)
    {
        var away = team.GetAllMembers().Snapshot().Where(m => m.PhysicalStatus != null && m.PhysicalStatus.CurrentStatus != PhysicalStatusType.Active).ToList();
        foreach (var member in away) member.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
        return away.Count;
    }

    /// <summary>
    /// The fewest ERS ranking points a team can have, or 0 for the game's own figure. The game works points out again from results
    /// every day, so this is asked each time rather than saved. Call RefreshRanking after your answer changes.
    /// </summary>
    public static event Func<DataTeam, int>? MinimumRankingPoints
    {
        add { Plugin.Need(Mark("ranking points"), typeof(RankingPatch), typeof(RankingDonePatch)); _minimumRankingPoints += value; }
        remove => _minimumRankingPoints -= value;
    }
    private static Func<DataTeam, int>? _minimumRankingPoints;

    /// <summary>Return true to have a team invited to every tournament, whatever its ranking.</summary>
    public static event Func<DataTeam, bool>? AlwaysInvited
    {
        add { Plugin.Need(Mark("invitations to every tournament"), typeof(InvitePatch)); _alwaysInvited += value; }
        remove => _alwaysInvited -= value;
    }
    private static Func<DataTeam, bool>? _alwaysInvited;

    /// <summary>Works out the whole ranking again now.</summary>
    public static void RefreshRanking()
    {
        if (GlobalValues.DataTeam != null) DataStandings.RecomputeAll(DataTeams.List, GlobalValues.CurrentDate);
    }

    internal static int MinimumFor(DataTeam team)
    {
        var minimum = 0;
        if (_minimumRankingPoints is not { } handlers) return minimum;
        foreach (var ask in handlers.GetInvocationList().Cast<Func<DataTeam, int>>())
        {
            try { minimum = Math.Max(minimum, ask(team)); }
            catch (Exception e) { Plugin.Logger.LogError($"{ask.Method.DeclaringType?.FullName}: a ranking rule failed. {e}"); }
        }
        return minimum;
    }

    internal static bool IsAlwaysInvited(DataTeam team) => Ask.Any(_alwaysInvited, team);

    private static void MaxSkills(DataUser user)
    {
        var attributes = user.Attributes;
        if (attributes == null) return;
        foreach (var type in Enum.GetValues<AttributeType>())
            if (attributes._attributes.ContainsKey(type)) attributes.SetValue(type, Attributes.MaxValue, false, false);
    }
}

/// <summary>Runs after the game sets each team's points, and before it works out the places from them.</summary>
[HarmonyPatch(typeof(DataStandings), nameof(DataStandings.PublishStandingKeys))]
internal static class RankingPatch
{
    private static void Prefix() => RaiseClub();

    /// <summary>Lifts the player's teams to their minimum. True if either was below it.</summary>
    internal static bool RaiseClub()
    {
        var club = GlobalValues.DataTeam;
        return club != null && Raise(club) | Raise(club.GetAcademyTeam());
    }

    private static bool Raise(DataTeam? team)
    {
        try
        {
            if (team == null) return false;
            var minimum = Career.MinimumFor(team);
            if (team.ERS >= minimum) return false;
            team.ERS = minimum;
            return true;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not set ranking points: {e}"); return false; }
    }
}

/// <summary>For mods that work out the ranking themselves, and set the points after the places or without them.</summary>
[HarmonyPatch(typeof(DataStandings), nameof(DataStandings.RecomputeAll))]
internal static class RankingDonePatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam> teams)
    {
        if (!RankingPatch.RaiseClub()) return;
        DataStandings.PublishStandingKeys(teams);
        DataTeams.InvalidateMaxErsCache();
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.IsTeamInviteEligible))]
internal static class InvitePatch
{
    // The game passes no team when it means the main team.
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(DataTeam? team, ref bool __result)
    {
        if (__result) return;
        try
        {
            team ??= GlobalValues.DataTeam;
            __result = team != null && Career.IsAlwaysInvited(team);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check invitations: {e}"); }
    }
}
