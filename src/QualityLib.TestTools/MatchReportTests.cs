using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Panels on menu pages, and the report before a match.</summary>
internal static class MatchReportTests
{
    private const string Mod = "eskimodev.quality";

    // Opened at the end of a day, as the match report can be. A window from before the day closes when the day begins.
    private static MenuPage? _opensMeanwhile;

    internal static void Register()
    {
        DayAdvance.After("eskimodev.qualitylib.testtools", () =>
        {
            if (_opensMeanwhile is not { } page) return;
            _opensMeanwhile = null;
            ModMenu.Open(page);
        });
        Tests.Register("menu: a panel on a page", Mod, PanelOnPage);
        Tests.BuiltIn("match report: opens with the right numbers", Mod, Report,
            applies: () => SkipIf(OtherMods.Setting("com.gri.emskin", "GameplayChanges") == "true", "the Realism Pack's invitations hold up the day"));
        Tests.BuiltIn("skip summary: leaves an open window alone", Mod, SummaryLeavesWindow, fresh: true, applies: QualityTests.NeedsGameInvitations);
    }

    private static bool Shows(string text) => Active<TMP_Text>().Any(t => t.transform.IsChildOf(Overlay.Root) && t.text == text);

    private static IEnumerable<Wait> PanelOnPage()
    {
        var (count, broken) = (1, false);
        var window = ModMenu.Window("test", "A panel").Panel(panel =>
        {
            panel.Table(new("Name"), new("Points", 80f, Right: true)).Row(new Cell[] { "First", $"{count} points" }).Button("Count up", () => { count++; ModMenu.Refresh(); });
            if (broken) throw new InvalidOperationException("on purpose");
        }).Button("Below", "Nothing", () => { });
        ModMenu.Open(window);
        yield return Ready(() => Shows("First"), 0.1f);
        Check(Shows("First") && Shows("1 points"), "the table isn't there");

        var box = Overlay.Root.GetComponentsInChildren<RectTransform>().First(r => r.name == "Panel");
        var below = box.parent.Find("Below").GetComponent<RectTransform>();
        Check(box.rect.height > 60f && -below.anchoredPosition.y >= -box.anchoredPosition.y + box.rect.height, "the next row is drawn over the panel");

        Click("Count up");
        yield return Ready(() => Shows("2 points"), 0.1f);
        Check(Shows("2 points") && !Shows("1 points"), "the button in the panel did nothing");

        broken = true;
        ModMenu.Refresh();
        Same(1, Errors.Take().Count, "errors logged"); // Also keeps this one from failing the test.
        Check(Active<Button>().Any(b => b.name == "Below"), "a broken panel took the row below it away");
        ModMenu.Close();
    }

    internal static Button? ReportButton() => Active<Button>().FirstOrDefault(b => b.name == Translations.Of("eskimodev.quality").Text("Report") && b.transform.parent.name == "QualityMatchPanel");
    internal static bool IsReportOpen => MenuWindow.Current?.Page.Title == "Match report";

    /// <summary>Whether the parts that glow behind the logos are drawn. Null if some are and some aren't.</summary>
    private static bool? Glow()
    {
        var window = PopupCreator.Instance._debugMatch;
        var drawn = window._logo1ps.Concat(window._logo2ps).Select(p => p.GetComponent<ParticleSystemRenderer>().enabled).Distinct().ToList();
        return drawn.Count == 1 ? drawn[0] : null;
    }

    private static IEnumerable<Wait> Report()
    {
        DataTournament tournament = null!;
        foreach (var wait in StatsTests.Played(t => tournament = t)) yield return wait;
        var rival = Finished(tournament).SelectMany(m => new[] { m.Team1, m.Team2 }).First(t => t != null && !DataTeam.IsOwnedByUser(t));
        var teams = new[] { GlobalValues.DataTeam, Experiments.Academy() };
        var window = PopupCreator.Instance._debugMatch;
        var (current, before) = (GlobalValues.CurrentMatch, Bench.Fingerprint());
        try
        {
            foreach (var ours in teams)
            {
                var first = ours == teams[0]; // Once as the first team of the match and once as the second.
                GlobalValues.CurrentMatch = new DataMatch
                {
                    Id = $"quality-report-{ours.Id}", Team1Id = first ? ours.Id : rival.Id, Team2Id = first ? rival.Id : ours.Id, TournamentId = tournament.Id, SeriesType = SeriesType.Bo3, Type = TypeMatch.GROUP, Date = GlobalValues.CurrentDate,
                };
                Set(Mod, "MatchReport", false);
                Set(Mod, "OpenMatchReport", true);
                window.Init();
                yield return Wait.Pause(0.1f);
                Check(window.gameObject.activeInHierarchy, "the window before a match didn't open");
                Check(ReportButton() == null && !IsReportOpen, "there is a report with the option off");

                Set(Mod, "OpenMatchReport", false);
                Set(Mod, "MatchReport", true);
                window.Init();
                yield return Wait.Pause(0.1f);
                Check(!IsReportOpen, "the report opened by itself with that option off");
                Check(Glow() == true, "the logos have no glow before the report opens");
                (ReportButton() ?? throw new TestFailed("there is no Report button")).onClick.Invoke();
                yield return Ready(() => IsReportOpen, 0.1f);
                Check(IsReportOpen, "the button didn't open the report");
                Check(Glow() == false, "the glow of the logos shines through the report");
                CheckNumbers(ours, ours: true);
                CheckNumbers(rival, ours: false);
                Check(Shows(ours.Name), $"{ours.Name} isn't in the report");
                foreach (var player in ours.GetMainSquadPlayers().Snapshot().Concat(rival.GetMainSquadPlayers().Snapshot())) Check(Shows(player.Nick), $"{player.Nick} isn't in the line-ups");
                ModMenu.Close();
                yield return Wait.Pause(0.1f);
                Check(Glow() == true, "the glow of the logos didn't come back after the report");

                Set(Mod, "OpenMatchReport", true);
                window.Init();
                yield return Wait.Pause(0.1f);
                Check(IsReportOpen, "the report didn't open by itself");
                Check(Glow() == false, "the glow of the logos shines through a report that opened by itself");
                ModMenu.Close();
                window.Init();
                yield return Wait.Pause(0.1f);
                Check(!IsReportOpen, "the report opened by itself twice for one match");
            }
            Same(before, Bench.Fingerprint(), "the career after looking at reports");
        }
        finally
        {
            ModMenu.Close();
            window.Close();
            GlobalValues.CurrentMatch = current;
        }
    }

