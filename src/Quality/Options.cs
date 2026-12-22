using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

public enum FundsChoice { AskMe, Transfers, Wages, Marketing, Operating }
public enum OfferChoice { AskMe, Decline, Accept }
public enum LegalChoice { AskMe, PayFine, GoToCourt }
public enum ConfirmChoice { AskMe, Confirm }
public enum HealthChoice { AskMe, Acknowledge }
public enum PhysioChoice { AskMe, LetThemRecover, AssessFirst, KeepPlaying }
public enum TrainingChoice { Off, FillEmpty, WeakestSkills }

/// <summary>The player's choices and what they mean for each prompt. Stored in BepInEx/config, never in a save.</summary>
internal sealed class Options
{
    private const string Section = "Skip day";
    private static readonly string[] Otherwise = { "Ask me", "Decline" };
    private readonly ConfigEntry<FundsChoice> _funds;
    private readonly ConfigEntry<OfferChoice> _scouts, _flights, _hotels, _promotions, _staff, _benched;
    private readonly ConfigEntry<LegalChoice> _legal;
    private readonly ConfigEntry<ConfirmChoice> _income, _sponsorGoals, _terms;
    private readonly ConfigEntry<HealthChoice> _health;
    private readonly ConfigEntry<PhysioChoice> _physio;
    private readonly ConfigEntry<OfferChoice> _vacations, _raises, _raisesElse;
    private readonly OnlyIf<int> _raisesIf;
    private readonly ConfigEntry<TrainingChoice> _training;
    private readonly OnlyIf<ChatQuestion> _flightsIf, _hotelsIf;
    private readonly OnlyIf<LawsuitCase> _fineIf;
    private readonly ConfigEntry<OfferChoice> _flightsElse, _hotelsElse;
    private readonly ConfigEntry<LegalChoice> _fineElse;

    internal Options(ConfigFile file)
    {
        _funds = file.Bind(Section, "UnallocatedFunds", FundsChoice.AskMe, "Budget that receives as much unallocated money as fits.");
        _scouts = Offer("ScoutTips", "Answer to scouts suggesting a player. Accept opens the transfer offer, so the skip stops there.");
        _flights = Offer("BusinessClassFlights", "Answer to the business-class travel offer.");
        _hotels = Offer("FiveStarHotels", "Answer to the five-star hotel offer.");
        _promotions = Offer("PromotionalEvents", "Answer to promotional weeks, photoshoots, charity streams and social media days.");
        _staff = Offer("StaffRequests", "Answer to staff asking for training, sponsors, transfer budget or new equipment.");
        _benched = Offer("BenchedPlayers", "Answer to players asking for playing time. Decline tells them to be patient.");
        _health = file.Bind(Section, "HealthNotices", HealthChoice.AskMe, "Acknowledge a player or staff member reporting illness or injury.");
        _physio = file.Bind(Section, "InjuryTreatment", PhysioChoice.AskMe, "Answer to the physiotherapist about an injured player.");
        _vacations = Offer("VacationRequests", "Answer to players and staff asking for time off.");
        _raises = Offer("WageDemands", "Answer to players asking for a higher monthly wage.");
        _raisesIf = new(file, Section, "WageDemands", Facts.Budgets<int>().Prepend(new("Monthly raise", amount => amount)), atLeast: false);
        _raisesElse = Offer("WageDemandsOtherwise", "Answer when the condition for accepting isn't met.");
        _terms = file.Bind(Section, "AgreedTerms", ConfirmChoice.AskMe, "Confirm signings and renewals on the terms you offered.");
        _legal = file.Bind(Section, "LegalCases", LegalChoice.AskMe, "What to do with a legal case.");
        _income = file.Bind(Section, "IncomeEmails", ConfirmChoice.AskMe, "Confirm monthly media revenue and sponsor emails.");
        _sponsorGoals = file.Bind(Section, "SponsorGoalRewards", ConfirmChoice.AskMe, "Claim rewards for completed sponsor goals.");
        _training = file.Bind(Section, "TrainingPlans", TrainingChoice.Off, "Fills in training plans for players in both teams. WeakestSkills also changes plans you made yourself.");

        _flightsIf = new(file, Section, "BusinessClassFlights", Facts.Budgets<ChatQuestion>());
        _hotelsIf = new(file, Section, "FiveStarHotels", Facts.Budgets<ChatQuestion>());
        _fineIf = new(file, Section, "LegalCases", Facts.Budgets<LawsuitCase>().Prepend(new("The fine", c => c.FineAmount / 2)), atLeast: false);
        _flightsElse = Offer("BusinessClassFlightsOtherwise", "Answer when the condition for accepting isn't met.");
        _hotelsElse = Offer("FiveStarHotelsOtherwise", "Answer when the condition for accepting isn't met.");
        _fineElse = file.Bind(Section, "LegalCasesOtherwise", LegalChoice.GoToCourt, "What to do when the condition for paying isn't met.");

        ConfigEntry<OfferChoice> Offer(string key, string description) => file.Bind(Section, key, OfferChoice.AskMe, description);
    }

