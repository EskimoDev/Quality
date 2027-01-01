using System;
using System.Linq;
using HarmonyLib;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;
using static Quality.CupPage;

namespace Quality;

/// <summary>
/// The game's window before a match, for a match of the player's country. The game knows neither the teams nor the event, so whatever would write to
/// the career or look one of them up goes to the event instead. If anything about that window fails, a window of Quality's own asks the same.
/// Closing either leaves the day waiting.
/// </summary>
internal static class CupPopup
{
    private static readonly Harmony Hooks = new(QualityPlus.Id + ".popup"), Clock = new(QualityPlus.Id + ".popup-clock");
    private static (CupEdition Cup, DateTime Date)? _asked, _shown;
    private static (CupEdition Cup, DateTime Date, int Round)? _told;
    private static long _toldUntil;
    private static NativeWindow? _own;
    private static bool _ready, _ticks, _filled;

    internal static void Attach()
    {
        try
        {
            Clock.Patch(AccessTools.Method(typeof(DG.Tweening.Core.DOTweenComponent), "Update"), postfix: Of(nameof(Tick)));
            _ticks = true;
        }
        catch (Exception e) { Plugin.Logger.LogError($"The window before a national match only opens from a message. {e}"); }
        try { Clock.Patch(AccessTools.Method(typeof(CalendarController), nameof(CalendarController.UpdateBtnText)), postfix: Of(nameof(Caption))); }
        catch (Exception e) { Plugin.Logger.LogError($"The Continue button doesn't say that there is a national match. {e}"); }
        try
        {
            void Hook(string name, string? before = null, string? after = null, string? last = null) =>
                Hooks.Patch(AccessTools.Method(typeof(PopupStartDebugMatch), name) ?? throw new MissingMethodException(nameof(PopupStartDebugMatch), name),
                    before == null ? null : Of(before, Priority.First), after == null ? null : Of(after), finalizer: last == null ? null : Of(last));

            Hook(nameof(PopupStartDebugMatch.Init), last: nameof(Filled));
            Hook(nameof(PopupStartDebugMatch.StartSimulation), nameof(Play));
            Hook(nameof(PopupStartDebugMatch.FastResult), nameof(Calculate));
            // The game's own shortcuts for testing. They write a result into the career.
            foreach (var name in new[] { nameof(PopupStartDebugMatch.ClickWin), nameof(PopupStartDebugMatch.ClickLose), nameof(PopupStartDebugMatch.ClickTechicalLose) })
                Hook(name, nameof(Block));
            Hook(nameof(PopupStartDebugMatch.GoToTournament), nameof(ShowEvent));
            Hook(nameof(PopupStartDebugMatch.GoToTeam), nameof(ShowTeam));
            Hook(nameof(PopupStartDebugMatch.FillHistoryColumn), nameof(EmptyHistory), nameof(FillHistory));
            Hook(nameof(PopupStartDebugMatch.Close), last: nameof(Closed)); // Not OnDestroy: it shares its code with ReleaseCaster.
            _ready = true;
        }
        catch (Exception e)
        {
            Hooks.UnpatchSelf();
            Plugin.Logger.LogError($"National matches open in a window of Quality's own. {e}");
        }
        GameEvents.CareerOpened += Forget;

        static HarmonyMethod Of(string name, int priority = Priority.Normal) => new(typeof(CupPopup), name) { priority = priority };
    }

    private static void Forget()
    {
        (_asked, _shown, _told) = (null, null, null);
        _own?.Close();
        _own = null;
    }

    private static PopupStartDebugMatch? Window => PopupCreator.Instance is { } popups && popups != null && popups._debugMatch is { } window && window != null ? window : null;

    // By the match in the window and not by what is lent, so that a button does nothing to the career even after the teams are gone.
    private static bool IsOurs(PopupStartDebugMatch? window) => window?._currentMatch?.Id == CupLive.MatchId;

    internal static bool IsOpen => Window is { } window && window.gameObject.activeInHierarchy && IsOurs(window);

    // The Continue button

