using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.ReportParts;

namespace Quality;

/// <summary>
/// The card in the monthly news about players' reputation: how many rose and fell and the user's own players at the top, then the biggest name,
/// and everyone else below, grouped by the badge they have now. With nobody of the user's club, the biggest name is at the top.
/// </summary>
internal static class ReputationCard
{
    /// <summary>As in the game: a list of up to 12 is shown whole, and a longer one starts with 10.</summary>
    private const int Most = 12, Cut = 10;

    /// <summary>How many of the user's players have a portrait at the top. The others are rows.</summary>
    private const int Portraits = 3;

    /// <param name="Changes">The best badge first, as in the email.</param>
    private sealed record News(ReportEmail Email, ReputationChangesContent Content, IReadOnlyList<ReputationChange> Changes, float Scale)
    {
        internal IReadOnlyList<ReputationChange> Mine { get; } = Changes.Where(c => c.Own).ToList();
    }

    internal static void Draw(Panel panel, ReportEmail email, ReputationChangesContent content)
    {
        var changes = content.Changes.Snapshot().Where(c => c != null).ToList();
        if (changes.Count == 0) return;
        email.Frame = Neutral.Edge;
        DrawCard(panel, (root, scale) =>
        {
            var news = new News(email, content, changes, scale);
            var biggest = content.Headline;
            DrawTop(root, news, biggest);
            var y = Hero;
            if (news.Mine.Count > 0 && biggest != null) y += DrawBiggest(root, news, biggest, y);
            if (news.Mine.Count > Portraits) y += DrawMine(root, news, y);
            return y + DrawOthers(root, news, y);
        });
    }

    // Texts and badges

    private static string Text(string key) => GameText("ReputationMonthly_" + key);

    private static string ShowAllText(int count)
    {
        var slots = new Il2CppSystem.Collections.Generic.Dictionary<string, string>();
        slots.Add("count", $"{count}");
        return EmailTexts.Fill(Text("ShowAll"), slots.Cast<Il2CppSystem.Collections.Generic.IReadOnlyDictionary<string, string>>());
    }

    private static DataPlayer? PlayerOf(ReputationChange change) => string.IsNullOrEmpty(change.PlayerId) ? null : DataPlayers.Get(change.PlayerId);
    private static string NickOf(ReputationChange change) => PlayerOf(change)?.Nick is { Length: > 0 } nick ? nick : change.Nick ?? "";
    private static Action? Open(ReputationChange change) => PlayerOf(change) is { } player ? () => GamePages.OpenPlayer(player) : null;
    private static string NameOf(ReputationTier tier) => ReputationTierExtensions.GetLocalizedName(tier);
    private static Color InkOfTier(ReputationTier tier) => EmailReputationChangesView.TierColor(tier);
    private static Color InkOfChange(ReputationChange change) => change.Rose ? MvpCard.Green : MvpCard.Red;

    /// <param name="isOld">Darker, for the badge a player had before.</param>
    private static void DrawBadge(Transform root, ReputationTier tier, float x, float y, float size, bool isOld = false)
    {
        if (EmailReputationChangesView.BadgeSprite(tier) is not { } sprite || sprite == null) return;
        var badge = NativeUi.Box(root, isOld ? Hex(0x9a9a9a) : White);
        var image = badge.Rect.GetComponent<UnityEngine.UI.Image>();
        (image.sprite, image.preserveAspect) = (sprite, true);
        badge.PlaceInMiddle(x, y, size, size);
        badge.Tooltip(NameOf(tier));
    }

    /// <summary>Both badges with their names below and an arrow between them. Returns where it starts, with the space before it.</summary>
    private static float DrawChange(Transform root, ReputationChange change, float right, float y, float width)
    {
        const float arrow = 44f, old = 60f, now = 84f, names = 24f;
        var side = (width - arrow) / 2f;
        var left = right - width;
        DrawBadge(root, change.From, left + (side - old) / 2f, y + (now - old) / 2f, old, isOld: true);
        Write(root, "»", 34f, InkOfChange(change), left + side, y, arrow, now, TextAlignmentOptions.Midline, bold: true);
        DrawBadge(root, change.To, left + side + arrow + (side - now) / 2f, y, now);
        Write(root, NameOf(change.From), 16f, Soft, left, y + now + 2f, side, names, TextAlignmentOptions.Midline);
        Write(root, NameOf(change.To), 18f, InkOfTier(change.To), left + side + arrow, y + now + 2f, side, names, TextAlignmentOptions.Midline, bold: true);
        return left - 24f;
    }

    // The top

