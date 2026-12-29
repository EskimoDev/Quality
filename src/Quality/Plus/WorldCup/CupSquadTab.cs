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

/// <summary>One country's five, and why the others aren't in it. For your own country, two rivals can be swapped until the squads lock.</summary>
internal static class CupSquadTab
{
    private const int MostLower = 5, MostShown = 30; // Of those left out: how many who are simply rated lower, and how many in all.
    private const float ClubAt = 380f, ClubEnd = 756f, AgeAt = 784f, AbilityAt = 920f;

    /// <param name="chosen">The country the player picked, or null for their own.</param>
    internal static void Draw(Transform into, CupEvent ev, string? chosen)
    {
        var cup = Now(ev);
        var masters = ev == CupEvent.Masters;
        var title = masters ? T("Nations Masters squad") : T("World Cup squad");
        var year = YearOf(ev);
        var all = Countries(cup?.Keep ?? "", ev);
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
        Head(into, title, isLocked ? masters ? T($"Locked for the {year} Nations Masters     /     Up to three players per club") : T($"Locked for the {year} World Cup     /     Up to three players per club")
            : masters && cup == null ? T("As of today     /     Up to three players per club")
            : T($"Provisional until {RankedOn(ev):d MMMM yyyy}     /     Up to three players per club"), PageWide - 290f);
        SmallList(into, teams.Select(t => NameOf(t.Country)).ToList(), teams.IndexOf(team), at => ShowSquad(teams[at].Country), PageWide - 270f, 14f, 270f, 36f).Rect.name = "Cup country";

        var panel = PanelAt(into, 0f, 76f, PageWide, 412f);
        CountryAt(panel, team, 18f, 4f, 340f, 58f, ours, 25f);
        ColumnAt(panel, T("Club"), ClubAt, 300f, 58f);
        ColumnAt(panel, T("Age"), AgeAt, 80f, 58f, true);
        ColumnAt(panel, T("Ability"), AbilityAt, 94f, 58f, true);
        ColumnAt(panel, T("Role"), 1100f, 300f, 58f);
        var five = team.Five.ToList();
        var leader = (ours ? five.Find(p => p.Id == cup!.Leader) : null) ?? five.Find(p => DataPlayers.Get(p.Id) is { IsIGL: true });
        for (var i = 0; i < five.Count; i++)
        {
            const float row = 68f;
            var line = PlayerRow(panel, five[i], i, 64f + i * row, row, true);
            line.name = "Cup player";
            if (DataPlayers.Get(five[i].Id) is { } player) OneLine(line, RoleOf(player), 19f, White, 1100f, 0f, 270f, row, least: Least);
            if (five[i] == leader) NativeUi.Badge(line, T("IGL"), ButtonColor.Cyan).Place(1420f, 20f);
        }
        if (five.Count == 0) Lines(panel, T($"{NameOf(team.Country)} can't field five players now."), 20f, Soft, 24f, 70f, 1000f, 60f).Rect.name = "Cup no five";

        var canSwap = ours && cup!.Open && WorldCup.Today < cup.Lock;
        var misses = Misses(team, five);
        NativeUi.Heading(into, T("Left out")).Place(0f, 505f);
        OneLine(into, canSwap && misses.Exists(p => p.Cut == CupCut.Rival) ? T("Rivals won't share a team. Choose who stays, or the stronger five plays.")
            : T("Friends play better together. Rivals won't share a team."), 18f, Soft, 500f, 500f, 1040f, 48f, TextAlignmentOptions.MidlineRight, least: Least);
        const float tall = 78f, high = 340f;
        var left = PanelAt(into, 0f, 554f, PageWide, high);
        if (misses.Count == 0) Lines(left, T("No other players available."), 19f, Soft, 24f, 0f, 800f, 84f);
        var list = CupRoad.ListIn(left, PageWide, 6f, high - 12f, misses.Count * tall);
        for (var i = 0; i < misses.Count; i++)
        {
            var player = misses[i];
            var line = PlayerRow(list, player, i, i * tall, tall, false);
            line.name = "Cup miss";
            var rival = player.Cut == CupCut.Rival;
            var swap = rival && canSwap;
            Lines(line, ReasonOf(player, cup?.Keep ?? ""), 18f, rival ? Bad : Soft, 1050f, 0f, swap ? 300f : 440f, tall).Rect.name = "Cup why";
            if (!swap) continue;
            var button = NativeUi.Button(line, T("Swap"), () => Keep(player.Id), ButtonColor.Yellow).Place(1366f, (tall - 44f) / 2f, 144f);
            button.Rect.name = "Cup swap";
            button.Tooltip(T($"{NickOf(player.Id)} plays, and {NickOf(player.Rival)} stays out"));
        }
    }

    /// <summary>Everyone at least as good as the last of the five, who all have a reason to be out, and the next best.</summary>
    private static List<CupPlayer> Misses(CupTeam team, List<CupPlayer> five)
    {
        var least = five.Count > 0 ? five.Min(p => p.Rating) : 0f;
        var lower = 0;
        return team.Players.Where(p => p.Cut is not (CupCut.Selected or CupCut.Retired)).OrderByDescending(p => p.Rating)
            .Where(p => p.Rating >= least || p.Cut == CupCut.Rival || lower++ < MostLower)
            .OrderByDescending(p => p.Cut == CupCut.Rival).Take(MostShown).ToList(); // A rivalry asks for a choice, so it is seen without scrolling.
    }

    private static RectTransform PlayerRow(Transform into, CupPlayer player, int index, float y, float height, bool plays)
    {
        var known = DataPlayers.Get(player.Id);
        var line = RowAt(into, index, y, PageWide - (plays ? 0f : 20f), height, known == null ? null : () => GamePages.OpenPlayer(known));
        PlayerAt(line, player, height, ClubAt, ClubEnd);
        if (known != null) OneLine(line, $"{known.Age}", 20f, White, AgeAt, 0f, 80f, height, TextAlignmentOptions.Midline);
        OneLine(line, T($"{player.Rating:0.0}"), 21f, plays ? Good : White, AbilityAt, 0f, 94f, height, TextAlignmentOptions.Midline).Rect.name = "Cup ability";
        return line;
    }

    private static string ReasonOf(CupPlayer player, string keep) => player.Cut switch
    {
        CupCut.Club => T("Would be the fourth from one club"),
        CupCut.Rival => T($"Won't play with {NickOf(player.Rival)}"),
        CupCut.Unavailable => T("Injured or ill"),
        CupCut.Declined => T("Doesn't want to play this time"),
        CupCut.NoFive => T("There aren't five who can play together"),
        CupCut.Choice => T($"Out because you chose {NickOf(keep)}"),
        CupCut.Tied => T("Rated the same as the last of the five"),
        CupCut.Partnership => T("Rated the same, but two friends go first"),
        _ => T("Rated lower")
    };

    private static void Keep(string id)
    {
        if (!WorldCup.Keep(id)) Messages.Show(T("This can't be changed any more."));
        Refresh();
    }
}
