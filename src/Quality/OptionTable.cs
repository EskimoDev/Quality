using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>
/// Money: can spend or move money, sign, sell or delete, or is the limit of one that does. Every mode leaves those on "Ask me" or "Never".
/// LeftOut: personal choices, never in a code.
/// </summary>
internal enum OptionGroup { Ordinary, Money, Cheat, LeftOut }

/// <summary>One option as the modes and the share code see it. Its value is always a whole number, such as the place of a choice in its list.</summary>
/// <param name="Id">Its two letters in a code. Never change them, and never give them to another option.</param>
/// <param name="Read">The number for a value of the entry, or null for one that has none, such as an amount with a typing mistake.</param>
/// <param name="Say">The value in the player's language, or null if the option doesn't allow that number.</param>
/// <param name="Sets">What Off, Minimal, Skip-day and Max set it to. Null leaves it alone.</param>
/// <param name="Prefix">What it belongs to, if its name doesn't say so.</param>
/// <param name="Under">The answer it is a limit of, by letters and value. It does nothing with another value there.</param>
/// <param name="Keeps">Skip-day and Max leave it alone once the player has changed it, such as every answer that starts on "Ask me".</param>
internal sealed record Option(string Id, string Page, string Name, OptionGroup Group, ConfigEntryBase Entry,
    Func<object, long?> Read, Func<long, object> Write, Func<long, string?> Say, long?[] Sets, string Prefix, (string Id, long Value)? Under, bool Keeps)
{
    internal long Default => Read(Entry.DefaultValue) ?? 0;
    internal long? Now => Read(Entry.BoxedValue);
    internal string Title => Prefix == "" ? T(Name).Trim() : $"{T(Prefix)}: {T(Name).Trim()}";

    /// <summary>The value now. One that the menu doesn't offer is shown as it is in the player's own settings file.</summary>
    internal string NowText => Now is { } now && Say(now) is { } text ? text : Entry.GetSerializedValue();
}

/// <summary>
/// Every option once, in the order of the menu. Each stored setting is either here or in the list of the test "modes: every option is known".
/// The names and choices are the menu's own texts, so they are already marked for translation there.
/// </summary>
internal static class OptionTable
{
    /// <summary>In <see cref="Option.Under"/>: with any value but the first.</summary>
    internal const long NotFirst = -1;

    private const long MostMoney = 2_000_000_000;

    private sealed record Kind(ConfigEntryBase Entry, Func<object, long?> Read, Func<long, object> Write, Func<long, string?> Say, bool IsAnswer = false);

    internal static IReadOnlyList<Option> All { get; private set; } = Array.Empty<Option>();

