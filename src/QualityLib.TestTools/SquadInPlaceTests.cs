using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Squad ratings in place of the game's Organization on Home. What the game shows with the option off is what has to be there with it on.</summary>
internal static class SquadInPlaceTests
{
    private const string Mod = "eskimodev.quality", Option = "SquadRatingsInPlace", Title = "Squad Ratings";

    internal static void Register()
    {
        Tests.BuiltIn("home: squad ratings in place, everyone well", Mod, Well, fresh: true, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: squad ratings in place, a sick player", Mod, Sick, fresh: true, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: squad ratings in place, a click on a player", Mod, Clicked, fresh: true, applies: StatsTests.HomeApplies);
        Tests.BuiltIn("home: squad ratings in place, a part is missing", Mod, Missing, fresh: true, applies: StatsTests.HomeApplies);
    }

    private static HomeWindow_rd2 Home => Active<HomeWindow_rd2>()[0];

    private static string TitleOf(Transform panel) => panel.GetChild(1).GetComponent<TMP_Text>().text;

    private static RectTransform Find() =>
        Active<RectTransform>().FirstOrDefault(r => r.name == "QualityPanel" && TitleOf(r) == Title) ?? throw new TestFailed("Squad ratings isn't on Home");

    /// <summary>What the left column shows, from top to bottom. The game's own parts go by their name.</summary>
    private static string[] Column()
    {
        var left = Home.orgRt.parent;
        return Enumerable.Range(0, left.childCount).Select(i => left.GetChild(i)).Where(c => c.gameObject.activeSelf)
            .Select(c => c.name == "QualityPanel" ? TitleOf(c) : c.name).ToArray();
    }

    private static string Look(HomeTeamAlert line) =>
        $"{line.txt.text}, words {Of(line.txt.color)}, back {Of(line.bg.color)}, edge {Of(line.accentImg.color)}, sign {(line.iconImg.sprite == null ? "none" : line.iconImg.sprite.name)} {Of(line.iconImg.color)}";

    private static string Of(Color color) => $"{color.r:0.00}/{color.g:0.00}/{color.b:0.00}/{color.a:0.00}";

    /// <summary>The game's own lines, in the order its layout stacks them.</summary>
    private static string[] Theirs()
    {
        Check(Home.orgRt.gameObject.activeInHierarchy, "the game's Organization is hidden");
        return Home.orgRt.GetComponentsInChildren<HomeTeamAlert>().OrderBy(l => l.transform.GetSiblingIndex()).Select(Look).ToArray();
    }

    private static string[] Ours() => Find().GetComponentsInChildren<HomeTeamAlert>().OrderByDescending(l => l.transform.position.y).Select(Look).ToArray();

    private static RectTransform Row(DataPlayer player) => Find().GetComponentsInChildren<RectTransform>()
        .FirstOrDefault(r => r.name == "Row" && r.GetComponentsInChildren<TMP_Text>().Any(t => t.text == player.Nick)) ?? throw new TestFailed($"{player.Nick} isn't in the table");

    private static Image? MarkOf(DataPlayer player) => Row(player).GetComponentsInChildren<Image>().FirstOrDefault(i => i.name == "State");

    private static HomeTeamMember Portrait(DataPlayer player) => Home.orgMembers.First(m => m.playerImg._link == player.Id);

    private static void SameLines(string[] theirs) => Same(string.Join("\n", theirs), string.Join("\n", Ours()), "the lines");

