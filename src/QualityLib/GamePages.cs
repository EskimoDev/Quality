using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>The game's own pages, as listed on the left of the screen.</summary>
public static class GamePages
{
    /// <summary>The names <see cref="Open"/> knows, with what the player sees.</summary>
    public static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>
    {
        ["home"] = Mark("Home"), ["inbox"] = Mark("Mail"), ["talk"] = Mark("Talk"), ["squad"] = Mark("Squad"), ["staffsquad"] = Mark("Staff"), ["training"] = Mark("Training"),
        ["tactic"] = Mark("Strategies"), ["scouting"] = Mark("Scouting"), ["transfers"] = Mark("Transfers"), ["tournaments"] = Mark("Tournaments"), ["statistic"] = Mark("Statistics"),
        ["basecamp"] = Mark("Basecamp"), ["shop"] = Mark("Shop"), ["sponsors"] = Mark("Sponsors"), ["finances"] = Mark("Finances"), ["glossary"] = Mark("Glossary"), ["settings"] = Mark("Settings"),
    };

    /// <summary>True while a career's pages are on screen, so not in the main menu or a watched match.</summary>
    public static bool IsOpen => MainWindows._instance != null && MainWindows._instance.gameObject.activeInHierarchy;

    /// <summary>The current page's name, or null when the game's pages are hidden.</summary>
    public static string? Current => IsOpen ? MainWindows._instance._currentWindowName : null;

    /// <summary>Asks the game to refresh the page on screen. A mod's own page is drawn again on the next frame.</summary>
    public static void Refresh()
    {
        if (ModPages.All.Find(page => page.Name == Current) is { } own) own.Refresh();
        else if (IsOpen) Ui.Safely("refreshing the game page", () => MainWindows._instance.RenewCurrentWindow());
    }

    /// <summary>
    /// Opens a page exactly as a click on its button would. Returns false if the player couldn't have clicked it now, for example
    /// because a window covers it, a day is passing or the page is already open.
    /// </summary>
    public static bool Open(string name)
    {
        if (!IsOpen || ModMenu.IsOpen) return false;
        var button = InList(name);
        if (button != null && IsVisible(button))
        {
            if (!button.IsInteractable() || !IsOnTop(button)) return false;
            button.onClick.Invoke();
            return true;
        }

        // Another mod has put its own page list in place of the game's, so there is no button to go by.
        if (MainWindows._instance._currentWindowName == name || CalendarController.Instance?.IsDayInProgress != false || IsCovered()) return false;
        MainWindows._instance.SwitchWindows(name);
        return true;
    }

    private static bool IsVisible(Button button)
    {
        for (var group = button.GetComponentInParent<CanvasGroup>(); group != null; group = group.transform.parent == null ? null : group.transform.parent.GetComponentInParent<CanvasGroup>())
            if (group.alpha < 0.01f || !group.blocksRaycasts) return false;
        var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
        button.GetComponent<RectTransform>().GetWorldCorners(corners);
        var canvas = button.GetComponentInParent<Canvas>();
        if (canvas == null || !canvas.enabled) return false;
        var camera = canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.rootCanvas.worldCamera;
        var middle = RectTransformUtility.WorldToScreenPoint(camera, (corners[0] + corners[2]) / 2f);
        return middle.x > 0f && middle.x < Screen.width && middle.y > 0f && middle.y < Screen.height;
    }

    /// <summary>True while one of the game's own windows is open over the pages.</summary>
    public static bool IsCovered()
    {
        var popups = PopupCreator.Instance;
        return NativeWindow.IsAnyOpen || RosterBuyoutWindow.IsOpen || CoreBreakWarning.IsOpen || StickerZoomWindow.IsOpen
            || UserComparePicker.IsOpen || UserComparisonWindow.IsOpen || popups != null && (OfferWindow.Covers(popups) || ContractForm.Covers(popups) || new Component[]
        {
            popups._debugMatch, popups._popupWinLose, popups._popupYesNo, popups._matchDetailsPopup, popups._staffRoleDetailsPopup, popups._orderPopup, popups._contractFirePopup,
            popups._offerSendedPopup, popups._physicalHistoryView, popups._mentalHistoryView, popups._trainingPopup,
        }.Any(p => p != null && p.gameObject.activeInHierarchy));
    }

