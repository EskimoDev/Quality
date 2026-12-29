using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>What Quality has seen of who is in an academy and its club, kept with the career.</summary>
internal sealed class SquadNotes
{
    /// <summary>Moves have been noted without a break from this day on.</summary>
    public DateTime Since { get; set; }
    public DateTime Looked { get; set; }

    /// <summary>The team of each player at the last look, by player id.</summary>
    public Dictionary<string, string> Where { get; set; } = new();
    public List<SquadMove> Moves { get; set; } = new();
}

/// <summary>A move between a club and its academy, on the day Quality saw it.</summary>
internal sealed record SquadMove(DateTime Day, string Player, string From, string To);

/// <summary>The game doesn't note a move between a club and its academy, so Quality compares who is where with the last time it looked.</summary>
internal static class SquadMoves
{
    internal static void Watch()
    {
        DayAdvance.Before(Plugin.Id, _ => Look()); // The day of the player's own moves.
        DayAdvance.After(Plugin.Id, Look); // The game's moves.
        GameEvents.CareerOpened += Look;
    }

    internal static void Look()
    {
        if (!GameEvents.IsCareerOpen) return;
        try { Compare(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not note the moves between teams and academies: {e}"); }
    }

    private static void Compare()
    {
        var where = new Dictionary<string, string>();
        var clubs = new Dictionary<string, string>(); // The club of each team looked at.
        foreach (var team in DataTeams.List.Cast<Il2CppSystem.Collections.Generic.List<DataTeam>>().Snapshot())
        {
            if (!team.IsAcademy || DataTeam.ResolveOwningClub(team) is not { } club || club.Id == team.Id) continue;
            Add(team, club.Id);
            Add(club, club.Id);
        }
        // Without an academy too, so that the first move into a new one is seen.
        if (GlobalValues.DataTeam is { } mine) Add(mine, mine.Id);

        var (notes, today) = (Notes.Kept.Value.Squads, Home.Today.Date);
        if (notes.Looked == today || notes.Looked == today.AddDays(-1))
        {
            foreach (var (player, team) in where)
            {
                notes.Where.TryGetValue(player, out var before);
                if (before == team) continue;
                var from = SignedTo(player, notes, today) ?? before;
                if (from == null || from == team || !clubs.TryGetValue(from, out var club) || club != clubs[team]) continue;
                // There and back on one day is no move.
                if (notes.Moves.RemoveAll(m => m.Player == player && m.Day == today && m.From == team && m.To == from) == 0) notes.Moves.Add(new(today, player, from, team));
            }
        }
        else // Too long ago to say when anyone moved.
        {
            notes.Since = today;
            notes.Moves.RemoveAll(m => m.Day > today);
        }
        (notes.Where, notes.Looked) = (where, today);

        void Add(DataTeam team, string club)
        {
            clubs[team.Id] = club;
            foreach (var player in team.FullSquad.Snapshot()) where[player] = team.Id;
        }
    }

    /// <summary>Where a contract move since the last look has put someone, or null without one.</summary>
    private static string? SignedTo(string id, SquadNotes notes, DateTime today)
    {
        if (DataPlayers.Get(id) is not { } player) return null;
        var parts = Roster.Parts(player, new DateTime(GlobalValues.StartGameDate.Ticks).Date, today);
        var last = parts[^1];
        // With a move noted on its day or later, the contract move was seen back then.
        return parts.Count > 1 && last.From >= notes.Looked && !notes.Moves.Any(m => m.Player == id && m.Day >= last.From) ? last.Begin : null;
    }
}
