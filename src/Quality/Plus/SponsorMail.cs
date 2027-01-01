using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;

namespace Quality;

/// <summary>The emails about sponsors. The letter says enough without its card, and the card has the buttons.</summary>
internal static partial class Finances
{
    private const string Card = "sponsor-deal";

    private static void AttachMail()
    {
        EmailCards.Register(Plugin.Id, Card, DrawCard);
        EmailCards.RegisterQuestion(Plugin.Id, Card, card => { lock (Gate) return IsActive && Asking(card.Data) != null; });
        EmailCards.Register(Plugin.Id, RescueCard, DrawRescue);
        EmailCards.RegisterQuestion(Plugin.Id, RescueCard, card => { lock (Gate) return IsActive && OpenRescue(card.Data) != null; });
    }

    private static string KeyOf(DataSponsor sponsor, Contract deal) => $"{deal.Letter}|{sponsor.Id}";

    /// <summary>The sponsor and the deal an email still asks about.</summary>
    private static (DataSponsor Sponsor, Contract Deal)? Asking(string key) =>
        (GlobalValues.DataTeam?.GetSponsors()).Snapshot().FirstOrDefault(s => s != null && key.EndsWith("|" + s.Id, StringComparison.Ordinal)) is { } sponsor
        && _open?.Sponsors.GetValueOrDefault(sponsor.Id) is { Asks: not SponsorQuestion.None } deal && KeyOf(sponsor, deal) == key ? (sponsor, deal) : null;

    private static void Ask(DataSponsor sponsor, Contract deal, SponsorQuestion question, int until, string subject, string body)
    {
        (deal.Asks, deal.Letter, deal.Until) = (question, Today, until); // The game counts the email before Send returns.
        EmailCards.Send(Plugin.Id, Card, KeyOf(sponsor, deal), subject, body, EmailAuthorFactory.Create(sponsor));
    }

    private static void AskSigning(DataSponsor sponsor, Contract deal, int sum) => Ask(sponsor, deal, SponsorQuestion.Signing, Today + DaysToChoose, T($"{sponsor.Name}: choose our deal"),
        T($"We are glad to work with you, for about {Deal.Money(sum)} a month. Choose a deal by {Date(Today + DaysToChoose):d MMMM yyyy}. Until then, and without an answer, it is a Safe deal for 12 months."));

    private static void AskRenewal(DataSponsor sponsor, Contract deal, int sum)
    {
        if (deal.Leaves)
        {
            Emails.Send(T($"{sponsor.Name} won't renew"),
                T($"Our contract ends on {Date(deal.End):d MMMM yyyy}. Far fewer people watched your matches than when we signed, so we won't renew it. We pay until then."), EmailAuthorFactory.Create(sponsor));
            return;
        }
        Ask(sponsor, deal, SponsorQuestion.Renewal, deal.End - 1, T($"{sponsor.Name}: a new contract?"),
            T($"Our contract ends on {Date(deal.End):d MMMM yyyy}. We would like to go on, for about {Deal.Money(sum)} a month. Without an answer it goes on as a Safe deal for 12 months."));
    }

    private static void TellPaid(List<(DataSponsor Sponsor, int Sum)> paid) => Emails.Send(T($"Sponsor income: {Deal.Money(paid.Sum(p => (long)p.Sum))}"),
        T($"Your sponsors have paid for {Date(Today):MMMM yyyy}.") + "\n\n" + string.Join("\n", paid.Select(p => $"{p.Sponsor.Name}: {Deal.Money(p.Sum)}")));

    private static void TellGoal(DataSponsor sponsor, Goal goal, int bonus) => Emails.Send(
        bonus > 0 ? T($"Sponsor goal reached: {Deal.Money(bonus)}") : T("Sponsor goal reached: no bonus"),
        (bonus > 0 ? T($"{sponsor.Name} has paid a bonus of {Deal.Money(bonus)}.") : T($"{sponsor.Name} pays no bonus for it. What you got in the last 12 months has reached the limit of 4% of your income."))
            + "\n\n" + Text(goal), EmailAuthorFactory.Create(sponsor));

    private static void TellGone(DataSponsor sponsor) => Emails.Send(T($"The contract with {sponsor.Name} is over"), T("You have room for another sponsor of this kind."));

    internal static string Name(SponsorDeal deal) => deal switch { SponsorDeal.Audience => T("Audience"), SponsorDeal.Results => T("Results"), _ => T("Safe") };

    private static string Text(Goal goal) => goal.Kind switch
    {
        SponsorGoal.Events => T(goal.Target, "Play 1 event", $"Play {goal.Target} events"),
        SponsorGoal.Places => T(goal.Target, "Finish 1 event in the top four", $"Finish {goal.Target} events in the top four"),
        SponsorGoal.Keep => T($"{DataPlayers.Get(goal.Who)?.Nick ?? "?"} is still with you on the last day"),
        _ => T($"Someone from {Translations.Country(goal.Who)} is in your main squad on the last day")
    };

    private static void DrawCard(Panel panel, EmailCard card)
    {
        lock (Gate)
        {
            if (!IsActive) return; // It rests, and the game's rules count.
            if (Asking(card.Data) is not var (sponsor, deal))
            {
                panel.Note(T("There is nothing left to answer here."));
                return;
            }
            var club = GlobalValues.DataTeam;
            var sum = Bases(club, club.GetSponsors().Snapshot().Where(s => s != null))[sponsor.Id];
            PersonCharacter.AnswerRow(panel, T("Open the offer"), T("The three deals beside each other, on the Sponsors page."), ButtonColor.Yellow, true, () => SponsorsPage.OpenOffer(sponsor.Id));
            foreach (var months in new[] { Short, Long })
            {
                panel.Note(T($"{months} months. Each goal pays {Deal.Money(BonusOf(sum, months))}, and a missed one costs nothing else:"));
                panel.Note(string.Join("\n", Fit(deal.Offered, SponsorDeal.Safe, months).Select(Text)));
                foreach (var kind in Enum.GetValues<SponsorDeal>())
                    PersonCharacter.AnswerRow(panel, T($"{Name(kind)}, {months} months"), Terms(kind, sum, deal, months), kind == SponsorDeal.Safe ? ButtonColor.Green : ButtonColor.Cyan, true,
                        () => Choose(sponsor.Id, deal.Letter, kind, months));
            }
            if (deal.Asks == SponsorQuestion.Renewal)
                PersonCharacter.AnswerRow(panel, T("Let it end"), T($"They pay until {Date(deal.End):d MMMM yyyy} and then leave."), ButtonColor.Red, true,
                    () => Choose(sponsor.Id, deal.Letter, SponsorDeal.Safe, Long, leaves: true));
            panel.Note(T("Goal bonuses and everything a deal pays above Safe share a limit of 4% of your income in 12 months."));
        }
    }

    private static string Terms(SponsorDeal kind, int sum, Contract deal, int months) => kind switch
    {
        SponsorDeal.Audience => T($"{Deal.Money(FixedOf(kind, sum))} a month, and up to {Deal.Money(MostExtra(kind, sum))} more by the viewers of the last six months."),
        SponsorDeal.Results => T($"{Deal.Money(FixedOf(kind, sum))} a month, and up to {Deal.Money(MostExtra(kind, sum))} more for the best place of the month.") + " "
            + (deal.Offered.Count > 2 ? T($"Instead of the third goal: {Text(Fit(deal.Offered, kind, months)[^1])}.") : T($"One more goal: {Text(Fit(deal.Offered, kind, months)[^1])}.")),
        _ => T($"{Deal.Money(sum)} every month.")
    };
}
