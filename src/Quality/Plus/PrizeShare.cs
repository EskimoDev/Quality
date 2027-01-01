using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

internal enum PrizeKept { All, Half, Fifth }

/// <summary>What the club keeps of its prize money, what a good event does for the players, and the yearly payment for the audience.</summary>
internal static partial class Finances
{
    private const int GoodPlace = 4;
    private const double PerViewer = 50; // Dollars, times the square root of a year's viewers.

    private static ConfigEntry<PrizeKept> _kept = null!;

    private static double KeptPart => _kept.Value switch { PrizeKept.All => 1, PrizeKept.Fifth => 0.2, _ => 0.5 };

    /// <summary>Whether the setting leaves the players a part of the club's prize money.</summary>
    internal static bool TakesShare => KeptPart < 1;
    /// <summary>The same, while it is on in this career.</summary>
    internal static bool SharesPrizes => IsActive && TakesShare;

    /// <summary>
    /// The game calls this only for the player's main team and academy, once for each tournament. It books the money of the row, so the row has the
    /// club's part meanwhile. <see cref="WholePrize"/> puts the prize back, which everything else shows.
    /// </summary>
    private static void SharePrize(TournamentFinalData finalData, ref string description, out int? __state)
    {
        __state = null;
        try
        {
            if (!SharesPrizes || finalData is not { Money: > 0 and var money }) return;
            var kept = (int)Math.Round(money * KeptPart);
            var text = $"{description}. " + T($"The players get {Deal.Money(money - kept)} of {Deal.Money(money)}.");
            __state = money;
            finalData.Money = kept;
            description = text;
        }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    private static void WholePrize(TournamentFinalData finalData, int? __state)
    {
        try { if (__state is { } money) finalData.Money = money; }
        catch (Exception e) { Plugin.Logger.LogError(e); }
    }

    /// <summary>One step of morale, the least the game gives for a win against an equal, for those who played and got a share.</summary>
    private static void Cheer(DataTournament tournament, DataTeam team)
    {
        if (!TakesShare || tournament.PlayersStats is not { } played
            || tournament.FinalList.Snapshot().FirstOrDefault(f => f?.TeamId == team.Id) is not { Place: >= 1 and <= GoodPlace, Money: > 0 }) return;
        foreach (var player in team.GetAllPlayers().Snapshot())
            if (played.TryGetValue(player.Id, out var part) && part?.TeamId == team.Id && part.Stats is { MapPlayed: > 0 }) Shift(player, 1, MentalChangeReason.FinancialBonus);
    }

    /// <summary>At most once a day for each reason. The person's own history knows it even if our file is older than the game's.</summary>
    private static void Shift(DataUser person, int step, MentalChangeReason reason)
    {
        if (person.MentalStatus is not { } mood
            || mood._history.Snapshot().Any(c => c.Reason == reason && c.IsRising == (step > 0) && Day(LoanWatch.DateOf(c.Date)) == Today)) return;
        person.ApplyMentalShift(step, reason);
    }

    internal static bool IsAudience(DataTransaction booking) => booking.Description?.Contains("[QP:audience:") == true;

    /// <summary>For the viewers of last year, and only for the days it was on.</summary>
    private static void PayAudience(Book book, DataTeam club)
    {
        var year = Date(Today).Year - 1;
        var first = new DateTime(year, 1, 1);
        var viewers = Watched(first, Year).Clubs.GetValueOrDefault(club.Id)?.Sum() ?? 0;
        var sum = Rounded(PerViewer * Math.Sqrt(viewers) * PartOn(book, first, Year));
        if (!Pay(sum, T($"Audience payment for {year}"), $"[QP:audience:{year}]")) return;
        Emails.Send(T($"Audience payment: {Deal.Money(sum)}"),
            T($"The tournaments share what they earned from broadcasts. {viewers:N0} people watched your matches in {year}, and the club gets {Deal.Money(sum)} for it."));
    }
}
