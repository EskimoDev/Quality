using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>What a player is worth, as far as the Transfer tab of the player's page shows it.</summary>
public static class MarketValue
{
    internal const string Name = "QualityMarketValue";
    private static bool _onPlayerPages;

    /// <summary>Shows it on the Attributes tab of a player's page, below Form, Health and PR.</summary>
    public static bool OnPlayerPages
    {
        get => _onPlayerPages;
        set
        {
            if (value == _onPlayerPages) return;
            _onPlayerPages = value;
            if (value) Plugin.Need(Mark("the market value on a player's page"), typeof(PlayerPageValuePatch));
            GamePages.Refresh();
        }
    }

    /// <summary>The number on the Transfer tab, or null where the game shows none: for a retired player, and for one your scout can't judge.</summary>
    public static int? Of(DataPlayer player)
    {
        if (player.Retired) return null;
        // As the tab decides it. Without a scout the level is 0.
        var isKnown = !string.IsNullOrEmpty(player.TeamId) && DataTeam.IsOwnedByUser(player.TeamId)
            || (DataStaffs.GetMyStaffByRole(StaffRole.Scout)?.GetAttributeLevel(AttributeType.Playerability) ?? 0) >= (int)player.Rating;
        return isKnown ? player.TransferCost : null;
    }

    /// <summary>As short as on the tab and with a dollar sign, a question mark if your scout can't judge the player, or empty for a retired one.</summary>
    public static string TextOf(DataPlayer player) => player.Retired ? "" : Of(player) is { } value ? T($"${StaticEngine.FormatNumber(value)}") : "?";

    /// <summary>Fills in the label below the three gauges, or hides it. It is made the first time and belongs to the same part as the gauges, so it moves with them.</summary>
    internal static void Show(PlayerOverview tab, DataPlayer? player)
    {
        var gauges = new[] { tab._formImage, tab._healthImage, tab._prImage }.Select(i => i.rectTransform).ToArray();
        var around = gauges[0].parent;
        while (!gauges.All(g => g.IsChildOf(around))) around = around.parent;
        var label = around.Find(Name);
        var value = _onPlayerPages && player != null ? TextOf(player) : "";
        if (value == "")
        {
            if (label != null) label.gameObject.SetActive(false);
            return;
        }

        var like = tab._nowStaffText != null ? tab._nowStaffText : tab._team;
        TMP_Text text;
        if (label != null) text = label.GetComponent<TMP_Text>();
        else
        {
            Ui.Font ??= like.font;
            text = Ui.Text(around, "", like.fontSize, Look.Soft);
            text.name = Name;
            text.font = like.font;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        }
        text.text = $"{T("Market value")}  <b><color=#ffffff>{value}</color></b>";
        text.gameObject.SetActive(true);

        // Trophies and a line about the player together push the gauges down to the line across the page. There is only room beside a row above them then.
        var isCrowded = tab._honours != null && tab._honours.gameObject.activeSelf && tab._nowStaffText != null && tab._nowStaffText.gameObject.activeSelf;
        text.alignment = isCrowded ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;

        const float gap = 20f, height = 24f, space = 16f;
        var room = around.GetComponent<RectTransform>().rect;
        var corners = gauges.SelectMany(g => new[] { g.rect.min, g.rect.max }.Select(c => around.InverseTransformPoint(g.TransformPoint(new Vector3(c.x, c.y, 0f))))).ToList();
        var (left, right, bottom) = (corners.Min(c => c.x), corners.Max(c => c.x), corners.Min(c => c.y));
        var (from, width, down) = (left, right - left, room.yMax - bottom + gap);
        if (isCrowded)
        {
            // The game has only just filled in the rows.
            Canvas.ForceUpdateCanvases();
            var rows = new (Component At, GameObject[] Parts)[]
            {
                (tab._mentalStatus._text, new[] { tab._physicalStatus.gameObject, tab._mentalStatus.gameObject, tab._academy }),
                (tab._country, new[] { tab._country.gameObject }),
                (tab._team, new[] { tab._team.gameObject }),
            };
            width = text.preferredWidth;
            from = right - width;
            var row = rows.FirstOrDefault(r => r.Parts.Max(p => RightEnd(around, p)) + space <= from).At;
            if (row == null)
            {
                text.gameObject.SetActive(false);
                return;
            }
            var box = row.GetComponent<RectTransform>();
            down = room.yMax - around.InverseTransformPoint(box.TransformPoint(box.rect.center)).y - height / 2f;
        }
        Ui.Place(text.rectTransform, from - room.xMin, down, width, height);
    }

    /// <summary>How far to the right anything is drawn in this part, as its parent counts. Nothing is drawn in a hidden one.</summary>
    private static float RightEnd(Transform around, GameObject part) => part.GetComponentsInChildren<Graphic>().Select(graphic =>
    {
        // The box of a text may be much wider than its letters, or narrower.
        var text = graphic.TryCast<TMP_Text>();
        if (text != null)
        {
            if (string.IsNullOrWhiteSpace(text.text)) return float.MinValue;
            text.ForceMeshUpdate();
        }
        Vector3 end = text != null ? text.textBounds.max : (Vector3)graphic.rectTransform.rect.max;
        return around.InverseTransformPoint(graphic.transform.TransformPoint(end)).x;
    }).DefaultIfEmpty(float.MinValue).Max();
}

/// <summary>Runs for every player the page shows, also when it is only drawn again. The trophies are the last thing the game fills in.</summary>
[HarmonyPatch(typeof(PlayerOverview), nameof(PlayerOverview.Renew))]
internal static class PlayerPageValuePatch
{
    private static void Postfix(PlayerOverview __instance, DataUser user) => Ui.Safely("the market value on a player's page", () => MarketValue.Show(__instance, user?.TryCast<DataPlayer>()));
}
