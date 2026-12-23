using System;
using HarmonyLib;

namespace QualityLib;

[HarmonyPatch(typeof(DayScreenPresenter), nameof(DayScreenPresenter.ShowOutcome))]
internal static class PageHistoryPatch
{
    private static void Prefix(out (MainWindows Windows, string Page, IntPtr Parameters, int BackCount)? __state)
    {
        __state = null;
        try
        {
            var windows = MainWindows._instance;
            if (windows != null && windows._currentWindowName is { } page)
                __state = (windows, page, windows._currentWindowParams?.Pointer ?? IntPtr.Zero, windows._historyBack.Count);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not read the page history before the day's outcome: {e}"); }
    }

    private static void Postfix(bool __runOriginal, (MainWindows Windows, string Page, IntPtr Parameters, int BackCount)? __state)
    {
        if (!__runOriginal || __state is not { } before) return;
        try
        {
            var windows = MainWindows._instance;
            if (windows != null && windows == before.Windows && windows._currentWindowName == before.Page
                && (windows._currentWindowParams?.Pointer ?? IntPtr.Zero) == before.Parameters
                && windows._historyBack.Count == before.BackCount + 1)
                windows._historyBack.Pop();
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not remove the repeated page from the history: {e}"); }
    }
}
