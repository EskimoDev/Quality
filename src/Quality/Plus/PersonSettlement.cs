using System.Collections.Generic;
using System;
using System.Linq;
using QualityLib;
using static Quality.PersonNumbers;

namespace Quality;

internal static partial class PlusCharacter
{
    internal static DataPlayer? ToKeep(DataPlayer player)
    {
        var team = GlobalValues.DataTeam;
        var leaving = SkipDeals.Agreed(team, player).Going;
        var until = GlobalValues.CurrentDate.Date.AddDays(AgreementDays);
        var squad = team.GetMainSquadPlayers().Snapshot().Where(p => p.Id != player.Id && !p.Retired
            && !leaving.Contains(p.Id) && p.Contract.EndDate.Ticks >= until.Ticks).OrderByDescending(p => p.Rating).ToList();
        var known = Together(player.Id, squad);
        return squad.FirstOrDefault(p => known.Contains(p.Id));
    }
}

internal static partial class PersonCharacter
{
    private enum Choice { Leave, Maps, Lower, Start, Rotate, Price, Keep, Renew, Pay, Role, Loan, Terms, Profile, Academy }

    private static bool ContractMatter(Matter m) => m.Cause is Cause.Bid or Cause.Request;

    internal static bool Comparing(string id)
    {
        lock (Gate) return Live(id) is { State: Stage.Notice or Stage.Remedy } m && ContractMatter(m);
    }

    internal static bool Final(string id)
    {
        lock (Gate) return !Cheats.AreOffersAccepted && !Cheats.Loyal && Live(id)?.Row == 3;
    }

    private static bool Fits(DataPlayer player, Matter m, ContractOffer offer, PlusContracts.Terms? terms)
    {
        // A yes here passes every check of the game, so ask for what those would.
        if (offer.ToAcademy || terms?.Academy == true || offer.DurationMonth < NegotiationEngine.GetMinAcceptableContractMonths(player)) return false;
        var place = PlusPlaces.IsOn && terms?.Promise.Place is PlusPlace.Starter or PlusPlace.Rotation
            ? terms.Promise.Place : PlusCharacter.PlaceAt(player, GlobalValues.DataTeam);
        return m.Wage > 0 && place >= m.Place && offer.Salary >= PlusCharacter.StayWage(player, m.Wage, offer.DurationMonth);
    }

    // Only renewals, except after a broken agreement. The same rule is asked about incoming transfers and the day of a sale.
    private static bool? RenewalAnswer(ContractOffer offer)
    {
        lock (Gate)
        {
            if (DataTeam.IsOwnedByUser(offer.TeamInput) && Refuses(offer.UserId)) return false;
            if (offer.TypeContract == TypeContract.FULLTIME && DataTeam.IsOwnedByUser(offer.TeamInput) && DataPlayers.Get(offer.UserId) is { } other && WontJoin(other)) return false;
            if (LeadAnswer(offer) is { } leads) return leads && !Final(offer.UserId);
            if (!Active || Cheats.Loyal || offer.TypeContract != TypeContract.FULLTIME || offer.TransferPrice != 0
                || !DataTeam.IsOwnedByUser(offer.TeamInput) || Live(offer.UserId) is not { } m
                || DataPlayers.Get(offer.UserId) is not { } p || !DataTeam.IsOwnedByUser(p.TeamId)) return null;
            if (Final(p.Id)) return false;
            if (!Comparing(p.Id)) return null;
            return Fits(p, m, offer, PlusContracts.OpenTerms(offer)) && (m.Row != 1 || DataFinances.Club.OperationalBudget >= p.Salary);
        }
    }

    // An offer agreed before the final no can still be confirmed, from its mail or by a rule.
    private static bool BeforeDeal(ContractOffer? offer)
    {
        try
        {
            if (offer == null || !Final(offer.UserId) && !Refuses(offer.UserId) || RenewalAnswer(offer) != false) return true;
            Messages.Show(NoContract);
            return false;
        }
        catch (Exception e) { Plugin.Logger.LogError(e); return true; }
    }

    // A yes from before the break. Stopped here, the letter stays open. The game would close it although nothing was booked.
    private static bool ConfirmTerms(ContractEmailActions __instance)
    {
        try { return __instance.Content?.ContractData is not { _isActiveNegolations: true } offer || !Refuses(offer.UserId) || BeforeDeal(offer); }
        catch (Exception e) { Plugin.Logger.LogError(e); return true; }
    }

