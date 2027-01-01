using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.ComingUpTests;
using static QualityLib.TestTools.CupScreens;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;
using static QualityLib.TestTools.WorldCupTests;

namespace QualityLib.TestTools;

/// <summary>
/// The day of a national match and where the player finds the event, for the World Cup and the Nations Masters. Only the events are on a made-up
/// clock, so Continue is the game's own, on the career's real day, and that day must still be there afterwards.
/// </summary>
internal static class NationalMatchDayTests
{
    private const string PageName = "eskimodev.quality.world-cup";
    internal const string InternationalPage = "eskimodev.quality.international";

    internal static void Register()
    {
        TestCommands.Register("cswcday", "cswcday [masters] popup|own|skip|list|home|results|title|offer|daily|news|cancel: shows what a national event adds to the game. Don't save.", Command);
        foreach (var masters in new[] { false, true })
        {
            Add("Continue opens the game's window, and leaving it keeps the day", masters, true, Continues);
            Add("the Continue button says so before it is pressed", masters, true, Captions);
            Add("the window says who plays and leads to the squad", masters, true, ToSquad);
            Add("the quick result counts only for the event", masters, true, Quick);
            Add("Play match starts the national match", masters, true, Plays);
            Add("Quality's own window when the game's can't be used", masters, true, OwnWindow);
            Add("a skip stops and says why", masters, true, SkipStops);
            Add("an error doesn't pass the match", masters, true, Fails);
            Add("a failed calculation doesn't trap Continue", masters, true, CalculateFails);
            Add("a skip must pass the date to play our final", masters, true, SkippedFinal);
            Add("a row and days on Tournaments", masters, true, () => Listed(masters));
            Add("Home", masters, true, () => OnHome(masters));
            Add("Home keeps the event clear of a Major", masters, true, Apart);
            Add("the title of the page", masters, true, () => Titles(masters));
            Add("every letter opens the page", masters, false, () => Letters(masters));
            Add("International job offer", masters, false, () => OfferOnPage(masters));
            Add("International on match day", masters, true, () => CoachOnPage(masters));
        }
        Add("Continue retries a failed draw before asking", false, false, () => RetryDraw(false));
        Add("a persistent draw failure holds Continue once", false, false, () => RetryDraw(true));
        Add("a player link ends the preview", false, true, PlayerLink);
        Add("the year survives Renew and December stops the calendar", false, true, CalendarYear);

        static void Add(string name, bool masters, bool locked, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn($"national match day, {(masters ? "masters" : "world cup")}: {name}", PlusTests.Mod, () => LoanContractDateTests.WithCleanCareer(() => Staged(masters, locked, run)), fresh: true);
    }

    private static IEnumerable<Wait> Staged(bool masters, bool locked, Func<IEnumerable<Wait>> run)
    {
        try
        {
            Situation.Clear(); // Nothing of the club may hold up the day first.
            StageCup(locked, masters);
            if (locked && masters) Date = MastersFirst; // The World Cup locks on its first match day.
            foreach (var wait in run()) yield return wait;
        }
        finally
        {
            Restore();
            CloseMessages();
        }
    }

    private static PopupStartDebugMatch Window => PopupCreator.Instance._debugMatch;
    private static bool IsOpen => Ask("CupPopup", "get_IsOpen") is true;
    private static int Played => Rows(Cup, "Results").Count;
    private static string Event(bool masters) => masters ? "Nations Masters" : "CSWC";
    private static string Title => MainWindows._instance._nameWindow.text;
    private static void CloseScore() => (AccessTools.Field(Of("CupMatch"), "_open").GetValue(null) as NativeWindow)?.Close();

    /// <summary>The game's own Continue. It must stop on the same day.</summary>
    private static IEnumerable<Wait> Continue(bool skip = false)
    {
        SkipIf(GlobalValues.TodayMatches.Snapshot().Any(m => !m.IsMatchOver && (DataTeam.IsOwnedByUser(m.Team1Id) || DataTeam.IsOwnedByUser(m.Team2Id))), "the club has a match today, which comes first");
        var day = GlobalValues.CurrentDate.Date.Ticks; // CurrentDate is also a clock that moves by minutes.
        CalendarController.Instance.ClickContinue(skip);
        yield return Wait.Pause(0.1f);
        yield return Wait.Until(() => CalendarController.Instance is { IsDayInProgress: false } && !Skips.IsSkipping, "the day to stop", 30f);
        Same(day, GlobalValues.CurrentDate.Date.Ticks, "the date after Continue on a national match day");
    }

    private static IEnumerable<Wait> OpenWindow()
    {
        foreach (var wait in Continue()) yield return wait;
        yield return Wait.Until(() => IsOpen, "the game's window for the national match", 10f);
        yield return Wait.Pause(0.5f);
    }

    /// <summary>Nothing of the national teams is left, and the career can be saved.</summary>
    private static void CheckClean(string when)
    {
        Check(CupLiveTests.Loan == null && !CupLiveTests.IsThere(CupLiveTests.One) && !CupLiveTests.IsThere(CupLiveTests.Two), $"a national team is still there {when}");
        Check(GlobalValues.CurrentMatch == null && GlobalValues.SuspendedUserMatch == null && !GlobalValues.WatchingMatch, $"the match is still there {when}");
        Check(Ask("CupLive", "MaySave") is true, $"saving is blocked {when}");
    }

    private static IEnumerable<Wait> Continues()
    {
        var before = WorldCupSnapshot.Take();
        for (var i = 0; i < 2; i++) // Continue asks again after the window was left.
        {
            foreach (var wait in OpenWindow()) yield return wait;
            Same(CupLiveTests.One, Window._currentMatch.Team1Id, "the first team");
            Same(CupLiveTests.Two, Window._currentMatch.Team2Id, "the second team");
            Same(Event(Read<bool>(Cup, "IsMasters")), Window._title.text, "the name of the event");
            Same(0, Played, "results while the window is open");
            Window.Close();
            yield return Wait.Pause(0.5f);
            Check(!IsOpen, "the window is still open");
            CheckClean("after closing the window");
        }
        CupLiveTests.CheckCareer(before);
        SaveNow();
        Same(0, Errors.Take().Count, "errors while saving");
        Same(0, Played, "results after leaving the window twice");
    }

    /// <summary>The game's words for a day with a match of the club, only while the national match waits.</summary>
    private static IEnumerable<Wait> Captions()
    {
        SkipIf(GlobalValues.TryGetTodayMatch(out _), "the club has a match today, which has the same caption");
        var (usual, match) = (CreatorDataEmails.Emails.Continue, CreatorDataEmails.Emails.PlayMatch);
        Check(usual != match, "both captions are the same, so this proves nothing");
        static string Text() => CalendarController.Instance._continueText.text;
        Pass(); // As at the start of the day.
        Same(match, Text(), "the caption before Continue");
        CalendarController.Instance.SetButtonActive(true); // The game writes it again.
        Same(match, Text(), "the caption after the game's own refresh");
        foreach (var wait in OpenWindow()) yield return wait;
        Window.Close();
        yield return Wait.Pause(0.5f);
        Same(match, Text(), "the caption after the window was left");

        Set(PlusTests.Mod, "QPWorldCup", false);
        Same(usual, Text(), "the caption with the events off");
        Set(PlusTests.Mod, "QPWorldCup", true);
        Same(match, Text(), "the caption with the events on again");
        PlayDay();
        Same(usual, Text(), "the caption after the match");
    }

    private static IEnumerable<Wait> ToSquad()
    {
        var us = Rows(Cup, "Field").Cast<object>().Single(t => Field(t, "Country").Equals(Field(Cup, "Coach")));
        List<string> Ids(string cut) => Rows(us, "Players").Cast<object>().Where(p => Field(p, "Cut").ToString() == cut).Select(p => (string)Field(p, "Id")).ToList();
        SkipIf(Ids("Substitute").Count == 0, "our country has no substitute");
        var (starter, substitute) = (DataPlayers.Get(Ids("Selected")[0]), DataPlayers.Get(Ids("Substitute")[0]));
        substitute.PhysicalStatus.CurrentStatus = PhysicalStatusType.Active;
        foreach (var wait in OpenWindow()) yield return wait;
        Same("Open squad", Window._t1ErsRank.text, "the words below our country while all are fit");
        Window.Close();
        yield return Wait.Pause(0.5f);
        Check(Window._t1ErsRank.GetComponent<Button>() == null, "the game's window keeps our link after it was closed");

        starter.PhysicalStatus.CurrentStatus = PhysicalStatusType.Injured;
        foreach (var wait in OpenWindow()) yield return wait;
        Same($"{substitute.Nick} plays for {starter.Nick}", Window._t1ErsRank.text, "the words below our country");
        var five = Window._currentMatch.Team1.MainSquad;
        Check(five.Contains(substitute.Id) && !five.Contains(starter.Id), "the window shows the wrong five");
        NativeTests.Press(Window._t1ErsRank.rectTransform);
        yield return Wait.Until(() => GamePages.Current == PageName && Named("Cup player").Length == 5, "the squad from the window", 10f);
        Check(!IsOpen, "the window is still open");
        CheckClean("after the way to the squad");
    }

    private static IEnumerable<Wait> Quick()
    {
        var before = WorldCupSnapshot.Take();
        foreach (var wait in OpenWindow()) yield return wait;
        Window.FastResult();
        yield return Wait.Until(() => Named("Cup score").Length == 1, "the result", 10f);
        var games = Read<bool>(Cup, "IsMasters") ? 4 : FirstRound(Cup);
        Same(games, Played, "matches of the day");
        Check(!IsOpen, "the window is still open");
        CheckClean("after the quick result");
        CupLiveTests.CheckCareer(before);
        CloseScore();
        // The day is free now, and nothing is played or asked again.
        var leaving = new DayAdvancing();
        Pass(leaving);
        Check(!leaving.Stopped, "Continue still stops after the match");
        Same(games, Played, "matches after Continue");
    }

    private static IEnumerable<Wait> Plays()
    {
        var before = WorldCupSnapshot.Take();
        foreach (var wait in OpenWindow()) yield return wait;
        var block = new Harmony(Plugin.Id + ".blockday");
        try
        {
            block.Patch(AccessTools.Method(typeof(SceneController), nameof(SceneController.LoadScene)), prefix: new HarmonyMethod(typeof(CupLiveTests), nameof(CupLiveTests.NoScene)));
            Window.StartSimulation();
            Check(CupLiveTests.Loan is { } loan && Field(loan, "Preview") is false,"Play match didn't start the national match");
            yield return Wait.Until(() => CupLiveTests.Loan == null, "the career to get everything back", 10f);
        }
        finally
        {
            block.UnpatchSelf();
            if (CupLiveTests.Loan != null) Ask("CupLive", "End");
        }
        CheckClean("after a match that never loaded");
        CupLiveTests.CheckCareer(before);
        Same(0, Played, "results of a match that never loaded");
    }

    private static IEnumerable<Wait> OwnWindow()
    {
        var ready = AccessTools.Field(Of("CupPopup"), "_ready");
        try
        {
            ready.SetValue(null, false);
            foreach (var wait in Continue()) yield return wait;
            yield return Wait.Until(() => Named("Cup choice").Length == 1, "Quality's own window", 10f);
            Check(!IsOpen, "both windows are open");
            Same(1, Named("Cup choice watch").Length, "buttons to watch");
            CheckClean("with Quality's own window");
            (AccessTools.Field(Of("CupPopup"), "_own").GetValue(null) as NativeWindow)!.Close();
            yield return Wait.Pause(0.3f);
            foreach (var wait in Continue()) yield return wait;
            yield return Wait.Until(() => Named("Cup choice calculate").Length == 1, "the window again", 10f);
            Same(0, Played, "results before the choice");
            Named("Cup choice calculate").Single().GetComponent<Button>().onClick.Invoke();
            yield return Wait.Until(() => Named("Cup score").Length == 1, "the result", 10f);
            CloseScore();
        }
        finally { ready.SetValue(null, true); }
    }

    private static IEnumerable<Wait> SkipStops()
    {
        foreach (var wait in Continue(skip: true)) yield return wait;
        Same(0, Played, "results after the skip stopped");
        var words = Read<bool>(Cup, "IsMasters") ? "plays in the Nations Masters today." : "plays in the CSWC today.";
        yield return Wait.Until(() => PlusTests.Visible(words) == 1, "the message why the skip stopped", 5f);
        Check(PlusTests.Visible("Match day") == 1, "the message has no button to the match");
        yield return Wait.Until(() => IsOpen, "the window for the match after the skip", 10f);
        Window.Close();
        yield return Wait.Pause(0.5f);
        CheckClean("after the skip");

        // More skips on the same day stop again, but don't add the message again.
        for (var i = 0; i < 3; i++)
        {
            foreach (var wait in Continue(skip: true)) yield return wait;
            yield return Wait.Until(() => IsOpen, "the window after another skip", 10f);
            Window.Close();
            yield return Wait.Pause(0.3f);
            Check(PlusTests.Visible(words) <= 1, $"the message is there {PlusTests.Visible(words)} times after {i + 2} skips");
        }

        // It goes with the match, long before its 20 seconds are over.
        Ask("CupPopup", "Forget"); // As in a career that was just opened, so that it is said once more.
        CloseMessages();
        yield return Wait.Until(() => PlusTests.Visible(words) == 0, "the old message to go away", 3f);
        foreach (var wait in Continue(skip: true)) yield return wait;
        yield return Wait.Until(() => PlusTests.Visible(words) == 1, "the message in another career", 5f);
        yield return Wait.Until(() => IsOpen, "the window in another career", 10f);
        Window.Close();
        yield return Wait.Pause(0.3f);
        Same(1, PlusTests.Visible(words), "messages while the match still waits");
        PlayDay();
        yield return Wait.Until(() => PlusTests.Visible(words) == 0, "the message to go once the match is played", 2f);
    }

    private static bool Throw() => throw new InvalidOperationException("national match day test");

    /// <summary>With the reading of the match broken, the day is held once with a message, and not for ever.</summary>
    private static IEnumerable<Wait> Fails()
    {
        var harmony = new Harmony(Plugin.Id + ".failday");
        try
        {
            harmony.Patch(AccessTools.Method(Of("CupPopup"), "Ask"), prefix: new HarmonyMethod(typeof(NationalMatchDayTests), nameof(Throw)));
            var day = new DayAdvancing();
            Pass(day);
            Check(day.Stopped && Played == 0, "an error passed the match");
            if (!GlobalValues.TryGetTodayMatch(out _))
                Same(CreatorDataEmails.Emails.Continue, CalendarController.Instance._continueText.text, "the caption after the warning");
            var again = new DayAdvancing();
            Pass(again);
            Check(!again.Stopped && Played == 0, "the second Continue stopped again or calculated before leaving");
        }
        finally { harmony.UnpatchSelf(); }
        var errors = Errors.Take();
        Check(errors.Count > 0 && errors.All(e => e.Contains("national match day test")), $"other errors: {string.Join(" | ", errors)}");
        yield return Wait.Until(() => PlusTests.Visible("Something went wrong with today's national match.") == 1, "the message about the error", 5f);
    }

    /// <summary>A match that can't be calculated is told once, and the next Continue goes on without it instead of asking again.</summary>
    private static IEnumerable<Wait> CalculateFails()
    {
        var harmony = new Harmony(Plugin.Id + ".failcalculate");
        try
        {
            harmony.Patch(AccessTools.Method(Of("CupSeries"), "Play"), prefix: new HarmonyMethod(typeof(NationalMatchDayTests), nameof(Throw)));
            Ask("WorldCup", "Calculate", Cup, Date);
            Same(0, Played, "results of a round that failed");
            var day = new DayAdvancing();
            Pass(day);
            Check(!day.Stopped && Played == 0, "Continue asks about the same match again");
        }
        finally { harmony.UnpatchSelf(); }
        var errors = Errors.Take();
        Check(errors.Count > 0 && errors.All(e => e.Contains("national match day test")), $"other errors: {string.Join(" | ", errors)}");
        yield return Wait.Until(() => PlusTests.Visible("Something went wrong with today's national match.") == 1, "the message about the error", 5f);
    }

    // The staged dates have no corresponding club schedule in a new career.
    private static bool FreeCalendar(ref List<(DateTime, DateTime)> __result)
    {
        __result = new();
        return false;
    }

    private static Harmony StagedCalendar()
    {
        var harmony = new Harmony(Plugin.Id + ".daycalendar");
        harmony.Patch(AccessTools.Method(Of("CupBook"), "Taken"), prefix: new HarmonyMethod(typeof(NationalMatchDayTests), nameof(FreeCalendar)));
        return harmony;
    }

    private static IEnumerable<Wait> RetryDraw(bool persistent)
    {
        OfferTo(Cup, 17); // It has a match on 2 January.
        Check(Ask("WorldCup", "Answer", true) is true, "no job to accept");
        Date = January;
        Pass();
        Date = January.AddDays(1);
        var calendar = StagedCalendar();
        var fault = new Harmony(Plugin.Id + ".faildraw");
        try
        {
            try
            {
                fault.Patch(AccessTools.Method(Of("CupEdition"), "Draw"), prefix: new HarmonyMethod(typeof(NationalMatchDayTests), nameof(Throw)));
                Pass();
                if (persistent)
                {
                    var first = new DayAdvancing();
                    var second = new DayAdvancing();
                    Pass(first);
                    Pass(second);
                    Check(first.Stopped && !second.Stopped && Played == 0, "the undrawn Cup didn't hold Continue just once");
                }
            }
            finally { fault.UnpatchSelf(); }
            var errors = Errors.Take();
            Check(errors.Count > 0 && errors.All(e => e.Contains("national match day test")) && Read<bool>(Cup, "Open"), "the draw didn't fail as expected");
            if (persistent)
            {
                yield return Wait.Until(() => PlusTests.Visible("Something went wrong with today's national match.") == 1, "the warning before the draw", 5f);
                yield break;
            }
            foreach (var wait in OpenWindow()) yield return wait;
            Check(!Read<bool>(Cup, "Open") && Played == 0, "Continue failed to draw or played the first round");
            Window.Close();
        }
        finally { calendar.UnpatchSelf(); }
    }

    private static IEnumerable<Wait> SkippedFinal()
    {
        var cup = Cup;
        Date = Read<DateTime>(cup, "Last").AddDays(-1);
        PlayDay();
        // Coach a finalist regardless of how the staged country did.
        var finalist = Rows(cup, "Results").Cast<object>().First(m => (int)Field(m, "Day") == 7);
        AccessTools.Field(cup.GetType(), "Coach").SetValue(cup, Field(finalist, "Winner"));
        Date = Date.AddDays(1);
        Set(PlusTests.Mod, "SkipWorldCup", true);
        foreach (var wait in OpenList(Date)) yield return wait;
        var name = Event(Read<bool>(cup, "IsMasters"));
        var playing = RowOf(name);
        CupActionTests.Skipping(() =>
        {
            Pass();
            var leaving = new DayAdvancing();
            Pass(leaving);
            Check(!leaving.Stopped && Cup == cup && Call(cup, "OurDay", 8) is true, "the final didn't wait on the landing date");
            Check(!CupScreens.Letters.Any(e => e.Author.AuthorId.EndsWith(".8") || e.Author.AuthorId.EndsWith(".0")), "early final mail");
            Date = Date.AddDays(1);
            Pass();
        });
        Check(Rows(Book, "History").Contains(cup) && Field(cup, "End").ToString() == "Finished", "the final wasn't archived");
        Same(1, Rows(cup, "Results").Cast<object>().Count(m => (int)Field(m, "Day") == 8), "finals");
        Check(Letter(8).Subject.Length > 0 && Letter(0).BodyBeforeContent.Contains("Final:"), "missing final report or champions");
        yield return Wait.Until(() => playing == null && Named("Cup tournament").Length > 0, "Tournaments to replace the ongoing row after the final", 5f);
        RowOf(name);
    }

    private static IEnumerable<Wait> PlayerLink()
    {
        PlayDay();
        // The loser of the first match, 17 against 32, plays again the next day.
        AccessTools.Field(Of("CupEdition"), "Coach").SetValue(Cup, Read<string>(Rows(Cup, "Results")[0]!, "Loser"));
        Date = Date.AddDays(1);
        Pass();
        foreach (var wait in OpenWindow()) yield return wait;
        Window.ToggleTeam1Wing();
        yield return Wait.Until(() => Window._t1HistoryContent.GetComponentsInChildren<HomeMatchObj>().Length == 1, "the first result", 5f);
        Window._t1HistoryContent.GetComponentsInChildren<HomeMatchObj>().Single().OnShowMatchDetails();
        yield return Wait.Until(() => Named("Cup figures").Length > 0, "the score with players", 5f);
        Check(IsOpen && CupLiveTests.Loan != null, "the preview had already closed");
        Named("Cup figures").First().GetComponent<Button>().onClick.Invoke();
        CheckClean("on clicking the player");
        yield return Wait.Until(() => Active<global::Player>().Any(p => p._player != null), "the player's page", 5f);
        Check(!IsOpen, "the preview covered the player's page");
    }

    // Tournaments

    private static global::Tournaments Tournaments => Active<global::Tournaments>().Single();

    /// <summary>Turns the calendar of the open Tournaments page to a month. Another year also fills the list again.</summary>
    internal static IEnumerable<Wait> TurnTo(DateTime month)
    {
        var page = Tournaments;
        var now = new DateTime(GlobalValues.CurrentDate.Ticks);
        var months = (month.Year - now.Year) * 12 + month.Month - now.Month;
        if (page.showingMonth != months) page.ChangeMonth(months - page.showingMonth);
        yield return Wait.Pause(1.5f); // The rows come over several frames.
        Same(month.Year, page._selectedYear, "the year of the list");
    }

    private static IEnumerable<Wait> OpenList(DateTime month)
    {
        ModMenu.Close();
        Set(PlusTests.Mod, "TournamentsPage", false); // This is about the rows on the game's own page.
        GamePages.Open("tournaments");
        yield return PageReady("tournaments", 1f);
        foreach (var wait in TurnTo(month)) yield return wait;
    }

    private static RectTransform RowOf(string name) =>
        Named("Cup tournament").SingleOrDefault(r => r.GetComponentsInChildren<TMP_Text>().Any(t => t.text == name)) ?? throw new TestFailed($"{name} isn't in the list of tournaments");

    private static IEnumerable<Wait> CalendarYear()
    {
        var now = new DateTime(GlobalValues.CurrentDate.Ticks);
        var previous = new DateTime(now.Year - 1, 1, 1);
        Rows(Book, "History").Add(Make("CupEdition", Saved(new { Year = previous.Year, End = 1 })));
        foreach (var wait in OpenList(previous)) yield return wait;
        RowOf(Event(false));
        Tournaments.Renew();
        yield return Wait.Pause(1.5f);
        Same(previous.Year, Tournaments._selectedYear, "year after Renew");
        RowOf(Event(false));
        Check(Named("Cup day").Length >= 7, "missing January marks after Renew");

        foreach (var wait in TurnTo(new DateTime(now.Year, 11, 1))) yield return wait;
        var arrow = Tournaments.calendar_rightBt;
        var click = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        Check(arrow.IsInteractable(), "the November arrow is disabled");
        arrow.OnPointerClick(click);
        yield return Wait.Pause(0.5f);
        Same(12 - now.Month, Tournaments.showingMonth, "December after the right arrow");
        Check(!arrow.interactable, "the calendar allows January of next year");
        var offset = Tournaments.showingMonth;
        arrow.OnPointerClick(click);
        Same(offset, Tournaments.showingMonth, "December after the right arrow");
    }

    private static IEnumerable<Wait> Listed(bool masters)
    {
        var month = masters ? new DateTime(2027, 11, 1) : January;
        var before = WorldCupSnapshot.Take();
        foreach (var wait in OpenList(month)) yield return wait;
        var row = RowOf(Event(masters));
        var texts = row.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToList();
        Check(texts.Contains(masters ? "30.11 - 02.12" : "02.01 - 10.01"), $"the dates are wrong: {string.Join(" | ", texts)}");
        Same(1, row.GetComponentsInChildren<RectTransform>().Count(r => r.name == "Cup logo"), "logos in the row");
        Same(0, row.GetComponentsInChildren<TournamentsRow>(true).Length, "rows the game could take for its own");
        var days = Named("Cup day").Length;
        Check(days >= (masters ? 1 : 9), $"only {days} days are marked");

        // Another month and back makes the same marks again, and not twice.
        foreach (var wait in TurnTo(month.AddMonths(masters ? -3 : 3))) yield return wait;
        Same(0, Named("Cup day").Length, "marks three months away");
        foreach (var wait in TurnTo(month)) yield return wait;
        Same(days, Named("Cup day").Length, "marks after coming back");
        RowOf(Event(masters));
        CupLiveTests.CheckCareer(before); // Also counts the tournaments of both years in the game's data.

        RowOf(Event(masters)).GetComponentsInChildren<Button>().First().onClick.Invoke();
        yield return InternationalReady();
        yield return Wait.Pause(0.5f);
        Same("International", Title, "the title after Details");
        foreach (var wait in CupPageTests.PressTab("Events")) yield return wait;
        NativeTests.Press(Named(masters ? "International Masters" : "International WorldCup").Single());
        yield return Wait.Until(() => GamePages.Current == PageName && Title == Event(masters), "the event from International", 10f);
        Same(Event(masters), Title, "the title of the page");
    }

    // Home

    /// <summary>Where the words of a part are, in the measure of the page. They count as wide as they are and not as their box. Our logo is words too.</summary>
    private static (float Left, float Right, float Bottom, float Top) Seen(RectTransform part)
    {
        var page = HomeMatchesTests.Page.transform;
        var (left, right, bottom, top) = (float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
        foreach (var text in part.GetComponentsInChildren<TMP_Text>().Where(t => t.enabled && t.color.a > 0f && !string.IsNullOrWhiteSpace(t.text)))
        {
            text.ForceMeshUpdate(true, false);
            foreach (var at in new[] { text.textBounds.min, text.textBounds.max }.Select(p => page.InverseTransformPoint(text.transform.TransformPoint(p))))
                (left, right, bottom, top) = (Mathf.Min(left, at.x), Mathf.Max(right, at.x), Mathf.Min(bottom, at.y), Mathf.Max(top, at.y));
        }
        Check(left < right && bottom < top, $"nothing of {part.name} can be seen");
        return (left, right, bottom, top);
    }

    private static void CheckApart(RectTransform ours, IEnumerable<HomeTourneyIcon> game, string when)
    {
        var a = Seen(ours);
        foreach (var icon in game)
        {
            var b = Seen(icon.GetComponent<RectTransform>());
            Check(a.Right <= b.Left + 1f || b.Right <= a.Left + 1f || a.Top <= b.Bottom + 1f || b.Top <= a.Bottom + 1f,
                $"{ours.name} at {a} is drawn over {icon.titleTxt?.text} at {b} {when}");
        }
    }

    private sealed class InfoLog : BepInEx.Logging.ILogListener
    {
        internal readonly List<string> Lines = new();
        public BepInEx.Logging.LogLevel LogLevelFilter => BepInEx.Logging.LogLevel.Info;
        public void LogEvent(object sender, BepInEx.Logging.LogEventArgs e)
        {
            if (e.Level == BepInEx.Logging.LogLevel.Info) Lines.Add($"{e.Data}");
        }
        public void Dispose() { }
    }

    /// <summary>The Major and the game's upcoming tournaments with long names, and ours clear of all of them.</summary>
    private static IEnumerable<Wait> Apart()
    {
        Set(PlusTests.Mod, "Home:Arranged", false);
        foreach (var wait in ReopenHome()) yield return wait;
        yield return Wait.Pause(0.5f);
        var page = HomeMatchesTests.Page;
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var added = new DataTournament
        {
            Id = $"quality-major-{Guid.NewGuid():N}", Name = "PGL Singapore Major", Tier = TournamentType.Major,
            DateEnd = new(today.AddDays(40).Ticks) // The game counts back from it to the start.
        };
        var (tourneys, matches) = (page.nextTourneys, GlobalValues.TodayMatches);
        try
        {
            foreach (var count in new[] { 1, 2 })
            {
                var list = new Il2CppSystem.Collections.Generic.List<DataTournament>();
                for (var i = 0; i < count; i++) list.Add(added);
                page.nextTourneys = list;
                GlobalValues.TodayMatches = new();
                foreach (var again in new[] { "at first", "after a refresh" })
                {
                    page.SetupMatches();
                    page.SetupTourneys();
                    yield return Wait.Pause(0.3f);
                    Same("PGL Singapore Major", page.majorTourney.titleTxt.text, "the Major at the top");
                    CheckApart(Named("Cup on Home").Single(), new[] { page.majorTourney }, again);
                    if (page.upcomingTourneysHolder.gameObject.activeInHierarchy)
                        CheckApart(Named("Cup upcoming").Single(), page.upcomingTourneys.Where(i => i.gameObject.activeInHierarchy), $"with {count} {again}");
                }
            }
            // The line moves the Major, as after a change of the resolution.
            var place = page.majorTourney.GetComponent<RectTransform>();
            var before = Seen(Named("Cup on Home").Single()).Left - Seen(place).Right;
            place.localPosition -= new Vector3(150f, 0f, 0f);
            yield return Wait.Pause(0.2f);
            Check(Mathf.Abs(Seen(Named("Cup on Home").Single()).Left - Seen(place).Right - before) < 1f, "the event didn't move with the Major");
            place.localPosition += new Vector3(150f, 0f, 0f);

            // Without room it is left out, and the log says so.
            var line = place.parent;
            var log = new InfoLog();
            line.localPosition += new Vector3(5000f, 0f, 0f);
            BepInEx.Logging.Logger.Listeners.Add(log);
            try { Ask("CupHome", "Strip", page); }
            finally
            {
                BepInEx.Logging.Logger.Listeners.Remove(log);
                line.localPosition -= new Vector3(5000f, 0f, 0f);
            }
            Same(0, Named("Cup on Home").Length, "the event at the top without room for it");
            Same(1, log.Lines.Count(l => l.StartsWith("No room for the ")), "lines in the log about the missing room");
        }
        finally
        {
            page.nextTourneys = tourneys;
            GlobalValues.TodayMatches = matches;
        }
        foreach (var wait in ReopenHome()) yield return wait;
        yield return Wait.Pause(0.5f);
        Same(1, Named("Cup on Home").Length, "the event at the top after another page");
    }

    private static IEnumerable<Wait> OnHome(bool masters)
    {
        Set(PlusTests.Mod, "Home:Arranged", false); // The game's own lists first.
        foreach (var wait in ReopenHome()) yield return wait;
        yield return Wait.Pause(0.5f);
        var strip = Named("Cup on Home").Single();
        Check(strip.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "On now"), "the event at the top doesn't say that it is on");
        var logo = strip.GetComponentsInChildren<RectTransform>().SingleOrDefault(r => r.name == "Cup logo"); // Only finds what is switched on.
        Check(logo != null && logo.GetComponentsInParent<CanvasGroup>().All(g => !g.transform.IsChildOf(strip) || g.alpha > 0f), "the logo of the event at the top can't be seen");
        var caption = masters ? "Nations Masters" : "CSWC";
        Check(Active<Button>().Any(b => Caption(b).Equals(caption, StringComparison.OrdinalIgnoreCase)), "there is no button to the event on Home");
        var holder = HomeMatchesTests.Page.upcomingTourneysHolder;
        Same(holder.gameObject.activeInHierarchy ? 1 : 0, Named("Cup upcoming").Length, "the event under the upcoming tournaments, where the game shows them");

        foreach (var wait in OpenWindow()) yield return wait;
        Window.FastResult();
        yield return Wait.Until(() => Named("Cup score").Length == 1, "the quick result on Home", 10f);
        CloseScore();
        yield return Wait.Until(() => Named("Cup result").Length == 1, "the result without reopening Home", 5f);
        var result = Named("Cup result").Single();
        // HomeMatchObj.Setup combines the event and stage when the prefab has no separate name label.
        Check(result.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains(Event(masters))), "the result doesn't name the event");
        var height = HomeMatchesTests.Page.recentMatchesHolder.sizeDelta.y;
        Set(PlusTests.Mod, "QPWorldCup", false);
        yield return Wait.Until(() => Named("Cup result").Length + Named("Cup on Home").Length == 0, "Home to clear the event", 5f);
        Set(PlusTests.Mod, "QPWorldCup", true);
        yield return Wait.Until(() => Named("Cup result").Length == 1 && Named("Cup on Home").Length == 1, "Home to show the event again", 5f);
        foreach (var wait in ReopenHome()) yield return wait;
        yield return Wait.Pause(0.5f);
        Same(1, Named("Cup result").Length, "results after Home opened again");
        Same(height, HomeMatchesTests.Page.recentMatchesHolder.sizeDelta.y, "the height of the list after Home opened again");
        Named("Cup result").Single().GetComponent<HomeMatchObj>().OnShowMatchDetails();
        yield return Wait.Until(() => Named("Cup score").Length == 1, "the match after a click on its result", 5f);
        CloseScore();

        // What an arranged Home draws by itself.
        var game = HomeMatchesTests.Page.recentMatchesList?.Count ?? 0;
        foreach (var size in new[] { HomeSize.Small, HomeSize.Medium })
            HomeMatchesTests.Drawn(panel => HomeMatches.DrawResults(panel, size), (box, _) =>
            {
                HomeListTests.ToEnd(box);
                var rows = HomeMatchesTests.Parts(box, "Row");
                Same(Math.Min(20, game) + 1, rows.Length, $"results at {size}");
                Same(1, rows.Count(r => r.GetComponentsInChildren<TMP_Text>(true).Any(t => t.text.Contains(Event(masters)))), $"national results at {size}");
                return true;
            });

        Named("Cup on Home").Single().GetComponentsInChildren<Button>().Single(b => b.name == "Cup open").onClick.Invoke();
        yield return InternationalReady();
    }

