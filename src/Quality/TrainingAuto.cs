using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

public enum TrainerRule { FillEmpty, Weakest, BestForRole }
public enum MapRule { Selected, MyPicks, Lowest }
public enum ForecastStyle { Words, Numbers }

/// <summary>
/// The automatic training: its settings, and the run before each day is worked out. The settings of the trainers count for every career,
/// everything about players and maps is kept with the career. The page only reads and changes this.
/// </summary>
internal static class TrainingAuto
{
    internal sealed record Trainer(StaffRole Role, ConfigEntry<bool> On, ConfigEntry<TrainerRule> Rule);

    private const string Section = "Training", MapsKey = "Maps";

    internal static IReadOnlyList<Trainer> Trainers { get; private set; } = Array.Empty<Trainer>();
    internal static ConfigEntry<ForecastStyle> Forecast { get; private set; } = null!;

    /// <summary>The choice from before the Training page, for all three trainers at once.</summary>
    internal static ConfigEntry<TrainingChoice> Old { get; private set; } = null!;

    private static ConfigEntry<bool> _mapsStart = null!, _carriedOver = null!;
    private static ConfigEntry<MapRule> _ruleStart = null!; // Both only count until the player has touched the maps in a career.

    private static bool MapsOn => Notes.Kept.Value.Training.MapsOn ?? _mapsStart.Value;
    private static MapRule MapsRule => Notes.Kept.Value.Training.MapsRule ?? _ruleStart.Value;

    internal static void Bind(ConfigFile file)
    {
        Old = file.Bind("Skip day", "TrainingPlans", TrainingChoice.Off, "The choice for all trainers from before each had its own, under Training. It is taken over once, see PlansCarriedOver.");
        Trainers = Training.Roles.Select(role => new Trainer(role,
            file.Bind(Section, $"{role}Auto", false, $"Keeps the plans of the {role} up to date before each day, for both teams."),
            file.Bind(Section, $"{role}Rule", TrainerRule.FillEmpty, "How it picks. FillEmpty fills empty places, also in your own plans. Weakest and BestForRole also replace skills you chose yourself."))).ToList();
        _mapsStart = file.Bind(Section, "MapsAuto", false, "Chooses the maps to practise before each day, in careers where you haven't changed it on the Training page yet. After that each career keeps its own.");
        _ruleStart = file.Bind(Section, "MapsRule", MapRule.Selected, "How it chooses, for the same careers. Selected takes turns among the maps you tick, MyPicks prefers your picks, and Lowest leaves it to the game.");
        Forecast = file.Bind(Section, "Forecast", ForecastStyle.Words, "Shows what to expect of a skill in words or in exact numbers.");
        _carriedOver = file.Bind(Section, "PlansCarriedOver", false, "Whether TrainingPlans has been taken over to the settings of each trainer.");
        CarryOver();
        _carriedOver.Value = true;
    }

    /// <summary>Every setting here, for "Reset page".</summary>
    internal static ConfigEntryBase[] Settings => Trainers.SelectMany(t => new ConfigEntryBase[] { t.On, t.Rule }).Append(_mapsStart).Append(_ruleStart).Append(_carriedOver).Append(Old).ToArray();

    /// <summary>The rest of "Reset page": the maps' own answer in the open career. The ticks in the game and the selection stay.</summary>
    internal static void ResetMaps()
    {
        if (GlobalValues.DataTeam == null) return;
        var notes = Notes.Kept.Value.Training;
        (notes.MapsOn, notes.MapsRule) = (null, null);
        GameParts.Refresh();
    }

    /// <summary>Whether the player switched the maps on in the open career itself, so that the setting doesn't decide there.</summary>
    internal static bool MapsOnHere => GamePages.IsOpen && GlobalValues.DataTeam != null && Notes.Kept.Value.Training.MapsOn == true;

    /// <summary>Leaves the maps of the open career to the setting again. The rule stays.</summary>
    /// <param name="by">Which change did it, for <see cref="RestoreMaps"/>.</param>
    internal static void ClearMaps(string by)
    {
        var notes = Notes.Kept.Value.Training;
        (notes.MapsOn, notes.MapsOffBy) = (null, by);
    }

    /// <summary>Takes <see cref="ClearMaps"/> back. False if that change wasn't made in the open career, or none is open.</summary>
    internal static bool RestoreMaps(string by)
    {
        if (!GamePages.IsOpen || GlobalValues.DataTeam == null) return false;
        var notes = Notes.Kept.Value.Training;
        if (notes.MapsOffBy != by) return false;
        (notes.MapsOn, notes.MapsOffBy) = (true, null);
        return true;
    }

    private static void CarryOver()
    {
        // Off is what the new settings start with. After "Reset page" it must not switch off what was chosen since.
        if (_carriedOver.Value || Old.Value == TrainingChoice.Off) return;
        SetAll(Old.Value);
    }