    private static void Signed(Signing signing) => Change(book =>
    {
        var id = signing.Person.Id;
        if (!signing.IsRenewal) EndPrice(book.Sections?.Break?.List.Find(b => b.Person == id)); // Also if they are back on the same day.
        if (signing.Person.TryCast<DataPlayer>() is not { } p || Find(id) is not { } member) return;
        if (signing.IsLoanReturn)
        {
            if (member.Monthly > p.Salary) p.Contract.SetWage(member.Monthly);
            (member.Away, member.Monthly) = (false, 0);
            return;
        }
        if (signing.IsLoan)
        {
            if (member.Open is { State: Stage.Notice or Stage.Remedy, Cause: Cause.Bench or Cause.Rank or Cause.Promise } loan
                && loan.Loan != "" && loan.Loan == signing.Contract.Id && PlusPlaces.IsOn && PlusContracts.IsActive && Pay(p, loan, loan.Wage))
            {
                if (loan is { Row: 1, Cause: Cause.Promise } && loan.Monthly > loan.Wage) member.Monthly = loan.Monthly;
                Close(p, loan);
                Receipt(loan, T("Agreed: a loan as a starter."));
            }
            member.Away = true;
            return;
        }
        if (!DataTeam.IsOwnedByUser(p.TeamId))
        {
            ClearWish(member, p);
            Here(book).Members.Remove(id);
            return;
        }
        if (!signing.IsRenewal) return;
        (member.Later, member.StepsBack) = (null, ""); // The new contract is the answer to what waited.
        if (member.Open is not { } m) return;
        if (Here(book).Lead?.Offer == signing.Contract.Id && m.Row == 0)
        {
            Close(p, m);
            return;
        }
        // A new contract can have a clause of the same size. Never restore an old one over it.
        m.Clause = m.Reduced = 0;
        if (Comparing(id) && (m.Renewal != "" && m.Renewal == signing.Contract.Id || Fits(p, m, signing.Contract, PlusContracts.For(p))) && Pay(p, m))
        {
            Close(p, m);
            Receipt(m, T("Agreed: a new contract."));
        }
        else if (m.State == Stage.Notice && m.Cause is Cause.Bench or Cause.Rank && PlusPlaces.IsOn
            && PlusContracts.For(p)?.Promise.Place is { } place && Allowed(p, m, place)) Close(p, m);
    });

    private static bool Allowed(DataPlayer p, Matter m, PlusPlace place) =>
        place == PlusPlace.Starter ? Trait(p.Id, PersonTrait.Aim) >= 0 :
        place == PlusPlace.Rotation && (Trait(p.Id, PersonTrait.Aim) == 0 || m.Row == 1
            // Over playing time a Builder takes it too, unless they are older and one of your five best.
            || m.Cause == Cause.Bench && Trait(p.Id, PersonTrait.Aim) < 0 && (p.Age <= TalentAge || !FiveBest(p)));

    private static bool FiveBest(DataPlayer p) => PlusCharacter.PlaceAt(p, GlobalValues.DataTeam) == PlusPlace.Starter;

    /// <summary>Whether a letter about playing time has the academy row at all. The answer on it can still be refused.</summary>
    private static bool ShowsAcademy(DataPlayer p)
    {
        if (p.TeamId != GlobalValues.TeamId || GlobalValues.DataTeam.GetAcademyTeam() is not { } academy) return false;
        // The game's button also says no to a full team, which is shown greyed here. Its age limit follows the cheat.
        return HasSeat(academy) ? PlayerSquadCard.CanSendToAcademy(p, academy, true) : p.Age <= BuilderAcademyAge;
    }

    /// <summary>Why a player won't take the rotation or the academy over playing time, or null. The first that fits.</summary>
    private static string? WhyRefused(DataPlayer p, Matter m, Choice choice)
    {
        var aim = Trait(p.Id, PersonTrait.Aim);
        var down = choice == Choice.Academy;
        // After a missed deadline everybody takes the rotation for a month's wage.
        var asks = down || m.Row != 1;
        var shown = Visible(p.Id) && TraitShown(p.Id, PersonTrait.Aim);
        var no = T($"{p.Nick} won't agree to this.");
        if (asks && aim > 0) return shown ? T($"{p.Nick} wants a starting place.") : no;
        if (FiveBest(p) && (down || asks && aim < 0 && p.Age > TalentAge)) return T($"{p.Nick} is one of your five best.");
        if (down)
        {
            if (p.Age > (aim < 0 ? BuilderAcademyAge : TalentAge)) return shown ? T($"At {p.Age}, {p.Nick} won't go to the academy.") : no;
            var team = GlobalValues.DataTeam;
            if (team.GetAcademyTeam() is not { } academy) return T("There is no academy team.");
            if (!HasSeat(academy)) return T("The academy team is full.");
            if (p.PhysicalStatus is { CurrentStatus: PhysicalStatusType.Vacation or PhysicalStatusType.OnEvent }) return T($"{p.Nick} is on holiday or at an event.");
            if (IsLanHolding(team, academy)) return T("Not during a LAN event.");
            if (ContractEngine.IsOnLoan(p)) return T("Not during a loan.");
            if (p.IsIGL) return T($"{p.Nick} is the IGL.");
        }
        return m.Row == 1 && !m.Paid && DataFinances.Club.OperationalBudget < p.Salary ? T("The operating budget can't pay this.") : null;
    }

