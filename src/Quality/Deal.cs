using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using QualityLib;

namespace Quality;

/// <summary>One offer while its page is open, and what the game and the player's own emails say about it. It only reads.</summary>
internal sealed class Deal
{
    /// <summary>A price someone named. The day is null if the email about it is gone.</summary>
    /// <param name="Months">How long the payment plan of your bid is, or 0 for cash.</param>
    internal sealed record Step(DateTime? Day, DataTeam? By, int Sum, DateTime? Until, int Months = 0);

    /// <summary>A finished transfer of a club.</summary>
    internal sealed record Move(DataPlayer Player, int Fee);

    internal Deal(DataPlayer player, OfferWindow form)
    {
        (Player, Form, Offer) = (player, form, form.Offer);
        IsSelling = Offer?.Kind == OfferKind.BidForYours;
        Other = IsSelling ? Offer!.To : DataTeams.Get(player.TeamId);
        Value = MarketValue.Of(player);
        Price = Offer != null ? Fee : null; // The game has filled in what is on the table.
        Months = form.LoanMonths;
        // The form allows no day in the next ten, and shows the first one it does if theirs is sooner. Accepting books theirs all the same, and ten days from now if it has passed.
        Day = IsSelling && LoanWatch.DateOf(Offer!.Offer.TransferDate) is var theirs && theirs > Home.Today.Date ? theirs : IsSelling ? Home.Today.Date.AddDays(10) : form.Date.Date;
    }

    internal DataPlayer Player { get; }
    internal OfferWindow Form { get; }
    /// <summary>Null for a new bid.</summary>
    internal PendingOffer? Offer { get; }
    internal bool IsSelling { get; }
    /// <summary>The club on the other side.</summary>
    internal DataTeam? Other { get; }
    internal int? Value { get; }
    /// <summary>What the other club offers or asks now. Null for a new bid.</summary>
    internal int? Price { get; }
    /// <summary>The day the game books if their bid is accepted. For your own bid the day in the form when it opened.</summary>
    internal DateTime Day { get; }
    private string Months { get; }

    /// <summary>What the game calls the transfer date, with what is in the form now.</summary>
    internal DateTime Date => Accepts ? Day : Form.Date.Date;

    /// <summary>The first day the player can really move. A sale only gets as far as the contract talks on its date, and the game then waits this long. A tournament can delay both.</summary>
    internal DateTime MoveDay => IsSelling ? Date.AddDays(ContractEngine.UserDealTransferDelayDays) : Date;

    internal bool IsLoan => Form.Type == TypeContract.LOAN;
    /// <summary>What was typed. With a payment plan that is the whole price, and the game's field holds what the plan is worth.</summary>
    internal string FeeText => PaymentPlans.TotalIn(this) ?? Form.Fee;
    internal int? Fee => ReadSum(FeeText);

    /// <summary>Whether Send accepts their bid. The game then keeps the day in it, whatever the form says.</summary>
    internal bool Accepts => IsSelling && Fee == Price && (!IsLoan || Form.LoanMonths == Months);

    /// <summary>Null without a number of months the game allows.</summary>
    internal DateTime? LoanEnd => int.TryParse(Form.LoanMonths, out var months) && months >= Form.MinLoanMonths && months <= Form.MaxLoanMonths ? MoveDay.AddMonths(months) : null;

    /// <summary>The team of yours whose money it is about.</summary>
    internal DataTeam? Mine => IsSelling ? DataTeams.Get(Player.TeamId) : Form.CanChooseDestination && Form.Academy ? GlobalValues.DataTeam.GetAcademyTeam() : GlobalValues.DataTeam;

    internal static int? ReadSum(string text) => int.TryParse(string.Concat(text.Where(char.IsDigit)), out var sum) ? sum : null;

    internal static string Money(long sum) => sum < 0 ? T($"-${-sum:N0}") : T($"${sum:N0}");

    /// <summary>A typed sum with separators, or as it is if it isn't a number.</summary>
    internal static string Grouped(string text) => ReadSum(text) is { } sum ? T($"{sum:N0}") : text;

    /// <summary>The first sum in what the scout says. It is the scout's own guess, so it is as far off as on the card.</summary>
    internal static string EstimateIn(string summary) => Regex.Match(Regex.Replace(summary, "<[^>]*>", ""), @"\$\s?\d[\d.,]*\s?[KMB]?").Value.TrimEnd('.', ',', ' ');

