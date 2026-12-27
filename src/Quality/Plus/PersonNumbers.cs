namespace Quality;

internal static class PersonNumbers
{
    internal const int Week = 7, HalfYear = 6, Year = 12, Fall = 15, Looks = 3, Top = 10, Losses = 6;
    internal const int AgreementDays = 26 * Week, LongerDays = 18 * Week,Step = 1, RoundClause = 1000;
    internal const int Short = 18, Long = 24, SharedMaps = 10, RoundWage = 100, WatchDays = 30;
    internal const double LengthMore = .10, ClauseLimit = 2, TeamCut = .10, PlaceCut = .20, CoreCut = .30;
    internal const decimal StayLong = .90m, StayShort = 1.10m;

    // Roles
    internal const int CoverDays = 90, CoverNotice = 7; // Days as IGL for someone who only covers, as long until they can be asked again, and the reminder before the end.
    internal const int VeteranAge = 29, TalentAge = 21; // Years, from and up to.
    internal const int LeadMonths = 24, LeadMore = 12, AcademySeats = 10; // The latest end of the contract, what the first offer adds, and the game's limit.
    internal const decimal LeadWage = .90m; // Share of today's wage.
    internal const int TalentDays = 16 * Week; // Without enough maps before a notice, for the one a leader looks after.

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