    private static void DrawTop(Transform root, News news, ReputationChange? biggest)
    {
        var stage = DrawHero(root, Neutral, null, isForPeople: true);
        if (news.Mine.Count > 0) DrawPortraits(stage, news);
        else DrawAlone(stage, news, biggest ?? news.Changes[0], biggest != null);

        var title = Label(stage, Text("Eyebrow"), 20f, White, true);
        var tall = Shrink(title, LeftWidth, 50f);
        title.Place(Left, 14f, LeftWidth, tall);
        Write(stage, ReputationLetter.MonthLabel(news.Content.Year, news.Content.Month), 17f, Soft, Left, 16f + tall, LeftWidth, 24f);

        var (rose, fell) = (news.Content.Rose, news.Content.Fell);
        // The larger answer is what happened to more players.
        var isUp = rose >= fell;
        DrawAnswer(stage, Text(isUp ? "Rose" : "Fell"), $"{(isUp ? rose : fell)}", 92f, isUp ? MvpCard.Green : MvpCard.Red, "");
        var numbers = new List<(string, string)> { ($"{(isUp ? fell : rose)}", Text(isUp ? "Fell" : "Rose")) };
        if (news.Mine.Count > 0) numbers.Add(($"{news.Mine.Count}", Text("YourClub")));
        DrawNumberBar(stage, numbers, isUp ? MvpCard.Red : MvpCard.Green, Left, 248f, LeftWidth);
    }

    /// <summary>Up to three of the user's players, the best badge first.</summary>
    private static void DrawPortraits(Transform stage, News news)
    {
        const float from = 342f, room = Wide - Margin - from, plate = 84f, badge = 40f, old = 28f, pad = 8f, arrow = 22f;
        var shown = news.Mine.Take(Portraits).ToList();
        var each = room / shown.Count;
        var width = Mathf.Min(each - 8f, 330f);
        for (var i = 0; i < shown.Count; i++)
        {
            var change = shown[i];
            // One alone stands in front of the star.
            var centre = shown.Count == 1 ? Middle + 34f : from + each * (i + 0.5f);
            var (left, top) = (centre - width / 2f, Hero - Edge - plate);
            if (PlayerOf(change) is { } player) DrawPhoto(stage, player, centre, top, 226f, news.Scale);
            Fill(stage, Hex(0x0b1018), left, top, width, plate);
            Fill(stage, InkOfChange(change), left, top, width, Edge);
            WriteName(stage, NickOf(change), null, Open(change), 22f, left + pad, top + 7f, width - 2f * pad, 28f, centred: true, isTitle: true);

            var name = Label(stage, NameOf(change.To), 15f, InkOfTier(change.To), true);
            var words = width - 2f * pad - old - arrow - badge - 6f;
            var tall = Shrink(name, words, 38f);
            var wide = Mathf.Min(words, WidthOf(name));
            var x = centre - (old + arrow + badge + 6f + wide) / 2f;
            var middle = top + 58f;
            DrawBadge(stage, change.From, x, middle - old / 2f, old, isOld: true);
            Write(stage, "»", 20f, InkOfChange(change), x + old, middle - 13f, arrow, 26f, TextAlignmentOptions.Midline, bold: true);
            DrawBadge(stage, change.To, x + old + arrow, middle - badge / 2f, badge);
            name.Place(x + old + arrow + badge + 6f, middle - tall / 2f, wide, tall);
        }
    }

    /// <summary>One player of another club in front of the star.</summary>
    private static void DrawAlone(Transform stage, News news, ReputationChange change, bool isBiggest)
    {
        if (PlayerOf(change) is { } player) DrawPhoto(stage, player, Middle, Hero - Edge, 300f, news.Scale);
        var y = 34f;
        if (isBiggest) Write(stage, Text("Headline"), 17f, White, Right, y, RightWidth, 22f, bold: true);
        y += 24f;
        WriteName(stage, NickOf(change), null, Open(change), 48f, Right, y, RightWidth, 56f, isTitle: true);
        y += 62f;
        y += Flow(stage, FactsOf(change), Right, y, RightWidth, 17f) + 12f;
        DrawChange(stage, change, Right + RightWidth, y, RightWidth);
    }

    /// <summary>The flag with the name, and the club or the game's words for a player without one.</summary>
    private static IEnumerable<Fact> FactsOf(ReputationChange change)
    {
        if (PlayerOf(change) is { } player)
            foreach (var fact in Person(player, 0).Take(1)) yield return fact with { Short = player.Surname };
        else if (!string.IsNullOrEmpty(change.Country)) yield return new(change.Country, into => NativeUi.Flag(into, change.Country));
        var team = string.IsNullOrEmpty(change.TeamId) ? null : DataTeams.Get(change.TeamId);
        if (team != null) yield return new(team.Name, into => NativeUi.Logo(into, team), () => GamePages.OpenTeam(team), team.Nick);
        else yield return new(string.IsNullOrEmpty(change.TeamName) ? Text("FreeAgent") : change.TeamName);
    }

    // The biggest name

    private static float DrawBiggest(Transform root, News news, ReputationChange change, float y)
    {
        DrawPlayer(root, Neutral, news.Scale, y, Text("Headline"), PlayerOf(change), change.Nick, change.TeamId, () => DrawChange(root, change, Wide - Margin, y + 16f, 350f),
            string.IsNullOrEmpty(change.TeamName) ? Text("FreeAgent") : change.TeamName);
        return Strip;
    }

