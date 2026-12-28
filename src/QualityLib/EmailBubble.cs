using System;
using System.Linq;
using HarmonyLib;

namespace QualityLib;

/// <summary>
/// The game's round bubble left of the date, for an unread email of a mod that needs an answer. The game only has one for its own emails, and
/// that one greys out Continue. So this is a copy beside it, which the game doesn't ask.
/// </summary>
[HarmonyPatch(typeof(DayTaskVC), nameof(DayTaskVC.OnEmailMessage))]
internal static class EmailBubblePatch
{
    internal const string Name = "QualityEmailBubble";

    private static DayTaskView? _view;
    private static DataEmail? _email;
    private static bool _failed;

    /// <summary>The game calls this for every change of the emails, for each new day and when a career opens.</summary>
    private static void Postfix(DayTaskVC __instance)
    {
        if (_failed || !MainThreadGuard.IsMainThread) return;
        try { Show(__instance._emailTaskView); }
        catch (Exception e)
        {
            _failed = true;
            Plugin.Logger.LogError($"Could not show the bubble for an email, so there is none: {e}");
            try { if (_view != null) _view.gameObject.SetActive(false); }
            catch (Exception again) { Plugin.Logger.LogDebug($"The bubble was already gone: {again.Message}"); }
        }
    }

    private static void Show(DayTaskView source)
    {
        var email = EmailCards.Unanswered().LastOrDefault(e => !e.IsRead);
        if (email == null)
        {
            _email = null;
            if (_view != null) _view.gameObject.SetActive(false);
            return;
        }
        if (_view == null) _view = Copy(source);
        else if (_email?.Pointer == email.Pointer && _view.gameObject.activeSelf) return; // It would jump again.
        _email = email;
        _view.Setup(email.Author.ImageId, email.Author.ImageType);
    }

    private static DayTaskView Copy(DayTaskView source)
    {
        var view = UnityEngine.Object.Instantiate(source, source.transform.parent, false);
        view.name = Name;
        view.gameObject.SetActive(false); // Setup lets it appear as the game's own do.
        view.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
        view.OnClick = (Il2CppSystem.Action)(Action)(() => Ui.Safely("opening an email", () => { if (_email != null) Emails.Open(_email); }));
        return view;
    }
}
