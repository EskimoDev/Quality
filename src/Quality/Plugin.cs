using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using QualityLib;

[assembly: InternalsVisibleTo("QualityLib.TestTools")]

namespace Quality;

/// <summary>Stops routine prompts interrupting Continue and skip. Every option starts on "Ask me", the game's normal prompt.</summary>
[BepInPlugin(Id, "Quality", QualityLib.Plugin.Version)]
[BepInDependency(QualityLib.Plugin.Id, QualityLib.Plugin.ThisOrNewer)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "eskimodev.quality";
    internal static BepInEx.Logging.ManualLogSource Logger = null!;

    public override void Load()
    {
        Logger = Log;
        // Not the same as an unanswered message: 0.14.5 could be played for weeks without pressing one of its buttons.
        var isNew = !File.Exists(Config.ConfigFilePath);
        var answered = Welcome.BindAnswered(Config); // Before any other setting.
        Cheats? cheats = null;
        _ = new Modes(Config, () => cheats?.RefreshPoints()); // Before the other pages, so that it is the first in the list.
        TrainingAuto.Bind(Config);
        var options = new Options(Config);
        options.AddPage(new Welcome(answered, Welcome.BindPlusSeen(Config), options).AddRow);
        new ScoutWishes(Config).AddRows();
        new StopSkip(Config).AddRows();
        new Summary(Config).AddRows();

        var tournaments = new Tournaments(Config);
        tournaments.AddPage();
        Invitations.Register(Id, tournaments.Answer);

        ShopShortcuts.AddPage(Config);
        cheats = new Cheats(Config);
        cheats.AddPage();
        DayAdvance.After(Id, cheats.KeepCondition);
        new PageKeys(Config).AddPage();
        new Faster(Config).AddPage();
        StagedStickers.Attach();
        StagedTrophies.Attach();

        var history = new ErsHistory(Config);
        var team = new TeamPage(Config); // After the history, so that its button comes second.
        new Home(Config, history, isNew).AddPage();
        var career = new PlayerCareer(Config);
        International.Attach(); // Both buttons follow Tournaments, in registration order.
        var hall = new HallOfFame(Config, career);
        new Mail(Config, hall).AddPage();
        ContractWindow.Add(Config);
        new DealPage(Config).AddRow();

        var preview = Config.Bind("Ratings", "PointsPreview", true, "Shows what a match would do to your place in the ranking.");
        var rating = Config.Bind("Ratings", "HltvStyle", true, "Shows a rating closer to HLTV's on the game's pages.");
        Ratings.OnGamePages = rating.Value;
        rating.SettingChanged += (_, _) => Ratings.OnGamePages = rating.Value;
        var value = Config.Bind("Ratings", "MarketValue", true, "Shows a player's market value on the Attributes tab and on the Career page.");
        MarketValue.OnPlayerPages = value.Value;
        value.SettingChanged += (_, _) => MarketValue.OnPlayerPages = value.Value;
        ModMenu.Page(Id, "Quality").SubPage(T("Ratings"))
            .Header(T("Players"))
            .Toggle(T("Rating closer to HLTV's"), rating, T("On Squad instead of KDA, on player, match and statistics pages, and for MVPs and the yearly top 20. Morale and prices keep using the game's own rating."));
        career.AddRow();
        ModMenu.Page(Id, "Quality").SubPage(T("Ratings"))
            .Toggle(T("Market value on player pages"), value, T("The price from the Transfer tab, also on the Attributes tab and at the top of Career. It is a question mark if your scout can't judge the player."));
        hall.AddRow();
        new StatisticsPage(Config, team).AddRow();
        new PlayerStatisticsTab(Config).AddRow();
        new TrainingPage(Config).AddRow();
        new SquadPage(Config).AddRow();
        new TransfersPage(Config).AddRow();
        new ScoutingPage(Config).AddRow();
        new TournamentsPage(Config).AddRow();
        ModMenu.Page(Id, "Quality").SubPage(T("Ratings"))
            .Header(T("World ranking"))
            .Toggle(T("Points before a match"), preview, T("Shows what a win or a loss would do to your points and place, in the window before a match."));
        MatchPanels.Add(Id, () => preview.Value && !CupLive.IsPreview, DrawPreview);
        HeadToHead.Add(Config);
        history.AddRow();
        team.AddRow();
        new MatchReport(Config).AddRows();
        new TacticResults(Config).AddRow();

        var style = Config.Bind("Look", "Style", MenuStyle.EM26, "How Quality's menu, messages and buttons look.");
        Look.Style = style.Value;
        style.SettingChanged += (_, _) => Look.Style = style.Value;
        ModMenu.Page(Id, "Quality").SubPage(T("Look"))
            .EnumChoice(T("Style"), style, s => s == MenuStyle.System ? T("System") : $"{s}", T("EM26 looks like the game. System is plain and calm. Every mod that uses Quality's menu follows it."));
        var sections = Config.Bind("Look", "MenuSections", true, "Shows a name above each group of buttons on the left of the game's pages.");
        ModMenu.Page(Id, "Quality").SubPage(T("Look"))
            .Toggle(T("Names in the left menu"), sections, T("A name above each group of buttons on the left, such as Team and Market. The buttons get a little lower to make room."));
        MenuSections.Name(Id, () => sections.Value, ("squad", Mark("Team")), ("scouting", Mark("Market")), ("tournaments", Mark("Competition")), ("basecamp", Mark("Facilities")), ("sponsors", Mark("Business")));
        sections.SettingChanged += (_, _) => MenuSections.Refresh();

        Chats.Register(Id, options.Answer);
        Offers.Register(Id, options.Answer);
        Emails.Register(Id, options.Answer);
        ContinueTooltip.Register(Id, options.LeftForMoney);
        Money.RegisterAllocation(Id, () => options.FundsTarget);
        SponsorGoals.Register(Id, () => options.ClaimSponsorGoals);
        DayAdvance.Before(Id, _ => TrainingAuto.Run());

        FixChoices();
        Config.ConfigReloaded += (_, _) => FixChoices();
        QualityPlus.Load(Config);
        ClubMoveNotes.Attach();
        Jobs.Attach(Config);
        SquadMoves.Watch(); // After everything that can move a player at the start or end of a day.
        OptionTable.Build(Config);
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
        panel.Table(new(T("World ranking")), new(T("Points"), 90f, Right: true), new(T("Place"), 90f, Right: true));
        Row(T("If you win"), preview.Win);
        Row(T("If you lose"), preview.Loss);

        void Row(string label, Outlook after) => panel.Row(new Cell[]
        {
            label, new(T($"{after.Change:+#,0;-#,0;0}"), after.Change > 0 ? Tone.Good : Tone.Bad),
            new($"#{after.Place}", after.Place < place ? Tone.Good : after.Place > place ? Tone.Bad : Tone.Normal),
        });
    }
}
