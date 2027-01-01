using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>A full page of a mod's own. It works like the game's: with a title, the back button, and a button on the left if you want one.</summary>
public sealed class ModPage
{
    internal string Name { get; init; } = "";
    internal string ModId { get; init; } = "";
    internal Func<ModPage, string> Title { get; init; } = null!;
    internal Action<ModPage, Panel> Draw { get; set; } = null!; // The test tools make it fail.
    internal Sprite? Icon { get; set; }
    internal string? Button { get; init; }
    internal string After { get; init; } = "";
    internal Func<bool>? IsShown { get; init; }

    internal RectTransform? Content;
    internal GameObject? Window, Side;
    internal bool Stale;

    /// <summary>The player this page was opened for, or null.</summary>
    public DataPlayer? Player { get; internal set; }

    /// <summary>The team this page was opened for, or null.</summary>
    public DataTeam? Team { get; internal set; }

    /// <summary>
    /// Draws the page on an area of this size instead of one that scrolls, from the top left corner of the window and without a margin. The
    /// game's own pages have about 1617 by 980. If the window has less room, everything gets smaller.
    /// </summary>
    public Vector2? Canvas { get; set; }

    /// <summary>
    /// Work that goes on while the page is open, such as counting something long. Runs once a frame, so stop after a few milliseconds and
    /// return true if there is more. After false it rests until the page is drawn again.
    /// </summary>
    public Func<bool>? Work { get; set; }

    /// <summary>
    /// For a page without a button of its own: the page it belongs to. That one's button on the left stays lit while this page is open, and still
    /// opens its own page.
    /// </summary>
    public ModPage? Under { get; set; }

    internal bool IsWorking;

    /// <summary>Opens the page, as a click on the left would.</summary>
    public void Open()
    {
        if (GamePages.IsOpen) MainWindows._instance.SwitchWindows(Name);
    }

    /// <summary>Opens the page for one player. The back button returns to where you were.</summary>
    public void Open(DataPlayer player)
    {
        if (GamePages.IsOpen) MainWindows._instance.SwitchWindows(Name, player, false);
    }

    /// <summary>Opens the page for one team. The back button returns to where you were.</summary>
    public void Open(DataTeam team)
    {
        if (GamePages.IsOpen) MainWindows._instance.SwitchWindows(Name, team, false);
    }

    /// <summary>Draws the page again on the next frame, for example after the player picked something on it.</summary>
    public void Refresh() => Stale = true;
}

/// <summary>Adds full pages to the game.</summary>
public static class ModPages
{
    internal static readonly List<ModPage> All = new();
    private static ModPage? _shown;
    private static readonly PageSize Size = new(); // Of the open one.
    private static IntPtr _drawnParams;
    private static (long Day, int Career, int Changes, int Watched) _drawnFor;
    private static readonly Dictionary<RectTransform, float> MenuHeights = new();
    private static RectTransform? _highlighted;

    static ModPages()
    {
        Seasons.Read += ReadMore;
        RecentMatches.Read += ReadMore;
        InDepth.Read += ReadMore;
        Statistics.Read += ReadMore;
    }

    private static void ReadMore()
    {
        _shown?.Refresh();
        GameParts.ReadMore();
    }

    /// <summary>True while more is being read of what a page may show.</summary>
    internal static bool IsReading => Statistics.IsReading || Seasons.IsReading || RecentMatches.IsReading || InDepth.IsWanted;

    /// <summary>Adds a page. Call it when your mod loads.</summary>
    /// <param name="name">A short name for the page, such as "scouting-board". Your plugin id is put in front.</param>
    /// <param name="title">The title at the top. Asked each time the page is drawn.</param>
    /// <param name="draw">Fills the page. Runs when it opens, after each day, match and signing, and when another past year has been read.</param>
    /// <param name="button">The text of the button on the left, or null for a page that is opened from somewhere else.</param>
    /// <param name="icon">Name of a white PNG embedded in your DLL, for the button.</param>
    /// <param name="after">The game's page the button goes below, as in <see cref="GamePages.Names"/>.</param>
    /// <param name="isShown">Whether the button is there. Asked every time the left side is set up and after your page's settings change.</param>
    public static ModPage Add(string modId, string name, Func<ModPage, string> title, Action<ModPage, Panel> draw, string? button = null, string? icon = null, string after = "statistic", Func<bool>? isShown = null)
    {
        Plugin.Need(Mark("pages of mods"), typeof(PagesReadyPatch), typeof(PageDropdownClosedPatch), typeof(PageLeftPatch));
        if (button != null) Plugin.Need(Mark("the left menu highlight"), typeof(MenuHighlightPatch));
        var page = new ModPage { ModId = modId, Name = $"{modId}.{name}".ToLowerInvariant(), Title = title, Draw = draw, Button = button, After = after, IsShown = isShown };
        if (icon != null) page.Icon = Pictures.Load(Assembly.GetCallingAssembly(), icon);
        All.Add(page);
        if (GamePages.IsOpen) Ui.Safely("adding a mod page", () =>
        {
            RestoreMenuHeights();
            try { SetUp(page, MainWindows._instance); }
            finally { Arrange(MainWindows._instance); }
        });
        return page;
    }

