namespace Quality;

internal static class PersonNumbers
{
    internal const int Week = 7, HalfYear = 6, Year = 12, Fall = 15, Looks = 3, Top = 10, Losses = 6;
    internal const int AgreementDays = 26 * Week, LongerDays = 18 * Week,Step = 1, RoundClause = 1000;
    internal const int Short = 18, Long = 24, SharedMaps = 10, RoundWage = 100, WatchDays = 30;
    internal const double LengthMore = .10, ClauseLimit = 2, TeamCut = .10, PlaceCut = .20, CoreCut = .30;
    internal const decimal StayLong = .90m, StayShort = 1.10m;

    // The psychologist. One unit of work divides exactly by every duration at levels 0 to 20.
    internal const int WordDays = 120, DaysPerLevel = 4, HighestLevel = 20, SecondLevel = 10, WordLimit = 2, ReturnSpeed = 2;
    internal const long FullWord = 9_316_358_251_200; // Least common multiple of 40, 44, ... 120.

    // Duos
    internal const int TitlePoints = 10, FriendPoints = 80, FriendOdds = 4; // A title won together, what two players need before they can become friends, and one chance in so many.
    internal const int BestPoints = 240, BestMonths = 12, MostFriends = 3; // What two friends need to become best friends, how long they have to be friends, and the friends beside the best one.
    internal const int DriftMonths = 12, NewsMonths = 12; // Apart until one level is lost, and how long the psychologist can still tell it.
    internal const int DuoDays = 28, SearchDays = 28;
    internal const int BuilderJoinDays = 14, JoinDays = 90, DoorDays = 56;
    internal const double DoorLess = .20, BestDoor = .10, FriendDoor = .05; // Off the bar of a star: after the letter, and with a best friend or a friend at your club.
    internal const double BestLess = .10, FriendLess = .05, RivalMore = .15; // Share of the wage asked at a signing.
    internal const double BestStays = .05, RivalStays = .10, NemesisStays = .25; // And at a renewal.
    internal const double BestWilling = .20, FriendWilling = .10, RivalWilling = .20; // Of the game's own willingness, from 0 to 1.
    internal const int FriendHoldDays = 14; // A step lost over a friend, without the game's own recovery. For a best friend it is HoldDays.

    // A friend on the bench
    internal const int BenchNotice = 7, BenchDays = 14, BenchEnd = 28; // Days on the bench until the letter, until it costs a step, and until it isn't looked at any more.
    internal const int BenchBack = 28, BenchRest = 90; // Days from the step to come back into the five, and until the same player can cost another one.

    // Rivals
    internal const int RivalOdds = 8; // One pair in so many can become rivals. It is fixed for the career.
    internal const int RivalFrom = 12, RivalOver = 6, NemesisFrom = 24, MostGrudge = 30; // Points to become rivals, below which it is over, to become nemeses, and the most there are.
    internal const int NemesisDays = 182, CoolDays = 182, WorseDays = 28; // As rivals before two can become nemeses, without a rise until a point goes each week, and how long a rise is called getting worse.
    internal const int MostRivals = 2; // Beside one nemesis.
    internal const int WinTogether = 2, MostDefeats = 3, TitleTogether = 6, SamePlace = 2, LostRole = 6, LostFinal = 6, LostAgain = 12; // Points. The most from defeats, and the same place, are for a week.
    internal const int RivalWait = 28, NemesisWait = 14, RivalHoldDays = 14; // Days between two defeats that cost a step, and how long that step is held.
    internal const int DemandAfter = Week; // From the letter about two nemeses until one of them can ask for a decision.

    // Requests and release
    internal const int BetSeries = 5, LeastTarget = 1, MostTarget = 4, RegularStarts = 5, LedSeries = 10;
    internal const double ShortOfWins = 2.0;
    internal const int StarterSeries = 10, LongIllness = 28, NoticeWait = 28, AheadDays = 56; // Series for a new starter, days ill that end a request, days a notice waits for its speaker, days looked ahead for the next series.
    internal const int ReleaseDays = 28, ReleaseMonths = 6, RefusalMonths = 12, RetiringAge = 30;

    // Academy chances. Ratings are in hundredths.
    internal const int FormDays = 12 * Week, FormStarts = 8; // How far back the last ten series may go, and how many each of the five must have started.
    internal const int PoorRating = 95, PoorGap = 5, PoorSeries = 6; // Below this on average and in so many series, and so far behind fourth.
    internal const int ReplyDays = 14, TrialStarts = 3, TrialSeries = 5, StartDays = 12 * Week;

    // Change over time
    internal const int WinningAge = 23, WinningTitles = 2, OvertakenAge = 28, BestLooks = 6, BehindLooks = 4, HintLevel = 15;
    internal const double RatingGap = .5;

    // Roles
    internal const int CoverDays = 90, CoverNotice = 7; // Days as IGL for someone who only covers, as long until they can be asked again, and the reminder before the end.
    internal const int VeteranAge = 29, TalentAge = 21; // Years, from and up to.
    internal const int BuilderAcademyAge = 23; // Up to this a Builder goes to the academy over playing time, others up to TalentAge. The game's own limit.
    internal const int LeadMonths = 24, LeadMore = 12, AcademySeats = 10; // The latest end of the contract, what the first offer adds, and the game's limit.
    internal const decimal LeadWage = .90m; // Share of today's wage.
    internal const int TalentDays = 16 * Week; // Without enough maps before a notice, for the one a leader looks after.

    // The talk before an IGL change
    internal const int LongNotice = 14, ShortNotice = 7, NextDay = 1; // Days from the talk to the first day of the change: someone who wants to keep the role, someone who doesn't mind, everybody else.
    internal const int DealDays = 28; // From that day to the last one.
    internal const int ReturnDays = 28; // From the day after a change, to give the role back, answer the letter or win.
    internal const int WinsToSettle = 2, MoraleFloor = 4; // Won official series, and the state nobody is taken below: Nervous.
    internal const int OneStep = 1, TwoSteps = 2, ThreeSteps = 3; // What a change costs in the game's steps of morale. PersonIgl.Costs says whom.
    internal const int HoldDays = 28, LongHoldDays = 56; // From the day after a change, without the game's own recovery of morale. The long one is for an IGL who loses three steps.
    internal const int BreakMonths = 12;
    internal const int KeptChanges = 10, KeptSeries = 10, KeptMonths = 24, FewestTogether = 10; // How much the record keeps, and the series two players need to stay in it once they have parted.

    internal const int Rule = 1;
    internal const double DistanceWeight = .8, DrawWeight = .6, Lean = .55, Limit = 2.5, Ceiling = 19;

    internal readonly record struct Line(double Slope, double Intercept, double Spread);

    internal const int FewestPeople = 30; // For a line of the career's own.
    internal const double LeastSpread = .5;

    // Only for a group with fewer people than that. In PersonTrait order. FromFaceIt only chooses the line for the attribute.
    internal static readonly (AttributeType Attribute, Line Usual, Line Marked)[] Lines =
    {
        (AttributeType.Loyalty,          new(.736,  .82, 2.50), new(.681, 2.72, 1.62)),
        (AttributeType.StressResistance, new(1.052,-.46, 2.13), new(.703, 2.51, 1.60)),
        (AttributeType.Conflict,         new(.944,  .79, 2.67), new(.633, 3.18, 1.62)),
        (AttributeType.Leader,           new(.034, 5.55, 4.17), new(.258, 7.47, 1.90))
    };
}
