using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>
/// Shows an overview in the place of the game's list on the Mail page. The game's window, history, search box and reader stay. If anything here
/// fails, all of it goes away and the game's own page is back.
/// </summary>
internal static partial class MailWindow
{
    internal const string Name = "QualityMail";

    private static readonly Type[] Patches = { typeof(MailRenewPatch), typeof(MailArrivePatch), typeof(MailClickPatch), typeof(MailFirstPatch), typeof(MailHistoryPatch), typeof(MailSwitchPatch) };
    private static readonly List<(CanvasGroup Group, float Alpha, bool Interactable, bool Blocks)> Hidden = new();
    private static readonly PageSize Size = new();

    private static InboxWindow? _window;
    private static RectTransform? _root;
    private static CanvasGroup? _reader; // The game's reader with its frame.
    private static bool _on, _groupTabs = true, _highlights = true, _failed, _warned, _dirty;
    private static bool _away = true; // The player has been elsewhere since it was last drawn.
    private static bool _wasBehind; // Something was in front of the open email in the last frame.

    /// <summary>While the game's arrows at the top take the player back or forward.</summary>
    internal static bool Returning;

    internal static bool IsOn
    {
        get => _on;
        set
        {
            if (value) Plugin.Need(Mark("the new Mail page"), Patches);
            (_on, _failed, _dirty) = (value, false, true);
        }
    }

    internal static bool GroupTabs
    {
        get => _groupTabs;
        set
        {
            if (_groupTabs != value) (_tab, _start) = (0, null);
            (_groupTabs, _dirty) = (value, true);
        }
    }

    internal static bool Highlights { get => _highlights; set => (_highlights, _dirty) = (value, true); }

    internal static bool IsMounted => _root != null && _window != null;
    internal static bool IsReading => IsMounted && _reading;
    private static bool IsWanted => _on && !_failed && Patches.All(Plugin.IsAttached);

    /// <summary>The game wants to draw its list again. True if there is ours instead.</summary>
    internal static bool Renewing(InboxWindow window)
    {
        _dirty = true;
        if (!IsWanted || !MainThreadGuard.IsMainThread || !window.IsShown) return false;
        // Not only when it is drawn next: during a skip that can take a while, and the buttons of an answered email would stay.
        if (_window == window && IsReading)
        {
            // After the back arrow nothing else draws the reader, and what its buttons allow may have changed.
            if (_away && Returning) window._emailView.Refresh();
            else RefreshAnswered();
        }
        Mount(window);
        if (_away) Arrive();
        return true;
    }

    /// <summary>The game wants to open an email by itself, because the page was opened. That would mark it read.</summary>
    internal static bool Arriving(InboxWindow window)
    {
        if (!IsWanted || !IsMounted || _window != window) return false;
        Arrive();
        return true;
    }

    /// <summary>Something else in the game wants this email open.</summary>
    internal static bool Clicking(InboxWindow window, DataEmail? email)
    {
        if (!IsWanted || !IsMounted || _window != window) return false;
        if (email != null) Open(email);
        return true;
    }

    internal static bool ClickingFirst(InboxWindow window) => Clicking(window, DataEmails.GetActive() ?? DataEmails.GetLastUnread());

    /// <summary>The player chose a page in the side menu. With Mail open already and everything read, the game does nothing else that shows it.</summary>
    internal static void Switching(string? page)
    {
        if (IsWanted && IsMounted && string.Equals(page, "inbox", StringComparison.OrdinalIgnoreCase)) Arrive();
    }

    private static void Arrive()
    {
        (_away, _dirty) = (false, true);
        if (Returning) return; // To what was open before.
        (_reading, _tab, _start, _isMonth, _view) = (false, 0, null, false, null);
    }