    /// <summary>Shows or hides the buttons on the left again, after an option changed.</summary>
    public static void Refresh()
    {
        if (MainWindows._instance != null) Ui.Safely("the buttons on the left", () => Arrange(MainWindows._instance));
    }

    internal static void SetUp(MainWindows windows)
    {
        _shown = null;
        RestoreMenuHeights();
        foreach (var page in All) SetUp(page, windows);
        Arrange(windows);
    }

    internal static void Forget()
    {
        OfferWindow.Close();
        OfferPages.Forget();
        ContractForm.Close();
        ContractPages.Forget();
        BuyoutPages.Forget();
        _shown = null;
        MenuHeights.Clear();
        _highlighted = null;
        foreach (var page in All)
        {
            (page.Window, page.Side, page.Content) = (null, null, null);
            (page.Player, page.Team) = (null, null);
        }
    }

    /// <summary>The pages themselves are drawn when they open, so only their buttons are left.</summary>
    internal static void Rename()
    {
        foreach (var page in All)
            if (page.Side != null) page.Side.GetComponentInChildren<TMP_Text>(true).text = Translations.Of(page.ModId).Text(page.Button!);
        Refresh(); // For the names of the groups.
    }

    private static void SetUp(ModPage page, MainWindows windows)
    {
        // Made like the game makes its own trophy room: an empty page next to the others.
        var model = windows._home.GetComponent<RectTransform>();
        var rect = Ui.Empty(model.parent, page.Name);
        (rect.anchorMin, rect.anchorMax, rect.pivot, rect.anchoredPosition, rect.sizeDelta) = (model.anchorMin, model.anchorMax, model.pivot, new Vector2(0f, model.anchoredPosition.y), model.sizeDelta); // Home itself may be parked far to the side.
        rect.SetSiblingIndex(model.GetSiblingIndex());
        rect.gameObject.SetActive(false);
        windows._windows[page.Name] = rect.gameObject.AddComponent<TacticWindow>(); // Does nothing by itself. Unity can't add the plain kind of page.
        (page.Window, page.Content) = (rect.gameObject, null);
        (page.Player, page.Team) = (null, null);

        page.Side = null;
        if (page.Button == null || windows._topLogo._allLeftButtons.FirstOrDefault(b => b != null && b.name == page.After) is not { } button) return;
        var menu = button.transform.parent;
        if (menu.GetComponent<VerticalLayoutGroup>() == null) return;
        var side = UnityEngine.Object.Instantiate(button.gameObject, menu);
        side.SetActive(false);
        side.name = page.Name;
        // The red mark of the button it was copied from would show here too.
        foreach (var indicator in side.GetComponentsInChildren<Indicator>(true))
        {
            if (indicator._container is { } mark && mark != null && mark.transform.IsChildOf(side.transform)) mark.SetActive(false);
            UnityEngine.Object.DestroyImmediate(indicator);
        }
        var after = All.LastOrDefault(p => p.After == page.After && p.Side != null && p.Side.transform.parent == menu)?.Side?.transform ?? button.transform;
        side.transform.SetSiblingIndex(after.GetSiblingIndex() + 1);
        if (side.GetComponent<LayoutElement>() is { } element) element.ignoreLayout = false;
        var text = side.GetComponentInChildren<TMP_Text>(true);
        // Otherwise the game would translate it back to the button it was copied from.
        foreach (var part in text.GetComponents<MonoBehaviour>()) if (part.GetIl2CppType().Name == "LocalizeStringEvent") UnityEngine.Object.DestroyImmediate(part);
        text.text = Translations.Of(page.ModId).Text(page.Button);
        if (page.Icon != null && side.transform.Find("IconBack") is { } back)
            foreach (var image in back.GetComponentsInChildren<Image>(true)) (image.sprite, image.preserveAspect) = (page.Icon, true);
        var click = side.GetComponent<Button>();
        click.onClick = new Button.ButtonClickedEvent();
        click.onClick.AddListener((UnityEngine.Events.UnityAction)page.Open);
        click.interactable = true;
        windows._topLogo.RegisterMenuButton(click);
        page.Side = side;
    }

