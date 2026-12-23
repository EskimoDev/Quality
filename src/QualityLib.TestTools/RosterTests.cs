using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The Roster tab on the page about a team. The moves are made by the game itself, on days in a made-up past.</summary>
internal static class RosterTests
{
    private const string Mod = "eskimodev.quality", PageName = "eskimodev.quality.team";

    internal static void Register()
    {
        Tests.BuiltIn("roster: someone who came back has two bars", Mod, CameBack, fresh: true);
        Tests.BuiltIn("roster: a loan ends on its day", Mod, LoanEnds, fresh: true);
        Tests.BuiltIn("roster: months from line-ups are paler", Mod, FromLineUps, fresh: true);
        Tests.BuiltIn("roster: says when nobody is known", Mod, Empty, fresh: true);
    }

    internal static RectTransform[] Parts(string name, Transform? of = null) =>
        (of ?? Active<RectTransform>().FirstOrDefault(r => r.name == PageName)) is { } parent ? parent.GetComponentsInChildren<RectTransform>().Where(r => r.name == name).ToArray() : Array.Empty<RectTransform>();
    internal static string[] Texts() => Active<RectTransform>().FirstOrDefault(r => r.name == PageName) is { } page ? page.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray() : Array.Empty<string>();
    internal static RectTransform? RowOf(DataPlayer player) => Parts("TimelineRow").FirstOrDefault(r => r.GetComponentsInChildren<TMP_Text>().Any(t => t.text == player.Nick));

    internal static (DataTeam Team, DataTeam Rival, DataPlayer Player) Pick()
    {
        var teams = Experiments.Rivals().Take(2).ToList();
        var ids = new[] { teams[0].Id, teams[0].GetAcademyTeam()?.Id, DataTeam.ResolveOwningClub(teams[0])?.Id };
        // Young, so that they don't retire when they are released.
        return (teams[0], teams[1], Experiments.Players().First(p => p.Age < 24 && !ids.Contains(p.TeamId) && !ContractEngine.IsOnLoan(p)));
    }

    internal static void On(DateTime day, Action run)
    {
        var now = GlobalValues.CurrentDate;
        try
        {
            GlobalValues.CurrentDate = new(day.Ticks);
            run();
        }
        finally { GlobalValues.CurrentDate = now; }
    }

    internal static void Sign(DataPlayer player, DataTeam team, TypeContract type = TypeContract.FULLTIME)
    {
        ContractEngine.CreateNewContractPlayer(new ContractOffer(GlobalValues.CurrentDate, type == TypeContract.LOAN ? 6 : 24, player, team.Id, 5000, 0, type, type == TypeContract.LOAN ? 6 : 0) { TeamOutput = player.TeamId ?? "" });
        Same(team.Id, player.TeamId, "the player's team after signing");
    }

    internal static IEnumerable<Wait> Open(DataTeam team)
    {
        foreach (var wait in TeamPageTests.OpenPage(team, "Roster")) yield return wait;
        yield return Wait.Until(() => !Texts().Any(t => t.StartsWith("Still reading")), "the reading to end", 20f);
        if (Parts("Tab Whole career").Length > 0) Click("Tab Whole career");
        yield return Wait.Pause(0.2f);
    }

    /// <summary>Compares bars with the lines at two new years, which only depend on the dates.</summary>
    private static void SameDays(DataPlayer player, params (DateTime From, DateTime To)[] expected) => SameDays(player, "Bar", expected);

    /// <param name="part">The name of the parts to compare, such as "Thin" for the time on the bench.</param>
    internal static void SameDays(DataPlayer player, string part, params (DateTime From, DateTime To)[] expected)
    {
        var row = RowOf(player);
        Check(row != null, $"{player.Nick} isn't on the roster");
        var area = Parts("Timeline").Single();
        float Left(RectTransform rect) => area.InverseTransformPoint(rect.position).x;
        var marks = Parts("Mark", area).Select(Left).OrderBy(x => x).ToArray();
        Same(3, marks.Length, "lines at a new year");
        var (one, two) = (new DateTime(Seasons.ThisYear - 1, 1, 1), new DateTime(Seasons.ThisYear, 1, 1));
        float At(DateTime day) => marks[1] + (marks[2] - marks[1]) * (float)((day - one).TotalDays / (two - one).TotalDays);

        var bars = Parts(part, row).OrderBy(Left).ToArray();
        Same(expected.Length, bars.Length, $"parts called {part} for {player.Nick}");
        for (var i = 0; i < bars.Length; i++)
        {
            var (from, to) = (Left(bars[i]), Left(bars[i]) + bars[i].rect.width);
            Check(Math.Abs(from - At(expected[i].From)) < 1.5f, $"{part} {i + 1} starts at {from:0.0} and not at {At(expected[i].From):0.0}, {expected[i].From:d MMM yyyy}");
            Check(Math.Abs(to - At(expected[i].To)) < 1.5f, $"{part} {i + 1} ends at {to:0.0} and not at {At(expected[i].To):0.0}, {expected[i].To:d MMM yyyy}");
        }
    }

