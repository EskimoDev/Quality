using System;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>The matches of one step of 10 percent.</summary>
internal sealed class ChanceNote
{
    public int Played { get; set; }
    public int Won { get; set; }

    /// <summary>The chances added up, which is how many wins to expect.</summary>
    public double Expected { get; set; }
}

/// <summary>
/// How often the main team really wins at each win chance the game showed. It only reads the game, and counts whether the report is on or
/// not, so that it can say from which day it is complete.
/// </summary>
internal static class WinRecord
{
    private const int Enough = 10;

    internal static void Start()
    {
        // Draws nothing. It is here because the game works out the chance when it opens this window.
        MatchPanels.Add(Plugin.Id, () => true, (match, _) => Remember(match));
        GameEvents.MatchFinished += Count;
        GameEvents.CareerOpened += () =>
        {
            var notes = Notes.Kept.Value;
            if (notes.ChancesFrom == default) notes.ChancesFrom = Home.Today.Date;
            // The game saves a result before mods hear of it, so the last one may still have to be counted.
            if (notes.ShownMatch != "" && MatchStorage.Get(notes.ShownMatch) is { IsMatchOver: true } match) Count(match);
        };
    }

    private static void Remember(DataMatch match)
    {
        var notes = Notes.Kept.Value;
        notes.ShownMatch = "";
        var first = match.Team1Id == GlobalValues.TeamId;
        if (!first && match.Team2Id != GlobalValues.TeamId || !Counts(match)) return;
        var chance = PopupCreator.Instance._debugMatch._team1SeriesChance;
        // Rounded, or 70% can end up just below its step.
        (notes.ShownMatch, notes.ShownChance) = (match.Id, Math.Round((first ? chance : 1.0 - chance) * 100, 1));
    }

    private static void Count(DataMatch match)
    {
        var notes = Notes.Kept.Value;
        if (notes.ShownMatch == "" || match.Id != notes.ShownMatch) return;
        notes.ShownMatch = "";
        if (!Counts(match)) return;
        var step = Math.Clamp((int)(notes.ShownChance / 10), 0, 9);
        if (!notes.Chances.TryGetValue(step, out var note)) notes.Chances[step] = note = new();
        note.Played++;
        if (match.WinnerId == GlobalValues.TeamId) note.Won++;
        note.Expected += notes.ShownChance / 100;
    }

    /// <summary>Not a scrim or a walkover, and nothing but the game decides it.</summary>
    private static bool Counts(DataMatch match) => match.Type != TypeMatch.TRAINING && !match.ByTechicalIssue && !Matches.ResultIsChanged(match);

    internal static void Draw(Panel panel)
    {
        var notes = Notes.Kept.Value;
        var all = notes.Chances.Values;
        var played = all.Sum(n => n.Played);
        if (played < Enough)
        {
            panel.Note(T($"{played} of the {Enough} matches needed to compare the game's win chance with your results have been counted since {notes.ChancesFrom:d MMMM yyyy}."));
            return;
        }
        panel.Note(T($"Your main team's matches since {notes.ChancesFrom:d MMMM yyyy}. Expected is how many wins the game's chances add up to. A few matches can be far off by luck alone."));
        panel.Table(new(T("Win chance"), 220f), new(T("Matches"), 230f, Right: true), new(T("Won"), 230f, Right: true), new(T("Expected"), Right: true));
        foreach (var (step, note) in notes.Chances.OrderBy(n => n.Key)) Row(T($"{step * 10}% to {step * 10 + 10}%"), note.Played, note.Won, note.Expected);
        Row(T("All"), played, all.Sum(n => n.Won), all.Sum(n => n.Expected));

        void Row(string chance, int matches, int won, double expected) => panel.Row(new Cell[] { chance, $"{matches}", $"{won}", T($"{expected:0.0}") });
    }
}