    private static void Arrange(MainWindows windows)
    {
        RestoreMenuHeights();
        var extras = All.Where(p => p.Side != null).ToList();
        if (extras.Count == 0 && !MenuSections.AreOn && _sections.Count == 0) return;
        var home = windows._topLogo._allLeftButtons.FirstOrDefault(b => b != null && b.name == "home");
        var layout = (extras.Count > 0 ? extras[0].Side!.transform : home?.transform)?.parent.GetComponent<VerticalLayoutGroup>();
        if (layout == null) return;
        var menu = layout.GetComponent<RectTransform>();
        try
        {
            var needed = 0f;
            foreach (var page in extras)
            {
                var visible = page.IsShown == null || Ask.Any(page.IsShown);
                page.Side!.SetActive(visible);
                if (visible) needed += page.Side.GetComponent<RectTransform>().rect.height + layout.spacing;
            }

            // The layout group uses the rect heights of its children. Settings is anchored separately.
            var spacers = MenuSections.In(menu);
            foreach (var (space, name) in spacers.Where(s => s.Name != null))
            {
                MenuHeights[space] = space.sizeDelta.y;
                needed += MenuSections.Height - space.rect.height;
                space.sizeDelta += Vector2.up * (MenuSections.Height - space.rect.height);
                _sections.Add(space);
                MenuSections.Draw(space, name!);
            }

            if (needed > 0f)
            {
                var free = spacers.Where(s => s.Name == null).Select(s => s.Space).ToList();
                var perSpacer = needed / Math.Max(1, free.Count);
                foreach (var spacer in free) needed -= Shorten(spacer, perSpacer, 0f);
                if (needed > 0.01f)
                {
                    var buttons = windows._topLogo._allLeftButtons.Where(b => b != null && b.transform.parent == menu && b.gameObject.activeSelf)
                        .Select(b => b.GetComponent<RectTransform>()).ToList();
                    var perButton = needed / Math.Max(1, buttons.Count(b => b.name != "settings"));
                    foreach (var button in buttons) Shorten(button, perButton, 1f);
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(menu);
            FollowHighlight(windows._topLogo);
        }
        catch
        {
            RestoreMenuHeights();
            foreach (var page in extras) page.Side!.SetActive(false);
            LayoutRebuilder.MarkLayoutForRebuild(menu);
            throw;
        }
    }

    private static float Shorten(RectTransform rect, float by, float minimum)
    {
        var amount = Mathf.Clamp(by, 0f, Mathf.Max(0f, rect.rect.height - minimum));
        MenuHeights[rect] = rect.sizeDelta.y;
        rect.sizeDelta -= Vector2.up * amount;
        return amount;
    }

    private static readonly List<RectTransform> _sections = new(); // The spaces that have a name now.

    private static void RestoreMenuHeights()
    {
        foreach (var space in _sections) if (space != null) MenuSections.Clear(space);
        _sections.Clear();
        foreach (var (rect, height) in MenuHeights)
            if (rect != null) rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);
        MenuHeights.Clear();
    }

    internal static void MenuSelected(TopMenuLogoAndName menu, string name)
    {
        var bar = menu._bgForBtns;
        _highlighted = null;
        if (bar == null) return;
        if (All.Find(p => p.Name == name) is { Side: null, Under.Side: { } above } && above != null && above.activeSelf)
        {
            // The game hides the bar for a page without a button. Its own selected button has no picture of its own behind the bar either.
            if (above.GetComponent<Button>().targetGraphic is { } back && back != null)
            {
                var color = back.color;
                color.a = 0f;
                back.color = color; // The game sets it back when another page opens.
            }
            bar.gameObject.SetActive(true);
            _highlighted = above.GetComponent<RectTransform>();
            FollowHighlight(menu);
            return;
        }
        if (!bar.gameObject.activeSelf) return;
        var selected = menu._allLeftButtons.FirstOrDefault(b => b != null && b.name == name && !b.interactable)
            ?? menu._allLeftButtons.FirstOrDefault(b => b != null && !b.interactable && (b.transform.position - bar.transform.position).sqrMagnitude < 0.01f);
        if (selected != null) _highlighted = selected.GetComponent<RectTransform>();
        FollowHighlight(menu);
    }

    private static void FollowHighlight(TopMenuLogoAndName menu)
    {
        // SelectMenuButton moves the gold bar once. The layout can move the selected button again.
        if (_highlighted == null || menu._bgForBtns == null) return;
        var bar = menu._bgForBtns.rectTransform;
        var visible = _highlighted.gameObject.activeSelf;
        if (bar.gameObject.activeSelf != visible) bar.gameObject.SetActive(visible);
        if (!visible) return;
        if ((bar.position - _highlighted.position).sqrMagnitude > 0.0001f) bar.position = _highlighted.position;
        var height = _highlighted.rect.height - bar.rect.height;
        if (Mathf.Abs(height) > 0.01f) bar.sizeDelta += Vector2.up * height;
    }

    internal static bool IsShown => _shown != null && GamePages.Current == _shown.Name;

    internal static bool HasVisibleList()
    {
        var owner = StyledDropdown._owner;
        return StyledDropdown.IsListOpen && StyledDropdown._root != null && StyledDropdown._root.activeInHierarchy
            && owner != null && owner.isActiveAndEnabled && owner.GetComponentInParent<Windows>() is not { IsShown: false };
    }

    internal static bool GoBack()
    {
        if (!IsShown || GamePages.IsCovered()) return false;
        if (StyledDropdown.IsListOpen)
        {
            var visible = HasVisibleList();
            StyledDropdown.CloseList();
            if (visible) return true;
        }
        var windows = MainWindows._instance;
        if (windows._historyBack.Count == 0) return GamePages.Open("home");
        windows.GoBack();
        return true;
    }

    /// <summary>Coming back needs the title again, even in the same frame.</summary>
    internal static void Left(Windows page)
    {
        OfferWindow.Left(page);
        ContractForm.Left(page);
        if (_shown?.Window == page.gameObject) _shown = null;
    }

    // Read the game's window name once per tick, even on native pages where every comparison misses.
    internal static ModPage? FindPage(string? name)
    {
        foreach (var page in All)
            if (page.Name == name) return page;
        return null;
    }

    internal static void Tick()
    {
        OfferWindow.Tick();
        OfferPages.Tick();
        ContractForm.Tick();
        ContractPages.Tick();
        BuyoutPages.Tick();
        if (All.Count == 0 || !GamePages.IsOpen || GlobalValues.DataTeam == null) return; // No club while a career is closing, and the day changes then.
        var windows = MainWindows._instance;
        FollowHighlight(windows._topLogo);
        var page = FindPage(windows._currentWindowName);
        if (page == null) { _shown = null; return; }

        var parameters = windows._currentWindowParams;
        var pointer = parameters?.Pointer ?? IntPtr.Zero;
        var opened = page != _shown || pointer != _drawnParams;
        if (page.Window != null && Size.HasChanged(page.Window.GetComponent<RectTransform>(), opened)) page.Stale = true;
        if (!IsDue(opened, page.Stale, ref _drawnFor))
        {
            if (!page.IsWorking || Skips.IsSkipping) return;
            page.IsWorking = false; // Also if it throws.
            Ui.Safely($"the work of the page {page.Name}", () => page.IsWorking = page.Work!());
            return;
        }
        page.IsWorking = page.Work != null;
        (page.Player, page.Team, page.Stale, _shown, _drawnParams) = (parameters?.TryCast<DataPlayer>(), parameters?.TryCast<DataTeam>(), false, page, pointer);
        try
        {
            windows._nameWindow.text = page.Title(page);
            var window = page.Window!.GetComponent<RectTransform>();
            page.Content = page.Canvas is { } size ? Fill(window, size, panel => page.Draw(page, panel)) : Fill(window, opened ? null : page.Content, panel => page.Draw(page, panel));
            BuyoutPages.Drawn(page);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"{page.ModId}: the page {page.Name} failed: {e}");
            OfferPages.Failed(page);
            ContractPages.Failed(page);
            BuyoutPages.Failed(page);
        }
    }

