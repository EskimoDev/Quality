using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>What a player's plans should lead to.</summary>
public enum TrainingGoal { BestForRole, AllRound, LongCareer, Hold }

/// <summary>What the Training page keeps with each career. Players are kept by id, skills and maps by the game's name for them.</summary>
internal sealed class TrainingNotes
{
    /// <summary>Players whose plans only change by hand.</summary>
    public List<string> Locked { get; set; } = new();

    /// <summary>The goals that aren't the usual one.</summary>
    public Dictionary<string, TrainingGoal> Goals { get; set; } = new();

    /// <summary>Whether the maps are chosen automatically in this career, and how. Null until the player has touched it here.</summary>
    public bool? MapsOn { get; set; }
    public MapRule? MapsRule { get; set; }

    /// <summary>The mode that switched the maps off here, so that its Undo can switch them on again. Null if none did.</summary>
    public string? MapsOffBy { get; set; }

    /// <summary>The maps that take part with the rule Selected maps. The game itself only has room for three.</summary>
    public List<string> Maps { get; set; } = new();

    /// <summary>The maps of the last automatic run, to tell what the next one changes.</summary>
    public List<string> MapsPractised { get; set; } = new();

    /// <summary>What was waved away, by player and trainer, with the situation it was about.</summary>
    public Dictionary<string, string> Waved { get; set; } = new();

    /// <summary>The plans from before the last APPLY.</summary>
    public List<PlanNote> Undo { get; set; } = new();

    /// <summary>The day of that APPLY. Null if there is nothing to take back.</summary>
    public DateTime? Applied { get; set; }

    /// <summary>What each automatic did last, by the trainer's job or "Maps".</summary>
    public Dictionary<string, AutoNote> Autos { get; set; } = new();

    /// <summary>The role each player had on the last day, to notice a new one.</summary>
    public Dictionary<string, RoleNote> Roles { get; set; } = new();

    /// <summary>The skills of each player, once a week, oldest first.</summary>
    public Dictionary<string, List<WeekNote>> Weeks { get; set; } = new();
}

internal sealed class PlanNote
{
    public string Player { get; set; } = "";
    public string Trainer { get; set; } = "";
    public List<string> Skills { get; set; } = new();

    /// <summary>What APPLY put in their place. UNDO leaves a plan alone that isn't this any more.</summary>
    public List<string> Applied { get; set; } = new();
}

internal sealed class AutoNote
{
    /// <summary>The last day it ran. Null while it is off, and until it has run once.</summary>
    public DateTime? Ran { get; set; }

    /// <summary>The last day it changed something, and how many plans or maps.</summary>
    public DateTime? Changed { get; set; }
    public int Count { get; set; }
}

internal sealed class RoleNote
{
    public string Role { get; set; } = "";

    /// <summary>The day the role was new. Null if the player has had it for as long as anyone looked.</summary>
    public DateTime? Since { get; set; }
}

internal sealed class WeekNote
{
    public DateTime Day { get; set; }

    /// <summary>One text such as "Rifle 14.213;Awp 8.02", because a year of these for a whole squad would be a long file otherwise.</summary>
    public string Skills { get; set; } = "";
}

/// <summary>The weekly record behind "What training brought". The game's own history has invented months.</summary>
internal static class TrainingRecord
{
    private const int Most = 53, Days = 7;

    /// <summary>Adds a note for everyone whose last one is a week old, and forgets players who have left. Players out on loan are kept.</summary>
    internal static void Write()
    {
        var weeks = Notes.Kept.Value.Training.Weeks;
        var today = Home.Today.Date;
        var ours = new HashSet<string>();
        foreach (var player in GlobalValues.DataTeam.GetAllPlayersAndAcademy().Snapshot())
        {
            if (player?.Attributes == null || !ours.Add(player.Id)) continue;
            if (!weeks.TryGetValue(player.Id, out var notes)) weeks[player.Id] = notes = new();
            if (notes.Count > 0 && (today - notes[^1].Day).Days < Days) continue;
            var skills = Training.Roles.SelectMany(role => Training.SkillsFor(role)).Select(s => FormattableString.Invariant($"{s} {player.Attributes.GetValue(s):0.###}"));
            notes.Add(new() { Day = today, Skills = string.Join(";", skills) });
            if (notes.Count > Most) notes.RemoveRange(0, notes.Count - Most);
        }
        foreach (var id in weeks.Keys.Where(id => !ours.Contains(id)).ToList())
            if (DataPlayers.Get(id) is not { } player || !ContractEngine.IsOnLoan(player)) weeks.Remove(id);
    }

    /// <summary>The first day on record for a player. Null before the first day has passed.</summary>
    internal static DateTime? Since(DataPlayer player) => NotesOf(player) is { Count: > 0 } notes ? notes[0].Day : null;

    /// <summary>A player's skills on each day of the record, oldest first.</summary>
    internal static List<(DateTime Day, Dictionary<AttributeType, double> Skills)> Of(DataPlayer player) =>
        NotesOf(player)?.Select(n => (n.Day, Read(n.Skills))).ToList() ?? new();

    /// <summary>How much each skill has changed since the note closest to that many weeks ago, or since the first one. Empty without a record.</summary>
    internal static Dictionary<AttributeType, double> Brought(DataPlayer player, int weeks) =>
        Start(player, weeks) is { } start ? start.Skills.ToDictionary(s => s.Key, s => player.Attributes.GetValue(s.Key) - s.Value) : new();

    /// <summary>The note closest to that many weeks ago, or the first one. Null without a record.</summary>
    internal static (DateTime Day, Dictionary<AttributeType, double> Skills)? Start(DataPlayer player, int weeks)
    {
        if (NotesOf(player) is not { Count: > 0 } notes) return null;
        var from = Home.Today.Date.AddDays(-Days * weeks);
        var start = notes.MinBy(n => Math.Abs((n.Day - from).Days))!;
        return (start.Day, Read(start.Skills));
    }

    private static List<WeekNote>? NotesOf(DataPlayer player) => Notes.Kept.Value.Training.Weeks.GetValueOrDefault(player.Id);

    private static Dictionary<AttributeType, double> Read(string text)
    {
        var skills = new Dictionary<AttributeType, double>();
        foreach (var part in text.Split(';'))
            if (part.Split(' ') is { Length: 2 } words && Enum.TryParse<AttributeType>(words[0], out var skill) && double.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                skills[skill] = value;
        return skills;
    }
}
