using System;
using System.Collections.Generic;
using System.Linq;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The email about players starred in Scouting. Each test looks at what is in the inbox.</summary>
internal static class SavedPlayersTests
{
    private const string Mod = "eskimodev.quality";
    internal const string Option = "WatchSavedPlayers";

    internal static void Register()
    {
        Tests.BuiltIn("mail: a saved player is listed", Mod, Listed, fresh: true);
        Now("mail: everything about saved players in one email", AllInOne);
        Now("mail: saved players the scout can't see", Hidden);
        Now("mail: saved players with the option off", Off);

        static void Now(string name, Action run) => Tests.BuiltIn(name, Mod, () => { run(); return Enumerable.Empty<Wait>(); }, fresh: true);
    }

    internal static List<DataEmail> News() => DataEmails.Emails.Snapshot().Where(e => e.Subject?.StartsWith("News about ") == true).ToList();

    private static void SeeEveryone(bool on)
    {
        Set(Mod, "Cheats:Enabled", on);
        Set(Mod, "FullyScouted", on);
    }

    private static bool IsHidden(DataPlayer player) =>
        ScoutingVisibility.IsHiddenFromScout(player, GlobalValues.TeamId, ScoutingRow.GetScoutAbilityLevel(), GlobalValues.DataTeam.GetAcademyTeam()?.Id);

    /// <summary>Players at other clubs with nothing to tell about them yet.</summary>
    internal static List<DataPlayer> Quiet(int count, Func<DataPlayer, bool>? which = null)
    {
        var players = Experiments.Players().Where(p => p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME } contract
            && contract.EndDate.Ticks > GlobalValues.CurrentDate.AddMonths(9).Ticks && !p.WantsTransfer && !DataSavedUsers.IsSaved(p)
            && !DataOffers.IsInPriceList(p) && MarketBook.MayStartListing(p) == MarketVerdict.Allowed && which?.Invoke(p) != false).Take(count).ToList();
        SkipIf(players.Count < count, "this career has too few players for it");
        return players;
    }

    private static void List(DataPlayer player) => Check(MarketBook.List(player), "the game didn't list the player");

    private static void AsksToLeave(DataPlayer player) => (player.WantsTransfer, player.WantsTransferExpiry) = (true, GlobalValues.CurrentDate.AddDays(90));

    internal static bool Names(DataEmail email, DataPlayer player) => email.Body.Contains(LinkFormatter.GetLinkId(player));

    private static IEnumerable<Wait> NextDay()
    {
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "use a baseline without a match in the first days");
        Situation.Clear();
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
    }

    private static IEnumerable<Wait> Listed()
    {
        SeeEveryone(true);
        Set(Mod, Option, true);
        var players = Quiet(2);
        var (saved, other) = (players[0], players[1]);
        DataSavedUsers.Toggle(saved);
        DayAdvance.HasBegun();
        Same(0, News().Count, "emails before anything changed");

        List(saved);
        List(other);
        foreach (var wait in NextDay()) yield return wait;
        SkipIf(!DataOffers.IsInPriceList(saved), "the game took the player off the list again");
        Same(1, News().Count, "emails the day after the player was listed");
        var email = News()[0];
        Check(Names(email, saved) && email.Body.Contains(Emails.Link(DataTeams.Get(saved.TeamId))) && email.Body.Contains("up for sale"), $"the email doesn't say who is for sale and where: {email.Body}");
        Check(!Names(email, other), $"the email names a player without a star: {email.Body}");
        Check(!email.IsActive && !email.IsRead, "the email holds up the day or is already read");

        foreach (var wait in NextDay()) yield return wait;
        Check(!News().Skip(1).Any(e => e.Body.Contains("up for sale")), "the same listing was told twice");
    }

    private static void AllInOne()
    {
        SeeEveryone(true);
        Set(Mod, Option, true);
        var players = Quiet(5);
        var (loan, leaves, ending, free, later) = (players[0], players[1], players[2], players[3], players[4]);
        foreach (var player in players) DataSavedUsers.Toggle(player);
        DayAdvance.HasBegun();
        Same(0, News().Count, "emails before anything changed");

        List(loan);
        DataOffers.MarkPricelistLoanListing(loan.Id);
        AsksToLeave(leaves);
        ending.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(6);
        later.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(6).AddDays(5);
        free.TeamId = "";
        DayAdvance.HasBegun();
        Same(1, News().Count, "emails for four players");
        var email = News()[0];
        foreach (var (player, says) in new[] { (loan, "up for loan"), (leaves, "wants to leave"), (ending, "contract ends on"), (free, "no longer has a club") })
            Check(email.Body.Split('\n').Any(line => line.Contains(LinkFormatter.GetLinkId(player)) && line.Contains(says)), $"no line says \"{says}\" about the right player: {email.Body}");
        Check(!Names(email, later), $"the email names a player with more than six months left: {email.Body}");

        DayAdvance.HasBegun();
        Same(1, News().Count, "emails after another look at the same players");
    }

    private static void Hidden()
    {
        Set(Mod, Option, true);
        // A top club's scout can already see every player the game lets us list.
        DataStaffs.GetMyStaffByRole(StaffRole.Scout)?.Attributes.SetValue(AttributeType.Playerability, 0, false, false);
        var player = Quiet(1, IsHidden)[0];
        DataSavedUsers.Toggle(player);
        DayAdvance.HasBegun();
        List(player);
        AsksToLeave(player);
        DayAdvance.HasBegun();
        Same(0, News().Count, "emails about what the scout can't see");

        // The scouting page shows the end of a contract to everyone.
        player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(5);
        DayAdvance.HasBegun();
        Same(1, News().Count, "emails about the contract");
        var body = News()[0].Body;
        Check(body.Contains("contract ends on") && !body.Contains("up for sale") && !body.Contains("wants to leave"), $"the email should only have the contract: {body}");

        SeeEveryone(true);
        DayAdvance.HasBegun();
        Same(2, News().Count, "emails once the scout can see the player");
        body = News()[1].Body;
        Check(body.Contains("up for sale") && body.Contains("wants to leave") && !body.Contains("contract ends on"), $"the email should only have what was hidden before: {body}");
    }

    private static void Off()
    {
        SeeEveryone(true);
        var player = Quiet(1)[0];
        DataSavedUsers.Toggle(player);
        DayAdvance.HasBegun();
        List(player);
        DayAdvance.HasBegun();
        Same(0, News().Count, "emails with the option off");

        Set(Mod, Option, true);
        DayAdvance.HasBegun();
        Same(0, News().Count, "emails about what was so before the option was on");
    }
}
