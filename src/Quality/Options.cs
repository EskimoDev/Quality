using System.Collections.Generic;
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
public enum TrainingChoice { Off, FillEmpty, WeakestSkills, RoleSkills }
public enum RequestChoice { AskMe, Decline, Defer, Agree, ListForSale }

/// <summary>The player's choices and what they mean for each prompt. Stored in BepInEx/config, never in a save.</summary>
internal sealed class Options
{
    private const string Section = "Skip day";
    private static readonly string[] Otherwise = { Mark("Ask me"), Mark("Decline") };
    private readonly ConfigEntry<FundsChoice> _funds;
    private readonly ConfigEntry<OfferChoice> _scouts, _flights, _hotels, _promotions, _staff, _benched;
    private readonly ConfigEntry<LegalChoice> _legal;
    private readonly ConfigEntry<ConfirmChoice> _income, _sponsorGoals, _terms;
    private readonly ConfigEntry<HealthChoice> _health;
    private readonly ConfigEntry<PhysioChoice> _physio;
    private readonly ConfigEntry<OfferChoice> _vacations, _raises, _raisesElse;
    private readonly OnlyIf<int> _raisesIf;
    private readonly ConfigEntry<RequestChoice> _renewals, _psychology, _shortSquad, _inactive, _office, _transferRequests;
    private readonly OnlyIf<int> _renewalsIf, _officeIf;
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
        _raisesIf = new(file, Section, "WageDemands", Facts.Budgets<int>().Prepend(new(T("Monthly raise"), amount => amount)), atLeast: false);
        _raisesElse = Offer("WageDemandsOtherwise", "Answer when the condition for accepting isn't met.");
        _renewals = Request("RenewalRequests", "Answer to players and staff asking to renew, including newcomers.");
        _psychology = Request("PsychologicalHelp", "Answer to the psychologist asking to help a player.");
        _shortSquad = Request("ShortMainSquad", "Answer to a request to fill the starting five.");
        _inactive = Request("InactivePlayers", "Answer to a request to field active players.");
        _office = Request("OfficeComplaints", "Answer to a request to upgrade the office.");
        _transferRequests = Request("TransferRequests", "Answer to players asking to leave. Only ListForSale can put them on the transfer list.");
        _renewalsIf = new(file, Section, "RenewalRequests", Facts.Budgets<int>().Prepend(new(T("Estimated monthly wage"), wage => wage)), atLeast: false);
        _officeIf = new(file, Section, "OfficeComplaints", Facts.Budgets<int>().Prepend(new(T("Office upgrade cost"), cost => cost)), atLeast: false);
        _terms = file.Bind(Section, "AgreedTerms", ConfirmChoice.AskMe, "Confirm signings and renewals on the terms you offered.");
        _legal = file.Bind(Section, "LegalCases", LegalChoice.AskMe, "What to do with a legal case.");
        _income = file.Bind(Section, "IncomeEmails", ConfirmChoice.AskMe, "Confirm monthly media revenue and sponsor emails.");
        _sponsorGoals = file.Bind(Section, "SponsorGoalRewards", ConfirmChoice.AskMe, "Claim rewards for completed sponsor goals.");

        _flightsIf = new(file, Section, "BusinessClassFlights", Facts.Budgets<ChatQuestion>());
        _hotelsIf = new(file, Section, "FiveStarHotels", Facts.Budgets<ChatQuestion>());
        _fineIf = new(file, Section, "LegalCases", Facts.Budgets<LawsuitCase>().Prepend(new(T("The fine"), c => c.FineAmount / 2)), atLeast: false);
        _flightsElse = Offer("BusinessClassFlightsOtherwise", "Answer when the condition for accepting isn't met.");
        _hotelsElse = Offer("FiveStarHotelsOtherwise", "Answer when the condition for accepting isn't met.");
        _fineElse = file.Bind(Section, "LegalCasesOtherwise", LegalChoice.AskMe, "What to do when the condition for paying isn't met.");

