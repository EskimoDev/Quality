using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.CupPage;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>One country's five and its substitutes, and why the others aren't among them. The country the player coaches has a page to change them, see
/// <see cref="CupOwnSquad"/>.</summary>
internal static class CupSquadTab
{
    private const int MostLower = 5, MostShown = 30; // Of those left out: how many who are simply rated lower, and how many in all.
    private const float ClubAt = 380f, ClubEnd = 756f, AgeAt = 784f, AbilityAt = 920f, RoleAt = 1100f;
    private const float ReplyAt = 930f, ReasonAt = 1090f; // The small cups show what the players answered in place of their age and role.

    /// <summary>The panel of the seven: its height, the line with the titles, and each player.</summary>
    internal const float PanelHigh = 421f, HeadHigh = 46f, RowHigh = 48f;
    private const float Between = 32f; // The line above the substitutes.

    /// <summary>Where a place of the seven is in the panel.</summary>
    internal static float PlaceY(int place) => HeadHigh + place * RowHigh + (place >= 5 ? Between : 0f);

    internal static void SubstitutesAt(Transform panel) => OneLine(panel, T("Substitutes"), 17f, Soft, 20f, HeadHigh + 5f * RowHigh, 400f, Between, least: Least);

    /// <param name="chosen">The country the player picked, or null for their own.</param>
    /// <param name="past">An event that is over, to show its squads. Null for the one that is on or comes next.</param>
    internal static void Draw(Transform into, CupEvent ev, string? chosen, CupEdition? past)
    {
        var cup = past ?? Now(ev);
        var masters = ev == CupEvent.Masters;
        var small = ev is CupEvent.JanuaryCup or CupEvent.MayCup;
        var title = small ? T($"{EventName(ev)} squad") : masters ? T("Nations Masters squad") : T("CSWC squad");
        var year = cup?.Year ?? YearOf(ev);
        var all = past != null ? new() : Countries(cup?.Keep ?? "", ev);
        var locked = cup is { Open: false } ? cup.Field : new();
        // A country in the World Cup has its locked squad, and the others what they would have today.
        var teams = locked.Concat(all.Where(t => !locked.Exists(l => l.Country == t.Country) && t.Players.Exists(p => p.Cut != CupCut.Retired)))
            .OrderBy(t => NameOf(t.Country), StringComparer.CurrentCulture).ToList();
        var home = GlobalValues.DataTeam is { } club ? CupSquads.Country(club.Country) : "";
        CupTeam? Find(string? country) => teams.Find(t => t.Country == country);
        var team = Find(chosen) ?? Find(cup?.Coach) ?? Find(home) ?? teams.FirstOrDefault();
        if (team == null)
        {
            Head(into, title, "");
            Lines(into, T("No country can field five players."), 19f, Soft, 0f, 90f, PageWide, 64f);
            return;
        }

        var isLocked = locked.Contains(team);
        var ours = cup != null && cup.Coach == team.Country;
        // On the day of the lock nothing can be chosen any more, also if the draw has failed.
        var canCoach = ours && cup!.End == CupEnd.Playing && cup.HasSubstitutes && HasFive(team) && (isLocked || WorldCup.Today < cup.Lock);
        Head(into, title, canCoach ? (isLocked ? T($"Squad locked since {cup!.Lock:d MMMM}") : T($"Squads lock on {cup!.Lock:d MMMM yyyy}")) + "     /     " + Tag(Good) + T($"You coach {NameOf(team.Country)}") + "</color>"
            : small ? T($"{(cup == null ? DatesOf(RankedOn(ev)) : DatesOf(cup))}     /     Four countries     /     Up to three players per club")
            : isLocked ? masters ? T($"Locked for the {year} Nations Masters     /     Up to three players per club") : T($"Locked for the {year} CSWC     /     Up to three players per club")
            : masters && cup == null ? T("As of today     /     Up to three players per club")
            : T($"Provisional until {RankedOn(ev):d MMMM yyyy}     /     Up to three players per club"), PageWide - 290f);
        SmallList(into, teams.Select(t => NameOf(t.Country)).ToList(), teams.IndexOf(team), at => ShowSquad(teams[at].Country), PageWide - 270f, 14f, 270f, 36f).Rect.name = "Cup country";
        if (canCoach)
        {
            CupOwnSquad.Draw(into, cup!, team);
            return;
        }

        // An event from before there were substitutes has more room for its five.
        var seven = cup?.HasSubstitutes ?? true;
        var (head, row) = seven ? (HeadHigh, RowHigh) : (58f, 68f);
        var panel = PanelAt(into, 0f, 64f, PageWide, PanelHigh);
        CountryAt(panel, team, 18f, 2f, 340f, head, ours, 25f);
        ColumnAt(panel, T("Club"), ClubAt, 300f, head);
        if (small)
        {
            ColumnAt(panel, T("Ability"), AgeAt, 94f, head, true);
            ColumnAt(panel, T("Reply"), ReplyAt, 120f, head);
            ColumnAt(panel, T("Reason"), ReasonAt, 430f, head);
        }
        else
        {
            ColumnAt(panel, T("Age"), AgeAt, 80f, head, true);
            ColumnAt(panel, T("Ability"), AbilityAt, 94f, head, true);
            ColumnAt(panel, T("Role"), RoleAt, 300f, head);
        }
        var five = team.Five.ToList();
        var keep = cup?.Keep ?? "";
        var replaced = small ? CupSquads.Replacements(team, keep) : new();
        var leader = (ours ? five.Find(p => p.Id == cup!.Leader) : null) ?? five.Find(p => DataPlayers.Get(p.Id) is { IsIGL: true });
        for (var i = 0; i < five.Count; i++)
        {
            var line = PlayerRow(panel, five[i], i, head + i * row, row, true, small);
            line.name = "Cup player";
            if (small)
            {
                Reply(line, T("Accepted"), ButtonColor.Green, row);
                var calledFor = replaced.FirstOrDefault(r => r.Value == five[i]).Key;
                OneLine(line, WhyIn(five[i], five, calledFor), 18f, calledFor != null ? White : Soft, ReasonAt, 0f, five[i] == leader ? 320f : 430f, row, least: Least).Rect.name = "Cup why in";
            }
            else Role(line, five[i], row);
            if (five[i] == leader) NativeUi.Badge(line, T("IGL"), ButtonColor.Cyan).Place(1420f, (row - 28f) / 2f);
        }
        if (five.Count == 0) Lines(panel, T($"{NameOf(team.Country)} can't field five players now."), 20f, Soft, 24f, 70f, 1000f, 60f).Rect.name = "Cup no five";
        else if (seven)
        {
            SubstitutesAt(panel);
            var bench = team.Substitutes.OrderByDescending(p => p.Rating).ToList();
            for (var i = 0; i < bench.Count; i++)
            {
                var line = PlayerRow(panel, bench[i], 5 + i, PlaceY(5 + i), row, true, small);
                line.name = "Cup substitute";
                if (small) Reply(line, T("Accepted"), ButtonColor.Green, row);
                else Role(line, bench[i], row);
            }
            if (bench.Count == 0) OneLine(panel, T("No substitutes."), 18f, Soft, 20f, PlaceY(5), 800f, row, least: Least);
        }
        if (past != null) return; // Only those who were in the squad are kept.

        var misses = Misses(team, five);
        var end = Title(into, small ? T("Not in the squad") : T("Left out"), 0f, 492f, PageWide) + 24f;
        OneLine(into, small && !QualityPlus.Personality ? T("With Personality off, every fit player accepts.")
            : T("Friends play better together. Rivals won't share a team."), 18f, Soft, end, 490f, PageWide - end, 38f, TextAlignmentOptions.MidlineRight, least: Least);
        const float tall = 78f, high = 362f;
        var left = PanelAt(into, 0f, 533f, PageWide, high);
        if (misses.Count == 0) Lines(left, T("No other players available."), 19f, Soft, 24f, 0f, 800f, 84f);
        var list = CupRoad.ListIn(left, PageWide, 6f, high - 12f, misses.Count * tall);
        for (var i = 0; i < misses.Count; i++)
        {
            var player = misses[i];
            var line = PlayerRow(list, player, i, i * tall, tall, false, small);
            line.name = "Cup miss";
            var declined = player.Cut == CupCut.Declined;
            if (small && declined) Reply(line, T("Declined"), ButtonColor.Red, tall);
            else if (small && player.Cut == CupCut.Unavailable)
                Reply(line, DataPlayers.Get(player.Id)?.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Sick ? T("Ill") : T("Injured"), ButtonColor.Orange, tall);
            else if (small) OneLine(line, T("Not asked"), 18f, Soft, ReplyAt, 0f, 120f, tall, least: Least);
            if (small && declined && replaced.TryGetValue(player.Id, out var instead))
            {
                OneLine(line, T("Doesn't want to play this time"), 18f, Bad, ReasonAt, 8f, 420f, 32f, least: Least).Rect.name = "Cup why";
                OneLine(line, T($"Replaced by {NickOf(instead.Id)}"), 18f, White, ReasonAt, 38f, 420f, 32f, least: Least).Rect.name = "Cup replaced";
            }
            else Lines(line, ReasonOf(player, keep), 18f, player.Cut == CupCut.Rival ? Bad : Soft, small ? ReasonAt : 1050f, 0f, 420f, tall).Rect.name = "Cup why";
        }
    }

