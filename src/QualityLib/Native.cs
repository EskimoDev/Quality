using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>
/// Copies of the game's own buttons and panels, made while it runs. They look exactly like the real ones, because they are the same parts.
/// Everything that made the original do something is taken out before the copy wakes up.
/// </summary>
internal static class Native
{
    private static Transform? _workshop;

    // Things are put together in here first. Nothing inside runs, because it is switched off.
    private static Transform Workshop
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

    /// <summary>A copy with only its looks: pictures, words, layout, and how a button lights up.</summary>
    internal static RectTransform Copy(Component source, Transform parent, string name)
    {
        var copy = UnityEngine.Object.Instantiate(source.gameObject, Workshop);
        try
        {
            // Some parts need another one to be there, and can only go after it. A few rounds are enough for that.
            for (var round = 0; round < 3; round++)
                foreach (var part in copy.GetComponentsInChildren<MonoBehaviour>(true))
                    if (part != null && !IsLook(part)) UnityEngine.Object.DestroyImmediate(part);
            var left = copy.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(part => part != null && !IsLook(part));
            if (left != null) throw new InvalidOperationException($"{left.GetIl2CppType().Name} can't be taken out of {source.name}");
        }
        catch { UnityEngine.Object.DestroyImmediate(copy); throw; }
        copy.name = name;
        copy.SetActive(true);
        var rect = copy.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    private static bool IsLook(MonoBehaviour part) => part.GetIl2CppType().Namespace is "UnityEngine.UI" or "TMPro";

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
}