    internal void AddPage()
    {
        static string Offer(OfferChoice v) => v == OfferChoice.AskMe ? "Ask me" : v.ToString();

        ModMenu.Page(Plugin.Id, "Quality").SubPage("Skip day")
            .Note("Answers routine prompts when you press Continue or skip. \"Ask me\" keeps the game's normal prompt.")
            .Group(() => Iamgri.IsHere, page => page
                .Note("The iamgri mod can share out sponsor income itself. With its Realism Pack it also books flights and hotels, and scouts send no tips. Those options then have nothing to answer."))
            .Header("Money")
            .EnumChoice("Unallocated funds go to", _funds, v => v == FundsChoice.AskMe ? "Ask me" : v.ToString())
            .EnumChoice("Income and sponsor emails", _income, v => v == ConfirmChoice.AskMe ? "Ask me" : "Confirm")
            .EnumChoice("Sponsor goal rewards", _sponsorGoals, v => v == ConfirmChoice.AskMe ? "Ask me" : "Claim")
            .EnumChoice("Legal cases", _legal, v => v switch { LegalChoice.PayFine => "Pay the fine", LegalChoice.GoToCourt => "Go to court", _ => "Ask me" },
                "The fine is half the claim. You are asked if the budget can't cover it.")
            .OnlyIf("   Pay only if", _fineIf, () => _legal.Value == LegalChoice.PayFine)
            .Group(() => _legal.Value == LegalChoice.PayFine && _fineIf.IsSet, page => page
                .Choice("   otherwise", new[] { "Ask me", "Go to court" }, () => _fineElse.Value == LegalChoice.GoToCourt ? 1 : 0, i => _fineElse.Value = i == 1 ? LegalChoice.GoToCourt : LegalChoice.AskMe).Resets(_fineElse))
            .Header("Travel and events")
            .EnumChoice("Business-class flights", _flights, Offer)
            .OnlyIf("   Accept only if", _flightsIf, () => _flights.Value == OfferChoice.Accept)
            .Group(() => _flights.Value == OfferChoice.Accept && _flightsIf.IsSet, page => page.Choice("   otherwise", Otherwise, () => (int)_flightsElse.Value, i => _flightsElse.Value = (OfferChoice)i).Resets(_flightsElse))
            .EnumChoice("Five-star hotels", _hotels, Offer)
            .OnlyIf("   Accept only if", _hotelsIf, () => _hotels.Value == OfferChoice.Accept)
            .Group(() => _hotels.Value == OfferChoice.Accept && _hotelsIf.IsSet, page => page.Choice("   otherwise", Otherwise, () => (int)_hotelsElse.Value, i => _hotelsElse.Value = (OfferChoice)i).Resets(_hotelsElse))
            .EnumChoice("Promotional events", _promotions, Offer, "Promo weeks, photoshoots, streams and social media. Players miss training while away.")
            .Header("People")
            .EnumChoice("Scout player tips", _scouts, Offer, "Accept opens the offer window, so the skip stops there.")
            .EnumChoice("Staff requests", _staff, Offer, "Training, sponsors, transfer budget and equipment. Accept is a promise you still have to keep.")
            .EnumChoice("Benched players", _benched, v => v switch { OfferChoice.Decline => "Be patient", OfferChoice.Accept => "Promise to play", _ => "Ask me" },
                "Players told to be patient too often ask to leave.")
            .EnumChoice("Sick or injured", _health, v => v == HealthChoice.Acknowledge ? "Acknowledge" : "Ask me")
            .EnumChoice("Physio about an injury", _physio, v => v switch
            {
                PhysioChoice.LetThemRecover => "Let them recover", PhysioChoice.AssessFirst => "Assess first",
                PhysioChoice.KeepPlaying => "Keep playing", _ => "Ask me",
            }, "Let them recover starts physiotherapy.")
            .EnumChoice("Vacation requests", _vacations, Offer, "Accept confirms a week off for the player or staff member.")
            .EnumChoice("Pay raises", _raises, Offer, "Accept changes the monthly wage straight away. You are asked if the wage budget can't cover payroll.")
            .OnlyIf("   Accept only if", _raisesIf, () => _raises.Value == OfferChoice.Accept)
            .Group(() => _raises.Value == OfferChoice.Accept && _raisesIf.IsSet, page => page.Choice("   otherwise", Otherwise, () => (int)_raisesElse.Value, i => _raisesElse.Value = (OfferChoice)i).Resets(_raisesElse))
            .EnumChoice("Agreed contracts", _terms, v => v == ConfirmChoice.Confirm ? "Confirm" : "Ask me",
                "Signings and renewals on your terms. You are asked if the squad or budget has no room.")
            .Header("Training")
            .EnumChoice("Training plans", _training, v => v switch { TrainingChoice.FillEmpty => "Fill empty plans", TrainingChoice.WeakestSkills => "Train weakest skills", _ => "Leave to me" },
                "Covers both teams, for each trainer you employ. Train weakest skills keeps every plan up to date, including ones you set yourself.");
    }

