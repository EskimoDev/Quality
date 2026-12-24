using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime;

namespace QualityLib;

/// <summary>Share the season across all three lists. Only add up players whose cards have actually been shown.</summary>
[HarmonyPatch(typeof(PlayerSquadCard), nameof(PlayerSquadCard.RenewSeasonLine))]
internal static class SquadSeasonPatch
{
    private static (int Career, int Changes, int Watched, DateTime Day) _season;
    private static List<DataTournament> _tournaments = new();
    internal static readonly Dictionary<string, PlayerStats> Players = new();

    /// <summary>The list also keeps the game's own tournaments of a whole year in memory.</summary>
    internal static void Forget()
    {
        (_season, _tournaments) = (default, new());
        Players.Clear();
    }

    private static void Prefix(PlayerSquadCard __instance, DataPlayer player)
    {
        if (!Ratings.OnGamePages || player == null || !Plugin.IsAttached(typeof(SquadRatingPatch))) return;
        try
        {
            var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
            var season = (GameEvents.Career, GameEvents.Changes, WatchedMaps.Version, today);
            if (_season != season)
            {
                _tournaments = Ratings.Tournaments(new(today.Year, 1, 1), today).ToList();
                Players.Clear();
                _season = season;
            }
            var id = player.Id;
            if (!Players.ContainsKey(id)) Players[id] = Ratings.SumOf(id, _tournaments);
            // Init has read the saved choice. Change the card only, leaving the game's switch usable.
            __instance._yearFigure = PlayerSquadCard.YearFigure.Rating;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not rate a squad player: {e}"); }
    }
}

[HarmonyPatch(typeof(PlayerSquadCard), nameof(PlayerSquadCard.RenderYearFigure))]
internal static class SquadRatingPatch
{
    private static void Postfix(PlayerSquadCard __instance)
    {
        if (!Ratings.OnGamePages) return;
        try
        {
            var card = __instance;
            if (card._yearFigure != PlayerSquadCard.YearFigure.Rating || card._player == null || card._kdaValue == null || card._kdaLabel == null
                || !SquadSeasonPatch.Players.TryGetValue(card._player.Id, out var stats)) return;
            var rating = stats.Rating;
            var color = stats.Maps == 0 ? PlayerSquadCard.KdaNoDataColor : Panel.Color(Cell.RatingTone(rating));
            card._kdaLabel.text = T($"RATING {card._year}");
            card._kdaValue.text = stats.Maps == 0 ? "–" : rating.ToString("F2", CultureInfo.InvariantCulture);
            card._kdaValue.color = color;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not show a squad rating: {e}"); }
    }
}

/// <summary>Every page that shows one map asks this function. So do the picks for the best player of a map or match.</summary>
[HarmonyPatch(typeof(MapRecord), nameof(MapRecord.GetImpactRating))]
internal static class MapRatingPatch
{
    // The game also keeps an average for each player and changes morale with it. Those stay as they are, so turning this off leaves no trace.
    [ThreadStatic] internal static int Keeping;
    [ThreadStatic] internal static bool Showing;

    /// <summary>For tests: how many times our rating of a map was worked out here.</summary>
    internal static int Rated;

    private static void Postfix(MapRecord __instance, ref float __result)
    {
        // Without the patch below, for example when another mod has replaced those functions, our rating would end up in the averages the game keeps.
        if (!Ratings.OnGamePages || Keeping > 0 && !Showing || !Plugin.IsAttached(typeof(StoredRatingPatch))) return;
        Rated++;
        try { __result = (float)PlayerStats.RatingOf(__instance); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not rate a map: {e}"); }
    }
}

internal static class StoredRatingPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
    {
        AccessTools.DeclaredMethod(typeof(GameStats), nameof(GameStats.AddMapRecord)),
        AccessTools.DeclaredMethod(typeof(MatchesEngine), nameof(MatchesEngine.ApplyMatchMoodShifts)),
    };

    private static void Prefix() => MapRatingPatch.Keeping++;
    private static void Finalizer() => MapRatingPatch.Keeping--;
}

/// <summary>A row in a player's match history adds the maps up in a total of its own, only to show it.</summary>
[HarmonyPatch(typeof(MatchHistoryRowView), nameof(MatchHistoryRowView.Initialize))]
internal static class MapHistoryPatch
{
    private static void Prefix() => MapRatingPatch.Showing = true;
    private static void Finalizer() => MapRatingPatch.Showing = false;
}

/// <summary>
/// Puts our rating in place of the game's stored averages while a page is filled in or a prize is decided, then puts them back. The game keeps
/// the latest average twice: by itself, and as the last month of a player's history.
/// </summary>
internal static class RatingSwap
{
    internal static List<Action>? In(params (string Id, GameStats? Total)[] totals) => In(totals.AsEnumerable());