    // The page and the letters

    private static IEnumerable<Wait> Show(string name, int year)
    {
        Ask("CupPage", "Open", Choice("CupEvent", name), year, Choice("CupPage+CupTab", "Overview"), null);
        yield return Wait.Until(() => GamePages.Current == PageName, "the event's page", 10f);
        yield return Wait.Pause(0.8f);
    }

    private static IEnumerable<Wait> Titles(bool masters)
    {
        Set(PlusTests.Mod, "QPMasters", true); // Both have a page then.
        foreach (var name in masters ? new[] { "Masters", "WorldCup", "Masters" } : new[] { "WorldCup", "Masters", "WorldCup" })
        {
            foreach (var wait in Show(name, masters && name == "Masters" ? 2027 : 2028)) yield return wait;
            Same(Event(name == "Masters"), Title, $"the title for {name}");
        }
    }

    private static IEnumerable<Wait> Letters(bool masters)
    {
        Pass();
        foreach (var wait in Opens(1)) yield return wait;
        Check(Ask("WorldCup", "Answer", false) is true, "the offer was gone");
        foreach (var wait in Opens(1)) yield return wait; // Answered, it still leads to the event.

        Date = masters ? MastersFirst.AddDays(-2) : January;
        Pass();
        var days = masters ? new[] { 5, 6, 7, 8 } : WideDays;
        var calendar = StagedCalendar();
        try
        {
            foreach (var day in days)
            {
                Date = masters ? MastersFirst.AddDays(day - 6) : OnDay(day);
                Pass();
                PlayDay();
            }
        }
        finally { calendar.UnpatchSelf(); }
        Same(days.Length + 2, CupScreens.Letters.Length, "the offer, daily letters and champions");
        foreach (var day in new[] { days[0], 8, 0 })
            foreach (var wait in Opens(day)) yield return wait;

        IEnumerable<Wait> Opens(int day)
        {
            foreach (var wait in OpenLetter(day)) yield return wait;
            Named("Cup open").Single().GetComponent<Button>().onClick.Invoke();
            yield return InternationalReady();
            yield return Wait.Pause(0.5f);
            Same("International", Title, $"the title from letter {day}");
        }
    }

