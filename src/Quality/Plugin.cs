using BepInEx;
using BepInEx.Unity.IL2CPP;
using QualityLib;

namespace Quality;

/// <summary>Stops routine prompts interrupting Continue and skip. Every option starts on "Ask me", the game's normal prompt.</summary>
[BepInPlugin(Id, "Quality", QualityLib.Plugin.Version)]
[BepInDependency(QualityLib.Plugin.Id)]
[BepInDependency(Iamgri.Id, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "eskimodev.quality";
    internal static BepInEx.Logging.ManualLogSource Logger = null!;

    public override void Load()
    {
        Logger = Log;
        var options = new Options(Config);
        options.AddPage();

        var tournaments = new Tournaments(Config);
        tournaments.AddPage();
        Invitations.Register(Id, tournaments.Answer);

        var cheats = new Cheats(Config);
        cheats.AddPage();
        DayAdvance.After(Id, cheats.KeepCondition);
        new PageKeys(Config).AddPage();

        Chats.Register(Id, options.Answer);
        Emails.Register(Id, options.Answer);
        Money.RegisterAllocation(Id, () => options.FundsTarget);
        SponsorGoals.Register(Id, () => options.ClaimSponsorGoals);
        DayAdvance.Before(Id, _ => options.FillTraining());
    }
}
