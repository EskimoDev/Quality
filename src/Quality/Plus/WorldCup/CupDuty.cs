using System;
using System.Linq;
using HarmonyLib;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Quality;

/// <summary>One badge of our own where the two status badges are. Theirs are only made invisible for as long as ours shows.</summary>
internal static class CupDuty
{
    private const string Mark = "Cup duty";

    internal static void Attach()
    {
        try
        {
            new Harmony(QualityPlus.Id + ".duty").Patch(AccessTools.Method(typeof(SquadWindow), nameof(SquadWindow.Renew)),
                postfix: new HarmonyMethod(typeof(CupDuty), nameof(Show)));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not attach the national duty badge. {e}"); }
    }

    internal static void Refresh()
    {
        try
        {
            if (MainWindows._instance?._currentWindow?.TryCast<SquadWindow>() is { } squad) Show(squad);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not refresh national duty. {e}"); }
    }

    private static void Show(SquadWindow __instance)
    {
        try
        {
            var cup = WorldCup.Current;
            // From the first match day on. The squads of a Masters lock the day before it.
            var playing = cup is { End: CupEnd.Playing, Field.Count: > 0 } && WorldCup.Today >= cup.DateOf(cup.IsMasters ? 6 : 2) && WorldCup.Today <= cup.Last;
            var words = cup is { IsMasters: true } ? T($"Nations Masters until {cup.Last:d MMMM}") : T("On national duty until 8 January");
            foreach (var card in __instance.GetComponentsInChildren<PlayerSquadCard>(true))
            {
                var old = card.transform.Find(Mark);
                var away = playing && card._player is { } player && DataTeam.IsOwnedByUser(player.TeamId)
                    && cup!.Field.Any(t => t.Five.Any(p => p.Id == player.Id));
                if (!away)
                {
                    if (old == null || !old.gameObject.activeSelf) continue;
                    old.gameObject.SetActive(false);
                    Hide(card._physicalStatusView.gameObject, false);
                    Hide(card._mentalStatusView.gameObject, false);
                    continue;
                }
                if (old != null)
                {
                    old.GetComponentInChildren<TMP_Text>(true).text = words; // It can be left from the event before.
                    old.gameObject.SetActive(true);
                }
                else if (!Draw(card, words)) continue;
                Hide(card._physicalStatusView.gameObject, true);
                Hide(card._mentalStatusView.gameObject, true);
            }
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not show national duty. {e}"); }
    }

    // The renderer's own alpha isn't copied when the game's badge serves as the model for ours, as a component on it would be.
    private static void Hide(GameObject badge, bool hide)
    {
        foreach (var part in badge.GetComponentsInChildren<Graphic>(true)) part.canvasRenderer.SetAlpha(hide ? 0f : 1f);
    }

    private static bool Draw(PlayerSquadCard card, string words)
    {
        var parent = card.GetComponent<RectTransform>();
        var a = card._physicalStatusView.GetComponent<RectTransform>();
        var b = card._mentalStatusView.GetComponent<RectTransform>();
        Vector3 Corner(RectTransform part, Vector2 point) => parent.InverseTransformPoint(part.TransformPoint(point));
        var (lowA, lowB) = (Corner(a, a.rect.min), Corner(b, b.rect.min));
        var (highA, highB) = (Corner(a, a.rect.max), Corner(b, b.rect.max));
        var left = Mathf.Min(lowA.x, lowB.x);
        var top = Mathf.Max(highA.y, highB.y);
        var width = Mathf.Max(highA.x, highB.x) - left;
        var height = top - Mathf.Min(lowA.y, lowB.y);
        if (width <= 8f || height <= 8f) return false;
        var mark = NativeUi.Box(parent, Color.clear);
        try
        {
            mark.Rect.name = Mark;
            mark.Rect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            mark.Place(left - parent.rect.xMin, parent.rect.yMax - top, width, height);
            var badge = NativeUi.Badge(mark.Rect, words, ButtonColor.Orange);
            badge.Place(4f, 4f, width - 8f, height - 8f);
            var text = badge.Rect.GetComponentInChildren<TMP_Text>(true);
            (text.fontSizeMax, text.fontSizeMin, text.enableAutoSizing) = (16f, 10f, true);
            return true;
        }
        catch
        {
            mark.Remove();
            throw;
        }
    }
}
