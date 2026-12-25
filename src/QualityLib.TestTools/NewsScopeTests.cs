using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.NewsEmailTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>
/// Which clubs the news is about, and the articles about other clubs. The game only writes down the world ranks once a day, so each test puts the
/// clubs where it needs them. Everything that happens is done by the game's own functions.
/// </summary>
internal static class NewsScopeTests
{
    private const string Mod = "eskimodev.quality";
    private const int FarAway = 500;

    internal static void Register()
    {
        Add("news clubs: every choice of the best clubs", EachTop);
        Add("news clubs: every distance from my club", EachDistance);
        Add("news clubs: my club without a rank", WithoutRank);
        Add("news clubs: retirements", Retirements);
        Add("news clubs: my own club and emails with buttons", NeverHeld);
        Add("news clubs: the list of deals", Deals);
        Add("news clubs: the option off", OptionOff);
        foreach (var kind in new[] { "aisigning", "aifarewell", "airumour" }) Add($"world news: {kind}", () => Article(kind));
        Add("world news: farewells and rumours at the edge", Edge);
        Add("world news: signings with one of two clubs", OneOfTwo);
        Add("world news: the end of a loan isn't a signing", LoanEnds);
        Add("world news: only what is still true", StillTrue);
        Add("world news: nothing twice", NothingTwice);
        Add("world news: three a day and seven a week", Limit);
        Add("world news: after loading, and in an older save", Loaded);

        static void Add(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn(name, Mod, run, fresh: true);
    }

    // Making it happen

    private static void Choose(int top, int near) { Set(Mod, "NewsTop", top); Set(Mod, "NewsNear", near); }

    /// <summary>Other clubs, each with a young player who can be released and listed. All of them and the user's own start far down.</summary>
    private static List<DataTeam> Others(int count)
    {
        GlobalValues.DataTeam.PrevRank = FarAway;
        var clubs = Experiments.Rivals().Where(t => !DataTeam.IsOwnedByUser(t) && !t.IsAcademy && Free(t).Any()).OrderBy(t => t.PrevRank > 0 ? t.PrevRank : int.MaxValue).Take(count).ToList();
        SkipIf(clubs.Count < count, "this career has too few clubs for it");
        foreach (var club in clubs) club.PrevRank = FarAway;
        return clubs;
    }

    /// <summary>Young, so that they don't retire when they are released.</summary>
    private static IEnumerable<DataPlayer> Free(DataTeam club) => club.GetAllPlayers().Snapshot().Where(p => !p.Retired && !p.WillRetire && p.Age < 28 && p.Contract is { IsContract: true } && !ContractEngine.IsOnLoan(p)
        && !DataOffers.IsInPriceList(p) && !DataOffers.HasAgreedPendingDeal(p) && MarketBook.MayStartListing(p) == MarketVerdict.Allowed).OrderBy(p => p.Age);

    private static void List(DataPlayer player) => Check(MarketBook.List(player), "the game didn't list the player");

    private static int Place(DataTeam club, int rank) => club.PrevRank = rank;

    /// <summary>For the tests and for pictures. Returns whom the article will be about.</summary>
    internal static DataPlayer Happen(string kind)
    {
        var clubs = Experiments.Rivals().Where(t => !DataTeam.IsOwnedByUser(t) && !t.IsAcademy && t.PrevRank is > 0 and <= 100 && Free(t).Any()).OrderBy(t => t.PrevRank).Take(2).ToList();
        SkipIf(clubs.Count < 2, "too few clubs in the best 100 have a player who can move");
        var player = Free(clubs[0]).First();
        switch (kind)
        {
            case "aisigning": RosterTests.Sign(player, clubs[1]); break;
            case "aifarewell": Release(player); break;
            case "airumour": List(player); break;
            default: throw new TestFailed($"there is no kind \"{kind}\"");
        }
        return player;
    }

    /// <summary>The articles about a player that no email of the game's own came with.</summary>
    internal static List<(DataEmail Email, JsonElement News)> About(DataPlayer player) => All().Where(a => Id(a.News, "Player") == player.Id && a.Email.Author.Address == "news@emtv.gg").ToList();

    /// <summary>How many emails arrive while this runs.</summary>
    private static int Emailed(Action run)
    {
        var before = DataEmails.Emails.Snapshot().Select(e => e.Pointer).ToHashSet();
        run();
        return DataEmails.Emails.Snapshot().Count(e => !before.Contains(e.Pointer));
    }

    /// <summary>Whether the game's own email about this club arrives when it stands at this rank.</summary>
    private static bool Arrives(DataTeam club, int rank, bool benched = false)
    {
        Place(club, rank);
        var player = club.GetMainSquadPlayers()[0];
        return Emailed(() =>
        {
            if (benched) AiAcquisitionPasses.SendBenchAndListEmail(club, Bench(club)[0], player);
            else TransferEmailComposer.SendRenewalDeclineEmail(player, club);
        }) == 1;
    }

    // The game's own emails

    private static IEnumerable<Wait> EachTop()
    {
        var club = Clubs().First();
        Others(1);
        foreach (var top in new[] { 10, 15, 20, 30, 50, 100 })
        {
            Choose(top, 0);
            foreach (var benched in new[] { false, true })
            {
                var what = benched ? "a benching" : "a contract";
                Check(Arrives(club, top, benched), $"the news about {what} at place {top} doesn't arrive with the top {top}");
                Check(!Arrives(club, top + 1, benched), $"the news about {what} at place {top + 1} arrives with the top {top}");
            }
        }
        yield return Wait.Pause(0.2f);
    }

    private static IEnumerable<Wait> EachDistance()
    {
        const int mine = 62; // Its nearest 50 above are still outside the top 10.
        var club = Others(1)[0];
        GlobalValues.DataTeam.PrevRank = mine;
        foreach (var near in new[] { 5, 10, 15, 20, 30, 50 })
        {
            Choose(10, near);
            foreach (var side in new[] { -1, 1 })
            {
                var last = mine + side * near;
                if (last <= 100) Check(Arrives(club, last), $"the news about place {last} doesn't arrive within {near} of place {mine}"); // The game itself writes nothing about the others.
                Check(!Arrives(club, last + side), $"the news about place {last + side} arrives within {near} of place {mine}");
            }
        }
        Choose(10, 0);
        Check(!Arrives(club, mine + 1), "the news about the next club arrives with the distance off");
        Check(Arrives(club, 10), "the news about place 10 doesn't arrive with the distance off");
        yield return Wait.Pause(0.2f);
    }

    private static IEnumerable<Wait> WithoutRank()
    {
        var club = Others(1)[0];
        GlobalValues.DataTeam.PrevRank = 0;
        Choose(10, 10);
        Check(Arrives(club, 10), "the news about place 10 doesn't arrive");
        Check(!Arrives(club, 11), "the news about place 11 arrives, although the user's club has no rank");
        yield return Wait.Pause(0.2f);
    }

    private static IEnumerable<Wait> Retirements()
    {
        Choose(10, 0);
        GlobalValues.DataTeam.PrevRank = FarAway;
        var players = Experiments.Players().Where(p => !p.Retired && !p.WillRetire && p.RetirementAnnouncedAbsoluteMonth == -1 && p.Contract is { IsContract: true } && !ContractEngine.IsOnLoan(p)
            && DataTeams.Get(p.TeamId) is { IsAcademy: false } team && UserEventEngine.IsRetirementNewsworthy(p, team)).GroupBy(p => p.TeamId).Select(g => g.First()).Take(2).ToList();
        SkipIf(players.Count < 2, "the game would write about too few retirements");
        foreach (var (player, rank, expected) in new[] { (players[0], 10, 1), (players[1], 11, 0) })
        {
            var club = DataTeams.Get(player.TeamId);
            Place(club, rank);
            player.RetirementAnnouncedAbsoluteMonth = -1; // The one before took it away.
            Check(UserEventEngine.IsRetirementNewsworthy(player, club), $"the game wouldn't write about a retirement at place {rank}");
            Same(expected, Emailed(() => Announce(player)), $"emails about a retirement at place {rank}");
        }
        yield return Wait.Pause(0.2f);
    }

    private static IEnumerable<Wait> NeverHeld()
    {
        Choose(10, 0);
        var club = Others(1)[0];
        foreach (var kind in new[] { "rumour", "sale", "signing" }) Check(Emailed(() => Send(kind)) >= 1, $"the email about the user's own {kind} doesn't arrive");

        // As the game sends them, but with something news doesn't have.
        var player = club.GetMainSquadPlayers()[0];
        Place(club, 11);
        foreach (var (what, isActive, author, expected) in new[]
        {
            ("news", false, EmailAuthorFactory.CreateNews(), 0), ("news that holds up the day", true, EmailAuthorFactory.CreateNews(), 1),
            ("a letter from the board", false, EmailAuthorFactory.CreateBoardOfDirectorsAuthor(GlobalValues.DataTeam), 1), ("a letter from a player", false, EmailAuthorFactory.Create(player), 1),
        })
        {
            var email = Emails.Write($"Test news: {what}", "", author);
            email.IsActive = isActive;
            var before = NewsEmails.Begin(new(NewsKind.NotRenewed, player, club));
            try { Same(expected, Emailed(() => DataEmails.Add(email)), $"arrivals of {what} about a club outside"); }
            finally
            {
                NewsEmails.End(before);
                email.IsActive = false;
            }
        }
        // The same email about the user's own club, wherever that is.
        var mine = GlobalValues.DataTeam;
        var own = NewsEmails.Begin(new(NewsKind.NotRenewed, mine.GetMainSquadPlayers()[0], mine));
        try { Same(1, Emailed(() => Emails.Send("Test news: my own club", "", EmailAuthorFactory.CreateNews())), "arrivals of news about the user's own club"); }
        finally { NewsEmails.End(own); }
        yield return Wait.Pause(0.2f);
    }

    private static ContractOffer Deal(DataPlayer player, DataTeam to) =>
        new() { Id = Guid.NewGuid().ToString(), UserId = player.Id, TeamInput = to.Id, TeamOutput = player.TeamId, TransferDate = GlobalValues.CurrentDate };

    /// <summary>Has the game write about these deals. Returns those in its email, or null without one.</summary>
    private static HashSet<string>? Reported(params ContractOffer[] deals)
    {
        var list = new Il2CppSystem.Collections.Generic.List<ContractOffer>();
        foreach (var deal in deals)
        {
            DataOffers.ContractTransfers.Add(deal);
            list.Add(deal);
        }
        var before = DataEmails.Emails.Snapshot().Select(e => e.Pointer).ToHashSet();
        TransferEmailComposer.CreateDailyTransferNewsEmail(list);
        Same(deals.Length, list.Count, "deals in the game's own list afterwards");
        var emails = DataEmails.Emails.Snapshot().Where(e => !before.Contains(e.Pointer)).ToList();
        foreach (var deal in deals) DataOffers.ContractTransfers.Remove(deal);
        Check(emails.Count <= 1, $"{emails.Count} emails about one day's deals");
        return emails.Count == 0 ? null : emails[0].Content.Cast<TransferNewsContent>().OffersData.Snapshot().Select(o => o.Id).ToHashSet();
    }

    private static void SameDeals(HashSet<string>? reported, string what, params ContractOffer[] expected) =>
        Check(reported?.SetEquals(expected.Select(d => d.Id)) == true, $"{what} should have {expected.Length} certain deals, but has {reported?.Count ?? 0}, or others");

    private static IEnumerable<Wait> Deals()
    {
        Choose(10, 0);
        var clubs = Others(3);
        var (inside, outside, further) = (clubs[0], clubs[1], clubs[2]);
        (inside.PrevRank, outside.PrevRank, further.PrevRank) = (10, 11, 12);
        var (sells, buys, neither) = (Deal(Free(inside).First(), outside), Deal(Free(outside).First(), inside), Deal(Free(outside).First(), further));
        SameDeals(Reported(sells, neither, buys), "the news", sells, buys);
        Check(Reported(neither) == null, "there is an email although no deal is left");
        var own = Deal(Free(outside).First(), GlobalValues.DataTeam);
        SameDeals(Reported(neither, own), "the news with a deal of the user's own", own);

        Set(Mod, "NewsAsArticles", false);
        SameDeals(Reported(sells, neither), "the news with the option off", sells, neither);
        yield return Wait.Pause(0.2f);
    }

    private static IEnumerable<Wait> OptionOff()
    {
        Choose(10, 0);
        Set(Mod, "FarewellArticles", true);
        Set(Mod, "NewsAsArticles", false);
        var clubs = Others(2);
        Check(Arrives(clubs[0], 11), "the game's news about place 11 doesn't arrive with the option off");
        var (released, listed) = (Free(clubs[0]).Last(), Free(clubs[1]).First());
        (clubs[0].PrevRank, clubs[1].PrevRank) = (1, 2);
        Release(released);
        List(listed);
        foreach (var wait in EndDay()) yield return wait;
        Same(0, About(released).Count + About(listed).Count, "articles about other clubs with the option off");

        Set(Mod, "NewsAsArticles", true);
        Set(Mod, "FarewellArticles", false);
        released = Free(clubs[0]).First();
        Release(released);
        foreach (var wait in EndDay()) yield return wait;
        Same(0, About(released).Count, "farewells from another club with farewells off");
    }

    // Our own articles

    private static IEnumerable<Wait> Article(string kind)
    {
        Choose(100, 0);
        if (kind == "aifarewell") Set(Mod, "FarewellArticles", true);
        var player = Happen(kind);
        var club = player.TeamId;
        yield return Wait.Pause(0.2f);
        Same(0, About(player).Count, "articles before the day is over");
        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(player).Count, "articles once the day is over");
        var (email, news) = About(player)[0];
        Check(!email.IsActive && email.Content == null && email.Author.Type == EmailAuthorType.News, "the email holds up the day, has something of the game's in it or isn't from a news site");
        Check(email.Body.Contains(player.Nick), $"the letter doesn't name the player: {email.Body}");
        if (kind != "aifarewell") Same(club, Id(news, "Club"), "the club in the article");
        foreach (var wait in Open(email)) yield return wait;
        Same(false, Active<EmailView>().Any(v => v._bodyBeforeContent.isActiveAndEnabled), "whether the letter shows beside the article");
        if (kind == "aisigning") CheckCard(kind, $"Welcome to {DataTeams.Get(club).Name}, {player.Nick}!");
        else if (kind == "aifarewell") CheckCard(kind, "Farewell", $"Dear {player.Nick}, thank you for everything!");
        else
        {
            CheckCard(kind, "Rumour", $"{player.Nick} could leave ", "On the transfer list");
            Check(!news.TryGetProperty("Other", out _) && !Texts().Any(t => t.Contains("said to be") || t == "Linked with"), $"the rumour names a club that isn't known: {string.Join(" | ", Texts())}");
        }
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Edge()
    {
        Choose(10, 10);
        Set(Mod, "FarewellArticles", true);
        var clubs = Others(4);
        GlobalValues.DataTeam.PrevRank = 40;
        foreach (var kind in new[] { "farewell", "rumour" })
        {
            // One at a time, as there is only one rumour a day.
            foreach (var (club, rank, expected) in new[] { (clubs[0], 10, 1), (clubs[1], 11, 0), (clubs[2], 50, 1), (clubs[3], 51, 0) })
            {
                Place(club, rank);
                var player = Free(club).FirstOrDefault();
                SkipIf(player == null, "a club has nobody left who can move");
                if (kind == "farewell") Release(player!);
                else List(player!);
                foreach (var wait in EndDay()) yield return wait;
                Same(expected, About(player!).Count, $"articles for a {kind} at place {rank}, with the top 10 and 10 around place 40");
            }
        }
    }

    private static IEnumerable<Wait> OneOfTwo()
    {
        Choose(10, 0);
        var clubs = Others(3);
        var (inside, outside, further) = (clubs[0], clubs[1], clubs[2]);
        (inside.PrevRank, outside.PrevRank, further.PrevRank) = (10, 11, 12);
        var (sold, bought, neither) = (Free(inside).First(), Free(outside).First(), Free(outside).Skip(1).FirstOrDefault());
        SkipIf(neither == null, "the club has only one player who can move");
        RosterTests.Sign(sold, outside);
        RosterTests.Sign(bought, inside);
        RosterTests.Sign(neither!, further);
        foreach (var wait in EndDay()) yield return wait;
        Same((1, 1, 0), (About(sold).Count, About(bought).Count, About(neither!).Count), "articles for a sale by place 10, a signing by place 10 and a move between 11 and 12");
        Same((inside.Id, outside.Id), (Id(About(sold)[0].News, "Other"), Id(About(sold)[0].News, "Club")), "the old and the new club in the article");
    }

    private static IEnumerable<Wait> LoanEnds()
    {
        Choose(10, 0);
        var clubs = Others(2);
        (clubs[0].PrevRank, clubs[1].PrevRank) = (1, 2);
        var player = Free(clubs[0]).First();
        // Without an article about the start of the loan, which would keep another one away by itself.
        Set(Mod, "NewsAsArticles", false);
        RosterTests.Sign(player, clubs[1], TypeContract.LOAN);
        foreach (var wait in EndDay()) yield return wait;
        Set(Mod, "NewsAsArticles", true);
        Check(LoanEngine.ProcessLoanReturn(player) && player.TeamId == clubs[0].Id, "the player didn't come back from the loan");
        foreach (var wait in EndDay()) yield return wait;
        Same(0, About(player).Count, "articles about someone who came back from a loan");

        var other = Free(clubs[1]).First();
        RosterTests.Sign(other, clubs[0], TypeContract.LOAN);
        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(other).Count, "articles about the start of a loan");
        Check(About(other)[0].News.GetProperty("IsLoan").GetBoolean(), "the article doesn't say that it is a loan");
    }

