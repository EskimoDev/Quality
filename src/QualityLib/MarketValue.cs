using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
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

    /// <summary>
    /// A short public fact below the value, even when the value itself is hidden. The first nonempty answer counts.
    /// A line break splits a heading from its number: both look like the market value's, on the line of the reputation.
    /// Without one the text is shown on one line.
    /// </summary>
    public static event Func<DataPlayer, string?>? Beside
    {
        add { Plugin.Need(Mark("the market value on a player's page"), typeof(PlayerPageValuePatch), typeof(PlayerPageShownPatch)); _beside += value; }
        remove => _beside -= value;
    }
    private static Func<DataPlayer, string?>? _beside;

    /// <summary>Shows it on the Attributes tab of a player's page, beside Potential.</summary>
    public static bool OnPlayerPages
    {
        get => _onPlayerPages;
        set
        {
            if (value == _onPlayerPages) return;
            _onPlayerPages = value;
            if (value) Plugin.Need(Mark("the market value on a player's page"), typeof(PlayerPageValuePatch), typeof(PlayerPageShownPatch));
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

    private const float Least = 12f, Space = 6f; // The smallest letters that can still be read, and the room kept to each side.

    /// <summary>Fills in the section between the Potential stars and the radar chart, or hides it. It is made the first time, in the part that holds both, so it moves with them.</summary>
    internal static void Show(PlayerOverview tab, DataPlayer? player)
    {
        var stars = tab._potential.rectTransform;
        var around = stars.parent;
        while (!tab._radar.transform.IsChildOf(around)) around = around.parent;
        var found = around.Find(Name);
        var value = _onPlayerPages && player != null ? TextOf(player) : "";
        var extra = player == null ? null : Ask.First<Func<DataPlayer, string?>, string?>(_beside, ask => ask(player), "");
        if (value == "" && string.IsNullOrEmpty(extra))
        {
            if (found != null) found.gameObject.SetActive(false);
            return;
        }

        RectTransform root;
        if (found != null) root = found.GetComponent<RectTransform>();
        else
        {
            root = Ui.Empty(around, Name);
            (root.anchorMin, root.anchorMax, root.offsetMin, root.offsetMax) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        }
        root.gameObject.SetActive(true);
        // The game has only just filled in the page.
        Canvas.ForceUpdateCanvases();

        var star = Box(around, stars);
        var title = TitleOfPotential(tab, around, root, star);
        var size = title != null ? title.fontSize : 18f;
        var titleY = title != null ? Box(around, title.rectTransform).center.y : star.center.y + 30f;
        // The top of the coloured strip of the reputation, and the game's heading above it.
        var strip = tab._reputationBackGos.Where(g => g != null && g.activeSelf)
            .Select(g => (float?)Box(around, g.GetComponent<RectTransform>()).yMax).Where(y => y < star.yMin).Max();
        var reputation = TitleOfReputation(tab, around, root, star, title, strip);
        var reputationY = reputation != null ? Box(around, reputation.rectTransform).center.y : titleY - size * 4f;

        // The gap on these lines: from the stars, or a longer word on their side, to the first word of the radar.
        var (top, bottom) = (titleY + size, Math.Min(star.center.y - size * 2f, Math.Max(star.center.y - size * 4f, strip ?? float.MinValue)));
        var (left, right) = (star.xMax, float.MaxValue);
        foreach (var graphic in tab.GetComponentsInChildren<Graphic>(true))
        {
            if (!IsOn(tab, graphic) || graphic.transform.IsChildOf(root) || graphic.TryCast<TMP_Text>() == null && graphic.TryCast<Text>() == null) continue;
            if (Drawn(around, graphic) is not { } other || other.yMax <= bottom || other.yMin >= top) continue;
            if (other.xMin >= star.xMax) right = Math.Min(right, other.xMin);
            else left = Math.Max(left, other.xMax);
        }
        if (right == float.MaxValue) right = Box(around, tab._radar.GetComponent<RectTransform>()).xMin;
        if (left >= right) left = star.xMax;
        var (middle, width) = ((left + right) / 2f, Math.Max(80f, right - left - 2f * Space));

        var room = around.GetComponent<RectTransform>().rect;
        var plain = tab._team.font;
        Ui.Font ??= plain;
        // Both numbers look the same, and so do both headings.
        var big = size * 1.35f;
        var high = big * 1.35f;
        TextMeshProUGUI Write(string name, string words)
        {
            var old = root.Find(name);
            var text = old != null ? old.GetComponent<TextMeshProUGUI>() : Ui.Text(root, "", big, Look.Text, TextAlignmentOptions.Left);
            (text.name, text.font, text.fontStyle, text.color) = (name, title != null ? title.font : plain, FontStyles.Bold, Look.Text);
            (text.enableAutoSizing, text.fontSizeMin, text.fontSizeMax) = (true, Math.Min(big, Least), big);
            (text.textWrappingMode, text.overflowMode) = (TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
            text.text = words;
            text.gameObject.SetActive(words != "");
            return text;
        }

        var lines = (extra ?? "").Split('\n', 2);
        var numbers = new[] { Write("Value", value), Write("Sum", lines[^1]) };
        var headings = new[]
        {
            Heading(tab, root, "Heading", value != "" ? T("Market value") : "", title),
            Heading(tab, root, "ClauseHeading", lines.Length == 2 ? lines[0] : "", title),
        };
        var widths = Fit(around, headings, size, width);

        // The headings start at the same place and so do the numbers, so that the dollar signs stand in one line. Both pairs are in the middle of the gap.
        var lengths = numbers.Select(n => n.text == "" ? 0f : Math.Min(width, n.GetPreferredValues(n.text, 2000f, 0f).x + 1f)).ToArray();
        var start = middle - widths.Max() / 2f;
        var longest = Enumerable.Range(0, 2).Where(i => headings[i] != null).Select(i => lengths[i]).DefaultIfEmpty().Max();
        float[] lineOfHeading = { titleY, reputationY };
        // As far below its heading as the stars are below Potential.
        float[] lineOfNumber = { star.center.y, reputationY - (titleY - star.center.y) };
        for (var i = 0; i < 2; i++)
        {
            // A line without a heading is in the middle by itself.
            var from = middle - (headings[i] != null ? longest : lengths[i]) / 2f;
            Ui.Place(numbers[i].rectTransform, from - room.xMin, room.yMax - (lineOfNumber[i] + high / 2f), lengths[i], high);
            if (headings[i] is not { } heading) continue;
            var drawn = Extent(around, heading.Root);
            heading.Root.anchoredPosition += new Vector2(start - drawn.xMin, lineOfHeading[i] - Box(around, heading.Caption.rectTransform).center.y);
        }

        // The sum of the clause stays clear of the reputation's strip: it moves up with its heading, but not into the market value.
        if (strip is not { } edge || numbers[1].text == "" || Drawn(around, numbers[1]) is not { } sum || sum.yMin >= edge + 2f) return;
        var lift = edge + 2f - sum.yMin;
        if (value != "" && Drawn(around, numbers[0]) is { } above)
        {
            var highest = headings[1] is { } second ? Math.Max(sum.yMax, Extent(around, second.Root).yMax) : sum.yMax;
            lift = Math.Min(lift, Math.Max(0f, above.yMin - highest));
        }
        numbers[1].rectTransform.anchoredPosition += new Vector2(0f, lift);
        if (headings[1] is { } moved) moved.Root.anchoredPosition += new Vector2(0f, lift);
    }

    /// <summary>A copy of the game's own Potential heading with other words, or null, and the old one hidden, without words.</summary>
    private static (RectTransform Root, TMP_Text Caption)? Heading(PlayerOverview tab, RectTransform root, string name, string words, TMP_Text? title)
    {
        var old = root.Find(name);
        if (words == "")
        {
            if (old != null) old.gameObject.SetActive(false);
            return null;
        }
        var heading = old != null ? old.GetComponent<RectTransform>() : MakeHeading(tab, root, name, words, title);
        heading.gameObject.SetActive(true);
        var texts = heading.GetComponentsInChildren<TMP_Text>(true);
        var caption = texts.LastOrDefault(t => HasLetters(t.text)) ?? texts.Last();
        // A sign that is part of the game's words stays in front of ours.
        var sign = title == null ? "" : Regex.Match(title.text, @"^(?:<[^>]*>|[^\p{L}<])*").Value;
        caption.text = sign + words;
        if (title != null) (caption.font, caption.fontStyle, caption.color) = (title.font, title.fontStyle, title.color);
        (caption.enableAutoSizing, caption.textWrappingMode, caption.overflowMode) = (false, TextWrappingModes.NoWrap, TextOverflowModes.Overflow);
        caption.horizontalAlignment = HorizontalAlignmentOptions.Left;
        return (heading, caption);
    }

    /// <summary>Shrinks the headings together until the longest fits the gap, and says how wide each is then.</summary>
    private static float[] Fit(Transform around, (RectTransform Root, TMP_Text Caption)?[] headings, float full, float width)
    {
        static void Widen(RectTransform heading, TMP_Text caption, float to)
        {
            var box = caption.rectTransform;
            box.offsetMax = new Vector2(box.offsetMax.x + to - box.rect.width, box.offsetMax.y);
            LayoutRebuilder.ForceRebuildLayoutImmediate(heading);
        }

        var widths = new float[headings.Length];
        for (var letters = full; ; letters -= 1f)
        {
            for (var i = 0; i < headings.Length; i++)
            {
                if (headings[i] is not { } one) continue;
                var (heading, caption) = one;
                caption.fontSize = Math.Max(letters, Least);
                Widen(heading, caption, caption.GetPreferredValues(caption.text, 2000f, 0f).x + 1f);
                widths[i] = Extent(around, heading).width;
            }
            if (widths.Max() <= width || letters <= Least) break;
        }
        for (var i = 0; i < headings.Length; i++)
        {
            if (headings[i] is not { } one || widths[i] <= width) continue;
            var (heading, caption) = one;
            caption.overflowMode = TextOverflowModes.Ellipsis;
            Widen(heading, caption, Math.Max(20f, caption.rectTransform.rect.width - (widths[i] - width)));
            widths[i] = Extent(around, heading).width;
        }
        return widths;
    }

    /// <summary>Where a heading is drawn, with its sign.</summary>
    private static Rect Extent(Transform around, RectTransform heading) => heading.GetComponentsInChildren<Graphic>(true)
        // Letters from a second font are objects of their own, and their text counts them already.
        .Where(g => g.gameObject.activeSelf && g.enabled && g.color.a > 0f && g.TryCast<TMP_SubMeshUI>() == null)
        .Select(g => Drawn(around, g)).Where(r => r != null).Select(r => r!.Value)
        .Aggregate((a, b) => Rect.MinMaxRect(Math.Min(a.xMin, b.xMin), Math.Min(a.yMin, b.yMin), Math.Max(a.xMax, b.xMax), Math.Max(a.yMax, b.yMax)));

    private static RectTransform MakeHeading(PlayerOverview tab, RectTransform root, string name, string words, TMP_Text? title)
    {
        if (title != null && HeadingAround(tab, title) is { } source)
        {
            try
            {
                var copy = Native.Copy(source, root, name, model => Native.Drop(model.Find("Separator")));
                var size = source.GetComponent<RectTransform>().rect.size;
                Ui.Place(copy, 0f, 0f, size.x, size.y);
                return copy;
            }
            catch (Exception e) { Plugin.Logger.LogWarning($"The game's heading on a player's page can't be copied: {e.Message}"); }
        }
        var made = NativeUi.Heading(root, words).Rect;
        made.name = name;
        return made;
    }

    /// <summary>The words right above the stars.</summary>
    private static TMP_Text? TitleOfPotential(PlayerOverview tab, Transform around, Transform ours, Rect star) => GameWords(tab, around, ours)
        .Where(t => t.At.center.y > star.center.y && t.At.center.y - star.center.y < star.height * 3f && t.At.xMin > star.xMin - 80f && t.At.xMin < star.xMax)
        .OrderBy(t => t.At.center.y)
        .Select(t => t.Text)
        .FirstOrDefault();

    /// <summary>The words between the stars and the reputation's strip that start where Potential does.</summary>
    private static TMP_Text? TitleOfReputation(PlayerOverview tab, Transform around, Transform ours, Rect star, TMP_Text? potential, float? strip)
    {
        var start = potential != null && Drawn(around, potential) is { } heading ? heading.xMin : star.xMin;
        var lowest = strip ?? star.center.y - star.height * 6f;
        return GameWords(tab, around, ours)
            .Where(t => t.At.center.y < star.yMin && t.At.center.y > lowest && Math.Abs(t.At.xMin - start) < 40f)
            .OrderBy(t => t.At.center.y)
            .Select(t => t.Text)
            .FirstOrDefault();
    }

    /// <summary>Whether a part shows once the tab does. The game fills the tab in before it switches it on, so the tab itself doesn't count.</summary>
    private static bool IsOn(PlayerOverview tab, Behaviour part)
    {
        if (!part.enabled) return false;
        for (var at = part.transform; at != null && at.Pointer != tab.transform.Pointer; at = at.parent)
            if (!at.gameObject.activeSelf) return false;
        return true;
    }

    /// <summary>The game's own words on the tab, and where they are.</summary>
    private static IEnumerable<(TMP_Text Text, Rect At)> GameWords(PlayerOverview tab, Transform around, Transform ours) => tab.GetComponentsInChildren<TMP_Text>(true)
        .Where(t => IsOn(tab, t) && !t.transform.IsChildOf(ours)
            && !t.transform.IsChildOf(tab._mainRoleDropdown.transform) && HasLetters(t.text))
        .Select(t => (Text: t, At: Drawn(around, t)))
        .Where(t => t.At != null)
        .Select(t => (t.Text, t.At!.Value));

    /// <summary>The whole heading these words belong to, or null if its sign can't be taken along.</summary>
    private static Transform? HeadingAround(PlayerOverview tab, TMP_Text title)
    {
        var others = new[] { tab._potential.transform, tab._radar.transform, tab._mainRoleDropdown.transform, tab._secondaryRoleContainer.transform, tab._reputation.transform };
        var block = title.transform;
        while (block.parent != null && block.parent.Pointer != tab.transform.Pointer && !others.Any(o => o.IsChildOf(block.parent))) block = block.parent;
        // Another title in there means it is more than one heading.
        if (block.GetComponentsInChildren<TMP_Text>(true).Count(t => HasLetters(t.text)) != 1) block = title.transform;
        var hasSign = block.GetComponentsInChildren<Graphic>(true).Count(g => g.TryCast<TMP_SubMeshUI>() == null) > 1|| title.text.Contains('»') || title.text.Contains("<sprite");
        return hasSign ? block : null;
    }

    private static bool HasLetters(string? text) => text != null && Regex.Replace(text, "<[^>]*>", "").Any(char.IsLetter);

    private static Rect Box(Transform around, RectTransform part) => Between(around, part, part.rect.min, part.rect.max);

    /// <summary>Where something is drawn, as this part counts, or null if it draws nothing.</summary>
    private static Rect? Drawn(Transform around, Graphic graphic)
    {
        // The box of a text may be much wider than its letters, or narrower.
        var text = graphic.TryCast<TMP_Text>();
        if (text == null) return Box(around, graphic.rectTransform);
        if (string.IsNullOrWhiteSpace(text.text)) return null;
        text.ForceMeshUpdate(true);
        var letters = text.textBounds;
        return letters.size.x > 0f ? Between(around, text.rectTransform, letters.min, letters.max) : null;
    }

    private static Rect Between(Transform around, Transform part, Vector3 low, Vector3 high)
    {
        var (from, to) = (around.InverseTransformPoint(part.TransformPoint(low)), around.InverseTransformPoint(part.TransformPoint(high)));
        return Rect.MinMaxRect(from.x, from.y, to.x, to.y);
    }
}

/// <summary>Runs for every player the page shows, also when it is only drawn again. The trophies are the last thing the game fills in.</summary>
[HarmonyPatch(typeof(PlayerOverview), nameof(PlayerOverview.Renew))]
internal static class PlayerPageValuePatch
{
    private static void Postfix(PlayerOverview __instance, DataUser user) => Show(__instance, user?.TryCast<DataPlayer>());

    internal static void Show(PlayerOverview tab, DataPlayer? player) => Ui.Safely("the market value on a player's page", () =>
    {
        if (!tab.isActiveAndEnabled) return; // New words can't be measured then. PlayerPageShownPatch comes once the tab is on.
        try { MarketValue.Show(tab, player); }
        catch
        {
            // Or the numbers of the player before would stay.
            foreach (var part in tab.GetComponentsInChildren<RectTransform>(true))
                if (part.name == MarketValue.Name) part.gameObject.SetActive(false);
            throw;
        }
    });
}

/// <summary>The game fills the first tab in before it switches it on, if another tab was open for the player before.</summary>
[HarmonyPatch(typeof(Player), nameof(Player.SwapWindow))]
internal static class PlayerPageShownPatch
{
    private static void Postfix(Player __instance)
    {
        if (__instance._overview?.TryCast<PlayerOverview>() is { } tab) PlayerPageValuePatch.Show(tab, __instance._player);
    }
}
