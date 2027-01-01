using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using UnityEngine;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// Loans with an option to buy, in both directions. The option waits with the loan. On the loan's last day the player gets one normal contract where they
/// are, or the game sends them back as always. Nothing in between is stored in the game. The switch is only about new options. Agreed ones go on while
/// QP Contracts is on.
/// </summary>
internal static class PlusLoans
{
    internal static readonly string Name = Mark("Loan options");
    internal static readonly string Help = Mark("A loan can come with a fixed price to buy the player at the end. The option costs a fee that is never returned. A letter asks you 30 days before the end, and without an answer the player goes back. Other clubs can ask for an option on your players too.");
    private const string Card = "loan-option", FeeId = "option-fee", PriceId = "option-price", LetterId = "option-letter";

    /// <summary>What is chosen on the page for an offer, until it is sent.</summary>
    private sealed class Draft
    {
        internal OfferWindow Form = null!;
        internal bool Yes;
        internal int Price;
    }

    private static bool _attached;
    private static Draft? _draft;
    private static string? _stop;
    private static readonly ConcurrentQueue<(string Subject, string Body)> Mails = new(); // Loans end on the day thread, and mails wait until the day is over.

    internal static ConfigEntry<bool> Switch { get; private set; } = null!;
    internal static bool IsOn => _attached && Switch.Value && PlusContracts.IsActive;
    private static DateTime Today => LoanWatch.DateOf(GlobalValues.CurrentDate);

    internal static void Load(ConfigFile file) =>
        Switch = file.Bind("Quality Plus", "LoanOptions", false, "Allow loans with an option to buy, at your club and others.");

    internal static void Attach()
    {
        Offers.LoanBidReceived += bid => PlusContracts.Run(() => TheirBid(bid));
        Offers.BidAnswered += answer => PlusContracts.Run(() => Answered(answer));
        OfferPages.Sent += (form, offer) => PlusContracts.Run(() => Sent(form, offer));
        LoanEnds.Ending += player =>
        {
            var stays = false;
            PlusContracts.Run(() => stays = LastDay(player));
            return stays;
        };
        _attached = Offers.CanWatchBids && Offers.CanWatchAnswers && OfferPages.CanWatchSent && LoanEnds.CanKeep;

        GameEvents.CareerOpened += () =>
        {
            (_draft, _stop) = (null, null);
            Mails.Clear();
        };
        GameEvents.Signed += _ => PayFees();
        DayAdvance.After(Plugin.Id, DayDone);
        DayAdvance.Before(Plugin.Id, StopSkip);
        EmailCards.Register(Plugin.Id, Card, DrawCard);
        Switch.SettingChanged += (_, _) => GamePages.Refresh();
    }

    // The numbers

    internal static int FeeFor(int price) => (int)Math.Round(price * PlusNumbers.OptionFee);
    internal static int WageFor(int wage) => (int)Math.Round(wage * PlusNumbers.OptionWage);

    /// <summary>A price a club would name. For a value you don't know it is so round that it doesn't give the value away.</summary>
    private static int Rounded(DataPlayer player, double price)
    {
        if (price <= 0d) return 0;
        var size = Math.Pow(10d, Math.Floor(Math.Log10(price)));
        var step = Math.Max(1d, size / 100d);
        return (int)Math.Min(int.MaxValue, MarketValue.Of(player) == null
            ? Math.Ceiling(PlusNumbers.OptionSteps.First(s => s * size >= price * (1d - 1e-9)) * size)
            : Math.Ceiling(price / step - 1e-6) * step);
    }

    private static double AskOf(DataPlayer player) => player.Age <= PlusNumbers.OptionYoungAge ? PlusNumbers.OptionAskYoung : PlusNumbers.OptionAsk;

