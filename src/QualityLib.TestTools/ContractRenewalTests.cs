using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class ContractRenewalTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("contracts: bulk renewals match the game window", Mod, Renewals, fresh: true);
        Tests.BuiltIn("contracts: offer caps and payroll", Mod, Caps, fresh: true);
        Tests.BuiltIn("contracts: the same day, not the same minute", Mod, SameDay, fresh: true);
        Tests.BuiltIn("contracts: replies arrive by email", Mod, Replies, fresh: true);
        Tests.BuiltIn("contracts: the academy's wages come out of the club's", Mod, AcademyWages, fresh: true);
    }

    /// <summary>The list was read on one day. The clock may move on after that, but a new day makes it out of date.</summary>
    private static IEnumerable<Wait> SameDay()
    {
        var now = GlobalValues.CurrentDate;
        var terms = new ContractRenewals.Terms(24, ContractRenewals.WageRule.Market, 0);
        try
        {
            var renewals = ContractRenewals.Read() ?? throw new TestFailed("could not read the test club");
            var two = renewals.Members.Where(m => m.Blocked == null && m.MarketWage > 0).Take(2).Select(m => m.Id).ToArray();
            Same(2, two.Length, "people who can get an offer");
            var offers = DataOffers.ContractOffers.Count;

            GlobalValues.CurrentDate = now.AddDays(1);
            var late = renewals.Send(two.ToHashSet(), terms);
            Same((0, offers), (late.Sent, DataOffers.ContractOffers.Count), "offers sent on the next day");
            Same(2, late.LeftOut.Count(o => o.Reason == "Career or day changed"), "people left out because of the new day");

            GlobalValues.CurrentDate = now.AddMinutes(1);
            Same(1, renewals.Send(new HashSet<string> { two[0] }, terms).Sent, "offers sent a minute later");
            GlobalValues.CurrentDate = now.Date.AddMinutes(23 * 60 + 59);
            Same(1, renewals.Send(new HashSet<string> { two[1] }, terms).Sent, "offers sent in the last minute of the day");
        }
        finally { GlobalValues.CurrentDate = now; }
        yield break;
    }

    /// <summary>On payday the game takes what the academy's own purse can't pay from the club's wage budget.</summary>
    private static IEnumerable<Wait> AcademyWages()
    {
        var club = GlobalValues.DataTeam;
        var academy = Experiments.Academy();
        var purse = DataFinances.LedgerOfUserSquad(academy);
        var (budget, own) = (DataFinances.WageBudget, purse.WageBudget);
        try
        {
            foreach (var member in academy.GetAllMembers().Snapshot()) if (member.Contract != null) member.Contract.Salary = 1000;
            var main = UserEventEngine.GetFirstTeamPayroll(club).Snapshot().Sum(p => (long)(p.Contract?.Salary ?? 0));
            var reserves = academy.GetAllMembers().Snapshot().Sum(p => (long)(p.Contract?.Salary ?? 0));
            Check(reserves > 0, "the test academy has no wages");
            DataFinances.WageBudget = (int)(main + reserves);
            foreach (var (inPurse, fromClub) in new[] { (0, main + reserves), (500, main + reserves - 500), ((int)reserves + 5000, main) })
            {
                purse.WageBudget = inPurse;
                var (paid, rest) = (ContractRenewals.Read() ?? throw new TestFailed("could not read the test club")).Project(new HashSet<string>(), new(24, ContractRenewals.WageRule.Current, 0));
                Same(fromClub, paid.Now, $"wages from the club's budget with {inPurse} in the academy's purse");
                Same(main + reserves, paid.Now + rest.Now, "all wages");
                Check(paid.Covered && rest.Covered, "wages the club can pay counted as too much");
            }

            // What the game itself does with an empty purse.
            purse.WageBudget = -(int)reserves;
            FinancesEventEngine.CoverAcademyWageDebt(CreatorDataEmails.Emails);
            Same(main, (long)DataFinances.WageBudget, "the club's wage budget after paying for the academy");
            Same(0, purse.WageBudget, "the academy's purse after the club paid");
        }
        finally { (DataFinances.WageBudget, purse.WageBudget) = (budget, own); }
        yield break;
    }

    private static IEnumerable<Wait> Replies()
    {
        var renewals = ContractRenewals.Read() ?? throw new TestFailed("could not read the test club");
        var ids = renewals.Members.Where(m => m.Blocked == null && m.MarketWage > 0).Take(3).Select(m => m.Id).ToHashSet();
        Same(3, ids.Count, "people who can get an offer");
        Same(3, renewals.Send(ids, new(24, ContractRenewals.WageRule.Market, 0)).Sent, "offers sent");
        var waiting = DataOffers.ContractOffers.Snapshot().Where(o => ids.Contains(o.UserId)).ToList();
        Same(3, waiting.Count, "offers waiting for a reply");
        Check(!waiting.Any(HasReply), "a reply arrived on the day of the offer");
        var due = waiting.ToDictionary(o => o.Id, o => o.CheckDate.Date.Ticks);

        // Without a lawyer the game takes up to a week.
        for (var day = 0; day < 10 && waiting.Count > 0; day++)
        {
            // Clear what holds up the day, but keep the talks that are still open.
            Situation.Clear();
            foreach (var offer in waiting) DataOffers.ContractOffers.Add(offer);
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
            yield return Wait.Pause(0.2f);
            foreach (var offer in waiting.Where(HasReply))
                Check(due[offer.Id] <= GlobalValues.CurrentDate.Date.Ticks, $"the reply from {offer.UserId} came before its date");
            waiting.RemoveAll(HasReply);
        }
        Check(waiting.Count == 0, $"no reply by email from {string.Join(", ", waiting.Select(o => o.UserId))}");
    }

    private static bool HasReply(ContractOffer offer) => DataEmails.Emails.Snapshot().Any(e => e.IsIncoming && IsAbout(e, offer));

    private static bool IsAbout(DataEmail email, ContractOffer offer) =>
        email.Content?.TryCast<ContractOfferContent>()?.ContractData?.Id == offer.Id;

    private static IEnumerable<Wait> Caps()
    {
        var budget = DataFinances.WageBudget;
        try
        {
            // Below the limit of twice the budget the game takes a wage, and above it says no. An offer must never be lowered without a word.
            DataFinances.WageBudget = 0;
            var market = new ContractRenewals.Terms(24, ContractRenewals.WageRule.Market, 0);
            var broke = ContractRenewals.Read() ?? throw new TestFailed("could not read the test club");
            var everyone = broke.Members.Where(m => m.Blocked == null && m.MarketWage > 0).OrderBy(m => m.MarketWage).ToList();
            var queued = DataOffers.ContractOffers.Count;
            Check(everyone.Count > 1 && everyone.All(m => broke.Wage(m, market) == m.MarketWage && broke.WhyNot(m, market) == "Over the wage limit"), "without a wage budget the offers aren't shown in full with the reason");
            var none = broke.Send(everyone.Select(m => m.Id).ToHashSet(), market);
            Same((0, queued), (none.Sent, DataOffers.ContractOffers.Count), "offers sent without a wage budget");
            Same(everyone.Count, none.LeftOut.Count(o => o.Reason == "Over the wage limit"), "people left out without a wage budget");

            // Enough for the cheapest, not for the most expensive.
            var (low, high) = (everyone[0], everyone[^1]);
            DataFinances.WageBudget = (low.MarketWage + 1) / 2;
            Check(high.MarketWage > 2 * DataFinances.WageBudget, "everyone in the test club earns about the same");
            var small = ContractRenewals.Read() ?? throw new TestFailed("could not read the test club");
            var two = new HashSet<string> { low.Id, high.Id };
            var (planned, _) = small.Project(two, market);
            Same(planned.Now - low.Wage + low.MarketWage, planned.After, "payroll with only the offer that can be sent");
            var some = small.Send(two, market);
            Same(1, some.Sent, "offers sent with a small wage budget");
            Same("Over the wage limit", some.LeftOut.Single(o => o.Name == high.Name).Reason, "why the other is left out");
            var only = DataOffers.ContractOffers[queued];
            Same((low.Id, low.MarketWage), (only.UserId, only.Salary), "the offer that was sent");

            var target = everyone.First(m => m.Group == ContractRenewals.Group.MainTeam && m.Id != low.Id);
            DataFinances.WageBudget = target.MarketWage;
            var renewals = ContractRenewals.Read() ?? throw new TestFailed("could not read the test club");
            var member = renewals.Members.Single(m => m.Id == target.Id);
            var selected = new HashSet<string> { member.Id };
            var terms = new ContractRenewals.Terms(100, ContractRenewals.WageRule.AboveMarket, 50);
            var (payroll, _) = renewals.Project(selected, terms);
            Check(!payroll.Covered, "the test club should be over its wage budget");
            Career.MaxMorale(GlobalValues.DataTeam);
            var person = DataPlayers.Get(member.Id);
            var morale = person.MentalStatus.CurrentStatus;

            var offers = DataOffers.ContractOffers.Count;
            renewals.Send(new HashSet<string>(), terms);
            Same(offers, DataOffers.ContractOffers.Count, "game offers without a selection");
            renewals.Send(selected, terms);
            Same(offers + 1, DataOffers.ContractOffers.Count, "game offers when payroll is over budget");
            var offer = DataOffers.ContractOffers[offers];
            Same(60, offer.DurationMonth, "the game's maximum full-time term");
            Same((member.MarketWage * 150 + 50) / 100, offer.Salary, "the wage that was offered");
            Same(morale, person.MentalStatus.CurrentStatus, "morale when a happy player receives an offer");
            var roster = UserEventEngine.GetFirstTeamPayroll(GlobalValues.DataTeam).Snapshot();
            Same(roster.Sum(p => p.Id == offer.UserId ? (long)offer.Salary : p.Contract.Salary), payroll.After, "payroll on the actual offer terms");
            Same(target.MarketWage, DataFinances.WageBudget, "the wage budget after making an offer");
        }
        finally { DataFinances.WageBudget = budget; }
        yield break;
    }

    private static IEnumerable<Wait> Renewals()
    {
        Set(Mod, "OfferPage", false); // The game's own window.
        var club = GlobalValues.DataTeam;
        var academy = Experiments.Academy();
        var moved = club.GetAllPlayers().Snapshot().Last(p => p.Contract is { IsContract: true } && !ContractEngine.IsContractOfferBlocked(p));
        club.MainSquad.Remove(moved.Id);
        club.FullSquad.Remove(moved.Id);
        academy.FullSquad.Add(moved.Id);
        moved.TeamId = academy.Id;

        var before = ContractRenewals.Read() ?? throw new TestFailed("could not read the test club");
        var wanted = Enum.GetValues<ContractRenewals.Group>()
            .Select(group => before.Members.First(m => m.Group == group && m.Blocked == null)).ToArray();
        var ids = wanted.Select(m => m.Id).ToHashSet();
        var blocked = before.Members.Where(m => !ids.Contains(m.Id)).ToArray();
        Check(blocked.Length > 0, "the fixture needs someone on a refusal cooldown");
        foreach (var member in blocked)
            DataOffers.BanPlayers.Add(new BanList(member.Id, GlobalValues.CurrentDate.AddDays(10)));
        // A cooldown is over on its last day, so this one must not keep anyone out.
        DataOffers.BanPlayers.Add(new BanList(wanted[0].Id, GlobalValues.CurrentDate.Date));

        var offerCount = DataOffers.ContractOffers.Count;
        var mailCount = DataEmails.Emails.Count;
        Set(Mod, "SquadPage", false); // Quality's page has a button of its own instead.
        try
        {
            Check(GamePages.Open("squad"), "could not open Squad");
            yield return PageReady("squad", 0.5f);
            ScreenButtons.Refresh();
            Click("Contracts");
            Check(ModMenu.IsOpen, "Squad did not open Contracts");
            Check(!Find("Send offers").interactable, "could send with every check box off");
            Find("Send offers").onClick.Invoke();
            Same(offerCount, DataOffers.ContractOffers.Count, "offers with no one checked");
            Same(mailCount, DataEmails.Emails.Count, "email with no one checked");
            Click("Everyone");
            Check(Find("Send offers").interactable, "no eligible person was selected");
            Click("Nobody");
            Check(!Find("Send offers").interactable, "Nobody left someone checked");
            Click("Everyone");
            Click("Close");
            Same(offerCount, DataOffers.ContractOffers.Count, "offers after closing with people checked");
            Same(mailCount, DataEmails.Emails.Count, "email after closing with people checked");

            Check(GamePages.Open("staffsquad"), "could not open Staff");
            yield return PageReady("staffsquad", 0.5f);
            ScreenButtons.Refresh();
            Click("Contracts");
            Check(ModMenu.IsOpen, "Staff did not open Contracts");
            ModMenu.Close();

            ModMenu.Open(ModMenu.Page(Mod, "Quality").SubPage("Contracts"));
            Click("Offer renewals to players and staff");
            Click("Everyone");
            Click("Monthly wage");
            Click("Market value");

            var main = UserEventEngine.GetFirstTeamPayroll(club).Snapshot();
            var reserves = academy.GetAllMembers().Snapshot();
            var now = main.Concat(reserves).Sum(p => (long)(p.Contract?.Salary ?? 0));
            var wages = main.Concat(reserves).Where(p => ids.Contains(p.Id)).ToDictionary(p => p.Id,
                p => p.ComputeWage(club.Id, false));
            var after = main.Concat(reserves).Sum(p => wages.TryGetValue(p.Id, out var wage) ? (long)wage : (p.Contract?.Salary ?? 0));
            Check(Active<TMP_Text>().Any(text => text.text.StartsWith($"Monthly wages  ${now:N0} now  →  ${after:N0} after")),
                "the preview did not show the club's monthly payroll and the cost of the selected changes");

            // The game's clock moves on by minutes while the window is open. That is still the same day.
            GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddMinutes(1);
            Click("Send offers");
            var sent = DataOffers.ContractOffers.Snapshot().Skip(offerCount).ToArray();
            Same(3, sent.Length, "the number of offers queued with the game");
            Check(ids.SetEquals(sent.Select(o => o.UserId)), "the game queued an offer for someone left out");
            // The game queues an offer before it writes the email, so an error in between is worth more than a missing email.
            Same("", string.Join("; ", Errors.Take()), "errors while sending");
            foreach (var offer in sent) AssertSentMail(offer);
            Check(Active<TMP_Text>().Any(text => text.text.Contains("3 offers sent")), "the result did not count the sent offers");
            Check(Active<TMP_Text>().Any(text => text.text == "Refusal cooldown"), "the result did not explain the omissions");
            ModMenu.Close();

            foreach (var offer in sent)
            {
                var person = offer.User;
                var batch = Copy(offer);
                ContractEngine.Instance.DeactivatedOffer(offer);
                var offersBefore = DataOffers.ContractOffers.Count;
                PopupCreator.Instance.ShowOffer(person);
                var popup = PopupCreator.Instance._popupContractOffer;
                Check(popup.gameObject.activeInHierarchy, "the game's own offer window did not open");
                popup._wageTxt.text = wages[person.Id].ToString();
                popup._durationTxt.text = "24";
                popup.CreateOffer();
                Same(offersBefore + 1, DataOffers.ContractOffers.Count, "offers queued by the game's window");
                var manual = DataOffers.ContractOffers[offersBefore];
                AssertSentMail(manual);
                Same(batch, Copy(manual), "the batch offer's terms");
                // The game draws each reply date at random, so the two can differ.
                Check(offer.CheckDate.Ticks > offer.CreateDate.Ticks, "the batch offer has no reply date");
                Same(wages[person.Id], batch.Wage, "the offered wage");
                Same(24, batch.Months, "the offered length");
                Same(person.TeamId == academy.Id, batch.Academy, "the renewal destination");
            }
            Same(now, main.Concat(reserves).Sum(p => (long)(p.Contract?.Salary ?? 0)), "wages before anyone agrees to an offer");
        }
        finally
        {
            ModMenu.Close();
            PopupCreator.Instance._popupContractOffer.gameObject.SetActive(false);
        }
    }

    internal static void AssertSentMail(ContractOffer offer)
    {
        var mail = DataEmails.Emails.Snapshot().SingleOrDefault(e => !e.IsIncoming && IsAbout(e, offer));
        Check(mail != null, $"the game did not keep the outgoing contract email for {offer.UserId}");
        Same(offer.UserId, mail!.Author.AuthorId, "the recipient of the outgoing contract email");
        Check(!string.IsNullOrEmpty(mail.Subject) && !string.IsNullOrEmpty(mail.Body), "the outgoing contract email has no subject or body");
    }

    private static Button Find(string name) => (Active<Button>().FirstOrDefault(button => button.name == name) ?? Active<Button>().FirstOrDefault(button => Caption(button) == name))
        ?? throw new TestFailed($"could not find the {name} button");

    private static void Click(string name)
    {
        if (OpenDropdown(name)) return;
        var button = Find(name);
        Check(button.interactable, $"the {name} button was disabled");
        button.onClick.Invoke();
    }

    private static Offer Copy(ContractOffer o) => new(o.UserId, o.TeamInput, o.TeamOutput, o.TypeContract,
        o.DurationMonth, o.Salary, o.TransferPrice, o.CreateDate.Ticks, o.TransferDate.Ticks,
        o.RoundNumber, o.Points, o.CounterOffer, o.PrevTransferPrice, o.ToAcademy, o.IsPendingContractNegotiation);

    private sealed record Offer(string User, string Buyer, string Seller, TypeContract Type, int Months, int Wage,
        int Fee, long Created, long Starts, int Round, int Points, int Counter, int PreviousFee, bool Academy, bool Pending);
}