    /// <param name="tab">Null for whichever is open.</param>
    internal static Wait InternationalReady(string? tab = null) => Wait.Until(() => GamePages.Current == InternationalPage && ModPages.IsShown
        && !ModPages.All.Single(p => p.Name == InternationalPage).Stale && Title == "International"
        && (tab == null ? new[] { "Overview", "Events", "Ranking", "History" } : new[] { tab }).Any(t => CupPageTests.OnInternational($"International {t}").Length == 1),
        $"International{(tab == null ? "" : $" with the tab {tab}")}", 15f);

    private static IEnumerable<Wait> OfferOnPage(bool masters)
    {
        Pass();
        yield return Wait.Pause(0.5f);
        var before = WorldCupSnapshot.Take();
        Check(GamePages.Open(InternationalPage), "International is missing");
        yield return InternationalReady();
        yield return Wait.Pause(0.6f);
        Same(5, Named("International starter").Length, "the five of the country that asks");
        Same(0, Named("Cup calculate").Length, "a match before the draw");
        NativeTests.Press(Named(masters ? "Cup decline" : "Cup accept").Single());
        yield return Wait.Until(() => Named("Cup accept").Length == 0, "the offer to close", 5f);
        Same(masters ? "Declined" : "Accepted", Field(Cup, "Job").ToString(), "the answer on International");
        Check(!MailPage.NeedsAnswer(Letter(1)), "Mail still asks after a reply on International");
        yield return InternationalReady("Overview");
        Same(masters ? 0 : 5, Named("International starter").Length, "the provisional squad");
        Same(masters ? 8 : 0, Named("International entrant").Length, "the countries of the next event after a no");
        Same(0, Named("Cup watch").Length, "a watch button before the draw");
        CupLiveTests.CheckCareer(before);
    }