    /// <summary>Whether a player is one of the best at their club, who never come with an option.</summary>
    private static bool IsBest(DataPlayer player)
    {
        if (string.IsNullOrEmpty(player.TeamId) || DataTeams.Get(player.TeamId) is not { } team) return false;
        return (DataTeam.ResolveOwningClub(team) ?? team).GetAllPlayers().Snapshot().Count(p => p.Id != player.Id && p.Rating > player.Rating) < PlusNumbers.OptionBest;
    }

    private static bool ByChance => System.Random.Shared.Next(PlusNumbers.OptionOneIn) == 0;

    /// <summary>The option at the price the other club would take.</summary>
    internal static PlusContracts.LoanOption At(PlusContracts.LoanOption option, bool agreed) =>
        option.Asked <= 0 ? new() : new(option.Asked, FeeFor(option.Asked), option.Asked, agreed);

    // The talks

    private static void Add(PendingOffer pending, string words) =>
        DataEmailBuilder.WithBodyBeforeContent(pending.Email, $"{pending.Email.BodyBeforeContent}\n\n{words}");

    /// <summary>A club that wants to borrow your player sometimes asks for an option. Nothing is given until you say yes on the page.</summary>
    private static void TheirBid(PendingOffer pending)
    {
        if (!IsOn || pending.To is not { } buyer || pending.Person.TryCast<DataPlayer>() is not { WillRetire: false } player || IsBest(player) || !ByChance) return;
        var value = player.TransferCost;
        var price = Rounded(player, value * (PlusNumbers.OptionLeast + System.Random.Shared.NextDouble() * (AskOf(player) - PlusNumbers.OptionLeast)));
        var fee = FeeFor(price);
        if (price <= 0 || (long)fee + pending.Price > buyer.TransferBudget) return;
        PlusContracts.Offered(pending.Offer, new() { Option = new(price, fee, price) }, null);
        Add(pending, T($"{Emails.Link(buyer)} would also like an option to buy at the end of the loan, for ${price:N0}. They pay ${fee:N0} for it, which you keep. You choose on the page for the offer. If you only accept the loan, there is no option."));
    }

    /// <summary>The owner answers your loan bid, and with it what you want to pay at the end.</summary>
    private static void Answered(PendingOffer pending)
    {
        var offer = pending.Offer;
        if (!IsOn || !pending.IsLoan || !offer._isActiveNegolations || !DataTeam.IsOwnedByUser(offer.TeamInput)
            || pending.Person.TryCast<DataPlayer>() is not { } player || pending.From is not { } owner) return;
        var option = PlusContracts.OpenTerms(offer)?.Option ?? new();
        var isAsked = option.Price > 0;
        var sold = RosterSale.NotBackBy(player, Today) == null ? null : RosterSale.NotBackBy(player, LoanWatch.DateOf(offer.GetLoanEndDate()));
        if (IsBest(player) || player.WillRetire || sold != null)
        {
            PlusContracts.Offered(offer, new(), offer.Id);
            if (isAsked) Add(pending, T($"{Emails.Link(owner)} won't give an option to buy {Emails.Link(player)}.") + (sold == null ? "" : " " + sold));
            return;
        }
        if (!isAsked && !ByChance) return;

        var value = player.TransferCost;
        if (value <= 0) return;
        var ask = Rounded(player, value * AskOf(player));
        var takes = option.Price >= value * (AskOf(player) - PlusNumbers.OptionComesDown) || option.Asked > 0 && option.Price >= option.Asked
            || Cheats.AreOffersAccepted && option.Price >= value;
        var price = takes ? Math.Min(option.Price, Rounded(player, value * PlusNumbers.OptionMost)) : ask;
        var fee = FeeFor(price);
        PlusContracts.Offered(offer, new() { Option = takes ? new(price, fee, price, Agreed: true) : new(option.Price, FeeFor(option.Price), price) }, offer.Id);
        Add(pending, takes ? T($"They agree to an option to buy for ${price:N0}. It costs ${fee:N0}, paid with the loan fee.")
            : isAsked ? T($"For an option to buy they want a price of ${price:N0}. It would cost ${fee:N0}, paid with the loan fee.")
            : T($"They also offer you an option to buy at the end of the loan, for ${price:N0}. It would cost ${fee:N0}, paid with the loan fee."));
    }

