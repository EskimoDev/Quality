namespace Quality;

/// <summary>The numbers of QP Contracts, all in one place. A share of the asked wage is given as 0.1 for 10%.</summary>
internal static class PlusNumbers
{
    // All terms
    internal const double MostLess = 0.20; // Share of the asked wage. All terms together lower it by no more.
    internal const double HelpsALot = 0.05; // Share of the asked wage. From here on the player says "a lot".

    // Signing bonus
    internal const int SigningMostWages = 6; // Months of the asked wage.
    internal const double SigningWorth = 1.2; // Times the bonus per month of contract.
    internal const double SigningMostLess = 0.10; // Share of the asked wage.

    // Title bonus. The sum in the contract is for a tier 1 win.
    internal const int TitleMostWages = 3; // Months of the asked wage.
    internal const double TitleMajor = 2.0, TitleTier2 = 0.5; // Times the sum for a tier 1 win. Nothing below tier 2.
    internal const int TitleTopPlace = 10, TitleMiddlePlace = 30; // Last world ranking places of the two better groups.
    internal const double TitleTopLess = 0.06, TitleMiddleLess = 0.03, TitleOtherLess = 0.01; // Share of the asked wage for each month of wage promised.

    // Release clauses. Prices in multiples of market value, discounts in shares of the asked wage.
    internal const int LeastValue = 1, MostValue = 4;
    internal static readonly (double Value, double Less)[] ClauseSteps = { (1.25, .12), (1.5, .08), (2, .04), (3, 0) };
    internal const double NoClauseMore = .10, BrokenCut = .25; // Wage surcharge and share of the fee lost.
    internal const int RestDays = 90, AnswerDays = 7, RetryMonths = 6, ClubDays = 30;
    internal const double BudgetShare = .60; // Of the buyer's transfer budget.
    internal const double MondayLimit = 1.5; // Times today's market value.
    internal const int OneIn = 4, ClauseAge = 25, BelowPlace = 20; // Signings, years, world ranking.
    internal const double AiMinValue = 1.5, AiMaxValue = 2.5;
    // With "Clubs use each other's clauses" on, these count for new signings instead, at any age.
    internal const int MarketOneIn = 3, TopOneIn = 10; // Signings, of clubs below that ranking place and of the others.
    internal const double TopMinValue = 3, TopMaxValue = 4;
    internal const int MovesAWeek = 2; // Moves by a clause between other clubs, in the whole world.
    internal const int ClubsAsked = 12; // Clubs with enough money and points that look at one clause on a Monday. Keeps the check short.
    internal const float WillingToMove = .25f; // The game's own bar for a player's wish to join, in deals between other clubs.
    internal const double StayWage = 1; // Times the rival wage.
    internal const float BuyerShare = .85f; // Share of the seller's ranking points for the game's step down check.
    internal const double LowValue = 1.5, StarterCut = .10; // Times value, points share taken off the star's bar.

    // Loans with an option to buy
    internal const double OptionLeast = 1.00, OptionMost = 1.50; // Times today's market value, for the price to buy.
    internal const double OptionAskYoung = 1.25, OptionAsk = 1.10; // Times today's market value. What an owner asks, up to the age below and above it.
    internal const int OptionYoungAge = 21; // Years.
    internal const double OptionComesDown = 0.10; // Times today's market value, off what the owner asks.
    internal const double OptionFee = 0.10; // Share of the price to buy.
    internal const int OptionFeeDays = 2; // Days after the loan's first day. An option not paid for by then is over.
    internal static readonly double[] OptionSteps = { 1, 1.25, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 }; // First digits of a named price while you don't know the value. The next one up counts.
    internal const int OptionBest = 2; // Players. So many of the best at a club never get an option.
    internal const int OptionMonths = 24; // Months of the contract after buying.
    internal const double OptionWage = 1.15; // Times the wage during the loan.
    internal const int OptionLetterDays = 30; // Days before the end of the loan.
    internal const int OptionOneIn = 3; // Loan talks. In one of so many the other club brings up an option itself.
    internal const double OptionWorth = 1.00, OptionWorthStarter = 1.25; // Times value on the last day, without the discount for a contract that runs out. What another club still pays, and for someone who would start there.

    // Promised places
    internal const int MostStarters = 5; // Players promised a start at the same time.
    internal const double StarterLess = 0.10; // Share of the asked wage, for a start nobody expected.
    internal const double RotationMore = 0.25; // Share of the asked wage on top, for a place on the bench when a start is expected.
    internal const int StarterMaps = 60, RotationMaps = 20; // Percent of the club's official maps while available.
    internal const int CountedDays = 56; // Days. The 8 weeks that count each Monday.
    internal const int FewestMaps = 10; // Maps. With fewer in that time nothing is judged.
    internal const int WarnedDays = 28; // Days between the warning and the judgement. With too few maps by then it waits, but no longer than CountedDays.
    internal const int LongestGap = 2; // Days without a count, as a save can be from the middle of a day. After more the count starts again.
    internal const int WayOutWages = 1; // Months of wage, once per contract. More if the lower place would have cost more.
    internal const int BrokenMorale = 3; // The game's steps of morale. It calls 3 a big change.
    internal const int WishDays = 90; // Days a wish to leave lasts, as for the game's own.
    internal const int AcademyAge = 18; // Years. Up to here a player who wouldn't start expects an academy.

    // Stars who choose their club
    internal const int StarPlaces = 250, TopStarPlaces = 25; // Last places among the world's players, for everyone it is about and for the very best.
    internal const double TopStarShare = 0.80, LastStarShare = 0.40; // Share of the points of the player's club that yours needs, for the two places above. Even steps between.
    internal const double UnhappyFactor = 0.5; // Times that share, for someone who would like to get away.
    internal const int BenchedDays = 30, LastMonths = 6; // Days on the bench, or months left, that make it so. With fewer days a player still expects to start.
    internal const double ScoutUnsure = 0.05; // Share of those points on both sides of the bar where the scout isn't sure.

    // Rival bids. Advantages expressed as shares of the higher monthly pay.
    internal const int RivalOneIn = 4, RivalDays = 4, RivalMin = 95, RivalMax = 115, RivalBonusMonths = 2;
    internal const double RivalStart = .10, RivalRank = .08, RivalAmbition = .08, RivalFriend = .06, RivalLength = .05;
    internal const int RivalRankGap = 30, RivalMonthGap = 24; // Gaps giving the full advantage.
}
