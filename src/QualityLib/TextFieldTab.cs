using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace QualityLib;

internal static class TextFieldTab
{
    private static (TMP_InputField Field, bool Backwards)? _pending;

    internal static void Queue(TMP_InputField field, bool backwards) => _pending = (field, backwards);

    // Let Unity process the key and any mouse click before handing focus to another field.
    internal static void Finish()
    {
        if (_pending is not { } tab) return;
        _pending = null;
        try { Move(tab.Field, tab.Backwards); }
        catch (Exception e) { Plugin.Logger.LogError($"Could not move between text boxes: {e}"); }
    }

    private static void Move(TMP_InputField field, bool backwards)
    {
        var events = EventSystem.current;
        if (!Hotkeys.TabBetweenFields || events == null || field == null || !field.isFocused
            || events.currentSelectedGameObject != field.gameObject || KeepsTab(field)) return;

        var window = WindowOf(field);
        if (window == null) return;
        var pointer = new PointerEventData(events);
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        var fields = new List<(TMP_InputField Field, Vector2 Point)>();
        foreach (var input in window.GetComponentsInChildren<TMP_InputField>())
        {
            if (CanClick(input, events, pointer, hits, out var point) && WindowOf(input) == window) fields.Add((input, point));
        }
        if (fields.Count < 2) return;

        var order = fields.OrderByDescending(f => Mathf.Round(f.Point.y)).ThenBy(f => f.Point.x).Select(f => f.Field).ToList();
        var index = order.FindIndex(input => input == field);
        if (index < 0) return;
        var next = order[(index + (backwards ? order.Count - 1 : 1)) % order.Count];

        // Deselecting runs TMP's normal end edit. Its listeners can close or redraw the window.
        events.SetSelectedGameObject(null);
        if (events == null || EventSystem.current != events || events.currentSelectedGameObject != null || next == null
            || !CanClick(next, events, pointer, hits, out _) || WindowOf(next) != window) return;
        events.SetSelectedGameObject(next.gameObject);
        if (next == null || events.currentSelectedGameObject != next.gameObject) return;
        next.ActivateInputField();
        next.selectionStringAnchorPosition = 0;
        next.selectionStringFocusPosition = next.text.Length;
    }

    private static bool KeepsTab(TMP_InputField field)
    {
        if (field.lineType == TMP_InputField.LineType.SingleLine) return false;
        return field.onValidateInput != null || field.characterValidation is TMP_InputField.CharacterValidation.None
            or TMP_InputField.CharacterValidation.Regex or TMP_InputField.CharacterValidation.CustomValidator;
    }

    private static Transform? WindowOf(TMP_InputField field)
    {
        var canvas = field.GetComponentInParent<Canvas>();
        if (canvas == null) return null;
        // The game can put pages, dialogs and the setup forms on a shared canvas.
        var fieldTransform = field.transform;
        var root = canvas.rootCanvas.transform;
        if (canvas.overrideSorting && canvas.transform != root) root = canvas.transform;
        var branch = canvas.transform;
        for (var node = fieldTransform; node != null; node = node.parent)
        {
            if (node.GetComponent<PopupBgController>() != null || node.GetComponent<Windows>() != null
                || node.GetComponent<UserWindows>() != null || node.GetComponent<ContractOfferPopup>() != null
                || node.GetComponent<TransferOfferPopup>() != null || node.GetComponent<CreateManagerVC>() != null
                || node.GetComponent<CreateOrganizationVC>() != null) return node;
            if (node == root) break;
            if (node != fieldTransform && node.parent == root) branch = node;
        }
        return branch;
    }

    private static bool CanClick(TMP_InputField field, EventSystem events, PointerEventData pointer,
        Il2CppSystem.Collections.Generic.List<RaycastResult> hits, out Vector2 point)
    {
        point = default;
        if (!field.isActiveAndEnabled || !field.IsInteractable() || field.readOnly) return false;
        var canvas = field.GetComponentInParent<Canvas>();
        var graphic = field.targetGraphic != null ? field.targetGraphic : field.textComponent;
        if (canvas == null || !canvas.isActiveAndEnabled || graphic == null || graphic.canvasRenderer.GetInheritedAlpha() <= 0f
            || field.transform.TryCast<RectTransform>() is not { } rect) return false;
        var root = canvas.rootCanvas;
        var camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
        if (point.x < 0f || point.x >= Screen.width || point.y < 0f || point.y >= Screen.height) return false;

        pointer.position = point;
        events.RaycastAll(pointer, hits);
        return hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(field.transform);
    }
}