    /// <summary>Call it once every setting is bound.</summary>
    internal static void Build(ConfigFile file)
    {
        const OptionGroup ordinary = OptionGroup.Ordinary, money = OptionGroup.Money, cheat = OptionGroup.Cheat, leftOut = OptionGroup.LeftOut;
        var all = new List<Option>();
        string page = "Skip day", section = "Skip day";
        var budgets = Facts.Budgets<int>().Select(b => b.Name).ToArray();

        Add("SA", "Unallocated funds go to", money, Pick("UnallocatedFunds", "Ask me", "Transfers", "Wages", "Marketing", "Operating"), Always(0));
        Add("SB", "Income and sponsor emails", ordinary, Pick("IncomeEmails", "Ask me", "Confirm"), Set(0, 0, 1, 1));
        Add("SC", "Sponsor goal rewards", ordinary, Pick("SponsorGoalRewards", "Ask me", "Claim"), Set(0, 0, 1, 1));
        Add("SH", "Legal cases", money, Pick("LegalCases", "Ask me", "Pay the fine", "Go to court"), Always(0));
        Limit("SH", 1, "SL", "SM", "SN", "LegalCases", "   Pay only if", "The fine");
        Add("SO", "   otherwise", money, Pick("LegalCasesOtherwise", "Ask me", "", "Go to court"), Leave(), "Legal cases", ("SL", NotFirst));
        Add("FA", "Business-class flights", money, Offer("BusinessClassFlights"), Always(0));
        Limit("FA", 2, "FB", "FC", "FD", "BusinessClassFlights", "   Accept only if");
        Add("FE", "   otherwise", money, Pick("BusinessClassFlightsOtherwise", "Ask me", "Decline"), Leave(), "Business-class flights", ("FB", NotFirst));
        Add("HA", "Five-star hotels", money, Offer("FiveStarHotels"), Always(0));
        Limit("HA", 2, "HB", "HC", "HD", "FiveStarHotels", "   Accept only if");
        Add("HE", "   otherwise", money, Pick("FiveStarHotelsOtherwise", "Ask me", "Decline"), Leave(), "Five-star hotels", ("HB", NotFirst));
        Add("SI", "Promotional events", ordinary, Offer("PromotionalEvents"), Always(0));
        Add("SD", "Sick or injured", ordinary, Pick("HealthNotices", "Ask me", "Acknowledge"), Set(0, 0, 1, 1));
        Add("SF", "Physio about an injury", ordinary, Pick("InjuryTreatment", "Ask me", "Let them recover", "Assess first", "Keep playing"), Always(0));
        Add("SG", "Vacation requests", ordinary, Offer("VacationRequests"), Always(0));
        Add("SE", "Psychological help", ordinary, Request("PsychologicalHelp", "Decline the session", "Arrange a session"), Set(0, 0, 3, 3));
        Add("NA", "Renewal requests", money, Request("RenewalRequests", "Refuse to renew", "Promise to renew"), Always(0));
        Limit("NA", 3, "NB", "NC", "ND", "RenewalRequests", "   Promise only if", "Estimated monthly wage");
        Add("WA", "Pay raises", money, Offer("WageDemands"), Always(0));
        Limit("WA", 2, "WB", "WC", "WD", "WageDemands", "   Accept only if", "Monthly raise");
        Add("WE", "   otherwise", money, Pick("WageDemandsOtherwise", "Ask me", "Decline"), Leave(), "Pay raises", ("WB", NotFirst));
        Add("SU", "Agreed contracts", money, Pick("AgreedTerms", "Ask me", "Confirm"), Always(0));
        Add("ST", "Transfer requests", money, Deferring("TransferRequests", "Ask me", "Refuse to list", "Defer the decision", "", "List for sale"), Always(0));
        Add("SJ", "Scout player tips", ordinary, Offer("ScoutTips"), Always(0));
        Add("SK", "Staff requests", money, Offer("StaffRequests"), Always(0));
        Add("SP", "Benched players", ordinary, Pick("BenchedPlayers", "Ask me", "Be patient", "Promise to play"), Always(0));
        Add("SQ", "Short starting five", ordinary, Request("ShortMainSquad", "Keep the line-up", "Promise to fill the line-up"), Always(0));
        Add("SR", "Inactive starters", ordinary, Request("InactivePlayers", "Keep the starters", "Promise active starters"), Always(0));
        Add("BA", "Office complaints", money, Request("OfficeComplaints", "Keep the office", "Promise an upgrade"), Always(0));
        Limit("BA", 3, "BB", "BC", "BD", "OfficeComplaints", "   Promise only if", "Office upgrade cost");
        Add("XL", "Tell the scout what you want", leftOut, Switch("ScoutWishes"), Set(0, null, null, null));
        for (var i = 0; i < budgets.Length; i++)
            Add(new[] { "XH", "XI", "XJ", "XK" }[i], T($"{budgets[i]} falls below"), leftOut, Money($"StopBelow{budgets[i].Split(' ')[0]}", canBeEmpty: true), Set(0, null, null, null));
        Add("XA", "A contract is about to end", ordinary, Switch("StopForContracts"), Set(0, 0, 0, 1));
        Add("XB", "   Months left", ordinary, Number("StopContractMonths", 1, 24, n => T(n, "1 month", $"{n} months")), Leave(), "A contract is about to end");
        Add("XC", "A promise is about to run out", ordinary, Switch("StopForPromises"), Set(0, 0, 0, 1));
        Add("XD", "   Days left", ordinary, Number("StopPromiseDays", 1, 60, Days), Leave(), "A promise is about to run out");
        Add("XE", "A player's mood falls too low", ordinary, Switch("StopForMood"), Set(0, 0, 0, 1));
        Add("XF", "   Below", ordinary, new(file[section, "StopMoodBelow"], v => Array.IndexOf(StopSkip.Moods, (MentalStatusType)v) is >= 0 and var at ? at : null,
            n => StopSkip.Moods[n], n => n >= 0 && n < StopSkip.Moods.Length ? StopSkip.NameOf(StopSkip.Moods[n]) : null), Leave(), "A player's mood falls too low");
        Add("XG", "No seat for a player back from loan", ordinary, Switch("StopForLoanSeats"), Set(0, 0, 0, 1));
        Add("SS", "Show a summary", ordinary, Pick("Summary", "Nothing", "Short message", "Full summary"), Set(0, 1, 1, 1), keeps: true);

        page = "Tournaments";
        foreach (var (team, first) in new[] { ("Main team", 'T'), ("Academy", 'A') })
        {
            section = $"{team} tournaments";
            Add($"{first}A", "Majors", ordinary, Offer("Major"), Always(0), team);
            Add($"{first}B", "Tier 1", ordinary, Offer("Tier1"), Always(0), team);
            Add($"{first}C", "Tier 2", ordinary, Offer("Tier2"), Always(0), team);
            Add($"{first}D", "Tier 3", ordinary, Offer("Tier3"), Always(0), team);
            Add($"{first}E", "Tier 4", ordinary, Offer("Tier4"), Always(0), team);
            Add($"{first}W", "Wait for a better tier", ordinary, Number("WaitDays", 0, 30, n => n == 0 ? T("Never") : Days(n)), Leave(), team);
        }

        page = section = "Shop";
        Add("UA", "Best unlocked button", ordinary, Switch("BestUnlocked"), Set(0, 1, 1, 1));
        Add("UB", "Open categories at the best page", ordinary, Switch("BestShopPage"), Set(0, 1, 1, 1));
        Add("UC", "Auto-install from the start", ordinary, Switch("AutoInstall"), Set(0, 1, 1, 1));
        Add("UD", "Ask after a new basecamp", ordinary, Switch("AskAfterBasecamp"), Set(0, 1, 1, 1));
        Add("UE", "Turn off the shop", ordinary, Switch("TurnOff"), Leave());

        page = section = "Cheats";
        Add("CA", "Cheats", cheat, Switch("Enabled"), Set(0, null, null, null));
        Add("CB", "Cheat mode", cheat, Switch("CheatMode"), Leave());
        Add("CC", "Main team matches", cheat, Pick("MainTeamMatches", "Normal", "Always win", "Always lose"), Leave());
        Add("CD", "Academy matches", cheat, Pick("AcademyMatches", "Normal", "Always win", "Always lose"), Leave());
        Add("CE", "Academy at any age", cheat, Switch("AcademyAnyAge"), Leave());
        Add("CF", "Offers always accepted", cheat, Switch("OffersAccepted"), Leave());
        Add("CG", "Sponsors always sign", cheat, Switch("SponsorsAccept"), Leave());
        Add("CH", "Free shop", cheat, Switch("FreeShop"), Leave());
        Add("CI", "Unlock the whole shop", cheat, Switch("ShopUnlocked"), Leave());
        Add("CJ", "See every player's skills", cheat, Switch("FullyScouted"), Leave());
        Add("CK", "No injuries or illness", cheat, Switch("NoInjuries"), Leave());
        Add("CL", "Best morale", cheat, Switch("MoraleHeld"), Leave());
        Add("CM", "Top form", cheat, Switch("FormHeld"), Leave());
        Add("CO", "Full fitness", cheat, Switch("FitnessHeld"), Leave());
        Add("CP", "Full language cohesion", cheat, Switch("FullCohesion"), Leave());
        Add("CN", "Loyal players", cheat, Switch("LoyalPlayers"), Leave());
        Add("CQ", "Longest skip", cheat, Number("LongestSkip", 7, 365, n => n == 7 ? T("7 days (normal)") : Days(n)), Leave());
        Add("CR", "Main team ranking points", cheat, Number("MainTeamRankingPoints", 0, 2500, Points), Leave());
        Add("CS", "Academy ranking points", cheat, Number("AcademyRankingPoints", 0, 2500, Points), Leave());
        Add("CT", "Invite main team to everything", cheat, Switch("MainTeamAlwaysInvited"), Leave());
        Add("CU", "Invite academy to everything", cheat, Switch("AcademyAlwaysInvited"), Leave());
        Add("CV", "Both teams in one tournament", cheat, Switch("BothTeamsTogether"), Leave());
        Add("CW", "Choose partners", cheat, Switch("ChoosePartners"), Leave());
        Add("CX", "Set players to neutral", cheat, Switch("SetNeutral"), Leave());
        Add("CY", "Choose rivals", cheat, Switch("ChooseRivals"), Leave());

        (page, section) = ("Hotkeys", "Page hotkeys");
        Add("KA", "Tab between text boxes", ordinary, Switch("TabBetweenFields"), Set(0, 1, 1, 1));
        Add("KB", "Page hotkeys", leftOut, Switch("Enabled"), Set(0, null, null, null));

        page = section = "Speed";
        Add("PA", "Pause between days", ordinary, Number("PauseBetweenDays", 0, 1000, n => n == 1000 ? T("1 s (normal)") : n == 0 ? T("None") : T($"{n / 1000f:0.0#} s")), Set(1000, 200, 0, 0));
        Add("PB", "Faster transfer market", ordinary, Switch("FasterTransferMarket"), Set(0, 1, 1, 1));
        Add("PC", "Fewer autosaves", ordinary, Switch("FewerAutosaves"), Always(0));
        Add("PD", "One save per match", ordinary, Switch("OneSavePerMatch"), Always(0));
        Add("PE", "Faster Mail and Talk", ordinary, Switch("FasterMessages"), Set(0, 1, 1, 1));
        Add("PF", "Faster portraits and logos", ordinary, Switch("FasterPictures"), Set(0, 1, 1, 1));
        Add("PG", "Faster trophy boards", ordinary, Switch("FasterTrophies"), Set(0, 1, 1, 1));
        Add("PH", "Faster Scouting", ordinary, Switch("FasterScouting"), Set(0, 1, 1, 1));
        Add("PI", "Skip the intro", ordinary, Switch("SkipIntro"), Set(0, 1, 1, 1));
        Add("PJ", "Fixes for the game", ordinary, Switch("GameFixes"), Set(0, 1, 1, 1));

        page = section = "Home";
        Add("OA", "Extra panels", ordinary, Switch("Enabled"), Set(0, 0, 0, 1));
        Add("OB", "Season", ordinary, Switch("Season"), OnlyMax(1));
        Add("OC", "Squad ratings", ordinary, Switch("SquadRatings"), OnlyMax(1));
        Add("OD", "   Squad ratings instead of the squad pictures", ordinary, Switch("SquadRatingsInPlace"), Leave());
        Add("OE", "Maps", ordinary, Switch("Maps"), OnlyMax(1));
        Add("OF", "Top players", ordinary, Switch("TopPlayers"), OnlyMax(1));
        Add("OG", "Player of the week", ordinary, Switch("PlayerOfTheWeek"), OnlyMax(1));
        Add("OH", "Next events", ordinary, Switch("NextEvents"), OnlyMax(1));
        Add("OI", "Your ranking", ordinary, Switch("Ranking"), OnlyMax(1));
        Add("OJ", "   Graph", ordinary, Pick("RankingGraph", "Place", "Points"), Leave(), "Your ranking");
        Add("OK", "   Teams around you", ordinary, Switch("RankingRivals"), Leave(), "Your ranking");
        Add("OL", "Coming up", ordinary, Switch("ComingUp"), OnlyMax(1));
        Add("OM", "   Contracts", ordinary, Switch("ComingUpContracts"), Leave(), "Coming up");
        Add("ON", "   Days ahead for contracts", ordinary, Number("ComingUpContractDays", 7, 365, Days), Leave(), "Coming up");
        Add("OO", "   Loans", ordinary, Switch("ComingUpLoans"), Leave(), "Coming up");
        Add("OP", "   Promises", ordinary, Switch("ComingUpPromises"), Leave(), "Coming up");
        Add("OQ", "   Tournaments", ordinary, Switch("ComingUpTournaments"), Leave(), "Coming up");
        Add("OR", "   Days ahead for the rest", ordinary, Number("ComingUpDays", 7, 365, Days), Leave(), "Coming up");
        Add("OS", "Loan watch", ordinary, Switch("LoanWatch"), OnlyMax(1));
        Add("OT", "How long the money lasts", ordinary, Switch("Runway"), OnlyMax(1));

        page = section = "Mail";
        Add("MN", "New mail page", ordinary, Switch("NewMailPage"), Set(0, 0, 0, 1));
        Add("MO", "   Group tabs", ordinary, Switch("GroupTabs"), OnlyMax(1), "New mail page");
        Add("MP", "   Good to know", ordinary, Switch("GoodToKnow"), OnlyMax(1), "New mail page");
        Add("MQ", "Badge counts", ordinary, Pick("BadgeCounts", "To answer", "To answer and unread club emails", "All unread"), Set(2, 2, 2, 0)); // The game counts all unread.
        Add("MA", "Staff contract reminders", ordinary, Switch("StaffContractReminders"), Set(0, 1, 1, 1));
        Add("MB", "Loan return warnings", ordinary, Switch("LoanSeatWarnings"), Set(0, 1, 1, 1));
        Add("MC", "Fill in counter-offers", ordinary, Switch("FillCounterOffers"), Set(0, 1, 1, 1));
        Add("ME", "Detailed top 20 emails", ordinary, Switch("TopPlayerRating"), Set(0, 0, 0, 1));
        Add("MF", "MVP emails", ordinary, Pick("MvpEmails", "Never", "Tournaments I play in", "Majors, tier 1 and mine", "All from tier 2 up"), Set(0, 0, 0, 3));
        Add("MR", "Detailed reports", ordinary, Switch("ReportCards"), Set(0, 0, 0, 1));
        Add("MG", "Career retrospectives", ordinary, Pick("CareerEmails", "Never", "My club, now or before", "Mine, saved and big names"), Set(0, 0, 0, 2));
        Add("MJ", "News as articles", ordinary, Switch("NewsAsArticles"), Set(0, 0, 0, 1));
        Add("MK", "   News about clubs in the", ordinary, Listed("NewsTop", top => T($"Top {top}")), OnlyMax(10), "News as articles");
        Add("ML", "   Also clubs near yours", ordinary, Listed("NewsNear", ranks => ranks == 0 ? T("Off") : T($"Within {ranks} ranks")), OnlyMax(10), "News as articles");
        Add("MM", "Farewell articles", ordinary, Switch("FarewellArticles"), Set(0, 0, 0, 1));
        Add("MD", "Watch my saved players", ordinary, Switch("WatchSavedPlayers"), Set(0, 0, 0, 1));
        Add("MH", "Transfer news", ordinary, Pick("TransferNews", "Every day", "Once a week", "Never"), Set(0, 0, 0, 1));
        Add("MI", "Delete read emails", money, Number("DeleteReadAfter", 0, 90, n => n == 0 ? T("Never") : n is 7 or 14 or 30 or 60 or 90 ? T(n, "After 1 day", $"After {n} days") : null), Always(0), keeps: true);

        page = section = "Contracts";
        Add("JA", "Contracts button", ordinary, Switch("ContractsButton"), Set(0, 1, 1, 1));
        Add("JB", "Offers on their own page", ordinary, Switch("OfferPage"), Set(0, 0, 0, 1));

        page = section = "Ratings";
        Add("RA", "Rating closer to HLTV's", ordinary, Switch("HltvStyle"), Set(0, 0, 0, 1));
        Add("RB", "Player career", ordinary, Switch("PlayerCareer"), Set(0, 0, 0, 1));
        Add("RM", "Market value on player pages", ordinary, Switch("MarketValue"), Set(0, 0, 0, 1));
        Add("RC", "Hall of fame", ordinary, Switch("HallOfFame"), Set(0, 0, 0, 1));
        Add("RD", "New Statistics page", ordinary, Switch("StatisticsPage"), Set(0, 0, 0, 1));
        Add("RE", "New Statistics tab", ordinary, Switch("PlayerStatisticsTab"), Set(0, 0, 0, 1));
        Add("RL", "Points before a match", ordinary, Switch("PointsPreview"), Set(0, 1, 1, 1));
        Add("RN", "Head to head before a match", ordinary, Switch("HeadToHead"), Set(0, 1, 1, 1));
        Add("RF", "ERS history", ordinary, Switch("ErsHistory"), Set(0, 0, 0, 1));
        Add("RG", "Team overview", ordinary, Switch("TeamPage"), Set(0, 0, 0, 1));
        Add("RH", "Report before a match", ordinary, Switch("MatchReport"), Set(0, 0, 0, 1));
        Add("RI", "   Open it by itself", ordinary, Switch("OpenMatchReport"), Set(0, 0, 0, 1), "Report before a match");
        Add("RJ", "   Why this win chance", ordinary, Switch("WhyThisWinChance"), Set(0, 0, 0, 1), "Report before a match");
        Add("RK", "How your tactics do", ordinary, Switch("TacticResults"), Set(0, 0, 0, 1));

        page = section = "Training";
        Add("GA", "New Training page", ordinary, Switch("TrainingPage"), Set(0, 0, 0, 1));
        Add("GB", "Training forecast", ordinary, Pick("Forecast", "Words", "Exact numbers"), Leave());
        foreach (var (trainer, on, rule) in new[] { ("Coach", "GC", "GD"), ("Psychologist", "GE", "GF"), ("Physiotherapist", "GG", "GH") })
        {
            Add(on, trainer, ordinary, Switch($"{trainer}Auto"), Set(0, 0, 0, 1), "Automatic training");
            // The other two rules replace skills the player chose, so Max sets this one as well.
            Add(rule, Mark("Rule"), ordinary, Pick($"{trainer}Rule", "Fill empty plans", "Weakest skills", "Best for the role"), OnlyMax(0), trainer);
        }
        Add("GI", "Maps", ordinary, Switch("MapsAuto"), Set(0, 0, 0, 1), "Automatic training");
        Add("GJ", Mark("Rule"), ordinary, Pick("MapsRule", "Selected maps", "For my picks", "Lowest maps"), Leave(), "Maps");

        page = section = "Squad";
        Add("YA", "New Squad page", ordinary, Switch("SquadPage"), Set(0, 0, 0, 1));
        section = "Transfers";
        Add("YB", "New Transfers page", ordinary, Switch("TransfersPage"), Set(0, 0, 0, 1));
        section = "Scouting";
        Add("YS", "New Scouting page", ordinary, Switch("ScoutingPage"), Set(0, 0, 0, 1));
        (page, section) = ("Tournaments", "Tournaments page");
        Add("YT", "New Tournaments page", ordinary, Switch("TournamentsPage"), Set(0, 0, 0, 1));

        page = section = "Look";
        Add("LA", "Names in the left menu", ordinary, Switch("MenuSections"), Set(0, 1, 1, 1));

        page = section = "Quality Plus";
        Add(QualityPlus.Option, "Quality Plus", leftOut, Switch("QualityPlus"), Set(0, null, null, null));
        Add("QB", "QP Contracts", leftOut, Switch("QPContracts"), Leave());
        Add("QC", "Signing bonus", leftOut, Switch("SigningBonus"), Leave());
        Add("QD", "Title bonus, tier 1 win", leftOut, Switch("TitleBonus"), Leave());
        Add("QH", PlusClauses.Name, leftOut, Switch("ReleaseClauses"), Set(0, null, null, null));
        Add("KK", PlusClauses.MarketName, leftOut, Switch("ClubsUseClauses"), Leave());
        Add("QI", PlusLoans.Name, leftOut, Switch("LoanOptions"), Set(0, null, null, null));
        Add("QE", PlusPlaces.Name, leftOut, Switch("PromisedPlaces"), Leave());
        Add("VB", CoreReminder.Name, leftOut, Switch("CoreReminder"), Leave());
        Add("QG", PlusStars.Name, leftOut, Switch("StarsChoose"), Leave());
        Add("QN", CoreBuyouts.Name, leftOut, Switch("BuyingACore"), Leave());
        Add("VF", RosterSale.Name, leftOut, Switch("SellingTheAcademy"), Leave());
        Add("QV", PaymentPlans.Name, leftOut, Switch("PaymentPlans"), Leave());
        Add("KP", ClubPlans.Name, leftOut, Switch("ClubPaymentPlans"), Leave());
        Add("KX", RivalBids.Name, leftOut, Switch("RivalBids"), Leave());
        Add("QJ", "Players have a character", leftOut, Switch("QPPersonality"), Leave());
        Add("QX", "Who has one", leftOut, Switch("PersonNewOnly", "Everybody", "Only players the game creates after you switch this on"), Leave());
        Add("QL", "Some can't be won back", leftOut, Switch("PersonFirm"), Leave());
        Add("QU", "After a broken agreement", leftOut, Pick("PersonBroken", "Never signs again", "12 months", "Off"), Leave());
        Add("QM", "Show texts about players", leftOut, Switch("PersonTexts"), Leave());
        Add("QP", "Starting pairs", leftOut, Switch("PersonPairs"), Leave());
        Add("QY", "Academy chances", leftOut, Switch("PersonAcademyChances"), Leave());
        Add("QS", "Rivalries", leftOut, Switch("PersonRivals"), Leave());
        Add("QW", "CSWC", leftOut, Switch("QPWorldCup"), Leave());
        Add("QZ", "Nations Masters", leftOut, Switch("QPMasters"), Leave());
        Add("VC", "January and May cups", leftOut, Switch("QPCups"), Leave());
        Add("VA", "Skips don't stop for my national matches", leftOut, Switch("SkipWorldCup"), Leave());
        Add("VD", "QP Finances", leftOut, Switch("QPFinances"), Leave());
        Add("VE", "Prize money the club keeps", leftOut, Pick("PrizeKept", "All", "Half", "A fifth"), Leave());

        page = "Switch clubs";
        section = "Jobs";
        Add("JC", "Switch clubs", ordinary, Switch("SwitchClubs"), Leave());
        Add("JD", "Can be sacked for bad results", ordinary, Switch("SackForResults"), Leave());

        All = all;

        void Add(string id, string name, OptionGroup group, Kind kind, long?[] sets, string prefix = "", (string, long)? under = null, bool keeps = false) =>
            all.Add(new(id, page, name, group, kind.Entry, kind.Read, kind.Write, kind.Say, sets, prefix, under, keeps || kind.IsAnswer));

        // The rows of an OnlyIf: what to look at, above or below, and the amount.
        void Limit(string answer, long value, string what, string isAbove, string amount, string key, string label, params string[] facts)
        {
            var name = all[^1].Name;
            var choices = facts.Concat(budgets).Prepend("Always").ToArray();
            Add(what, label, money, new(file[section, $"{key}If"], v => Array.IndexOf(choices, (string)v) is >= 0 and var at ? at : null, n => choices[n], n => Named(choices, n)), Leave(), name, (answer, value));
            Add(isAbove, "   is", money, Switch($"{key}Is", "At most", "At least"), Leave(), name, (what, NotFirst));
            Add(amount, "   this amount", money, Money($"{key}Amount"), Leave(), name, (what, NotFirst));
        }

        Kind Switch(string key, string off = "Off", string on = "On") =>
            new(file[section, key], v => (bool)v ? 1 : 0, n => n == 1, n => n switch { 0 => T(off), 1 => T(on), _ => null });

        // The choices in the order of the enum. An empty one can't be chosen for this option.
        Kind Pick(string key, params string[] names)
        {
            var entry = file[section, key];
            return new(entry, v => Convert.ToInt64(v), n => Enum.ToObject(entry.SettingType, (int)n), n => Named(names, n), names[0] == "Ask me");
        }

        Kind Offer(string key) => Pick(key, "Ask me", "Decline", "Accept");
        Kind Request(string key, string decline, string agree) => Deferring(key, "Ask me", decline, "Defer the decision", agree);

        // Only the game knows whether there is a middle answer, and the menu leaves it out if not.
        Kind Deferring(string key, params string[] names)
        {
            var kind = Pick(key, names);
            return kind with { Say = n => n == (long)RequestChoice.Defer && Options.CanDefer(key) == false ? null : kind.Say(n) };
        }

        Kind Number(string key, int min, int max, Func<long, string?> say) =>
            new(file[section, key], v => (int)v, n => (int)n, n => n >= min && n <= max ? say(n) : null);

        // Only the numbers in the setting's own list, which is what the menu offers.
        Kind Listed(string key, Func<long, string?> say)
        {
            var entry = file[section, key];
            return new(entry, v => (int)v, n => (int)n, n => n is >= 0 and <= int.MaxValue && entry.Description.AcceptableValues.IsValid((int)n) ? say(n) : null);
        }

        Kind Money(string key, bool canBeEmpty = false)
        {
            var entry = file[section, key];
            // In full, because the game has a namespace called Conditions.
            long? Read(object v) => canBeEmpty && string.IsNullOrWhiteSpace((string)v) ? 0 : QualityLib.Conditions.Read((string)v);
            return new(entry, Read, n => n == Read(entry.DefaultValue) ? entry.DefaultValue : $"{n}",
                n => n < 0 || n > MostMoney ? null : canBeEmpty && n == 0 ? T("None") : T($"${n:N0}"));
        }
    }

    private static string? Named(string[] names, long n) => n >= 0 && n < names.Length && names[n] != "" ? T(names[n]) : null;
    private static string Days(long n) => T(n, "1 day", $"{n} days");
    private static string Points(long n) => n == 0 ? T("Off") : n.ToString("N0");

    private static long?[] Set(long? off, long? minimal, long? skipDay, long? max) => new[] { off, minimal, skipDay, max };
    private static long?[] Always(long value) => Set(value, value, value, value);
    private static long?[] OnlyMax(long value) => Set(null, null, null, value);
    private static long?[] Leave() => Set(null, null, null, null);
}
