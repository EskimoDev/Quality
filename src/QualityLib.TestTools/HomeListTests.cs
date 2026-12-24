using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Lists on an arranged Home that scroll inside their panel, tried with Top players in a tournament with made-up numbers.</summary>
internal static class HomeListTests
{
    private const string Mod = "eskimodev.quality", Id = Mod + ".top", Note = "Players with at least 20 maps in tier 1 tournaments and Majors this year.";
    private const int Many = 25, Shown = 20;

    internal static void Register()
    {
        Tests.BuiltIn("home lists: twenty top players scroll", Mod, () => WithPlayers(Many, Scrolls), fresh: true);
        Tests.BuiltIn("home lists: a short list doesn't scroll", Mod, () => WithPlayers(3, IsShort), fresh: true);
        Tests.BuiltIn("home lists: ten top players where Home isn't arranged", Mod, () => WithPlayers(Many, NotArranged), fresh: true);
    }

    /// <summary>Gives players 20 maps each in a tier 1 tournament. The first one is the best.</summary>
    private static IEnumerable<Wait> WithPlayers(int count, Func<DataPlayer[], IEnumerable<Wait>> run)
    {
        foreach (var wait in SmallFixTests.UntilOneRuns()) yield return wait;
        var tournament = SmallFixTests.Running()!;
        var before = (tournament.Tier, tournament.PlayersStats);
        try
        {
            tournament.Tier = TournamentType.T1;
            SmallFixTests.GiveMaps(tournament);
            var others = SmallFixTests.Big();
            SkipIf(others.Values.Any(p => p.Maps >= 20), "other players have 20 maps in big tournaments already");
            var players = Experiments.Players().Where(p => !others.ContainsKey(p.Id)).Take(count).ToArray();
            SkipIf(players.Length < count, "too few players are without a big tournament this year");
            SmallFixTests.GiveMaps(tournament, players.Select((p, i) => (p, 20, 100 - 2 * i)).ToArray());
            foreach (var wait in run(players)) yield return wait;
        }
        finally
        {
            (tournament.Tier, tournament.PlayersStats) = before;
            HomePanels.Refresh();
        }
    }

    private static IEnumerable<Wait> Arrange(string size)
    {
        Set(Mod, "Home:Arranged", true);
        Set(Mod, "Home:Layout", $"{Id}=1/1/1/{size}");
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        HomePanels.Refresh();
        yield return Wait.Pause(0.3f); // The scroll bar needs a frame to see whether it is needed.
    }

    private static RectTransform Panel => HomeGrid.Find(Id) ?? throw new TestFailed("Top Players isn't on Home");
    private static RectTransform[] Rows(Component of) => of.GetComponentsInChildren<RectTransform>().Where(r => r.name == "Row").OrderByDescending(r => r.position.y).ToArray();
    private static string[] Texts(Component of) => of.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray();
    private static string Names(IEnumerable<string> names) => string.Join(", ", names);

    /// <summary>Whether the middle of something is inside the part of a list that can be seen.</summary>
    private static bool IsInView(RectTransform part, ScrollRect list) =>
        list.viewport.rect.Contains((Vector2)list.viewport.InverseTransformPoint(part.TransformPoint(part.rect.center)));

    /// <summary>Scrolls every list in a box to its end and draws what is there, without waiting for a frame.</summary>
    internal static void ToEnd(Component box)
    {
        foreach (var list in box.GetComponentsInChildren<ScrollRect>(true))
            list.content.anchoredPosition = new Vector2(0f, Mathf.Max(0f, list.content.rect.height - list.viewport.rect.height));
        QualityLib.Panel.DrawSeen();
    }

