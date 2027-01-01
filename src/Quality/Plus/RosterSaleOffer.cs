using System;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>Offering the roster yourself: the button on the academy's pages, the wait, and the answer.</summary>
internal static partial class RosterSale
{
    private static void AttachOffer() =>
        ScreenButtons.Add(Plugin.Id, T("Offer roster"), AskToOffer, () => IsOn && !RosterSaleData.LeftAlone && IsAcademyOnScreen());

    /// <summary>The academy's own page or its Squad page.</summary>
    private static bool IsAcademyOnScreen()
    {
        if (!GamePages.IsOpen || GlobalValues.DataTeam?.GetAcademyTeam() is not { } academy) return false;
        var window = MainWindows._instance._currentWindow;
        return (window?.TryCast<OrganizationWindow>()?._team ?? window?.TryCast<SquadWindow>()?._team)?.Id == academy.Id;
    }

    private static void AskToOffer()
    {
        if (GamePages.IsCovered() || CalendarController.Instance is { IsDayInProgress: true }) return;
        var title = T("Offer your academy roster");
        if (WhyNoOffer(loose: false) is { } reason) NativeUi.Tell(title, reason);
        else NativeUi.Ask(title, T("Do you want to offer your academy roster to other clubs? You get an answer within 14 days, and you can offer it again after 60 days. Nobody leaves before you accept an offer."), () =>
        {
            if (OfferRoster(loose: false)) Messages.Show(T($"Your academy roster is on offer. You get an answer by {DateOf(LastReply(Book)):d MMMM}."));
        });
    }

    private static bool IsOnOffer(RosterSaleData.SaleFile file) => file.Again > 0 && file.ReplyFrom > 0 && file.RepliedOn == 0;

    private static int LastReply(RosterSaleData.SaleFile file) => file.Again + RosterSaleRules.AnswerDays;

    private static bool MustWait(RosterSaleData.SaleFile file) => file.Again > 0 && Day < file.Again + RosterSaleRules.AgainDays;

    /// <summary>Why the roster can't be offered now, or null.</summary>
    /// <param name="loose">Without the 180 days and the waits, for the test tools.</param>
    private static string? WhyNoOffer(bool loose)
    {
        var file = Book;
        if (file.Open != null) return T("You already have an offer for your academy roster. It is in your mail.");
        if (IsOnOffer(file)) return T($"Your academy roster is on offer. You get an answer by {DateOf(LastReply(file)):d MMMM}.");
        if (!loose && file.LastSale > 0 && RosterSaleData.AddMonths(file.LastSale, RosterSaleRules.SaleMonths) is var free && Day < free)
            return T($"You sold an academy roster less than 12 months ago. You can offer the next one from {DateOf(free):d MMMM yyyy}.");
        if (!loose && MustWait(file)) return T($"You can offer your academy roster again from {DateOf(file.Again + RosterSaleRules.AgainDays):d MMMM yyyy}.");
        var ready = GlobalValues.DataTeam?.GetAcademyTeam() is { } academy ? Roster(academy).Count(player => Eligible(player, false, loose)) : 0;
        return RosterSaleRules.Enough(ready) ? null
            : T("You need at least three academy players who have been at your club for 180 days and are not on loan or in a deal.");
    }

    private static bool OfferRoster(bool loose)
    {
        if (!IsOn || !GameEvents.IsCareerOpen || RosterSaleData.LeftAlone || WhyNoOffer(loose) != null) return false;
        var file = Book;
        file.Club = GlobalValues.TeamId;
        file.Again = Day;
        file.ReplyFrom = Day + Random.Shared.Next(RosterSaleRules.ReplySoonest, RosterSaleRules.ReplyLatest + 1);
        file.RepliedOn = 0;
        file.AnyPlayers = loose;
        return true;
    }

    /// <summary>From the day of the reply it looks for a club each morning. On the last day it says that there is none.</summary>
    private static void AnswerOffer(RosterSaleData.SaleFile file)
    {
        if (Day < file.ReplyFrom) return;
        if (Day <= LastReply(file) && Find(null, file.AnyPlayers) is { } bid)
        {
            Write(bid, file.AnyPlayers);
            return;
        }
        if (Day < LastReply(file)) return;
        file.RepliedOn = Day;
        var again = DateOf(Math.Max(Day, file.Again + RosterSaleRules.AgainDays));
        Emails.Send(T("Nobody wants your academy roster"), T($"You offered your academy roster, but no club was interested. You can offer it again from {again:d MMMM yyyy}."));
    }

    private static DateTime DateOf(int day) => new(day * TimeSpan.TicksPerDay);

    /// <summary>Makes the offer some days older, for a test.</summary>
    private static void Age(int days)
    {
        Book.Again -= days;
        Book.ReplyFrom -= days;
    }
}
