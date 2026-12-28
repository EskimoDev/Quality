using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The game's news as articles, and the farewell when a player leaves the club. The game's own functions send the emails, about real players.</summary>
internal static class NewsEmailTests
{
    private const string Mod = "eskimodev.quality";
    private const int Fee = 310000;

    private static readonly string[] Kinds = { "leave", "renew", "rumour", "transfers", "signing", "sale", "academysale", "retirement", "seasonend" };

    internal static void Register()
    {
        foreach (var kind in Kinds) Add($"news article: {kind}", () => Article(kind));
        Add("news article: a rumour from the game's own search", OwnRumour);
        Add("news article: the option off", OptionOff);
        Add("news article: other emails keep their letter", OtherEmails);
        Add("news article: no photo, logo or colour", Missing);
        Add("news article: trophies and MVPs in the club's graphic", Wins);
        Add("farewell article: once, also after loading", FarewellOnce);
        Add("farewell article: a contract that ran out", FarewellExpired);
        Add("farewell article: the academy closes", FarewellAcademy);
        Add("farewell article: not for a retirement or a sale, or with the option off", NoFarewell);
        TestCommands.Register("newsmail", "newsmail <leave|renew|rumour|signing|sale|farewell|aisigning|aifarewell|airumour|light|dark|nophoto|nologo|trophies>: makes this email about real players and opens it, so don't save afterwards. transfers, academysale, retirement and seasonend work too.", Show);

        static void Add(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn(name, Mod, () => InTop100(run), fresh: true);
    }

    /// <summary>The clubs here are any the game writes about. Which of them are chosen is what NewsScopeTests is for.</summary>
    private static IEnumerable<Wait> InTop100(Func<IEnumerable<Wait>> run)
    {
        Set(Mod, "NewsTop", 100);
        foreach (var wait in run()) yield return wait;
    }

    private static DateTime Day(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;

    /// <summary>All emails with an article, and what it was given.</summary>
    internal static List<(DataEmail Email, JsonElement News)> All() => DataEmails.Emails.Snapshot()
        .Select(e => (Email: e, Card: LibraryData.Now.EmailCards.GetValueOrDefault($"{e.Date.Ticks} {e.Subject}")))
        .Where(e => e.Card is { ModId: Mod, Name: "news" }).Select(e => (e.Email, JsonDocument.Parse(e.Card!.Data).RootElement)).ToList();

    private static List<(DataEmail Email, JsonElement News)> Farewells(DataPlayer player) => All().Where(a => !a.News.TryGetProperty("Kind", out _) && Id(a.News, "Player") == player.Id).ToList();

    internal static string? Id(JsonElement news, string part) => news.TryGetProperty(part, out var who) ? who.GetProperty("Id").GetString() : null;

    // Making the emails

    /// <summary>A club the game writes news about, with someone on the bench.</summary>
    private static DataTeam Club(int skip = 0) => Clubs().Skip(skip).FirstOrDefault()
        ?? throw new TestFailed("too few clubs in the best 30 have a player on the bench");

    /// <summary>The game's news goes down to place 100, but SendBenchAndListEmail sends nothing for a club below place 30.</summary>
    internal static IEnumerable<DataTeam> Clubs() => Experiments.Rivals().Where(t => !DataTeam.IsOwnedByUser(t) && !t.IsAcademy && t.PrevRank is > 0 and <= 100 && Bench(t).Count > 0)
        .Where(t => TransferMarketMath.GetTeamERSRank(t) <= 30).OrderBy(t => t.PrevRank);

    internal static bool HasLogo(DataTeam team) => !string.IsNullOrEmpty(team.LogoKey);

    /// <summary>Whether the game's own loader finds a photo. The game ships none for some players.</summary>
    internal static bool HasPhoto(DataPlayer player)
    {
        var box = Ui.Empty(Overlay.Root, "Test photo");
        try
        {
            var photo = NativeUi.Photo(box, player).Rect;
            return photo.GetComponent<Image>().sprite != null && !photo.GetComponent<ImageLoader>().loadedDefault;
        }
        finally { UnityEngine.Object.DestroyImmediate(box.gameObject); }
    }

    /// <summary>A club with a logo, and someone on its bench with a photo.</summary>
    private static (DataTeam Club, DataPlayer Player) WithPhoto(Func<DataTeam, DataPlayer, bool>? which = null)
    {
        var clubs = Clubs().Where(HasLogo).ToList();
        foreach (var club in clubs)
            if (Bench(club).FirstOrDefault(p => Fits(club, p)) is { } player) return (club, player);
        // Hardly anyone on a bench has one. Then someone from a starting five changes places with someone on the bench.
        foreach (var club in clubs)
        {
            if (club.GetMainSquadPlayers().Snapshot().FirstOrDefault(p => !ContractEngine.IsOnLoan(p) && Fits(club, p)) is not { } starter) continue;
            club.MainSquad[club.MainSquad.IndexOf(starter.Id)] = Bench(club)[0].Id;
            Check(Bench(club).Any(p => p.Id == starter.Id), $"{starter.Nick} isn't on the bench");
            return (club, starter);
        }
        throw new TestFailed("no club in the best 30 has a player for whom the game's loader finds a photo");

        bool Fits(DataTeam club, DataPlayer player) => which?.Invoke(club, player) != false && HasPhoto(player);
    }

    internal static List<DataPlayer> Bench(DataTeam team)
    {
        var five = team.GetMainSquadPlayers().Snapshot().Select(p => p.Id).ToHashSet();
        return team.GetAllPlayers().Snapshot().Where(p => !five.Contains(p.Id) && !ContractEngine.IsOnLoan(p)).ToList();
    }

    /// <summary>Young, so that they don't retire when they are released.</summary>
    private static DataPlayer Mine() => GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => !p.Retired && !p.WillRetire && p.Contract is { IsContract: true } && !ContractEngine.IsOnLoan(p)).OrderBy(p => p.Age).First();

    private static DataPlayer InAcademy()
    {
        var academy = Experiments.Academy();
        var player = academy.GetAllPlayers().Snapshot().Where(p => !p.Retired && !p.WillRetire && !ContractEngine.IsOnLoan(p)).OrderBy(p => p.Age).First();
        if (player.Contract is not { IsContract: true }) ComingUpTests.Hire(player);
        Same(academy.Id, player.TeamId, "the team of the academy player");
        return player;
    }

    private static List<DataPlayer> Everyone() => DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot();

    /// <summary>The game leaves this to a small chance every day. So the player is old, nobody else can announce it, and the game is asked until it happens.</summary>
    internal static void Announce(DataPlayer player)
    {
        foreach (var other in Everyone().Where(p => p.Id != player.Id)) other.RetirementAnnouncedAbsoluteMonth = 0;
        var now = GlobalValues.CurrentDate;
        player.BirthDate = now.AddYears(-45);
        player.JoinDate = player.Contract.StartDate = now.AddYears(-1); // Nobody announces it in the first months at a club.
        for (var day = 0; day < 20000 && !player.WillRetire; day++) UserEventEngine.CheckRetirementAnnouncements(now, CreatorDataEmails.Emails, true);
        Check(player.WillRetire, "the player didn't announce it in 20000 days");
    }

    /// <summary>Has the game look for young players until a club finds one of the user's. Null if none does.</summary>
    private static (DataPlayer Player, DataTeam Club)? Watched()
    {
        var (engine, now) = (ContractEngine.Instance, GlobalValues.CurrentDate);
        var (clubs, roll, start) = (engine._aiWeeklyEligibleTeamIds, AiEventReactionPasses.YoungTalentAdmissionRollOverride, GlobalValues.StartGameDate);
        var mine = GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => !p.Retired && p.Contract is { IsContract: true } && !ContractEngine.IsOnLoan(p)).OrderByDescending(p => p.Rating).ToList();
        var rivals = Experiments.Rivals().Where(t => !DataTeam.IsOwnedByUser(t) && !t.IsAcademy).OrderByDescending(t => t.ERS).Take(60).ToList();
        foreach (var other in Everyone()) other.YoungTalentPoachCooldown = now.AddYears(1);
        try
        {
            AiEventReactionPasses.YoungTalentAdmissionRollOverride = (Func<float>)(() => 0f);
            GlobalValues.StartGameDate = now.AddYears(-2); // Clubs leave the user's players alone in the first weeks.
            foreach (var player in mine)
            {
                player.BirthDate = now.AddYears(-19);
                foreach (var club in rivals)
                {
                    player.YoungTalentPoachCooldown = player.LastAIOfferDate = player.TransferLockUntil = default;
                    club.TransferBudget = 100_000_000;
                    var only = new Il2CppSystem.Collections.Generic.HashSet<string>();
                    only.Add(club.Id);
                    engine._aiWeeklyEligibleTeamIds = only;
                    var emails = DataEmails.Emails.Count;
                    AiEventReactionPasses.AIYoungTalentScoutingPass(engine);
                    if (DataEmails.Emails.Count > emails) return (player, club);
                }
                player.YoungTalentPoachCooldown = now.AddYears(1);
            }
            return null;
        }
        finally
        {
            engine._aiWeeklyEligibleTeamIds = clubs;
            AiEventReactionPasses.YoungTalentAdmissionRollOverride = roll;
            GlobalValues.StartGameDate = start;
        }
    }

