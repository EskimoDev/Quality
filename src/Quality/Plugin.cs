using System.Linq;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using QualityLib;

namespace Quality;

/// <summary>Stops routine prompts interrupting Continue and skip. Every option starts on "Ask me", the game's normal prompt.</summary>
[BepInPlugin(Id, "Quality", QualityLib.Plugin.Version)]
[BepInDependency(QualityLib.Plugin.Id, QualityLib.Plugin.ThisOrNewer)]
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
        new ScoutWishes(Config).AddRows();
        new StopSkip(Config).AddRows();
        new Summary(Config).AddRows();

        var tournaments = new Tournaments(Config);
        tournaments.AddPage();
        Invitations.Register(Id, tournaments.Answer);

        var cheats = new Cheats(Config);
        cheats.AddPage();
        DayAdvance.After(Id, cheats.KeepCondition);
        new PageKeys(Config).AddPage();
        new Faster(Config).AddPage();

        var history = new ErsHistory(Config);
        var team = new TeamPage(Config); // After the history, so that its button comes second.
        new Home(Config, history).AddPage();
        var career = new PlayerCareer(Config);
        var hall = new HallOfFame(Config, career);
        new Mail(Config, hall).AddPage();
        ContractWindow.Add();

        var preview = Config.Bind("Ratings", "PointsPreview", true, "Shows what a match would do to your place in the ranking.");
        var rating = Config.Bind("Ratings", "HltvStyle", true, "Shows a rating closer to HLTV's on the game's pages.");
        void ShowRating() => Ratings.OnGamePages = rating.Value && !Iamgri.IsHere;
        ShowRating();
        rating.SettingChanged += (_, _) => ShowRating();
        ModMenu.Page(Id, "Quality").SubPage("Ratings")
            .Header("Players")
            .Toggle("Rating closer to HLTV's", rating, "On Squad instead of KDA, on player, match and statistics pages, and for MVPs and the yearly top 20. Morale and prices keep using the game's own rating.")
            .OffNote("a rating");
        career.AddRow();
        hall.AddRow();
        ModMenu.Page(Id, "Quality").SubPage("Ratings")
            .Header("World ranking")
            .Toggle("Points before a match", preview, "Shows what a win or a loss would do to your points and place, in the window before a match.");
        MatchPanels.Add(Id, () => preview.Value, DrawPreview);
        history.AddRow();
        team.AddRow();
        new MatchReport(Config).AddRows();
        new TacticResults(Config).AddRow();

        var style = Config.Bind("Look", "Style", MenuStyle.EM26, "How Quality's menu, messages and buttons look.");
        Look.Style = style.Value;
        style.SettingChanged += (_, _) => Look.Style = style.Value;
        ModMenu.Page(Id, "Quality").SubPage("Look")
            .EnumChoice("Style", style, null, "EM26 looks like the game. System is plain and calm. Every mod that uses Quality's menu follows it.");

        Chats.Register(Id, options.Answer);
        Offers.Register(Id, options.Answer);
        Emails.Register(Id, options.Answer);
        Money.RegisterAllocation(Id, () => options.FundsTarget);
        SponsorGoals.Register(Id, () => options.ClaimSponsorGoals);
        DayAdvance.Before(Id, _ => options.FillTraining());

        FixChoices();
        Config.ConfigReloaded += (_, _) => FixChoices();
    }

    /// <summary>The loader takes any number for a choice, such as 99, when it is typed into the settings file. Nobody knows what that means, so it goes back to normal.</summary>
    private void FixChoices()
    {
        foreach (var setting in Config.Select(s => s.Value).ToList())
        {
            if (!setting.SettingType.IsEnum || System.Enum.IsDefined(setting.SettingType, setting.BoxedValue)) continue;
            Log.LogWarning($"{setting.BoxedValue} is not a choice for {setting.Definition}, so it is back to {setting.DefaultValue}.");
            setting.BoxedValue = setting.DefaultValue;
        }
    }

    private static void DrawPreview(DataMatch match, Panel panel)
    {
        var team = DataTeam.IsOwnedByUser(match.Team1Id) ? match.Team1 : match.Team2;
        if (Rankings.Preview(match, team) is not { } preview) return;
        var place = DataTeams.GetERSPlace(team);
        panel.Table(new("World ranking"), new("Points", 90f, Right: true), new("Place", 90f, Right: true));
        Row("If you win", preview.Win);
        Row("If you lose", preview.Loss);

        void Row(string label, Outlook after) => panel.Row(new Cell[]
        {
            label, new($"{after.Change:+#,0;-#,0;0}", after.Change > 0 ? Tone.Good : Tone.Bad),
            new($"#{after.Place}", after.Place < place ? Tone.Good : after.Place > place ? Tone.Bad : Tone.Normal),
        });
    }
}
