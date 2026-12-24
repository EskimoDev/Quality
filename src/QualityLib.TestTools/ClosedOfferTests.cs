using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Offers the game closes because the player's contract ended first. The game itself ends the contract and closes the offer.</summary>
internal static class ClosedOfferTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("native: closed offer, who gets an email", Mod, () => LoanContractDateTests.WithCleanCareer(Cases), fresh: true);
        Tests.BuiltIn("native: closed offer on a played day", Mod, () => LoanContractDateTests.WithCleanCareer(PlayedDay), fresh: true);
    }

    /// <summary>Young, so that the end of the contract isn't the end of the career, and from a club that can spare them.</summary>
    private static List<DataPlayer> Candidates() => Experiments.Players().Where(p => !p.Retired && !p.WillRetire && p.Age < 23
        && p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME } && !DataOffers.ReturnIsUserInTransfers(p)
        && DataTeams.Get(p.TeamId)?.GetAllPlayers().Count > 5).ToList();

    /// <summary>Emails with the player in the subject and a link to them. A scout's report can link to them too, but names nobody in its subject.</summary>
    private static List<DataEmail> About(DataPlayer player)
    {
        var (name, link) = (LinkFormatter.DisplayName(player), Emails.Link(player));
        return DataEmails.Emails.Snapshot().Where(e => e.Subject?.Contains(name) == true && e.Body?.Contains(link) == true).ToList();
    }

    private static ContractOffer Offer(DataPlayer player, string buyer, bool toAcademy = false)
    {
        var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(5), 24, player, buyer, player.Contract.Salary, 50_000, TypeContract.FULLTIME, 0)
        {
            TeamOutput = player.TeamId, ToAcademy = toAcademy,
        };
        DataOffers.TransferOffers.Add(offer);
        return offer;
    }

    private static void EndContract(DataPlayer player)
    {
        ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired);
        Check(string.IsNullOrEmpty(player.TeamId) && !player.Retired, "the game didn't make the player a free agent");
    }

    /// <summary>Ends the contract, lets the game look at its due offers and finishes the day. Returns the new emails about the player.</summary>
    private static List<DataEmail> Close(DataPlayer player, ContractOffer offer, Action? laterThatDay = null)
    {
        EndContract(player);
        var before = About(player).Count;
        offer.CheckDate = GlobalValues.CurrentDate;
        Check(offer.IsActiveNegolations, "the offer was closed before the day of the answer");
        ContractEngine.Instance.TickDueTransferOfferReplies();
        Check(!offer.IsActiveNegolations, "the game didn't close the offer");
        laterThatDay?.Invoke();
        // A second look at the offers and a second end of the day must not send another one.
        DayAdvance.HasBegun();
        ContractEngine.Instance.TickDueTransferOfferReplies();
        DayAdvance.HasBegun();
        return About(player).Skip(before).ToList();
    }

    private static IEnumerable<Wait> Cases()
    {
        var club = GlobalValues.TeamId;
        var players = Candidates().Take(7).ToList();
        Same(7, players.Count, "young players at other clubs");
        var other = Experiments.Rivals().First(t => t.GetAllPlayers().Count <= 8 && players.All(p => p.TeamId != t.Id));
        try
        {
            ClosedOffers.Enabled = false;
            Same(0, Close(players[0], Offer(players[0], club)).Count, "emails without the fix");
            ClosedOffers.Enabled = true;

            var sent = Close(players[1], Offer(players[1], club));
            Same(1, sent.Count, "emails about an offer of the club");
            Check(!sent[0].IsActive && !sent[0].IsRead, "the email holds up the day or is already read");
            Same(1, Close(players[2], Offer(players[2], club, toAcademy: true)).Count, "emails about an offer for the academy");

            Same(0, Close(players[3], Offer(players[3], other.Id)).Count, "emails about another club's offer");
            Same(0, Close(players[4], Offer(players[4], club), () => RetirementRoll.ForceRetire(players[4])).Count, "emails about a player who has retired");
            Check(players[4].Retired, "the game didn't retire the player");
            Same(0, Close(players[5], Offer(players[5], club), () => ContractEngine.CreateNewContractPlayer(Deal(players[5], 0))).Count, "emails about a player who signed elsewhere that day");
            Same(other.Id, players[5].TeamId, "the player's new club");
            Same(0, Close(players[6], Offer(players[6], club), () => DataOffers.ContractTransfers.Add(Deal(players[6], 5))).Count, "emails about a player who has agreed to join another club");
        }
        finally { ClosedOffers.Enabled = true; }
        yield break;

        ContractOffer Deal(DataPlayer player, int days) => new(GlobalValues.CurrentDate.AddDays(days), 24, player, other.Id, 5000, 0, TypeContract.FULLTIME, 0) { TeamOutput = "" };
    }

    /// <summary>An offer made as the offer window does it, and a real day until the club would have answered.</summary>
    private static IEnumerable<Wait> PlayedDay()
    {
        DataPlayer? player = null;
        ContractOffer? offer = null;
        // The game doesn't allow an offer for everyone. The weakest are the least likely to find a new club on the same day.
        foreach (var candidate in Candidates().OrderBy(p => p.PrRating).Take(40))
        {
            ContractEngine.Instance.CreateTransferOffer(candidate, TypeContract.FULLTIME, 0, 50_000, GlobalValues.CurrentDate.AddDays(5), false);
            if (Experiments.Newest(DataOffers.TransferOffers) is not { } made || made.UserId != candidate.Id) continue;
            (player, offer) = (candidate, made);
            break;
        }
        if (player == null || offer == null) throw new TestFailed("the game took no offer for any of 40 players");

        EndContract(player);
        offer.CheckDate = GlobalValues.CurrentDate.AddDays(1);
        var before = About(player).Count;
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;

        Check(!offer.IsActiveNegolations, "the game didn't close the offer");
        SkipIf(!string.IsNullOrEmpty(player.TeamId) || player.Retired || DataOffers.ReturnIsUserInTransfers(player), "the player found a new club or retired on the same day");
        Same(1, About(player).Count - before, "emails after the day of the answer");
    }
}