    /// <summary>The career starts during an event, so nobody is at home.</summary>
    private static List<DataPlayer> Settle()
    {
        foreach (var member in GlobalValues.DataTeam.GetAllMembers().Snapshot())
        {
            member.PhysicalStatus?.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.AttendanceEnd, 0);
            if (member.MentalStatus != null) member.MentalStatus._currentStatus = MentalStatusType.Charged;
        }
        return GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot();
    }

    private static void FallIll(DataPlayer player) => player.PhysicalStatus.SetStatus(PhysicalStatusType.Sick, PhysicalStatusChangeReason.Illness, 5);

    private static IEnumerable<Wait> Well()
    {
        var players = Settle();
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        var (theirs, column) = (Theirs(), Column());
        Check(theirs.Length > 0, "the game shows no lines");
        Check(column.Contains(Title), "Squad ratings isn't in its usual place");
        Same(0, Ours().Length, "lines in Squad ratings with the option off");
        Check(players.All(p => MarkOf(p) == null), "a player has a mark with the option off");

        foreach (var style in new[] { MenuStyle.System, MenuStyle.EM26 })
        {
            Set(Mod, "Look:Style", style);
            Set(Mod, Option, true);
            SameLines(theirs);
            Check(!Home.orgRt.gameObject.activeInHierarchy, "the game's Organization is still there");
            Check(Array.IndexOf(Column(), Title) < Array.IndexOf(Column(), "Season"), "Squad ratings isn't at the top");
            Same(string.Join(", ", Others(column)), string.Join(", ", Others(Column())), "the other parts of the column");
            Set(Mod, Option, false);
            Same(string.Join("\n", theirs), string.Join("\n", Theirs()), "the game's lines after switching off");
            Same(string.Join(", ", column), string.Join(", ", Column()), "the column after switching off");
        }

        Set(Mod, Option, true);
        Set(Mod, "SquadRatings", false);
        Same(string.Join("\n", theirs), string.Join("\n", Theirs()), "the game's lines without Squad ratings");
        Set(Mod, "SquadRatings", true);
        Set(Mod, "Home:Enabled", false);
        Same(string.Join("\n", theirs), string.Join("\n", Theirs()), "the game's lines without the extra panels");

        // The game's box and its title are the only parts that go.
        string[] Others(string[] parts) => parts.Where(p => p != Title && p != Home.orgRt.name && Array.IndexOf(column, p) != Array.IndexOf(column, Home.orgRt.name) - 1).ToArray();
    }

    private static IEnumerable<Wait> Sick()
    {
        var players = Settle();
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        var before = Theirs();
        FallIll(players[0]);
        DataFinances.WageBudget = -5000;
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        var theirs = Theirs();
        Check(theirs.Any(l => l.Contains(players[0].Nick)), "the game has no line about the sick player");
        Check(theirs.Except(before).Count() >= 2, "the game has no line about the budget");

        Set(Mod, Option, true);
        SameLines(theirs);
        foreach (var player in players.Take(2))
        {
            var ring = Portrait(player).frameImg.color;
            Color.RGBToHSV(ring, out _, out var strength, out _);
            Same(strength > 0.2f ? Of(ring) : null, MarkOf(player) is { } mark ? Of(mark.color) : null, $"the mark beside {player.Nick}");
        }
        Check(MarkOf(players[0]) != null, "the sick player has no mark");

        // Someone else falls ill on the same day.
        FallIll(players[1]);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        var later = Ours();
        Check(later.Any(l => l.Contains(players[1].Nick)), "the lines didn't follow on the same day");
        Check(MarkOf(players[1]) != null, "the second sick player has no mark");
        Set(Mod, Option, false);
        Same(string.Join("\n", Theirs()), string.Join("\n", later), "the lines later that day");
        Check(MarkOf(players[0]) == null, "the mark stayed with the option off");
    }

    /// <summary>Both a portrait and a row have to open the player's page.</summary>
    private static IEnumerable<Wait> Clicked()
    {
        var player = GlobalValues.DataTeam.GetMainSquadPlayers()[0];
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        var portrait = Portrait(player).GetComponentInChildren<Button>(true);
        Check(portrait != null, "the game's portrait has no button, so look at what a click on it does");
        portrait!.onClick.Invoke();
        yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == player.Id), "the player's page after a click on the portrait", 10f);

        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        Set(Mod, Option, true);
        Row(player).GetComponent<Button>().onClick.Invoke();
        yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == player.Id), "the player's page after a click on the row", 10f);
    }

    private static IEnumerable<Wait> Missing()
    {
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        var (theirs, column) = (Theirs(), string.Join(", ", Column()));
        Set(Mod, Option, true);
        Check(!Home.orgRt.gameObject.activeInHierarchy, "the option does nothing"); // So the error below is a new one.
        Set(Mod, Option, false);

        var (squad, home) = (Home.teamRt, Home);
        var (parent, at) = (squad.parent, squad.GetSiblingIndex());
        try
        {
            squad.SetParent(home.transform, false);
            Set(Mod, Option, true);
            HomePanels.Refresh();
            Same(1, Errors.Take().Count(e => e.Contains("Organization")), "errors logged"); // Also keeps this one from failing the test.
            Same(string.Join("\n", theirs), string.Join("\n", Theirs()), "the game's lines with a part missing");
            Same(column, string.Join(", ", Column()), "the column with a part missing");
        }
        finally
        {
            squad.SetParent(parent, false);
            squad.SetSiblingIndex(at);
            HomePanels.Refresh();
        }
        Check(!Home.orgRt.gameObject.activeInHierarchy, "the option doesn't work again once the part is back");
    }
}