    private static readonly List<(string Page, Action Run)> Waiting = new();
    private static float _nextLook;

    /// <summary>
    /// Runs something once, as soon as this page is on screen and the player could use it: no window, question or list is open over it, and
    /// no day is passing. If the career is closed before that, it never runs.
    /// </summary>
    public static void WhenFree(string name, Action run)
    {
        Waiting.Add((name, run));
        _nextLook = Time.unscaledTime + 0.5f; // The game may still be about to open a window of its own.
    }

    internal static void Forget() => Waiting.Clear();

    internal static void Tick()
    {
        if (Waiting.Count == 0 || Time.unscaledTime < _nextLook) return;
        _nextLook = Time.unscaledTime + 0.5f;
        Action run;
        try
        {
            var at = Waiting.FindIndex(w => w.Page == Current);
            if (at < 0 || !IsFree()) return;
            run = Waiting[at].Run;
            Waiting.RemoveAt(at);
        }
        catch (Exception e)
        {
            Waiting.Clear(); // It would only fail again, twice a second.
            Plugin.Logger.LogError($"Could not check whether the page is free: {e}");
            return;
        }
        Ui.Safely("something that waited for a page", run);
    }

    private static bool IsFree()
    {
        if (SceneController.Instance?.CurrentState != GameState.Managing || CalendarController.Instance?.IsDayInProgress != false || Skips.IsSkipping) return false;
        if (ModMenu.IsOpen || IsCovered() || StyledDropdown.IsListOpen || UserContextMenu.IsOpen || EventSystem.current == null) return false;
        // The loading screen and the game's other windows lie over the page list too.
        var button = InList(Current == "home" ? "squad" : "home");
        return button == null || !IsVisible(button) || IsOnTop(button);
    }

    private static Button? InList(string name) => Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b.name == name && b.gameObject.activeInHierarchy);

    private static bool IsOnTop(Button button)
    {
        var rect = button.GetComponent<RectTransform>();
        var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var pointer = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)) };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        return hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(button.transform);
    }

    /// <summary>Opens a player's page, as a click on their picture does.</summary>
    public static void OpenPlayer(DataPlayer player) => Click(ImageLoaderType.PLAYER, player.Id);

    /// <summary>Opens a player's page on its Statistic tab.</summary>
    public static void OpenPlayerStatistics(DataPlayer player)
    {
        if (!IsOpen || ModMenu.IsOpen) return;
        if (Page() == null) OpenPlayer(player);
        if (Page()?._statisticButton is { } tab && tab != null && tab.GetComponentInChildren<Button>(true) is { } button) button.onClick.Invoke();

        // The page has its player as soon as it is open.
        Player? Page()
        {
            var windows = MainWindows._instance;
            if (windows._player == null || windows._currentWindow != windows._player) return null;
            return windows._player.TryCast<Player>() is { } page && page._player?.Id == player.Id ? page : null;
        }
    }

    /// <summary>Opens a staff member's page, as a click on their picture does.</summary>
    public static void OpenStaff(DataStaff staff) => Click(ImageLoaderType.STAFF, staff.Id);

    /// <summary>Opens the search for staff of this kind, as the button on the game's Training page does while nobody does that job.</summary>
    public static void FindStaff(StaffRole role)
    {
        if (!IsOpen || ModMenu.IsOpen || MainWindows._instance._training == null || MainWindows._instance._training.TryCast<TrainingWindow>()?._searchStaff is not { } button || button == null) return;
        button.Setup(role);
        button.GoToSearch();
    }

    /// <summary>Opens a team's Squad page, as a click on its logo does.</summary>
    public static void OpenTeam(DataTeam team) => Click(ImageLoaderType.TEAM, team.Id);

    /// <summary>Opens a tournament's page, as a click on its logo does.</summary>
    public static void OpenTournament(DataTournament tournament) => Click(ImageLoaderType.TOURNAMENT, tournament.Id);

    private static void Click(ImageLoaderType kind, string id)
    {
        if (!IsOpen || ModMenu.IsOpen) return;
        var picture = new GameObject("Link");
        picture.SetActive(false); // It never has to load anything.
        var link = picture.AddComponent<ImageLoader>();
        (link._type, link._link) = (kind, id);
        link.OnClick();
        UnityEngine.Object.Destroy(picture);
    }
}