    /// <param name="home">The wage at your club, once a loan has begun and the contract is the borrower's.</param>
    private static bool Pay(DataPlayer p, Matter m, int home = 0)
    {
        if (m.Paid || m.Row != 1 && m.Cause != Cause.Role) return true;
        var tag = $"[QP:{m.Id}]";
        var wage = home > 0 ? home : p.Salary;
        if (!PlusContracts.IsBooked(tag))
        {
            if (DataFinances.Club.OperationalBudget < wage) return false;
            PlusTerms.Book(wage, T($"Promised place settled with {p.Nick}"), tag);
            if (!PlusContracts.IsBooked(tag)) return false;
        }
        m.Paid = true;
        if (home == 0 && m.Cause == Cause.Promise && m.Monthly > p.Salary) p.Contract.SetWage(m.Monthly);
        return true;
    }

    private static PendingOffer? StarterLoan(DataPlayer p) => Offers.Pending.FirstOrDefault(o =>
        o.Kind == OfferKind.BidForYours && o.IsLoan && o.Offer.UserId == p.Id && o.To is { IsAcademy: false } borrower
        && PlusCharacter.PlaceAt(p, borrower) == PlusPlace.Starter && o.Offer._isActiveNegolations);

    private static bool CanChoose(DataPlayer p, Matter m, Choice choice)
    {
        if (choice is Choice.Leave or Choice.Maps && m.Answer == choice.ToString()) return false; // Chosen already.
        if (choice is Choice.Leave or Choice.Profile) return true;
        if (m.State is not (Stage.Notice or Stage.Remedy or Stage.Final)) return false;
        if (m.Row == 3 && choice is not (Choice.Price or Choice.Start)) return false;
        if (m.Cause == Cause.Role) return choice == Choice.Role || choice == Choice.Pay && DataFinances.Club.OperationalBudget >= p.Salary;
        if (m is { Cause: Cause.Promise, Row: 0 }) return choice == Choice.Maps || choice == Choice.Lower && PlusPlaces.CanSettle(p);
        if (m.Row == 1 && !m.Paid && DataFinances.Club.OperationalBudget < p.Salary) return false;
        if (choice == Choice.Rotate && m.Row == 1) return PlusPlaces.IsOn && PlusContracts.IsActive;
        if (choice == Choice.Academy) return m.Cause == Cause.Bench && ShowsAcademy(p) && WhyRefused(p, m, choice) == null;
        if (m.Row != 3 && ContractMatter(m)) return choice == Choice.Renew;
        // Over playing time the rotation has a row of its own on the letter, so these two are what "Other terms" is for.
        if (choice == Choice.Terms) return m.Cause != Cause.Bench || CanChoose(p, m, Choice.Keep) || CanChoose(p, m, Choice.Loan);
        return choice switch
        {
            Choice.Price => (m.Row == 3 || Trait(p.Id, PersonTrait.Aim) <= 0) && p.TransferCost > 0 && Offers.CanWatchBids,
            Choice.Keep => Trait(p.Id, PersonTrait.Aim) <= 0 && !Recent(Find(p.Id)!.LastMate, Year) && PlusCharacter.ToKeep(p) != null,
            Choice.Start => PlusPlaces.IsOn && PlusContracts.IsActive && (m.Row == 3 ? m.Started == 0 : Allowed(p, m, PlusPlace.Starter))
                && PlusCharacter.MayPromiseStarter(PlusContracts.Starters(p.Id)),
            Choice.Rotate => PlusPlaces.IsOn && PlusContracts.IsActive && Allowed(p, m, PlusPlace.Rotation),
            Choice.Loan => PlusPlaces.IsOn && PlusContracts.IsActive && Trait(p.Id, PersonTrait.Aim) >= 0 && StarterLoan(p) != null,
            _ => false
        };
    }