    /// <summary>Runs before each day is worked out, so the plans count for that day.</summary>
    internal void FillTraining()
    {
        if (_training.Value == TrainingChoice.Off) return;
        var plans = Training.Fill(_training.Value == TrainingChoice.WeakestSkills);
        if (plans > 0) Skips.Note(Plugin.Id, $"Set {plans} training plans");
    }

    internal BudgetType? FundsTarget => _funds.Value switch
    {
        FundsChoice.Transfers => BudgetType.TRANSFER,
        FundsChoice.Wages => BudgetType.WAGE,
        FundsChoice.Marketing => BudgetType.MARKETING,
        FundsChoice.Operating => BudgetType.OPERATIONAL,
        _ => null,
    };

    internal bool ClaimSponsorGoals => _sponsorGoals.Value == ConfirmChoice.Confirm;

    internal OfferReply Answer(PendingOffer offer) =>
        _terms.Value == ConfirmChoice.Confirm && offer.Kind == OfferKind.TermsAgreed && SkipDeals.CanConfirm(offer)
            ? OfferReply.Accept : OfferReply.Leave;

    internal ChatReply Answer(ChatQuestion question)
    {
        switch (question.Subject)
        {
            case DialogSubject.user_sick:
            case DialogSubject.user_injured:
                return _health.Value == HealthChoice.Acknowledge ? ChatReply.Maybe : ChatReply.Leave;
            case DialogSubject.treatment_of_the_injured:
                return _physio.Value switch
                {
                    PhysioChoice.LetThemRecover => ChatReply.Yes,
                    PhysioChoice.AssessFirst => ChatReply.Maybe,
                    PhysioChoice.KeepPlaying => ChatReply.No,
                    _ => ChatReply.Leave,
                };
            case DialogSubject.vacation:
                return Reply(_vacations);
            case DialogSubject.wage_demand:
                if (_raises.Value == OfferChoice.AskMe || question.Author?.TryCast<DataPlayer>() is not { } player) return ChatReply.Leave;
                if (_raises.Value == OfferChoice.Decline) return ChatReply.No;
                return SkipDeals.AffordableRaise(player, question.About) is int amount
                    ? Reply(Limited(_raises, _raisesIf, _raisesElse, amount)) : ChatReply.Leave;
            case DialogSubject.business_class_tickets:
                return IfAffordable(Limited(_flights, _flightsIf, _flightsElse, question), FinanceType.TICKETS, FinancesEventEngine.Instance._businessTicketsPrice);
            case DialogSubject.five_star_hotel:
                return IfAffordable(Limited(_hotels, _hotelsIf, _hotelsElse, question), FinanceType.HOTEL, FinancesEventEngine.Instance._fiveHotelPrice);
            case DialogSubject.training_stopped_due_to_event:
            case DialogSubject.photoshoot:
            case DialogSubject.charity_stream:
            case DialogSubject.social_media_promotion:
                return Reply(_promotions);
            case DialogSubject.technical_training_of_the_team:
            case DialogSubject.psychology_training_of_the_team:
            case DialogSubject.physio_training_of_the_team:
            case DialogSubject.sponsors_needed:
            case DialogSubject.sponsors_better:
            case DialogSubject.increase_the_transfer_budget:
            case DialogSubject.purchasing_new_peripherals:
                return Reply(_staff);
            case DialogSubject.bench_sitting:
                return Reply(_benched);
            case DialogSubject.fire_sale_news:
            case DialogSubject.form_surge_interest:
            case DialogSubject.contract_expiry_interest:
                // Players can raise some of these themselves; only scout tips are automated.
                return question.IsFrom(StaffRole.Scout) ? Reply(_scouts) : ChatReply.Leave;
            default:
                return ChatReply.Leave;
        }
    }