    /// <summary>The offer went out from its page, so what was chosen there goes with it.</summary>
    private static void Sent(OfferWindow form, ContractOffer offer)
    {
        if (!IsOn || offer.TypeContract != TypeContract.LOAN || _draft is not { } draft || draft.Form != form) return;
        var last = form.Offer?.Offer;
        var option = last != null ? PlusContracts.OpenTerms(last)?.Option ?? new() : new();
        option = form.Offer?.Kind == OfferKind.BidForYours ? At(option, draft.Yes)
            : draft.Yes ? new(Math.Max(1, draft.Price), FeeFor(draft.Price), option.Asked) : new(); // Without a price the club is asked for one.
        PlusContracts.Offered(offer, new() { Option = option }, last?.Id);
        if (DataOffers.ContractTransfers.Contains(offer)) PlusContracts.Agreed(offer);
        _draft = null;
    }

    /// <summary>Whether an option to buy is chosen for your bid. Without a price the club names one, so it always comes to a fee.</summary>
    internal static bool WantsOption(Deal deal) => IsOn && deal.IsLoan && !deal.IsSelling && _draft is { Yes: true } draft && draft.Form == deal.Form;

    /// <summary>The rows on the page for an offer.</summary>
    internal static void AddRows(Deal deal, List<(string Label, Action<RectTransform, float> Draw)> fields)
    {
        if (!IsOn || !deal.IsLoan) return;
        var known = deal.Offer != null ? PlusContracts.OpenTerms(deal.Offer.Offer)?.Option ?? new() : new();
        if (deal.IsSelling && known.Asked == 0) return; // They didn't ask for one.
        if (!deal.IsSelling && (IsBest(deal.Player) || deal.Player.WillRetire))
        {
            fields.Add((T("Option to buy"), (box, width) => OneLine(box, T("No"), 17f, White, 0f, 0f, width, 34f)
                .Tooltip(deal.Player.WillRetire ? T("The player has announced their retirement.") : T("No club gives an option on its two best players."))));
            return;
        }
        if (_draft?.Form != deal.Form)
            _draft = new() { Form = deal.Form, Yes = known.Agreed || !deal.IsSelling && known.Price > 0, Price = known.Asked > 0 ? known.Asked : known.Price > 1 ? known.Price : deal.Value ?? 0 };
        var draft = _draft!;

        var about = deal.IsSelling
            ? T("With Yes they can buy the player on the last day of the loan for this price. They pay you 10% of it on the first day, which you keep. With No they still borrow the player.")
            : T("With Yes you can buy the player on the last day of the loan for a fixed price. The club says in its answer whether it agrees.");
        fields.Add((T("Option to buy"), (box, width) => SmallList(box, new[] { T("No"), T("Yes") }, draft.Yes ? 1 : 0, i =>
        {
            draft.Yes = i == 1;
            GamePages.Refresh();
        }, 0f, 0f, width, 34f).Tooltip(about).Rect.name = "Offer option"));
        if (!deal.IsSelling && !draft.Yes) return;

        NativeText? cost = null;
        if (deal.IsSelling) fields.Add((T("Price to buy"), (box, width) => OneLine(box, Deal.Money(known.Asked), 17f, White, 0f, 0f, width, 34f, least: Least)));
        else fields.Add((T("Price to buy"), (box, width) =>
        {
            NativeControl<string>? field = null;
            Write(box, "$", 18f, Muted, 0f, 0f, 16f, 34f);
            field = NativeUi.TextBox(box, draft.Price > 0 ? T($"{draft.Price:N0}") : "", typed =>
            {
                draft.Price = Limited(deal, Deal.ReadSum(typed) ?? 0);
                field!.Value = draft.Price > 0 ? T($"{draft.Price:N0}") : "";
                if (cost != null) cost.Text = Cost();
            }).Place(14f, 0f, width - 14f, 34f);
            field.Rect.name = "Offer option price";
            field.Tooltip(T("Between 100 and 150% of today's market value. Leave it blank to have the club name its price."));
        }));
        fields.Add((deal.IsSelling ? T("Fee for you") : T("Fee for it"), (box, width) =>
            cost = OneLine(box, Cost(), 17f, White, 0f, 0f, width, 34f, least: Least)
                .Tooltip(deal.IsSelling ? T("10% of the price to buy. It comes on the first day, and you keep it.")
                    : T("10% of the price to buy. You pay it on the first day with the loan fee, from the transfer budget, and never get it back."))));

        string Cost() => (deal.IsSelling ? known.Asked : draft.Price) is > 0 and var price ? Deal.Money(FeeFor(price)) : "-";
    }