    /// <summary>The finished matches that count in the game's statistics of a tournament. Qualifiers are in its list of matches too, but don't.</summary>
    internal static IEnumerable<DataMatch> Finished(DataTournament tournament)
    {
        var matches = new List<DataMatch>();
        foreach (var id in tournament.MatchIdList) if (MatchStorage.Get(id) is { IsMatchOver: true } match && match.Type != TypeMatch.QUALIFICATION) matches.Add(match);
        return matches;
    }

    /// <summary>The texts in each box with this name, from left to right or top to bottom.</summary>
    internal static IEnumerable<string[]> Texts(string box) =>
        Active<RectTransform>().Where(r => r.name == box && r.IsChildOf(Overlay.Root)).Select(r => r.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray());

    /// <summary>Counts the maps again one by one, and finds the last result by date instead of in the team's own list.</summary>
    /// <param name="ours">Our team is on the left. It may not have played yet.</param>
    private static void CheckNumbers(DataTeam team, bool ours)
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        bool Plays(DataMatch match) => match.Team1Id == team.Id || match.Team2Id == team.Id;
        var maps = Ratings.Tournaments(today.AddMonths(-6), today).SelectMany(Finished).Where(Plays).SelectMany(m => m.MapStats.Snapshot()).ToList();
        Check(ours || maps.Count > 0, $"{team.Name} has played no maps, so this proves nothing");
        var share = maps.Count == 0 ? "-" : $"{(double)maps.Count(m => m.WinnerTeamId == team.Id) / maps.Count:P0}";
        Check(Texts("Number").Any(n => n.SequenceEqual(new[] { share, $"of {maps.Count} maps won by {team.Name}" })), $"the report doesn't say that {team.Name} won {share} of {maps.Count} maps, but: {string.Join("; ", Texts("Number").Select(n => string.Join(" ", n)))}");

        var last = MatchStorage.GetByDateRange(new(today.AddMonths(-3).Ticks), new(today.Ticks), null).Snapshot()
            .Where(m => m.IsMatchOver && m.Type is not (TypeMatch.TRAINING or TypeMatch.QUALIFICATION) && Plays(m))
            .OrderByDescending(m => m.Date.Ticks).FirstOrDefault();
        Check(ours || last != null, $"{team.Name} has no last result, so this proves nothing");
        if (last == null) return;
        var first = last.Team1Id == team.Id;
        var result = new[] { (first ? last.Team2 : last.Team1).Name, $"{new DateTime(last.Date.Ticks):d MMM}", first ? $"{last.Team1Score}-{last.Team2Score}" : $"{last.Team2Score}-{last.Team1Score}" };
        Check(Texts("Row").Any(r => (ours ? r.Take(3) : r.TakeLast(3)).SequenceEqual(result)), $"the last result of {team.Name} isn't on its side of the report: {string.Join(", ", result)}");
    }

    /// <summary>A skip that ends on the day of a match opens the match report one frame before the summary. Any other window shows the same.</summary>
    private static IEnumerable<Wait> SummaryLeavesWindow()
    {
        Set(Mod, "Summary", "Window");
        var window = _opensMeanwhile = ModMenu.Window("test", "Already open").Note("Still here");
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: true)) yield return wait;
        yield return Wait.Until(() => Messages.Count == 1, "the short message", 3f);
        Check(MenuWindow.Current?.Page == window && Shows("Still here"), "the summary took the place of an open window");
        Overlay.Root.Find("Message/Action").GetComponent<Button>().onClick.Invoke();
        Same("Your skip", MenuWindow.Current?.Page.Title, "the window after clicking the message");
        ModMenu.Close();
    }
}
