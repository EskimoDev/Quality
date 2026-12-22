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
        ["home"] = "Home", ["inbox"] = "Mail", ["talk"] = "Talk", ["squad"] = "Squad", ["staffsquad"] = "Staff", ["training"] = "Training",
        ["tactic"] = "Strategies", ["scouting"] = "Scouting", ["transfers"] = "Transfers", ["tournaments"] = "Tournaments", ["statistic"] = "Statistics",
        ["basecamp"] = "Basecamp", ["shop"] = "Shop", ["sponsors"] = "Sponsors", ["finances"] = "Finances", ["glossary"] = "Glossary", ["settings"] = "Settings",
    };

    /// <summary>True while a career's pages are on screen, so not in the main menu or a watched match.</summary>
    public static bool IsOpen => MainWindows._instance != null && MainWindows._instance.gameObject.activeInHierarchy;

    /// <summary>
    /// Opens a page exactly as a click on its button would. Returns false if the player couldn't have clicked it now, for example
    /// because a window covers it, a day is passing or the page is already open.
    /// </summary>
    public static bool Open(string name)
    {
        if (!IsOpen) return false;
        var button = Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b.name == name && b.gameObject.activeInHierarchy);
        if (button == null || !button.IsInteractable() || !IsOnTop(button)) return false;
        button.onClick.Invoke();
        return true;
    }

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
}