    private static ContractOffer Sign(DataPlayer player, DataTeam team)
    {
        var offer = new ContractOffer(GlobalValues.CurrentDate, 24, player, team.Id, 5000, Fee, TypeContract.FULLTIME, 0) { TeamOutput = player.TeamId ?? "" };
        ContractEngine.CreateNewContractPlayer(offer);
        Same(team.Id, player.TeamId, "the player's team after signing");
        return offer;
    }

    /// <summary>For a sender that can't be made to write about this player: the game's own email, sent while the hook is told that this function runs.</summary>
    private static void AsIf(NewsKind kind, Action run)
    {
        var before = NewsEmails.Begin(new(kind));
        try { run(); }
        finally { NewsEmails.End(before); }
    }

    /// <summary>Has the game send this email. Returns whom it is about and which club's players are shown.</summary>
    internal static (DataPlayer? Player, DataTeam? Team) Send(string kind)
    {
        switch (kind)
        {
            case "leave":
                var club = Club();
                var listed = Bench(club)[0];
                AiAcquisitionPasses.SendBenchAndListEmail(club, listed, club.GetMainSquadPlayers()[0]);
                return (listed, club);

            case "renew":
                club = Club();
                var leaving = club.GetMainSquadPlayers()[0];
                TransferEmailComposer.SendRenewalDeclineEmail(leaving, club);
                return (leaving, club);

            case "rumour":
                var (young, watching) = (Mine(), Club());
                AsIf(NewsKind.Rumour, () =>
                {
                    var words = AiEventReactionPasses.BuildYoungTalentScoutingEmailContent(young, watching, 1);
                    Emails.Send(words.Item1, words.Item2, EmailAuthorFactory.CreateNews());
                });
                return (young, watching);

            case "transfers":
                var (buyer, bought) = (Club(), Club(1).GetMainSquadPlayers()[0]);
                var deal = Sign(bought, buyer);
                if (!DataOffers.ContractTransfers.Snapshot().Any(o => o.Id == deal.Id)) DataOffers.ContractTransfers.Add(deal);
                var deals = new Il2CppSystem.Collections.Generic.List<ContractOffer>();
                deals.Add(deal);
                TransferEmailComposer.CreateDailyTransferNewsEmail(deals);
                return (bought, buyer);

            case "signing":
                var signed = Club().GetMainSquadPlayers()[0];
                ContractEngine.SendPlayerTransferConfirmationEmail(Sign(signed, GlobalValues.DataTeam));
                return (signed, GlobalValues.DataTeam);

            case "sale":
                var sold = Mine();
                TransferEmailComposer.SendTransferAgreedEmail(sold, Club(), GlobalValues.DataTeam, false);
                return (sold, GlobalValues.DataTeam);

            case "academysale":
                var junior = InAcademy();
                TransferEmailComposer.SendTransferAgreedEmail(junior, Club(), GlobalValues.DataTeam, false); // The game gives the main team here too.
                return (junior, DataTeams.Get(junior.TeamId));

            case "retirement":
                var stops = Experiments.Players().Where(p => !p.Retired && !p.WillRetire && p.RetirementAnnouncedAbsoluteMonth == -1 && p.Contract is { IsContract: true } && !ContractEngine.IsOnLoan(p))
                    .FirstOrDefault(p => UserEventEngine.IsRetirementNewsworthy(p, DataTeams.Get(p.TeamId))) ?? throw new TestFailed("the game would write about nobody's retirement");
                Announce(stops);
                return (stops, DataTeams.Get(stops.TeamId));

            case "seasonend":
                SeasonEnd();
                return (null, null);

            default: throw new TestFailed($"there is no kind \"{kind}\"");
        }
    }

