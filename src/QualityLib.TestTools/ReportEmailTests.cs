using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>
/// The cards in the game's report emails. The clubs, players, maps and tournaments are from the career, and the results are made up here, so
/// that every kind can be seen on any day. The one about the end of a tournament has tests of its own.
/// </summary>
internal static class ReportEmailTests
{
    private const string Mod = "eskimodev.quality", Option = "ReportCards";

    /// <param name="Kinds">What can be typed after the name, the ordinary one first.</param>
    /// <param name="OwnViews">How many of the game's own views of it are on the screen.</param>
    /// <param name="Links">Clicks what the card should open. It may leave the email.</param>
    private sealed record Report(string Name, string Title, string[] Kinds, Func<string, Sample> Make, Func<int> OwnViews, Func<Sample, IEnumerable<Wait>> Links);

    /// <param name="Club">Whose name is on the card.</param>
    /// <param name="Texts">What has to be on it.</param>
    /// <param name="ShowAll">What to click for the rest of a long list, or "".</param>
    /// <param name="Later">What is only on the card after that.</param>
    /// <param name="Clicks">What to click after each other on a card that opens details in place, which one of those with this name, counted from 0, and what only shows after each click.</param>
    /// <param name="IsLetter">The game's email has nothing but its letter, so there must be no card.</param>
    private sealed record Sample(DataEmail Email, DataTeam Club, IReadOnlyList<string> Texts, DataPlayer? Best = null, string Result = "", string ShowAll = "", string Later = "",
        IReadOnlyList<(string Click, int At, string Shows)>? Clicks = null, bool IsLetter = false);

    // One line for each email.
    private static readonly Report[] Reports =
    {
        new("prematch", "the report before a match", new[] { "full", "few" }, PreMatch, () => Active<EmailScoutingReportView>().Length, PreMatchLinks),
        new("monthly", "the monthly report", new[] { "normal", "few" }, Monthly, () => Active<EmailMonthlyReportView>().Length, MonthlyLinks),
        // The card has an empty one of the game's inside, for the texts and pictures only that can make.
        new("digest", "the transfer news", new[] { "normal", "one", "week" }, Digest, () => Active<EmailTransferNewsView>().Count(v => !Hosts().Any(h => v.transform.IsChildOf(h))), PlayerLink),
        new("reputation", "the reputation changes", new[] { "normal", "small", "none" }, Reputation, () => Active<EmailReputationChangesView>().Length, PlayerLink),
        new("finance", "the finance report", new[] { "month", "loss", "all" }, Finance, () => Active<EmailFinanceReportView>().Length, ClubLink),
        // This card has an empty one of the game's inside too, which keeps the pictures of the stickers loaded.
        new("stickers", "the sticker money", new[] { "normal", "revival", "final" }, Stickers, () => Active<EmailStickerMoneyView>().Count(v => !Hosts().Any(h => v.transform.IsChildOf(h))), StickerLinks),
        new("rating", "the new club ratings", new[] { "changed", "same" }, ClubRating, () => Active<EmailClubRatingRecalcView>().Length, ClubLink),
    };

    internal static void Register()
    {
        foreach (var report in Reports)
        {
            Tests.BuiltIn($"email cards: {report.Title}", Mod, () => EveryKind(report), fresh: true);
            Tests.BuiltIn($"email cards: {report.Title}, the option off", Mod, () => OptionOff(report), fresh: true);
        }
        Tests.BuiltIn("email cards: unscouted maps, the pool unchanged", Mod, () => Unscouted(old: false, change: false), fresh: true);
        Tests.BuiltIn("email cards: unscouted maps, after a map pool change", Mod, () => Unscouted(old: false, change: true), fresh: true);
        Tests.BuiltIn("email cards: unscouted maps, an email without its pool", Mod, () => Unscouted(old: true, change: false), fresh: true);
        TestCommands.Register("cardmail", $"cardmail <email> <kind>: makes this report email about real clubs with made-up results and opens it, so don't save afterwards. {string.Join(", ", Reports.Select(r => $"{r.Name} {string.Join("|", r.Kinds)}"))}. With \"old\" after it, the game's own view shows, and the option stays off.", Show);
    }

    // What is on the screen

    internal static RectTransform[] Hosts() => Active<RectTransform>().Where(r => r.name == "QualityReport").ToArray();
    internal static RectTransform Card() => Hosts() is { Length: 1 } hosts ? hosts[0] : throw new TestFailed($"there are {Hosts().Length} cards");

    private static IEnumerable<Wait> Open(Report report, Sample sample, bool own = false)
    {
        foreach (var wait in TopPlayerEmailTests.Inbox()) yield return wait;
        TopPlayerEmailTests.Row(sample.Email).OnClick();
        if (sample.IsLetter) yield return Wait.Until(() => Active<EmailView>().Any(v => v._email?.Pointer == sample.Email.Pointer && v._bodyBeforeContent.isActiveAndEnabled), "the letter", 5f);
        else if (own) yield return Wait.Until(() => report.OwnViews() == 1 && Hosts().Length == 0, "the game's own view", 5f);
        else yield return Wait.Until(() => Hosts().Length == 1, "the card", 5f);
        yield return Wait.Pause(1f); // The email grows with the card.
    }

    private static IEnumerable<Wait> Show(string[] a)
    {
        var report = Reports.FirstOrDefault(r => r.Name == a.FirstOrDefault()) ?? throw new TestFailed($"give one of these emails: {string.Join(", ", Reports.Select(r => r.Name))}");
        var kind = a.Skip(1).FirstOrDefault() ?? report.Kinds[0];
        if (!report.Kinds.Contains(kind)) throw new TestFailed($"give {string.Join(" or ", report.Kinds)}");
        var own = a.Contains("old");
        Set(Mod, Option, !own); // It stays like this, or the email would change before the picture is taken.
        var sample = report.Make(kind);
        foreach (var wait in Open(report, sample, own)) yield return wait;
        TestCommands.Print($"{report.Name} {kind}: {sample.Club.Name}{(sample.IsLetter ? ", only a letter in the game too, so without a card" : "")}");
    }

    // Tests

