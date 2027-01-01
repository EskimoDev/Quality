using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlayerCareerTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Clicks on Quality's Tournaments page, and looks at the tournaments in the game afterwards.</summary>
internal static class TournamentsPageTests
{
    private const string Mod = "eskimodev.quality", Option = "TournamentsPage";
    private const string Usage = "tournamentspage [season|winners|calendar] [pick <name>] or tournamentspage cost";
    private const float Calm = 0.4f; // What was removed is gone with the next frame, and a refresh comes with it.
    private const int Season = 0, Winners = 1, Calendar = 2;

    internal static void Register()
    {
        TestCommands.Register("tournamentspage", Usage + ": opens Quality's Tournaments page like that, for a picture, or writes down how long drawing it takes.", Command);
        Test("comes and goes", ComesAndGoes);
        Test("only Majors and tier 1 on the stage", () => Strong(OnlyBig));
        Test("a small poster unfolds, a big one goes on the stage", () => Strong(Posters));
        Test("the pictures of the Majors", Pictures);
        Test("holders and winners are the game's", () => Strong(Holders));
        Test("register and withdraw", () => Strong(Registers));
        Test("accept and decline an invitation", () => Strong(Answers));
        Test("why a team can't enter", TooLow);
        Test("the calendar has the game's tournaments", CalendarDays);
        Test("national events", National);
        Test("a new day forgets what was picked", () => Strong(NewDay));
        Test("both teams in one tournament", () => Strong(BothTeams));
        Test("earlier years on the game's own page", EarlierYears);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn($"tournaments page: {name}", Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    // The page

    private static global::Tournaments Window => MainWindows._instance._tournaments.Cast<global::Tournaments>();
    private static Transform? Page => Window.transform.Find("QualityPart");

    private static RectTransform[] Starting(string name) =>
        Page == null ? Array.Empty<RectTransform>() : Page.GetComponentsInChildren<RectTransform>().Where(r => r.name.StartsWith(name)).ToArray();

    private static RectTransform? Find(string name) => Starting(name).FirstOrDefault(r => r.name == name);
    private static RectTransform Part(string name) => Find(name) ?? throw new TestFailed($"there is no {name} on the page");
    private static string Poster(DataTournament of) => $"Poster {of.Id}";

    private static IEnumerable<Wait> Press(Component part)
    {
        (part.GetComponentInChildren<Button>(true) ?? throw new TestFailed($"{part.name} can't be clicked")).onClick.Invoke();
        yield return Wait.Pause(Calm);
    }

    private static IEnumerable<Wait> Visit()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("tournaments");
        yield return PageReady("tournaments", 0.5f);
    }

    private static IEnumerable<Wait> Open(int tab = Season)
    {
        foreach (var wait in Visit()) yield return wait;
        yield return Wait.Until(() => Starting("Tab ").Length >= 3, "Quality's Tournaments page", 10f);
        // By its place, as a tab is named after its text, which can be in another language.
        foreach (var wait in Press(Starting("Tab ")[tab])) yield return wait;
    }

    /// <summary>The tournament with its title on the stage.</summary>
    private static DataTournament OnStage
    {
        get
        {
            var words = Texts(Part("TournamentStage"));
            return ThisYear().Find(t => words.Contains(t.Name.ToUpperInvariant())) ?? throw new TestFailed($"there is no tournament on the stage: {string.Join(" | ", words)}");
        }
    }

    private static bool IsBig(DataTournament one) => one.Tier is TournamentType.Major or TournamentType.T1;
    private static bool IsWide(DataTournament one) => Part(Poster(one)).sizeDelta.x > 300f;

    private static IEnumerable<Wait> Show(DataTournament one) => Show(Poster(one), one.Name);

    /// <summary>Moves the row until it has this poster.</summary>
    private static IEnumerable<Wait> Show(string poster, string name)
    {
        if (Find(poster) != null) yield break;
        if (Page!.GetComponentsInChildren<TMP_Text>().FirstOrDefault(t => t.text == "Back to today") is { } back)
            foreach (var wait in Press(back)) yield return wait;
        for (var i = 0; i < 20 && Find(poster) == null; i++)
        {
            var next = Part("Posters next");
            if (!next.GetComponentInChildren<Button>(true).interactable) break;
            foreach (var wait in Press(next)) yield return wait;
        }
        Check(Find(poster) != null, $"{name} has no poster");
    }

    private static IEnumerable<Wait> Unfold(DataTournament one)
    {
        foreach (var wait in Show(one)) yield return wait;
        if (!IsWide(one))
            foreach (var wait in Press(Part(Poster(one)))) yield return wait;
        Check(IsWide(one), $"the poster of {one.Name} doesn't unfold");
    }

    private static Button? FindButton(string caption) => Part("TournamentButtons").GetComponentsInChildren<Button>()
        .FirstOrDefault(b => Texts(b).Any(t => t.Equals(caption, StringComparison.OrdinalIgnoreCase)));

    private static Button ButtonOf(string caption) => FindButton(caption) ?? throw new TestFailed($"there is no button {caption}: {string.Join(" | ", Texts(Part("TournamentButtons")))}");

    private static void IsGrey(string caption, string reason)
    {
        var button = ButtonOf(caption);
        Check(!button.interactable, $"{caption} can be clicked");
        var why = button.GetComponentInParent<StatusTooltip>()?._statusText ?? "";
        Check(why.StartsWith(reason), $"the reason for {caption} should begin with \"{reason}\" but is \"{why}\"");
        button.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
    }

    // The tournaments

    private static DataTeam Club => GlobalValues.DataTeam;
    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;
    private static DateTime DayOf(Il2CppSystem.DateTime date) => new DateTime(date.Ticks).Date;

    private static List<DataTournament> ThisYear()
    {
        var first = new DateTime(Today.Year, 1, 1);
        return DataTournaments.GetByDateRange(new(first.Ticks), new(first.AddYears(1).AddTicks(-1).Ticks), null).Snapshot().Where(t => t is { HasSchedule: true }).ToList();
    }

    /// <summary>Those of a tier that haven't opened yet, the earliest first.</summary>
    private static List<DataTournament> Coming(TournamentType tier, int count)
    {
        var found = ThisYear().Where(t => t.Tier == tier && t.State == TournamentState.Upcoming && !t.IsParticipant && !t.IsAcademyParticipant && DayOf(t.DateStart) > Today)
            .OrderBy(t => t.DateStart.Ticks).ToList();
        SkipIf(found.Count < count, $"this year has fewer than {count} tournaments of {tier} to come");
        return found;
    }

    /// <summary>With the first place in the ranking, so that every tournament is open to the club.</summary>
    private static IEnumerable<Wait> Strong(Func<IEnumerable<Wait>> run)
    {
        try
        {
            Set(Mod, "Cheats:Enabled", true);
            Set(Mod, "MainTeamRankingPoints", 2500);
            Career.RefreshRanking();
            Check(DataTeams.GetFullSquadERSPlace(Club) <= 24, "the club isn't among the first 24");
            foreach (var wait in run()) yield return wait;
        }
        finally
        {
            Set(Mod, "Cheats:Enabled", false);
            Career.RefreshRanking();
        }
    }

    // The tests

    private static IEnumerable<Wait> ComesAndGoes()
    {
        foreach (var wait in Open()) yield return wait;
        Check(Find("TournamentStage") != null && Find("TournamentPosters") != null, "the page has no stage or no posters");
        Check(!GamePartsTests.IsSeen(Window._monthTxt), "the game's calendar is showing");
        Set(Mod, Option, false);
        yield return Wait.Pause(0.5f);
        IsOriginal("with the option off");
        foreach (var wait in Visit()) yield return wait;
        IsOriginal("with the option off, after opening it again");
        Set(Mod, Option, true);
        yield return Wait.Until(() => Find("TournamentStage") != null, "Quality's page to come back", 10f);
        try
        {
            GlobalValues.IsTutorial = true;
            GameParts.Refresh();
            yield return Wait.Pause(0.5f);
            IsOriginal("in the tutorial");
        }
        finally
        {
            GlobalValues.IsTutorial = false;
            GameParts.Refresh();
        }

        static void IsOriginal(string when) => Check(Page == null && GamePartsTests.IsSeen(Window._monthTxt), $"the game's own page isn't there {when}");
    }

    private static IEnumerable<Wait> OnlyBig()
    {
        foreach (var wait in Open()) yield return wait;
        Check(IsBig(OnStage), $"{OnStage.Name} is on the stage, which is {OnStage.Tier}");
        SkipIf(ThisYear().Any(t => t.IsParticipant && t.State != TournamentState.Finished), "the club is in a tournament already");

        var small = Coming(TournamentType.T2, 1)[0];
        small.AddParticipant(Club.Id);
        small.State = TournamentState.Qualification;
        small.Participants[Club.Id].EntryState = TournamentEntryState.InQualifier;
        foreach (var wait in Open()) yield return wait;
        Check(IsBig(OnStage), $"{OnStage.Name} is on the stage, which is {OnStage.Tier}, while the club is in a tier 2 tournament");
        Same(Poster(small), Starting("Poster ").First().name, "the first poster while the club is in a tier 2 tournament");
        Check(Texts(Part(Poster(small))).Contains("We are in the qualifier"), "the poster doesn't say that we play there");
    }

    private static IEnumerable<Wait> Posters()
    {
        foreach (var wait in Open()) yield return wait;
        var (small, before) = (Coming(TournamentType.T2, 1)[0], OnStage.Id);
        foreach (var wait in Show(small)) yield return wait;
        Check(!IsWide(small) && !Texts(Part(Poster(small))).Contains("Teams"), "the poster is unfolded before a click");
        foreach (var wait in Press(Part(Poster(small)))) yield return wait;
        Check(IsWide(small) && Texts(Part(Poster(small))).Contains("Teams"), "the tier 2 poster doesn't unfold");
        Same(before, OnStage.Id, "the tournament on the stage after a click on a tier 2 poster");
        foreach (var wait in Press(Part(Poster(small)))) yield return wait;
        Check(!IsWide(small), "a second click doesn't fold the poster");

        var big = Coming(TournamentType.T1, 2).First(t => t.Id != before);
        foreach (var wait in Show(big)) yield return wait;
        foreach (var wait in Press(Part(Poster(big)))) yield return wait;
        Same(big.Id, OnStage.Id, "the tournament on the stage after a click on a tier 1 poster");
        Check(Starting("Poster ").All(r => r.sizeDelta.x < 300f), "the tier 1 poster unfolded too");
    }

    private static IEnumerable<Wait> Pictures()
    {
        const int most = 40;
        var all = Enumerable.Range(0, most).Select(i => (Year: 2026 + i / 2, Place: i % 2)).ToList();
        foreach (var seed in new[] { 0, 1, 12345, -7, int.MaxValue })
        {
            var (first, again) = (Row(seed), Row(seed));
            Same(string.Join(" ", first), string.Join(" ", again), $"the pictures of seed {seed} the second time");
            Same(3, first.Distinct().Count(), $"different pictures with seed {seed}");
            Check(first.All(p => p is >= 0 and <= 2), $"seed {seed} asks for a picture that doesn't exist");
            for (var i = 1; i < most; i++) Check(first[i] != first[i - 1], $"seed {seed} has the same picture for the Majors {i} and {i + 1}");
        }
        yield break;

        List<int> Row(int seed) => Enumerable.Range(1, most).Select(count => (int)TrainingPageTests.Ask("TournamentStage", "PictureOf", seed, all.Take(count).ToList())!).ToList();
    }

    /// <summary>The ids of the teams that won the tournament of this name, with the year, from the game's own list of honours.</summary>
    private static List<(int Year, string Team)> Honoured(string name) => TeamStatsDatabase.List.Cast<Il2CppSystem.Collections.Generic.List<EntityStats>>().Snapshot()
        .Where(s => s?._careerHonours != null).SelectMany(s => s._careerHonours.Snapshot().Where(h => h.Place == 1 && h.TournamentName == name).Select(h => (h.Year, s.Id))).ToList();

    private static string? HolderOf(DataTournament one)
    {
        var before = Honoured(one.Name).Where(h => h.Year < Today.Year).OrderByDescending(h => h.Year).ToList();
        return before.Count == 0 ? null : $"{DataTeams.Get(before[0].Team)?.Nick}, {before[0].Year}";
    }

    private static IEnumerable<Wait> Holders()
    {
        var (small, big) = (Coming(TournamentType.T2, 1)[0], Coming(TournamentType.T1, 1)[0]);
        var rivals = DataTeams.ERSTable().Snapshot().Where(t => !DataTeam.IsOwnedByUser(t.Id) && !string.IsNullOrEmpty(t.Nick) && TeamStatsDatabase.Get(t.Id) != null).Take(2).ToList();
        Same(2, rivals.Count, "other clubs with statistics");
        foreach (var (one, winner) in new[] { (small, rivals[0]), (big, rivals[1]) })
        {
            if (Honoured(one.Name).Any(h => h.Year == Today.Year - 1)) continue; // The career has a real one.
            var stats = TeamStatsDatabase.Get(winner.Id);
            stats._careerHonours ??= new();
            stats._careerHonours.Add(new CareerHonour { TournamentId = "test", TournamentName = one.Name, LogoKey = one.LogoKey, Year = Today.Year - 1, Tier = one.Tier, Place = 1 });
        }
        TrainingPageTests.Ask("TournamentFacts", "Forget"); // The page reads the honours once a day.

        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Show(small)) yield return wait;
        Check(Texts(Part(Poster(small))).Contains("Held by"), "the poster doesn't say who holds it");
        foreach (var poster in Starting("Poster "))
        {
            var words = Texts(poster);
            if (!words.Contains("Held by")) continue;
            var one = ThisYear().First(t => Poster(t) == poster.name);
            var holder = HolderOf(one);
            Check(holder != null && holder.EndsWith($", {Today.Year - 1}") && words.Contains(holder[..holder.LastIndexOf(',')]), $"{one.Name} is held by {holder}, and its poster says {string.Join(" | ", words)}");
        }

        foreach (var wait in Open(Winners)) yield return wait;
        Check(Find($"Cup {big.Id}") != null || ThisYear().Any(t => t.Name == big.Name && Find($"Cup {t.Id}") != null), $"{big.Name} isn't on the shelves");
        foreach (var cup in Starting("Cup "))
        {
            var one = ThisYear().First(t => $"Cup {t.Id}" == cup.name);
            Check(IsBig(one), $"{one.Name} is among the Majors and tier 1");
            var champion = one.State == TournamentState.Finished
                ? one.FinalList.Snapshot().Find(f => f.Place == 1)?.TeamId is { Length: > 0 } id ? $"{DataTeams.Get(id)?.Nick}, {DayOf(one.DateEnd).Year}" : null : HolderOf(one);
            Check(Texts(cup).Contains(champion ?? "No champion yet"), $"{one.Name} was won by {champion ?? "nobody"}, and the shelf says {string.Join(" | ", Texts(cup))}");
        }
    }