    private static IEnumerable<Wait> Scrolls(DataPlayer[] players)
    {
        foreach (var size in new[] { "S", "M" })
        {
            foreach (var wait in Arrange(size)) yield return wait;
            var list = Panel.GetComponentInChildren<ScrollRect>();
            Check(list != null, $"twenty players don't scroll at {size}");
            Check(list!.verticalScrollbar.gameObject.activeInHierarchy, $"there is no scroll bar at {size}");
            var first = Rows(Panel);
            Check(first.Length < Shown, $"all rows are drawn before anyone scrolls at {size}");
            Check(IsInView(first[0], list), $"the first row can't be seen at {size}");

            var titles = Panel.GetComponentsInChildren<RectTransform>().SingleOrDefault(r => r.name == "Titles");
            Same(size == "M", titles != null, $"whether there are titles at {size}");
            var before = titles == null ? default : titles.position;
            if (titles != null)
            {
                Check(!titles.IsChildOf(list.content), "the titles scroll with the rows");
                foreach (var at in new[] { 1, 2, 3 }) // From the right: rating, K/D and maps.
                    Check(Mathf.Abs(RightEnd(titles, at + 1) - RightEnd(first[0], at)) < 1f, $"title {at} from the right isn't above its column");
            }

            list.verticalNormalizedPosition = 0f; // As the scroll bar does.
            yield return Wait.Pause(0.3f);
            var rows = Rows(Panel);
            Same(Names(players.Take(Shown).Select(p => p.Nick)), Names(rows.Select(r => Texts(r)[1])), $"the players from top to bottom at {size}");
            Same(Names(Enumerable.Range(1, Shown).Select(i => $"{i}")), Names(rows.Select(r => Texts(r)[0])), $"their places at {size}");
            Check(IsInView(rows[^1], list), $"the last player can't be seen after scrolling at {size}");
            Check(!IsInView(rows[0], list), $"the first player is still there after scrolling at {size}");
            if (titles != null) Check(Vector3.Distance(before, titles.position) < 0.001f, "the titles moved with the rows");
            Check(!Texts(Panel).Contains(Note), $"a full list explains itself at {size}");
        }

        Rows(Panel)[^1].GetComponent<Button>().onClick.Invoke();
        yield return Wait.Until(() => Active<Player>().Any(p => p._player?.Id == players[Shown - 1].Id), "the page of the last player after a click", 10f);

        // Where a text ends on screen, in the units of the panel. The titles have one more, empty one above the scroll bar.
        static float RightEnd(Component of, int fromRight)
        {
            var rect = of.GetComponentsInChildren<TMP_Text>()[^fromRight].rectTransform;
            return Panel.InverseTransformPoint(rect.TransformPoint(new Vector3(rect.rect.xMax, 0f))).x;
        }
    }

    private static IEnumerable<Wait> IsShort(DataPlayer[] players)
    {
        foreach (var wait in Arrange("M")) yield return wait;
        Same(Names(players.Select(p => p.Nick)), Names(Rows(Panel).Select(r => Texts(r)[1])), "the players");
        Check(Panel.GetComponentsInChildren<ScrollRect>(true).Length == 0 && Panel.GetComponentsInChildren<Scrollbar>(true).Length == 0, "a short list has a scroll bar");
        var note = Panel.GetComponentsInChildren<TMP_Text>().SingleOrDefault(t => t.text == Note);
        Check(note != null, "a short list doesn't say who counts");
        Check(note!.transform.position.y < Rows(Panel)[^1].position.y, "the note isn't below the rows");
    }

    private static IEnumerable<Wait> NotArranged(DataPlayer[] players)
    {
        Set(Mod, "Home:Arranged", false);
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
        HomePanels.Refresh();
        yield return Wait.Pause(0.3f);
        var panel = Active<RectTransform>().FirstOrDefault(r => r.name == "QualityPanel" && r.GetChild(1).GetComponent<TMP_Text>().text == "Top Players");
        Check(panel != null, "Top Players isn't between the game's own parts");
        Same(Names(players.Take(10).Select(p => p.Nick)), Names(Rows(panel!).Select(r => Texts(r)[1])), "the players");
        Check(panel!.GetComponentInChildren<ScrollRect>() == null, "the list scrolls although Home isn't arranged");
    }
}
