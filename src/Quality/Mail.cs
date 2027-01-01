using System;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

/// <summary>Useful emails, and fewer of the others.</summary>
internal sealed class Mail
{
    public enum News { Daily, Weekly, Never }

    private static readonly int[] Ages = { 0, 7, 14, 30, 60, 90 };

    private readonly ConfigEntry<bool> _newPage, _groupTabs, _goodToKnow, _staff, _counterOffers, _topPlayers, _reports;
    private readonly ConfigEntry<News> _transfers;
    private readonly ConfigEntry<MailBadge> _badge;
    private readonly ConfigEntry<int> _delete;
    private readonly SavedPlayers _saved;
    private readonly LoanSeats _seats;
    private readonly TopPlayerCards _cards;
    private readonly MvpEmails _mvps;
    private readonly CareerEmails _careers;
    private readonly Articles _articles;

    internal Mail(ConfigFile file, HallOfFame hall)
    {
        const string s = "Mail";
        MailPage.TrackKinds = true;
        _badge = file.Bind(s, "BadgeCounts", MailBadge.ToAnswer, "What the number beside Mail counts.");
        _badge.SettingChanged += (_, _) => MailPage.Badge = _badge.Value;
        MailPage.Badge = _badge.Value;
        _newPage = file.Bind(s, "NewMailPage", true, "Shows an overview with days and groups in place of the game's list of emails.");
        _groupTabs = file.Bind(s, "GroupTabs", true, "A tab for each group of emails on the new Mail page. Off: All, Inbox and Outbox.");
        _goodToKnow = file.Bind(s, "GoodToKnow", true, "Shows unread reports and contract reminders of the last 7 days above the days on the new Mail page.");
        foreach (var option in new[] { _newPage, _groupTabs, _goodToKnow }) option.SettingChanged += (_, _) => ShowPage();
        ShowPage();
        _saved = new(file, s);
        _seats = new(file, s);
        _staff = file.Bind(s, "StaffContractReminders", true, "Sends an email 6, 3 and 1 months before a staff contract ends.");
        _counterOffers = file.Bind(s, "FillCounterOffers", true, "Fills in the terms a player or staff member asked for.");
        _counterOffers.SettingChanged += (_, _) => Negotiations.FillCounterOffers = _counterOffers.Value;
        Negotiations.FillCounterOffers = _counterOffers.Value;
        _transfers = file.Bind(s, "TransferNews", News.Daily, "How often the game sends its transfer news.");
        _delete = file.Bind(s, "DeleteReadAfter", 0, "Deletes emails you have read after this many days. 0 keeps them.");
        _transfers.SettingChanged += (_, _) => Apply();
        Apply();
        _topPlayers = file.Bind(s, "TopPlayerRating", true, "Shows a larger card with the player's whole season in the emails about the yearly top 20.");
        _cards = new(hall);
        _topPlayers.SettingChanged += (_, _) => ShowCards();
        ShowCards();
        _mvps = new(file, s);
        _reports = file.Bind(s, "ReportCards", true, "Shows the game's report emails as cards: the end of a tournament, the report before a match, the monthly report, the finance report, the transfer news, the reputation changes, the sticker money and the new club ratings.");
        _reports.SettingChanged += (_, _) => ShowReports();
        ShowReports();
        PreMatchCard.Watch(); // Also with the cards off, as they can be turned on for an email that is already there.
        _careers = new(file, s);
        _articles = new(file, s);
        DayAdvance.After(Plugin.Id, NewDay);
    }

    private void ShowPage() => (MailPage.GroupTabs, MailPage.Highlights, MailPage.NewPage) = (_groupTabs.Value, _goodToKnow.Value, _newPage.Value);

    private void ShowCards() => TopPlayerEmails.Draw = _topPlayers.Value ? _cards.Draw : null;

    /// <summary>One line for each kind of report that has a card.</summary>
    private void ShowReports()
    {
        var on = _reports.Value;
        ReportEmails.Draw<TournamentFinalContent>(on ? TournamentEndCard.Draw : null);
        ReportEmails.Draw<MapStatsReportContent>(on ? PreMatchCard.Draw : null);
        ReportEmails.Draw<MonthlyReportContent>(on ? MonthlyCard.Draw : null);
        ReportEmails.Draw<TransferNewsContent>(on ? TransferNewsCard.Draw : null);
        ReportEmails.Draw<ReputationChangesContent>(on ? ReputationCard.Draw : null);
        ReportEmails.Draw<FinanceReportContent>(on ? FinanceCard.Draw : null);
        ReportEmails.Draw<StickerMoneyContent>(on ? StickerCard.Draw : null);
        ReportEmails.Draw<ClubRatingRecalcContent>(on ? RatingCard.Draw : null);
    }

    private void Apply() => TransferNews.Days = _transfers.Value switch { News.Weekly => 7, News.Never => 0, _ => 1 };