        ConfigEntry<OfferChoice> Offer(string key, string description) => file.Bind(Section, key, OfferChoice.AskMe, description);
        ConfigEntry<RequestChoice> Request(string key, string description) => file.Bind(Section, key, RequestChoice.AskMe, description);
    }

    internal static string NameOf(OfferChoice choice) => choice switch { OfferChoice.Accept => T("Accept"), OfferChoice.Decline => T("Decline"), _ => T("Ask me") };

    /// <param name="first">Adds what comes first on the page, below its note.</param>
    internal void AddPage(System.Action<MenuPage> first)
    {
        var menu = ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Skip day"));
        menu.Note(T("Answers routine prompts when you press Continue or skip. \"Ask me\" keeps the game's normal prompt."));
        first(menu);
        menu.Header(T("Money"))
            .EnumChoice(T("Unallocated funds go to"), _funds, v => v switch
            {
                FundsChoice.Transfers => T("Transfers"), FundsChoice.Wages => T("Wages"), FundsChoice.Marketing => T("Marketing"),
                FundsChoice.Operating => T("Operating"), _ => T("Ask me"),
            })
            .EnumChoice(T("Income and sponsor emails"), _income, v => v == ConfirmChoice.AskMe ? T("Ask me") : T("Confirm"))
            .EnumChoice(T("Sponsor goal rewards"), _sponsorGoals, v => v == ConfirmChoice.AskMe ? T("Ask me") : T("Claim"))
            .EnumChoice(T("Legal cases"), _legal, v => v switch { LegalChoice.PayFine => T("Pay the fine"), LegalChoice.GoToCourt => T("Go to court"), _ => T("Ask me") },
                T("The fine is half the claim. You are asked if the budget can't cover it."))
            .OnlyIf(T("   Pay only if"), _fineIf, () => _legal.Value == LegalChoice.PayFine)
            .Group(() => _legal.Value == LegalChoice.PayFine && _fineIf.IsSet, page => page
                .Choice(T("   otherwise"), new[] { T("Ask me"), T("Go to court") }, () => _fineElse.Value == LegalChoice.GoToCourt ? 1 : 0, i => _fineElse.Value = i == 1 ? LegalChoice.GoToCourt : LegalChoice.AskMe).Resets(_fineElse))
            .Header(T("Travel and events"))
            .EnumChoice(T("Business-class flights"), _flights, NameOf)
            .OnlyIf(T("   Accept only if"), _flightsIf, () => _flights.Value == OfferChoice.Accept)
            .Group(() => _flights.Value == OfferChoice.Accept && _flightsIf.IsSet, page => page.Choice(T("   otherwise"), Otherwise, () => (int)_flightsElse.Value, i => _flightsElse.Value = (OfferChoice)i).Resets(_flightsElse))
            .EnumChoice(T("Five-star hotels"), _hotels, NameOf)
            .OnlyIf(T("   Accept only if"), _hotelsIf, () => _hotels.Value == OfferChoice.Accept)
            .Group(() => _hotels.Value == OfferChoice.Accept && _hotelsIf.IsSet, page => page.Choice(T("   otherwise"), Otherwise, () => (int)_hotelsElse.Value, i => _hotelsElse.Value = (OfferChoice)i).Resets(_hotelsElse))
            .EnumChoice(T("Promotional events"), _promotions, NameOf, T("Promo weeks, photoshoots, streams and social media. Players miss training while away."))
            .Header(T("Health and time off"))
            .EnumChoice(T("Sick or injured"), _health, v => v == HealthChoice.Acknowledge ? T("Acknowledge") : T("Ask me"))
            .EnumChoice(T("Physio about an injury"), _physio, v => v switch
            {
                PhysioChoice.LetThemRecover => T("Let them recover"), PhysioChoice.AssessFirst => T("Assess first"),
                PhysioChoice.KeepPlaying => T("Keep playing"), _ => T("Ask me"),
            }, T("Let them recover starts physiotherapy."))
            .EnumChoice(T("Vacation requests"), _vacations, NameOf, T("Accept confirms a week off for the player or staff member."));
        RequestRow(menu, T("Psychological help"), _psychology, T("Arrange a session"), T("Decline the session"),
            T("The psychologist helps the named player immediately, with no extra charge."), DialogSubject.psychological_help);
        menu.Header(T("Contracts and wages"));
        RequestRow(menu, T("Renewal requests"), _renewals, T("Promise to renew"), T("Refuse to renew"),
            T("Players and staff, including newcomers. You still have to negotiate and sign in time. A broken promise hurts morale."),
            DialogSubject.contract_renewal, DialogSubject.contract_renewal_newcomer);
        menu.OnlyIf(T("   Promise only if"), _renewalsIf, () => _renewals.Value == RequestChoice.Agree,
                T("Checks payroll using the higher of current and estimated market wages. The actual wage is agreed later."))
            .EnumChoice(T("Pay raises"), _raises, NameOf, T("Accept changes the monthly wage straight away. You are asked if the wage budget can't cover payroll."))
            .OnlyIf(T("   Accept only if"), _raisesIf, () => _raises.Value == OfferChoice.Accept)
            .Group(() => _raises.Value == OfferChoice.Accept && _raisesIf.IsSet, page => page.Choice(T("   otherwise"), Otherwise, () => (int)_raisesElse.Value, i => _raisesElse.Value = (OfferChoice)i).Resets(_raisesElse))
            .EnumChoice(T("Agreed contracts"), _terms, v => v == ConfirmChoice.Confirm ? T("Confirm") : T("Ask me"),
                T("Signings and renewals on your terms. You are asked if the squad or budget has no room."));
        RequestRow(menu, T("Transfer requests"), _transferRequests, T("List for sale"), T("Refuse to list"),
            T("List for sale puts the player on the transfer list immediately if the game allows it."),
            DialogSubject.transfer_request_bad_streak, DialogSubject.transfer_request_prestige_decline,
            DialogSubject.transfer_request_morale_collapse, DialogSubject.transfer_request_ambition_mismatch,
            DialogSubject.transfer_request_low_loyalty);
        menu.Header(T("Squad and staff"))
            .EnumChoice(T("Scout player tips"), _scouts, NameOf, T("Accept opens the offer window, so the skip stops there."))
            .EnumChoice(T("Staff requests"), _staff, NameOf, T("Training, sponsors, transfer budget and equipment. Accept is a promise you still have to keep."))
            .EnumChoice(T("Benched players"), _benched, v => v switch { OfferChoice.Decline => T("Be patient"), OfferChoice.Accept => T("Promise to play"), _ => T("Ask me") },
                T("Players told to be patient too often ask to leave."));
        RequestRow(menu, T("Short starting five"), _shortSquad, T("Promise to fill the line-up"), T("Keep the line-up"),
            T("You still have to fill all five places. Quality asks if you would need to sign someone. A broken promise hurts morale."), DialogSubject.mainsquad_not_full);
        RequestRow(menu, T("Inactive starters"), _inactive, T("Promise active starters"), T("Keep the starters"),
            T("You still need every starter to become active or be replaced. A broken promise hurts morale."), DialogSubject.players_not_active);
        RequestRow(menu, T("Office complaints"), _office, T("Promise an upgrade"), T("Keep the office"),
            T("You still have to equip a higher-level office. Quality checks the cost against the shop budget. A broken promise hurts morale."), DialogSubject.player_complaints_about_office);
        menu.OnlyIf(T("   Promise only if"), _officeIf, () => _office.Value == RequestChoice.Agree);
    }

    /// <summary>
    /// The answers without a cost or a decision. Each of these has only one answer besides "Ask me", so there is no other choice of the player to replace.
    /// </summary>
    internal void QuickSetup()
    {
        (_income.Value, _sponsorGoals.Value, _health.Value) = (ConfirmChoice.Confirm, ConfirmChoice.Confirm, HealthChoice.Acknowledge);
        DayAdvance.Refresh();
    }

    private static readonly System.Collections.Generic.Dictionary<string, System.Func<bool?>> Defers = new();

    /// <summary>Whether the menu offers "Defer the decision" for a request, by the key of its setting. Null while the game's dialogs aren't loaded.</summary>
    internal static bool? CanDefer(string key) => Defers[key]();

    private void RequestRow(MenuPage page, string label, ConfigEntry<RequestChoice> setting, string positive, string negative,
        string help, params DialogSubject[] subjects)
    {
        // The game replaces its dialog list on reset. Both groups can use the same result until then.
        (System.IntPtr Pointer, int Count) checkedDialogs = default;
        var hasNeutral = false;
        bool? HasNeutral()
        {
            var dialogs = DataChatDialogs.ChatDialogs;
            if (dialogs == null || dialogs.Count == 0) return null;
            var loaded = (dialogs.Pointer, dialogs.Count);
            if (loaded == checkedDialogs) return hasNeutral;
            hasNeutral = dialogs.Snapshot().Any(dialog => dialog != null && subjects.Contains(dialog.Subject)
                && DataChatDialogs.ReturnFirstMessageById(dialog.IdDialog) is { Type: TypeMessage.QUESTION } first
                && TalkContent.AnswersOffered(new TalkMessage { IdDialog = dialog.IdDialog, Message = first }, null)
                    .Snapshot().Any(answer => answer.Type == TypeMessage.ANSWER_NEUTRAL));
            checkedDialogs = loaded;
            return hasNeutral;
        }

        Defers[setting.Definition.Key] = HasNeutral;
        var agree = setting == _transferRequests ? RequestChoice.ListForSale : RequestChoice.Agree;
        page.Resets(setting)
            .Group(() => HasNeutral() != true, rows => Add(rows, new[] { T("Ask me"), negative, positive }, new[] { RequestChoice.AskMe, RequestChoice.Decline, agree }));
        page.Group(() => HasNeutral() == true, rows => Add(rows, new[] { T("Ask me"), negative, T("Defer the decision"), positive },
            new[] { RequestChoice.AskMe, RequestChoice.Decline, RequestChoice.Defer, agree }));

        void Add(MenuPage rows, string[] labels, RequestChoice[] choices) => rows
            .Choice(label, labels, () => System.Math.Max(0, System.Array.IndexOf(choices, setting.Value)), i => setting.Value = choices[i], help, quiet: 0);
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

    /// <summary>One line for each thing that would be answered, but is left to you because a budget can't cover it.</summary>
    internal IEnumerable<string> LeftForMoney()
    {
        foreach (var question in Chats.Waiting)
        {
            Decide(question, out var shortOf);
            if (shortOf is not { } budget) continue;
            var (name, account) = (PersonName(question.Author), Money.NameOf(budget));
            yield return question.Subject switch
            {
                DialogSubject.business_class_tickets => T($"Business-class flights left to you: not enough in {account}"),
                DialogSubject.five_star_hotel => T($"Five-star hotels left to you: not enough in {account}"),
                DialogSubject.wage_demand => T($"Pay raise for {name} left to you: not enough in {account}"),
                DialogSubject.player_complaints_about_office => T($"Office upgrade left to you: not enough in {account}"),
                _ => T($"{name}'s renewal left to you: not enough in {account}"),
            };
        }
        foreach (var email in DataEmails.Emails.Snapshot())
        {
            if (email is not { IsActive: true, Content: not null }) continue;
            Decide(email, out var shortOf);
            if (shortOf is { } budget) yield return T($"Legal fine left to you: not enough in {Money.NameOf(budget)}");
        }
        foreach (var offer in Offers.Pending)
        {
            Decide(offer, out var shortOf);
            if (shortOf is { } budget) yield return T($"{PersonName(offer.Person)}'s contract left to you: not enough in {Money.NameOf(budget)}");
        }
    }

    private static string PersonName(DataUser? person) => person == null ? "" : LinkFormatter.DisplayName(person) is { Length: > 0 } name ? name : person.Nick ?? "";

    internal OfferReply Answer(PendingOffer offer) => Decide(offer, out _);

    /// <param name="shortOf">The budget, if money is the one thing that stops the answer.</param>
    private OfferReply Decide(PendingOffer offer, out BudgetType? shortOf)
    {
        shortOf = null;
        return _terms.Value == ConfirmChoice.Confirm && offer.Kind == OfferKind.TermsAgreed && !PersonCharacter.Final(offer.Offer.UserId) && !PersonCharacter.Refuses(offer.Offer.UserId) && SkipDeals.CanConfirm(offer, out shortOf)
            ? OfferReply.Accept : OfferReply.Leave;
    }

    internal ChatReply Answer(ChatQuestion question) => Decide(question, out _);

    private ChatReply Decide(ChatQuestion question, out BudgetType? shortOf)
    {
        shortOf = null;
        switch (question.Subject)
        {
            case DialogSubject.contract_renewal:
            case DialogSubject.contract_renewal_newcomer:
                if (_renewals.Value != RequestChoice.Agree) return Reply(_renewals);
                if (SkipDeals.RenewalWage(question.Author, out var noWage) is not int wage || !_renewalsIf.Holds(wage)) return ChatReply.Leave;
                shortOf = noWage;
                return noWage == null ? ChatReply.Yes : ChatReply.Leave;
            case DialogSubject.psychological_help:
                return _psychology.Value == RequestChoice.Agree
                    && (DataPlayers.Get(question.About)?.TeamId != GlobalValues.TeamId || DataStaffs.GetMyStaffByRole(StaffRole.Psychologist, true) == null)
                    ? ChatReply.Leave : Reply(_psychology);
            case DialogSubject.mainsquad_not_full:
                return _shortSquad.Value == RequestChoice.Agree && GlobalValues.DataTeam.GetAllPlayers().Count < 5
                    ? ChatReply.Leave : Reply(_shortSquad);
            case DialogSubject.players_not_active:
                return Reply(_inactive);
            case DialogSubject.player_complaints_about_office:
                if (_office.Value != RequestChoice.Agree) return Reply(_office);
                if (SkipDeals.OfficeUpgradeCost(out var noShop) is not int cost || !_officeIf.Holds(cost)) return ChatReply.Leave;
                shortOf = noShop;
                return noShop == null ? ChatReply.Yes : ChatReply.Leave;
            case DialogSubject.transfer_request_bad_streak:
            case DialogSubject.transfer_request_prestige_decline:
            case DialogSubject.transfer_request_morale_collapse:
            case DialogSubject.transfer_request_ambition_mismatch:
            case DialogSubject.transfer_request_low_loyalty:
                return _transferRequests.Value switch
                {
                    RequestChoice.ListForSale when question.Author?.TryCast<DataPlayer>() is { } seller
                        && seller.TeamId == GlobalValues.TeamId => ChatReply.Yes,
                    RequestChoice.Decline => ChatReply.No,
                    RequestChoice.Defer => ChatReply.Maybe,
                    _ => ChatReply.Leave,
                };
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
                if (SkipDeals.RaiseAmount(player, question.About, out var noRaise) is not int amount) return ChatReply.Leave;
                var raise = Limited(_raises, _raisesIf, _raisesElse, amount);
                if (noRaise == null) return Reply(raise);
                if (raise == OfferChoice.Accept) shortOf = noRaise;
                return ChatReply.Leave;
            case DialogSubject.business_class_tickets:
                return IfAffordable(Limited(_flights, _flightsIf, _flightsElse, question), FinanceType.TICKETS, FinancesEventEngine.Instance._businessTicketsPrice, out shortOf);
            case DialogSubject.five_star_hotel:
                return IfAffordable(Limited(_hotels, _hotelsIf, _hotelsElse, question), FinanceType.HOTEL, FinancesEventEngine.Instance._fiveHotelPrice, out shortOf);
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

    internal EmailReply Answer(DataEmail email) => Decide(email, out _);

    private EmailReply Decide(DataEmail email, out BudgetType? shortOf)
    {
        shortOf = null;
        var lawsuit = email.Content.TryCast<LawsuitEmailContent>();
        if (lawsuit != null)
        {
            var choice = _legal.Value == LegalChoice.PayFine ? _fineIf.Decide(lawsuit.LawsuitData, LegalChoice.PayFine, _fineElse.Value == LegalChoice.GoToCourt ? LegalChoice.GoToCourt : LegalChoice.AskMe, LegalChoice.AskMe) : _legal.Value;
            // The game's two buttons: confirm goes to court, the other settles for half the claim.
            if (choice == LegalChoice.GoToCourt) return EmailReply.Confirm;
            if (choice != LegalChoice.PayFine) return EmailReply.Leave;
            shortOf = SkipDeals.Lacking(FinanceType.LAWSUIT, lawsuit.LawsuitData.FineAmount / 2);
            return shortOf == null ? EmailReply.Cancel : EmailReply.Leave;
        }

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

    private static ChatReply Reply(ConfigEntry<RequestChoice> option) => option.Value switch
    {
        RequestChoice.Agree => ChatReply.Yes,
        RequestChoice.Decline => ChatReply.No,
        RequestChoice.Defer => ChatReply.Maybe,
        _ => ChatReply.Leave,
    };

    private static ChatReply Reply(OfferChoice choice) => choice switch
    {
        OfferChoice.Accept => ChatReply.Yes,
        OfferChoice.Decline => ChatReply.No,
        _ => ChatReply.Leave,
    };

    /// <summary>Never pushes a budget below zero; the player gets the normal prompt instead.</summary>
    private static ChatReply IfAffordable(OfferChoice option, FinanceType cost, int price, out BudgetType? shortOf)
    {
        var reply = Reply(option);
        shortOf = reply == ChatReply.Yes ? SkipDeals.Lacking(cost, price) : null;
        return shortOf == null ? reply : ChatReply.Leave;
    }
}
