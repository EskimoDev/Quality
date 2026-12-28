using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

// Renew runs on open, on a change to the cart and after a tick, including the other tick it can turn off.
[HarmonyPatch(typeof(PopupOrder), nameof(PopupOrder.Renew))]
internal static class OrderPatch
{
    private static ShopOrder? _shown;
    private static bool _fitting;
    private static (bool Any, bool Best) _on;

    // The options menu opens over ORDER, and an order drawn with the shortcuts off can still hold owned items.
    internal static void CheckTurnedOn()
    {
        if (GamePages.Current != "shop") return;
        var now = (Shop.IsOn, Shop.ShowBest);
        if (now == _on) return;
        _on = now;
        var order = PopupCreator.Instance._orderPopup;
        if (now.IsOn && order.gameObject.activeInHierarchy) order.Renew();
    }

    internal static void CheckSettings()
    {
        if (_shown == null) return;
        if (_shown.Order == null) { _shown = null; return; }
        if (!Shop.ShowBest)
        {
            _shown.Remove();
            _shown = null;
        }
        else if (_shown.Order.gameObject.activeInHierarchy && _shown.Changed) _shown.Order.Renew();
    }

    // A sponsor's reward can be an item that still waits in the cart, and the game would charge for it again. It can also be
    // better than a pick in the cart. The game draws the rows after this, so the calls to Renew from here need nothing added.
    private static void Prefix(PopupOrder __instance)
    {
        if (_fitting) return;
        try
        {
            if (!Shop.IsOn || !__instance.gameObject.activeInHierarchy) return;
            _fitting = true;
            ShopCart.Tidy();
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not tidy the cart: {e}"); }
        finally { _fitting = false; }
    }

    private static void Postfix(PopupOrder __instance)
    {
        if (_fitting) return;
        try
        {
            var enabled = Shop.ShowBest;
            if (_shown?.Order != __instance || !enabled)
            {
                _shown?.Remove();
                _shown = null;
            }
            if (!enabled || !__instance.gameObject.activeInHierarchy) return;
            (_shown ??= new ShopOrder(__instance)).Refresh();
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"Could not add the shop shortcuts: {e}");
            Ui.Safely("restoring the order window", () => _shown?.Remove());
            _shown = null;
        }
    }

    internal static void Fit(PopupOrder order)
    {
        if (!Shop.ShowBest) return;
        try
        {
            _fitting = true;
            foreach (var item in ShopRules.ToRemove(DataShopItems.InCart.Snapshot(), DataShopItems.GetCartTotal(),
                         DataFinances.Get(BudgetType.OPERATIONAL)))
                DataShopItems.RemoveFromCart(item);
        }
        finally { _fitting = false; order.Renew(); }
    }
}

internal sealed class ShopOrder
{
    internal readonly PopupOrder Order;
    private readonly RectTransform _window, _scroll, _warning, _extra;
    private readonly Vector2 _size, _scrollSize, _scrollAt, _warningAt;
    private readonly TMP_Text _source;
    private readonly Dictionary<IntPtr, Replacement> _lines = new();

    // The model, brand and tick are anchored to the top. Keep the two centred parts level with them.
    private sealed class Replacement
    {
        private readonly RectTransform _row, _price, _delete;
        private readonly float _height, _left;
        private readonly Vector2 _priceAt, _deleteAt;
        internal readonly TMP_Text Line;

        internal Replacement(ShopShortItemPrefab row, TMP_Text line)
        {
            Line = line;
            line.fontSize = 14f;
            _left = row._nameBrand.rectTransform.anchoredPosition.x;
            _row = row.GetComponent<RectTransform>();
            _price = row._price.rectTransform;
            _delete = row._delete.GetComponent<RectTransform>();
            (_height, _priceAt, _deleteAt) = (_row.sizeDelta.y, _price.anchoredPosition, _delete.anchoredPosition);
        }

        internal void Show(DataShopItem? old)
        {
            Line.gameObject.SetActive(old != null);
            // The maker's name ends a little above the bottom of the row, so the line can start there.
            var extra = old == null ? 0f : Write(Line, T($"replaces {CreatorDataEmails.Emails.ShopItemModel(old)}"), _left, _height - 5f, 400f) - 5f;
            Ui.SetHeight(_row, _height + extra);
            _price.anchoredPosition = _priceAt + new Vector2(0f, extra / 2f);
            _delete.anchoredPosition = _deleteAt + new Vector2(0f, extra / 2f);
        }
    }

    private CanvasGroup? _clear;
    private Toggle? _all;
    private RectTransform? _fit;
    private TMP_Text? _count, _summary, _shortage;
    private (bool Free, bool Unlocked, string Language, int Budget) _shown;
    private static (bool, bool, string, int) State => (Shop.IsFree, Shop.IsUnlocked, Translations.Language, DataFinances.Get(BudgetType.OPERATIONAL));
    internal bool Changed => _shown != State;