    internal void AddPage() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Mail"))
        .Toggle(T("New mail page"), _newPage, T("Mail opens on an overview: what needs an answer, what is good to know, then your emails by day. Off: the game's own page."))
        .Group(() => _newPage.Value, page => page
            .Toggle(T("   Group tabs"), _groupTabs, T("A tab for each group, such as Matches or Transfer news. Off: All, Inbox and Outbox."))
            .Toggle(T("   Good to know"), _goodToKnow, T("Unread reports and contract reminders from the last 7 days, above the days.")))
        .EnumChoice(T("Badge counts"), _badge, v => v switch
        {
            MailBadge.ToAnswer => T("To answer"), MailBadge.ToAnswerAndClub => T("To answer and unread club emails"), _ => T("All unread"),
        }, T("The number beside Mail. Club emails include matches, your team and club finances."))
        .Toggle(T("Staff contract reminders"), _staff, T("An email 6, 3 and 1 months before a staff contract ends, in both teams. The game already does this for players."))
        .Toggle(T("Loan return warnings"), _seats.On, T($"An email when one of your players comes back from loan within {LoanSeats.Days} days and the squad will be full. The game would release them for nothing."))
        .Toggle(T("Fill in counter-offers"), _counterOffers, T("Start with the wage and contract length they asked for. You can still edit the offer before sending it."))
        .Toggle(T("Detailed top 20 emails"), _topPlayers, T("The emails about the yearly top 20 show the player's whole season: EMTV rating, trophies, MVP awards, results and rankings. A click on the twenty marks opens that top 20 if Hall of fame is on. Off shows the game's own card."))
        .EnumChoice(T("MVP emails"), _mvps.For, v => v switch
        {
            MvpEmails.Which.Never => T("Never"), MvpEmails.Which.Mine => T("Tournaments I play in"), MvpEmails.Which.All => T("All from tier 2 up"), _ => T("Majors, tier 1 and mine"),
        }, T("An email about the MVP when a tournament ends, with every map they played there. Mine are those your main team or academy takes part in, in any tier."))
        .Toggle(T("Detailed reports"), _reports, T("The game's reports show as one card with pictures: the end of a tournament, your analyst's report before a match, the monthly report, the finance report, the transfer news, the changes in reputation, the sticker money and the new club ratings. Off shows the game's own."))
        .EnumChoice(T("Career retrospectives"), _careers.For, v => v switch
        {
            CareerEmails.Which.Never => T("Never"), CareerEmails.Which.Mine => T("My club, now or before"), _ => T("Mine, saved and big names"),
        }, T("An email on a player's last day about their whole career. Mine are all who ever played for your club or academy. Big names have won a Major, two MVP awards from tier 1 up or a lot of other titles, or were in a yearly top 10. At most three of them a month."))
        .Toggle(T("News as articles"), _articles.On, T("Shows news about transfers, benchings and contracts as an article with pictures. Off: the game's plain text."))
        .Group(() => _articles.On.Value, page => page
            .Choice(T("   News about clubs in the"), _articles.World.Top, top => T($"Top {top}"), T("Only news about clubs up to this world rank: benchings, contracts, retirements, transfers, farewells and rumours. News about your own club always comes, and so does every email that needs an answer."))
            .Choice(T("   Also clubs near yours"), _articles.World.Near, ranks => ranks == 0 ? T("Off") : T($"Within {ranks} ranks"), T("Also news about clubs this close to your main team in the world ranking, above or below.")))
        .Toggle(T("Farewell articles"), _articles.Farewells, T("An article when one of your players is released or leaves because the contract ran out. The game itself sends nothing then. With News as articles on, also for players of the other clubs you get news about."))
        .Toggle(T("Watch my saved players"), _saved.On, T("At most one email a day when a player you starred in Scouting is put up for sale or loan, wants to leave, loses their club or has six months or less left on the contract. Leaves out what your scout can't see."))
        .EnumChoice(T("Transfer news"), _transfers, v => v switch { News.Weekly => T("Once a week"), News.Never => T("Never"), _ => T("Every day") },
            T("The game sends an email about other clubs' transfers every day. Once a week puts them all in one."))
        .Choice(T("Delete read emails"), Ages.Select(a => a == 0 ? T("Never") : T(a, "After 1 day", $"After {a} days")).ToArray(), () => Math.Max(0, Array.IndexOf(Ages, _delete.Value)), i => _delete.Value = Ages[i],
            T("Only emails you have read, and never one that still needs an answer. The game itself deletes the oldest ones once you have 500."))
        .Resets(_delete);

    private void NewDay()
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        if (_staff.Value) Remind(today);
        if (_delete.Value <= 0) return;
        var open = PersonCharacter.OpenLetters();
        Emails.Delete(e => e.IsRead && e.Date.Ticks < today.AddDays(-_delete.Value).Ticks && !open.Contains(e.Pointer));
    }

    /// <summary>The game writes about players 6, 3 and 1 months before the end. Staff contracts just run out.</summary>
    private static void Remind(DateTime today)
    {
        foreach (var group in Contracts.Reaching(today.AddDays(-1), today).Where(e => e.IsStaff).GroupBy(e => e.In))
        {
            var ending = group.ToList();
            var lines = ending.Select(e => T($"{Emails.Link(e.Person)}, {e.Role}: until {e.Until}"));
            var email = Emails.Send(ending.Count == 1 ? T($"Your {ending[0].Role}'s contract ends in {group.Key}") : T(ending.Count, $"1 staff contract ends in {group.Key}", $"{ending.Count} staff contracts end in {group.Key}"),
                ending.Count == 1 ? T($"This contract ends in {group.Key}:\n\n{string.Join("\n", lines)}\n\nIf you want to keep them, offer a new contract in time.")
                    : T($"These contracts end in {group.Key}:\n\n{string.Join("\n", lines)}\n\nIf you want to keep them, offer a new contract in time."));
            MailPage.ContractReminder(email);
        }
    }
}
