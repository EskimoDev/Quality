using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>
/// Copies of the game's own interface parts, made while it runs. They look exactly like the real ones, because they are the same parts.
/// Everything that made the original do something is taken out before the copy wakes up.
/// </summary>
internal static class Native
{
    private static Transform? _workshop;

    // Things are put together in here first. Nothing inside runs, because it is switched off.
    internal static Transform Workshop
    {
        get
        {
            if (_workshop != null) return _workshop;
            var holder = new GameObject("QualityLib workshop");
            holder.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(holder);
            return _workshop = holder.transform;
        }
    }

    // One cleaned copy of each part. The next ones are made from it, so they are quick and don't need the original's page.
    private static readonly Dictionary<string, RectTransform> Models = new();
    private static readonly HashSet<string> Broken = new();

    /// <summary>
    /// A fresh copy of one of the game's parts, or null if it has to be drawn instead: the player chose another style, the part isn't there
    /// yet, such as in the main menu before a career was opened, or a game update changed it.
    /// </summary>
    /// <param name="find">Finds the original. Only asked until there is a copy.</param>
    /// <param name="prepare">Tidies up the first copy while the game's components are still on it, so their fields can be used to find things.</param>
    /// <param name="keep">Names of the game's own components that stay, because they do the work.</param>
    internal static RectTransform? Take(string kind, Transform parent, Func<Component?> find, Action<RectTransform> prepare, params string[] keep)
    {
        if (!Look.IsGame || Broken.Contains(kind)) return null;
        try
        {
            if (!Models.TryGetValue(kind, out var model) || model == null)
            {
                var source = find();
                if (source == null) return null;
                Models[kind] = model = Copy(source, Workshop, kind, prepare, keep);
            }
            var copy = UnityEngine.Object.Instantiate(model.gameObject, parent, false);
            copy.name = kind;
            return copy.GetComponent<RectTransform>();
        }
        catch (Exception e)
        {
            Broken.Add(kind);
            Plugin.Logger.LogWarning($"The game's {kind} can't be copied, so it is drawn instead: {e.Message}");
            return null;
        }
    }

    /// <summary>Has a part copied that a page will need later, so that the page opens sooner.</summary>
    /// <param name="make">Puts the part into an empty place that is switched off and thrown away again. Only the model stays.</param>
    internal static void MakeAhead(Action<RectTransform> make)
    {
        var place = Ui.Empty(Workshop, "Ahead");
        try { make(place); }
        finally { UnityEngine.Object.DestroyImmediate(place.gameObject); }
    }

    /// <summary>Gives parts that couldn't be copied another chance.</summary>
    internal static void Retry() => Broken.Clear();

    /// <summary>A copy with only its looks: pictures, words, layout, and how a button lights up.</summary>
    internal static RectTransform Copy(Component source, Transform parent, string name, Action<RectTransform>? prepare = null, params string[] keep)
    {
        var copy = UnityEngine.Object.Instantiate(source.gameObject, Workshop);
        try
        {
            prepare?.Invoke(copy.GetComponent<RectTransform>());
            bool Stays(MonoBehaviour part) => part.GetIl2CppType() is var type && (type.Namespace is "UnityEngine.UI" or "TMPro" || keep.Contains(type.Name));
            // Some parts need another one to be there, and can only go after it. A few rounds are enough for that.
            for (var round = 0; round < 3; round++)
                foreach (var part in copy.GetComponentsInChildren<MonoBehaviour>(true))
                    if (part != null && !Stays(part)) UnityEngine.Object.DestroyImmediate(part);
            var left = copy.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(part => part != null && !Stays(part));
            if (left != null) throw new InvalidOperationException($"{left.GetIl2CppType().Name} can't be taken out of {source.name}");
            // Letters from a second font are objects of their own. Each text makes them again for its new words.
            if (prepare != null)
                foreach (var letters in copy.GetComponentsInChildren<TMP_SubMeshUI>(true)) UnityEngine.Object.DestroyImmediate(letters.gameObject);
        }
        catch { UnityEngine.Object.DestroyImmediate(copy); throw; }
        copy.name = name;
        copy.SetActive(true);
        var rect = copy.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    /// <summary>A copy of a button that has words on it, with its size, glow and sound of its own.</summary>
    internal static RectTransform Button(Button source, Transform parent, string name, string caption, Action onClick)
    {
        var rect = Copy(source, parent, name);
        var button = rect.GetComponent<Button>();
        // A new event, as the copied one still calls what the original was set up with.
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Ui.Safely(name, onClick)));
        button.interactable = true;
        foreach (var text in rect.GetComponentsInChildren<TMP_Text>(true)) text.text = caption;
        return rect;
    }

    /// <summary>One of the game's pages, also while it isn't open. Outside a career there is only Settings.</summary>
    internal static T? Page<T>() where T : Windows
    {
        if (MainWindows._instance is not { } windows || windows == null) return Find<T>();
        foreach (var page in new[] { windows._setting, windows._squad, windows._scouting, windows._statistic })
            if (page != null && page.TryCast<T>() is { } found) return found;
        return null;
    }

    /// <summary>The game's windows with a question and with a message. There are none in the main menu.</summary>
    internal static PopupYesNo? Question => PopupCreator._instance is { } popups && popups != null && popups._popupYesNo != null ? popups._popupYesNo : null;
    internal static Popup? Message => PopupCreator._instance is { } popups && popups != null && popups._notification != null ? popups._notification : null;

    /// <summary>The first one of its kind, wherever it is. Searching everything takes a while, so only for something that is kept.</summary>
    internal static T? Find<T>() where T : Component => Resources.FindObjectsOfTypeAll<T>().FirstOrDefault(part => part.gameObject.scene.IsValid());

    /// <summary>Something inside a part by its name, however deep.</summary>
    internal static RectTransform Inside(Component part, string name) =>
        part.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == name) ?? throw new InvalidOperationException($"there is no {name} in {part.name}");

    /// <summary>Takes something out of a copy that isn't awake yet.</summary>
    internal static void Drop(params Component?[] parts)
    {
        foreach (var part in parts) if (part != null) UnityEngine.Object.DestroyImmediate(part.gameObject);
    }

    /// <summary>Gives a copy a size of its own, however the original was laid out.</summary>
    internal static void Size(RectTransform rect, float width, float height) => Ui.Place(rect, 0f, 0f, width, height);
}