    /// <summary>The text under the mouse over one of a player's bars.</summary>
    internal static IEnumerable<Wait> Point(DataPlayer player, int bar, Action<string> use)
    {
        // Someone can be using the computer, with the real mouse over one of the bars.
        var pointedAt = Parts("Value").Count(Seen);
        Check(pointedAt <= 1, $"{pointedAt} texts are shown without the mouse");
        if (pointedAt == 1)
            foreach (var part in Parts("Reach").SelectMany(r => r.GetComponentsInChildren<Selectable>())) part.OnPointerExit(new PointerEventData(EventSystem.current));
        Same("", Shown(), "what is shown without the mouse");
        var pointer = new PointerEventData(EventSystem.current);
        var parts = Parts("Reach", RowOf(player)).OrderBy(r => r.position.x).ElementAt(bar).GetComponentsInChildren<Selectable>();
        foreach (var part in parts) part.OnPointerEnter(pointer);
        yield return Wait.Pause(0f);
        var shown = Shown();
        foreach (var part in parts) part.OnPointerExit(pointer);
        yield return Wait.Pause(0f);
        use(shown);

        static string Shown() => string.Join(" | ", Parts("Value").Where(Seen).Select(r => r.GetComponentInChildren<TMP_Text>()).Where(t => Seen(t.rectTransform)).Select(t => t.text));
        static bool Seen(RectTransform rect) => rect.GetComponent<CanvasRenderer>().GetColor().a > 0f;
    }

    private static IEnumerable<Wait> CameBack()
    {
        var (team, rival, player) = Pick();
        using var past = new ErsHistoryTests.PastYears(team, rival);
        var year = past.First + 1;
        var (joined, left, back) = (new DateTime(year, 3, 10), new DateTime(year, 6, 20), new DateTime(year, 10, 5));
        On(joined, () => Sign(player, team));
        On(left, () =>
        {
            ContractEngine.Instance.EndContract(player, false, DepartureReason.ReleasedByClub);
            Check(string.IsNullOrEmpty(player.TeamId) && !player.Retired, "the game didn't release the player");
        });
        On(back, () => Sign(player, team));
        // Renewing isn't another stay.
        On(back.AddDays(30), () => Sign(player, team));
        try
        {
            foreach (var wait in Open(team)) yield return wait;
            var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
            SameDays(player, (joined, left), (back, today));
            Check(Parts("Open start", RowOf(player)).Length + Parts("Open end", RowOf(player)).Length == 0, "a bar with known days fades out");

            var tip = "";
            foreach (var wait in Point(player, 0, t => tip = t)) yield return wait;
            foreach (var words in new[] { player.Nick, $"{joined:d MMMM yyyy}", $"{left:d MMMM yyyy}", "3 months" }) Check(tip.Contains(words), $"the first bar shows \"{tip}\" without {words}");
            foreach (var wait in Point(player, 1, t => tip = t)) yield return wait;
            foreach (var words in new[] { $"{back:d MMMM yyyy}", "To: today" }) Check(tip.Contains(words), $"the second bar shows \"{tip}\" without {words}");

            // The last twelve months leave the rest out, and the graph uses the same choice.
            var rows = Parts("TimelineRow").Length;
            Click("Tab 1 year");
            yield return Wait.Pause(0.2f);
            Check(Parts("Mark").Length == 1 && Parts("TimelineRow").Length <= rows, "one year doesn't show one new year");
            Check(RowOf(player) != null, "a current player is missing from the last year");

            RowOf(player)!.GetComponent<Button>().onClick.Invoke();
            yield return Wait.Until(() => GamePages.Current != PageName && Active<Player>().Any(p => p._player?.Id == player.Id), "the player's page after a click on the row", 10f);

            Set(Mod, "TeamPage", false);
            GamePages.Open("home");
            yield return PageReady("home", 0.5f);
            foreach (var wait in TeamNavigationTests.OpenOrganization(team)) yield return wait;
            yield return Wait.Pause(0.5f);
            Check(!TeamNavigationTests.Organization(team)!.GetComponentsInChildren<Button>().Any(b => b.name == "Overview"), "the way to the roster stayed with the option off");
        }
        finally { GamePages.Open("home"); }
    }