    private static void IsFree() =>
        SkipIf(ThisYear().Any(t => t.IsParticipant && t.State != TournamentState.Finished) || DataTournaments.IsTeamActiveInAnyTournament(Club.Id), "the club is in a tournament already");

    private static IEnumerable<Wait> Registers()
    {
        IsFree();
        var all = Coming(TournamentType.T2, 2);
        var (one, other) = (all[0], all[1]);
        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Unfold(one)) yield return wait;
        IsGrey("Register", "Registration opens on");
        yield return Wait.Pause(Calm);
        Check(!one.IsParticipant, "a click on the grey button signed the team up");

        one.State = TournamentState.Registration;
        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Unfold(one)) yield return wait;
        foreach (var wait in Press(ButtonOf("Register"))) yield return wait;
        Check(one.IsParticipant, "the game hasn't signed the team up");
        Check(FindButton("Register") == null, "the page still offers to register");
        other.State = TournamentState.Registration;
        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Unfold(other)) yield return wait;
        IsGrey("Register", $"Signed up for {one.Name}.");
        foreach (var wait in Unfold(one)) yield return wait;

        var question = PopupCreator.Instance._popupYesNo;
        foreach (var wait in Press(ButtonOf("Withdraw"))) yield return wait;
        Check(question.gameObject.activeInHierarchy && one.IsParticipant, "Withdraw didn't wait for an answer");
        question.Close();
        yield return Wait.Pause(Calm);
        Check(one.IsParticipant, "closing the question withdrew the team");
        foreach (var wait in Press(ButtonOf("Withdraw"))) yield return wait;
        question.ClickButtonYes();
        yield return Wait.Pause(Calm);
        Check(!one.IsParticipant, "the team is still signed up");
        Check(FindButton("Register") != null, "the team can't register again");
    }

    private static IEnumerable<Wait> Answers()
    {
        IsFree();
        var all = Coming(TournamentType.T2, 2);
        var (no, yes) = (all[0], all[1]);
        foreach (var one in new[] { no, yes })
        {
            Check(Trigger.Invitation(Club, one) != null, "no invitation");
            Check(IsInvited(one), $"the game sent no invitation to {one.Name}");
        }
        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Unfold(no)) yield return wait;
        Check(Texts(Part(Poster(no))).Contains("You are invited"), "the poster doesn't show the invitation");
        foreach (var wait in Press(ButtonOf("Decline"))) yield return wait;
        Check(!IsInvited(no) && !no.IsParticipant, "the invitation still waits, or the team is signed up");
        Check(IsInvited(yes), "declining one invitation closed the other");

        foreach (var wait in Unfold(yes)) yield return wait;
        foreach (var wait in Press(ButtonOf("Accept the invitation"))) yield return wait;
        Check(yes.IsParticipant, "accepting didn't sign the team up");
        Check(!IsInvited(yes), "the accepted invitation still waits");

        static bool IsInvited(DataTournament to) => Invitations.Pending.Any(i => !i.ForAcademy && i.Tournament.Id == to.Id);
    }

    private static bool Refuse(ref bool __result) => __result = false;

    /// <summary>The club of the test career is among the first, so the game's own check is made to say no.</summary>
    private static IEnumerable<Wait> TooLow()
    {
        var harmony = new Harmony(Plugin.Id + ".tournamentspagelow");
        try
        {
            harmony.Patch(AccessTools.Method(typeof(TournamentEngine), nameof(TournamentEngine.CanParticipateInTournament)), prefix: new HarmonyMethod(typeof(TournamentsPageTests), nameof(Refuse)));
            foreach (var wait in Open(Winners)) yield return wait;
            var one = Coming(TournamentType.T1, 1).Find(t => Find($"Cup {t.Id}") != null) ?? throw new TestFailed("no tier 1 tournament to come is on the shelves");
            foreach (var wait in Press(Part($"Cup {one.Id}"))) yield return wait;
            foreach (var wait in Press(ButtonOf("Show in season"))) yield return wait;
            Same(one.Id, OnStage.Id, "the tournament on the stage after Show in season");
            IsGrey("Register", "Only the first 24 ");
            yield return Wait.Pause(Calm);
            Check(!one.IsParticipant, "a click on the grey button signed the team up");
        }
        finally { harmony.UnpatchSelf(); }
    }

    // The calendar

    private static bool IsOn(DataTournament one, DateTime day) => DayOf(one.DateStart) <= day && DayOf(one.DateEnd) >= day;

    /// <summary>The ids of the lines that go over a day on screen.</summary>
    private static List<string> LinesOn(RectTransform day, RectTransform[] lines)
    {
        var (from, size) = (day.anchoredPosition, day.sizeDelta);
        var middle = from.x + size.x / 2f;
        return lines.Where(l => l.anchoredPosition.x < middle && l.anchoredPosition.x + l.sizeDelta.x > middle && l.anchoredPosition.y <= from.y && l.anchoredPosition.y > from.y - size.y)
            .Select(l => l.name["Line ".Length..]).ToList();
    }

    private static IEnumerable<Wait> CalendarDays()
    {
        foreach (var wait in Open(Calendar)) yield return wait;
        yield return Wait.Until(() => Window._calendarTournaments is { Count: > 0 }, "the game's own calendar", 15f);
        // The game's own page is filled behind ours.
        var games = Window._calendarTournaments.Snapshot().Where(t => DayOf(t.DateEnd).Year == Today.Year || DayOf(t.DateStart).Year == Today.Year).ToList();
        var year = ThisYear().ToDictionary(t => t.Id);
        for (var i = 0; i < 12 && Part("Month back").GetComponentInChildren<Button>(true).interactable; i++)
            foreach (var wait in Press(Part("Month back"))) yield return wait;

        var (seen, hasList) = (new HashSet<string>(), false);
        for (var month = 1; month <= 12; month++)
        {
            var lines = Starting("Line ");
            for (var day = new DateTime(Today.Year, month, 1); day.Month == month; day = day.AddDays(1))
            {
                var shown = LinesOn(Part($"Day {day:yyyyMMdd}"), lines);
                foreach (var id in shown) Check(year.TryGetValue(id, out var one) && IsOn(one, day), $"{(year.TryGetValue(id, out var other) ? other.Name : id)} is on {day:d MMMM}, when it isn't played");
                seen.UnionWith(shown);
                var missing = games.Where(t => IsOn(t, day) && !shown.Contains(t.Id)).ToList();
                var more = Find($"More {day:yyyyMMdd}");
                var hidden = more == null ? 0 : int.Parse(Texts(more).Single().TrimStart('+'));
                Check(missing.Count <= hidden, $"{day:d MMMM} doesn't have {string.Join(", ", missing.Select(t => t.Name))}, and says that {hidden} are hidden");
                if (missing.Count == 0 || hasList) continue;
                hasList = true;
                foreach (var wait in Press(more!)) yield return wait;
                var words = Texts(Overlay.Root);
                ModMenu.Close();
                yield return Wait.Pause(Calm);
                foreach (var one in missing) Check(words.Contains(one.Name), $"the list of {day:d MMMM} doesn't have {one.Name}");
            }
            if (month < 12)
                foreach (var wait in Press(Part("Month next"))) yield return wait;
        }
        Check(seen.Count > 0, "the calendar is empty");
    }

    private static IEnumerable<Wait> National()
    {
        Set(PlusTests.Mod, "QPWorldCup", false);
        foreach (var wait in Open()) yield return wait;
        Check(Starting("Poster national").Length == 0, "a national event has a poster while national events are off");
        try
        {
            CupScreens.StageCup(locked: false, masters: true); // On its own clock, a month before the Nations Masters.
            foreach (var wait in Open()) yield return wait;
            var near = NationalPoster("Masters");
            Check(Find(near) != null, "the Nations Masters isn't among the first posters a month before it");
            Check(Texts(Part(near)).Contains("Nations Masters"), "the poster has another name");
            foreach (var wait in Press(Part(near))) yield return wait;
            yield return NationalMatchDayTests.InternationalReady();

            Set(PlusTests.Mod, "QPWorldCup", false);
            foreach (var wait in Open()) yield return wait;
            Check(Starting("Poster national").Length == 0, "the poster is still there after the option was turned off");
            CupScreens.Restore();

            // In May, with the Nations Masters still half a year away and without dates.
            Set(PlusTests.Mod, "QPMasters", true);
            CupScreens.StageCup(locked: false, small: "MayCup");
            foreach (var wait in Open()) yield return wait;
            near = NationalPoster("MayCup");
            Check(Find(near) != null, "the May Cup isn't among the first posters a month before it");
            Check(Texts(Part(near)).Contains("May Cup"), $"the poster of the May Cup says {string.Join(" | ", Texts(Part(near)))}");
            foreach (var wait in Show(NationalPoster("Masters"), "the Nations Masters")) yield return wait;
            var words = Texts(Part(NationalPoster("Masters")));
            Check(words.Contains("Nations Masters") && words.Contains("Nov/Dec"), $"the poster of an event without dates says {string.Join(" | ", words)}");
        }
        finally
        {
            CupScreens.Restore();
            CupScreens.CloseMessages();
        }

        // In the year of the staged event.
        static string NationalPoster(string which) => $"Poster national {which} {CupScreens.Date.Year}";
    }

    private static IEnumerable<Wait> NewDay()
    {
        var small = Coming(TournamentType.T2, 1)[0];
        foreach (var wait in Open()) yield return wait;
        var usual = OnStage.Id;
        var big = Coming(TournamentType.T1, 3).Last(t => t.Id != usual); // The next one can be on the stage by itself a day later.
        foreach (var wait in Show(big)) yield return wait;
        foreach (var wait in Press(Part(Poster(big)))) yield return wait;
        Check(OnStage.Id == big.Id, "the picked tournament isn't on the stage");
        foreach (var wait in Unfold(small)) yield return wait;
        foreach (var wait in Open()) yield return wait;
        Check(IsWide(small), "the poster folded on the same day");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        foreach (var wait in Open()) yield return wait;
        Check(Starting("Poster ").All(r => r.sizeDelta.x < 300f), "a poster is still unfolded on the next day");
        Check(OnStage.Id != big.Id, "the tournament picked yesterday is still on the stage");
    }

    private static IEnumerable<Wait> BothTeams()
    {
        IsFree();
        var (one, academy) = (Coming(TournamentType.T2, 1)[0], Experiments.Academy());
        Set(Mod, "BothTeamsTogether", true);
        one.State = TournamentState.Registration;
        foreach (var team in new[] { Club, academy }) one.AddParticipant(team.Id);
        Check(one.IsParticipant && one.IsAcademyParticipant, "the game doesn't have both teams in");
        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Unfold(one)) yield return wait;
        ButtonOf("Withdraw");
        foreach (var wait in Press(ButtonOf("Withdraw the academy"))) yield return wait;
        PopupCreator.Instance._popupYesNo.ClickButtonYes();
        yield return Wait.Pause(Calm);
        Check(one.IsParticipant && !one.IsAcademyParticipant, "the wrong team was withdrawn");
    }

    private static IEnumerable<Wait> EarlierYears()
    {
        foreach (var wait in Open(Calendar)) yield return wait;
        SkipIf(Statistics.FirstYear >= Today.Year, "the career began this year");
        foreach (var wait in Press(Part("Earlier years"))) yield return wait;
        IsGames("after the click");
        GamePages.OpenTournament(ThisYear()[0]);
        yield return Wait.Pause(1f);
        Check(GamePages.Current != "tournaments", "the page of the tournament didn't open");
        MainWindows._instance.GoBack();
        yield return Wait.Pause(1f);
        IsGames("after Back from a tournament");
        foreach (var wait in Visit()) yield return wait;
        yield return Wait.Until(() => Find("TournamentCalendar") != null, "Quality's page after another one was open", 10f);

        static void IsGames(string when) => Check(GamePages.Current == "tournaments" && Page == null && GamePartsTests.IsSeen(Window._monthTxt), $"the game's own page isn't there {when}");
    }

    // The command

    private static IEnumerable<Wait> Command(string[] words)
    {
        // The question of Quality Plus waits in a career that was just opened, and no page opens behind a window.
        PlusAnswer.Yes();
        ModMenu.Close();
        yield return Wait.Pause(Calm);
        if (words.FirstOrDefault() == "cost")
        {
            foreach (var wait in Cost()) yield return wait;
            yield break;
        }
        var (tab, name) = (Season, "");
        for (var i = 0; i < words.Length; i++)
            switch (words[i])
            {
                case "season": tab = Season; break;
                case "winners": tab = Winners; break;
                case "calendar": tab = Calendar; break;
                case "pick" when i + 1 < words.Length: // A name can have several words, so it comes last.
                    name = string.Join(' ', words[(i + 1)..]);
                    i = words.Length;
                    break;
                default: throw new TestFailed("use " + Usage);
            }
        foreach (var wait in Open(tab)) yield return wait;
        if (name == "") yield break;
        var all = ThisYear().Where(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.State == TournamentState.Finished ? 1 : 0).ToList();
        if (all.Count == 0) throw new TestFailed($"no tournament of this year is called {name}");
        if (tab == Season)
        {
            if (OnStage.Id == all[0].Id) yield break;
            foreach (var wait in Show(all[0])) yield return wait;
            if (IsBig(all[0]) || !IsWide(all[0]))
                foreach (var wait in Press(Part(Poster(all[0])))) yield return wait;
            yield break;
        }
        var part = all.Select(t => Find($"{(tab == Winners ? "Cup" : "Line")} {t.Id}")).FirstOrDefault(p => p != null) ?? throw new TestFailed($"{name} isn't on this tab");
        foreach (var wait in Press(part)) yield return wait;
    }

    private static readonly List<double> Spent = new();
    private static bool _isTimed;

    private static void Began(out long __state) => __state = Stopwatch.GetTimestamp();
    private static void Ended(long __state) => Spent.Add((Stopwatch.GetTimestamp() - __state) * 1000d / Stopwatch.Frequency);

    /// <summary>Only what Quality draws, on the tab Season. The game fills its own page before that, with or without ours.</summary>
    private static IEnumerable<Wait> Cost()
    {
        const int times = 10;
        if (!_isTimed)
        {
            var draw = AccessTools.Method(AccessTools.TypeByName("Quality.TournamentsPage"), "Draw") ?? throw new TestFailed("Quality.TournamentsPage.Draw is gone");
            new Harmony(Plugin.Id + ".tournamentspagecost").Patch(draw, prefix: new HarmonyMethod(typeof(TournamentsPageTests), nameof(Began)), postfix: new HarmonyMethod(typeof(TournamentsPageTests), nameof(Ended)));
            _isTimed = true;
        }
        var later = new List<double>();
        for (var i = 0; i <= times; i++)
        {
            Spent.Clear();
            foreach (var wait in Open()) yield return wait;
            Check(Spent.Count > 0, "the page wasn't drawn");
            if (i == 0) TestCommands.Print($"first opening {Spent[0]:0.0} ms, drawn {Spent.Count} times");
            else later.Add(Spent[0]);
        }
        later.Sort();
        TestCommands.Print($"{times} later openings: {later[times / 2]:0.0} ms in the middle, {later[^1]:0.0} ms at most");
    }
}