    /// <summary>Gives all three trainers what the old choice stood for.</summary>
    internal static void SetAll(TrainingChoice choice)
    {
        Old.Value = choice;
        foreach (var trainer in Trainers)
        {
            trainer.On.Value = choice != TrainingChoice.Off;
            trainer.Rule.Value = choice switch { TrainingChoice.WeakestSkills => TrainerRule.Weakest, TrainingChoice.RoleSkills => TrainerRule.BestForRole, _ => TrainerRule.FillEmpty };
        }
        _carriedOver.Value = true;
    }

    /// <summary>Runs before each day is worked out, so that plans and maps count for that day. It can run twice on one date, if something stops the day.</summary>
    internal static void Run()
    {
        if (GlobalValues.DataTeam == null) return;
        // Each part alone, so that an error in one doesn't cost the others their day.
        Part("the trainers' plans", RunTrainers);
        Part("the maps", RunMaps);
        Part("the players' roles", TrainingAdvice.WatchPeople);
        Part("the weekly record", TrainingRecord.Write);

        static void Part(string what, Action run)
        {
            try { run(); }
            catch (Exception e) { Plugin.Logger.LogError($"Training, {what} failed today: {e}"); }
        }
    }

    private static void RunTrainers()
    {
        CarryOver();
        var outlooks = new Dictionary<string, TrainingOutlook>(); // One is enough for all three trainers.
        var plans = Trainers.Sum(trainer => RunTrainer(trainer, outlooks));
        if (plans > 0) Skips.Note(Plugin.Id, T(plans, "Set 1 training plan", $"Set {plans} training plans"));
    }

    private static int RunTrainer(Trainer trainer, Dictionary<string, TrainingOutlook> outlooks)
    {
        TrainingOutlook Outlook(DataPlayer player) => outlooks.TryGetValue(player.Id, out var known) ? known : outlooks[player.Id] = new(player);
        var note = NoteOf(trainer.Role);
        if (!trainer.On.Value) { note.Ran = null; return 0; }
        // While a trainer is away theirs waits. A plan would train nothing, and a player without one still trains alone.
        if (DataStaffs.GetMyStaffByRole(trainer.Role) is not { } staff || Training.AbsenceOf(staff) != null) return 0;
        var changed = trainer.Rule.Value == TrainerRule.BestForRole
            ? Training.Fill(staff, replace: true, TrainingAdvice.IsLocked, (player, now) => Outlook(player).PlanFor(trainer.Role, now))
            : Training.Fill(staff, replace: trainer.Rule.Value == TrainerRule.Weakest, TrainingAdvice.IsLocked);
        HasRun(note, changed);
        return changed;
    }

    /// <summary>The tick box of a trainer. Nothing changes before the next day that passes, and until then the page says so.</summary>
    internal static void SetOn(Trainer trainer, bool on)
    {
        NoteOf(trainer.Role).Ran = null;
        trainer.On.Value = on;
    }

    private static void HasRun(AutoNote note, int changed)
    {
        var today = Home.Today.Date;
        note.Ran = today;
        if (changed == 0) return;
        note.Count = note.Changed == today ? note.Count + changed : changed;
        note.Changed = today;
    }

    /// <summary>When this trainer's automatic last ran and what it changed.</summary>
    internal static AutoNote NoteOf(StaffRole role) => NoteOf($"{role}");

    /// <summary>The same for the maps.</summary>
    internal static AutoNote MapsNote => NoteOf(MapsKey);

    private static AutoNote NoteOf(string key)
    {
        var autos = Notes.Kept.Value.Training.Autos;
        return autos.TryGetValue(key, out var note) ? note : autos[key] = new();
    }

    // Maps

    private static void RunMaps()
    {
        var notes = Notes.Kept.Value.Training;
        if (!MapsOn)
        {
            MapsNote.Ran = null;
            notes.MapsPractised.Clear();
            return;
        }
        if (!MapPractice.CanChange) return;
        var before = notes.MapsPractised.Count > 0 ? notes.MapsPractised.ToList() : MapPractice.Practised.Select(m => $"{m}").ToList();
        if (RuleForMaps == MapRule.Lowest)
        {
            if (!MapPractice.IsAuto) MapPractice.ChooseAuto();
        }
        else if (NextMaps() is { Count: > 0 } next && (MapPractice.IsAuto || next.Count != MapPractice.Practised.Count || next.Except(MapPractice.Practised).Any())) MapPractice.Choose(next);
        notes.MapsPractised = MapPractice.Practised.Select(m => $"{m}").ToList();
        HasRun(MapsNote, notes.MapsPractised.Except(before).Count());
    }

    /// <summary>
    /// Whether the maps are chosen automatically, by one of our rules or by the game. The game does it whenever no map is ticked, also for
    /// players who never switched anything on, so the page shows that as Lowest maps.
    /// </summary>
    internal static bool MapsAreAuto => MapsOn || MapPractice.IsAuto;

    /// <summary>The rule for the maps as the page shows it. While every selected map is banned the game chooses, and the selection waits.</summary>
    internal static MapRule RuleForMaps => (MapsOn ? MapsRule == MapRule.Selected && SelectedMaps.Count == 0 : MapPractice.IsAuto) ? MapRule.Lowest : MapsRule;