    /// <summary>Everyone at least as good as the last of the five, who all have a reason to be out, and the next best.</summary>
    private static List<CupPlayer> Misses(CupTeam team, List<CupPlayer> five)
    {
        var least = five.Count > 0 ? five.Min(p => p.Rating) : 0f;
        var lower = 0;
        return team.Players.Where(p => p.Cut is not (CupCut.Selected or CupCut.Substitute or CupCut.Retired)).OrderByDescending(p => p.Rating)
            .Where(p => p.Rating >= least || p.Cut == CupCut.Rival || lower++ < MostLower)
            .OrderByDescending(p => p.Cut == CupCut.Rival).Take(MostShown).ToList();
    }

    private static void Reply(Transform line, string text, ButtonColor color, float height) => NativeUi.Badge(line, text, color).Place(ReplyAt, (height - 28f) / 2f, 120f).Rect.name = "Cup reply";

    private static void Role(Transform line, CupPlayer player, float height)
    {
        if (DataPlayers.Get(player.Id) is { } known) OneLine(line, RoleOf(known), 19f, White, RoleAt, 0f, 270f, height, least: Least);
    }

    /// <summary>What speaks for a player in the five.</summary>
    /// <param name="calledFor">The player who turned it down and made room, or null.</param>
    private static string WhyIn(CupPlayer player, List<CupPlayer> five, string? calledFor)
    {
        if (calledFor != null) return T($"Called up to replace {NickOf(calledFor)}");
        if (CupRelationships.PartnerOf(player.Id) is { } friend && five.Exists(p => p.Id == friend)) return T($"Wants to play with a friend, {NickOf(friend)}");
        return player.Club != "" && player.Club == GlobalValues.TeamId ? T("Released by your club") : T("Free on these days");
    }