    private static IEnumerable<Wait> CoachOnPage(bool masters)
    {
        yield return Wait.Pause(0.5f);
        var before = WorldCupSnapshot.Take();
        Check(GamePages.Open(InternationalPage), "International is missing");
        yield return InternationalReady();
        yield return Wait.Pause(0.6f);
        Same(5, Named("International starter").Length, "the locked five");
        var country = Translations.Country((string)Field(Cup, "Coach"));
        Check(HallOfFameTests.Texts(Named("International Overview").Single()).Any(t => t.Contains($"You coach {country}")), "our country isn't named at the top");
        Check(Named("Cup watch").Single().GetComponent<Button>().interactable, "watching today is disabled");
        NativeTests.Press(Named("Cup calculate").Single());
        yield return Wait.Until(() => Named("Cup score").Length == 1, "the calculated match from International", 5f);
        CloseScore();
        Same(masters ? 4 : FirstRound(Cup), Played, "one round calculated");
        yield return Wait.Pause(0.5f);
        Check(!Named("Cup calculate").Any(r => r.GetComponent<Button>().interactable), "a second match can be calculated today");
        CupLiveTests.CheckCareer(before);
    }

    // Pictures

    private static IEnumerable<Wait> Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        var masters = words.FirstOrDefault() == "masters";
        var screen = words.Skip(masters ? 1 : 0).FirstOrDefault() ?? "";
        Check(screen is "popup" or "own" or "skip" or "list" or "home" or "results" or "title" or "offer" or "daily" or "news" or "cancel", "use popup, own, skip, list, home, results, title, offer, daily, news or cancel");
        ModMenu.Close();
        Restore();
        if (screen is "offer" or "daily" or "news" or "cancel")
        {
            // The same letters as before, now with their button.
            foreach (var wait in TestCommands.Run($"cswcshow {(masters ? "masters " : "")}{(screen == "daily" ? "summary" : screen)}")) yield return wait;
            yield break;
        }
        StageCup(true, masters);
        if (masters) Date = MastersFirst;
        switch (screen)
        {
            case "popup":
                foreach (var wait in OpenWindow()) yield return wait;
                break;
            case "own":
                var ready = AccessTools.Field(Of("CupPopup"), "_ready");
                try
                {
                    ready.SetValue(null, false);
                    foreach (var wait in Continue()) yield return wait;
                    yield return Wait.Until(() => Named("Cup choice").Length == 1, "Quality's own window", 10f);
                }
                finally { ready.SetValue(null, true); }
                break;
            case "skip":
                foreach (var wait in Continue(skip: true)) yield return wait;
                yield return Wait.Until(() => IsOpen, "the window for the match", 10f);
                Window.Close();
                break;
            case "list":
                Set(PlusTests.Mod, "QPMasters", true); // In 2028 both events are in one list.
                foreach (var wait in OpenList(masters ? new DateTime(2027, 11, 1) : January)) yield return wait;
                break;
            case "home":
            case "results":
                if (screen == "results") PlayDay();
                foreach (var wait in ReopenHome()) yield return wait;
                break;
            case "title":
                foreach (var wait in Show(masters ? "Masters" : "WorldCup", masters ? 2027 : 2028)) yield return wait;
                break;
        }
        yield return Wait.Pause(1f);
    }
}