    private static void Choose(DataPlayer p, string key, Choice choice, string mate = "", int price = 0) => Change(book =>
    {
        if (Live(p.Id) is not { } m || Key(m) != key || !CanChoose(p, m, choice) || !DataTeam.IsOwnedByUser(p.TeamId)) return;
        var wage = p.Salary;
        switch (choice)
        {
            case Choice.Lower:
                PlusPlaces.AskToSettle(p);
                return;
            case Choice.Loan:
                if (StarterLoan(p) is not { } loan || loan.Offer.Id != mate) return;
                (m.Loan, m.Wage) = (mate, p.Salary);
                AgreedPage.OpenEmail(loan.Email);
                return;
            case Choice.Renew:
                if (ContractWindow.WhyNot(p, alone: true) is { } reason) Messages.Show(reason);
                else PopupCreator.Instance.ShowOffer(p);
                return;
            case Choice.Terms:
                Alternatives(p, m);
                return;
            case Choice.Profile:
                GamePages.OpenPlayer(p);
                return;
            case Choice.Academy:
                // The move ends the game's own promises to the player, so that question comes first.
                Action move = () => MoveDown(p, key);
                if (!AcademyRules.AskAboutPromises(p, move)) move();
                return;
            case Choice.Role:
                if (p.TeamId != GlobalValues.TeamId) return;
                GlobalValues.DataTeam.SetIGL(p.Id);
                if (!p.IsIGL) break;
                SettleIgl(Here(book)); // Agreed, so taking the role away again today is a new matter.
                RoleGiven(book, p);
                Close(p, m);
                break;
            case Choice.Price:
                if (price != p.TransferCost || !Pay(p, m)) return;
                m.Price = price;
                Close(p, m, Stage.Price);
                if (m.Row == 3 && !m.Rewarded)
                {
                    m.Rewarded = true;
                    Reward(p, MentalChangeReason.PositiveDialog);
                }
                break;
            case Choice.Keep:
                if (PlusCharacter.ToKeep(p)?.Id != mate || !Pay(p, m)) return;
                m.Mate = mate;
                Find(p.Id)!.LastMate = Today;
                Close(p, m, Stage.Keep);
                break;
            case Choice.Pay:
                if (!Pay(p, m)) return;
                Close(p, m);
                break;
            case Choice.Start:
            case Choice.Rotate:
                if (PlusContracts.Start(p) is not { } terms || !Pay(p, m)) return;
                var place = choice == Choice.Start ? PlusPlace.Starter : PlusPlace.Rotation;
                terms.Promise = new(place, PlusCharacter.Expects(p));
                terms.Warned = null;
                PlusContracts.Run(() => PlusContracts.Recount(p.Id));
                if (m.Row == 3 || m.Row == 2 && choice == Choice.Start)
                {
                    (m.State, m.Started) = (Stage.Start, Today);
                    if (m.Row == 3) m.Until = Today + PlusNumbers.CountedDays;
                    ClearWish(Find(p.Id)!, p);
                    (m.NextPlayed, m.NextMaps) = (0, 0);
                }
                else Close(p, m);
                break;
        }
        m.Answer = choice.ToString();
        if (m.State is Stage.Price or Stage.Keep or Stage.Start || choice == Choice.Maps) Receipt(m, Agreement(p, m));
        else if (choice == Choice.Pay) Receipt(m, T($"Agreed: ${wage:N0} paid."));
        else if (choice == Choice.Role && p.IsIGL) Receipt(m, T($"Agreed: {p.Nick} is IGL again."));
        else if (choice == Choice.Rotate) Receipt(m, m.Paid ? T($"Agreed: rotation, ${wage:N0} paid.") : T("Agreed: rotation."));
        else if (choice == Choice.Start) Receipt(m, m.Paid ? T($"Agreed: a starting place, ${wage:N0} paid.") : T("Agreed: a starting place."));
        EmailCards.Refresh();
        GameParts.Refresh();
    });

    private static string Key(Matter m) => $"{m.Id}-{m.Row}";

    /// <summary>The academy answer to a letter about playing time. It can run after a question, so everything is checked again.</summary>
    private static void MoveDown(DataPlayer p, string key) => Change(book =>
    {
        if (CalendarController.Instance is { IsDayInProgress: true } || DataPlayers.Get(p.Id)?.Pointer != p.Pointer
            || Live(p.Id) is not { } m || Key(m) != key || !CanChoose(p, m, Choice.Academy)
            || GlobalValues.DataTeam.GetAcademyTeam() is not { } academy || !Pay(p, m)) return;
        SendDown(p, GlobalValues.DataTeam, academy);
        // Maps from before the move count against nobody.
        PlusContracts.Run(() => PlusContracts.Recount(p.Id));
        Uncount(Here(book), p.Id);
        Close(p, m, Stage.Academy);
        m.Until = Today + PlusNumbers.CountedDays; // The time to call them up.
        m.Answer = nameof(Choice.Academy);
        Receipt(m, Agreement(p, m));
        EmailCards.Refresh();
        GameParts.Refresh();
    });