    private static IEnumerable<Wait> EveryKind(Report report)
    {
        var width = 0f;
        Set(Mod, Option, true);
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait; // So there are results to open.
        foreach (var kind in report.Kinds)
        {
            var sample = report.Make(kind);
            var letter = sample.Email.BodyBeforeContent;
            foreach (var wait in Open(report, sample)) yield return wait;
            if (sample.IsLetter)
            {
                Same(0, Hosts().Length, $"cards in the {kind} email, which has only a letter");
                foreach (var text in sample.Texts) Check(letter.Contains(text), $"the {kind} letter has no \"{text}\": {letter}");
                GamePages.Open("home");
                DataEmails.Delete(sample.Email);
                continue;
            }
            Same(0, report.OwnViews(), $"the game's own views beside the {kind} card");
            Same(letter, sample.Email.BodyBeforeContent, "the letter in the email");

            var (card, texts) = (Card(), TopPlayerEmailTests.Texts(Card()));
            Check(texts.Contains(sample.Club.Name) || texts.Contains(sample.Club.Nick), $"the {kind} card doesn't name {sample.Club.Name}: {string.Join(" | ", texts)}");
            foreach (var text in sample.Texts) Check(texts.Contains(text), $"the {kind} card has no \"{text}\": {string.Join(" | ", texts)}");
            CheckLetters(card);
            CheckPlace(card, kind);
            if (sample.ShowAll != "")
            {
                Check(!texts.Contains(sample.Later), $"the {kind} card shows \"{sample.Later}\" before a click on \"{sample.ShowAll}\"");
                Click(sample.ShowAll);
                yield return Wait.Until(() => Hosts().Length == 1 && TopPlayerEmailTests.Texts(Card()).Contains(sample.Later), $"\"{sample.Later}\" after a click on \"{sample.ShowAll}\"", 5f);
                yield return Wait.Pause(1f);
                Check(!TopPlayerEmailTests.Texts(Card()).Contains(sample.ShowAll), $"\"{sample.ShowAll}\" is still there after a click on it");
                CheckLetters(Card());
            }
            foreach (var (click, at, shows) in sample.Clicks ?? Array.Empty<(string, int, string)>())
            {
                Check(!TopPlayerEmailTests.Texts(Card()).Contains(shows), $"the {kind} card shows \"{shows}\" before a click on \"{click}\"");
                Click(at, click);
                yield return Wait.Until(() => Hosts().Length == 1 && TopPlayerEmailTests.Texts(Card()).Contains(shows), $"\"{shows}\" after a click on \"{click}\"", 5f);
                yield return Wait.Pause(1f);
                CheckLetters(Card());
            }

            void CheckLetters(RectTransform on)
            {
                MvpEmailTests.CheckTexts(on, $"{report.Name} {kind}");
                foreach (var text in on.GetComponentsInChildren<TMP_Text>()) Check(text.fontSize >= 13f, $"\"{text.text}\" has letters of only {text.fontSize} on the {kind} card");
            }

            foreach (var wait in report.Links(sample)) yield return wait;
            GamePages.Open("home");
            DataEmails.Delete(sample.Email);
        }

        // With and without a scroll bar, and on the side of the letter it belongs to.
        void CheckPlace(RectTransform card, string kind)
        {
            var frame = card.Find("Whole").GetComponent<RectTransform>();
            if (width == 0f) width = frame.rect.width;
            Check(Mathf.Abs(frame.rect.width - width) < 1f, $"the {kind} card is {frame.rect.width:0} wide, and the one before it {width:0}");
            var scroll = card.GetComponentInParent<ScrollRect>();
            if (scroll != null && scroll.viewport != null) Check(TopPlayerEmailTests.Inside(frame, scroll.viewport), $"the frame of the {kind} card is cut off at the side");
            var letter = Active<EmailView>().Single()._bodyBeforeContent.rectTransform;
            var isBelow = card.TransformPoint(card.rect.center).y < letter.TransformPoint(letter.rect.center).y;
            Same(report.Name is "prematch" or "monthly", isBelow, $"whether the {kind} card is below the letter");
        }
    }

    private static IEnumerable<Wait> OptionOff(Report report)
    {
        Set(Mod, Option, false);
        var sample = report.Make(report.Kinds[0]);
        foreach (var wait in Open(report, sample, own: true)) yield return wait;

        // With the email still open.
        Set(Mod, Option, true);
        yield return Wait.Until(() => Hosts().Length == 1 && report.OwnViews() == 0, "the card with the option on again", 5f);
        Set(Mod, Option, false);
        yield return Wait.Until(() => Hosts().Length == 0 && report.OwnViews() == 1, "the game's own view after turning the option off", 5f);
        GamePages.Open("home");
        DataEmails.Delete(sample.Email);
    }

    /// <summary>A report with two known maps. The others are named only if the pool it was made from is known.</summary>
    /// <param name="old">As an email from before the pool was noted.</param>
    /// <param name="change">Swaps a map the analyst doesn't know for another and opens the same email again.</param>
    private static IEnumerable<Wait> Unscouted(bool old, bool change)
    {
        const int known = 2;
        Set(Mod, Option, true);
        var pool = MapPractice.Pool;
        var hidden = pool.Count - known;
        var sample = PreMatch("few", old);
        foreach (var wait in Open(Reports[0], sample)) yield return wait;
        var before = TopPlayerEmailTests.Texts(Card());
        var shown = string.Join(" | ", before);
        Same(old ? 0 : hidden, before.Count(t => t == "Not scouted"), $"maps named as not scouted: {shown}");
        Same(old, before.Contains($"{hidden} more maps are not scouted"), $"whether they are only counted: {shown}");
        if (!change) yield break;

        // The names are on the pictures, so the comparison below would see another map.
        var swapped = $"{pool[pool.Count - 1]}".ToUpperInvariant();
        Check(before.Contains(swapped), $"the card doesn't name {swapped}: {shown}");
        var original = GlobalValues.MapPool;
        var others = MapPractice.All.Where(m => !pool.Contains(m)).ToList();
        SkipIf(others.Count == 0, "every map is in the pool");
        try
        {
            // The last one is not among the two the analyst knows.
            GlobalValues.MapPool = pool.Take(pool.Count - 1).Append(others[0]).ToArray();
            GamePages.Open("home");
            yield return Wait.Pause(0.5f);
            // Without this, the card from before could still be there and pass.
            Set(Mod, Option, false);
            yield return Wait.Until(() => Hosts().Length == 0, "the old card to go", 5f);
            Set(Mod, Option, true);
            foreach (var wait in Open(Reports[0], sample)) yield return wait;
            Same(shown, string.Join(" | ", TopPlayerEmailTests.Texts(Card())), "the card after the pool changed");
        }
        finally { GlobalValues.MapPool = original; }
    }

    /// <summary>Clicks the first of these words on the card that is a link.</summary>
    private static void Click(params string[] words) => Click(0, words);

