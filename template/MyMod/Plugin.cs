using BepInEx;
using BepInEx.Unity.IL2CPP;
using QualityLib;

namespace MyMod;

// Change the id to something of your own, such as "yourname.modname". It names your settings file and shows up in the log.
[BepInPlugin(Id, "My mod", "1.0.0")]
[BepInDependency(QualityLib.Plugin.Id)]
public class Plugin : BasePlugin
{
    private const string Id = "you.mymod";

    /// <summary>Kept with each career.</summary>
    private sealed class Notes
    {
        public int Wins { get; set; }
    }

    private static readonly CareerData<Notes> Saved = new(Id);

    public override void Load()
    {
        var cheer = Config.Bind("Options", "CheerWins", true, "Show a message when we win.");

        ModMenu.Page(Id, "My mod")
            .Note("A starting point for your own mod.")
            .Toggle("Cheer wins", cheer, "Shows a message in the corner when the main team wins.");

        GameEvents.MatchFinished += match =>
        {
            var weAreFirst = match.Team1Id == GlobalValues.TeamId;
            if (!weAreFirst && match.Team2Id != GlobalValues.TeamId) return; // Someone else's match.
            if (match.Team1Score > match.Team2Score != weAreFirst) return;
            Saved.Value.Wins++;
            if (cheer.Value) Messages.Show($"We won! That makes {Saved.Value.Wins}.");
        };

        Log.LogInfo("My mod is ready.");
    }
}
