using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class InterfaceTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("interface: Settings and Continue", Mod, Settings);
        Tests.Register("interface: lists and pages", Mod, Lists);
        Tests.Register("interface: Escape while editing", Mod, Editing);
        Tests.Register("interface: Escape over a game dropdown", Mod, GameDropdown);
        Tests.Register("interface: Home frames", Mod, Frames);
        Tests.Register("interface: Escape after a skip", Mod, Summary, fresh: true);
    }

    private static Button? Shown(string name) => BuiltInCommands.Active<Button>().FirstOrDefault(b => b.name == name);
    private static void Escape() => Hotkeys.Run(key => key == KeyCode.Escape);

    private static IEnumerable<Wait> Settings()
    {
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f, "settings");
        const string name = "ModOptionsButton";
        Check(Shown(name) == null, "Quality is on Home");
        Check(GamePages.Open("settings"), "couldn't open Settings");
        yield return Wait.Pause(0f); // One LateUpdate, even when the test game isn't drawing every frame.
        var button = Shown(name) ?? throw new TestFailed("Quality missed the first frame of Settings");
        Same("QUALITY", button.GetComponentInChildren<TMP_Text>().text.ToUpperInvariant(), "the green button's caption");
        var pointer = new PointerEventData(EventSystem.current);
        var face = button.image;
        Check(face != null && face.sprite != null, "no green button face");
        var source = CalendarController.Instance._continueText.GetComponentInParent<Button>();
        if (source != null) Same(source.colors.fadeDuration, button.colors.fadeDuration, "fade time compared with Continue");
        var wait = button.colors.fadeDuration + 0.1f;
        button.OnPointerExit(pointer);
        yield return Wait.Pause(wait);
        var normal = face.canvasRenderer.GetColor();
        var sprite = face.overrideSprite;
        button.OnPointerEnter(pointer);
        yield return Wait.Pause(wait);
        Check(face.canvasRenderer.GetColor() != normal || face.overrideSprite != sprite, "hover didn't light the button");
        button.OnPointerExit(pointer);
        yield return Wait.Pause(wait);
        Check(face.canvasRenderer.GetColor() == normal && face.overrideSprite == sprite, "the button stayed lit");

        Set(Mod, "Look:Style", MenuStyle.System);
        button = Shown(name)!;
        Same("Quality", button.GetComponentInChildren<TMP_Text>().text, "the System caption");
        Check(button.transform.Find("Face") == null, "System got the game's glow");
        button.onClick.Invoke();
        yield return Wait.Pause(0f);
        Check(Shown(name) == null && Shown("Close") != null, "Settings button and menu overlapped");
        Escape();
        yield return Wait.Pause(0f);
        Check(Shown(name) != null && Shown("Close") == null, "Escape didn't return to Settings");
        Check(GamePages.Open("home"), "couldn't leave Settings");
        yield return Wait.Pause(0f);
        Check(Shown(name) == null, "Quality was still visible after leaving Settings");
    }

    private static IEnumerable<Wait> Lists()
    {
        yield return Wait.Pause(0f); // The test before may have pressed Escape in this frame, and only one counts.
        var quality = ModMenu.Pages.Single(p => p.ModId == Mod);
        foreach (var style in new[] { MenuStyle.EM26, MenuStyle.System })
        {
            Set(Mod, "Look:Style", style);
            ModMenu.Open(quality);
            var old = Shown("Page Look")!;
            old.onClick.Invoke();
            Check(!old.gameObject.activeInHierarchy, "the previous page was still active");
            Check(Shown("Page Home")!.image.canvasRenderer.GetColor().a == 0f, "a page tab flashed white");
            if (style == MenuStyle.EM26)
            {
                Check(BuiltInCommands.OpenDropdown("Style") && StyledDropdown.IsListOpen, "the game's list didn't open");
                Escape();
                Check(!StyledDropdown.IsListOpen, "Escape didn't close the list");
            }
            else
            {
                Shown("Style")!.onClick.Invoke();
                var list = Shown("ListCatcher")!;
                var lights = list.GetComponentsInChildren<Image>().Where(i => i.name == "Hover").ToList();
                Check(lights.Count == 2 && lights.All(i => i.canvasRenderer.GetColor().a == 0f), "a list item flashed white");
                Escape();
                Check(!list.gameObject.activeInHierarchy, "Escape didn't close the list");
            }
            var box = BuiltInCommands.Active<RectTransform>().SingleOrDefault(r => r.name == "Style" && r.GetComponent<Selectable>() != null);
            Check(ModMenu.IsOpen && box != null, "Escape closed more than the list");
            Same(style.ToString(), box!.GetComponentInChildren<TMP_Text>().text, "choice after Escape");
            yield return Wait.Pause(0f);
            Escape();
            Check(Shown("Close") == null, "the page stayed open");
            yield return Wait.Pause(0f);
        }
    }

    private static IEnumerable<Wait> Editing()
    {
        yield return Wait.Pause(0f); // The test before may have pressed Escape in this frame, and only one counts.
        var file = ConfigOf(Mod);
        var key = (ConfigEntry<KeyCode>)file[file.Keys.Single(k => k.Key == "CheatModeKey")];
        var date = (ConfigEntry<string>)file[file.Keys.Single(k => k.Key == "SkipToDate")];
        ModMenu.Open(ModMenu.Window(Plugin.Id, "Editing").Key("Test key", key).Text("Date", date));
        Shown("Test key")!.onClick.Invoke();
        Same("Press a key", Shown("Test key")!.GetComponentInChildren<TMP_Text>().text, "key prompt");
        Escape();
        Same("F8", Shown("Test key")!.GetComponentInChildren<TMP_Text>().text, "key after cancel");
        var input = Overlay.Root.GetComponentInChildren<TMP_InputField>();
        input.ActivateInputField();
        yield return Wait.Pause(0f);
        Check(input.isFocused, "couldn't focus the text box");
        Escape();
        Check(input.gameObject.activeInHierarchy, "Escape closed the window while typing");
        input.DeactivateInputField();
        yield return Wait.Pause(0f);
        Escape();
        Check(Shown("Close") == null, "Escape didn't close the window after editing");
    }

    private static IEnumerable<Wait> GameDropdown()
    {
        yield return Wait.Pause(0f); // The test before may have pressed Escape in this frame, and only one counts.
        yield return Wait.Pause(0f);
        var rect = Ui.Box(Overlay.Root, "Test dropdown", Color.white);
        try
        {
            var field = rect.gameObject.AddComponent<StyledDropdown>();
            field.options.Add(new TMP_Dropdown.OptionData("One"));
            var pointer = new PointerEventData(EventSystem.current);
            field.OnPointerClick(pointer);
            Check(StyledDropdown.IsListOpen, "the game's dropdown didn't open");
            ModMenu.Open(ModMenu.Window(Plugin.Id, "Over a list"));
            Escape();
            field.OnCancel(pointer);
            Check(Shown("Close") == null && StyledDropdown.IsListOpen, "the same press closed both windows");
            yield return Wait.Pause(0f);
            Check(StyledDropdown.IsListOpen, "the game's list disappeared before Cancel");
            field.OnCancel(pointer);
            Check(!StyledDropdown.IsListOpen, "the game didn't get the next Cancel");
        }
        finally
        {
            ModMenu.Close();
            Ui.Remove(rect);
        }
    }

    private static IEnumerable<Wait> Frames()
    {
        GamePages.Open("home");
        yield return BuiltInCommands.PageReady("home", 0.5f);
        var season = BuiltInCommands.Active<TMP_Text>().FirstOrDefault(t => t.text == "Season" && t.transform.parent.name == "QualityPanel");
        SkipIf(season == null, "no Season panel on this Home page");
        var panel = season!.transform.parent;
        var frame = panel.Find("Frame").GetComponent<Image>();
        var tile = panel.Find("Content/Number").GetComponent<RectTransform>();
        Check(frame.sprite != null && !frame.raycastTarget, "missing frame or it catches clicks");
        var bottom = frame.rectTransform.InverseTransformPoint(tile.TransformPoint(tile.rect.min));
        Same(15, Mathf.RoundToInt(bottom.y - frame.rectTransform.rect.yMin), "space under Season");
        Set(Mod, "Home:Enabled", false);
        Check(!BuiltInCommands.Active<RectTransform>().Any(t => t.name == "QualityPanel"), "a panel remained with Home off");
    }

    private static IEnumerable<Wait> Summary()
    {
        foreach (var choice in new[] { "Off", "Window" })
        {
            Situation.Clear();
            Set(Mod, "Summary", choice);
            var previous = Skips.Last;
            foreach (var wait in QualityTests.AdvanceWithoutPause(skip: true)) yield return wait;
            yield return Wait.Pause(0f);
            Check(Skips.Last != previous, "the skip didn't finish");
            if (choice == "Off") Check(Shown("Close") == null, "a window appeared with summaries off");
            else
            {
                Check(Overlay.Root.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "YOUR SKIP"), "no full summary");
                Escape();
                Check(Shown("Close") == null, "Escape didn't dismiss the summary");
            }
        }
    }
}