    private static void Uncount(Club club, string id)
    {
        foreach (var match in club.Matches) match.Played.Remove(id);
    }

    private static bool _confirmed;

    private static bool ConfirmSale(TransferEmailActions __instance)
    {
        try { return !Active || BeforeSale(__instance.Content?.ContractData, () => __instance.Confirm()); }
        catch (Exception e) { Plugin.Logger.LogError(e); return true; }
    }

    private static bool SendSale(TransferOfferPopup __instance)
    {
        try
        {
            if (!Active) return true;
            var offer = __instance._offer;
            return BeforeSale(offer, () =>
            {
                if (__instance._offer?.Id == offer.Id && __instance.gameObject.activeSelf) __instance.CreateOffer();
            });
        }
        catch (Exception e) { Plugin.Logger.LogError(e); return true; }
    }

    private static bool BeforeSale(ContractOffer? offer, Action send)
    {
        lock (Gate)
        {
            if (_confirmed || offer is not { _isActiveNegolations: true } || !DataTeam.IsOwnedByUser(offer.TeamOutput)) return true;
            var named = Named(offer.UserId);
            var friend = offer.TypeContract == TypeContract.FULLTIME ? DuoWarning(offer.UserId, false) : null;
            if (named == null && friend == null) return true;
            var promise = named is var (player, agreement) ? T($"You promised {player.Nick} that {offer.User.Nick} stays until {Date(agreement.Until):d MMMM yyyy}.") : null;
            NativeUi.Ask(promise != null ? T("Agreed terms") : T($"Sell {offer.User.Nick}?"), string.Join("\n\n", new[] { promise, friend }.Where(line => line != null)), () =>
            {
                lock (Gate) if (named is { } kept && Live(kept.Player.Id) != kept.Agreement || !offer._isActiveNegolations) return;
                _confirmed = true;
                try { send(); }
                finally { _confirmed = false; }
            });
            return false;
        }
    }

    /// <summary>Whom you promised to keep this team-mate, and that agreement.</summary>
    private static (DataPlayer Player, Matter Agreement)? Named(string mate)
    {
        if (Current?.Clubs.GetValueOrDefault(GlobalValues.TeamId) is not { } club) return null;
        var named = club.Members.FirstOrDefault(pair => pair.Value.Open is { State: Stage.Keep } keep && keep.Mate == mate && keep.Until >= Today);
        return named.Value?.Open is { } agreement && DataPlayers.Get(named.Key) is { } player ? (player, agreement) : null;
    }

    private static void PriceBid(PendingOffer pending) => Change(_ =>
    {
        var id = pending.Offer.UserId;
        if (Live(id) is { State: Stage.Price } m && Today <= m.Until) SellAt(pending, m.Price, m.Accepted, offer => m.Accepted = offer);
        else if (Current?.Sections?.Break?.List.Find(b => b.Person == id && IsPriced(b)) is { } broke)
            SellAt(pending, broke.Price, broke.Accepted, offer => broke.Accepted = offer);
    });

    /// <param name="accepted">The bid that was accepted at this price before, or empty.</param>
    private static void SellAt(PendingOffer pending, int wanted, string accepted, Action<string> accept)
    {
        var offer = pending.Offer;
        // The game can call off an agreed sale. Then the price is open for the next bid.
        if (accepted != "" && DataOffers.ContractTransfers.Snapshot().Any(o => o.Id == accepted && o._isActiveNegolations)) return;
        accept("");
        if (!offer._isActiveNegolations || pending.Person.TryCast<DataPlayer>() is not { } player
            || offer.TeamOutput != player.TeamId || !DataTeam.IsOwnedByUser(player.TeamId)) return;
        var price = offer.CounterOffer > 0 ? offer.CounterOffer : pending.Price;
        // You decide yourself about someone you promised to keep.
        if (price < wanted || DataOffers.ReturnIsUserInTransfers(player) || Named(player.Id) != null) return;
        var previous = offer.TransferPrice;
        accept(offer.Id);
        offer.TransferPrice = price;
        try { ContractEngine.Instance.AddToTransfer(offer); }
        finally
        {
            if (DataOffers.ContractTransfers.Contains(offer)) DataEmails.Deactivate(pending.Email);
            else
            {
                accept("");
                offer.TransferPrice = previous;
            }
        }
    }
}