    private static IEnumerable<Wait> LoanEnds()
    {
        var (team, rival, player) = Pick();
        var owner = DataTeams.Get(player.TeamId);
        using var past = new ErsHistoryTests.PastYears(team, rival);
        var (lent, returned) = (new DateTime(past.First + 1, 2, 12), new DateTime(past.First + 1, 8, 12));
        On(lent, () => Sign(player, team, TypeContract.LOAN));
        On(returned, () =>
        {
            LoanEngine.ProcessLoanReturn(player);
            Check(player.TeamId != team.Id, "the game didn't end the loan");
        });
        try
        {
            foreach (var wait in Open(team)) yield return wait;
            SameDays(player, (lent, returned));
            var tip = "";
            foreach (var wait in Point(player, 0, t => tip = t)) yield return wait;
            foreach (var words in new[] { $"{returned:d MMMM yyyy}", "6 months", $"on loan from {owner.Name}" }) Check(tip.Contains(words), $"the loan shows \"{tip}\" without {words}");
        }
        finally { GamePages.Open("home"); }
    }

    /// <summary>Someone who is only in the line-ups: two months, then three without them, then another.</summary>
    private static IEnumerable<Wait> FromLineUps()
    {
        var (team, rival, player) = Pick();
        using var past = new ErsHistoryTests.PastYears(team, rival);
        var kept = SeasonArchive.Now.Years[past.First + 1];
        kept.People.Add(player.Id);
        var (guest, others) = ($"{kept.People.Count - 1}", "0.1.2.3");
        kept.LineUps![team.Id] = $"{others},{guest},{guest},{others},{others},{others},{guest},,,,,";
        try
        {
            foreach (var wait in Open(team)) yield return wait;
            var year = past.First + 1;
            SameDays(player, (new(year, 2, 1), new(year, 3, 31)), (new(year, 7, 1), new(year, 7, 31)));
            var row = RowOf(player);
            Same((2, 2), (Parts("Open start", row).Length, Parts("Open end", row).Length), "ends that fade out");
            Check(Parts("Open start", row).All(p => p.GetComponent<Image>().color.a < 0.5f), "the bars aren't paler");
            Check(Texts().Any(t => t.Contains("only right to the month")), "the page doesn't say what a paler bar is");
        }
        finally { GamePages.Open("home"); }
    }

    /// <summary>Everyone leaves on the day before the career begins.</summary>
    private static IEnumerable<Wait> Empty()
    {
        var team = Experiments.Rivals().First();
        var (today, start) = (GlobalValues.CurrentDate, GlobalValues.StartGameDate);
        try
        {
            foreach (var wait in Open(team)) yield return wait;
            Check(Parts("TimelineRow").Length > 0, "the current players aren't on the roster");

            foreach (var player in team.GetAllPlayers().Snapshot()) ContractEngine.Instance.EndContract(player, false, DepartureReason.ReleasedByClub);
            Same(0, team.GetAllPlayers().Count, "players left at the club");
            GlobalValues.CurrentDate = GlobalValues.StartGameDate = today.AddDays(1);
            // The page is open already, and a team without players can't be opened from Squad.
            Click("Tab Trophies");
            yield return Wait.Pause(0.1f);
            Click("Tab Roster");
            yield return Wait.Until(() => Texts().Any(t => t.StartsWith($"Nobody is known to have played for {team.Name}")), "the page to say that nobody is known", 20f);
            Same(0, Parts("TimelineRow").Length, "rows without anyone");
        }
        finally
        {
            (GlobalValues.CurrentDate, GlobalValues.StartGameDate) = (today, start);
            GamePages.Open("home");
        }
    }
}
