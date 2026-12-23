using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The game queues a contract offer before it writes the email. An offer must never stay behind without one.</summary>
internal static class ContractEmailTests
{
    internal static void Register() => Tests.Register("contracts: no offer without an email", "eskimodev.quality", NoEmail, fresh: true);

    private static IEnumerable<Wait> NoEmail()
    {
        var club = GlobalValues.DataTeam;
        var (nick, texts) = (club.Nick, CreatorDataEmails.Emails);
        var renewals = Read();
        var member = renewals.Members.First(m => m.Group == ContractRenewals.Group.MainTeam && m.Blocked == null && m.MarketWage > 0);
        var person = DataPlayers.Get(member.Id);
        var (offers, emails) = (DataOffers.ContractOffers.Count, DataEmails.Emails.Count);
        try
        {
            // Without a Nick for the team, the game would throw while it makes the email's author.
            club.Nick = null!;
            NothingSent(renewals, "to a team without a Nick");
            Check(Read().Members.First(m => m.Id == member.Id).Blocked != null, "someone the game can't email can be selected");
            Same("", string.Join("; ", Errors.Take()), "errors for an offer that shouldn't be tried");
            club.Nick = nick;

            // Without its texts, the game throws after it has queued the offer.
            CreatorDataEmails.Emails = null!;
            NothingSent(renewals, "when the game fails to write the email");
            CreatorDataEmails.Emails = texts;
            Same(1, Errors.Take().Count, "errors logged for the failed email"); // Also keeps this one from failing the test.
            Check(!DataOffers.HasActiveNegotiations(person), "the game still counts the person as in talks");
        }
        finally
        {
            club.Nick = nick;
            CreatorDataEmails.Emails = texts;
        }

        // The same person can get an offer once nothing is wrong.
        Same(1, Send(Read()).Sent, "offers counted as sent");
        Same(offers + 1, DataOffers.ContractOffers.Count, "offers queued with the game");
        Same(emails + 1, DataEmails.Emails.Count, "emails after sending");
        ContractRenewalTests.AssertSentMail(DataOffers.ContractOffers[offers]);
        yield break;

        static ContractRenewals Read() => ContractRenewals.Read() ?? throw new TestFailed("could not read the test club");

        ContractRenewals.Result Send(ContractRenewals from) => from.Send(new HashSet<string> { member.Id }, new(24, ContractRenewals.WageRule.Market, 0));

        void NothingSent(ContractRenewals from, string when)
        {
            var result = Send(from);
            Same(0, result.Sent, $"offers counted as sent {when}");
            Check(result.LeftOut.Any(o => o.Name == member.Name), $"nobody was reported as left out {when}");
            Same(offers, DataOffers.ContractOffers.Count, $"offers queued {when}");
            Same(emails, DataEmails.Emails.Count, $"emails {when}");
        }
    }
}
