using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using QualityLib;

namespace ExampleMod;

/// <summary>
/// A small working mod: gives holidays automatically, can stop a skip on the first of the month, counts wins in each career, and has a page
/// of the game's own parts in <see cref="PlayerFinder"/>.
/// </summary>
[BepInPlugin(Id, "Example mod", "1.0.0")]
[BepInDependency(QualityLib.Plugin.Id, QualityLib.Plugin.ThisOrNewer)]
public class Plugin : BasePlugin
{
    private const string Id = "example.mod";

    /// <summary>Saved with each career.</summary>
    private sealed class Notes
    {
        public int Wins { get; set; }
    }

    private static readonly CareerData<Notes> Saved = new(Id);

    public override void Load()
    {
        var holidays = Config.Bind("Options", "GiveHolidays", false, "Say yes to holiday requests.");
        var stop = Config.Bind("Options", "StopMonthly", false, "Stop a skip on the first of each month.");

        ModMenu.Page(Id, "Example mod")
            .Note("Shows how a mod uses QualityLib.")
            .Toggle("Give holidays", holidays, "Says yes when someone asks for a holiday.")
            .Toggle("Stop each month", stop, "Ends a skip on the first of the month.");

        Chats.Register(Id, chat => holidays.Value && chat.Subject == DialogSubject.vacation ? ChatReply.Yes : ChatReply.Leave);

        GameEvents.MatchFinished += match =>
        {
            var weAreFirst = match.Team1Id == GlobalValues.TeamId;
            if (!weAreFirst && match.Team2Id != GlobalValues.TeamId) return;
            if (match.Team1Score > match.Team2Score == weAreFirst) Log.LogInfo($"Wins with this mod: {++Saved.Value.Wins}");
        };

        _ = new PlayerFinder(Id);

        var stoppedOn = 0;
        GameEvents.CareerOpened += () => stoppedOn = 0;
        DayAdvance.Before(Id, day =>
        {
            var today = GlobalValues.CurrentDate;
            if (!stop.Value || today.Day != 1 || stoppedOn == today.Month) return;
            stoppedOn = today.Month; // Only once, so pressing Continue again moves on.
            day.Stop();
        });
    }
}