    /// <summary>How much an estimate such as $490K or $1.2M is, or 0 if it can't be read.</summary>
    internal static double SizeOf(string estimate)
    {
        var times = estimate[^1] switch { 'K' => 1e3, 'M' => 1e6, 'B' => 1e9, _ => 1d };
        var digits = estimate.Trim('$', ' ', 'K', 'M', 'B', '\u00A0');
        digits = times > 1d ? digits.Replace(',', '.') : string.Concat(digits.Where(char.IsDigit));
        return double.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var size) ? size * times : 0d;
    }

    /// <summary>What stands above the other club's sum.</summary>
    internal static string LabelOf(string club, bool isSelling, bool isLoan) => isSelling
        ? isLoan ? T($"{club} offer, loan fee") : T($"{club} offer")
        : isLoan ? T($"{club} ask, loan fee") : T($"{club} ask");

    /// <summary>A sum compared with the market value, or empty if there is nothing to compare.</summary>
    internal static string Compare(int? sum, int? value, bool isLoan)
    {
        if (isLoan || sum is not { } fee || value is not { } worth) return "";
        var apart = Math.Abs((long)fee - worth);
        return fee == worth ? T("exactly the market value") : fee < worth ? T($"${apart:N0} below market value") : T($"${apart:N0} above market value");
    }

    /// <summary>What the club paid for a player who is there now, and when. Null if nothing says so.</summary>
    internal static (int Fee, DateTime Day)? PaidFor(DataPlayer player)
    {
        var bought = player.Contract?.History.Snapshot().Where(o => o.TransferPrice > 0 && o.TypeContract == TypeContract.FULLTIME && o.Departure == DepartureReason.None
            && !string.IsNullOrEmpty(o.TeamInput) && DataTeam.IsOwnedByUser(o.TeamInput) && !DataTeam.IsOwnedByUser(o.TeamOutput ?? "")).MaxBy(o => o.TransferDate.Ticks);
        return bought == null ? null : (bought.TransferPrice, LoanWatch.DateOf(bought.TransferDate));
    }

    /// <summary>Every price in the talks with this club about this player, the oldest first. The game doesn't keep how a round ended.</summary>
    internal List<Step> Steps()
    {
        var (steps, mine) = (new List<Step>(), GlobalValues.DataTeam);
        if (Other is not { } other) return steps;
        var days = new Dictionary<string, DateTime>();
        foreach (var email in DataEmails.Emails.Snapshot())
            if (email?.Content?.TryCast<TransferOfferContent>()?.ContractData is { } about && about.UserId == Player.Id && !string.IsNullOrEmpty(about.Id))
                days[about.Id] = days.TryGetValue(about.Id, out var known) && known <= LoanWatch.DateOf(email.Date) ? known : LoanWatch.DateOf(email.Date);

        var offers = DataOffers.TransferOffers.Snapshot().Where(o => o.UserId == Player.Id && (IsSelling ? o.TeamInput == other.Id && DataTeam.IsOwnedByUser(o.TeamOutput ?? "") : o.TeamOutput == other.Id && DataTeam.IsOwnedByUser(o.TeamInput))).ToList();
        if (Offer != null && offers.All(o => o.Id != Offer.Offer.Id)) offers.Add(Offer.Offer);
        foreach (var offer in offers.OrderBy(o => days.TryGetValue(o.Id, out var day) ? day : DateTime.MinValue))
        {
            // A bid for your player that has a price before it is your own counter-offer.
            var isMine = !IsSelling || offer.PrevTransferPrice > 0;
            var plan = IsSelling ? null : PaymentPlans.PlanOf(offer);
            steps.Add(new(days.TryGetValue(offer.Id, out var day) ? day : null, isMine ? mine : other, plan?.Total ?? offer.TransferPrice, null, plan?.Months ?? 0));
            if (offer.CounterOffer <= 0) continue;
            DateTime? answered = offer.CounterOfferDate.Year > 1 ? LoanWatch.DateOf(offer.CounterOfferDate) : null;
            var stands = !IsSelling && offer.Id == Offer?.Offer.Id;
            steps.Add(new(answered, other, offer.CounterOffer, stands ? answered?.AddDays(DaysAPriceStands) : null));
        }
        return steps;
    }

    internal const int DaysAPriceStands = 14;

    private static (string Team, long Day, List<Move> Moves)? _moves;

    /// <summary>After a signing, or for another career.</summary>
    internal static void Forget() => _moves = null;

    /// <summary>How many milliseconds the search below has taken since the game started. The test command dealpage reads it.</summary>
    internal static double SearchTime;

    /// <summary>The last two players a club bought or sold, the newest first. It looks through everyone, so the answer is kept for the day.</summary>
    internal static List<Move> LastMoves(DataTeam team, bool sold)
    {
        var key = $"{team.Id} {sold}";
        var today = Home.Today.Date.Ticks;
        if (_moves is { } known && known.Team == key && known.Day == today) return known.Moves;
        var clock = Stopwatch.StartNew();
        var found = new List<(long Day, Move Move)>();
        foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot())
            foreach (var deal in player.Contract?.History.Snapshot() ?? new())
                if ((sold ? deal.TeamOutput : deal.TeamInput) == team.Id && !string.IsNullOrEmpty(deal.TeamInput) && deal.TeamInput != deal.TeamOutput
                    && deal.TypeContract == TypeContract.FULLTIME && deal.Departure == DepartureReason.None && deal.TransferDate.Ticks <= today + TimeSpan.TicksPerDay - 1)
                    found.Add((deal.TransferDate.Ticks, new(player, deal.TransferPrice)));
        var moves = found.OrderByDescending(f => f.Day).Take(2).Select(f => f.Move).ToList();
        _moves = (key, today, moves);
        SearchTime += clock.Elapsed.TotalMilliseconds;
        return moves;
    }
}
