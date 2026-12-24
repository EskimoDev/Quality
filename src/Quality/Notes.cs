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

    /// <summary>How each loan has gone, by the player's id, and the day of the last look.</summary>
    public Dictionary<string, LoanNote> Loans { get; set; } = new();
    public DateTime LoansSeen { get; set; }

    /// <summary>The loans an email has said there is no seat for, until there is one.</summary>
    public List<string> LoanSeats { get; set; } = new();

    /// <summary>The tournaments that have ended and get an email about their MVP once the day is over.</summary>
    public List<string> MvpsDue { get; set; } = new();

    /// <summary>How matches went at each win chance, by step of 10 percent from 0 to 9, and the first day that counts.</summary>
    public Dictionary<int, ChanceNote> Chances { get; set; } = new();
    public DateTime ChancesFrom { get; set; }

    /// <summary>The match the game last showed a win chance for, until it is counted, and that chance in percent.</summary>
    public string ShownMatch { get; set; } = "";
    public double ShownChance { get; set; }
}