    internal ShopOrder(PopupOrder order)
    {
        Order = order;
        _window = order.transform.Find("Container").GetComponent<RectTransform>();
        _scroll = _window.Find("Content/Scroll View").GetComponent<RectTransform>();
        _warning = order._noMoney.GetComponent<RectTransform>();
        _source = order._items[0]._autoApplyRoot.GetComponentInChildren<TMP_Text>(true);
        (_size, _scrollSize, _scrollAt, _warningAt) = (_window.sizeDelta, _scroll.sizeDelta, _scroll.anchoredPosition, _warning.anchoredPosition);
        _extra = Ui.Empty(_window, "Shop shortcuts");
        Ui.Fill(_extra, 0f);
    }

    internal void Remove()
    {
        if (_window == null) return;
        Ui.Remove(_extra);
        foreach (var parts in _lines.Values)
        {
            parts.Show(null);
            Ui.Remove(parts.Line.rectTransform);
        }
        if (_clear != null)
        {
            _clear.ignoreParentGroups = false;
            UnityEngine.Object.Destroy(_clear);
        }
        (_window.sizeDelta, _scroll.sizeDelta, _scroll.anchoredPosition, _warning.anchoredPosition) = (_size, _scrollSize, _scrollAt, _warningAt);
    }

    private TMP_Text Label(Transform parent, string name) => Label(_source, parent, name);

    // The game's label gets its light letters from a text style, which TextMeshPro puts around the words as a tag.
    // Rich text has to stay on, or the tag is shown instead of used.
    internal static TMP_Text Label(TMP_Text source, Transform parent, string name)
    {
        var text = Native.Copy(source, parent, name, _ => { }).GetComponent<TMP_Text>();
        text.raycastTarget = false;
        text.richText = true;
        text.alignment = TextAlignmentOptions.Left;
        text.enableAutoSizing = false;
        text.fontSize = 16f;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        return text;
    }

    internal static float Write(TMP_Text label, string value, float x, float y, float width)
    {
        label.text = value;
        var height = Mathf.Ceil(label.GetPreferredValues(value, width, 0f).y) + 5f;
        Ui.Place(label.rectTransform, x, y, width, height);
        return height;
    }

    private void Replacements()
    {
        var equipped = DataShopItems.Equipped.Snapshot();
        foreach (var row in Order._items.Snapshot())
        {
            if (!row.gameObject.activeSelf || row == Order._tradeInRow) continue;
            var old = row._autoApply.isOn ? ShopRules.Installed(equipped, row._item.Type) : null;
            if (!_lines.TryGetValue(row.Pointer, out var parts))
            {
                if (old == null) continue;
                _lines[row.Pointer] = parts = new Replacement(row, Label(row.transform, "Replaces"));
            }
            parts.Show(old);
        }
    }

    private static List<DataShopItem> Gear() => DataShopItems.InCart.Snapshot().Where(i => i.Type != TypeShopItem.BOOTCAMP).ToList();

    private void SetAll(bool value)
    {
        if (!Shop.ShowBest) return;
        foreach (var group in Gear().GroupBy(i => i.Type))
        {
            var best = ShopRules.Best(group);
            foreach (var item in group)
            {
                var tick = value && item.Pointer == best.Pointer;
                if (item.AutoApply == tick) continue;
                item.AutoApply = tick;
                ShopCart.Added(item, Pick.ByHand);
            }
        }
        Order.Renew();
    }

    internal static Toggle Tick(PopupOrder order, Transform parent, string name, Action<bool> change)
    {
        var root = Native.Copy(order._items[0]._autoApplyRoot.transform, parent, name, rect =>
        {
            var toggle = rect.GetComponentInChildren<Toggle>(true);
            toggle.group = null;
            toggle.onValueChanged = new Toggle.ToggleEvent();
            var button = rect.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.enabled = true;
        });
        var box = root.GetComponentInChildren<Toggle>(true);
        box.interactable = true;
        box.onValueChanged.AddListener((UnityAction<bool>)(Action<bool>)(v => Ui.Safely(name, () => change(v))));
        root.GetComponent<Button>().onClick.AddListener((UnityAction)(() => box.isOn = !box.isOn));
        return box;
    }

    // Needs the finished layout, as a scroll bar moves the ticks of the rows.
    private void Header(RectTransform content)
    {
        const float right = 545f, smallest = 12f / 18f;
        _all ??= Tick(Order, _extra, "Auto-install all", SetAll);
        var gear = Gear();
        _all.interactable = gear.Count > 0;
        _all.SetIsOnWithoutNotify(gear.Count > 0 && gear.GroupBy(i => i.Type).All(g => ShopRules.Best(g).AutoApply));
        var wide = TickCaption(_all, T("Auto-install all"), 540f);
        // Long words get smaller first. Only if that isn't enough, the tick moves to the left of the others.
        var left = Mathf.Min(TicksAt(content), right - 34f - (wide - 44f) * smallest);
        Ui.Place(_all.transform.parent.GetComponent<RectTransform>(), left, 44f, Mathf.Min(wide, right - left), 40f);
        _all.transform.parent.gameObject.SetActive(gear.Count > 0);

        var count = DataShopItems.InCart.Count;
        _count ??= Label(_extra, "Items");
        _count.textWrappingMode = TextWrappingModes.NoWrap;
        _count.text = T(count, "1 item", $"{count} items");
        Ui.Place(_count.rectTransform, 20f, 44f, left - 28f, 40f);
    }