    /// <param name="at">Which one of them, counted from 0, as the game gives some different things the same name.</param>
    private static void Click(int at, params string[] words)
    {
        foreach (var button in Card().GetComponentsInChildren<Button>())
        {
            var text = button.GetComponent<TMP_Text>();
            if (text == null || !words.Contains(text.text) || at-- > 0) continue;
            button.onClick.Invoke();
            return;
        }
        throw new TestFailed($"nothing on the card, or not enough, opens \"{string.Join("\" or \"", words)}\"");
    }

    private static Wait TeamPage(DataTeam team) => Wait.Until(() => Active<SquadWindow>().Any(w => w._team?.Id == team.Id && w.IsShown), $"the page of {team.Name} after a click on its name", 10f);

    // Making the emails

    private static List<DataTeam> Rivals()
    {
        var clubs = Experiments.Rivals().Where(t => !DataTeam.IsOwnedByUser(t) && !t.IsAcademy && t.PrevRank > 0 && NewsEmailTests.HasLogo(t)).OrderBy(t => t.PrevRank).Take(12).ToList();
        Check(clubs.Count >= 8, $"only {clubs.Count} other clubs have a logo and five players");
        return clubs;
    }

    /// <summary>The analyst, or someone else on the staff if the club has none.</summary>
    private static DataStaff Analyst() => DataStaffs.GetMyStaffByRole(StaffRole.Analyst) ?? GlobalValues.DataTeam.GetAllStaffs().Snapshot().FirstOrDefault() ?? throw new TestFailed("the club has no staff");
    private static DataStaff Manager() => DataStaffs.GetMyStaffByRole(StaffRole.CEO) ?? Analyst();

    /// <param name="from">The analyst if you leave it out.</param>
    /// <param name="unnoticed">Puts it straight into the list, so no mod hears of it, as with an email from before.</param>
    private static DataEmail Send(EmailContent content, string subject, string greeting, string before, string after, EmailAuthor? from = null, bool unnoticed = false)
    {
        var email = new DataEmail(from ?? EmailAuthorFactory.Create(Analyst()), true, content)
        {
            Subject = subject, Greetings = greeting, BodyBeforeContent = before, BodyAfterContent = after, Closing = "", Date = GlobalValues.CurrentDate, IsRead = false, IsActive = false,
        };
        if (unnoticed) DataEmails.Emails.Add(email);
        else DataEmails.Add(email);
        return email;
    }

    /// <summary>The email that one of the game's own functions sends.</summary>
    private static DataEmail Sent(Action send)
    {
        var before = DataEmails.Emails.Snapshot().Select(e => e.Pointer).ToHashSet();
        send();
        var sent = DataEmails.Emails.Snapshot().Where(e => !before.Contains(e.Pointer)).ToList();
        Same(1, sent.Count, "emails the game sent");
        return sent[0];
    }

    /// <summary>The ids of real matches to open, our own and the newest first. The made-up results aren't theirs.</summary>
    private static List<string> RealMatches(int count)
    {
        var (club, today) = (GlobalValues.DataTeam, new DateTime(GlobalValues.CurrentDate.Ticks).Date);
        return MatchStorage.GetByDateRange(new(today.AddDays(-200).Ticks), new(today.Ticks), null).Snapshot().Where(m => m.IsMatchOver && m.Type is not (TypeMatch.QUALIFICATION or TypeMatch.TRAINING))
            .OrderByDescending(m => m.Team1Id == club.Id || m.Team2Id == club.Id).ThenByDescending(m => m.Date.Ticks).Take(count).Select(m => m.Id).ToList();
    }

    // The report before a match

    /// <param name="Defence">The share of rounds they win as CT.</param>
    private sealed record MapForm(int Won, int Lost, double Defence, double Attack);

    private static readonly MapForm[] Seven =
    {
        new(10, 4, 0.58, 0.53), new(9, 5, 0.55, 0.54), new(7, 5, 0.57, 0.48), new(6, 6, 0.51, 0.49), new(4, 5, 0.46, 0.50), new(3, 6, 0.48, 0.42), new(1, 5, 0.41, 0.39),
    };

    private static Sample PreMatch(string kind) => PreMatch(kind, unnoticed: false);

    private static Sample PreMatch(string kind, bool unnoticed)
    {
        const int roundsOnEachSide = 11;
        var pool = MapPractice.Pool;
        var forms = kind == "few" ? new[] { new MapForm(7, 3, 0.57, 0.52), new MapForm(4, 6, 0.45, 0.50) } : Seven;
        Check(pool.Count >= forms.Length, $"the pool has only {pool.Count} maps");
        var opponent = Rivals()[1];
        var byMap = new Il2CppSystem.Collections.Generic.Dictionary<MapType, MapOverviewStats>();
        for (var i = 0; i < forms.Length; i++)
        {
            var (form, stats) = (forms[i], new MapOverviewStats(pool[i]));
            stats.OverallStats.IncrementStat(ResultType.Win, form.Won);
            stats.OverallStats.IncrementStat(ResultType.Loss, form.Lost);
            Rounds(Side.CT, form.Defence);
            Rounds(Side.T, form.Attack);
            byMap[pool[i]] = stats;

            void Rounds(Side side, double share)
            {
                if (!stats._statsBySide.ContainsKey(side)) stats._statsBySide[side] = new WinLossTieStats();
                var played = (form.Won + form.Lost) * roundsOnEachSide;
                var won = (int)Math.Round(played * share);
                stats._statsBySide[side].IncrementStat(ResultType.Win, won);
                stats._statsBySide[side].IncrementStat(ResultType.Loss, played - won);
            }
        }
        var data = new MapStatsReportData
        {
            StatsByMap = byMap, OpponentTeamId = opponent.Id, OpponentNick = opponent.Nick, OpponentRank = opponent.PrevRank, OpponentRating = 1.06f, HiddenMaps = pool.Count - forms.Length,
        };
        if (kind == "full")
        {
            SetMap(data, nameof(MapStatsReportData.FPMap), pool[0]);
            SetMap(data, nameof(MapStatsReportData.FBMap), pool[6]);
            Same(pool[0], ReportEmails.FirstPick(data), "the first pick in the report");
            Same(pool[6], ReportEmails.FirstBan(data), "the first ban in the report");
        }
        else Check(ReportEmails.FirstPick(data) == null && ReportEmails.FirstBan(data) == null, "a report without a pick and a ban has one");

        var texts = CreatorDataEmails.Emails;
        var letter = AnalystEventEngine.ComposeReportTexts(texts.GreetingTo(Manager()), opponent.Nick, LinkFormatter.Format(opponent, LinkDisplayMode.Nick), LinkFormatter.Format(Manager(), LinkDisplayMode.FullName),
            Analyst().IsMale, kind == "full", texts.greeting_end);
        var email = Send(new MapStatsReportContent(data), letter.Item1, "", letter.Item2, letter.Item3, unnoticed: unnoticed);
        return new(email, opponent, kind == "full"
            ? new[] { "53%", "on 76 maps", "71%", "10–4", "17%", "1–5", $"7/{pool.Count}", texts.MapStatsReportFirstPickLabel, texts.MapStatsReportFirstBanLabel, texts.ScoutReportStrongest, texts.ScoutReportWeakest, "CT", "58%" }
            : new[] { "55%", "on 20 maps", "70%", "7–3", "40%", "4–6", $"2/{pool.Count}", texts.ScoutReportStrongest, texts.ScoutReportWeakest });
    }

    /// <summary>Where the game keeps it: whether there is a value comes first, and the value 4 bytes later.</summary>
    private static void SetMap(MapStatsReportData data, string field, MapType map)
    {
        var at = ReportEmails.Address(data, field);
        Marshal.WriteInt32(at + 4, (int)map);
        Marshal.WriteByte(at, 1);
    }

    private static IEnumerable<Wait> PreMatchLinks(Sample sample)
    {
        Click(sample.Club.Name, sample.Club.Nick);
        yield return TeamPage(sample.Club);
    }

    // The monthly report

    private static readonly (MapType Map, int Own, int Theirs)[][] Eight =
    {
        new[] { (MapType.Mirage, 13, 8), (MapType.Inferno, 13, 10) },
        new[] { (MapType.Nuke, 9, 13), (MapType.Ancient, 13, 7), (MapType.Mirage, 13, 11) },
        new[] { (MapType.Dust, 10, 13), (MapType.Nuke, 7, 13) },
        new[] { (MapType.Inferno, 13, 5), (MapType.Ancient, 13, 9) },
        new[] { (MapType.Mirage, 13, 6), (MapType.Dust, 11, 13), (MapType.Inferno, 16, 14) },
        new[] { (MapType.Overpass, 13, 9), (MapType.Nuke, 8, 13), (MapType.Ancient, 10, 13) },
        new[] { (MapType.Dust, 13, 11), (MapType.Mirage, 13, 4) },
        new[] { (MapType.Ancient, 13, 10), (MapType.Overpass, 6, 13), (MapType.Inferno, 13, 9) },
    };

    // For each round.
    private static readonly (double Kills, double Deaths, double Assists, int Damage)[] Squad =
    {
        (0.82, 0.62, 0.16, 88), (0.74, 0.64, 0.21, 80), (0.70, 0.66, 0.24, 76), (0.66, 0.67, 0.28, 73), (0.58, 0.69, 0.33, 66),
    };

    private static Sample Monthly(string kind)
    {
        var club = GlobalValues.DataTeam;
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var month = new DateTime(today.Year, today.Month, 1).AddMonths(-1);
        var played = kind == "few" ? Eight.Skip(1).Take(1).ToArray() : Eight;
        var clubs = Rivals();
        var events = Ratings.Tournaments(today.AddDays(-365), today.AddDays(365)).Where(t => !string.IsNullOrEmpty(t.LogoKey)).Take(2).ToList();
        Check(events.Count > 0, "the career has no tournament with a logo");
        var ids = RealMatches(played.Length);

        var matches = new Il2CppSystem.Collections.Generic.List<MonthlyReportMatch>();
        for (var i = 0; i < played.Length; i++)
        {
            var maps = new Il2CppSystem.Collections.Generic.List<MonthlyReportMap>();
            foreach (var (map, own, theirs) in played[i]) maps.Add(new MonthlyReportMap { Map = map, OwnScore = own, OpponentScore = theirs, Result = own > theirs ? ResultType.Win : ResultType.Loss });
            var (won, lost) = (played[i].Count(m => m.Own > m.Theirs), played[i].Count(m => m.Own < m.Theirs));
            var at = events[i * events.Count / played.Length];
            matches.Add(new MonthlyReportMatch
            {
                MatchId = i < ids.Count ? ids[i] : "", OpponentTeamId = clubs[i].Id, OpponentName = clubs[i].Name, OwnScore = won, OpponentScore = lost, Won = won > lost,
                Date = new(month.AddDays(2 + 3 * i).Ticks), TournamentId = at.Id, TournamentName = at.Name, TournamentLogoKey = at.LogoKey, Maps = maps,
            });
        }

        var members = club.GetMainSquadPlayers().Snapshot().OrderByDescending(NewsEmailTests.HasPhoto).Take(Squad.Length).ToList();
        Check(members.Count == Squad.Length, "the club has fewer than five players");
        var (mapCount, rounds) = (played.Sum(m => m.Length), played.Sum(m => m.Sum(s => s.Own + s.Theirs)));
        var players = new Il2CppSystem.Collections.Generic.List<MonthlyReportPlayer>();
        for (var i = 0; i < Squad.Length; i++)
        {
            var (kills, deaths, assists, damage) = Squad[i];
            players.Add(new MonthlyReportPlayer
            {
                PlayerId = members[i].Id, Nick = members[i].Nick, Maps = mapCount, Rounds = rounds, Kills = (int)Math.Round(rounds * kills), Deaths = (int)Math.Round(rounds * deaths),
                Assists = (int)Math.Round(rounds * assists), Damage = rounds * damage,
            });
        }

        var content = new MonthlyReportContent { TeamId = club.Id, Year = month.Year, Month = month.Month, Matches = matches, Players = players };
        var name = month.ToString("MMMM yyyy", Translations.Culture);
        var letter = AnalystEventEngine.ComposeMonthlyReportTexts(name, Analyst().IsMale, false);
        var email = Send(content, letter.Item1, CreatorDataEmails.Emails.GreetingLine(Manager(), LinkFormatter.Format(Manager(), LinkDisplayMode.FullName)), letter.Item2, "");
        var best = members[0];
        return new(email, club, kind == "few" ? new[] { "1–0", "in 1 match", "100%", "2–1", "2:1", "13:11", best.Nick, "88" } : new[] { "6–2", "in 8 matches", "75%", "13–7", "0:2", "16:14", best.Nick, "88" },
            best, kind == "few" ? "2:1" : "2:0");
    }

    private static IEnumerable<Wait> MonthlyLinks(Sample sample)
    {
        var popup = PopupCreator.Instance._matchDetailsPopup;
        Click(sample.Result);
        yield return Wait.Until(() => popup.gameObject.activeInHierarchy, "the match details after a click on a result", 10f);
        popup.Close();
        yield return Wait.Pause(0.5f);
        foreach (var wait in PlayerLink(sample)) yield return wait;
    }

    private static IEnumerable<Wait> PlayerLink(Sample sample)
    {
        Click(sample.Best!.Nick, LinkFormatter.DisplayName(sample.Best));
        yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == sample.Best.Id), "the player's page after a click on the nick", 10f);
    }

    // The transfer news

    private static Sample Digest(string kind)
    {
        // How many are paid, free and loans.
        var (paid, free, loans) = kind switch { "one" => (1, 0, 0), "week" => (40, 12, 8), _ => (5, 2, 1) };
        var count = paid + free + loans;
        var clubs = Rivals();
        // One of each club in turn, so that no player and no two clubs in a row are the same.
        var squads = clubs.Select(c => c.GetAllPlayers().Snapshot().Where(p => !p.Retired).ToList()).ToList();
        var moving = Enumerable.Range(0, squads.Max(s => s.Count)).SelectMany(at => Enumerable.Range(0, clubs.Count).Where(c => at < squads[c].Count).Select(c => (Player: squads[c][at], From: c)))
            .GroupBy(m => m.Player.Id).Select(g => g.First()).Take(count).ToList();
        Check(moving.Count == count, $"the best clubs have only {moving.Count} players");
        // The most expensive one is at the top, where a photo matters.
        var star = Math.Max(0, moving.FindIndex(m => NewsEmailTests.HasPhoto(m.Player)));
        (moving[0], moving[star]) = (moving[star], moving[0]);

        var (today, deals) = (GlobalValues.CurrentDate, new Il2CppSystem.Collections.Generic.List<ContractOffer>());
        long total = 0;
        for (var i = 0; i < count; i++)
        {
            var (player, from) = moving[i];
            var fee = i < paid ? (int)Math.Round(1_400_000 * Math.Pow(0.9, i) / 5000) * 5000 : 0;
            var isLoan = i >= paid + free;
            var to = clubs[(from + 1 + i % (clubs.Count - 1)) % clubs.Count];
            deals.Add(new ContractOffer(today, 12 + 6 * (i % 4), player, to.Id, 4000 + 500 * (i % 9), fee, isLoan ? TypeContract.LOAN : TypeContract.FULLTIME, isLoan ? 6 : 0) { TeamOutput = clubs[from].Id });
            total += fee;
        }
        // An email only keeps the ids and looks the deals up here.
        foreach (var deal in deals.Snapshot()) DataOffers.ContractTransfers.Add(deal);

        var texts = CreatorDataEmails.Emails;
        var email = Send(new TransferNewsContent(deals), texts.TransferNewsTitle, "", texts.TransferNewsSubtitle, "", EmailAuthorFactory.CreateNews());
        Same(count, email.Content.Cast<TransferNewsContent>().OffersData.Count, "deals in the email");
        var expected = new List<string> { texts.TransferNewsRecord, EmailTransferNewsView.Money(deals[0].TransferPrice) };
        if (kind != "one")
            expected.AddRange(new[] { $"{count}", $"{paid}", $"{free}", $"{loans}", EmailTransferNewsView.Money(total), texts.TransferNewsOtherDeals, texts.TransferNewsTopSpender, texts.TransferNewsTopEarner });
        var receiver = DataTeams.Get(deals[0].TeamInput);
        // Three are above the list, and the loans are its end.
        return kind == "week"
            ? new(email, receiver, expected, moving[0].Player, ShowAll: string.Format(texts.TransferNewsShowAll, $"{count - 3}"), Later: LinkFormatter.DisplayName(moving[^1].Player))
            : new(email, receiver, expected, moving[0].Player);
    }

    // The reputation changes

    private static Sample Reputation(string kind)
    {
        // The badges they have now, of those who rose, and the ones they had, of those who fell.
        var (rose, fell, mine) = kind switch
        {
            "small" => (new[] { 4 }, new[] { 3 }, new[] { 4 }),
            "none" => (new[] { 8, 7, 6, 6, 5, 4 }, new[] { 7, 5, 4 }, Array.Empty<int>()),
            _ => (new[] { 9, 8, 8, 7, 7, 7, 6, 6, 6, 6, 5, 5, 5, 5, 4, 4, 4, 3 }, new[] { 8, 7, 6, 6, 5, 4, 3 }, new[] { 7, 6, 5, 4 }),
        };
        var clubs = Rivals();
        var others = clubs.SelectMany(c => c.GetMainSquadPlayers().Snapshot().Select(p => (Player: p, Club: c))).GroupBy(p => p.Player.Id).Select(g => g.First()).Take(rose.Length + fell.Length).ToList();
        Check(others.Count == rose.Length + fell.Length, $"the best clubs have only {others.Count} players");
        var star = Math.Max(0, others.FindIndex(p => NewsEmailTests.HasPhoto(p.Player)));
        (others[0], others[star]) = (others[star], others[0]);
        var club = GlobalValues.DataTeam;
        var own = club.GetMainSquadPlayers().Snapshot().OrderByDescending(NewsEmailTests.HasPhoto).Take(mine.Length).ToList();
        Check(own.Count == mine.Length, $"the club has only {own.Count} players");

        var changes = new List<ReputationChange>();
        for (var i = 0; i < rose.Length; i++) changes.Add(Change(others[i].Player, others[i].Club, rose[i] - 1, rose[i], false));
        for (var i = 0; i < fell.Length; i++) changes.Add(Change(others[rose.Length + i].Player, others[rose.Length + i].Club, fell[i], fell[i] - 1, false));
        // The last of the user's players fell, unless there is only one.
        for (var i = 0; i < mine.Length; i++) changes.Add(i > 0 && i == mine.Length - 1 ? Change(own[i], club, mine[i], mine[i] - 1, true) : Change(own[i], club, mine[i] - 1, mine[i], true));

        var month = new DateTime(GlobalValues.CurrentDate.Ticks).AddMonths(-1);
        var sorted = new Il2CppSystem.Collections.Generic.List<ReputationChange>();
        foreach (var change in changes.OrderByDescending(c => Math.Max((int)c.From, (int)c.To))) sorted.Add(change);
        var content = new ReputationChangesContent { Year = month.Year, Month = month.Month, TeamId = club.Id, Changes = sorted };
        var name = ReputationLetter.MonthLabel(month.Year, month.Month);
        var email = Send(content, Text("Subject"), "", Text("Body"), "", EmailAuthorFactory.CreateNews());

        var (up, down) = (rose.Length + mine.Length - (mine.Length > 1 ? 1 : 0), fell.Length + (mine.Length > 1 ? 1 : 0));
        var expected = new List<string> { Text("Eyebrow"), name, $"{up}", $"{down}", Text("Rose"), Text("Fell"), ReputationTierExtensions.GetLocalizedName((ReputationTier)rose[0]) };
        if (kind != "small") expected.Add(Text("Headline"));
        if (mine.Length > 0) expected.Add(Text("YourClub"));
        expected.AddRange(own.Select(p => p.Nick));
        return kind == "normal"
            ? new(email, others[0].Club, expected, others[0].Player, ShowAll: Text("ShowAll").Replace("{count}", $"{rose.Length}"), Later: others[rose.Length - 1].Player.Nick)
            : new(email, others[0].Club, expected, others[0].Player);

        string Text(string key) => EmailTexts.Get($"ReputationMonthly_{key}").Replace("{month}", name);

        static ReputationChange Change(DataPlayer player, DataTeam club, int from, int to, bool isOwn) => new()
        {
            PlayerId = player.Id, Nick = player.Nick, Country = player.Country, TeamId = club.Id, TeamName = club.Name, From = (ReputationTier)from, To = (ReputationTier)to, Own = isOwn,
        };
    }

    // The finance report

    /// <summary>The report only has sums, and the game looks up the operations in the club's books. So those are replaced too, until the career is loaded again.</summary>
    private static Sample Finance(string kind)
    {
        const int wages = 240; // Five players over four years.
        var (club, texts) = (GlobalValues.DataTeam, CreatorDataEmails.Emails);
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var month = new DateTime(today.Year, today.Month, 1).AddMonths(-1);
        var (from, to) = kind == "all" ? (today.AddYears(-4), today) : (month, month.AddMonths(1).AddDays(-1));
        var own = club.GetMainSquadPlayers().Snapshot().Take(5).Select(p => LinkFormatter.Format(p, LinkDisplayMode.Nick)).ToList();
        Check(own.Count == 5, "the club has fewer than five players");
        var rivals = Rivals().Select(c => (Club: LinkFormatter.Format(c, LinkDisplayMode.Nick), Player: LinkFormatter.Format(c.GetMainSquadPlayers().Snapshot().First(), LinkDisplayMode.Nick))).ToList();
        var events = Ratings.Tournaments(today.AddDays(-365), today.AddDays(365)).Take(3).Select(t => LinkFormatter.Format(t)).ToList();
        Check(events.Count > 0, "the career has no tournaments");
        string At(int i) => events[i % events.Count];

        var books = new Il2CppSystem.Collections.Generic.List<DataTransaction>();
        var report = new DataFinanceReport();
        var (income, expenses) = (0, 0);
        switch (kind)
        {
            case "loss":
                Add(FinanceType.SPONSOR, 120_000, "Monthly payment from the main sponsor", "Monthly payment from the second sponsor");
                Add(FinanceType.TOURNAMENT, 60_000, $"Prize money from {At(0)}");
                Add(FinanceType.WAGE, -240_000, own.Select(p => $"Wages of {p}").ToArray());
                Add(FinanceType.HOTEL, -75_000, $"Hotel for {At(0)}", $"Hotel for {At(1)}, two nights");
                Add(FinanceType.CONTRACT, -45_000, "Ended contract of a coach");
                break;
            case "all":
                Add(FinanceType.SPONSOR, 5_400_000, Enumerable.Range(1, 40).Select(i => $"Payment {41 - i} from the main sponsor").ToArray());
                Add(FinanceType.TOURNAMENT, 3_200_000, Enumerable.Range(0, 14).Select(i => $"Prize money from {At(i)}").ToArray());
                Add(FinanceType.TRANSFER, 2_400_000, Enumerable.Range(0, 3).Select(i => $"{rivals[i].Player} to {rivals[i + 1].Club}").ToArray());
                Add(FinanceType.WAGE, -4_200_000, Enumerable.Range(0, wages).Select(i => i == 0 ? $"Newest wages of {own[0]}" : i == wages - 1 ? $"First wages of {own[4]}" : $"Wages of {own[i % 5]}").ToArray());
                Add(FinanceType.TRANSFER, -2_600_000, Enumerable.Range(4, 4).Select(i => $"{rivals[i].Player} from {rivals[i].Club}").ToArray());
                Add(FinanceType.HOTEL, -640_000, Enumerable.Range(0, 22).Select(i => $"Hotel for {At(i)}").ToArray());
                Add(FinanceType.SHOP, -520_000, Enumerable.Range(1, 9).Select(i => $"New equipment, order {10 - i}").ToArray());
                Add(FinanceType.ATTEND, -410_000, Enumerable.Range(0, 6).Select(i => $"Entry for {At(i)}").ToArray());
                Add(FinanceType.TICKETS, -330_000, Enumerable.Range(0, 22).Select(i => $"Flights to {At(i)}").ToArray());
                Add(FinanceType.LOAN, -260_000, $"Loan of {rivals[0].Player}", $"Loan of {rivals[1].Player}");
                Add(FinanceType.CONTRACT, -190_000, "Ended contract of a coach", "Ended contract of an analyst");
                Add(FinanceType.ACADEMY_TRANSFER, -120_000, "Money for the academy", "Money for the academy");
                Add(FinanceType.LAWSUIT, -60_000, "Settlement of a lawsuit");
                Add(FinanceType.CREDIT, -35_000, "Interest on the credit");
                break;
            default:
                Add(FinanceType.SPONSOR, 480_000, "Monthly payment from the main sponsor", "Monthly payment from the second sponsor");
                Add(FinanceType.TOURNAMENT, 300_000, $"Prize money from {At(0)}", $"Prize money from {At(1)}");
                Add(FinanceType.TRANSFER, 150_000, $"{rivals[0].Player} to {rivals[1].Club}");
                Add(FinanceType.STICKERS, 70_000, "Share of the sticker sales");
                Add(FinanceType.WAGE, -380_000, own.Select(p => $"Wages of {p}").ToArray());
                Add(FinanceType.ATTEND, -150_000, $"Entry for {At(1)}");
                Add(FinanceType.SHOP, -90_000, "New computers", "New chairs", "New headsets");
                Add(FinanceType.HOTEL, -60_000, $"Hotel for {At(0)}", $"Hotel for {At(1)}");
                Add(FinanceType.TICKETS, -40_000, $"Flights to {At(0)}", $"Flights to {At(1)}");
                Add(FinanceType.CONTRACT, -30_000, "Ended contract of a coach");
                break;
        }
        report.SetPeriod(new(kind == "all" ? 0L : from.Ticks), new(to.Ticks));
        var numbers = FinanceReportDigest.Build(report, books.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataTransaction>>());
        Check(numbers.DetailMatchesTotals, "the operations don't add up to the report");
        Same(kind == "all", numbers.AllTime, "whether the report is about all time");
        DataFinances.Transactions = books;

        var sender = DataStaffs.GetMyStaffByRole(StaffRole.CFO) ?? Analyst();
        var email = Send(new FinanceReportContent(report), texts.FinanceReportEyebrow, texts.GreetingLine(Manager(), LinkFormatter.Format(Manager(), LinkDisplayMode.FullName)),
            "Here is the report on our finances.", "", EmailAuthorFactory.Create(sender));

        var expected = new List<string>
        {
            texts.FinanceReportEyebrow, texts.FinanceReportNet, Signed(income - expenses), EmailFinanceReportView.Money(income), EmailFinanceReportView.Money(expenses), $"{books.Count}",
            texts.FinanceReportIncomeStructure, texts.FinanceReportExpenseStructure, Name(FinanceType.SPONSOR), Name(FinanceType.WAGE), texts.FinanceReportDetailHint,
            texts.FinanceReportDynamics, texts.FinanceReportWallets, texts.FinanceReportBiggestIncome, texts.FinanceReportBiggestExpense,
        };
        // The margin, and then the shares of large incomes and expenses with how many operations they were.
        expected.AddRange(kind switch { "loss" => new[] { "−100%", "67% · 2", "21% · 2" }, "all" => new[] { "15%", "49% · 40", "45% · 240" }, _ => new[] { "25%", "48% · 2", "51% · 5" } });
        var clicks = kind switch
        {
            // A second click on the step closes it.
            "loss" => new[] { (Name(FinanceType.HOTEL), 0, Plain($"Hotel for {At(1)}, two nights")), (Name(FinanceType.HOTEL), 0, texts.FinanceReportDetailHint) },
            "all" => new[]
            {
                (Name(FinanceType.WAGE), 0, Plain($"Newest wages of {own[0]}")),
                (string.Format(texts.FinanceReportShowAll, $"{wages}"), 0, Plain($"First wages of {own[4]}")),
                // There are transfers on both sides, so it says what is left of them.
                (Name(FinanceType.TRANSFER), 0, $"{texts.FinanceReportNet} {Signed(-200_000)}"),
                // The small ones share a step, and each opens in place of their list.
                ("Other", 0, Name(FinanceType.LAWSUIT)),
                (Name(FinanceType.ACADEMY_TRANSFER), 0, "Money for the academy"),
                ("Other", 0, Name(FinanceType.LAWSUIT)),
                (Name(FinanceType.LAWSUIT), 0, "Settlement of a lawsuit"),
                ("Other", 0, Name(FinanceType.CREDIT)),
                // The game calls this one "Academy", like another. It is the smallest, so it is below any with the same name.
                (Name(FinanceType.CREDIT), new[] { FinanceType.LOAN, FinanceType.CONTRACT, FinanceType.ACADEMY_TRANSFER, FinanceType.LAWSUIT }.Count(t => Name(t) == Name(FinanceType.CREDIT)), "Interest on the credit"),
                (texts.FinanceReportHide, 0, texts.FinanceReportDetailHint),
            },
            _ => new[] { (Name(FinanceType.SHOP), 0, "New headsets"), (texts.FinanceReportHide, 0, texts.FinanceReportDetailHint) },
        };
        return new(email, club, expected, Clicks: clicks);

        string Name(FinanceType type) => texts.GetFinanceTypeName(type);
        static string Signed(int amount) => (amount > 0 ? "+" : "−") + EmailFinanceReportView.Money(Math.Abs(amount));
        static string Plain(string text) => System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");

        // One operation for each note, the newest and largest first. Together they are exactly the total.
        void Add(FinanceType type, int total, params string[] notes)
        {
            var weights = Enumerable.Range(0, notes.Length).Select(i => 1d - 0.6 * i / notes.Length).ToList();
            var amounts = weights.Select(w => (int)(total * w / weights.Sum() / 10) * 10).ToList();
            amounts[0] += total - amounts.Sum();
            for (var i = 0; i < notes.Length; i++)
            {
                var date = to.AddDays(-1 - (int)(((to - from).Days - 2L) * i / notes.Length));
                var budget = FinancesEventEngine.Instance.GetBudgetTypeByFinance(type);
                books.Add(new DataTransaction(amounts[i], type, budget, notes[i], books) { Date = new(date.Ticks) });
                report.AddTransaction(type, amounts[i]);
            }
            if (total > 0) income += total;
            else expenses -= total;
        }
    }

    private static IEnumerable<Wait> ClubLink(Sample sample)
    {
        Click(sample.Club.Name, sample.Club.Nick);
        yield return TeamPage(sample.Club);
    }

    // The sticker money

    private static readonly (ViewershipStage Stage, TypeMatch Type, int Own, int Theirs, int Viewers)[] MajorRun =
    {
        (ViewershipStage.Stage2, TypeMatch.GROUP, 2, 0, 412_000), (ViewershipStage.Stage2, TypeMatch.GROUP, 2, 1, 536_000), (ViewershipStage.Stage3, TypeMatch.GROUP, 0, 2, 688_000),
        (ViewershipStage.Stage3, TypeMatch.GROUP, 2, 1, 754_000), (ViewershipStage.Quarter, TypeMatch.QUARTER, 2, 0, 1_120_000), (ViewershipStage.Semi, TypeMatch.SEMI_FINAL, 1, 2, 1_480_000),
    };

    /// <summary>The game writes the letters. The club itself gets neither money nor stickers.</summary>
    private static Sample Stickers(string kind)
    {
        var (club, texts, today) = (GlobalValues.DataTeam, CreatorDataEmails.Emails, new DateTime(GlobalValues.CurrentDate.Ticks).Date);
        var events = Ratings.Tournaments(today.AddDays(-365), today.AddDays(365)).Where(t => !string.IsNullOrEmpty(t.LogoKey)).OrderByDescending(t => t.Tier == TournamentType.Major).Take(3).ToList();
        Check(events.Count > 0, "the career has no tournament with a logo");
        if (kind == "revival")
        {
            var month = new StickerMonthResult { RevivalSource = new StickerPayout { TournamentId = events[0].Id, TournamentName = events[0].Name, TeamId = club.Id } };
            var older = events.Count > 1 ? events.Skip(1).ToList() : events;
            foreach (var at in older) month.Revived.Add(new StickerPayout { TournamentId = at.Id, TournamentName = at.Name, TeamId = club.Id, Amount = 90_000, Remaining = 24_000 });
            var letter = Sent(() => FinancesEventEngine.SendStickerRevivalLetter(month, club, texts));
            Check(letter.Content?.TryCast<StickerMoneyContent>() is { Payout: null }, "the game's email about older stickers has more than its letter now, so it could have a card");
            return new(letter, club, older.Select(t => t.Name).ToList(), IsLetter: true);
        }

        var (isFinal, clubs, ids) = (kind == "final", Rivals(), RealMatches(MajorRun.Length));
        var (major, viewers) = (events[0], MajorRun.Sum(m => (long)m.Viewers));
        var amount = (int)Math.Round(viewers * 0.05); // As in the game.
        var released = isFinal ? today.AddMonths(-11) : today;
        var matches = new Il2CppSystem.Collections.Generic.List<StickerPayoutMatch>();
        var left = amount;
        for (var i = 0; i < MajorRun.Length; i++)
        {
            var match = MajorRun[i];
            var part = i == MajorRun.Length - 1 ? left : (int)(amount * (double)match.Viewers / viewers);
            left -= part;
            matches.Add(new StickerPayoutMatch
            {
                MatchId = i < ids.Count ? ids[i] : "", Date = new(released.AddDays(2 * i - 20).Ticks), Stage = match.Stage, Type = match.Type, OpponentId = clubs[i].Id, OpponentName = clubs[i].Name,
                OwnScore = match.Own, OpponentScore = match.Theirs, ViewersTotal = match.Viewers, ViewersPeak = (int)(match.Viewers * 0.42), Amount = part,
            });
        }

        // The game's StickerMoney.Split wants a list of structs that hold texts. A mod can't fill one, and that most likely closed the whole game. So this divides
        // the money itself: 60% for the club's own sticker, and the rest by how well known the players are.
        var stickers = new Il2CppSystem.Collections.Generic.List<StickerShare>();
        var members = club.GetMainSquadPlayers().Snapshot().Take(5).ToList();
        var ofClub = (int)Math.Round(amount * 0.6);
        stickers.Add(StickerMoney.MakeShare("", "", 0, ofClub));
        var (forPlayers, fame) = (amount - ofClub, members.Sum(p => Math.Max(1d, p.PrRating)));
        var undivided = forPlayers;
        foreach (var player in members)
        {
            var sum = player.Id == members[^1].Id ? undivided : (int)(forPlayers * Math.Max(1d, player.PrRating) / fame);
            undivided -= sum;
            stickers.Add(StickerMoney.MakeShare(player.Id, player.Nick, player.PrRating, sum));
        }

        // 55% in the first month, then a quarter of the rest every month, and half of what is left at the end.
        var (months, rest) = (new Il2CppSystem.Collections.Generic.List<StickerMonth>(), amount);
        var paid = Pay(0, 0.55, false);
        if (isFinal)
        {
            for (var i = 1; i <= 10; i++) Pay(i, 0.25, false);
            paid = Pay(11, 0.5, true);
        }
        var payout = new StickerPayout
        {
            TournamentId = major.Id, TournamentName = major.Name, TeamId = club.Id, PaidDate = new(released.Ticks), StageReached = ViewershipStage.Semi, TotalViewers = viewers, Amount = amount,
            Matches = matches, Stickers = stickers, Remaining = rest, History = months, Withdrawn = isFinal,
        };
        var email = Sent(() => FinancesEventEngine.SendStickerLetter(isFinal ? StickerLetterReason.FinalSale : StickerLetterReason.Launch, payout, paid, club, texts));

        var shares = stickers.Snapshot();
        var own = shares.Single(s => s.IsTeamSticker);
        Same(members.Count, shares.Count - 1, "autographs");
        var expected = new List<string>
        {
            major.Name, texts.StickerMoneyLifetime, Money(amount), Money(paid), ViewersFormat.Abbreviate(viewers), $"{MajorRun.Length}", texts.StickerMoneyTeamSticker, texts.StickerMoneyAutograph,
            texts.StickerPaper, texts.StickerGlitter, texts.StickerHolo, texts.StickerGold, Money(own.Paper), Money(own.Glitter), Money(own.Holo), Money(own.Gold), texts.StickerMoneyMatchesTitle,
            isFinal ? "From the final sale" : "In the first month",
        };
        expected.AddRange(shares.Where(s => !s.IsTeamSticker).SelectMany(s => new[] { s.Nick, Money(s.Amount) }));
        expected.AddRange(matches.Snapshot().SelectMany(m => new[] { EmailStickerMoneyView.StageName(m, texts), Money(m.Amount), ViewersFormat.Abbreviate(m.ViewersTotal), ViewersFormat.Abbreviate(m.ViewersPeak) }));
        if (isFinal) expected.AddRange(new[] { "Earned in total", Money(payout.Earned) });
        return new(email, club, expected, members[0], "2:0");

        static string Money(int sum) => EmailStickerMoneyView.Money(sum);

        int Pay(int month, double share, bool final)
        {
            var sum = (int)(rest * share);
            rest -= sum;
            months.Add(new StickerMonth { Date = new(released.AddMonths(month).Ticks), Amount = sum, FinalSale = final });
            return sum;
        }
    }

    private static IEnumerable<Wait> StickerLinks(Sample sample)
    {
        const float size = 150f; // As in the game's own view.
        var stickers = Card().GetComponentsInChildren<StickerView>();
        Same(4 + sample.Email.Content.Cast<StickerMoneyContent>().Payout.Stickers.Count - 1, stickers.Length, "stickers on the card");
        var canvas = Card().GetComponentInParent<Canvas>().rootCanvas.transform.lossyScale.x;
        foreach (var sticker in stickers)
        {
            var box = sticker.GetComponent<RectTransform>();
            var shown = box.rect.width * box.lossyScale.x / canvas;
            Check(Mathf.Abs(shown - size) < 1f, $"a sticker is {shown:0.0} wide, not {size}");
        }
        yield return Wait.Until(() => stickers.All(s => !s.IsPending), "the pictures of the stickers", 20f);

        // The second one, so that it isn't simply the first of the list.
        Check(stickers.All(s => s.Clicked != null), "a click on a sticker does nothing");
        stickers[1].Clicked.Invoke();
        yield return Wait.Until(() => StickerZoomWindow.IsOpen, "the large sticker after a click", 5f);
        // Its list holds structs with texts, so this doesn't look into it.
        Same(1, StickerZoomWindow._index, "which sticker is large");
        StickerZoomWindow.Hide();
        yield return Wait.Until(() => !StickerZoomWindow.IsOpen, "the large sticker to close", 5f);
        foreach (var wait in MonthlyLinks(sample)) yield return wait;
    }

    // The new club ratings

    /// <summary>
    /// A ranking in which every club has exactly what the game's old and new rules give its place. The game makes this email from a list of
    /// structs that hold a text, which a mod can't fill, so the content is made here with the same groups and places.
    /// </summary>
    private static Sample ClubRating(string kind)
    {
        const int clubs = 240, place = 47;
        var club = GlobalValues.DataTeam;
        var bands = new Il2CppSystem.Collections.Generic.List<ClubRatingBand>();
        // The last group is open, which the game writes as 0.
        foreach (var (first, last) in new[] { (1, 10), (11, 32), (33, 50), (51, 100), (101, 200), (201, 0) })
        {
            var places = Enumerable.Range(first, (last == 0 ? clubs : last) - first + 1).ToList();
            bands.Add(new ClubRatingBand { FromPlace = first, ToPlace = last, Clubs = places.Count, AverageBefore = places.Average(p => Old(p)), AverageAfter = places.Average(p => New(p)) });
        }
        var curve = new Il2CppSystem.Collections.Generic.List<ClubRatingCurvePoint>();
        foreach (var at in ClubRatingRecalcSnapshot.CurvePlaces(clubs, place).Snapshot()) curve.Add(new ClubRatingCurvePoint { Place = at, Old = Old(at), New = New(at) });
        var content = new ClubRatingRecalcContent
        {
            TeamId = club.Id, TeamName = club.Name, Place = place, TotalTeams = clubs, Before = kind == "same" ? New(place) : Old(place), After = New(place), Bands = bands, Curve = curve,
        };
        Same(kind == "same", content.Unchanged, "whether the rating is unchanged");
        var letter = $"{Text("Body")}\n\n{Text(kind == "same" ? "LineUnchanged" : "Line")}".Replace("{team}", LinkFormatter.Format(club, LinkDisplayMode.Name))
            .Replace("{before}", ClubRatingRecalcContent.Format(content.Before)).Replace("{after}", ClubRatingRecalcContent.Format(content.After)).Replace("{value}", ClubRatingRecalcContent.Format(content.After));
        var email = Send(content, Text("Subject"), "", letter, "", EmailAuthorFactory.CreateNews());
        var expected = new List<string>
        {
            Text("Eyebrow"), Text("Place"), $"#{place}", Text("After"), ClubRatingRecalcContent.Format(content.After), Text("BandsTitle"), Text("CurveTitle"), Text("OldRules"), Text("NewRules"), Text("PlaceAxis"), $"{place}",
        };
        expected.AddRange(kind == "same" ? new[] { Text("Unchanged") } : new[] { Text("Before"), ClubRatingRecalcContent.Format(content.Before) });
        foreach (var band in content.Bands.Snapshot().Where(b => b.Clubs > 0)) expected.AddRange(new[] { band.Label, ClubRatingRecalcContent.Format(band.AverageBefore), ClubRatingRecalcContent.Format(band.AverageAfter) });
        return new(email, club, expected);

        static float Old(int at) => TeamRatingDrift.ShareTarget(at, clubs);
        static float New(int at) => TeamRatingDrift.ComputeTarget(at, clubs);
        static string Text(string key) => EmailTexts.Get($"ClubRatingRecalc_{key}");
    }
}