    /// <summary>Whether what is on the open page has to be drawn now. If so, everything is ready for it.</summary>
    /// <param name="opened">It wasn't on screen before, or is about someone else now.</param>
    /// <param name="stale">Something else changed it.</param>
    private static bool IsDue(bool opened, bool stale, ref (long Day, int Career, int Changes, int Watched) drawnFor)
    {
        var now = Now;
        if (!opened && (Skips.IsSkipping || !stale && now == drawnFor)) return false;
        drawnFor = now;
        GetReady();
        return true;
    }

    /// <summary>A page is drawn again when any of this changes.</summary>
    internal static (long Day, int Career, int Changes, int Watched) Now => (GlobalValues.CurrentDate.Date.Ticks, GameEvents.Career, GameEvents.Changes, WatchedMaps.Version);

    /// <summary>Call it before drawing a page.</summary>
    internal static void GetReady()
    {
        Ui.Font ??= MainWindows._instance._nameWindow.font;
        InDepth.Pause(); // Until what is drawn asks for it.
    }

    private const float Beside = 40f, Above = 16f, Below = 20f;

    /// <summary>How high a panel can be before the page scrolls.</summary>
    internal static float RoomIn(RectTransform window) => window.rect.height - Above * 2f - Below;

    /// <summary>Draws a page that scrolls, in place of what was in the window.</summary>
    /// <param name="before">What this returned the last time, to stay where the player had scrolled to.</param>
    internal static RectTransform Fill(RectTransform window, RectTransform? before, Action<Panel> draw)
    {
        var scrolled = before != null ? before.anchoredPosition.y : 0f;
        Clear(window);
        var (width, height) = (window.rect.width - Beside * 2f, window.rect.height - Above * 2f);
        var content = Ui.Scroll(window, Beside, Above, width, height);
        var panel = new Panel(content, content.sizeDelta.x);
        draw(panel);
        Ui.SetHeight(content, Math.Max(height, panel.Height + Below));
        content.anchoredPosition = new Vector2(content.anchoredPosition.x, scrolled);
        return content;
    }

