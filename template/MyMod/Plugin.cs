using BepInEx;
using BepInEx.Unity.IL2CPP;
using QualityLib;

namespace MyMod;

// Change the id to something of your own, such as "yourname.modname". It names your settings file and shows up in the log.
[BepInPlugin(Id, "My mod", "1.0.0")]
[BepInDependency(QualityLib.Plugin.Id, QualityLib.Plugin.ThisOrNewer)] // The QualityLib you build with, or a newer one.
public partial class Plugin : BasePlugin
{
    private const string Id = "you.mymod";

    /// <summary>Kept with each career.</summary>
    private sealed class Notes
    {
        public int Wins { get; set; }
    }

    private static readonly CareerData<Notes> Saved = new(Id);

    private static bool WeWon(string first, string second, int firstScore, int secondScore) =>
        (firstScore > secondScore ? first : second) == GlobalValues.TeamId;

    // Without WinTest.cs the compiler leaves out this call.
    static partial void RegisterTests();

    public override void Load()
    {
        var cheer = Config.Bind("Options", "CheerWins", true, "Show a message when we win.");

        ModMenu.Page(Id, "My mod")
            .Note("A starting point for your own mod.")
            .Toggle("Cheer wins", cheer, "Shows a message in the corner when the main team wins.");

        GameEvents.MatchFinished += match =>
        {
            if (!WeWon(match.Team1Id, match.Team2Id, match.Team1Score, match.Team2Score)) return;
            Saved.Value.Wins++;
            if (cheer.Value) Messages.Show($"We won! That makes {Saved.Value.Wins}.");
        };

        RegisterTests();
        Log.LogInfo("My mod is ready.");
    }
}
