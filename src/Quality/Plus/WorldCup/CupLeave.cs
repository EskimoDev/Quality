using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.CupPage;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// International leave. Whoever is in a locked national squad misses training and practice matches from the first match day to the final, at every
/// club. It is worked out from the event and its dates each time and never written to a player or a club, so it can't outlive the event.
/// </summary>
internal static class CupLeave
{
    private static readonly Harmony Hooks = new(QualityPlus.Id + ".leave");
    private static ModPage? _page;
    private static Dictionary<string, List<DataPlayer>>? _sides; // Who plays for each team with someone away, only while a practice match is being set up.
    private static bool _reminding; // Whether the game is counting who needs a training plan right now.
    private static (CupEdition Cup, HashSet<string> Ids)? _away;

    // Stand-ins need every one of these. With one missing, an absent starter could play or get the figures of a match without them.
    private static readonly (string What, Type Type, string Name, string? Before, string? After, string? Finally)[] Practice =
    {
        ("practice matches", typeof(HomeSkrimInvite), nameof(HomeSkrimInvite.GetScrimBlockingPlayers), null, nameof(Block), null),
        ("the start on Home", typeof(HomeSkrimInvite), nameof(HomeSkrimInvite.StartMatch), nameof(MayStart), null, null),
        ("stand-ins", typeof(DataTeam), nameof(DataTeam.GetMainSquadPlayers), null, nameof(Swap), null),
        ("their figures", typeof(MatchStatsRecorder), nameof(MatchStatsRecorder.CreateRecorder), null, nameof(Figures), null),
        ("the start of practice", typeof(SimulationMod), nameof(SimulationMod.StartSimulation), nameof(Enter), null, nameof(Leave)),
    };

    internal static void Attach()
    {
        // Each on its own: if a game update breaks one, the others still work.
        Hook("individual training", typeof(TrainingEventEngine), nameof(TrainingEventEngine.GetTrainingTrouble), nameof(Trouble));
        Hook("training plans", typeof(TrainingEventEngine), nameof(TrainingEventEngine.ReturnIsProblemWithTraining), nameof(Trouble));
        Hook("the reason on Home", typeof(HomeSkrimInvite), nameof(HomeSkrimInvite.BuildScrimsUnavailableText), nameof(Explain));
        Connect();
        // Without the first, the others would leave out plans but not their players.
        if (Hook("training reminders", typeof(DataUser), nameof(DataUser.IsActiveForTrainings), nameof(Present)))
        {
            Hook("the training reminder", typeof(TrainingIndicatorrDefinition), nameof(TrainingIndicatorrDefinition.ShouldShow), null, nameof(Remind), nameof(Reminded));
            Hook("a trainer's reminder", typeof(TrainingTypeDefinition), nameof(TrainingTypeDefinition.ShouldShow), null, nameof(Remind), nameof(Reminded));
            Hook("the training message on Home", typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.SetupAlerts), null, nameof(Remind), nameof(Reminded));
        }

