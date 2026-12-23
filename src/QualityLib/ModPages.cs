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
    internal Action<ModPage, Panel> Draw { get; init; } = null!;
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
    private static IntPtr _drawnParams;
    private static (long Day, int Career, int Changes) _drawnFor;
    private static readonly Dictionary<RectTransform, float> MenuHeights = new();
    private static RectTransform? _highlighted;

    static ModPages()
    {
        Seasons.Read += () => _shown?.Refresh();
        RecentMatches.Read += () => _shown?.Refresh();
        InDepth.Read += () => _shown?.Refresh();
    }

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
        if (extras.Count == 0) return;
        var layout = extras[0].Side!.transform.parent.GetComponent<VerticalLayoutGroup>();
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

            if (needed > 0f)
            {
                // The layout group uses the rect heights of its children. Settings is anchored separately.
                var spacers = new List<RectTransform>();
                for (var i = 0; i < menu.childCount; i++)
                {
                    var child = menu.GetChild(i);
                    if (child.gameObject.activeSelf && child.name.StartsWith("------spacer", StringComparison.Ordinal))
                        spacers.Add(child.GetComponent<RectTransform>());
                }

                var perSpacer = needed / Math.Max(1, spacers.Count);
                foreach (var spacer in spacers) needed -= Shorten(spacer, perSpacer, 0f);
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

    private static void RestoreMenuHeights()
    {
        foreach (var (rect, height) in MenuHeights)
            if (rect != null) rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);
        MenuHeights.Clear();
    }

    internal static void MenuSelected(TopMenuLogoAndName menu, string name)
    {
        var bar = menu._bgForBtns;
        _highlighted = null;
        if (bar == null || !bar.gameObject.activeSelf) return;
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
        if (_shown?.Window == page.gameObject) _shown = null;
    }

    internal static void Tick()
    {
        if (All.Count == 0 || !GamePages.IsOpen) return;
        var windows = MainWindows._instance;
        FollowHighlight(windows._topLogo);
        var page = All.Find(p => p.Name == windows._currentWindowName);
        if (page == null) { _shown = null; return; }

        var parameters = windows._currentWindowParams;
        var pointer = parameters?.Pointer ?? IntPtr.Zero;
        var now = (GlobalValues.CurrentDate.Date.Ticks, GameEvents.Career, GameEvents.Changes);
        var opened = page != _shown || pointer != _drawnParams;
        if (!opened && (Skips.IsSkipping || !page.Stale && now == _drawnFor)) return;
        (page.Player, page.Team, page.Stale, _shown, _drawnFor, _drawnParams) = (parameters?.TryCast<DataPlayer>(), parameters?.TryCast<DataTeam>(), false, page, now, pointer);
        Ui.Font ??= windows._nameWindow.font;
        InDepth.Pause(); // Until this page asks for it.
        try { Fill(page, windows, keepScroll: !opened); }
        catch (Exception e) { Plugin.Logger.LogError($"{page.ModId}: the page {page.Name} failed: {e}"); }
    }

    private static void Fill(ModPage page, MainWindows windows, bool keepScroll)
    {
        const float left = 40f, top = 16f;
        windows._nameWindow.text = page.Title(page);
        var window = page.Window!.GetComponent<RectTransform>();
        var scrolled = keepScroll && page.Content != null ? page.Content.anchoredPosition.y : 0f;
        for (var i = window.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(window.GetChild(i).gameObject);
        var (width, height) = (window.rect.width - left * 2f, window.rect.height - top * 2f);
        var content = page.Content = Ui.Scroll(window, left, top, width, height);
        var panel = new Panel(content, content.sizeDelta.x);
        page.Draw(page, panel);
        Ui.SetHeight(content, Math.Max(height, panel.Height + 20f));
        content.anchoredPosition = new Vector2(content.anchoredPosition.x, scrolled);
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
            ImageConversion.LoadImage(picture, bytes);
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