    /// <summary>What was typed, within the limits as far as you know the value.</summary>
    private static int Limited(Deal deal, int price) => price <= 0 ? 0 : deal.Value is > 0 and var value
        ? (int)Math.Min(int.MaxValue, Math.Clamp(price, Math.Ceiling(value * PlusNumbers.OptionLeast), Math.Floor(value * PlusNumbers.OptionMost))) : price;

    /// <summary>The transfer budget after the deals already agreed with others and the options in them.</summary>
    internal static long? Budget(DataTeam team, DataPlayer player) => DataFinances.LedgerOfUserSquad(team) is { } ledger
        ? ledger.TransferBudget - SkipDeals.Agreed(team, player).Fees - SkipDeals.Booked(team).Where(b => b.UserId != player.Id).Sum(b => (long)PlusContracts.OptionFee(b)) : null;

    internal static bool CanPayFee(DataTeam team, DataPlayer player, int loanFee, int fee) => Budget(team, player) is { } left && left - loanFee >= fee;

    // During the loan

    /// <summary>The two clubs of a loan with an option. Null if one of them is gone.</summary>
    private static (DataTeam Borrower, DataTeam Owner)? ClubsOf(DataPlayer player)
    {
        if (player.Contract is not { IsContract: true, TypeContract: TypeContract.LOAN } contract || string.IsNullOrEmpty(player.TeamId)) return null;
        var owner = LoanEngine.ResolveLoanParentId(contract);
        return !string.IsNullOrEmpty(owner) && DataTeams.Get(owner) is { IsDisbanded: false } home && DataTeams.Get(player.TeamId) is { IsDisbanded: false } team ? (team, home) : null;
    }

    private static List<(DataPlayer Player, PlusContracts.Terms Terms)> Agreed()
    {
        var found = new List<(DataPlayer, PlusContracts.Terms)>();
        foreach (var (person, terms) in PlusContracts.InUse())
            if (terms.Option.Agreed && person.TryCast<DataPlayer>() is { Contract: { TypeContract: TypeContract.LOAN } } player) found.Add((player, terms));
        return found;
    }

    private static void PayFees() => PlusContracts.Run(() =>
    {
        if (!_attached) return;
        foreach (var (player, terms) in Agreed()) PayFee(player, terms);
    });

