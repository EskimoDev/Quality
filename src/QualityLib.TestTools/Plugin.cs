using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Task = Il2CppSystem.Threading.Tasks.Task;

namespace QualityLib.TestTools;

/// <summary>
/// For mod authors, in a separate copy of the game. Runs commands and tests from BepInEx/test-commands.txt without mouse or keyboard,
/// and keeps that copy's saves in its own TestSaves folder. Do not install it in the game you play.
/// </summary>
[BepInPlugin(Id, "QualityLib.TestTools", QualityLib.Plugin.Version)]
[BepInDependency(QualityLib.Plugin.Id, QualityLib.Plugin.Version)] // Exactly this one: the tools use parts of the library that aren't public.
[BepInDependency(SeparateSaves.Id)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "eskimodev.qualitylib.testtools";
    internal static ManualLogSource Logger = null!;

    public override void Load()
    {
        Logger = Log;
        if (!SeparateSaves.AreSeparate) return; // The game is already closing.
        BuiltInCommands.Register();
        NativeCommands.Register();
        CheatCommands.Register();
        ShopTests.Register();
        ShopOffTests.Register();
        StatsCommands.Register();
        ClubMoveCommands.Register();
        RosterSaleCommands.Register();
        TrainingFacts.Register();
        if (Config.Bind("Test tools", "ShowDemoPage", true, "Adds a page with one of every menu control. Turn it off for pictures of the menu.").Value) DemoPage.Add(Config);
        Errors.Watch();
        QualityTests.Register();
        SkipPromptTests.Register();
        SkipRequestTests.Register();
        ContinueTooltipTests.Register();
        TrainingRoleTests.Register();
        TrainingPageTests.Register();
        TrainingTabsTests.Register();
        TrainingMapsTests.Register();
        ReviewTests.Register();
        EventTests.Register();
        ModApiTests.Register();
        StatsTests.Register();
        StatisticsTests.Register();
        StatisticsArchiveTests.Register();
        SquadTests.Register();
        SquadPageTests.Register();
        TransfersPageTests.Register();
        ScoutingPageTests.Register();
        ScoutingReasonTests.Register();
        TournamentsPageTests.Register();
        ContractRenewalTests.Register();
        ContractWindowTests.Register();
        OfferWindowTests.Register();
        ContractPageTests.Register();
        DealPageTests.Register();
        MarketValueTests.Register();
        TextFieldTabTests.Register();
        ContractEmailTests.Register();
        MailTests.Register();
        MailPageTests.Register();
        SavedPlayersTests.Register();
        LibraryTests.Register();
        InterfaceTests.Register();
        MessageTests.Register();
        ListTests.Register();
        PictureTests.Register();
        PictureReviewTests.Register();
        MatchReportTests.Register();
        WinChanceTests.Register();
        WinRecordTests.Register();
        ChartTests.Register();
        ModOrderTests.Register();
        CareerEventTests.Register();
        ClubMoveTests.Register();
        ClubMoveSponsorTests.Register();
        JobsTests.Register();
        JobsRoundTests.Register();
        ClubChangeTests.Register();
        ClubSaveTests.Register();
        ClubSavedPlayersTests.Register();
        ClubPersonTests.Register();
        JobsMailTests.Register();
        JobsButtonTests.Register();
        JobsPageTests.Register();
        JobsChoiceTests.Register();
        JobsReviewTests.Register();
        MergeReviewTests.Register();
        ShotsTests.Register();
        AutosaveTests.Register();
        MatchSaveTests.Register();
        MatchDaySaveTests.Register();
        ErsHistoryTests.Register();
        GraphCardTests.Register();
        PlayerCareerTests.Register();
        HallOfFameTests.Register();
        TopPlayerEmailTests.Register();
        MvpEmailTests.Register();
        CareerEmailTests.Register();
        NewsEmailTests.Register();
        NewsScopeTests.Register();
        TournamentEndTests.Register();
        ReportEmailTests.Register();
        TeamPageTests.Register();
        RosterTests.Register();
        RosterBenchTests.Register();
        RosterMoveTests.Register();
        TeamNavigationTests.Register();
        PageLayoutTests.Register();
        PageRegressionTests.Register();
        PageHistoryTests.Register();
        HomeWeekTests.Register();
        ComingUpTests.Register();
        StopSkipTests.Register();
        ProblemReportTests.Register();
        NextVersionTests.Register();
        NativeTests.Register();
        AcademyClosingTests.Register();
        AcademyPromiseTests.Register();
        ScoutReportTests.Register();
        TacticResultTests.Register();
        PlayerInDepthTests.Register();
        TacticAndDepthReviewTests.Register();
        PlayerSearchTests.Register();
        LoanWatchTests.Register();
        LoanContractDateTests.Register();
        LoanSeatTests.Register();
        RetiringNoticeTests.Register();
        MissedNoticeTests.Register();
        ClosedOfferTests.Register();
        TournamentMvpGoalTests.Register();
        OpenHomeTests.Register();
        SquadInPlaceTests.Register();
        RunwayTests.Register();
        PersonMenuTests.Register();
        ScoutingSpeedTests.Register();
        ScoutingOnceTests.Register();
        TranslationTests.Register();
        SmallFixTests.Register();
        WelcomeTests.Register();
        ModesTests.Register();
        PlusTests.Register();
        PersonTests.Register();
        PersonOfferTests.Register();
        PersonMatterTests.Register();
        PersonMailTests.Register();
        PlaytimeTests.Register();
        LettersTests.Register();
        PersonRepairTests.Register();
        PersonRoleTests.Register();
        PersonIglTests.Register();
        PersonLeadTests.Register();
        PersonTalkTests.Register();
        PersonTalkWindowTests.Register();
        PersonWordsTests.Register();
        MoveTests.Register();
        PersonStepsTests.Register();
        BondTests.Register();
        RelationTests.Register();
        RivalTests.Register();
        PartnerCheatTests.Register();
        RequestTests.Register();
        ReleaseTests.Register();
        DuoTests.Register();
        DuoSaleTests.Register();
        DuoRepairTests.Register();
        AcademyChanceTests.Register();
        NewYearFacts.Register();
        PlusRepairTests.Register();
        PlusOfferTests.Register();
        PlusRuleTests.Register();
        PlanRuleTests.Register();
        PlanTests.Register();
        PlanTests.RegisterSales();
        PlanDealTests.Register();
        Tests.BuiltIn("plus: payment plans, day 60 on the core page", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(CorePageTests.CashStop), fresh: true);
        PlusPlaceTests.Register();
        PlusAddsTests.Register();
        PlusFairnessTests.Register();
        PlusClauseTests.Register();
        PlusClauseTests.RegisterRepairs();
        ClauseMarketTests.Register();
        ClubPlanTests.Register();
        RivalBidTests.Register();
        OfferLetterTests.Register();
        PlanLetterTests.Register();
        PlusLoanTests.Register();
        PlusLoanTests.RegisterRepairs();
        PlusAgreedTests.Register();
        PlusAgreedTests.RegisterPlans();
        TermsBoxTests.Register();
        CoreTests.Register();
        CorePageTests.Register();
        CorePageTests.RegisterRepairs();
        CorePageTests.RegisterBids();
        CorePageTests.RegisterWait();
        CorePageTests.RegisterPlans();
        PlusFeedbackTests.Register();
        PlusCareerTests.Register();
        WorldCupTests.Register();
        CupPageTests.Register();
        CupScreens.Register();
        CupActionTests.Register();
        CupLiveTests.Register();
        NationsMastersTests.Register();
        NationalMatchDayTests.Register();
        SmallCupTests.Register();
        WideCupTests.Register();
        LateOfferTests.Register();
        CupSquadTests.Register();
        CupSquadPageTests.Register();
        CupRun.Register();
        FinanceProbe.Register();
        SponsorDealTests.Register();
        FanTests.Register();
        PrizeRescueTests.Register();
        SponsorsPageTests.Register();
        SponsorsPageTests.RegisterDetails();
        SponsorsPageTests.RegisterOverview();
        SponsorsPageTests.RegisterRefusal();
        FansPageTests.Register();
        ClubFinanceTests.Register();
        SaleOverlapTests.Register();
        TermsOverlapTests.Register();
        GuideCommands.Register();
        InternationalTitleTests.Register();
        PlusLogoTests.Register();
        SharedFunctionTests.Register();
        RareBugTests.Register();
        GamePartsTests.Register();
        StatisticsPageTests.Register();
        PlayerStatisticsTabTests.Register();
        StatisticsSpeedTests.Register();
        HomeMatchesTests.Register();
        HomeGridTests.Register();
        HomeListTests.Register();
        HomeEditorTests.Register();
        HomeCarryOverTests.Register();
        HomeResizeTests.Register();
        StatisticsReviewTests.Register();
        YearAwardTests.Register();
        MemoryTests.Register();
        FeedbackTests.Register();
        HeadToHeadTests.Register();
        StagesTests.Register();
        Bench.Register(new Harmony(Id + ".bench"));
        new Harmony(Id).CreateClassProcessor(typeof(Runner)).Patch();
        Logger.LogInfo("Ready.");
    }
}

