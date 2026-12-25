using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>What a player or team can win, the most important first. The first two are for players only.</summary>
public enum HonourKind { Top20, Mvp, Major, Tier1, Tier2, Tier2Second }

/// <summary>One thing a player or team has won.</summary>
/// <param name="Place">The place in the yearly top 20, or in the tournament.</param>
/// <param name="Tournament">Its name, or nothing for the yearly top 20.</param>
/// <param name="LogoKey">For <see cref="Cell.TournamentLogo"/>. Nothing for the yearly top 20.</param>
public sealed record Honour(HonourKind Kind, int Year, int Place, string Tournament, string LogoKey)
{
    /// <summary>How big the tournament was, or null for the yearly top 20.</summary>
    public TournamentType? Tier { get; init; }
}

/// <summary>A Major, tier 1 or tier 2 tournament that a player's team finished in the first four of.</summary>
/// <param name="LogoKey">For <see cref="Cell.TournamentLogo"/>.</param>
public sealed record Placing(int Year, int Place, TournamentType Tier, string Tournament, string LogoKey);

/// <summary>What players and teams have won over the whole career. The game keeps this in memory, so no past year has to be read.</summary>
public static class Honours
{
    internal static bool Counts(TournamentType tier) => tier is TournamentType.Major or TournamentType.T1 or TournamentType.T2;

    /// <summary>The years with a top 20, newest first. One that is still being announced is there from its first email.</summary>
    public static IReadOnlyList<int> Top20Years
    {
        get
        {
            var found = new List<int>();
            if (PlayerOfYearEngine.Instance?._topHistory is { } years)
                foreach (var year in years) if (Top20(year.Key).Count > 0) found.Add(year.Key);
            return found.OrderByDescending(y => y).ToList();
        }
    }

    /// <summary>The top 20 of a year, best first. Places are left out until their email is there.</summary>
    public static IReadOnlyList<(int Place, string PlayerId)> Top20(int year)
    {
        var engine = PlayerOfYearEngine.Instance;
        if (engine?._topHistory is not { } years || !years.TryGetValue(year, out var players)) return new List<(int, string)>();
        return players.Snapshot().Select((id, i) => (Place: i + 1, PlayerId: id)).Where(p => engine.IsPlaceAnnounced(year, p.Place)).ToList();
    }

    /// <summary>The ids of everyone who may have something in <see cref="Of"/>. That can be a thousand players, so go through them over a few frames.</summary>
    public static IReadOnlyCollection<string> Everyone()
    {
        var found = new HashSet<string>(Top20Years.SelectMany(year => Top20(year)).Select(p => p.PlayerId));
        foreach (var stats in PlayerStatsDatabase.List.Cast<Il2CppSystem.Collections.Generic.List<EntityStats>>().Snapshot())
            if (stats?._careerHonours is { Count: > 0 }) found.Add(stats.Id);
        return found;
    }

    /// <summary>
    /// Where a player's team finished in one year, first to fourth, with the biggest tournaments first within each place. The game itself forgets
    /// fourth places, so for a past year those are missing until it has been read, as for <see cref="Seasons"/>.
    /// </summary>
    public static IReadOnlyList<Placing> Placings(string playerId, int year)
    {
        var best = (PlayerStatsDatabase.Get(playerId)?._careerHonours.Snapshot() ?? new())
            .Where(h => h.Year == year && h.Place is >= 1 and <= 3 && Counts(h.Tier))
            .Select(h => new Placing(year, h.Place, h.Tier, h.TournamentName ?? "", h.LogoKey ?? ""));
        var fourth = Seasons.FourthsOf(playerId, year).Select(f => new Placing(year, 4, (TournamentType)f.Tier, f.Name, f.Logo));
        return best.Concat(fourth).OrderBy(p => p.Place).ThenBy(p => p.Tier switch { TournamentType.Major => 0, TournamentType.T1 => 1, _ => 2 }).ToList();
    }

    /// <summary>
    /// A player's honours in the order of <see cref="HonourKind"/>, newest first within each. An MVP award in a tournament they also won counts
    /// as both. Places in a top 20 that is still being announced are left out until their email is there.
    /// </summary>
    public static IReadOnlyList<Honour> Of(string playerId)
    {
        var found = new List<Honour>();
        var engine = PlayerOfYearEngine.Instance;
        if (engine != null && engine._topHistory is { } years)
            foreach (var year in years)
            {
                var place = year.Value.Snapshot().IndexOf(playerId) + 1;
                if (place > 0 && engine.IsPlaceAnnounced(year.Key, place)) found.Add(new(HonourKind.Top20, year.Key, place, "", ""));
            }

        return Sorted(found, PlayerStatsDatabase.Get(playerId));
    }

    /// <summary>
    /// What a team has won, in the same order: Majors, tier 1 and tier 2 wins, and second places in tier 2. They stay with the team, whoever
    /// plays for it now.
    /// </summary>
    public static IReadOnlyList<Honour> OfTeam(string teamId) => Sorted(new(), TeamStatsDatabase.Get(teamId));