    /// <summary>
    /// The fee is due once, on the first day. An option nobody can pay for is over, and the loan goes on. So is one whose first days passed while QP
    /// Contracts was off. Otherwise you could wait to see what the player is worth before you pay.
    /// </summary>
    private static void PayFee(DataPlayer player, PlusContracts.Terms terms)
    {
        if (PlusContracts.WasPaid(terms, FeeId) || ClubsOf(player) is not var (borrower, owner)) return;
        var (fee, isOurs) = (terms.Option.Fee, DataTeam.IsOwnedByUser(borrower));
        if (DataFinances.LedgerOfUserSquad(isOurs ? borrower : owner) is not { } ledger) return;
        var isLate = Today > LoanWatch.DateOf(player.Contract.StartDate).AddDays(PlusNumbers.OptionFeeDays);
        if (isLate || (isOurs ? ledger.TransferBudget : borrower.TransferBudget) < fee)
        {
            terms.Option = new();
            Mails.Enqueue((T($"No option to buy {player.Nick}"), isLate
                ? T($"The fee for the option to buy {Emails.Link(player)} wasn't paid within {PlusNumbers.OptionFeeDays} days of the loan's first day. The loan goes on without it.")
                : isOurs ? T($"The transfer budget couldn't pay ${fee:N0} for the option to buy {Emails.Link(player)}. The loan goes on without it.")
                : T($"{Emails.Link(borrower)} couldn't pay ${fee:N0} for the option to buy {Emails.Link(player)}. The loan goes on without it.")));
            return;
        }
        if (PlusContracts.TryPay(terms, FeeId, tag => FinancesEventEngine.Instance.FinanceOperation(isOurs ? -fee : fee, FinanceType.LOAN, $"{T($"Option to buy {player.Nick}")} {tag}", ledger)))
            Settle(player, borrower, owner, fee, isOurs);
    }

    /// <summary>The other club's side of a payment, as the game does it for a transfer.</summary>
    private static void Settle(DataPlayer player, DataTeam borrower, DataTeam owner, int sum, bool isOurs)
    {
        if (!isOurs) borrower.TransferBudget -= sum;
        else ContractEngine.CreditSellerOfUserPurchase(new ContractOffer(GlobalValues.CurrentDate, 1, player, borrower.Id, 0, sum, TypeContract.FULLTIME, 0) { TeamOutput = owner.Id });
    }

    private static void DayDone()
    {
        PayFees();
        PlusContracts.Run(() =>
        {
            if (!_attached) return;
            foreach (var (player, terms) in Agreed())
            {
                var end = LoanWatch.DateOf(player.Contract.EndDate);
                if (DataTeam.IsOwnedByUser(player.TeamId) && PlusContracts.Has(terms, FeeId) && Today >= end.AddDays(-PlusNumbers.OptionLetterDays)
                    && Today <= end && PlusContracts.Once(terms, LetterId)) SendLetter(player, terms.Option, end);
            }
        });
        while (Mails.TryDequeue(out var mail)) Emails.Send(mail.Subject, mail.Body);
    }

    // The letter

    private static void SendLetter(DataPlayer player,PlusContracts.LoanOption option, DateTime end)
    {
        _stop = player.Id;
        EmailCards.Send(Plugin.Id, Card, player.Id, T($"Do you want to buy {player.Nick}?"),
            T($"The loan of {Emails.Link(player)} ends on {end:d MMMM yyyy}. You have an option to buy for ${option.Price:N0}.")
            + "\n\n" + T("Without an answer the player goes back. The fee you paid for the option isn't returned."));
    }

    /// <summary>The option you can still use or take back, or null.</summary>
    internal static (PlusContracts.Terms Terms, DateTime End)? Open(DataPlayer player) =>
        _attached && !string.IsNullOrEmpty(player.TeamId) && DataTeam.IsOwnedByUser(player.TeamId) && player.Contract is { IsContract: true, TypeContract: TypeContract.LOAN } contract
            && PlusContracts.For(player) is { Option: { Agreed: true } } terms && PlusContracts.Has(terms, FeeId) ? (terms, LoanWatch.DateOf(contract.EndDate)) : null;

    /// <summary>Whether the letter about an option you can still use has come.</summary>
    internal static bool HasLetter(DataPlayer player) => Open(player) is var (terms, _) && PlusContracts.Has(terms, LetterId);

