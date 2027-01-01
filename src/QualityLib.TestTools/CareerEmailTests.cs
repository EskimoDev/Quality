using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The email about a career on a player's last day. The game retires the players itself, and the numbers are compared with its own tournaments.</summary>
internal static class CareerEmailTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.BuiltIn("career email: one on the last day, also after loading", Mod, LastDay, fresh: true);
        Tests.BuiltIn("career email: the choices", Mod, Choices, fresh: true);
        Tests.BuiltIn("career email: three big names a month", Mod, BigNames, fresh: true);
        Tests.BuiltIn("career email: a free agent without a trophy", Mod, FreeAgent, fresh: true);
        Tests.BuiltIn("career email: the numbers", Mod, Numbers, fresh: true);
        Tests.BuiltIn("career email: no second one", Mod, Again, fresh: true);
        Tests.BuiltIn("career email: only in an academy that has closed", Mod, ClosedAcademy, fresh: true);
        Tests.BuiltIn("career email: no season for a club without a map there", Mod, NoSeason, fresh: true);
        Tests.BuiltIn("career email: a year that can't be read", Mod, MissingYear, fresh: true);
        Tests.BuiltIn("career email: a top 20 place announced later", Mod, LateTop20, fresh: true);
        Tests.BuiltIn("career email: the card", Mod, Cards);
        Tests.BuiltIn("career email: the card beside other emails", Mod, () => TopPlayerEmailTests.RealTop(BesideOthers), fresh: true);
        TestCommands.Register("careeremail", "careeremail <best|club|normal|short|full|legend|count>: retires a fitting player and opens the email about their career, so don't save afterwards. full and legend show careers made by hand and retire nobody. With count, it says how many players of 29 and older are big names.", Show);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    /// <summary>The emails with a card about this player, and what the card was given.</summary>
    internal static List<(DataEmail Email, JsonElement Career)> About(DataPlayer player) => DataEmails.Emails.Snapshot()
        .Select(e => (Email: e, Card: LibraryData.Now.EmailCards.GetValueOrDefault($"{e.Date.Ticks} {e.Subject}")))
        .Where(e => e.Card is { ModId: Mod, Name: "career" }).Select(e => (e.Email, Career: JsonDocument.Parse(e.Card!.Data).RootElement))
        .Where(e => e.Career.GetProperty("Player").GetString() == player.Id).ToList();

    private static int Number(JsonElement part, string name) => part.TryGetProperty(name, out var value) ? value.GetInt32() : 0;

    private static bool IsFree(DataPlayer player) => string.IsNullOrEmpty(player.TeamId);

    /// <summary>In the way the game does it: when the contract ends, or at once without one.</summary>
    internal static void Retire(DataPlayer player)
    {
        player.WillRetire = true;
        if (IsFree(player)) RetirementRoll.ForceRetire(player);
        else ContractEngine.Instance.EndContract(player, false, DepartureReason.ContractExpired);
        Check(player.Retired, $"the game didn't retire {player.Nick}");
    }

    /// <summary>Lets the events arrive and past years be read, and then tells the mods that the day is over.</summary>
    internal static IEnumerable<Wait> EndDay()
    {
        yield return Wait.Pause(0.2f);
        yield return Read();
        DayAdvance.HasBegun();
    }

    private static Wait Read() => Wait.Until(() =>
    {
        _ = Seasons.Years;
        Statistics.In(new(new(Statistics.FirstYear, 1, 1), Today));
        return Seasons.AllRead && !Statistics.IsReading;
    }, "past years to be read", 60f);

    internal static List<DataPlayer> Mine()
    {
        var five = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().Select(p => p.Id).ToHashSet();
        return GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => !p.Retired && p.Contract is { IsContract: true } && !ContractEngine.IsOnLoan(p)).OrderBy(p => five.Contains(p.Id)).ToList();
    }

    /// <summary>Players of other clubs that nobody would get an email about. Young, so that they don't retire when they are released.</summary>
    private static Queue<DataPlayer> Unknowns() => new(Experiments.Players().Where(p => !p.Retired && p.Age < 24 && !ContractEngine.IsOnLoan(p) && PlayerStatsDatabase.Get(p.Id) != null
        && Honours.Of(p.Id).Count == 0 && !DataSavedUsers.IsSaved(p) && !p.Contract.History.Snapshot().Any(o => DataTeam.IsOwnedByUser(o.TeamInput) || DataTeam.IsOwnedByUser(o.TeamOutput))));

    private static void WinMajors(DataPlayer player, int majors)
    {
        for (var i = 0; i < majors; i++)
            PlayerStatsDatabase.Get(player.Id)._careerHonours.Add(new CareerHonour { TournamentId = $"test{i}", TournamentName = $"Test Major {i}", LogoKey = "", Year = Seasons.ThisYear, Tier = TournamentType.Major, Place = 1 });
    }

    private static void Release(DataPlayer player, DateTime day) => RosterTests.On(day, () =>
    {
        ContractEngine.Instance.EndContract(player, false, DepartureReason.ReleasedByClub);
        Check(IsFree(player) && !player.Retired, "the game didn't release the player");
    });

    private static IEnumerable<Wait> LastDay()
    {
        var player = Mine().First();
        player.WillRetire = true;
        player.IsEarlyRetirement = false;
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(1);
        yield return Read();
        // The contract waits for a tournament the club is in.
        for (var day = 0; day < 40 && !player.Retired; day++)
        {
            Same(0, About(player).Count, "emails before the last day");
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        }
        Check(player.Retired, "the player didn't retire in 40 days");
        var (email, career) = About(player) is { Count: 1 } sent ? sent[0] : throw new TestFailed($"{About(player).Count} emails on the last day");
        Same(Today, new DateTime(email.Date.Ticks).Date, "the day of the email");
        Same(Today, career.GetProperty("LastDay").GetDateTime(), "the last day on the card");
        Check(!email.IsActive && email.Content == null, "the email holds up the day or has something of the game's in it");
        Same("careers@emtv.gg", email.Author.Address, "the sender's address");
        foreach (var text in new[] { player.Nick, Emails.Link(GlobalValues.DataTeam), $"at the age of {player.Age}" }) Check(email.Body.Contains(text), $"the letter has no \"{text}\": {email.Body}");

        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(player).Count, "emails a day later");
        var (id, slot) = (player.Id, SlotController.CurrentSlot);
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        foreach (var wait in EndDay()) yield return wait;
        player = DataPlayers.Get(id);
        Same(1, About(player).Count, "emails after loading");
        foreach (var wait in MvpEmailTests.Open(About(player)[0].Email)) yield return wait;
        GamePages.Open("home");
    }

    private static IEnumerable<Wait> Choices()
    {
        foreach (var wait in SomeDays()) yield return wait;
        var others = Unknowns();
        foreach (var (choice, expected) in new[] { ("Never", ""), ("Mine", "mine, before"), ("Big", "mine, before, saved, big") })
        {
            Set(Mod, "CareerEmails", choice);
            var players = new[] { ("mine", Mine().First()), ("before", others.Dequeue()), ("saved", others.Dequeue()), ("big", others.Dequeue()), ("other", others.Dequeue()) };
            var (before, saved, big) = (players[1].Item2, players[2].Item2, players[3].Item2);
            RosterTests.On(Today.AddDays(-3), () => RosterTests.Sign(before, GlobalValues.DataTeam));
            Release(before, Today.AddDays(-1));
            DataSavedUsers.Toggle(saved);
            WinMajors(big, 1);

            foreach (var (_, player) in players) Retire(player);
            foreach (var wait in EndDay()) yield return wait;
            Same(expected, string.Join(", ", players.Where(p => About(p.Item2).Count == 1).Select(p => p.Item1)), $"players with an email for {choice}");
        }
    }

    private static IEnumerable<Wait> BigNames()
    {
        var players = Unknowns().Take(5).ToList();
        Same(5, players.Count, "players without a title");
        for (var i = 0; i < players.Count; i++) WinMajors(players[i], i + 1);
        foreach (var player in players) Retire(player);
        foreach (var wait in EndDay()) yield return wait;
        foreach (var wait in EndDay()) yield return wait;
        Same("3, 4, 5", string.Join(", ", players.Select((p, i) => (Majors: i + 1, About(p).Count)).Where(p => p.Count == 1).Select(p => p.Majors)), "Majors of the players with an email");

        // The user's own players come in any case.
        var mine = Mine().First();
        Retire(mine);
        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(mine).Count, "emails about a player of the club in a full month");
    }

    private static IEnumerable<Wait> FreeAgent()
    {
        foreach (var wait in SomeDays()) yield return wait;
        var player = Unknowns().Dequeue();
        var club = DataTeams.Get(player.TeamId);
        Release(player, Today.AddDays(-3));
        DataSavedUsers.Toggle(player);
        Retire(player);
        foreach (var wait in EndDay()) yield return wait;
        var (email, career) = About(player).Single();
        Check(career.GetProperty("WasFree").GetBoolean(), "the card doesn't say that they had no club");
        Same(club.Id, career.GetProperty("LastClub").GetString(), "the last club");
        Same(0, career.GetProperty("Wins").GetArrayLength(), "titles and awards");
        Check(email.Body.Contains("last club") && email.Body.Contains(Emails.Link(club)), $"the letter doesn't name the last club: {email.Body}");
        foreach (var text in new[] { "troph", "Major", "MVP" }) Check(!email.Body.Contains(text), $"the letter has \"{text}\" for someone who won nothing: {email.Body}");
        foreach (var wait in MvpEmailTests.Open(email)) yield return wait;
        GamePages.Open("home");
    }

    /// <summary>Two players with maps, one of them the user's if there is one. Every year is added up again from the game's own tournaments.</summary>
    private static IEnumerable<Wait> Numbers()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        yield return Read();
        var players = new[] { Mine(), Experiments.Players().Where(p => !p.Retired && !ContractEngine.IsOnLoan(p)).ToList() }
            .Select(some => some.OrderByDescending(p => Seasons.Of(p.Id).Sum(s => s.All.Maps)).First()).Where(p => Seasons.Of(p.Id).Count > 0).ToList();
        Check(players.Count > 0, "nobody has played a map");
        foreach (var player in players)
        {
            if (!DataSavedUsers.IsSaved(player)) DataSavedUsers.Toggle(player);
            Retire(player);
        }
        foreach (var wait in EndDay()) yield return wait;

        foreach (var player in players)
        {
            var (email, career) = About(player).Single();
            var (own, total, home, heads, won, homeYears) = (new Dictionary<int, PlayerStats>(), default(PlayerStats), 0, 0, 0, new HashSet<int>());
            for (var year = Statistics.FirstYear; year <= Today.Year; year++)
                foreach (var tournament in DataTournaments.GetByDateRange(new(new DateTime(year, 1, 1).Ticks), new(new DateTime(year + 1, 1, 1).AddTicks(-1).Ticks), null).Snapshot())
                {
                    if (tournament.DateEnd.Year != year || !tournament.PlayersStats.TryGetValue(player.Id, out var part) || part?.Stats is not { MapPlayed: > 0 } stats) continue;
                    var line = PlayerStats.Of(stats, player.Id);
                    (own[year], total, heads) = (own.GetValueOrDefault(year) + line, total + line, heads + stats.Headshots);
                    won += stats.GetOverallResults(ResultType.Win);
                    if (!DataTeam.IsOwnedByUser(part.TeamId)) continue;
                    home += stats.MapPlayed;
                    homeYears.Add(year);
                }

            var numbers = career.GetProperty("Numbers");
            Same((total.Maps, won, total.Kills, total.Deaths, total.ClutchesWon, heads), (Number(numbers, "Maps"), Number(numbers, "MapsWon"), Number(numbers, "Kills"), Number(numbers, "Deaths"), Number(numbers, "ClutchesWon"), Number(numbers, "Headshots")),
                $"maps, maps won, kills, deaths, clutches and headshots of {player.Nick}");
            Check(Math.Abs(total.Rating - numbers.GetProperty("Rating").GetDouble()) < 0.011, $"the rating of {player.Nick} should be {total.Rating:0.000}");
            var rows = career.GetProperty("Seasons").EnumerateArray().ToList();
            Same(string.Join(", ", own.OrderBy(y => y.Key).Select(y => $"{y.Key} {y.Value.Maps}")), string.Join(", ", rows.Where(r => Number(r, "Maps") > 0).Select(r => $"{Number(r, "Year")} {Number(r, "Maps")}")), $"seasons of {player.Nick}");
            Same(Number(numbers, "Maps"), rows.Sum(r => Number(r, "Maps")), "maps in all seasons together");
            Same((home, homeYears.Count), career.TryGetProperty("Home", out var club) ? (Number(club, "Maps"), Number(club, "Seasons")) : (0, 0), $"maps and seasons of {player.Nick} for the user's club");

            var game = PlayerStatsDatabase.Get(player.Id);
            var titles = game._careerHonours.Snapshot().Count(h => h.Place == 1 && Honours.Counts(h.Tier));
            Same(titles, career.GetProperty("Wins").EnumerateArray().Count(w => Number(w, "Place") == 1 && Honours.Counts((TournamentType)Number(w, "Tier"))), $"titles of {player.Nick}");
            Same(player.Age, Number(career, "Age"), $"the age of {player.Nick}");
            Check(email.Body.Contains(total.Maps == 1 ? "1 map" : $"{total.Maps:N0} maps"), $"the letter doesn't have the maps: {email.Body}");
            if (home == total.Maps && home > 1) Check(email.Body.Contains($"They played all {home:N0} maps for "), $"the letter doesn't say that all maps were for the user's club: {email.Body}");
            TestCommands.Print($"{player.Nick}: {total.Maps} maps in tournaments, {game.OverAll.MapPlayed} in the game's own total");

            foreach (var wait in MvpEmailTests.Open(email)) yield return wait;
            yield return Wait.Pause(1f); // The email grows with the card.
            CheckCard(player.Nick, player.Nick, $"{numbers.GetProperty("Rating").GetDouble():0.00}", total.Maps == 1 ? "1 map" : $"{total.Maps:N0} maps");
        }
        GamePages.Open("home");
    }

    /// <summary>Closing takes away everything that links the academy to the club.</summary>
    private static IEnumerable<Wait> ClosedAcademy()
    {
        foreach (var wait in SomeDays()) yield return wait;
        Set(Mod, "CareerEmails", "Mine");
        var (club, academy, player) = (GlobalValues.DataTeam, Experiments.Academy(), Unknowns().Dequeue());
        RosterTests.On(Today.AddDays(-3), () => ContractEngine.CreateNewContractPlayer(
            new ContractOffer(GlobalValues.CurrentDate, 24, player, club.Id, 1000, 0, TypeContract.FULLTIME, 0) { TeamOutput = player.TeamId ?? "", ToAcademy = true }));
        Same(academy.Id, player.TeamId, "the team of the player signed for the academy");
        Release(player, Today.AddDays(-1));
        Situation.Clear();
        Career.AddMoney(BudgetType.OPERATIONAL, 10_000_000);
        Check(FinancesEventEngine.Instance.CloseOwnAcademy() && club.GetAcademyTeam() == null, "the game didn't close the academy");

        Retire(player);
        foreach (var wait in EndDay()) yield return wait;
        var (email, career) = About(player) is { Count: 1 } sent ? sent[0] : throw new TestFailed($"{About(player).Count} emails about someone who was only in the academy");
        Same(club.Id, career.TryGetProperty("Home", out var home) ? home.GetProperty("Team").GetString() : "", "the user's club on the card");
        var clubs = career.GetProperty("Clubs").EnumerateArray().Select(c => c.GetProperty("Team").GetString()).ToList();
        Check(clubs.Contains(club.Id) && !clubs.Contains(academy.Id), "the closed academy is a club of its own on the card");
        foreach (var wait in MvpEmailTests.Open(email)) yield return wait;
        yield return Wait.Pause(1f);
        CheckCard(player.Nick, club.Name);
        GamePages.Open("home");
    }

    /// <summary>Someone who played all year for another club and was at the user's for three days.</summary>
    private static IEnumerable<Wait> NoSeason()
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        yield return Read();
        var player = Unknowns().FirstOrDefault(p => Seasons.Of(p.Id, Seasons.ThisYear)?.All.Maps > 0) ?? throw new TestFailed("no unknown player has played a map");
        RosterTests.On(Today.AddDays(-3), () => RosterTests.Sign(player, GlobalValues.DataTeam));
        Retire(player);
        foreach (var wait in EndDay()) yield return wait;
        foreach (var wait in MvpEmailTests.Open(About(player).Single().Email)) yield return wait;
        yield return Wait.Pause(1f);
        CheckCard(player.Nick, GlobalValues.DataTeam.Name);
        Check(!CardHas("season for ") && !CardHas("seasons for "), "the card has a season for a club without a map there");
        GamePages.Open("home");
    }

    /// <summary>Last year is missing, during a skip and after it. All in one frame, so that nothing is read in between.</summary>
    private static IEnumerable<Wait> MissingYear()
    {
        var player = Mine().First();
        yield return Read();
        Retire(player);
        yield return Wait.Pause(0.2f); // The event comes in the next frame.

        var kept = SeasonArchive.Now;
        var before = (kept.First, kept.Years, GlobalValues.StartGameDate);
        var skipping = AccessTools.Field(typeof(Skips), "_skipping");
        try
        {
            (kept.First, kept.Years, GlobalValues.StartGameDate) = (Seasons.ThisYear - 1, new(), new(new DateTime(Seasons.ThisYear - 1, 1, 1).Ticks));
            skipping.SetValue(null, true);
            for (var day = 0; day < 6; day++) DayAdvance.HasBegun();
            Same(0, About(player).Count, "emails during the skip");
            skipping.SetValue(null, false);
            for (var day = 0; day < 2; day++) DayAdvance.HasBegun();
            Same(0, About(player).Count, "emails two days after the skip");
            DayAdvance.HasBegun();
        }
        finally
        {
            skipping.SetValue(null, false);
            (kept.First, kept.Years, GlobalValues.StartGameDate) = before;
        }
        Same(1, About(player).Count, "emails three days after the skip");
        var email = About(player)[0].Email;
        Check(email.Body.Contains("Some years of this career could not be read"), $"the letter doesn't say that years are missing: {email.Body}");
        foreach (var wait in MvpEmailTests.Open(email)) yield return wait;
        yield return Wait.Pause(1f);
        CheckCard(player.Nick, "Some years are missing.");
        GamePages.Open("home");
    }

    /// <summary>The email is there before the place is announced.</summary>
    private static IEnumerable<Wait> LateTop20()
    {
        const int year = 2034, place = 8;
        var (engine, career) = (PlayerOfYearEngine.Instance, Legend());
        var player = JsonSerializer.SerializeToElement(career).GetProperty("Player").GetString()!;
        var before = (engine._topHistory, engine._frozenYear, engine._emailsSent);
        try
        {
            var top = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var other in Experiments.Players().Where(p => p.Id != player).Take(place - 1)) top.Add(other.Id);
            top.Add(player);
            var history = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.Collections.Generic.List<string>>();
            history[year] = top;
            (engine._topHistory, engine._frozenYear, engine._emailsSent) = (history, year, 0);
            foreach (var wait in MvpEmailTests.Open(SendCard("legend", career))) yield return wait;
            yield return Wait.Pause(1f);
            Check(!CardHas($"#{place}"), "the card gives the place away before its email");

            engine._emailsSent = 20;
            EmailCards.Refresh();
            yield return Wait.Pause(1f);
            CheckCard("legend", $"#{place}");
        }
        finally
        {
            (engine._topHistory, engine._frozenYear, engine._emailsSent) = before;
            Emails.Delete(e => e.Subject.StartsWith(ByHand));
            GamePages.Open("home");
        }
    }

    // The card, with careers that a test career can't have

    private const string ByHand = "Test career: ", Plain = "Test career: an ordinary email";

    /// <summary>As Quality keeps it. The tournament's name and logo are filled in later.</summary>
    private sealed record Win(int Year, TournamentType Tier, bool Mvp = false, int Place = 1, string? Team = null, string Name = "", string Logo = "");

    private static object Season(int year, int? maps, double? rating, int? top20 = null, bool best = false) => new { Year = year, Maps = maps, Rating = rating, Top20 = top20, IsBest = best };
    private static object Stay(string team, DateTime? from, DateTime to, int? fee = null, params object[] loans) => new { Team = team, From = from, To = to, Fee = fee, Loans = loans };

    /// <summary>With tournaments of the test career, Majors first and the newest first within a tier.</summary>
    private static List<Win> Named(params Win[] wins)
    {
        var real = Ratings.Tournaments(new(Seasons.ThisYear, 1, 1), new(Seasons.ThisYear, 12, 31)).Where(t => !string.IsNullOrEmpty(t.Name)).ToLookup(t => t.Tier);
        return wins.OrderBy(w => w.Tier switch { TournamentType.Major => 0, TournamentType.T1 => 1, TournamentType.T2 => 2, _ => 3 }).ThenByDescending(w => w.Year).Select((win, i) =>
        {
            var some = real[win.Tier].ToList();
            return some.Count == 0 ? win with { Name = $"Test tournament {i + 1}" } : win with { Name = some[i % some.Count].Name, Logo = some[i % some.Count].LogoKey ?? "" };
        }).ToList();
    }

    private static List<string> Clubs() => Experiments.Rivals().Where(t => !DataTeam.IsOwnedByUser(t.Id)).Select(t => t.Id).Take(8).ToList();
    private static DataPlayer Veteran() => Experiments.Players().Where(p => !p.Retired).OrderByDescending(p => p.Age).First();

    /// <summary>The great career of the design.</summary>
    private static object Legend()
    {
        var (clubs, mine, end) = (Clubs(), GlobalValues.TeamId, new DateTime(2034, 12, 14));
        var (second, third, home) = (new DateTime(2027, 7, 8), new DateTime(2029, 1, 10), new DateTime(2030, 1, 8));
        return new
        {
            Player = Veteran().Id, Nick = "korz", Name = "Roben Kaal", Age = 35, LastDay = end, LastClub = mine, WasFree = false, Next = StaffRole.Coach, Since = 2026, IsWhole = false,
            Seasons = new[]
            {
                Season(2026, 96, 1.04), Season(2027, 124, 1.09), Season(2028, 148, 1.13), Season(2029, 151, 1.17, 14), Season(2030, 156, 1.22, 6),
                Season(2031, 162, 1.31, 1, true), Season(2032, 158, 1.25, 3), Season(2033, 149, 1.14), Season(2034, 121, 1.06),
            },
            Unread = Array.Empty<int>(),
            Clubs = new[] { Stay(clubs[0], null, second), Stay(clubs[1], second, third), Stay(clubs[2], third, home), Stay(mine, home, end, 1450000) },
            Wins = Named(new(2027, TournamentType.T2), new(2028, TournamentType.T1), new(2028, TournamentType.T2), new(2029, TournamentType.T1), new(2030, TournamentType.T1, true), new(2030, TournamentType.T1),
                new(2031, TournamentType.Major, true), new(2031, TournamentType.T1), new(2031, TournamentType.T2), new(2032, TournamentType.Major), new(2032, TournamentType.T1, true), new(2033, TournamentType.T2)),
            Podiums = Array.Empty<Win>(),
            Numbers = new { Maps = 1265, Kills = 20347, Deaths = 17541, Rating = 1.17, ClutchesWon = 210, Headshots = 9100, MapsWon = 741, BestMap = new { Name = "Mirage", Maps = 236, Won = 146 } },
            Home = new { Team = mine, Periods = new[] { new { From = home, To = end } }, Seasons = 5, Maps = 746, Rating = 1.2, Titles = 8, Majors = 2, MvpAwards = 3 },
        };
    }

    /// <summary>As much as there can be: 14 seasons, 8 clubs with a loan and a time without one, 25 trophies and a long nick.</summary>
    private static object Full()
    {
        var (clubs, mine, end) = (Clubs(), GlobalValues.TeamId, new DateTime(2039, 11, 30));
        var moves = new[] { new DateTime(2027, 1, 9), new(2028, 7, 1), new(2028, 9, 20), new(2030, 1, 5), new(2031, 7, 14), new(2033, 1, 8), new(2035, 1, 10), new(2037, 7, 3), new(2038, 7, 2) };
        var loan = new { Team = clubs[7], From = new DateTime(2030, 7, 2), To = new DateTime(2031, 1, 2) };
        var (major, first, second) = (TournamentType.Major, TournamentType.T1, TournamentType.T2);
        return new
        {
            Player = Veteran().Id, Nick = "CaptainZyvox28", Name = "", Age = 38, LastDay = end, LastClub = mine, WasFree = false, Next = StaffRole.Analyst, Since = 2026, IsWhole = true,
            Seasons = Enumerable.Range(0, 14).Select(i => Season(2026 + i, 90 + i * 7, i == 7 ? 1.42 : 1.02 + i % 5 * 0.05, 20 - i, i == 7)).ToList(),
            Unread = Array.Empty<int>(),
            Clubs = new[]
            {
                Stay(clubs[0], null, moves[0]), Stay(clubs[1], moves[0], moves[1]), Stay("", moves[1], moves[2]), Stay(clubs[2], moves[2], moves[3]), Stay(clubs[3], moves[3], moves[4], 900000, loan),
                Stay(clubs[4], moves[4], moves[5], 2750000), Stay(mine, moves[5], moves[6]), Stay(clubs[5], moves[6], moves[7]), Stay(clubs[6], moves[7], moves[8]), Stay(mine, moves[8], end),
            },
            Wins = Named(new(2028, major), new(2030, major, true), new(2033, major, true), new(2033, major), new(2034, major), new(2027, first), new(2029, first), new(2030, first), new(2031, first, true), new(2031, first),
                new(2032, first), new(2033, first, true), new(2033, first), new(2034, first), new(2035, first), new(2036, first), new(2027, second), new(2028, second), new(2029, second, true), new(2033, second), new(2034, second),
                new(2035, second), new(2036, second), new(2037, second), new(2038, second)),
            Podiums = Array.Empty<Win>(),
            Numbers = new { Maps = 1897, Kills = 32110, Deaths = 27004, Rating = 1.15, ClutchesWon = 402, Headshots = 15002, MapsWon = 1102, BestMap = new { Name = "Mirage", Maps = 310, Won = 200 } },
            Home = new { Team = mine, Periods = new[] { new { From = moves[5], To = moves[6] }, new { From = moves[8], To = end } }, Seasons = 4, Maps = 612, Rating = 1.18, Titles = 9, Majors = 3, MvpAwards = 1 },
        };
    }

    /// <summary>One title, a loan and a short last year with the highest rating, or a free agent with two seasons and no title.</summary>
    private static object Smaller(bool isShort)
    {
        var (clubs, end) = (Clubs(), isShort ? new DateTime(2027, 11, 18) : new DateTime(2031, 11, 28));
        var (first, second) = (new DateTime(2027, 7, 8), new DateTime(2030, 1, 8));
        var loan = new { Team = clubs[2], From = new DateTime(2028, 7, 1), To = new DateTime(2029, 7, 1) };
        return new
        {
            Player = Veteran().Id, Nick = isShort ? "frost" : "NioK", Name = "", Age = 33, LastDay = end, LastClub = clubs[isShort ? 0 : 3], WasFree = isShort, Next = (StaffRole?)null, Since = 2026, IsWhole = false,
            Seasons = isShort ? new[] { Season(2026, 94, 1.04), Season(2027, 41, 0.99) }
                : new[] { Season(2026, 88, 0.98), Season(2027, 112, 1.01), Season(2028, 121, 1.05), Season(2029, 117, 1.03), Season(2030, 138, 1.12, best: true), Season(2031, 10, 1.36) },
            Unread = Array.Empty<int>(),
            Clubs = isShort ? new[] { Stay(clubs[0], new DateTime(2026, 2, 1), first, 3177), Stay("", first, end) }
                : new[] { Stay(clubs[0], null, first), Stay(clubs[1], first, second, null, loan), Stay(clubs[3], second, end, 320000) },
            Wins = isShort ? new() : Named(new Win(2030, TournamentType.T2, Team: clubs[3])),
            Podiums = isShort ? new() : Named(new(2031, TournamentType.T2, Place: 2), new(2030, TournamentType.T2, Place: 3)),
            Numbers = isShort
                ? new { Maps = 135, Kills = 2031, Deaths = 2011, Rating = 1.02, ClutchesWon = 21, Headshots = 894, MapsWon = 66, BestMap = new { Name = "Inferno", Maps = 27, Won = 15 } }
                : new { Maps = 586, Kills = 8740, Deaths = 8570, Rating = 1.05, ClutchesWon = 84, Headshots = 3760, MapsWon = 301, BestMap = new { Name = "Nuke", Maps = 118, Won = 66 } },
        };
    }

    /// <summary>Hardly anything is known: a place in the top 20 and an award in years without maps, with one that couldn't be read, or nothing at all.</summary>
    private static object Little(bool hasHonours) => new
    {
        Player = "nobody", Nick = "b7a", Name = "", LastDay = new DateTime(2030, 5, 2), WasFree = false, IsWhole = false, Since = hasHonours ? 2026 : (int?)null,
        Seasons = hasHonours ? new[] { Season(2026, null, null, 12), Season(2029, null, null) } : Array.Empty<object>(),
        Unread = hasHonours ? new[] { 2027 } : Array.Empty<int>(), Clubs = Array.Empty<object>(), Wins = hasHonours ? Named(new Win(2029, TournamentType.T1, true, 2)) : new(), Podiums = Array.Empty<Win>(),
    };

    private static DataEmail SendCard(string name, object career)
    {
        Emails.Delete(e => e.Subject == ByHand + name);
        return EmailCards.Send(Mod, "career", JsonSerializer.Serialize(career), ByHand + name, "This career was made by hand.");
    }

    /// <summary>Whether the open card has these texts and all of its texts can be read.</summary>
    private static void CheckCard(string which, params string[] expected)
    {
        var card = MvpEmailTests.Card();
        foreach (var text in expected) Check(CardHas(text), $"the {which} card has no \"{text}\": {string.Join(" | ", CardTexts())}");
        MvpEmailTests.CheckTexts(card, which);
    }

    private static List<string> CardTexts() => MvpEmailTests.Card().GetComponentsInChildren<TMP_Text>().Select(t => Regex.Replace(t.text, "<[^>]+>", "")).ToList();
    private static bool CardHas(string text) => CardTexts().Any(t => t.Contains(text));

    private static object WithoutWins(object career)
    {
        var changed = JsonSerializer.SerializeToNode(career)!;
        changed["Wins"] = new System.Text.Json.Nodes.JsonArray();
        return changed;
    }

    /// <summary>The highest rating is from ten maps. Each rating is as far below the top of its step as the others.</summary>
    private static void CheckShortYear()
    {
        var (best, few, worst) = (Top("1.12"), Top("1.36"), Top("0.98"));
        Check(Math.Abs(best - few - 10f) < 1f, $"the step with ten maps should be 10 below the best one, but it is {best - few:0.0}");
        Check(best - worst > 50f, $"the best and the worst full season are only {best - worst:0.0} apart");
        Check(MvpEmailTests.Card().GetComponentsInChildren<StatusTooltip>().Any(t => t._statusText == "Only 10 maps, too few to be the best season."), "the step with ten maps doesn't say why it isn't the best");

        static float Top(string rating)
        {
            var text = MvpEmailTests.Card().GetComponentsInChildren<TMP_Text>().First(t => t.text == rating).rectTransform;
            return text.parent.InverseTransformPoint(text.TransformPoint(new UnityEngine.Vector3(0f, text.rect.yMax, 0f))).y;
        }
    }

    private static IEnumerable<Wait> Cards()
    {
        var masks = new Dictionary<string, int>();
        try
        {
            foreach (var (name, career, expected) in new[]
            {
                ("legend", Legend(), new[] { "korz", "2026 – 2034", "Next: coach", "Age 35", "12 trophies", "2 Majors", "3 MVP awards", "9 seasons, 4 clubs", "1.31", "162 maps", "Best season", "#14", "5 seasons for", "8 of 12", "2 of 2", $"746 of {1265:N0}", "6 tier 1", "4 tier 2", $"741 of {1265:N0}", $"{20347:N0}", $"${1450000:N0}" }),
                ("full", Full(), new[] { "CaptainZyvox28", "2026 – 2039", "Next: analyst", "25 trophies", "5 Majors", "14 seasons, 8 clubs and a loan", "1.42", "#20", "#7", "9 of 25", "11 tier 1", "9 tier 2", "4 seasons for", $"{1102:N0} of", $"${2750000:N0}" }),
                ("normal", Smaller(false), new[] { "NioK", "2026 – 2031", "1 trophy", "6 seasons", "6 seasons, 3 clubs", "and a loan", "Title", "Tier 2, won with", "in the best season", "2nd", "3rd", "1.12", "1.36", "10 maps", "Best season", "301 of 586", $"${320000:N0}" }),
                ("nothing won", WithoutWins(Smaller(false)), new[] { "NioK", "Best season", "1.36" }),
                ("short", Smaller(true), new[] { "frost", "Since 2026", "Last club", "135 maps", $"{2031:N0} kills", "66 of 135", "2 seasons on record", "0.99", "41 maps", "In numbers since 2026", "Clutches won", $"894 of {2031:N0} kills" }),
                ("little", Little(true), new[] { "b7a", "1 MVP award", "1 top 20 place", "#12", "2027", "2030", "Some years are missing." }),
                ("empty", Little(false), new[] { "b7a", "2 May 2030" }),
            })
            {
                var email = SendCard(name, career);
                foreach (var wait in MvpEmailTests.Open(email)) yield return wait;
                yield return Wait.Pause(1f); // The email grows with the card.
                CheckCard(name, expected);
                masks[name] = MvpEmailTests.Card().GetComponentsInChildren<UnityEngine.UI.RectMask2D>().Length;
                if (name == "normal") CheckShortYear();
                if (name == "nothing won") Same(masks["normal"] - 1, masks[name], "masks on the card without the light, which has one");
                if (name == "short")
                    foreach (var text in new[] { "Best season", "Biggest transfer" }) // Only two seasons, and a small fee.
                        Check(!CardHas(text), $"the short card has \"{text}\"");
            }
        }
        finally
        {
            Emails.Delete(e => e.Subject.StartsWith(ByHand));
            GamePages.Open("home");
        }
    }

    private static IEnumerable<Wait> BesideOthers(PlayerOfYearEngine engine)
    {
        var (career, plain, top) = (SendCard("legend", Legend()), Emails.Send(Plain, "Nothing about players."), TopPlayerEmailTests.Send(1));
        foreach (var wait in MvpEmailTests.Open(career)) yield return wait;
        TopPlayerEmailTests.Row(plain).OnClick();
        yield return Wait.Until(() => MvpEmailTests.Hosts().Length == 0, "the card to go away for an ordinary email", 5f);
        TopPlayerEmailTests.Row(career).OnClick();
        yield return Wait.Until(() => MvpEmailTests.Hosts().Length == 1, "the card to come back", 5f);
        foreach (var wait in TopPlayerEmailTests.Click(top)) yield return wait; // Waits for the one card of the top 20.
        Same(0, MvpEmailTests.Hosts().Length, "career cards in the email about the top 20");
        Emails.Delete(e => e.Subject.StartsWith(ByHand));
    }

    private static IEnumerable<Wait> Again()
    {
        var player = Mine().First();
        Retire(player);
        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(player).Count, "emails about the first time");

        // As the game does on loading with someone who is retired and still in a team.
        player.Retired = false;
        var (id, slot) = (player.Id, SlotController.CurrentSlot);
        SaveNow();
        foreach (var wait in Load(slot)) yield return wait;
        player = DataPlayers.Get(id);
        Check(!player.Retired, "the player is still retired");
        Retire(player);
        foreach (var wait in EndDay()) yield return wait;
        Same(1, About(player).Count, "emails after the second time");
    }

    /// <summary>So that something can have happened a few days ago, also in a career that has just begun.</summary>
    private static IEnumerable<Wait> SomeDays()
    {
        while ((Today - new DateTime(GlobalValues.StartGameDate.Ticks).Date).Days < 5)
        {
            Situation.Clear();
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        }
    }

    // For pictures

    private static IEnumerable<Wait> Show(string[] a)
    {
        var rules = AccessTools.TypeByName("Quality.CareerEmails") ?? throw new TestFailed("Quality has no CareerEmails");
        var players = Experiments.Players().Where(p => !p.Retired && !ContractEngine.IsOnLoan(p)).ToList();
        if (a.FirstOrDefault() == "count")
        {
            var isBig = AccessTools.Method(rules, "IsBigName") ?? throw new TestFailed("Quality has no CareerEmails.IsBigName");
            var old = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Where(p => !p.Retired && p.Age >= RetirementRoll.MinRetirementAge).ToList();
            TestCommands.Print($"{old.Count(p => (bool)isBig.Invoke(null, new object[] { p.Id })!)} of {old.Count} players of {RetirementRoll.MinRetirementAge} and older are big names");
            yield break;
        }

        if (a.FirstOrDefault() is "full" or "legend")
        {
            foreach (var wait in MvpEmailTests.Open(SendCard(a[0], a[0] == "full" ? Full() : Legend()))) yield return wait;
            yield return Wait.Pause(1f);
            TestCommands.Print($"{a[0]}: made by hand, nobody retired");
            yield break;
        }

        yield return Read();
        var points = AccessTools.Method(rules, "PointsOf") ?? throw new TestFailed("Quality has no CareerEmails.PointsOf");
        int Points(DataPlayer player) => (int)points.Invoke(null, new object[] { Honours.Of(player.Id) })!;
        int Years(DataPlayer player) => Seasons.Of(player.Id).Count;
        int Titles(DataPlayer player) => Honours.Of(player.Id).Count(h => h.Kind is HonourKind.Major or HonourKind.Tier1 or HonourKind.Tier2);
        var chosen = a.FirstOrDefault() switch
        {
            "best" => players.OrderByDescending(Points).FirstOrDefault(),
            "club" => Mine().OrderByDescending(Years).ThenByDescending(Points).FirstOrDefault(),
            "normal" => players.Where(p => p.Age >= RetirementRoll.MinRetirementAge && Titles(p) is >= 1 and <= 4).OrderByDescending(Years).FirstOrDefault(),
            "short" => players.Where(p => p.Age >= RetirementRoll.MinRetirementAge && Titles(p) == 0 && Years(p) is 1 or 2).OrderByDescending(p => Seasons.Of(p.Id).Sum(s => s.All.Maps)).FirstOrDefault(),
            _ => throw new TestFailed("give best, club, normal, short, full, legend or count"),
        } ?? throw new TestFailed("this career has no such player");

        // A saved player gets an email in any case.
        var star = !DataSavedUsers.IsSaved(chosen);
        if (star) DataSavedUsers.Toggle(chosen);
        try
        {
            Retire(chosen);
            foreach (var wait in EndDay()) yield return wait;
        }
        finally { if (star) DataSavedUsers.Toggle(chosen); }
        var email = About(chosen).FirstOrDefault().Email ?? throw new TestFailed("no email came. Is \"Career retrospectives\" on the default?");
        foreach (var wait in MvpEmailTests.Open(email)) yield return wait;
        yield return Wait.Pause(1f);
        TestCommands.Print($"{email.Subject}: {Years(chosen)} seasons, {Titles(chosen)} titles, {Points(chosen)} points");
    }
}