/// <summary>
/// Points the game's save folder at TestSaves and switches off its cloud sync, which uploads and deletes by itself. A plugin of its own,
/// because other mods may look up the save folder while they load. BepInEx loads plugins in the order of their ids, so this one comes first.
/// </summary>
[BepInPlugin(Id, "Separate saves for testing", QualityLib.Plugin.Version)]
public sealed class SeparateSaves : BasePlugin
{
    public const string Id = "0.eskimodev.testsaves";
    internal static readonly string Folder = Path.Combine(Paths.GameRootPath, "TestSaves");

    internal static bool AreSeparate { get; private set; }

    public override void Load()
    {
        try { AreSeparate = Apply(new Harmony(Id)); }
        catch (Exception e) { Log.LogError(e); }
        if (AreSeparate) Log.LogInfo($"Saves are kept in {Folder}");
        else
        {
            Log.LogError("Could not separate the saves, so the game is closing to protect the real ones.");
            UnityEngine.Application.Quit();
        }
    }

    private static bool Apply(Harmony harmony)
    {
        // If any other mod is already running, it may have the real folder.
        if (IL2CPPChainloader.Instance.Plugins.Values.Any(p => p.Instance != null && p.Metadata.GUID != Id)) return false;

        var save = Path.Combine(Folder, "Save");
        Directory.CreateDirectory(save);
        harmony.Patch(AccessTools.PropertyGetter(typeof(UnityEngine.Application), nameof(UnityEngine.Application.persistentDataPath)),
            prefix: new HarmonyMethod(typeof(SeparateSaves), nameof(UseFolder)));
        foreach (var name in new[] { "RunAsync", "PassAsync" })
            harmony.Patch(AccessTools.Method(typeof(CloudSync), name), prefix: new HarmonyMethod(typeof(SeparateSaves), nameof(SkipSync)));

        // Set directly too, in case the game had already worked them out.
        MessagePackStorage.PATH = save;
        JSONStorage.PATH = save;
        return UnityEngine.Application.persistentDataPath == Folder && MessagePackStorage.PATH == save && JSONStorage.PATH == save;
    }

    private static bool UseFolder(ref string __result)
    {
        __result = Folder;
        return false;
    }

    private static bool SkipSync(ref Task __result)
    {
        __result = Task.CompletedTask;
        return false;
    }
}