    /// <summary>The game writes its caption first each time, so its usual word is back as soon as no national match waits.</summary>
    private static void Caption(CalendarController __instance)
    {
        try
        {
            if (WorldCup.Current is not { } cup || !WorldCup.ShouldAsk(cup, WorldCup.Today)) return;
            if (__instance._continueText is { } text && text != null && CreatorDataEmails.Emails is { } words) text.text = words.PlayMatch;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not name the national match on the Continue button. {e}"); }
    }

    /// <summary>The game only writes the caption when its own day or match changes.</summary>
    internal static void RefreshButton()
    {
        try { if (CalendarController.Instance is { } calendar && calendar != null) calendar.UpdateBtnText(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not refresh the Continue button. {e}"); }
    }

    // Opening

    /// <summary>Asks about today's match as soon as the game has stopped and nothing covers the page.</summary>
    internal static void Ask(CupEdition cup, DateTime date)
    {
        _asked = (cup, date);
        if (!_ticks) Remind(cup, date);
        else if (Skips.IsSkipping && _told != (cup, date, cup.DayOf(date))) Say(cup, date, 20f); // Why the skip stopped. The window comes each time.
    }

    /// <summary>A message that leads to the match, for when no window can open by itself. It is then the only way there, so it comes again once it has gone.</summary>
    private static void Remind(CupEdition cup, DateTime date)
    {
        if (_told != (cup, date, cup.DayOf(date)) || Environment.TickCount64 >= _toldUntil) Say(cup, date, 30f);
    }

    private static void Say(CupEdition cup, DateTime date, float seconds)
    {
        var round = cup.DayOf(date);
        (_told, _toldUntil) = ((cup, date, round), Environment.TickCount64 + (long)(seconds * 1000f));
        Messages.Show(Today(cup), seconds, T("Match day"), () =>
        {
            _toldUntil = 0;
            if (Waits()) OpenMatchDay(cup);
        }, Waits);

        bool Waits() => GameEvents.IsCareerOpen && WorldCup.Current == cup && WorldCup.Today == date && cup.DayOf(date) == round && WorldCup.ShouldAsk(cup, date)
            && SceneController.Instance?.CurrentState == GameState.Managing;
    }

    internal static string Today(CupEdition cup) => cup.IsSmall
        ? T($"{NameOf(cup.Coach)} plays in the {EventName(cup.Event)} today.")
        : cup.IsMasters ? T($"{NameOf(cup.Coach)} plays in the Nations Masters today.") : T($"{NameOf(cup.Coach)} plays in the CSWC today.");

    internal static void OpenMatchDay(CupEdition cup)
    {
        CupLive.EndPreview();
        _own?.Close();
        OpenCup(cup, CupTab.MatchDay);
    }

    private static bool IsFree() => GamePages.IsOpen && SceneController.Instance?.CurrentState == GameState.Managing && !WorldHandover.InProgress
        && CalendarController.Instance is { IsDayInProgress: false } && !Skips.IsSkipping && !ModMenu.IsOpen && !GamePages.IsCovered();

    private static void Tick()
    {
        CupLists.RefreshIfNeeded();
        CupHome.Follow();
        if (_asked is not { } asked) return;
        try
        {
            if (!GameEvents.IsCareerOpen || WorldCup.Current != asked.Cup || WorldCup.Today != asked.Date || !WorldCup.ShouldAsk(asked.Cup, asked.Date))
            {
                _asked = null;
                return;
            }
            if (!IsFree()) return;
            _asked = null;
            Show(asked.Cup, asked.Date);
        }
        catch (Exception e)
        {
            _asked = null;
            Plugin.Logger.LogError($"Could not open the window before a national match. {e}");
            Remind(asked.Cup, asked.Date);
        }
    }

    private static void Show(CupEdition cup, DateTime date)
    {
        if (CupMatchDay.Next(cup) is not { } game || cup.DateOf(game.Day) != date) { Remind(cup, date); return; }
        if (!ShowGames(cup, date, game.Us, game.Them)) ShowOwn(cup, date, game.Us, game.Them);
    }

    /// <summary>The game's window. False if it can't be used now, and then nothing of it is left.</summary>
    private static bool ShowGames(CupEdition cup, DateTime date, CupTeam us, CupTeam them)
    {
        if (!_ready || PopupCreator.SuppressMatchPopups || Window == null || !CupLive.Preview(cup, date, us, them)) return false;
        (_shown, _filled) = ((cup, date), false);
        try
        {
            PopupCreator.Instance.CreateDebugPopup();
            if (_filled && IsOpen) return true;
            Plugin.Logger.LogWarning("The game's window before a match didn't open for a national match.");
        }
        catch (Exception e) { Plugin.Logger.LogError($"The game's window before a match failed for a national match. {e}"); }
        CupLive.EndPreview();
        Hide();
        return false;
    }

    /// <summary>The same choices in a window that needs nothing of the game's match.</summary>
    private static void ShowOwn(CupEdition cup, DateTime date, CupTeam us, CupTeam them)
    {
        _own?.Close();
        const float wide = 680f;
        var window = _own = NativeUi.Window(EventName(cup.Event), wide + 60f, 350f);
        var into = window.Content;
        window.Content.name = "Cup choice";
        OneLine(into, StageLine(cup, date, us), 20f, Soft, 0f, 0f, wide, 40f, TextAlignmentOptions.Midline);
        CountryAt(into, us, 0f, 56f, 310f, 60f, true, 26f);
        CountryAt(into, them, 370f, 56f, 310f, 60f, false, 26f);
        foreach (var (team, at) in new[] { (us, 0f), (them, 370f) })
            if (CupMatchDay.WhoPlays(cup, team) is { Length: > 0 } note) TrainingPage.Lines(into, note, 16f, TrainingPage.Orange, at, 112f, 310f, 44f).Rect.name = "Cup who plays";
        OneLine(into, T("Open squad"), 18f, LinkBlue, 0f, 218f, wide, 36f, TextAlignmentOptions.Midline, least: Least)
            .Clickable(() => { window.Close(); OpenCup(cup, CupTab.Squad, us.Country); }).Rect.name = "Cup choice squad";
        var x = 0f;
        if (CupLive.Ready) Add(T("Watch and coach"), ButtonColor.Green, "Cup choice watch", () => CupLive.Watch(cup, date, cup.Coach));
        Add(T("Calculate the result"), ButtonColor.Blue, "Cup choice calculate", () => WorldCup.Calculate(cup, date));
        Add(T("Match day"), ButtonColor.Grey, "Cup choice page", () => OpenMatchDay(cup));

        void Add(string caption, ButtonColor color, string name, Action run)
        {
            NativeUi.Button(into, caption, () => { window.Close(); run(); }, color).Place(x, 164f, 216f).Rect.name = name;
            x += 232f;
        }
    }

    private static string StageLine(CupEdition cup, DateTime date, CupTeam us)
    {
        var day = cup.DayOf(date);
        var length = cup.OneMap(day) ? T("One map") : T("Best of three");
        return $"{CupOverview.StageOf(cup, new CupSeries { Day = day, One = us.Country })}     /     {length}";
    }

    // Closing

    /// <summary>Hides the window if it still shows a national match. The teams are given back by whoever calls this.</summary>
    internal static void Hide()
    {
        try { if (IsOpen) Window!.Close(); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not close the window before a national match. {e}"); }
    }

    private static Exception? Closed(PopupStartDebugMatch __instance, Exception? __exception)
    {
        if (!IsOurs(__instance)) return __exception;
        try
        {
            CupLive.EndPreview();
            Unlink();
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not take the national teams back. {e}"); }
        if (__exception != null) Plugin.Logger.LogError($"The window before a national match closed with an error. {__exception}");
        return null;
    }

    // What its parts do for a national match

    private static Exception? Filled(PopupStartDebugMatch __instance, Exception? __exception)
    {
        if (!IsOurs(__instance)) return __exception;
        if (__exception != null)
        {
            Plugin.Logger.LogError($"The game could not fill the window before a national match. {__exception}");
            return null;
        }
        try
        {
            if (_shown is not { } shown || CupMatchDay.Next(shown.Cup) is not { } game) return null;
            __instance._title.text = EventName(shown.Cup.Event);
            __instance._title2.text = StageLine(shown.Cup, shown.Date, game.Us);
            // The world ranking has only clubs. Its place says who plays for an injured starter, and ours leads to the squad.
            var ours = PlaysFor(shown.Cup, game.Us);
            __instance._t1ErsRank.text = ours == "" ? T("Open squad") : ours;
            __instance._t2ErsRank.text = PlaysFor(shown.Cup, game.Them);
            Link(__instance);
            _filled = true;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not name the national match. {e}"); }
        return null;
    }

    private static string PlaysFor(CupEdition cup, CupTeam team) =>
        string.Join(", ", CupSquads.Replaced(cup, team).Select(p => T($"{NickOf(p.In.Id)} plays for {NickOf(p.Out.Id)}")));

    private static (TMP_Text Words, Button Button, bool Caught)? _link;

    /// <summary>Makes the words below our country lead to its squad. The game uses the same window for the club, so <see cref="Unlink"/> takes it back.</summary>
    private static void Link(PopupStartDebugMatch window)
    {
        Unlink();
        var words = window._t1ErsRank;
        if (words.GetComponent<Selectable>() != null) return;
        var button = words.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener((UnityEngine.Events.UnityAction)(() => ShowTeam(window, 1)));
        _link = (words, button, words.raycastTarget);
        words.raycastTarget = true;
    }

    private static void Unlink()
    {
        if (_link is not { } link) return;
        _link = null;
        if (link.Words != null) link.Words.raycastTarget = link.Caught;
        if (link.Button == null) return;
        link.Button.enabled = false;
        UnityEngine.Object.Destroy(link.Button); // Not at once, because its own click can lead here.
    }

    /// <summary>Leaves the window for something else. Nothing happens if it is about a day that has passed.</summary>
    private static bool Instead(PopupStartDebugMatch window, string what, Action<CupEdition, DateTime> run)
    {
        try
        {
            if (!IsOurs(window)) return true;
            CupLive.EndPreview();
            Hide();
            if (_shown is { } shown && WorldCup.Current == shown.Cup && WorldCup.Today == shown.Date) run(shown.Cup, shown.Date);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not {what} from the window before a national match. {e}"); }
        return false;
    }

    private static bool Play(PopupStartDebugMatch __instance) => Instead(__instance, "start the match", (cup, date) => CupLive.Watch(cup, date, cup.Coach));
    private static bool Calculate(PopupStartDebugMatch __instance) => Instead(__instance, "calculate the match", WorldCup.Calculate);
    private static bool ShowEvent(PopupStartDebugMatch __instance) => Instead(__instance, "open the event", (cup, _) => OpenCup(cup));

    private static bool ShowTeam(PopupStartDebugMatch __instance, int __0) => Instead(__instance, "open a squad", (cup, _) =>
    {
        if (CupMatchDay.Next(cup) is { } game) OpenCup(cup, CupTab.Squad, (__0 == 1 ? game.Us : game.Them).Country);
    });

    private static bool Block(PopupStartDebugMatch __instance) => !IsOurs(__instance);

    /// <summary>The game looks a team's matches up in its statistics, where a country has none. Without a team it only clears the list.</summary>
    private static void EmptyHistory(PopupStartDebugMatch __instance, ref DataTeam? __3, out string? __state)
    {
        __state = null;
        if (!IsOurs(__instance)) return;
        __state = CupLive.IsFirst(__3?.Id) ? "first" : "second";
        __3 = null;
    }

    /// <summary>The country's results at this event, newest first.</summary>
    private static void FillHistory(PopupStartDebugMatch __instance, RectTransform __0, TMP_Text __2, string? __state)
    {
        if (__state == null) return;
        try
        {
            if (__0 == null || _shown is not { } shown || CupMatchDay.Next(shown.Cup) is not { } game) return;
            var (cup, country) = (shown.Cup, (__state == "first" ? game.Us : game.Them).Country);
            for (var i = 0; i < __0.childCount; i++) __0.GetChild(i).gameObject.SetActive(false); // The game destroys these at the end of the frame.
            var played = cup.Results.Where(m => m.Has(country)).OrderByDescending(m => m.Day).ToList();
            for (var i = 0; i < played.Count; i++)
            {
                var row = UnityEngine.Object.Instantiate(__instance._historyRowPrefab, __0);
                row.gameObject.SetActive(true);
                CupRows.Fill(row, cup, played[i], i, country);
            }
            if (__2 != null)
            {
                if (played.Count == 0) __2.text = T("No earlier matches at this event."); // The game writes its own words again the next time.
                __2.gameObject.SetActive(played.Count == 0);
            }
            if (__0.GetComponent<ContentSizeFitter>() != null || __0.GetComponent<VerticalLayoutGroup>() == null) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(__0);
            __0.sizeDelta = new Vector2(__0.sizeDelta.x, LayoutUtility.GetPreferredHeight(__0));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not list a country's results. {e}"); }
    }
}
