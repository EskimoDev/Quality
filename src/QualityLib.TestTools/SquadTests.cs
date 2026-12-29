using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class SquadTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("ratings: squad cards", Mod, Cards);
        Tests.BuiltIn("cheats: academy move", Mod, Move, fresh: true);
        Tests.BuiltIn("cheats: academy offers", Mod, AcademyOffers, fresh: true);
        Tests.BuiltIn("mail: contract counter-offers", Mod, Terms);
        Tests.BuiltIn("mail: a fee never becomes a wage", Mod, FeeStaysAFee, fresh: true);
    }

    private static IEnumerable<Wait> Cards()
    {
        SkipIf(!Ratings.OnGamePages, "the game's pages are using another rating");
        DataPlayer? player = null;
        for (var day = 0; day <= 14; day++)
        {
            var today = new DateTime(GlobalValues.CurrentDate.Ticks);
            player = Ratings.InTournaments(new(today.Year, 1, 1), today)
                .Where(p => p.Value.Maps > 0).Select(p => DataPlayers.Get(p.Key))
                .FirstOrDefault(p => p != null && !string.IsNullOrEmpty(p.TeamId) && DataTeams.Get(p.TeamId)?.IsAcademy == false
                    && PlayerSquadCard.LoadYearFigure(p.Id) == PlayerSquadCard.YearFigure.Kda);
            if (player != null || day == 14) break;
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        }
        if (player == null) throw new TestFailed("no squad player has played a map this year");
        var now = new DateTime(GlobalValues.CurrentDate.Ticks);
        var stats = Ratings.InTournaments(player, new(now.Year, 1, 1), now);
        GamePages.Open("squad");
        yield return PageReady("squad", 0.5f);
        var page = Active<SquadWindow>().First();
        var before = page._teamId;
        try
        {
            page._teamId = player.TeamId;
            foreach (var on in new[] { true, false })
            {
                Set(Mod, "HltvStyle", on);
                page.Renew();
                var card = Active<PlayerSquadCard>().First(c => c._player?.Id == player.Id);
                if (on)
                {
                    var tooltip = CreatorDataEmails.Emails.GetPlayerYearRatingTooltip(now.Year, card._thisYear.Maps);
                    Check(card._kdaTooltip._statusText.StartsWith(tooltip), "the game still explains KDA on the rating");
                    Same($"RATING {now.Year}", card._kdaLabel.text, "the figure on the squad card");
                    Same(stats.Rating.ToString("F2", CultureInfo.InvariantCulture), card._kdaValue.text, "the yearly rating");
                    Same(Panel.Color(Cell.Rating(stats.Rating).Tone), card._kdaValue.color, "the rating colour");
                }
                else Check(card._kdaLabel.text.Contains("KDA"), "the card didn't go back to KDA");
            }
        }
        finally
        {
            page._teamId = before;
            page.Renew();
            GamePages.Open("home");
        }
    }

    private static IEnumerable<Wait> Move()
    {
        var club = GlobalValues.DataTeam;
        var academy = Experiments.Academy();
        var player = club.GetMainSquadPlayers()[0];
        var birth = player.BirthDate;
        try
        {
            player.BirthDate = GlobalValues.CurrentDate.AddMonths(-360);
            GamePages.Open("squad");
            yield return PageReady("squad", 0.5f);
            Set(Mod, "Cheats:Enabled", true);
            foreach (var (cheats, anyAge) in new[] { (true, false), (false, true), (true, true) })
            {
                Set(Mod, "AcademyAnyAge", anyAge);
                Set(Mod, "Cheats:Enabled", cheats);
                Active<SquadWindow>().First().Renew();
                var card = Active<PlayerSquadCard>().First(c => c._player?.Id == player.Id);
                Same(cheats && anyAge, card._addToAcademy.activeSelf, "the button for a 30-year-old");
                Same(30, player.Age, "the age outside the card");
                if (cheats && anyAge) Check(card.HasAcademyRoomNow(), "the click was refused");
                card.MovePlayerToAcademy();
                Same(cheats && anyAge ? academy.Id : club.Id, player.TeamId, "the team after the move");
            }
        }
        finally
        {
            player.BirthDate = birth;
            GamePages.Open("home");
        }
    }

    private static IEnumerable<Wait> AcademyOffers()
    {
        var academy = Experiments.Academy();
        var player = Experiments.Players().First(p => p.Age >= 24 && DataTeams.Get(p.TeamId)?.IsAcademy == false);
        Set(Mod, "Cheats:Enabled", true);
        foreach (var on in new[] { true, false })
        {
            Set(Mod, "AcademyAnyAge", on);
            Check(WillingnessCalculator.RefusesAcademyOutright(player), "an unrelated club also got the cheat");
            Same(!on, ContractEngine.RefusesAcademyDestination(player, true), "the transfer age block");
            Same(on ? MarketVerdict.Allowed : MarketVerdict.TooOldForAcademy, MarketBook.MayJoinAcademy(player, academy), "the market verdict");
            var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(5), 60, player, GlobalValues.TeamId, 20000, 1, TypeContract.FULLTIME, 0)
            {
                ToAcademy = true, RoundNumber = 2, CounterOffer = 20000, IsPendingContractNegotiation = true,
            };
            DataOffers.ContractOffers.Add(offer);
            ContractEngine.Instance.CreateSigningContractEmail(offer);
            Same(on, Offers.Pending.Any(o => o.Person.Id == player.Id && o.Kind == OfferKind.TermsAgreed), "the reply to a matching academy offer");
            Situation.Clear();
        }
        yield break;
    }

    /// <summary>Haggles over a fee, agrees, and offers terms. The player then asks for something else than money.</summary>
    private static IEnumerable<Wait> FeeStaysAFee()
    {
        Set(Mod, "FillCounterOffers", true);
        Set(Mod, "OfferPage", false); // The game's own window.
        var person = Experiments.Players().First(p => MarketBook.MayAcquire(p) == MarketVerdict.Allowed && MarketBook.MayManagerSignForeigner(p) == MarketVerdict.Allowed);
        var popup = PopupCreator.Instance._popupContractOffer;
        var transfer = new ContractOffer(GlobalValues.CurrentDate.AddDays(5), 24, person, GlobalValues.TeamId, 0, 900_000, TypeContract.FULLTIME, 0) { CounterOffer = 950_000, RoundNumber = 2 };
        DataOffers.TransferOffers.Add(transfer);
        try
        {
            var agreed = new TransferOfferContent(transfer);
            DataEmails.Add(new DataEmail(EmailAuthorFactory.CreateBoardOfDirectorsAuthor(GlobalValues.DataTeam), true, agreed) { IsActive = true, Subject = "Fee agreed" });
            popup.InitAfterTransfer(agreed);
            popup.gameObject.SetActive(true);
            (popup._wageTxt.text, popup._durationTxt.text) = ("12000", "6");
            var before = DataOffers.ContractOffers.Count;
            popup.CreateOffer();
            Same(before + 1, DataOffers.ContractOffers.Count, "contract offers after sending terms");
            var terms = DataOffers.ContractOffers[before];
            Check(terms.CounterOffer < 900_000, $"the fee was carried into the contract as {terms.CounterOffer}");
            (terms.PendingPlayerDemand, terms.PlayerDemandValue, terms.PlayerDemandResolved) = (PlayerDemand.ContractLength, 36, false);
            PopupCreator.Instance.EditContractOffer(new ContractOfferContent(terms));
            Same("12000", popup._wageTxt.text, "the wage in the reply");
            Same("36", popup._durationTxt.text, "the length in the reply");
        }
        finally { popup.gameObject.SetActive(false); }
        yield break;
    }

    private static IEnumerable<Wait> Terms()
    {
        Set(Mod, "OfferPage", false); // The game's own window.
        var team = GlobalValues.DataTeam;
        var player = team.GetMainSquadPlayers()[0];
        var staff = team.GetAllStaffs()[0];
        var popup = PopupCreator.Instance._popupContractOffer;
        foreach (var on in new[] { true, false })
        {
            Set(Mod, "FillCounterOffers", on);
            CheckReply(player, 3000, PlayerDemand.ContractLength, 36, 3000, 36);
            CheckReply(staff, 4000, PlayerDemand.None, 0, 4000, 6);
            CheckReply(player, 0, PlayerDemand.ContractLength, 24, 1000, 24);
            CheckReply(player, 0, PlayerDemand.MinimumWage, 2500, 2500, Math.Max(6, NegotiationEngine.GetMinAcceptableContractMonths(player)));
            CheckReply(player, 0, PlayerDemand.None, 0, 1000, 6);
            var loan = new ContractOffer(GlobalValues.CurrentDate.AddDays(5), 6, player, team.Id, 1000, 50000, TypeContract.LOAN, 6)
                { CounterOffer = 2000, PendingPlayerDemand = PlayerDemand.ContractLength, PlayerDemandValue = 24 };
            try
            {
                PopupCreator.Instance.EditContractOffer(new ContractOfferContent(loan));
                Same(on ? "2000" : "1000", popup._wageTxt.text, "the loan wage");
                Same("6", popup._durationTxt.text, "the agreed loan term");
                popup.InitAfterTransfer(new TransferOfferContent(loan));
                Check(string.IsNullOrEmpty(popup._wageTxt.text), "the transfer quote became a wage");
            }
            finally { popup.gameObject.SetActive(false); }

            void CheckReply(DataUser person, int quote, PlayerDemand demand, int value, int wage, int months)
            {
                var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(5), 6, person, team.Id, 1000, 0, TypeContract.FULLTIME, 0)
                    { CounterOffer = quote, PendingPlayerDemand = demand, PlayerDemandValue = value };
                try
                {
                    PopupCreator.Instance.EditContractOffer(new ContractOfferContent(offer));
                    Same((on ? wage : 1000).ToString(), popup._wageTxt.text, "the wage in the reply");
                    Same((on ? months : 6).ToString(), popup._durationTxt.text, "the length in the reply");
                    Same(1000, offer.Salary, "the previous offer");
                    Same(6, offer.DurationMonth, "the previous term");
                }
                finally { popup.gameObject.SetActive(false); }
            }
        }
        yield break;
    }
}