        _page = ModPages.Add(Plugin.Id, "national-duty", _ => T("National duty"), Draw);
        _page.Canvas = new Vector2(1617f, 980f);
        PageButtons.Add(Plugin.Id, "squad", T("National duty"), _page.Open, () => Starters().Count > 0);
    }

    private static bool Hook(string what, Type type, string method, string? after, string? before = null, string? last = null)
    {
        static HarmonyMethod? Ours(string? name) => name == null ? null : new HarmonyMethod(typeof(CupLeave), name);
        try
        {
            Hooks.Patch(AccessTools.Method(type, method) ?? throw new MissingMethodException(type.Name, method), Ours(before), Ours(after), finalizer: Ours(last));
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"National duty doesn't reach {what}. {e}");
            return false;
        }
    }

    private static void Connect()
    {
        foreach (var (what, type, name, before, after, last) in Practice)
        {
            // The tests take one away and connect again. None may be there twice.
            if (AccessTools.Method(type, name) is { } method && Harmony.GetPatchInfo(method)?.Owners.Contains(Hooks.Id) == true)
                Hooks.Unpatch(method, HarmonyPatchType.All, Hooks.Id);
            Hook(what, type, name, after, before, last);
        }
    }

    /// <summary>Whether everything that stand-ins rely on is in place now. Without it practice waits for the starters.</summary>
    private static bool Swaps
    {
        get
        {
            static bool Has(IEnumerable<Patch> patches, string? name) => name == null ||
                patches.Any(p => p.owner == Hooks.Id && p.PatchMethod == AccessTools.Method(typeof(CupLeave), name));
            try
            {
                return Practice.All(part => Harmony.GetPatchInfo(AccessTools.Method(part.Type, part.Name)) is { } info &&
                    Has(info.Prefixes, part.Before) && Has(info.Postfixes, part.After) && Has(info.Finalizers, part.Finally));
            }
            catch (Exception e)
            {
                Plugin.Logger.LogWarning($"Could not check whether stand-ins can play. {e.Message}");
                return false;
            }
        }
    }

    // Who is away

    /// <summary>The event that keeps players away on a day, or null. The one that was just won still does until its last day is over.</summary>
    internal static CupEdition? On(DateTime day)
    {
        if (WorldCup.Book is not { } book) return null;
        if (book.Current is { } now && WorldCup.IsOn(now.Event) && now.IsAway(day)) return now;
        for (var i = book.History.Count - 1; i >= Math.Max(0, book.History.Count - 4); i--)
            if (WorldCup.IsOn(book.History[i].Event) && book.History[i].IsAway(day)) return book.History[i];
        return null;
    }

    /// <summary>After something in the book may have changed.</summary>
    internal static void Refresh()
    {
        _away = null;
        Tidy();
        _page?.Refresh();
    }

    /// <summary>Forgets stand-ins who can't play any more, and those for someone who isn't a starter who is away. They would count again later without a word.</summary>
    internal static void Tidy()
    {
        try
        {
            if (On(WorldCup.Today) is not { StandIns.Count: > 0 } cup || GlobalValues.DataTeam is not { } club) return;
            var (away, free, used) = (Starters(), Free(club), new HashSet<string>());
            var count = cup.StandIns.Count;
            foreach (var (starter, id) in cup.StandIns.ToList())
                if (!away.Exists(p => p.Id == starter) || !free.Exists(p => p.Player.Id == id) || !used.Add(id)) cup.StandIns.Remove(starter);
            if (count != cup.StandIns.Count) WorldCup.Edited();
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not check the stand-ins. {e}"); }
    }

    /// <summary>Injured or ill. The game's own word for that comes before national duty.</summary>
    internal static bool IsUnfit(DataPlayer player) => player.PhysicalStatus?.CurrentStatus is PhysicalStatusType.Injured or PhysicalStatusType.Sick;

    internal static bool IsAway(DataPlayer player, DateTime day)
    {
        if (On(day) is not { } cup || player.Retired) return false;
        if (_away?.Cup != cup) _away = (cup, cup.Field.SelectMany(t => t.Squad).Select(p => p.Id).ToHashSet());
        return _away.Value.Ids.Contains(player.Id);
    }

    /// <summary>Why a player can't train today, and until when. As the library's, but it also knows about national duty.</summary>
    internal static Absence? AbsenceOf(DataPlayer player)
    {
        if (Training.AbsenceOf(player) is { } absence) return absence;
        return On(WorldCup.Today) is { } cup && IsAway(player, WorldCup.Today) ? new(AbsenceReason.Event, cup.Last.AddDays(1)) : null;
    }

    /// <summary>The player's starters who are away today.</summary>
    private static List<DataPlayer> Starters()
    {
        var today = WorldCup.Today;
        return On(today) == null || GlobalValues.DataTeam is not { } club ? new()
            : club.GetMainSquadPlayers().Snapshot().Where(p => p != null && IsAway(p, today)).ToList();
    }

    /// <summary>Everyone on a club's bench and in its academy who is fit and not away, the best first.</summary>
    private static List<(DataPlayer Player, bool Academy)> Free(DataTeam club)
    {
        var today = WorldCup.Today;
        return Of(club, false).Concat(Of(club.GetAcademyTeam(), true)).DistinctBy(p => p.Player.Id)
            .Where(p => !club.MainSquad.Contains(p.Player.Id) && AbsenceOf(p.Player) == null).OrderByDescending(p => p.Player.Rating).ToList();

        static IEnumerable<(DataPlayer Player, bool Academy)> Of(DataTeam? team, bool academy) => team == null ? Array.Empty<(DataPlayer, bool)>()
            : team.GetAllPlayers().Snapshot().Where(p => p is { Retired: false } && p.TeamId == team.Id).Select(p => (p, academy)).ToList();
    }

    private static DataPlayer? StandIn(CupEdition cup, DataPlayer starter, List<(DataPlayer Player, bool Academy)> free) =>
        cup.StandIns.TryGetValue(starter.Id, out var id) ? free.Find(p => p.Player.Id == id).Player : null;

    /// <summary>The starters without whom the player's club can't practise today.</summary>
    private static List<DataPlayer> Missing()
    {
        var away = Starters();
        if (away.Count == 0 || On(WorldCup.Today) is not { } cup || cup.NoPractice || !Swaps) return away;
        var free = Free(GlobalValues.DataTeam);
        return away.Where(p => StandIn(cup, p, free) == null).ToList();
    }

    /// <summary>Who plays a practice match for a team, or null if none of its starters is away. The team itself stays as it is.</summary>
    private static List<DataPlayer>? Side(CupEdition cup, DataTeam team)
    {
        var today = WorldCup.Today;
        var five = team.GetMainSquadPlayers().Snapshot().Where(p => p != null).ToList();
        if (!five.Exists(p => IsAway(p, today))) return null;
        var ours = team.Id == GlobalValues.TeamId;
        var free = Free(team);
        var side = new List<DataPlayer>();
        foreach (var player in five)
        {
            if (!IsAway(player, today)) side.Add(player);
            else if (ours) side.Add(StandIn(cup, player, free) ?? player); // MayStart has made sure that there is one.
            else if (free.Count > 0)
            {
                side.Add(free[0].Player);
                free.RemoveAt(0);
            }
        }
        return side;
    }

    // What the game asks

    // While a day is computed the date is already the new one, but the training is that of the day before.
    private static void Trouble(DataPlayer __1, ref TrainingTrouble __result)
    {
        try
        {
            if (__result != TrainingTrouble.None || __1 == null) return;
            var day = CalendarController.IsDayBeingComputed ? WorldCup.Today.AddDays(-1) : WorldCup.Today;
            if (IsAway(__1, day)) __result = TrainingTrouble.Player_Attend;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not look up national duty for training. {e}"); }
    }

    private static void Block(ref Il2CppSystem.Collections.Generic.List<DataPlayer> __result)
    {
        try
        {
            var missing = Missing();
            if (missing.Count == 0) return;
            var all = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
            var before = __result == null ? new List<DataPlayer>() : __result.Snapshot().ToList();
            foreach (var player in before.Concat(missing).DistinctBy(p => p.Id)) all.Add(player);
            __result = all;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not look up national duty for practice. {e}"); }
    }

    private static void Explain(Il2CppSystem.Collections.Generic.List<DataPlayer> __0, ref string __result)
    {
        try
        {
            var missing = Missing();
            if (missing.Count == 0 || On(WorldCup.Today) is not { } cup) return;
            var words = Why(cup, missing);
            // The game's own words are still needed for someone who is ill or injured.
            __result = __0 != null && __0.Snapshot().Any(p => p != null && Training.AbsenceOf(p) != null) ? $"{__result} {words}" : words;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not explain national duty. {e}"); }
    }

    private static string Why(CupEdition cup, List<DataPlayer> missing)
    {
        var names = string.Join(", ", missing.Select(p => p.Nick));
        return cup.NoPractice ? T($"You skip practice until {cup.Last.AddDays(1):d MMMM}. You can change that under National duty on Squad.")
            : !Swaps ? T(missing.Count, $"{names} is with the national team until {cup.Last:d MMMM}. Stand-ins aren't available in this version of the game.",
                $"{names} are with their national teams until {cup.Last:d MMMM}. Stand-ins aren't available in this version of the game.")
            : T(missing.Count, $"{names} is with the national team until {cup.Last:d MMMM}. Choose a stand-in under National duty on Squad.",
                $"{names} are with their national teams until {cup.Last:d MMMM}. Choose stand-ins under National duty on Squad.");
    }

    /// <summary>The last look before Home makes a practice match and saves. Block may have failed, and nobody has asked about the opponent yet.</summary>
    private static bool MayStart(HomeSkrimInvite __instance)
    {
        var on = false;
        try
        {
            if (On(WorldCup.Today) is not { } cup) return true;
            on = true;
            var missing = Missing();
            if (missing.Count > 0)
            {
                Messages.Show(Why(cup, missing), 12f);
                return false;
            }
            // The game would fill a side that is short with players who aren't in the career.
            if (__instance._opponent is not { } other || Side(cup, other) is not { } side || side.Count >= 5 && Swaps) return true;
            Messages.Show(T($"{other.Name} can't field five players for practice until {cup.Last.AddDays(1):d MMMM}. Choose another opponent."), 12f);
            return false;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not check a practice match for national duty. {e}");
            if (on) Messages.Show(T("Practice can't start now. It isn't known who is with a national team."), 12f);
            return !on;
        }
    }

    // Both sides are worked out once, so that the match and its figures have the same players.
    private static void Enter(out bool __state)
    {
        __state = false;
        try
        {
            if (_sides != null || GlobalValues.CurrentMatch is not { } match || match.Type != TypeMatch.TRAINING || On(WorldCup.Today) is not { } cup || !Swaps) return;
            var sides = new Dictionary<string, List<DataPlayer>>();
            foreach (var team in new[] { match.Team1, match.Team2 })
                if (team != null && Side(cup, team) is { } side) sides[team.Id] = side;
            if (sides.Count == 0) return;
            _sides = sides;
            __state = true;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not prepare the stand-ins. {e}"); }
    }

    private static void Leave(bool __state)
    {
        if (__state) _sides = null;
    }

    /// <summary>Gives a practice match its stand-ins. It gets a list of its own, and the club's stays as it is.</summary>
    private static void Swap(DataTeam __instance, ref Il2CppSystem.Collections.Generic.List<DataPlayer> __result)
    {
        if (_sides == null) return;
        try
        {
            if (!_sides.TryGetValue(__instance.Id, out var players)) return;
            var side = new Il2CppSystem.Collections.Generic.List<DataPlayer>();
            foreach (var player in players) side.Add(player);
            __result = side;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not put the stand-ins in. {e}"); }
    }

    /// <summary>The game's recorder reads the starting fives itself. Form and map figures have to go to whoever plays.</summary>
    private static void Figures(DataMatch __0)
    {
        if (_sides == null) return;
        try
        {
            if (MatchStatsRecorder._instance is not { } recorder || recorder._match?.Pointer != __0?.Pointer) return;
            if (_sides.TryGetValue(recorder._team1Id, out var one)) recorder._team1PlayerIds = Ids(one);
            if (_sides.TryGetValue(recorder._team2Id, out var two)) recorder._team2PlayerIds = Ids(two);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not record a practice match for its stand-ins, so it isn't recorded. {e}");
            MatchStatsRecorder.ClearRecorder(); // As in a match that is only watched for the Cup. The match itself doesn't need it.
        }

        static Il2CppSystem.Collections.Generic.HashSet<string> Ids(List<DataPlayer> side)
        {
            var ids = new Il2CppSystem.Collections.Generic.HashSet<string>();
            foreach (var player in side) ids.Add(player.Id);
            return ids;
        }
    }

    // The game's reminders compare the number of plans with that of players who can train

    private sealed class Reminder
    {
        internal Il2CppSystem.Collections.Generic.List<DataTraining>? Plans;
    }

    private static void Present(DataUser __instance, ref bool __result)
    {
        if (!_reminding || !__result) return;
        try
        {
            if (__instance.TryCast<DataPlayer>() is { } player && IsAway(player, WorldCup.Today)) __result = false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not look up national duty for a training reminder. {e}"); }
    }

    /// <summary>While the game counts, it sees a list without the plans of those who are away. The career's own list isn't touched, and is back right after.</summary>
    private static void Remind(out Reminder? __state)
    {
        __state = null;
        try
        {
            var today = WorldCup.Today;
            if (_reminding || On(today) == null || GlobalValues.DataTeam is not { } club || DataTrainings.Trainings is not { } plans) return;
            __state = new();
            _reminding = true;
            var rest = new Il2CppSystem.Collections.Generic.List<DataTraining>();
            foreach (var plan in plans.Snapshot())
                if (plan == null || DataPlayers.Get(plan.PlayerId) is not { } player || !IsAway(player, today)) rest.Add(plan);
            if (rest.Count == plans.Count) return;
            // No plans at all has a message of its own, which would be wrong while nobody is here to train.
            if (rest.Count == 0 && !club.GetAllPlayersAndAcademy().Snapshot().Any(p => p != null && p.IsActiveForTrainings())) return;
            __state.Plans = plans;
            DataTrainings.Trainings = rest;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not leave national duty out of a training reminder. {e}"); }
    }

    private static void Reminded(Reminder? __state)
    {
        if (__state == null) return;
        _reminding = false;
        if (__state.Plans != null) DataTrainings.Trainings = __state.Plans;
    }

    // The player's choice

    /// <summary>Puts someone in for the first starter who still needs a stand-in, or takes them out again.</summary>
    internal static bool Choose(string id)
    {
        if (On(WorldCup.Today) is not { } cup || GlobalValues.DataTeam is not { } club) return false;
        Tidy(); // What is left is what the page shows.
        if (cup.StandIns.FirstOrDefault(s => s.Value == id).Key is { } chosen) cup.StandIns.Remove(chosen);
        else
        {
            var free = Free(club);
            if (!Swaps || !free.Exists(p => p.Player.Id == id) || Starters().Find(p => StandIn(cup, p, free) == null) is not { } starter) return false;
            cup.StandIns[starter.Id] = id;
            cup.NoPractice = false;
        }
        WorldCup.Edited();
        _page?.Refresh();
        return true;
    }

    internal static void SkipPractice(bool skip)
    {
        if (On(WorldCup.Today) is { } cup && cup.NoPractice != skip)
        {
            cup.NoPractice = skip;
            WorldCup.Edited();
        }
        _page?.Refresh();
    }

    internal static void Open() => _page?.Open();

    private static void Draw(ModPage page, Panel panel)
    {
        var today = WorldCup.Today;
        Tidy();
        var away = Starters();
        if (On(today) is not { } cup || away.Count == 0 || GlobalValues.DataTeam is not { } club)
        {
            panel.Note(T("None of your starters is with a national team now."));
            return;
        }
        panel.Box(980f, box => DrawDuty(Fill(box, Color.clear, 38f, 30f, PageWide, PageHigh).Rect, cup, club, away));
    }

    private static void DrawDuty(Transform into, CupEdition cup, DataTeam club, List<DataPlayer> away)
    {
        const float row = 74f, half = 940f, top = 505f, high = 340f;
        var back = cup.Last.AddDays(1);
        var dates = cup.FirstMatch == cup.Last ? T($"{cup.Last:d MMMM}") : T($"{cup.FirstMatch:d MMMM} to {cup.Last:d MMMM}");
        Head(into, T("National duty"), T($"{EventName(cup.Event)}     /     {dates}     /     Back on {back:d MMMM}"));
        var five = club.GetMainSquadPlayers().Snapshot().Where(p => p != null).Take(5).ToList();
        for (var i = 0; i < five.Count; i++)
        {
            var card = NativeUi.PlayerCard(into, five[i]).Place(21f + i * 306f, 72f);
            // Where the game's two badges are.
            if (!IsUnfit(five[i]) && away.Exists(p => p.Id == five[i].Id)) NativeUi.Badge(card.Rect, T($"Away until {cup.Last:d MMMM}"), ButtonColor.Orange).Place(32f, 298f, 210f).Rect.name = "Cup away";
            else if (AbsenceOf(five[i]) is { } absence) NativeUi.Badge(card.Rect, About(absence), ButtonColor.Red).Place(32f, 298f, 210f);
            else NativeUi.Badge(card.Rect, T("Available"), ButtonColor.Green).Place(82f, 298f, 110f);
        }

        var swaps = Swaps;
        var free = swaps ? Free(club) : new();
        var left = PanelAt(into, 0f, top, half, high, T("Available stand-ins"));
        if (free.Count == 0) OneLine(left, swaps ? T("Nobody on the bench or in the academy can stand in.") : T("Stand-ins aren't available in this version of the game."), 19f, Soft, 24f, 44f, half - 48f, row, least: Least);
        var list = CupRoad.ListIn(left, half, 41f, high - 47f, free.Count * row);
        for (var i = 0; i < free.Count; i++)
        {
            var (player, academy) = free[i];
            var line = RowAt(list, i, i * row, half - 20f, row);
            line.name = "Cup stand-in";
            NativeUi.Face(line, player, row - 8f).Place(16f, 4f);
            OneLine(line, player.Nick, 20f, White, 22f + row, 0f, 228f, row, bold: true, least: Least);
            var starter = away.Find(p => cup.StandIns.GetValueOrDefault(p.Id) == player.Id);
            OneLine(line, starter != null ? T($"For {starter.Nick}") : academy ? T("Academy") : T("Bench"), 19f, starter != null ? Good : Soft, 340f, 0f, 130f, row, least: Least);
            OneLine(line, player.MainRole == PlayerMainRole.None ? T("No role yet") : T(EnumExtensions.ToDisplay(player.MainRole)), 19f, White, 480f, 0f, 130f, row, least: Least);
            OneLine(line, T($"{player.Rating:0.0}"), 21f, White, 620f, 0f, 94f, row, TextAlignmentOptions.Midline);
            NativeUi.Button(line, starter != null ? T("Take out") : T("Choose"), () => Choose(player.Id), starter != null ? ButtonColor.Yellow : ButtonColor.Cyan)
                .Place(half - 180f, 15f, 150f).Rect.name = "Cup choose stand-in";
        }

        var right = PanelAt(into, half + 20f, top, PageWide - half - 20f, high, T("Practice matches"));
        const float inside = PageWide - half - 60f;
        var missing = Missing();
        // Home also waits for starters who are injured or ill, even if one of them is away and has a stand-in.
        var unfit = HomeSkrimInvite.GetScrimBlockingPlayers().Snapshot().Where(p => p != null && !missing.Exists(m => m.Id == p.Id)).ToList();
        var who = string.Join(", ", unfit.Select(p => Training.AbsenceOf(p) is { } absence ? $"{p.Nick} ({About(absence)})" : p.Nick));
        OneLine(right, T(away.Count, "One starter is away.", $"{away.Count} starters are away."), 22f, Bad, 20f, 52f, inside, 40f, bold: true, least: Least);
        Lines(right, cup.NoPractice ? T($"You skip practice until {back:d MMMM}.")
            : missing.Count == 0 && unfit.Count > 0 ? T($"Practice has to wait. Not available: {who}.")
            : missing.Count == 0 ? T("Your stand-ins are ready for practice.")
            : free.Count < away.Count ? T($"Practice needs five players. You don't have enough stand-ins until {back:d MMMM}.")
            : T(missing.Count, $"Choose a stand-in, or skip practice until {back:d MMMM}.", $"Choose {missing.Count} stand-ins, or skip practice until {back:d MMMM}."),
            19f, White, 20f, 100f, inside, 60f).Rect.name = "Cup practice";
        Lines(right, T("Players who are away also miss individual training. Your starting five and wages stay the same."), 18f, Soft, 20f, 172f, inside, 60f);
        var start = NativeUi.Button(right, T("Start practice"), () => GamePages.Open("home"), ButtonColor.Green).Place(20f, 276f, 255f);
        start.Enabled = missing.Count == 0 && unfit.Count == 0;
        start.Rect.name = "Cup practice start";
        NativeUi.Button(right, cup.NoPractice ? T("Practise again") : T("Skip practice"), () => SkipPractice(!cup.NoPractice), ButtonColor.Yellow)
            .Place(295f, 276f, 255f).Rect.name = "Cup practice skip";
    }
}