    private static IReadOnlyList<Honour> Sorted(List<Honour> found, EntityStats? stats)
    {
        // The game adds them as tournaments end.
        foreach (var honour in Enumerable.Reverse(stats?._careerHonours.Snapshot() ?? new()))
        {
            if (honour.IsMvp) Add(HonourKind.Mvp);
            switch (honour.Tier, honour.Place)
            {
                case (TournamentType.Major, 1): Add(HonourKind.Major); break;
                case (TournamentType.T1, 1): Add(HonourKind.Tier1); break;
                case (TournamentType.T2, 1): Add(HonourKind.Tier2); break;
                case (TournamentType.T2, 2): Add(HonourKind.Tier2Second); break;
            }

            void Add(HonourKind kind) => found.Add(new(kind, honour.Year, honour.Place, honour.TournamentName ?? "", honour.LogoKey ?? "") { Tier = honour.Tier });
        }
        return found.OrderBy(h => h.Kind).ThenByDescending(h => h.Year).ToList();
    }

    /// <summary>The game's model of one badge in the strip on the player's page. Null if it isn't there.</summary>
    private static PlayerHonourIconView? GameItem =>
        MainWindows._instance != null && MainWindows._instance._player?.TryCast<Player>()?._overview?.TryCast<PlayerOverview>() is { _honours: { } strip }
        && strip._itemPrefab is { } item && item != null ? item : null;

    private static readonly List<(Image Medal, int Place)> Unnumbered = new();

    /// <summary>Puts the place on a plain medal in the next frame, when the picture has the size it keeps.</summary>
    internal static void Number(Image medal, int place) => Unnumbered.Add((medal, place));

    internal static void DrawNumbers()
    {
        if (Unnumbered.Count == 0) return;
        var waiting = Unnumbered.ToArray();
        Unnumbered.Clear(); // For good if one fails.
        foreach (var (medal, place) in waiting)
            if (medal != null) Ui.Safely("the number on a medal", () => DrawNumber(medal, place));
    }

    // Only the look comes from the game's label. Its sizes can't be used before the game has shown its own strip.
    private static void DrawNumber(Image medal, int place)
    {
        const float wide = 0.6f; // How much of the medal's width two digits take.
        const float down = 0.58f; // Where the middle of the disc is from the top, below the ribbon.
        var label = GameItem?._numberText;
        if (label == null) { Missing("the game's label for it isn't there"); return; }
        // The medal keeps its shape in its box, and one of another shape shrinks towards the pivot.
        var (box, shape, pivot) = (medal.rectTransform.rect, medal.sprite.rect.width / medal.sprite.rect.height, medal.rectTransform.pivot);
        var width = Mathf.Min(box.width, box.height * shape);
        var size = new Vector2(width, width / shape);
        if (!(width > 0f)) { Missing("the medal has no size"); return; }

        var text = UnityEngine.Object.Instantiate(label.gameObject, medal.transform).GetComponent<TMP_Text>();
        var rect = text.rectTransform;
        rect.name = "Rank number";
        rect.anchorMin = rect.anchorMax = pivot; // So it is placed from where the medal's own points are counted.
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, width);
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;
        rect.anchoredPosition = box.position + Vector2.Scale(box.size - size, pivot) + new Vector2(size.x / 2f, size.y * (1f - down));
        text.gameObject.SetActive(true);
        (text.enableAutoSizing, text.textWrappingMode, text.overflowMode) = (false, TextWrappingModes.NoWrap, TextOverflowModes.Overflow);
        (text.alignment, text.margin, text.raycastTarget) = (TextAlignmentOptions.Midline, Vector4.zero, false);
        text.fontSize = 20f;
        var two = text.GetPreferredValues("00").x; // So that every place has letters of one size.
        if (!(two > 0f)) { UnityEngine.Object.Destroy(text.gameObject); Missing("its letters have no size"); return; }
        text.fontSize *= wide * width / two;
        text.text = $"{place}";
        text.color *= medal.color; // A faded medal has a faded number.
    }

    private static bool _missing;

    private static void Missing(string why)
    {
        if (!_missing) Plugin.Logger.LogWarning($"A medal is without its number, as {why}.");
        _missing = true;
    }

    /// <summary>The game's own badge for a top 20 place or an MVP award, from the strip on the player's page. Null if it isn't there.</summary>
    internal static Sprite? Badge(HonourKind kind, int place)
    {
        if (GameItem is not { } badges) return null;
        return kind switch
        {
            HonourKind.Mvp => badges._mvpSprite,
            HonourKind.Top20 => place switch { 1 => badges._top20FirstSprite, 2 => badges._top20SecondSprite, 3 => badges._top20ThirdSprite, _ => badges._top20PlainSprite },
            _ => null,
        };
    }
}