    // Rows

    private const float Above = 14f, Head = 34f, Group = 38f, Row = 44f, Below = 14f, Between = 30f;

    /// <summary>The user's players who have no portrait at the top.</summary>
    private static float DrawMine(Transform root, News news, float y)
    {
        var ground = Fill(root, Ground, 0f, y, Wide, 0f);
        DrawEdge(root, Neutral, y);
        var end = DrawList(root, news, "mine", Text("YourClub"), news.Mine.Skip(Portraits).ToList(), Margin, y + Above, Wide - 2f * Margin, White, isWhole: true) + Below;
        ground.Place(0f, y, Wide, end - y);
        return end - y;
    }

    /// <summary>Who rose and who fell in the other clubs, beside each other.</summary>
    private static float DrawOthers(Transform root, News news, float y)
    {
        var lists = new[] { (Key: "Rose", Ink: MvpCard.Green, IsUp: true), (Key: "Fell", Ink: MvpCard.Red, IsUp: false) }
            .Select(l => (l.Key, l.Ink, Changes: news.Changes.Where(c => !c.Own && c.Rose == l.IsUp).ToList())).Where(l => l.Changes.Count > 0).ToList();
        if (lists.Count == 0) return 0f;
        var ground = Fill(root, Ground, 0f, y, Wide, 0f);
        DrawEdge(root, Neutral, y);
        var width = (Wide - 2f * Margin - Between * (lists.Count - 1)) / lists.Count;
        var end = y;
        for (var i = 0; i < lists.Count; i++)
            end = Mathf.Max(end, DrawList(root, news, lists[i].Key, Text(lists[i].Key), lists[i].Changes, Margin + (width + Between) * i, y + Above, width, lists[i].Ink));
        end += Below;
        ground.Place(0f, y, Wide, end - y);
        return end - y;
    }

    /// <summary>A list grouped by the new badge, so that it is only there once. Returns where it ends.</summary>
    private static float DrawList(Transform root, News news, string key, string title, IReadOnlyList<ReputationChange> changes, float x, float y, float width, Color ink, bool isWhole = false)
    {
        var heading = Write(root, title, 20f, ink, x, y, width - 60f, 25f, bold: true);
        Write(root, $"{changes.Count}", 16f, Soft, x + WidthOf(heading) + 12f, y, 48f, 25f);
        y += Head;
        var shown = isWhole ? changes.Count : RowsOf(news.Email, key, changes.Count, Most, Cut);
        foreach (var group in changes.Take(shown).GroupBy(c => c.To))
        {
            const float badge = 30f;
            Fill(root, Neutral.Wash, x, y, width, Group - 2f);
            DrawBadge(root, group.Key, x + 6f, y + (Group - 2f - badge) / 2f, badge);
            Write(root, NameOf(group.Key), 16f, InkOfTier(group.Key), x + badge + 16f, y, width - badge - 22f, Group - 2f, bold: true);
            y += Group;
            var isLater = false;
            foreach (var change in group)
            {
                if (isLater) Fill(root, Rule, x, y, width, Thin);
                DrawRow(root, change, x, y, width);
                y += Row;
                isLater = true;
            }
        }
        if (shown == changes.Count) return y;
        Fill(root, Rule, x, y, width, Thin);
        DrawShowAll(root, news.Email, key, ShowAllText(changes.Count), x, y, width);
        return y + ShowAll;
    }

    private static void DrawRow(Transform root, ReputationChange change, float x, float y, float width)
    {
        const float photo = 36f, flag = 22f, badge = 24f, gap = 8f, least = photo + gap + flag + gap + badge + 6f + 2f * gap;
        // The nick, the club and the old badge's name share what the pictures leave.
        var each = (width - least) / 3f;
        if (PlayerOf(change) is { } player) PhotoOf(root, player).PlaceInMiddle(x, y + (Row - photo) / 2f, photo, photo);
        x += photo + gap;
        if (!string.IsNullOrEmpty(change.Country)) NativeUi.Flag(root, change.Country).PlaceInMiddle(x, y + (Row - flag) / 2f, flag, flag);
        x += flag + gap;
        WriteName(root, NickOf(change), null, Open(change), 17f, x, y, each, Row);
        x += each + gap;
        if (string.IsNullOrEmpty(change.TeamName) && string.IsNullOrEmpty(change.TeamId)) Write(root, Text("FreeAgent"), 14f, Soft, x, y, each, Row);
        else WriteClub(root, change.TeamId, change.TeamName, 15f, x, y, each, Row);
        x += each + gap;
        DrawBadge(root, change.From, x, y + (Row - badge) / 2f, badge, isOld: true);
        x += badge + 6f;
        var old = Label(root, NameOf(change.From), 14f, Soft);
        var tall = Shrink(old, each, Row - 6f);
        old.Place(x, y + (Row - tall) / 2f, each, tall);
    }
}