    internal EmailReply Answer(DataEmail email)
    {
        var lawsuit = email.Content.TryCast<LawsuitEmailContent>();
        if (lawsuit != null)
            return (_legal.Value == LegalChoice.PayFine ? _fineIf.Decide(lawsuit.LawsuitData, LegalChoice.PayFine, _fineElse.Value == LegalChoice.GoToCourt ? LegalChoice.GoToCourt : LegalChoice.AskMe, LegalChoice.AskMe) : _legal.Value) switch
            {
                // The game's two buttons: confirm goes to court, the other settles for half the claim.
                LegalChoice.GoToCourt => EmailReply.Confirm,
                LegalChoice.PayFine when Money.CanAfford(FinanceType.LAWSUIT, lawsuit.LawsuitData.FineAmount / 2) => EmailReply.Cancel,
                _ => EmailReply.Leave,
            };

        // Monthly media revenue, sponsor income and sponsor contract news. These have only a Confirm button.
        var isNotice = email.Content.TryCast<BudgetTypeContent>() != null
            || email.Content.TryCast<SponsorTypeContent>() != null
            || email.Content.TryCast<AcknowledgementContent>() != null;
        return isNotice && _income.Value == ConfirmChoice.Confirm ? EmailReply.Confirm : EmailReply.Leave;
    }

    /// <summary>Accept only counts while its condition is met. A condition with a mistake in it leaves the prompt to the player.</summary>
    private static OfferChoice Limited<T>(ConfigEntry<OfferChoice> option, OnlyIf<T> condition, ConfigEntry<OfferChoice> otherwise, T question) =>
        option.Value == OfferChoice.Accept ? condition.Decide(question, OfferChoice.Accept, otherwise.Value == OfferChoice.Decline ? OfferChoice.Decline : OfferChoice.AskMe, OfferChoice.AskMe) : option.Value;

    private static ChatReply Reply(ConfigEntry<OfferChoice> option) => Reply(option.Value);

    private static ChatReply Reply(OfferChoice choice) => choice switch
    {
        OfferChoice.Accept => ChatReply.Yes,
        OfferChoice.Decline => ChatReply.No,
        _ => ChatReply.Leave,
    };

    /// <summary>Never pushes a budget below zero; the player gets the normal prompt instead.</summary>
    private static ChatReply IfAffordable(OfferChoice option, FinanceType cost, int price)
    {
        var reply = Reply(option);
        return reply == ChatReply.Yes && !Money.CanAfford(cost, price) ? ChatReply.Leave : reply;
    }
}