    /// <summary>The game only writes this once a year, on its last day, and only if a club lists someone: an unhappy player out of form with less than six months left.</summary>
    private static void SeasonEnd()
    {
        var last = new DateTime(GlobalValues.CurrentDate.Year, 12, 31);
        foreach (var player in Experiments.Rivals().Where(t => !DataTeam.IsOwnedByUser(t)).Take(40).ToList().SelectMany(t => t.GetAllPlayers().Snapshot()))
        {
            if (player.Contract is not { IsContract: true } contract || player.MentalStatus is not { } mood) continue;
            contract.EndDate = new(last.AddMonths(2).Ticks);
            mood._currentStatus = MentalStatusType.Nervous;
            player.Form = 50;
        }
        GlobalValues.SeasonSpikeFiredKeys.Clear();
        var before = DataEmails.Emails.Snapshot().Select(e => e.Pointer).ToHashSet();
        RosterTests.On(last, () => AiListingPasses.AISeasonEndClearoutSpikePass());
        Check(DataEmails.Emails.Snapshot().Any(e => !before.Contains(e.Pointer)), "the game itself sent no email about the end of the season");
    }

    /// <summary>The article of the email this sends. It is attached in the next frame.</summary>
    private static IEnumerable<Wait> Sent(Action send, Action<DataEmail, JsonElement> then)
    {
        var before = All().Select(a => a.Email.Pointer).ToHashSet();
        send();
        yield return Wait.Pause(0.2f);
        var found = All().Where(a => !before.Contains(a.Email.Pointer)).ToList();
        Same(1, found.Count, "emails with an article");
        then(found[0].Email, found[0].News);
    }

    // What is on the screen

    internal static IEnumerable<Wait> Open(DataEmail email)
    {
        foreach (var wait in MvpEmailTests.Open(email)) yield return wait;
        yield return Wait.Pause(1f); // The email grows with the card.
    }

    internal static List<string> Texts() => MvpEmailTests.Card().GetComponentsInChildren<TMP_Text>().Select(t => Regex.Replace(t.text, "<[^>]+>", "")).ToList();

    internal static void CheckCard(string which, params string[] expected)
    {
        foreach (var text in expected) Check(Texts().Any(t => t.Contains(text)), $"the {which} article has no \"{text}\": {string.Join(" | ", Texts())}");
        MvpEmailTests.CheckTexts(MvpEmailTests.Card(), which);
    }

    private static void Letter(bool shown, string when) => Same(shown, Active<EmailView>().Any(v => v._bodyBeforeContent.isActiveAndEnabled), $"whether the letter shows {when}");

