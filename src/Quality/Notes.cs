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

    /// <summary>The players who have retired and get an email about their career, and the ids of those who had one.</summary>
    public List<CareerDue> CareersDue { get; set; } = new();
    public List<string> CareersSent { get; set; } = new();

    /// <summary>How many emails the last month with one had about big names, and that month.</summary>
    public int BigNames { get; set; }
    public DateTime BigNamesMonth { get; set; }

    /// <summary>The articles about players who have left the club, until they are sent once the day is over.</summary>
    public List<NewsArticle> FarewellsDue { get; set; } = new();

    /// <summary>What has happened at other clubs today, what was already told about whom, and the day of each article about them in the last week.</summary>
    public List<NewsStory> NewsDue { get; set; } = new();
    public List<NewsTold> NewsTold { get; set; } = new();
    public List<DateTime> NewsSent { get; set; } = new();

    /// <summary>How matches went at each win chance, by step of 10 percent from 0 to 9, and the first day that counts.</summary>
    public Dictionary<int, ChanceNote> Chances { get; set; } = new();
    public DateTime ChancesFrom { get; set; }

    /// <summary>The match the game last showed a win chance for, until it is counted, and that chance in percent.</summary>
    public string ShownMatch { get; set; } = "";
    public double ShownChance { get; set; }

    /// <summary>Who was in which academy or club at the last look, and the moves between the two.</summary>
    public SquadNotes Squads { get; set; } = new();

    /// <summary>The saved searches of the Scouting page.</summary>
    public List<SavedSearch> Searches { get; set; } = new();

    /// <summary>Locks, goals, maps and the weekly record of the Training page.</summary>
    public TrainingNotes Training { get; set; } = new();

    /// <summary>The map pool each scouting report was made from, the oldest first.</summary>
    public List<ScoutedPool> ScoutedPools { get; set; } = new();
}

/// <summary>Which email, and the names of the maps. No maps if it can't be told.</summary>
internal sealed class ScoutedPool
{
    public string Email { get; set; } = "";
    public List<string> Pool { get; set; } = new();
}
