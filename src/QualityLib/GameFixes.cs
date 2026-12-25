namespace QualityLib;

/// <summary>The faults of the game that this library puts right by itself, all with one switch.</summary>
public static class GameFixes
{
    private static bool _on = true;

    /// <summary>On from the start. What was already put right stays that way when it is switched off.</summary>
    public static bool On
    {
        get => _on;
        set
        {
            _on = value;
            AcademyClosingPatch.Enabled = TournamentMvpGoalPatch.Enabled = LoanContractDates.Enabled = RetiringNotice.Enabled =
                AcademyPromises.Enabled = MissedNotices.Enabled = ClosedOffers.Enabled = value;
        }
    }
}