    internal static List<Action>? In(IEnumerable<(string Id, GameStats? Total)> totals)
    {
        if (!Ratings.OnGamePages) return null;
        var back = new List<Action>();
        try
        {
            foreach (var (id, total) in totals)
            {
                if (total is not { MapPlayed: > 0, CurrentImpactRating: { } average }) continue;
                var (rating, before) = ((float)PlayerStats.RatingOf(total, id), average.Value);
                average.Value = rating;
                back.Add(() => average.Value = before);
                if (total.ImpactRatingHistory?.History is not { Count: > 0 } months) continue;
                var (last, month) = (months.Count - 1, months[months.Count - 1]);
                months[last] = rating;
                back.Add(() => months[last] = month);
            }
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not show the ratings: {e}"); }
        return back;
    }

    internal static void Out(List<Action>? back) => back?.ForEach(put => put());

    internal static IEnumerable<(string, GameStats?)> PlayersOf(DataTournament? tournament)
    {
        if (tournament?.PlayersStats is { } players) foreach (var player in players) yield return (player.Key, player.Value?.Stats);
    }
}

[HarmonyPatch(typeof(PlayerStatsView), nameof(PlayerStatsView.Setup))]
internal static class PlayerPagePatch
{
    private static void Prefix(string playerId, out List<Action>? __state) => __state = RatingSwap.In((playerId, PlayerStatsDatabase.Get(playerId)?.OverAll));
    private static void Finalizer(List<Action>? __state) => RatingSwap.Out(__state);
}

/// <summary>A tournament in a player's history. The same row also shows a team's tournaments, which have no rating of ours.</summary>
[HarmonyPatch(typeof(TournamentHistoryRowView), nameof(TournamentHistoryRowView.Initialize))]
internal static class TournamentHistoryPatch
{
    private static void Prefix(string entityId, TournamentStats? tournamentStats, out List<Action>? __state) =>
        __state = DataPlayers.Get(entityId) == null ? null : RatingSwap.In((entityId, tournamentStats?.Stats));
    private static void Finalizer(List<Action>? __state) => RatingSwap.Out(__state);
}

/// <summary>Two players next to each other.</summary>
[HarmonyPatch(typeof(UserComparisonModel), nameof(UserComparisonModel.BuildStatistics))]
internal static class ComparisonPatch
{
    private static void Prefix(DataPlayer? left, DataPlayer? right, out List<Action>? __state) =>
        __state = left == null || right == null ? null : RatingSwap.In((left.Id, PlayerStatsDatabase.Get(left.Id)?.OverAll), (right.Id, PlayerStatsDatabase.Get(right.Id)?.OverAll));
    private static void Finalizer(List<Action>? __state) => RatingSwap.Out(__state);
}

/// <summary>The statistics of a tournament, and its MVP.</summary>
internal static class TournamentRatingPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
    {
        AccessTools.DeclaredMethod(typeof(TournamentStatsCollector), nameof(TournamentStatsCollector.CollectPlayers)),
        AccessTools.DeclaredMethod(typeof(TournamentStatsCollector), nameof(TournamentStatsCollector.CollectTeams)),
        AccessTools.DeclaredMethod(typeof(DataTournament), nameof(DataTournament.ChooseTournamentMVP)),
    };

    private static void Prefix(object[] __args, DataTournament? __instance, out List<Action>? __state) =>
        __state = RatingSwap.In(RatingSwap.PlayersOf(__instance ?? __args.OfType<DataTournament>().FirstOrDefault()));
    private static void Finalizer(List<Action>? __state) => RatingSwap.Out(__state);
}

/// <summary>The yearly top 20.</summary>
[HarmonyPatch(typeof(PlayerOfYearEngine), nameof(PlayerOfYearEngine.ComputeScores))]
internal static class YearRatingPatch
{
    private static void Prefix(PlayerOfYearEngine.YearData data, out List<Action>? __state) =>
        __state = RatingSwap.In(data.Tournaments.Snapshot().SelectMany(RatingSwap.PlayersOf));
    private static void Finalizer(List<Action>? __state) => RatingSwap.Out(__state);
}

/// <summary>
/// The list of all players on the Statistics page. Its rank column follows the rating, and here a few good maps aren't enough for a top place.
/// </summary>
[HarmonyPatch(typeof(PlayersStatsView), nameof(PlayersStatsView.FillPlayerStatContexts))]
internal static class PlayerListPatch
{
    private const int FullMaps = 10;
    private static readonly Dictionary<string, float> Shown = new();

    internal static float? Rating(PlayerStatContext? row) => Ratings.OnGamePages && row?.Player is { } player && Shown.TryGetValue(player.Id, out var rating) ? rating : null;

    private static void Postfix(PlayersStatsView __instance, bool __runOriginal)
    {
        if (!__runOriginal) return; // Nobody sees the list now.
        Shown.Clear();
        if (!Ratings.OnGamePages) return;
        try
        {
            var rows = new List<(PlayerStatContext Row, int Maps, float Rating)>();
            foreach (var row in __instance._all.Snapshot())
            {
                if (row.Stats?.OverAll is not { } total || total.MapPlayed is var maps && maps == 0) continue;
                var rating = Shown[row.Player.Id] = (float)PlayerStats.Of(total, row.Player.Id).Rating;
                rows.Add((row, maps, rating));
            }
            var rank = 0;
            foreach (var (row, _, _) in rows.OrderByDescending(r => r.Maps >= FullMaps).ThenByDescending(r => r.Rating)) row.Rank = ++rank;
            foreach (var row in __instance._all.Snapshot().Where(r => !Shown.ContainsKey(r.Player.Id)).OrderBy(r => r.Rank)) row.Rank = ++rank;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not rank the players: {e}"); }
    }
}

[HarmonyPatch(typeof(PlayerStatsRow), nameof(PlayerStatsRow.Initialize))]
internal static class PlayerRowPatch
{
    private static void Postfix(PlayerStatsRow __instance, PlayerStatContext? context)
    {
        if (PlayerListPatch.Rating(context) is { } rating && __instance._iR != null) __instance._iR.text = rating.ToString("F2", CultureInfo.InvariantCulture);
    }
}

[HarmonyPatch(typeof(PlayersStatsView.__c), nameof(PlayersStatsView.__c.__ctor_b__38_9))]
internal static class PlayerSortPatch
{
    private static unsafe void Postfix(PlayerStatContext? __0, ref Il2CppSystem.IComparable __result)
    {
        if (PlayerListPatch.Rating(__0) is not { } rating) return;
        __result = new Il2CppSystem.IComparable(IL2CPP.il2cpp_value_box(Il2CppClassPointerStore<float>.NativeClassPtr, (IntPtr)(&rating)));
    }
}
