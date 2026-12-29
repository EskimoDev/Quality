using System;
using System.Text.Json.Serialization;
using QualityLib;

namespace Quality;

/// <summary>A place in the team that a contract can promise, from low to high.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum PlusPlace { None, Academy, Rotation, Starter }

/// <summary>
/// The one place that answers for a player's character. Every rule of QP Contracts asks here, and nothing here changes anything.
/// </summary>
internal static partial class PlusCharacter
{
    /// <summary>Whether one more start can be promised. Five start, so nobody believes a sixth promise.</summary>
    /// <param name="promised">How many others have that promise.</param>
    internal static bool MayPromiseStarter(int promised) => promised < PlusNumbers.MostStarters;

    /// <summary>
    /// Which place a player expects at your club. Whoever starts today or did until recently, or would be among your five best, expects to start.
    /// Players at an academy, and others up to 18, are fine with an academy.
    /// </summary>
    internal static PlusPlace Expects(DataPlayer player)
    {
        var team = string.IsNullOrEmpty(player.TeamId) ? null : DataTeams.Get(player.TeamId);
        if (team is { IsAcademy: true }) return PlusPlace.Academy;
        // A day on the bench, or a holiday, doesn't change what they expect.
        if (team != null && (team.MainSquad.Contains(player.Id) || DaysBenched(player, team) < PlusNumbers.BenchedDays
            && LoanWatch.DateOf(player.JoinDate) is { Year: > 1 } joined && LoanWatch.DateOf(player.BenchedSinceDate) > joined)) return PlusPlace.Starter;
        if (PlaceAt(player, GlobalValues.DataTeam) == PlusPlace.Starter) return PlusPlace.Starter;
        return player.Age <= PlusNumbers.AcademyAge ? PlusPlace.Academy : PlusPlace.Rotation;
    }

    internal static PlusPlace PlaceAt(DataPlayer player, DataTeam team)
    {
        if (team.IsAcademy) return PlusPlace.Academy;
        var better = 0;
        foreach (var other in team.GetAllPlayers().Snapshot())
            if (other.Id != player.Id && other.Rating >= player.Rating) better++;
        return better < 5 ? PlusPlace.Starter : PlusPlace.Rotation;
    }

    /// <summary>The share of the asked wage a promise takes off. Below 0 they ask more.</summary>
    internal static double LessFor(PlusPlace promised, PlusPlace expected) => promised switch
    {
        PlusPlace.Starter when expected != PlusPlace.Starter => PlusNumbers.StarterLess,
        PlusPlace.Rotation when expected == PlusPlace.Starter => -PlusNumbers.RotationMore,
        _ => 0d,
    };

    /// <summary>No wage makes someone who expects a place in the main team join an academy.</summary>
    internal static bool Refuses(PlusPlace promised, PlusPlace expected) => promised == PlusPlace.Academy && expected != PlusPlace.Academy;

    /// <summary>What a player agrees to in place of a promise that isn't kept. None ends the promise.</summary>
    internal static PlusPlace WayOut(PlusPlace promised) => promised == PlusPlace.Starter ? PlusPlace.Rotation : PlusPlace.None;

    /// <summary>Whether a broken promise makes a player ask to leave. They can still be talked into a new contract.</summary>
    /// <param name="hasClause">With a release clause, that one falls instead.</param>
    internal static bool AsksToLeave(bool hasClause) => !hasClause;

    internal static bool WantsClause(DataPlayer player) =>
        !string.IsNullOrEmpty(player.TeamId) && !DataTeam.IsOwnedByUser(player.TeamId)
        && DataTeams.Get(player.TeamId) is { } club && TeamPage.PlaceOf(club) is > 0 and var place
        && TeamPage.PlaceOf(GlobalValues.DataTeam) > place;

    internal static double LessForClause(int sum, int value, bool wanted)
    {
        if (sum <= 0 || value <= 0) return wanted ? -PlusNumbers.NoClauseMore : 0;
        var ratio = (double)sum / value;
        var steps = PlusNumbers.ClauseSteps;
        if (ratio <= steps[0].Value) return steps[0].Less;
        for (var i = 1; i < steps.Length; i++)
        {
            var (low, from) = steps[i - 1];
            var (high, to) = steps[i];
            if (ratio <= high) return from + (to - from) * (ratio - low) / (high - low);
        }
        return 0;
    }

    internal static bool Stays(DataPlayer player, PlusClauses.Renewal answer, PlusClauses.Bid bid)
    {
        if (PersonCharacter.Final(player.Id) || PersonCharacter.Refuses(player.Id)) return false;
        var place = PlusPlaces.IsOn && answer.Terms.Promise.Place != PlusPlace.None
            ? answer.Terms.Promise.Place : PlaceAt(player, DataTeams.Get(player.TeamId));
        return answer.Wage >= StayWage(player, bid.Wage, answer.Months) && place >= bid.Place;
    }

    /// <summary>
    /// Whether one of the world's best would join your club from another one, and whether a scout can be sure of it. Not for free agents. The lowest
    /// bar of those that fit counts, and they are never added.
    /// </summary>
    internal static (bool Yes, bool IsClear) Joins(DataPlayer player, PlusContracts.Terms? terms = null, bool twoComingAlong = false)
    {
        if (Standing(player) is not { } star) return (true, true);
        var bar = Math.Min(star.Bar, Route(player, terms, star.Normal));
        if (twoComingAlong) bar = Math.Min(bar, star.Normal - PersonNumbers.CoreCut);
        return (star.Share >= bar, Math.Abs(star.Share - bar) > PlusNumbers.ScoutUnsure);
    }

    private static (double Normal, double Bar, double Share)? Standing(DataPlayer player)
    {
        if (DataTeams.Get(player.TeamId) is not { ERS: > 0 } club) return null;
        // The game counts how many are better, so the best has 0.
        var place = CaliberGate.CaliberRankOf(player.Rating, CaliberGate.BuildActiveRatingsDesc()) + 1;
        if (place > PlusNumbers.StarPlaces) return null;

        var steps = Math.Max(0d, place - PlusNumbers.TopStarPlaces) / (PlusNumbers.StarPlaces - PlusNumbers.TopStarPlaces);
        var bar = PlusNumbers.TopStarShare + (PlusNumbers.LastStarShare - PlusNumbers.TopStarShare) * steps;
        var normal = bar;
        if (WantsAway(player, club)) bar = normal * PlusNumbers.UnhappyFactor;
        return (normal, bar, (double)GlobalValues.DataTeam.ERS / club.ERS);
    }

    private static bool WantsAway(DataPlayer player, DataTeam club) =>
        player.WantsTransfer && LoanWatch.DateOf(player.WantsTransferExpiry) > LoanWatch.DateOf(GlobalValues.CurrentDate)
        || ContractHelper.GetContractMonthsRemaining(player) <= PlusNumbers.LastMonths
        || DaysBenched(player, club) >= PlusNumbers.BenchedDays || CoreBuyouts.IsLeftBehind(player);

    /// <summary>How long someone has been on the bench, or null if they aren't or the game doesn't know.</summary>
    internal static int? DaysBenched(DataPlayer player, DataTeam club) =>
        DataPlayer.IsOnBench(club, player) && LoanWatch.DateOf(player.BenchedSinceDate) is { Year: > 1 } since ? (LoanWatch.DateOf(GlobalValues.CurrentDate) - since).Days : null;
}