    // Where the ticks of the rows start, from the left edge of the window.
    private float TicksAt(RectTransform content)
    {
        var row = Order._items.Snapshot().FirstOrDefault(r => r.gameObject.activeSelf && r != Order._tradeInRow);
        if (row == null) return 346f;
        var tick = row._autoApplyRoot.GetComponent<RectTransform>();
        return content.anchoredPosition.x + row.GetComponent<RectTransform>().rect.width * tick.anchorMin.x
            + tick.anchoredPosition.x - tick.rect.width * tick.pivot.x;
    }

    internal static float TickCaption(Toggle tick, string caption, float limit)
    {
        var label = tick.transform.parent.GetComponentInChildren<TMP_Text>(true);
        label.text = caption;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.enableAutoSizing = true;
        label.fontSizeMin = 10f;
        label.fontSizeMax = 18f;
        label.alignment = TextAlignmentOptions.Left;
        label.raycastTarget = true;
        return Mathf.Clamp(label.GetPreferredValues(label.text).x + 44f, 190f, limit);
    }

    internal static string Money(long amount) => (amount < 0 ? "-$" : "$") + StringUtils.ToAbbreviatedString((double)Math.Abs(amount));

    private static string Summary(int budget, int total, bool isShort)
    {
        var plan = ShopCart.Plan();
        var lines = new List<string>();
        static string Names(List<TypeShopItem> types) => string.Join(", ", types.Select(ShopCart.TabName));
        if (plan.Installed.Count > 0) lines.Add(T($"Already the best you can use: {Names(plan.Installed)}"));
        if (plan.Owned.Count > 0) lines.Add(T($"Already owned, not installed: {Names(plan.Owned)}"));
        lines.Add(Balance(budget, total, isShort));
        return string.Join("\n", lines);
    }

    internal static string Balance(int budget, int total, bool isShort) =>
        T($"Operating budget: {Money(budget)}") + (isShort ? "" : "\n" + T($"Left afterwards: {Money((long)budget - total)}"));

    internal static string Short(int budget, int total) => T($"{Money((long)total - budget)} short");

    internal void Refresh()
    {
        const float top = 88f;
        _shown = State;
        Replacements();
        var budget = _shown.Budget;
        var total = DataShopItems.GetCartTotal();
        var shortfall = !DataShopItems.CanAffordCart();
        _summary ??= Label(_extra, "Budget");
        // A free order drops the price, but the game still pays for the old basecamp.
        var cost = _shown.Free ? -DataShopItems.GetTradeInCredit() : total;
        var notes = Write(_summary, Summary(budget, cost, shortfall), 20f, 0f, 520f);
        // The footer disables both buttons. Only Clear can ignore that group.
        _clear ??= Order._buttons.transform.Find("Clear").gameObject.AddComponent<CanvasGroup>();
        _clear.ignoreParentGroups = shortfall;
        _fit ??= ShopCart.Green(Order, _extra, "Fit to budget", () => OrderPatch.Fit(Order));
        _shortage ??= Label(_extra, "Shortage");
        _fit.gameObject.SetActive(shortfall);
        _shortage.gameObject.SetActive(shortfall);

        // The scroll view is anchored at the top, with a fixed height. Growing Content alone leaves it unchanged.
        var bottom = notes + 86f;
        if (shortfall)
        {
            var width = ShopCart.Caption(_fit, T("Fit to budget"), 300f);
            var label = Write(_shortage, Short(budget, total), 20f, 0f, 500f - width);
            var space = Mathf.Max(44f, label);
            bottom = notes + 112f + space;
            _fit.GetComponent<Button>().interactable = Gear().Count != 0;
            var middle = 106f + space / 2f;
            FromBottom(_fit, 540f - width, middle, width, 32f);
            FromBottom(_shortage.rectTransform, 20f, middle, 500f - width, label);
        }
        var content = _scroll.GetComponent<ScrollRect>().content;
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        var screen = Order.GetComponent<RectTransform>().rect.height;
        // Never lower than the game's own window, and only as high as the rows need.
        var height = Mathf.Min(screen - 40f, Mathf.Max(_size.y, top + bottom + content.rect.height + 10f));
        Ui.SetHeight(_window, height);
        _scroll.anchoredPosition = _scrollAt + new Vector2(0f, 50f - top);
        Ui.SetHeight(_scroll, height - top - bottom);
        Ui.Place(_summary.rectTransform, 20f, height - bottom + 6f, 520f, notes);
        _warning.anchoredPosition = new Vector2(_warningAt.x, 85f - (height - 50f) / 2f);
        // From the scroll view down, so that the rows already make room for the scroll bar.
        LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll);
        Header(content);
    }

    private static void FromBottom(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = Vector2.zero;
        rect.pivot = new Vector2(0f, 0.5f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }
}
