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

    /// <summary>Draws the page again on the next frame, for example after the player picked something on it.</summary>
    public void Refresh() => Stale = true;
}

/// <summary>Adds full pages to the game.</summary>
public static class ModPages
{
    internal static readonly List<ModPage> All = new();
    private static ModPage? _shown;
    private static (long Day, int Career, int Changes) _drawnFor;

    /// <summary>Adds a page. Call it when your mod loads.</summary>
    /// <param name="name">A short name for the page, such as "scouting-board". Your plugin id is put in front.</param>
    /// <param name="title">The title at the top. Asked each time the page is drawn.</param>
    /// <param name="draw">Fills the page. Runs when it opens and after each day, match and signing.</param>
    /// <param name="button">The text of the button on the left, or null for a page that is opened from somewhere else.</param>
    /// <param name="icon">Name of a white PNG embedded in your DLL, for the button.</param>
    /// <param name="after">The game's page the button goes below, as in <see cref="GamePages.Names"/>.</param>
    /// <param name="isShown">Whether the button is there. Asked every time the left side is set up and after your page's settings change.</param>
    public static ModPage Add(string modId, string name, Func<ModPage, string> title, Action<ModPage, Panel> draw, string? button = null, string? icon = null, string after = "statistic", Func<bool>? isShown = null)
    {
        Plugin.Need("pages of mods", typeof(PagesReadyPatch));
        var page = new ModPage { ModId = modId, Name = $"{modId}.{name}".ToLowerInvariant(), Title = title, Draw = draw, Button = button, After = after, IsShown = isShown };
        if (icon != null) page.Icon = Pictures.Load(Assembly.GetCallingAssembly(), icon);
        All.Add(page);
        if (GamePages.IsOpen) { SetUp(page, MainWindows._instance); Refresh(); } // Otherwise when a career opens.
        return page;
    }

    /// <summary>Shows or hides the buttons on the left again, after an option changed.</summary>
    public static void Refresh()
    {
        if (MainWindows._instance != null) Arrange(MainWindows._instance);
    }

    internal static void SetUp(MainWindows windows)
    {
        _shown = null;
        foreach (var page in All) SetUp(page, windows);
        Arrange(windows);
    }

    private static void SetUp(ModPage page, MainWindows windows)
    {
        // Made like the game makes its own trophy room: an empty page next to the others.
        var model = windows._home.GetComponent<RectTransform>();
        var rect = Ui.Empty(model.parent, page.Name);
        (rect.anchorMin, rect.anchorMax, rect.pivot, rect.anchoredPosition, rect.sizeDelta) = (model.anchorMin, model.anchorMax, model.pivot, model.anchoredPosition, model.sizeDelta);
        rect.SetSiblingIndex(model.GetSiblingIndex());
        rect.gameObject.SetActive(false);
        windows._windows[page.Name] = rect.gameObject.AddComponent<TacticWindow>(); // Does nothing by itself. Unity can't add the plain kind of page.
        (page.Window, page.Content) = (rect.gameObject, null);

        page.Side = null;
        if (page.Button == null || windows._topLogo._allLeftButtons.FirstOrDefault(b => b.name == page.After) is not { } button) return;
        var side = UnityEngine.Object.Instantiate(button.gameObject, button.transform.parent);
        side.name = page.Name;
        var text = side.GetComponentInChildren<TMP_Text>(true);
        // Otherwise the game would translate it back to the button it was copied from.
        foreach (var part in text.GetComponents<MonoBehaviour>()) if (part.GetIl2CppType().Name == "LocalizeStringEvent") UnityEngine.Object.DestroyImmediate(part);
        text.text = page.Button;
        if (page.Icon != null && side.transform.Find("IconBack") is { } back)
            foreach (var image in back.GetComponentsInChildren<Image>(true)) (image.sprite, image.preserveAspect) = (page.Icon, true);
        var click = side.GetComponent<Button>();
        click.onClick = new Button.ButtonClickedEvent();
        click.onClick.AddListener((UnityEngine.Events.UnityAction)page.Open);
        click.interactable = true;
        windows._topLogo.RegisterMenuButton(click);
        page.Side = side;
    }

    /// <summary>Makes room for the extra buttons. The groups of buttons move a little closer together.</summary>
    private static void Arrange(MainWindows windows)
    {
        var shown = new List<RectTransform>();
        foreach (var button in windows._topLogo._allLeftButtons)
        {
            if (button == null || All.Any(p => p.Side == button.gameObject)) continue;
            shown.Add(button.GetComponent<RectTransform>());
        }
        if (_places.Count == 0 || _places.Keys.All(k => k == null)) { _places.Clear(); foreach (var rect in shown) _places[rect] = rect.anchoredPosition.y; }
        foreach (var page in All) page.Side?.SetActive(Ask.Any(page.IsShown ?? (() => true)));

        // The last one, Settings, sits at the bottom by itself.
        var list = shown.Where(r => _places.ContainsKey(r) && r.anchorMin.y > 0.5f).OrderByDescending(r => _places[r]).ToList();
        var extra = All.Where(p => p.Side != null && p.Side.activeSelf).ToList();
        if (list.Count < 2) return;
        const float height = 50f;
        var gaps = Enumerable.Range(1, list.Count - 1).Select(i => Math.Max(0f, _places[list[i - 1]] - _places[list[i]] - height)).ToList();
        var smaller = gaps.Sum() <= 0f ? 1f : Mathf.Clamp01(1f - Math.Max(0f, extra.Count * height - 12f) / gaps.Sum());
        var y = _places[list[0]];
        for (var i = 0; i < list.Count; i++)
        {
            if (i > 0) y -= height + gaps[i - 1] * smaller;
            list[i].anchoredPosition = new Vector2(list[i].anchoredPosition.x, y);
            foreach (var page in extra.Where(p => p.After == list[i].name))
            {
                y -= height;
                page.Side!.GetComponent<RectTransform>().anchoredPosition = new Vector2(list[i].anchoredPosition.x, y);
            }
        }
    }

    private static readonly Dictionary<RectTransform, float> _places = new();

    internal static void Tick()
    {
        if (All.Count == 0 || !GamePages.IsOpen) return;
        var windows = MainWindows._instance;
        var page = All.Find(p => p.Name == windows._currentWindowName);
        if (page == null) { _shown = null; return; }

        var player = windows._currentWindowParams?.TryCast<DataPlayer>();
        var now = (GlobalValues.CurrentDate.Ticks, GameEvents.Career, GameEvents.Changes);
        var opened = page != _shown || player?.Id != page.Player?.Id;
        if (!opened && (Skips.IsSkipping || !page.Stale && now == _drawnFor)) return;
        (page.Player, page.Stale, _shown, _drawnFor) = (player, false, page, now);
        Ui.Font ??= windows._nameWindow.font;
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