    /// <summary>The maps that take part with the rule Selected maps, without bans. Until some have been selected, those ticked in the game.</summary>
    internal static List<MapType> SelectedMaps => SavedMaps.Where(m => !MapPractice.IsBan(m)).ToList();

    // With the banned ones, which stay selected for when their ban ends. Whatever saves the selection starts from this.
    private static List<MapType> SavedMaps
    {
        get
        {
            var maps = Notes.Kept.Value.Training.Maps.Where(m => Enum.TryParse<MapType>(m, out _)).Select(m => Enum.Parse<MapType>(m)).ToList();
            if (maps.Count == 0 && !MapPractice.IsAuto) maps = MapPractice.Practised.ToList();
            return maps;
        }
    }

    /// <summary>The maps that will be practised with the next day that passes.</summary>
    internal static List<MapType> NextMaps() => !MapsAreAuto ? MapPractice.Practised.ToList() : RuleForMaps switch
    {
        // A map that isn't played only takes a place that no selected map of the pool needs.
        MapRule.Selected => Lowest(SelectedMaps.Where(MapPractice.IsInPool)).Concat(Lowest(SelectedMaps.Where(m => !MapPractice.IsInPool(m)))).Take(MapPractice.MostMaps).ToList(),
        MapRule.MyPicks => PicksFirst(),
        _ => MapPractice.Pool.OrderBy(MapPractice.IsBan).ThenBy(MapPractice.LevelOf).ThenBy(m => (int)m).Take(MapPractice.MostMaps).ToList(),
    };

    /// <summary>A pick that is so far above the average that more practice changes nothing in a match. With the rule For my picks it rests.</summary>
    internal static bool Rests(MapType map) => OurPicks().Contains(map) && MapPractice.LevelOf(map) - MapPractice.Average >= MapPractice.MostAbove;

    private static List<MapType> Lowest(IEnumerable<MapType> maps) => maps.OrderBy(MapPractice.LevelOf).ThenBy(m => (int)m).Take(MapPractice.MostMaps).ToList();

    // Without permanent picks the first pick is the one map the club is likely to choose.
    private static List<MapType> OurPicks() => (MapPractice.Picks.Count > 0 ? MapPractice.Picks : MapPractice.FirstPick is { } first ? new[] { first } : Array.Empty<MapType>())
        .Where(m => MapPractice.IsInPool(m) && !MapPractice.IsBan(m)).ToList();

    private static List<MapType> PicksFirst()
    {
        var picks = OurPicks();
        return Lowest(picks.Where(m => !Rests(m))).Concat(Lowest(MapPractice.Pool.Where(m => !MapPractice.IsBan(m) && !picks.Contains(m)))).Take(MapPractice.MostMaps).ToList();
    }

    /// <summary>The tick box of the maps. Switching it off leaves today's maps ticked.</summary>
    internal static void SetMapsAuto(bool on)
    {
        if (!on && MapPractice.IsAuto) MapPractice.Choose(MapPractice.Practised);
        MapsNote.Ran = null;
        Notes.Kept.Value.Training.MapsOn = on;
    }

    /// <summary>The list of rules for the maps. It doesn't switch the maps on, but where the game was choosing already, the new rule takes over.</summary>
    internal static void SetMapsRule(MapRule rule)
    {
        var notes = Notes.Kept.Value.Training;
        if (rule == MapRule.Selected && SelectedMaps.Count == 0) SetSelected(SavedMaps.Union(NextMaps()));
        if (MapsAreAuto) notes.MapsOn = true;
        notes.MapsRule = rule;
    }

    /// <summary>
    /// A click on the tick of a map. With Selected maps it takes part or not. With the other two rules, today's maps become the selection first.
    /// Without Auto it is the game's own tick, where a fourth map takes the place of the first. False if the map can't be ticked.
    /// </summary>
    internal static bool ToggleMap(MapType map)
    {
        if (!MapPractice.CanChange || MapPractice.IsBan(map)) return false;
        if (!MapsAreAuto)
        {
            MapPractice.Toggle(map);
            return true;
        }
        var ticks = RuleForMaps == MapRule.Selected ? SavedMaps : NextMaps();
        if (MapsRule == MapRule.Selected) ticks = ticks.Union(SavedMaps.Where(MapPractice.IsBan)).ToList(); // The game may only be choosing because these are banned.
        if (!ticks.Remove(map)) ticks.Add(map);
        SetSelected(ticks);
        var notes = Notes.Kept.Value.Training;
        (notes.MapsOn, notes.MapsRule) = (true, ticks.Count > 0 ? MapRule.Selected : MapRule.Lowest); // With no map left the game chooses.
        return true;
    }

    private static void SetSelected(IEnumerable<MapType> maps) => Notes.Kept.Value.Training.Maps = maps.Select(m => $"{m}").ToList();
}