    /// <summary>The open bids for a loan in which the other club asks for an option.</summary>
    internal static List<(DataPlayer Player, PendingOffer Bid, PlusContracts.LoanOption Option)> Asked()
    {
        var found = new List<(DataPlayer, PendingOffer, PlusContracts.LoanOption)>();
        if (!IsOn) return found;
        foreach (var bid in Offers.Pending)
            if (bid.Kind == OfferKind.BidForYours && bid.IsLoan && PlusContracts.OpenTerms(bid.Offer)?.Option is { Asked: > 0 } option && bid.Person?.TryCast<DataPlayer>() is { } player)
                found.Add((player, bid, option));
        return found;
    }

    private static void DrawCard(Panel panel, EmailCard card)
    {
        if (DataPlayers.Get(card.Data) is not { } player || Open(player) is not var (terms, end)) return;
        if (terms.Option.Buys)
        {
            panel.Note(T($"You buy {player.Nick} on the last day of the loan, {end:d MMMM yyyy}."));
            panel.Button(T("Don't buy"), () => Choose(player, false));
            return;
        }
        panel.Note(T($"${terms.Option.Price:N0}, then {PlusNumbers.OptionMonths} months at ${WageFor(player.Contract.Salary):N0} a month"));
        panel.Button(T("Buy"), () => AskToBuy(player));
    }

    /// <param name="after">Runs once it is chosen.</param>
    internal static void AskToBuy(DataPlayer player, Action? after = null)
    {
        if (Open(player) is not var (terms, end) || DataTeams.Get(player.TeamId) is not { } team) return;
        if (PersonCharacter.Refuses(player.Id))
        {
            Messages.Show(PersonCharacter.WontSign(player));
            return;
        }
        if (RosterSale.NotBackBy(player, end) is { } sold)
        {
            Messages.Show(sold);
            return;
        }
        var price = terms.Option.Price;
        ModMenu.Open(ModMenu.Window(Plugin.Id, T("Option to buy")).Choices(380f)
            .Note(T($"You pay ${price:N0} for {player.Nick} on the last day of the loan, {end:d MMMM yyyy}."))
            .Note(T($"The new contract runs {PlusNumbers.OptionMonths} months at ${WageFor(player.Contract.Salary):N0} a month, as agreed at the start."))
            .Note(T("The money has to be in the transfer budget on that day. Until then you can change your mind."))
            .WindowAction(T("Buy"), () =>
            {
                ModMenu.Close();
                Choose(player, true);
                after?.Invoke();
            }, () => true)
            .Status(() => DataFinances.LedgerOfUserSquad(team) is { } ledger && ledger.TransferBudget < price ? T($"The transfer budget has only ${ledger.TransferBudget:N0} now.") : "")
            .LastButton(T("Cancel"), () => ModMenu.Close()));
    }

    internal static void Choose(DataPlayer player, bool buys)
    {
        PlusContracts.Run(() => { if (Open(player) is var (terms, _)) terms.Option = terms.Option with { Buys = buys }; });
        EmailCards.Refresh();
    }

    private static void StopSkip(DayAdvancing day)
    {
        var id = _stop;
        _stop = null;
        if (id == null || !Skips.IsSkipping || DataPlayers.Get(id) is not { } player || Open(player) == null) return;
        day.Stop();
        Messages.Show($"{T("Skip stopped")}\n{T($"The loan of {player.Nick} ends soon, and you have an option to buy. Your inbox has the details.")}", 20f, T("Open page"), () => AgreedPage.Show(player));
    }

    // The last day

