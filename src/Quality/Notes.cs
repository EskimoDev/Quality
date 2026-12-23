using System;
using System.Collections.Generic;
using QualityLib;

namespace Quality;

/// <summary>What Quality keeps with each career. A mod has one file there, so everything goes in this class.</summary>
internal sealed class Notes
{
    internal static readonly CareerData<Notes> Kept = new(Plugin.Id);

    /// <summary>The reasons that have stopped a skip in this career and aren't settled yet.</summary>
    public List<string> Told { get; set; } = new();

    /// <summary>What is known about each saved player, by id, and the day of the last look.</summary>
    public Dictionary<string, List<string>> SavedPlayers { get; set; } = new();
    public DateTime SavedPlayersSeen { get; set; }
}
