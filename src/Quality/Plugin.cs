using BepInEx;
using BepInEx.Unity.IL2CPP;
using QualityLib;

namespace Quality;

/// <summary>Stops routine prompts interrupting Continue and skip. Every option starts on "Ask me", the game's normal prompt.</summary>
[BepInPlugin(Id, "Quality", QualityLib.Plugin.Version)]
[BepInDependency(QualityLib.Plugin.Id)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "eskimodev.quality";

    public override void Load()
    {
        var options = new Options(Config);
        options.AddPage();

        var tournaments = new Tournaments(Config);
        tournaments.AddPage();
        Invitations.Register(Id, tournaments.Answer);

        new Cheats(Config).AddPage();
        new PageKeys(Config).AddPage();

        Chats.Register(Id, options.Answer);
        Emails.Register(Id, options.Answer);
        Money.RegisterAllocation(Id, () => options.FundsTarget);
        SponsorGoals.Register(Id, () => options.ClaimSponsorGoals);
    }
}