    /// <summary>True if the player was bought and stays. In every other case the game ends the loan as usual.</summary>
    private static bool LastDay(DataPlayer player)
    {
        if (PlusContracts.For(player) is not { Option: { Agreed: true } option } terms || !PlusContracts.Has(terms, FeeId)) return false;
        var isOurs = DataTeam.IsOwnedByUser(player.TeamId);
        if (isOurs && !option.Buys) return false;

        var why = ClubsOf(player) is not var (borrower, owner) ? T("One of the two clubs no longer exists.")
            : player.WillRetire || player.Retired ? T("The player is retiring.")
            : isOurs && PersonCharacter.Refuses(player.Id) ? PersonCharacter.WontSign(player)
            : isOurs && RosterSale.NotBackBy(player, Today) is { } sold ? sold
            : AiMarketRules.CommittedSquadSize(borrower, 0) > AiMarketRules.MaxFullSquadSize ? T("The squad has no room.")
            : (isOurs ? DataFinances.LedgerOfUserSquad(borrower)?.TransferBudget ?? 0 : borrower.TransferBudget) < option.Price ? T("The transfer budget is too small.")
            : isOurs || Wants(borrower, player, option.Price) ? Buy(player, terms, borrower, owner, isOurs) : T("They decided against it.");
        if (why == null) return true;
        Mails.Enqueue((T($"{player.Nick} was not bought"), (isOurs
            ? T($"You couldn't buy {Emails.Link(player)} at the end of the loan, so the loan ends as usual.")
            : T($"The other club didn't use its option to buy {Emails.Link(player)}, so the loan ends as usual.")) + " " + why));
        return false;
    }

    /// <summary>
    /// Whether another club finds the price fair on the last day. TransferCost is far lower for a contract that runs out, as a loan does that day, so
    /// the length is left out.
    /// </summary>
    private static bool Wants(DataTeam borrower, DataPlayer player, int price) =>
        price <= player.GetTransferCost(borrower, true, true) * (PlusCharacter.PlaceAt(player, borrower) == PlusPlace.Starter ? PlusNumbers.OptionWorthStarter : PlusNumbers.OptionWorth);

    /// <summary>One normal contract at the same team, then one payment. Null if it worked, otherwise why not.</summary>
    private static string? Buy(DataPlayer player, PlusContracts.Terms terms, DataTeam borrower, DataTeam owner, bool isOurs)
    {
        var (price, team) = (terms.Option.Price, player.TeamId);
        if (DataFinances.LedgerOfUserSquad(isOurs ? borrower : owner) is not { } ledger) return T("The game refused the contract.");
        ContractEngine.CreateNewContractPlayer(new ContractOffer(GlobalValues.CurrentDate, PlusNumbers.OptionMonths, player, team, WageFor(player.Contract.Salary), price, TypeContract.FULLTIME, 0) { TeamOutput = owner.Id });
        if (player.TeamId != team || player.Contract is not { IsContract: true, TypeContract: TypeContract.FULLTIME }) return T("The game refused the contract.");

        // The game sets these two for every signing, but not for someone who is at the club already. They keep other clubs from bidding at once.
        AiMarketRules.SetPlayerJoinCooldown(player.Id);
        player.TransferLockUntil = GlobalValues.CurrentDate.Date.AddDays(AiMarketRules.NewSigningSettlingDays);

        // The loan's entry has ended with it, but keeps its receipts.
        if (PlusContracts.TryPay(terms, PriceId, tag => FinancesEventEngine.Instance.FinanceOperation(isOurs ? -price : price, FinanceType.TRANSFER,
                $"{(isOurs ? T($"{player.Nick} bought after the loan") : T($"{player.Nick} sold after the loan"))} {tag}", ledger)))
        {
            Settle(player, borrower, owner, price, isOurs);
            if (!isOurs && PlusContracts.Plans.Count > 0 && ledger.Pointer == DataFinances.Club.Pointer)
                PaymentPlans.SoldAfterLoan(player.Id, price);
        }
        else Plugin.Logger.LogError($"{player.Nick} was bought after a loan, but the payment isn't in the books.");
        Mails.Enqueue(isOurs
            ? (T($"{player.Nick} stays with you"), T($"You bought {Emails.Link(player)} from {Emails.Link(owner)} for ${price:N0}. The new contract runs {PlusNumbers.OptionMonths} months at ${player.Contract.Salary:N0} a month."))
            : (T($"{player.Nick} was bought"), T($"{Emails.Link(borrower)} used the option to buy {Emails.Link(player)} at the end of the loan. You get ${price:N0}.")));
        return null;
    }
}