    private static void Mount(InboxWindow window)
    {
        if (_root != null && _window == window) return;
        Release();
        var (reader, search) = (window._emailView.transform, window._quickSearch.transform);
        if (reader == window.transform || search.IsChildOf(reader) || reader.IsChildOf(search)) throw new InvalidOperationException("the reader and the search box can't be told apart");
        _window = window;
        _root = Ui.Empty(window.transform, Name);
        _root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Hide(window.transform, reader, search);
        // It counts the game's own list, and is a part of the search box.
        if (window._emailCounter is { } counter && counter != null && counter.transform.IsChildOf(search)) Show(Keep(counter.transform), false);
        if (_reader == null) throw new InvalidOperationException("the reader isn't on the page");
        (_drawn, _width, _dirty) = (null, 0f, true);
    }

    /// <summary>Makes the game's own invisible, except for the reader and the search box. It stays switched on, as the game expects.</summary>
    private static void Hide(Transform parent, Transform reader, Transform search)
    {
        for (var i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child == _root || child == search) continue;
            var hasReader = reader.IsChildOf(child);
            if (hasReader || search.IsChildOf(child))
            {
                if (hasReader && !search.IsChildOf(child) && _reader == null) _reader = Keep(child);
                if (child != reader) Hide(child, reader, search);
                continue;
            }
            Show(Keep(child), false);
        }
    }

    private static CanvasGroup Keep(Transform part)
    {
        var group = part.GetComponent<CanvasGroup>();
        if (group == null) group = part.gameObject.AddComponent<CanvasGroup>();
        Hidden.Add((group, group.alpha, group.interactable, group.blocksRaycasts));
        return group;
    }

    private static void Show(CanvasGroup group, bool shown) => (group.alpha, group.interactable, group.blocksRaycasts) = (shown ? 1f : 0f, shown, shown);

    private static void Release()
    {
        foreach (var (group, alpha, interactable, blocks) in Hidden)
            if (group != null) (group.alpha, group.interactable, group.blocksRaycasts) = (alpha, interactable, blocks);
        Hidden.Clear();
        Ui.Remove(_root);
        if (_window != null) (_window._page, _window._shownPage) = (0, -1); // So that the game draws its list from the start.
        (_window, _root, _reader) = (null, null, null);
        DropParts();
    }

    /// <summary>Gives the page back to the game.</summary>
    private static void GiveBack()
    {
        var window = _window;
        Release();
        if (window != null && window.IsShown) window.Renew();
    }

    internal static void Fail(Exception e)
    {
        (_failed, _away) = (true, true); // If it is turned on again, it starts on the overview.
        if (!_warned) Plugin.Logger.LogWarning($"The new Mail page failed, so the game's own is shown: {e}");
        _warned = true;
        try { GiveBack(); }
        catch (Exception again) { Plugin.Logger.LogDebug($"The game's Mail page could not be drawn again: {again.Message}"); }
    }

    /// <summary>For everything the player clicks here.</summary>
    internal static void Guard(Action run)
    {
        try { run(); }
        catch (Exception e) { Fail(e); }
    }

    /// <summary>Another career was opened, or this one closed.</summary>
    internal static void Forget()
    {
        try { Release(); }
        catch (Exception e) { Plugin.Logger.LogDebug($"The Mail page was already gone: {e.Message}"); }
        (_failed, _warned, _away, _dirty) = (false, false, true, true);
        (_reading, _tab, _start, _isMonth, _view) = (false, 0, null, false, null);
        _sections = new();
        _order = Array.Empty<MailItem>();
        _there.Clear();
    }

    internal static void Tick() => Guard(() =>
    {
        if (!IsWanted)
        {
            if (_root != null) GiveBack();
            return;
        }
        // Between two careers the page can still be there for some frames, but the club is gone.
        if (GamePages.Current != "inbox" || GlobalValues.DataTeam == null || MainWindows._instance._currentWindow is not { } current || current == null)
        {
            _away = true;
            return;
        }
        if (Skips.IsSkipping || CalendarController.Instance is { IsDayInProgress: true }) return; // The game may be adding emails on another thread.
        if (_root == null || _window != current)
        {
            if (current.TryCast<InboxWindow>() is not { } window) return;
            Mount(window);
            Arrive();
        }
        if (Size.HasChanged(_window!.GetComponent<RectTransform>(), _width == 0f)) (_width, _drawn, _dirty) = (0f, null, true);
        if (_dirty)
        {
            _dirty = false;
            Draw();
        }
        (_reading ? _narrow : _list)?.Tick();
        if (Input.anyKeyDown) Keys(Input.GetKeyDown);
        _wasBehind = _reading && HomeEditor.IsBehind();
    });

    /// <summary>Whether a window, menu or list lies over the page. The game may have closed it with this same key a moment ago.</summary>
    private static bool IsBehind => _wasBehind || HomeEditor.IsBehind();

    /// <summary>Page up and Page down, or the buttons at the top of a controller, go to the emails before and after the open one.</summary>
    internal static void Keys(Func<KeyCode, bool> pressed)
    {
        if (EventSystem.current is not { } events || events == null || Hotkeys.IsTyping() || IsBehind) return;
        if (_reading && (pressed(KeyCode.PageDown) || pressed(KeyCode.JoystickButton5))) Move(true);
        else if (_reading && (pressed(KeyCode.PageUp) || pressed(KeyCode.JoystickButton4))) Move(false);
        else if (_reading && pressed(KeyCode.JoystickButton1)) Back();
        // Unity moves between buttons by itself once one is selected.
        else if ((pressed(KeyCode.DownArrow) || pressed(KeyCode.UpArrow)) && (events.currentSelectedGameObject == null || !events.currentSelectedGameObject.activeInHierarchy))
            (_reading ? _narrow : _list)?.Focus();
    }

    /// <summary>Escape leaves an open email first.</summary>
    internal static bool Escape()
    {
        if (!IsReading || GamePages.Current != "inbox" || IsBehind) return false;
        Back();
        return true;
    }
}