    // Tests

    private static IEnumerable<Wait> Article(string kind)
    {
        var isSale = kind is "sale" or "academysale";
        var (player, team, email, news) = ((DataPlayer?)null, (DataTeam?)null, (DataEmail?)null, default(JsonElement));
        foreach (var wait in Sent(() => (player, team) = Send(kind), (e, n) => (email, news) = (e, n))) yield return wait;

        Same(player?.Id, Id(news, "Player"), "the player in the article");
        if (player != null && team != null)
        {
            var part = news.GetProperty(kind == "rumour" ? "Other" : "Club");
            Same(team.Id, part.GetProperty("Id").GetString(), "the club whose players are shown");
            var five = team.GetMainSquadPlayers().Snapshot().Select(p => p.Id).Where(id => !isSale || id != player.Id);
            Same(string.Join(", ", five), string.Join(", ", part.GetProperty("Five").EnumerateArray().Select(p => p.GetProperty("Id").GetString())), "the starting five");
            Same(player.Age, news.GetProperty("Age").GetInt32(), "the age");
            Same(Day(player.Contract.EndDate), news.GetProperty("ContractEnd").GetDateTime(), "the end of the contract");
            if (kind is "transfers" or "signing") Same(Fee, news.GetProperty("Fee").GetInt32(), "the fee");
            if (kind == "rumour") Same(TransferMarketMath.EffectiveTransferCost(player), news.GetProperty("Value").GetInt32(), "the market value");
            if (kind == "renew")
            {
                var results = team.RecentSeriesResults.Snapshot();
                var lost = results.Count(won => !won);
                Same(results.Count >= 5 && lost > 3 ? lost : -1, news.TryGetProperty("Lost", out var count) ? count.GetInt32() : -1, "the lost series");
            }
        }
        Check(!email!.IsActive, "the email holds up the day");

        foreach (var wait in Open(email)) yield return wait;
        Letter(isSale || kind == "signing", "beside the article");
        if (player != null) CheckCard(kind, player.Nick);
        else CheckCard(kind, email.Subject);
        if (kind is "transfers" or "signing") CheckCard(kind, "Welcome", $"${Fee:N0}");
        if (kind is "transfers" or "signing") CheckCard(kind, $"Welcome to {team!.Name}, {player!.Nick}!");
        if (isSale || kind is "leave" or "retirement") CheckCard(kind, "Thank you", $"Dear {player!.Nick}, thank you for everything!");
        if (kind == "transfers")
        {
            // With the option for reports on, their card is in place of the game's list, directly below the article.
            var (article, list) = (MvpEmailTests.Card(), ReportEmailTests.Card());
            Check(article.parent == list.parent && list.GetSiblingIndex() == article.GetSiblingIndex() + 1, "the list of deals isn't below the article");
            var deals = TopPlayerEmailTests.Texts(list);
            Check(deals.Contains(EmailTransferNewsView.Money(Fee)), $"the list below the article has no fee: {string.Join(" | ", deals)}");
            Check(!deals.Contains(CreatorDataEmails.Emails.TransferNewsRecord), "the list below the article shows the first deal in large again");
            MvpEmailTests.CheckTexts(list, "transfers below an article");
            Set(Mod, "ReportCards", false);
            yield return Wait.Until(() => ReportEmailTests.Hosts().Length == 0 && Active<EmailContentController>().Length > 0, "the game's own list of deals with the option off", 5f);
            Set(Mod, "ReportCards", true);
        }
        CheckPost(kind, news, kind is "renew" or "rumour" or "seasonend" ? null : team);
        if (kind == "leave")
        {
            foreach (var word in new[] { "Reply", "Copy link" }) Check(Part(word).GetComponent<Button>() == null, $"\"{word}\" can be clicked");
            (Part("Follow").GetComponent<Button>() ?? throw new TestFailed("\"Follow\" can't be clicked")).onClick.Invoke();
            yield return Wait.Until(() => Active<SquadWindow>().Any(w => w._team?.Id == team!.Id && w.IsShown), "the club's page after a click on \"Follow\"", 10f);
        }
        GamePages.Open("home");
    }

    private static TMP_Text Part(string text) => MvpEmailTests.Card().GetComponentsInChildren<TMP_Text>().FirstOrDefault(t => t.text == text) ?? throw new TestFailed($"the article has no \"{text}\"");