    /// <summary>Draws a page with a fixed size, in place of what was in the window.</summary>
    internal static RectTransform Fill(RectTransform window, Vector2 size, Action<Panel> draw)
    {
        Clear(window);
        var content = Ui.Empty(window, "Content");
        Ui.Place(content, 0f, 0f, size.x, size.y);
        content.localScale = PageSize.Scale(window.rect.size, size);
        draw(new Panel(content, size.x));
        return content;
    }

    internal static void Clear(RectTransform window)
    {
        for (var i = window.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(window.GetChild(i).gameObject);
    }
}

/// <summary>Pictures that come inside a mod's DLL.</summary>
internal static class Pictures
{
    internal static Sprite? Load(Assembly from, string name)
    {
        try
        {
            using var file = from.GetManifestResourceStream(name) ?? throw new FileNotFoundException($"{from.GetName().Name} has no embedded {name}");
            var bytes = new byte[file.Length];
            for (var read = 0; read < bytes.Length;) read += file.Read(bytes, read, bytes.Length - read);
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            if (!ImageConversion.LoadImage(picture, bytes))
            {
                UnityEngine.Object.Destroy(picture);
                throw new InvalidDataException($"Could not decode {name}");
            }
            var sprite = Sprite.Create(picture, new Rect(0, 0, picture.width, picture.height), new Vector2(0.5f, 0.5f));
            sprite.hideFlags = HideFlags.HideAndDontSave; // Kept between scenes.
            return sprite;
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Could not load a picture: {e.Message}"); return null; }
    }
}

[HarmonyPatch(typeof(MainWindows), nameof(MainWindows.Start))]
internal static class PagesReadyPatch
{
    private static void Postfix(MainWindows __instance)
    {
        try { ModPages.SetUp(__instance); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not add pages: {e}"); }
    }
}

[HarmonyPatch(typeof(TopMenuLogoAndName), nameof(TopMenuLogoAndName.SelectMenuButton))]
internal static class MenuHighlightPatch
{
    private static void Postfix(TopMenuLogoAndName __instance, string __0) =>
        Ui.Safely("the selected button on the left", () => ModPages.MenuSelected(__instance, __0));
}

[HarmonyPatch(typeof(StyledDropdown), nameof(StyledDropdown.CloseList))]
internal static class PageDropdownClosedPatch
{
    private static void Prefix() => Ui.Safely("Escape on a mod page", () =>
    {
        if (ModPages.IsShown && ModPages.HasVisibleList()) Hotkeys.EndEdit();
    });
}

// The game parks some pages outside the view with their fields still enabled. The shared list lives outside the page.
[HarmonyPatch(typeof(MainWindows), nameof(MainWindows.Leave))]
internal static class PageLeftPatch
{
    private static void Postfix(Windows __0) => Ui.Safely("leaving a page", () =>
    {
        ModPages.Left(__0);
        var owner = StyledDropdown._owner;
        if (owner != null && owner.transform.IsChildOf(__0.transform) && StyledDropdown.IsListOpen) StyledDropdown.CloseList();
    });
}