    private static IEnumerable<Wait> StillTrue()
    {
        Choose(10, 0);
        Set(Mod, "FarewellArticles", true);
        var clubs = Others(4);
        foreach (var (club, i) in clubs.Select((c, i) => (c, i))) Place(club, i + 1);
        var (unlisted, released, sold) = (Free(clubs[0]).First(), Free(clubs[1]).First(), Free(clubs[2]).First());
        List(unlisted);
        DataOffers.Pricelist.Remove(unlisted);
        Check(!DataOffers.IsInPriceList(unlisted), "the player is still on the transfer list");
        Release(released);
        RosterTests.Sign(released, clubs[3]);
        List(sold);
        RosterTests.Sign(sold, clubs[3]);
        foreach (var wait in EndDay()) yield return wait;
        Same(0, About(unlisted).Count, "rumours about someone who isn't on the list any more");
        foreach (var (player, what) in new[] { (released, "someone who found a new club the same day"), (sold, "someone who was listed and sold the same day") })
        {
            Same(1, About(player).Count, $"articles about {what}");
            Same(clubs[3].Id, Id(About(player)[0].News, "Club"), $"the club in the article about {what}");
        }
    }

    private static IEnumerable<Wait> NothingTwice()
    {
        Choose(100, 0);
        // A benching email, and the listing that comes with it. The new player is another story.
        var club = Clubs().First(c => Bench(c).Any(p => Free(c).Any(f => f.Id == p.Id)));
        var (benched, seller) = (Bench(club).First(p => Free(club).Any(f => f.Id == p.Id)), Others(3).First(t => t.Id != club.Id));
        Place(club, 1);
        var newcomer = Free(seller).First();
        RosterTests.Sign(newcomer, club);
        List(benched);
        Same(1, Emailed(() => AiAcquisitionPasses.SendBenchAndListEmail(club, benched, newcomer)), "emails about the benching");
        foreach (var wait in EndDay()) yield return wait;
        Same(0, About(benched).Count, "rumours about someone the benching email is about");
        Same(1, About(newcomer).Count, "articles about the new player of a benching email");

        // Both deals of a round-up, of which one has the article.
        var clubs = Others(4).Where(t => t.Id != club.Id).Take(3).ToList();
        foreach (var (one, i) in clubs.Select((c, i) => (c, i))) Place(one, i + 2);
        var (first, second) = (Free(clubs[0]).First(), Free(clubs[1]).First());
        Check(Reported(Deal(first, clubs[2]), Deal(second, clubs[2]))?.Count == 2, "the email doesn't have both deals");
        yield return Wait.Pause(0.2f);
        RosterTests.Sign(first, clubs[2]);
        RosterTests.Sign(second, clubs[2]);
        foreach (var wait in EndDay()) yield return wait;
        Same(0, About(first).Count + About(second).Count, "articles about signings the day's news has already");

        // Twice the same.
        var listed = Free(clubs[0]).First();
        List(listed);
        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(listed).Count, "rumours about a listed player");
        DataOffers.Pricelist.Remove(listed);
        List(listed);
        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(listed).Count, "rumours after the same player was listed again");
    }

    private static IEnumerable<Wait> Limit()
    {
        Choose(100, 0);
        Set(Mod, "FarewellArticles", true);
        var clubs = Others(13);
        foreach (var (club, i) in clubs.Select((c, i) => (c, i))) Place(club, 13 - i); // So the most important come last.
        var (listed, released) = (clubs.Take(2).Select(c => Free(c).First()).ToList(), clubs.Skip(2).Select(c => Free(c).First()).ToList());

        foreach (var player in listed) List(player);
        Release(released[0]);
        foreach (var wait in EndDay()) yield return wait;
        Same((0, 1, 1), (About(listed[0]).Count, About(listed[1]).Count, About(released[0]).Count), "articles about two rumours, the better club second, and a farewell");

        var day = released.Skip(1).Take(5).ToList();
        foreach (var player in day) Release(player);
        foreach (var wait in EndDay()) yield return wait;
        Same("0, 0, 1, 1, 1", string.Join(", ", day.Select(p => About(p).Count)), "articles about five farewells, the best club last");

        day = released.Skip(6).Take(5).ToList();
        foreach (var player in day) Release(player);
        foreach (var wait in EndDay()) yield return wait;
        Same("0, 0, 0, 1, 1", string.Join(", ", day.Select(p => About(p).Count)), "articles about five more farewells with five sent already in the week");
    }

    private static IEnumerable<Wait> Loaded()
    {
        Choose(10, 0);
        Set(Mod, "FarewellArticles", true);
        var (clubs, slot) = (Others(2), SlotController.CurrentSlot);
        var two = clubs[1].Id;
        Place(clubs[0], 1);
        var id = Free(clubs[0]).First().Id;
        List(DataPlayers.Get(id));
        yield return Wait.Pause(0.2f);
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(DataPlayers.Get(id)).Count, "rumours after loading");
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(DataPlayers.Get(id)).Count, "rumours after loading again");

        // As it was saved before there was news about other clubs.
        var file = Path.Combine(BackupStorage.GetSlotPath(slot), "Mods", Mod + ".json");
        SaveNow();
        foreach (var wait in Load(slot, () =>
        {
            var data = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            Check(data.Remove("NewsDue") & data.Remove("NewsTold") & data.Remove("NewsSent"), "the news about other clubs isn't saved with the career");
            File.WriteAllText(file, data.ToJsonString());
        })) yield return wait;
        Place(DataTeams.Get(two), 1);
        var player = Free(DataTeams.Get(two)).First();
        Release(player);
        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(player).Count, "farewells in an older save");
        Check(!File.Exists(file + ".unreadable"), "the older save's data could not be read");
    }
}