/// <summary>The game calls this for each change of the emails, a search, and when the page opens.</summary>
[HarmonyPatch(typeof(InboxWindow), nameof(InboxWindow.Renew))]
internal static class MailRenewPatch
{
    private static bool Prefix(InboxWindow __instance)
    {
        try { return !MailWindow.Renewing(__instance); }
        catch (Exception e) { MailWindow.Fail(e); return true; }
    }
}

[HarmonyPatch(typeof(InboxWindow), nameof(InboxWindow.ShowWithoutTurning))]
internal static class MailArrivePatch
{
    private static bool Prefix(InboxWindow __instance)
    {
        try { return !MailWindow.Arriving(__instance); }
        catch (Exception e) { MailWindow.Fail(e); return true; }
    }
}

[HarmonyPatch(typeof(InboxWindow), nameof(InboxWindow.ClickEmail))]
internal static class MailClickPatch
{
    private static bool Prefix(InboxWindow __instance, DataEmail? email)
    {
        try { return !MailWindow.Clicking(__instance, email); }
        catch (Exception e) { MailWindow.Fail(e); return true; }
    }
}

[HarmonyPatch(typeof(InboxWindow), nameof(InboxWindow.ClickFirstMessage))]
internal static class MailFirstPatch
{
    private static bool Prefix(InboxWindow __instance)
    {
        try { return !MailWindow.ClickingFirst(__instance); }
        catch (Exception e) { MailWindow.Fail(e); return true; }
    }
}

/// <summary>Not InboxWindow.Init, which is generic. The arrows at the top and links use another overload.</summary>
[HarmonyPatch(typeof(MainWindows), nameof(MainWindows.SwitchWindows), typeof(string))]
internal static class MailSwitchPatch
{
    private static void Prefix(string? __0)
    {
        try { MailWindow.Switching(__0); }
        catch (Exception e) { MailWindow.Fail(e); }
    }
}

internal static class MailHistoryPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(MainWindows), nameof(MainWindows.GoBack));
        yield return AccessTools.Method(typeof(MainWindows), nameof(MainWindows.GoForward));
    }

    private static void Prefix() => MailWindow.Returning = true;
    private static void Finalizer() => MailWindow.Returning = false;
}
