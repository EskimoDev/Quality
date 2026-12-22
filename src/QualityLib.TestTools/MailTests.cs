using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class MailTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("mail: contract reminders", Mod, RemindersCome,
            applies: () => SkipIf(OtherMods.IsLoaded("com.gri.emskin"), "the iamgri mod has reminders of its own"));
        Tests.Register("mail: old emails are deleted", Mod, () => { OldOnesGo(); return Enumerable.Empty<Wait>(); });
        Tests.BuiltIn("mail: transfer news once a week", Mod, () => { NewsComesWeekly(); return Enumerable.Empty<Wait>(); },
            applies: () => SkipIf(OtherMods.IsLoaded("com.gri.emskin"), "the iamgri mod writes transfer news of its own"));
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    /// <summary>The game writes about players itself, and Quality about staff. Both are in the summary of a skip.</summary>
    private static IEnumerable<Wait> RemindersCome()
    {
        Situation.Clear();
        var team = GlobalValues.DataTeam;
        string Name(DataUser person) => LinkFormatter.DisplayName(person);
        var (player, staff, later) = (team.GetAllPlayers()[0], team.GetAllStaffs()[0], team.GetAllStaffs()[1]);
        var before = new[] { (DataUser)player, staff, later }.Select(p => (p.Contract, p.Contract.EndDate)).ToList();
        var end = Today.AddDays(1).AddMonths(3);
        try
        {
            player.Contract.EndDate = staff.Contract.EndDate = new(end.Ticks);
            later.Contract.EndDate = new(end.AddMonths(1).Ticks);
            Tests.Set(Mod, "Summary", "Window");
            var known = DataEmails.Emails.Count;
            var previous = Skips.Last;
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: true)) yield return wait;
            yield return BuiltInCommands.Ready(() => Skips.Last != previous && ModMenu.IsOpen, 0.3f);
            Check(Skips.Last != previous && ModMenu.IsOpen, "no new contract summary");
            var emails = DataEmails.Emails.Snapshot().Where(e => e.Subject?.EndsWith("contract ends in 3 months") == true).ToList();
            Same(1, emails.Count, "Quality's reminders");
            Check(emails[0].Body.Contains(Name(staff)) && !emails[0].Body.Contains(Name(player)) && !emails[0].Body.Contains(Name(later)), $"the reminder names the wrong people: {emails[0].Body}");
            Check(!emails[0].IsActive && !emails[0].IsRead, "the reminder holds up the day or is already read");
            Check(DataEmails.Emails.Snapshot().Any(e => e != emails[0] && e.Date.Ticks > Today.AddDays(-9).Ticks && e.Body?.Contains(Name(player)) == true), "the game no longer writes about the player's contract itself");
            bool Shows(string text) => BuiltInCommands.Active<TMPro.TextMeshProUGUI>().Any(t => t.text.Contains(text));
            Check(Shows($"{Name(player)}, player") && Shows($"{Name(staff)}, "), "the summary doesn't name both contracts");
            Check(!Shows($"{Name(later)}, "), "the summary names a contract that ends later");
        }
        finally
        {
            ModMenu.Close();
            foreach (var (contract, was) in before) contract.EndDate = was;
        }
    }

    private static void OldOnesGo()
    {
        Situation.Clear();
        DataEmail Old(string subject, int days, bool read, bool waiting)
        {
            var email = Emails.Send(subject, "");
            (email.Date, email.IsRead, email.IsActive) = (new(Today.AddDays(-days).Ticks), read, waiting);
            return email;
        }
        Old("old and read", 31, true, false);
        Old("old and unread", 31, false, false);
        Old("old and waiting", 31, true, true);
        Old("new and read", 29, true, false);
        string Left() => string.Join(", ", DataEmails.Emails.Snapshot().Where(e => e.Subject?.StartsWith("old and") == true || e.Subject == "new and read").Select(e => e.Subject).OrderBy(s => s));

        DayAdvance.HasBegun();
        Same("new and read, old and read, old and unread, old and waiting", Left(), "emails with the option off");
        Tests.Set(Mod, "DeleteReadAfter", 30);
        DayAdvance.HasBegun();
        Same("new and read, old and unread, old and waiting", Left(), "emails left after deleting read ones older than 30 days");
        Emails.Delete(e => e.Subject?.StartsWith("old and") == true || e.Subject == "new and read");
        Same("old and waiting", Left(), "emails left after deleting all of them");
    }

    private static void NewsComesWeekly()
    {
        var deals = Experiments.Players().Take(4).Select(p => new ContractOffer { Id = Guid.NewGuid().ToString(), UserId = p.Id, TeamInput = GlobalValues.TeamId, TeamOutput = p.TeamId, TransferDate = GlobalValues.CurrentDate }).ToList();
        foreach (var deal in deals) DataOffers.ContractTransfers.Add(deal);
        List<DataEmail> News() => DataEmails.Emails.Snapshot().Where(e => e.Content?.TryCast<TransferNewsContent>() != null).ToList();
        void Day(params ContractOffer[] offers)
        {
            var list = new Il2CppSystem.Collections.Generic.List<ContractOffer>();
            foreach (var offer in offers) list.Add(offer); // The player's own deals are always news.
            TransferEmailComposer.CreateDailyTransferNewsEmail(list);
        }
        try
        {
            Tests.Set(Mod, "TransferNews", "Weekly");
            DayAdvance.HasBegun();
            var kept = LibraryData.Now.TransferNews;
            (kept.Since, kept.Offers) = (Today, new());
            var before = News().Count;
            Day(deals[0], deals[1]);
            Day(deals[2]);
            DayAdvance.HasBegun();
            Same(before, News().Count, "emails with news before the week is over");
            kept.Since = Today.AddDays(-7);
            DayAdvance.HasBegun();
            Same(before + 1, News().Count, "emails with news after a week");
            Same(3, News().Last().Content.Cast<TransferNewsContent>().OffersData.Count, "deals in the week's email");
            DayAdvance.HasBegun();
            Same(before + 1, News().Count, "emails with news the day after");

            Tests.Set(Mod, "TransferNews", "Never");
            Day(deals[3]);
            kept.Since = Today.AddDays(-7);
            DayAdvance.HasBegun();
            Same(before + 1, News().Count, "emails with news when it is turned off");
        }
        finally { foreach (var deal in deals) DataOffers.ContractTransfers.Remove(deal); }
    }
}