    private static RectTransform PlayerRow(Transform into, CupPlayer player, int index, float y, float height, bool plays, bool small)
    {
        var known = DataPlayers.Get(player.Id);
        var line = RowAt(into, index, y, PageWide - (plays ? 0f : 20f), height, known == null ? null : () => GamePages.OpenPlayer(known));
        PlayerAt(line, player, height, ClubAt, ClubEnd);
        if (known != null && !small) OneLine(line, $"{known.Age}", 20f, White, AgeAt, 0f, 80f, height, TextAlignmentOptions.Midline);
        OneLine(line, T($"{player.Rating:0.0}"), 21f, plays ? Good : White, small ? AgeAt : AbilityAt, 0f, 94f, height, TextAlignmentOptions.Midline).Rect.name = "Cup ability";
        return line;
    }

    private static string ReasonOf(CupPlayer player, string keep) => player.Cut switch
    {
        CupCut.Club => T("Would be the fourth from one club"),
        CupCut.Rival => T($"Won't play with {NickOf(player.Rival)}"),
        CupCut.Unavailable => T("Injured or ill"),
        CupCut.Declined => T("Doesn't want to play this time"),
        CupCut.NoFive => T("There aren't five who can play together"),
        CupCut.Choice => keep == "" ? T("Out because of your choice") : T($"Out because you chose {NickOf(keep)}"),
        CupCut.Tied => T("Rated the same as the last of the five"),
        CupCut.Partnership => T("Rated the same, but two friends go first"),
        _ => T("Rated lower")
    };
}
