using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityLib;

/// <summary>What a day of practice adds to a map's level, and who it comes from. A part is 0 if nobody does that job or they are away.</summary>
public readonly record struct PracticeGain(double Team, double Coach, double Analyst)
{
    public double Total => Team + Coach + Analyst;
}

/// <summary>The main team's map practice: every map has a level from 0 to 100, and up to three maps are practised a day. Only read it while a career is open.</summary>
public static class MapPractice
{
    /// <summary>The most maps the game practises on one day.</summary>
    public const int MostMaps = 3;

    /// <summary>The most permanent picks and bans a club can have. One more takes the place of the oldest.</summary>
    public const int MostPicks = 3, MostBans = 3;

    /// <summary>The highest level.</summary>
    public const double Highest = 100;

    /// <summary>A map counts in a match by how far it is above or below your average. More than this changes nothing.</summary>
    public const double MostAbove = 10, MostBelow = 5;

    /// <summary>Percentage points that one level above your average adds to the chance of winning the map, against an equal team.</summary>
    public const double WorthOfLevel = 0.14;

    /// <summary>About how many percentage points your first pick adds on its own.</summary>
    public const double WorthOfFirstPick = 3.5;

    private const int FewestPlayers = 5; // The game locks its page below that.

    /// <summary>Every map in the game, also those outside the pool.</summary>
    public static IReadOnlyList<MapType> All => GlobalValues.AllMaps.ToArray();

    /// <summary>The maps that are played now.</summary>
    public static IReadOnlyList<MapType> Pool => GlobalValues.MapPool.ToArray();

    /// <summary>Whether the club has enough players for map practice. The game doesn't let you change it before that.</summary>
    public static bool CanChange => MapTrainingEngine.Instance != null && Team is { } team && team.GetAllPlayers().Count >= FewestPlayers;

    /// <summary>The level of a map, from 0 to 100.</summary>
    public static double LevelOf(MapType map) => Team?.MapTraining is { } levels && levels.TryGetValue(map, out var level) ? level : 0;

    /// <summary>The average level of the maps in the pool, which the game compares each map with.</summary>
    public static double Average => MapTrainingEngine.GetOwnMapAverage(Team);

    /// <summary>What practice adds to a map in a day, before the loss.</summary>
    public static PracticeGain Gain => new(MapTrainingEngine.GetTeamBaseDailyGain(), MapTrainingEngine.GetCoachDailyContribution(), MapTrainingEngine.GetAnalystDailyContribution());

    /// <summary>What a map at this level loses in a day, practised or not.</summary>
    public static double LossAt(double level) => MapTrainingEngine.Instance is { } engine ? engine.GetDailyDecayAt((float)level) : 0;

    /// <summary>The change of a map in a day. The game's own function for this leaves out the gain while it picks the maps itself.</summary>
    public static double ChangePerDay(MapType map, bool practised) => LevelAfter(map, 1, practised) - LevelOf(map);

    /// <summary>The level after some days if the map is practised on all of them, or on none.</summary>
    public static double LevelAfter(MapType map, int days, bool practised)
    {
        var (level, gain) = (LevelOf(map), practised ? Gain.Total : 0);
        for (var i = 0; i < days; i++) level = Math.Clamp(level + gain - LossAt(level), 0, Highest);
        return level;
    }

    /// <summary>After how many days of practice a map is at 100. Null if it never gets there.</summary>
    public static int? DaysToHighest(MapType map)
    {
        var (level, gain) = (LevelOf(map), Gain.Total);
        for (var days = 0; days <= 365; days++)
        {
            if (level >= Highest) return days;
            var next = Math.Min(level + gain - LossAt(level), Highest);
            if (next <= level) return null;
            level = next;
        }
        return null;
    }

    /// <summary>What a map's level adds to the chance of winning on it, in percentage points against an equal team. 0 outside the pool.</summary>
    public static double WorthInMatch(MapType map) => IsInPool(map) ? Math.Clamp(LevelOf(map) - Average, -MostBelow, MostAbove) * WorthOfLevel : 0;

    /// <summary>Whether a map is played now.</summary>
    public static bool IsInPool(MapType map) => Pool.Contains(map);

    /// <summary>Whether a map is one of the club's permanent picks.</summary>
    public static bool IsPick(MapType map) => MapTrainingEngine.IsPermaPicked(Team, map);

    /// <summary>Whether a map is one of the club's permanent bans. The game doesn't practise those.</summary>
    public static bool IsBan(MapType map) => MapTrainingEngine.IsPermaBanned(Team, map);

    /// <summary>The permanent picks, in the club's order.</summary>
    public static IReadOnlyList<MapType> Picks => Team?.PermaPickMaps.Snapshot() ?? new();

    /// <summary>The permanent bans, in the club's order.</summary>
    public static IReadOnlyList<MapType> Bans => Team?.PermaBanMaps.Snapshot() ?? new();

    /// <summary>The club's favourite map. Null if it has none.</summary>
    public static MapType? FirstPick => Read(Team?.FirstPickMap);

    /// <summary>The map the club bans first. Null if it has none.</summary>
    public static MapType? FirstBan => Read(Team?.FirstBanMap);

    /// <summary>Makes a map a permanent pick, or takes that back, as the button on the game's page does.</summary>
    public static void TogglePick(MapType map) => MapTrainingEngine.Instance.TogglePermaPick(map);

    /// <summary>Makes a map a permanent ban, or takes that back, as the button on the game's page does.</summary>
    public static void ToggleBan(MapType map) => MapTrainingEngine.Instance.TogglePermaBan(map);

    /// <summary>Whether the game picks the maps itself, which it does while none is chosen: every day the three lowest of the pool, bans last.</summary>
    public static bool IsAuto => MapTrainingEngine.IsAutoMode(Team);

    /// <summary>The maps that are practised with the next day that passes, chosen or picked by the game.</summary>
    public static IReadOnlyList<MapType> Practised => Team is { } team ? MapTrainingEngine.GetEffectiveTrainingMaps(team).Snapshot() : new();

    /// <summary>Practises these maps from the next day on. Bans and any map after the third are left out. No map means that the game picks.</summary>
    public static void Choose(IEnumerable<MapType> maps)
    {
        var list = new Il2CppSystem.Collections.Generic.List<MapType>();
        foreach (var map in maps.Where(m => !IsBan(m)).Distinct().Take(MostMaps)) list.Add(map);
        MapTrainingEngine.Instance.SetTrainingMaps(list);
    }

    /// <summary>Lets the game pick the maps every day.</summary>
    public static void ChooseAuto() => Choose(Array.Empty<MapType>());

    /// <summary>Ticks or unticks one map, as a click on the game's page does. A fourth map takes the place of the one chosen first.</summary>
    public static void Toggle(MapType map) => MapTrainingEngine.Instance.ToggleTrainingMap(map);

    /// <summary>The level at the game's last monthly note, which is up to 30 days old. Null before the first one.</summary>
    public static double? LevelAMonthAgo(MapType map) => Team?.MapTrainingMonthAgo is { } levels && levels.TryGetValue(map, out var level) ? level : null;

    /// <summary>The day of the game's last monthly note. Null before the first one.</summary>
    public static DateTime? MonthAgo => Team is { MapTrainingMonthAgo: not null } team ? new DateTime(GlobalValues.CurrentDate.Ticks).Date.AddDays(-team.MapTrainingMonthCounter) : null;

    private static DataTeam? Team => GlobalValues.DataTeam;

    // The game keeps these as text, in small letters.
    private static MapType? Read(string? name) => Enum.TryParse<MapType>(name, true, out var map) && Enum.IsDefined(map) ? map : null;
}
