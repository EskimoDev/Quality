using System;
using HarmonyLib;

namespace QualityLib;

/// <summary>
/// The trophy board on a club's details and on Statistics needs the name, date, places and logo of every tournament a team played. To get
/// those, the game opens each past year in full, twice, which takes seconds in a long career. The few things the board shows are kept next to
/// the save, and handed to the game before it looks.
/// </summary>
[HarmonyPatch(typeof(TeamAchivementsBoard), nameof(TeamAchivementsBoard.Setup))]
internal static class TrophyBoardPatch
{
    private static int _career = -1;

    private static void Prefix() => Ui.Safely("the trophy board", () =>
    {
        if (!Speed.FasterTrophies || _career == GameEvents.Career) return;
        _career = GameEvents.Career;
        var rows = DataTournaments.Instance._pastHistoryRows;
        foreach (var (id, kept) in SeasonArchive.Now.Finishes)
        {
            if (rows.ContainsKey(id)) continue;
            var places = new Il2CppSystem.Collections.Generic.Dictionary<string, int>();
            foreach (var (team, place) in kept.Places) places[team] = place;
            rows[id] = new() { Id = id, Name = kept.Name, Tier = (TournamentType)kept.Tier, DateEnd = new(kept.End.Ticks), Places = places };
        }
    });
}

/// <summary>The game makes one of these for every finished tournament in a year it opens for a trophy board.</summary>
[HarmonyPatch(typeof(DataTournaments.HistoryRow), nameof(DataTournaments.HistoryRow.Of))]
internal static class TrophyPatch
{
    private static void Postfix(DataTournament t, DataTournaments.HistoryRow __result) => Ui.Safely("trophies", () =>
    {
        // Until the year is over, an older save could still change it.
        if (!Speed.FasterTrophies || __result?.Id == null || __result.DateEnd.Year >= Seasons.ThisYear || SeasonArchive.Now.Finishes.ContainsKey(__result.Id)) return;
        var kept = new SeasonArchive.Finish { Name = __result.Name ?? "", Logo = t.LogoKey ?? "", Tier = (int)__result.Tier, End = new DateTime(__result.DateEnd.Ticks) };
        if (__result.Places != null) foreach (var place in __result.Places) kept.Places[place.Key] = place.Value;
        SeasonArchive.Now.Finishes[__result.Id] = kept;
        SeasonArchive.Changed();
    });
}

/// <summary>Shows the logo of a past tournament without opening its year to look up the logo's name.</summary>
[HarmonyPatch(typeof(ImageLoader), nameof(ImageLoader.Init))]
internal static class TrophyLogoPatch
{
    private static bool Prefix(ImageLoader __instance, string id, ImageLoaderType type)
    {
        if (type != ImageLoaderType.TOURNAMENT || !Speed.FasterTrophies || id == null) return true;
        try
        {
            if (!SeasonArchive.Now.Finishes.TryGetValue(id, out var kept) || kept.Logo == "") return true;
            __instance.InitTournamentByLogoKey(kept.Logo);
            __instance._link = id; // Where a click goes.
            return false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not use a kept logo: {e}"); return true; }
    }
}