    /// <summary>The open article has a post by this club with the numbers that were saved, or none at all.</summary>
    private static void CheckPost(string which, JsonElement news, DataTeam? club)
    {
        var texts = Texts();
        Same(club != null, news.TryGetProperty("Post", out var post), $"whether a post is saved with the {which} article");
        if (club == null)
        {
            Check(!texts.Any(t => t is "Follow" or "Reply" or "Copy link" || t.StartsWith("@") || Regex.IsMatch(t, @"^Read \d+ repl")), $"the {which} article has a post by the club");
            return;
        }
        var (likes, replies) = (post.GetProperty("Likes").GetInt32(), post.GetProperty("Replies").GetInt32());
        Check(likes > replies && replies >= 3, $"{likes} likes and {replies} replies");
        var at = TimeSpan.FromMinutes(post.GetProperty("Minute").GetInt32());
        foreach (var text in new[]
        {
            club.Name, "@" + string.Concat(club.Name.Where(char.IsLetterOrDigit)), "Follow", "Reply", "Copy link", $"Read {replies} replies",
            likes >= 1000 ? (likes / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "K" : $"{likes}",
        }) Check(texts.Contains(text), $"the post in the {which} article has no \"{text}\": {string.Join(" | ", texts)}");
        Check(texts.Any(t => t.StartsWith($"{at:hh\\:mm} · ")), $"the post in the {which} article doesn't have the time {at:hh\\:mm}");
    }

    private static IEnumerable<Wait> OwnRumour()
    {
        var before = All().Select(a => a.Email.Pointer).ToHashSet();
        var found = Watched();
        SkipIf(found == null, "no club looks at any of the user's players");
        yield return Wait.Pause(0.2f);
        var articles = All().Where(a => !before.Contains(a.Email.Pointer)).ToList();
        Same(1, articles.Count, "articles about the rumour");
        var (player, club) = found!.Value;
        Same((player.Id, club.Id), (Id(articles[0].News, "Player"), Id(articles[0].News, "Other")), "the player and the club in the rumour");
    }

    private static IEnumerable<Wait> OptionOff()
    {
        Set(Mod, "NewsAsArticles", false);
        DataEmail? email = null;
        foreach (var wait in Sent(() => Send("leave"), (e, _) => email = e)) yield return wait;
        foreach (var wait in TopPlayerEmailTests.Inbox()) yield return wait;
        TopPlayerEmailTests.Row(email!).OnClick();
        yield return Wait.Pause(0.5f);
        Same(0, MvpEmailTests.Hosts().Length, "articles with the option off");
        Letter(true, "with the option off");

        // With the email still open.
        Set(Mod, "NewsAsArticles", true);
        yield return Wait.Pause(0.5f);
        Same(1, MvpEmailTests.Hosts().Length, "articles with the option on again");
        Letter(false, "with the option on again");
        Set(Mod, "NewsAsArticles", false);
        yield return Wait.Pause(0.5f);
        Same(0, MvpEmailTests.Hosts().Length, "articles after turning the option off");
        Letter(true, "after turning the option off");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> OtherEmails()
    {
        const string subject = "Test news: an ordinary email";
        DataEmail? email = null;
        foreach (var wait in Sent(() => Send("leave"), (e, _) => email = e)) yield return wait;
        var plain = Emails.Send(subject, "Nothing about players.");
        foreach (var wait in Open(email!)) yield return wait;
        TopPlayerEmailTests.Row(plain).OnClick();
        yield return Wait.Until(() => MvpEmailTests.Hosts().Length == 0, "the article to go away for an ordinary email", 5f);
        Letter(true, "in an ordinary email after an article");
        TopPlayerEmailTests.Row(email!).OnClick();
        yield return Wait.Until(() => MvpEmailTests.Hosts().Length == 1, "the article to come back", 5f);
        Letter(false, "in the article again");
        GamePages.Open("home");

        var key = $"{email!.Date.Ticks} {email.Subject}";
        Emails.Delete(e => e.Subject == subject || e.Pointer == email.Pointer);
        DayAdvance.HasBegun();
        Check(!LibraryData.Now.EmailCards.ContainsKey(key), "the article is kept although its email is gone");
    }

    private static IEnumerable<Wait> Missing()
    {
        var found = Clubs().ToList().SelectMany(Bench).Select(HasPhoto).ToList();
        TestCommands.Print($"bench players with a photo: {found.Count(has => has)}, without: {found.Count(has => !has)}");

        foreach (var color in new[] { "", "no colour", "FFFFFF", "#05060A" })
        {
            DataPlayer? player = null;
            DataEmail? email = null;
            foreach (var wait in Sent(() => player = Without(color, true, true), (e, _) => email = e)) yield return wait;
            foreach (var wait in Open(email!)) yield return wait;
            CheckCard($"\"{color}\"", player!.Nick, "Thank you");
            CheckPictures(player, false, false);
        }

        // Both there, and each on its own, so that the checks can tell. In this order, as a photo or logo that is gone stays gone.
        foreach (var (photo, logo) in new[] { (false, false), (false, true), (true, false) })
        {
            DataPlayer? player = null;
            DataEmail? email = null;
            foreach (var wait in Sent(() => player = Without(null, photo, logo), (e, _) => email = e)) yield return wait;
            foreach (var wait in Open(email!)) yield return wait;
            CheckPictures(player!, !photo, !logo);
        }
        GamePages.Open("home");
    }

    /// <summary>The player is on the wall and in the club's graphic. Without a logo, that has the first letter of the club's short name.</summary>
    private static void CheckPictures(DataPlayer player, bool photo, bool logo)
    {
        var loaders = MvpEmailTests.Card().GetComponentsInChildren<ImageLoader>();
        var photos = loaders.Where(l => l._type == ImageLoaderType.PLAYER && l._link == player.Id).ToList();
        Same(2, photos.Count, $"pictures of {player.Nick}");
        foreach (var one in photos)
        {
            Same(!photo, one.loadedDefault, $"whether {player.Nick} is a silhouette");
            var layers = one.GetComponentsInChildren<Image>().Where(i => i.enabled && i.sprite != null && i.color.a > 0.9f).ToList();
            Same(photo ? 1 : 4, layers.Count, "layers of the picture, as a silhouette is only solid over itself");
        }
        var club = DataTeams.Get(player.TeamId);
        Same(logo, loaders.Any(l => l._type == ImageLoaderType.TEAM && l._link == club.Id), "whether the club's logo is loaded");
        Same(!logo, Texts().Contains(club.Nick[..1].ToUpper(Translations.Culture)), "whether the club's first letter is in the graphic");
    }

    /// <summary>The benching email with a changed club or player. Null keeps the colour.</summary>
    private static DataPlayer Without(string? color, bool photo = false, bool logo = false)
    {
        // Where the photo or the logo is to be shown, it has to be there in the first place.
        DataTeam club;
        DataPlayer player;
        if (!photo) (club, player) = WithPhoto();
        else
        {
            club = logo ? Club() : Clubs().FirstOrDefault(HasLogo) ?? throw new TestFailed("no club in the best 30 has a logo and a player on the bench");
            player = Bench(club)[0];
        }
        if (color != null) club.HexColor = color;
        // The game looks for a photo under the player's id first, but not if it is a custom one. This one doesn't exist.
        if (photo) (player.PhotoKey, player.IsCustomPhoto) = ("test-no-photo", true);
        if (logo) (club.LogoKey, club.IsCustomPhoto) = ("", false);
        AiAcquisitionPasses.SendBenchAndListEmail(club, player, club.GetMainSquadPlayers()[0]);
        return player;
    }

    /// <summary>The benching email about someone who joined two years ago. The club and the player have won this much since, and something each before.</summary>
    /// <param name="ago">How many years ago they won it. With 2 it was in the year of joining.</param>
    private static DataPlayer WithWins(int majors, int tier1, int tier2, int mvps, int ago = 1)
    {
        var now = GlobalValues.CurrentDate;
        var (club, player) = WithPhoto((c, p) => TeamStatsDatabase.Get(c.Id) != null && PlayerStatsDatabase.Get(p.Id) != null);
        player.JoinDate = now.AddYears(-2);
        var (trophies, awards) = (new Il2CppSystem.Collections.Generic.List<CareerHonour>(), new Il2CppSystem.Collections.Generic.List<CareerHonour>());
        Add(trophies, TournamentType.Major, 1, 3, false);
        Add(trophies, TournamentType.Major, majors, ago, false);
        Add(trophies, TournamentType.T1, tier1, ago, false);
        Add(trophies, TournamentType.T2, tier2, ago, false);
        Add(awards, TournamentType.T1, 1, 3, true);
        Add(awards, TournamentType.T1, mvps, ago, true);
        (TeamStatsDatabase.Get(club.Id)._careerHonours, PlayerStatsDatabase.Get(player.Id)._careerHonours) = (trophies, awards);
        AiAcquisitionPasses.SendBenchAndListEmail(club, player, club.GetMainSquadPlayers()[0]);
        return player;

        void Add(Il2CppSystem.Collections.Generic.List<CareerHonour> to, TournamentType tier, int count, int years, bool mvp)
        {
            for (var i = 0; i < count; i++)
                to.Add(new CareerHonour { TournamentId = $"test-{tier}-{years}-{i}", TournamentName = $"Test {tier} {years}-{i}", LogoKey = "", Year = now.Year - years, Tier = tier, Place = mvp ? 3 : 1, IsMvp = mvp });
        }
    }

    private static IEnumerable<Wait> Wins()
    {
        const string major = "Majors won since joining: ", one = "Tier 1 trophies won since joining: ", two = "Tier 2 trophies won since joining: ", mvp = "MVP awards won since joining: ";
        foreach (var (majors, tier1, tier2, mvps, ago, expected) in new[]
        {
            (0, 0, 0, 0, 1, ""), (1, 1, 1, 1, 2, ""), (0, 1, 2, 0, 1, $"{one}x 1, {two}x 2"), (0, 0, 0, 3, 1, $"{mvp}x 3"), (12, 10, 23, 11, 1, $"{major}x 12, {one}x 10, {two}x 23, {mvp}x 11"),
        })
        {
            DataEmail? sent = null;
            foreach (var wait in Sent(() => WithWins(majors, tier1, tier2, mvps, ago), (e, _) => sent = e)) yield return wait;
            foreach (var wait in Open(sent!)) yield return wait;
            var which = $"{majors}, {tier1}, {tier2}, {mvps}, {ago} years ago";
            CheckWins(which, expected, ago == 1 ? majors + tier1 + tier2 : 0, false);
            CheckCard(which, "Thank you");
        }

        // Once more with all four kinds.
        var (key, slot) = ("", SlotController.CurrentSlot);
        foreach (var wait in Sent(() => WithWins(12, 10, 23, 11), (e, _) => key = $"{e.Date.Ticks} {e.Subject}")) yield return wait;
        GamePages.Open("home");
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        foreach (var wait in Open(Again())) yield return wait;
        CheckWins("loaded", $"{major}x 12, {one}x 10, {two}x 23, {mvp}x 11", 45, false);
        GamePages.Open("home");

        // As it was saved before the kinds were kept.
        var kept = LibraryData.Now.EmailCards[key];
        var data = System.Text.Json.Nodes.JsonNode.Parse(kept.Data)!.AsObject();
        Check(data.Remove("Wins") & data.Remove("Mvps"), "the kinds and the MVP awards aren't saved with the email");
        LibraryData.Now.EmailCards[key] = kept with { Data = data.ToJsonString() };
        foreach (var wait in Open(Again())) yield return wait;
        CheckWins("old", "", 45, true);
        CheckCard("old", "Thank you");
        GamePages.Open("home");

        DataEmail Again() => All().Select(a => a.Email).FirstOrDefault(e => $"{e.Date.Ticks} {e.Subject}" == key) ?? throw new TestFailed("the email is gone");
    }

    /// <param name="expected">The tooltips and the numbers in the club's graphic, in order.</param>
    /// <param name="trophies">The number in the article's own text, or 0 for no sentence about it.</param>
    /// <param name="inPost">Whether the post has that sentence too.</param>
    private static void CheckWins(string which, string expected, int trophies, bool inPost)
    {
        var card = MvpEmailTests.Card();
        var tips = card.GetComponentsInChildren<StatusTooltip>().Where(t => (t._statusText ?? "").EndsWith("won since joining")).ToList();
        var numbers = card.GetComponentsInChildren<TMP_Text>().Where(t => Regex.IsMatch(t.text, @"^x \d+$")).ToList();
        Same(tips.Count, numbers.Count, $"numbers in the {which} graphic");
        Same(expected, string.Join(", ", tips.Zip(numbers, (tip, number) => $"{tip._statusText}: {number.text}")), $"trophies and MVPs in the {which} graphic");
        var texts = Texts();
        Same(trophies > 0, texts.Any(t => t.Contains($" have won {trophies} trophies since then.") && !t.Contains("We have won")), $"whether the {which} article's text has {trophies} trophies");
        Same(inPost, texts.Any(t => t.Contains("We have won")), $"whether the {which} post says it in words");
        if (tips.Count == 0) return;

        // They are between the years and the club's name, which is the last text in the graphic.
        var years = card.GetComponentsInChildren<TMP_Text>().First(t => Regex.IsMatch(t.text, @"^\d{4} – \d{4}$"));
        var name = card.GetComponentsInChildren<TMP_Text>().Last(t => t.transform.parent.Pointer == years.transform.parent.Pointer);
        foreach (var rect in tips.Select(t => t.GetComponent<UnityEngine.RectTransform>()))
            Check(Bottom(rect) > Top(name.rectTransform) && Top(rect) < Bottom(years.rectTransform), $"the trophies in the {which} graphic touch the years or the club's name");

        static float Top(UnityEngine.RectTransform rect) => rect.TransformPoint(rect.rect.max).y;
        static float Bottom(UnityEngine.RectTransform rect) => rect.TransformPoint(rect.rect.min).y;
    }

    internal static void Release(DataPlayer player)
    {
        ContractEngine.Instance.EndContract(player, false, DepartureReason.ReleasedByClub);
        Check(string.IsNullOrEmpty(player.TeamId) && !player.Retired, "the game didn't release the player");
    }

    /// <summary>Lets the events arrive, and then tells the mods that the day is over.</summary>
    internal static IEnumerable<Wait> EndDay()
    {
        yield return Wait.Pause(0.2f);
        DayAdvance.HasBegun();
    }

    private static IEnumerable<Wait> FarewellOnce()
    {
        Set(Mod, "FarewellArticles", true);
        // Someone who joined during the career, so the moves say when.
        var (player, slot) = (Bench(Club()).OrderBy(p => p.Age).First(), SlotController.CurrentSlot);
        var (id, joined) = (player.Id, Day(GlobalValues.CurrentDate).AddDays(-400));
        player.Contract.History.Clear(); // A later move would come after this one.
        player.Contract.Departures.Clear();
        RosterTests.On(joined, () => RosterTests.Sign(player, GlobalValues.DataTeam));
        Release(player);
        yield return Wait.Pause(0.2f);
        Same(0, Farewells(player).Count, "farewells before the day is over");

        // Saved while it is still due.
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        foreach (var wait in EndDay()) yield return wait;
        player = DataPlayers.Get(id);
        Same(1, Farewells(player).Count, "farewells after loading");
        var (email, news) = Farewells(player)[0];
        Check(news.GetProperty("WasReleased").GetBoolean(), "the article doesn't know that the player was released");
        Same(GlobalValues.TeamId, Id(news, "Club"), "the club in the article");
        Check(!email.IsActive && email.Content == null, "the email holds up the day or has something of the game's in it");
        Check(email.Body.Contains(player.Nick), $"the letter doesn't name the player: {email.Body}");
        Same("news@emtv.gg", email.Author.Address, "the sender's address");
        Same(joined, news.GetProperty("Joined").GetDateTime(), "the day the player joined");
        var post = news.GetProperty("Post").GetRawText();

        foreach (var wait in EndDay()) yield return wait;
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        foreach (var wait in EndDay()) yield return wait;
        player = DataPlayers.Get(id);
        Same(1, Farewells(player).Count, "farewells a day later and after loading again");
        (email, news) = Farewells(player)[0];
        Same(post, news.GetProperty("Post").GetRawText(), "the numbers on the post after loading");
        foreach (var wait in Open(email)) yield return wait;
        CheckPost("farewell", news, GlobalValues.DataTeam);
        CheckCard("farewell", player.Nick, "Thank you", $"Dear {player.Nick}, thank you for everything!", $"You joined us in {joined:MMMM yyyy}.", $"{GlobalValues.DataTeam.Name} have released {player.Nick}.", AgeAndRole(player),
            $"{player.Nick} joined on {joined:d MMMM yyyy}.", $"{joined.Year} – {GlobalValues.CurrentDate.Year}");
        Letter(false, "beside the farewell");
        GamePages.Open("home");
    }

    private static string AgeAndRole(DataPlayer player) => $"{player.Nick} is {player.Age} years old{(player.MainRole == PlayerMainRole.None ? "" : " and plays as a")}";

    private static IEnumerable<Wait> FarewellExpired()
    {
        Set(Mod, "FarewellArticles", true);
        // Someone without a move on record, so only the game's own day says when they joined.
        var (player, joined) = (Mine(), Day(GlobalValues.CurrentDate).AddDays(-500));
        player.Contract.History.Clear();
        player.Contract.Departures.Clear();
        player.JoinDate = new(joined.Ticks);
        ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired);
        Check(string.IsNullOrEmpty(player.TeamId) && !player.Retired, "the contract didn't end");
        foreach (var wait in EndDay()) yield return wait;
        Same(1, Farewells(player).Count, "farewells");
        var (email, news) = Farewells(player)[0];
        Check(!news.GetProperty("WasReleased").GetBoolean(), "the article says that the player was released");
        foreach (var wait in Open(email)) yield return wait;
        CheckCard("farewell", player.Nick, "Thank you", "The contract has run out.", AgeAndRole(player), $"{player.Nick} joined on {joined:d MMMM yyyy}.");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> FarewellAcademy()
    {
        Set(Mod, "FarewellArticles", true);
        var player = InAcademy();
        var academy = player.TeamId;
        Situation.Clear();
        Career.AddMoney(BudgetType.OPERATIONAL, 10_000_000);
        Check(FinancesEventEngine.Instance.CloseOwnAcademy(), "the game didn't close the academy");
        Check(!player.Retired, "the player retired");
        foreach (var wait in EndDay()) yield return wait;
        Same(1, Farewells(player).Count, "farewells for a player of the academy");
        var (email, news) = Farewells(player)[0];
        Same(academy, Id(news, "Club"), "the club in the article");
        foreach (var wait in Open(email)) yield return wait;
        CheckCard("farewell", player.Nick, "Thank you");
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> NoFarewell()
    {
        Set(Mod, "FarewellArticles", true);
        var retired = Mine();
        retired.WillRetire = true;
        ContractEngine.Instance.EndContract(retired, false, DepartureReason.ContractExpired);
        Check(retired.Retired, "the game didn't retire the player");
        var sold = Mine();
        RosterTests.Sign(sold, Club());
        // From a club without news, as the others have farewells too.
        Set(Mod, "NewsNear", 0);
        var other = Experiments.Players().First(p => p.Age < 24 && !ContractEngine.IsOnLoan(p) && DataTeams.Get(p.TeamId)?.PrevRank is <= 0 or > 100);
        Release(other);
        foreach (var wait in EndDay()) yield return wait;
        foreach (var (player, why) in new[] { (retired, "retired"), (sold, "was sold"), (other, "left another club") }) Same(0, Farewells(player).Count, $"farewells for someone who {why}");

        Set(Mod, "FarewellArticles", false);
        var released = Mine();
        Release(released);
        foreach (var wait in EndDay()) yield return wait;
        Same(0, Farewells(released).Count, "farewells with the option off");
    }

    // For pictures

    private static IEnumerable<Wait> Show(string[] a)
    {
        using var settings = new Tests.Settings(); // Puts them back at the end.
        Set(Mod, "NewsTop", 100);
        Set(Mod, "FarewellArticles", true);
        var kind = a.FirstOrDefault() ?? "";
        DataEmail? email = null;
        if (kind.StartsWith("ai"))
        {
            var player = NewsScopeTests.Happen(kind);
            foreach (var wait in EndDay()) yield return wait;
            email = NewsScopeTests.About(player).FirstOrDefault().Email ?? throw new TestFailed("no email came. Is \"News as articles\" on?");
        }
        else if (kind == "farewell")
        {
            var player = Mine();
            Release(player);
            foreach (var wait in EndDay()) yield return wait;
            email = Farewells(player).FirstOrDefault().Email ?? throw new TestFailed("no email came");
        }
        else
        {
            Action send = kind switch
            {
                "light" => () => Without("#FFFFFF"), "dark" => () => Without("#05060A"), "nophoto" => () => Without(null, photo: true), "nologo" => () => Without(null, logo: true),
                "trophies" => () => WithWins(12, 10, 23, 11), _ => () => Send(kind),
            };
            foreach (var wait in Sent(send, (e, _) => email = e)) yield return wait;
        }
        foreach (var wait in Open(email!)) yield return wait;
        TestCommands.Print($"{kind}: {email!.Subject}");
    }
}
