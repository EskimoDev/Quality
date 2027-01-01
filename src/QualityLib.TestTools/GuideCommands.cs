using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Commands for the pictures and numbers in the guide. Only for test careers, which they change.</summary>
internal static class GuideCommands
{
    private const string Rules = "PlusClauses", Market = "ClubsUseClauses";

    internal static void Register()
    {
        TestCommands.Register("cleanpicture", "cleanpicture on|off: hides the manager's name at the top left, the version at the bottom right and Quality's messages until switched off. On also gives the club ordinary budgets, once.", CleanPicture);
        TestCommands.Register("clausecount", "clausecount <days>: skips that many days with release clauses and Clubs use each other's clauses on, and counts the moves between other clubs. Changes the open test career.", ClauseCount);
        TestCommands.Register("clubowes", "clubowes: sells two players to two clubs that pay in parts, with QP Finances on, and opens Finances. Changes the open test career.", ClubsOwe);
        Test("cleanpicture hides two texts and shows them again", Clean);
        Test("clausecount counts a paid clause", Counted);
        Test("clausecount passes just the days asked for", Short);
        Test("clubowes shows two clubs", Owed);

        static void Test(string name, Func<IEnumerable<Wait>> run) =>
            Tests.BuiltIn("guide: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    // Clean pictures

    private static bool _clean;

    private static void CleanPicture(string[] words)
    {
        if (words.Length != 1 || words[0] is not ("on" or "off")) TestCommands.Fail("use cleanpicture on or cleanpicture off");
        if (words[0] == "off")
        {
            _clean = false;
            Show(1f);
            return;
        }
        Check(InCareer, "open a test career first");
        (DataFinances.TransferBudget, DataFinances.WageBudget, DataFinances.OperationalBudget, DataFinances.MarketingBudget, DataFinances.UnlocatedBudget) = (850_000, 420_000, 160_000, 45_000, 0);
        _clean = true;
    }

    /// <summary>Every frame, as the game makes these texts again with a new page or scene.</summary>
    internal static void Frame()
    {
        if (!_clean) return;
        try { Show(0f); }
        catch (Exception e)
        {
            _clean = false;
            Plugin.Logger.LogError($"cleanpicture is off again: {e}");
        }
    }

    // Only their opacity, so nothing beside them moves. A group of their own, as the game can set the opacity of the text itself again.
    private static void Show(float alpha)
    {
        foreach (var text in Resources.FindObjectsOfTypeAll<TopMenuLogoAndName>().Select(m => m._manager).Concat(Resources.FindObjectsOfTypeAll<BuildTextView>().Select(b => b._build)))
        {
            if (text == null || !text.gameObject.scene.IsValid()) continue; // Not the game's templates.
            Fade(text.gameObject, alpha);
        }
        foreach (var message in MessageBoxes()) Fade(message, alpha);
    }

    private static void Fade(GameObject part, float alpha)
    {
        var group = part.GetComponent<CanvasGroup>();
        if (group == null)
        {
            if (alpha == 1f) return; // Was never hidden.
            group = part.AddComponent<CanvasGroup>();
        }
        group.alpha = alpha;
    }

    private static List<GameObject> MessageBoxes()
    {
        var boxes = new List<GameObject>();
        if (!Overlay.HasFont()) return boxes;
        for (var i = 0; i < Overlay.Root.childCount; i++)
            if (Overlay.Root.GetChild(i) is { name: "Message" } box) boxes.Add(box.gameObject);
        return boxes;
    }

    // Moves between other clubs

    private static int _byClause, _moves;
    private static double _longest;

    private static IEnumerable<Wait> ClauseCount(string[] words)
    {
        Check(InCareer && GameEvents.IsCareerOpen, "open a test career first");
        var days = words.Length == 1 && int.TryParse(words[0], out var number) ? number : 0;
        Check(days > 0, "use clausecount <days>, such as clausecount 365");
        ModMenu.Close();
        On(PlusClauseTests.Clauses, Market);
        var check = AccessTools.Method(QualityType(Rules), "UseEachOthers") ?? throw new TestFailed("Quality.PlusClauses.UseEachOthers is gone");
        var timer = new Harmony(Plugin.Id + ".clausecount");
        var (from, clauses, moves) = (Today, 0, 0);
        (_byClause, _moves, _longest) = (0, 0, 0d);
        GameEvents.Signed += Count;
        try
        {
            timer.Patch(check, prefix: new HarmonyMethod(typeof(GuideCommands), nameof(Before)), finalizer: new HarmonyMethod(typeof(GuideCommands), nameof(After)));
            foreach (var wait in FinanceProbe.Skip(days, null, (since, _) =>
            {
                TestCommands.Print($"{since:yyyy-MM-dd} to {Today:yyyy-MM-dd}: {_byClause - clauses} moves by clause of {_moves - moves} between other clubs, {Alive()} clauses alive");
                (clauses, moves) = (_byClause, _moves);
            })) yield return wait;
            yield return Wait.Pause(0.5f); // The moves of the last day are told a little later.
        }
        finally
        {
            GameEvents.Signed -= Count;
            timer.UnpatchSelf();
            TestCommands.Print($"total, {from:yyyy-MM-dd} to {Today:yyyy-MM-dd}: {_byClause} moves by clause of {_moves} between other clubs, {Alive()} clauses alive, longest Monday check {_longest:0.0} ms");
        }
    }

    private static void Before(out long __state) => __state = Stopwatch.GetTimestamp();
    private static void After(long __state) => _longest = Math.Max(_longest, (Stopwatch.GetTimestamp() - __state) * 1000d / Stopwatch.Frequency);

    private static void Count(Signing signing)
    {
        if (signing.IsLoan || signing.IsLoanReturn || signing.From is not { } from || signing.To is not { } to || signing.Person.TryCast<DataPlayer>() is not { } player
            || DataTeam.IsOwnedByUser(from) || DataTeam.IsOwnedByUser(to) || ClubOf(from) == ClubOf(to)) return; // Also not between a club and its academy.
        _moves++;
        if (Ask(Rules, "PaidFor", player.Id, to.Id) is true) _byClause++;

        static string ClubOf(DataTeam team) => (string)Ask(Store, "ClubOf", team.Id)!;
    }

    /// <summary>The clauses in contracts that still run. The book can also hold some from before a move.</summary>
    private static int Alive() => ((IEnumerable)Ask(Store, "AtOthers")!).Cast<ITuple>().Count(e => (int?)Ask(Rules, "Price", e[0]) > 0);

    // Clubs that owe you

    private static IEnumerable<Wait> ClubsOwe(string[] words)
    {
        Check(InCareer && GameEvents.IsCareerOpen, "open a test career first");
        if (words.Length > 0) TestCommands.Fail("use clubowes");
        ModMenu.Close();
        SponsorDealTests.On();
        On();
        Check(ClubPlanTests.TheirPlans().Count == 0, "a club already has a payment plan, so use fresh first");
        try
        {
            var first = ClubPlanTests.Running().Buyer;
            var second = ClubPlanTests.Running(first.Id).Buyer;
            TestCommands.Print($"{first.Name} and {second.Name} owe you money");
        }
        catch (TestSkipped e) { throw new TestFailed(e.Message); } // A command can't skip.
        foreach (var date in Active<DateController>()) date.UpdateDate(); // The sales moved it without the game's own day.
        foreach (var wait in OpenFinances()) yield return wait;
    }

    private static IEnumerable<Wait> OpenFinances()
    {
        Check(GamePages.Open("finances"), "Finances didn't open");
        yield return PageReady("finances", 0.5f);
        yield return Wait.Pause(0.5f);
    }

    // Tests

    private static IEnumerable<Wait> Clean()
    {
        try
        {
            foreach (var wait in TestCommands.Run("cleanpicture on")) yield return wait;
            Same((850_000, 420_000, 160_000, 45_000, 1_475_000), (DataFinances.Club.TransferBudget, DataFinances.Club.WageBudget, DataFinances.Club.OperationalBudget, DataFinances.Club.MarketingBudget, DataFinances.TotalBudget), "the budgets and their sum");
            foreach (var wait in OpenFinances()) yield return wait;
            Messages.Show("A message for the test", 30f, null, null, true);
            yield return Wait.Pause(0.5f);
            Check(_clean, "cleanpicture switched itself off, the reason is in the log");
            Seen(false, "on");
            Check(Active<TopMenuLogoAndName>().All(m => m._team.canvasRenderer.GetInheritedAlpha() > 0f), "the club's name is hidden too");
            foreach (var wait in TestCommands.Run("cleanpicture off")) yield return wait;
            yield return Wait.Pause(0.5f);
            Seen(true, "off");
        }
        finally
        {
            _clean = false;
            Show(1f);
            foreach (var box in MessageBoxes().Where(b => Caption(b.transform).Contains("A message for the test"))) box.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        }

        static void Seen(bool expected, string when)
        {
            var (names, versions) = (Active<TopMenuLogoAndName>().Select(m => m._manager).ToList(), Active<BuildTextView>().Select(b => b._build).ToList());
            Check(names.Count > 0, "the manager's name isn't on this page");
            Check(versions.Count > 0, "the version isn't on this page");
            var messages = MessageBoxes().SelectMany(b => b.GetComponentsInChildren<TMP_Text>()).ToList();
            Check(messages.Count > 0, "the message isn't there");
            // Unity keeps the opacity of a text and that of the groups around it apart.
            var wrong = names.Concat(versions).Concat(messages).Where(t => t.canvasRenderer.GetAlpha() * t.canvasRenderer.GetInheritedAlpha() > 0f != expected)
                .Select(t => $"{t.transform.parent?.name}/{t.name} (own {t.canvasRenderer.GetAlpha()}, groups {t.canvasRenderer.GetInheritedAlpha()})").ToList();
            Check(wrong.Count == 0, $"with cleanpicture {when}, the manager's name, the version or a message is {(expected ? "hidden" : "visible")}: {string.Join(", ", wrong)}");
        }
    }

    private static IEnumerable<Wait> Counted()
    {
        var player = ClauseMarketTests.Prepare().Player;
        Check(Alive() == 1, $"{Alive()} clauses are alive, not one");
        (_byClause, _moves) = (0, 0);
        GameEvents.Signed += Count;
        try
        {
            DayAdvance.HasBegun();
            yield return Wait.Pause(0.5f);
            Same((0, 0), (_byClause, _moves), "moves before the move day");
            ClauseMarketTests.Arrive(player);
            yield return Wait.Pause(0.5f);
            Same(1, _byClause, "moves by clause");
            Check(_moves >= 1, "the move isn't among all moves");
        }
        finally { GameEvents.Signed -= Count; }
    }

    private static IEnumerable<Wait> Short()
    {
        var from = Today;
        foreach (var wait in TestCommands.Run("clausecount 9")) yield return wait;
        Same(from.AddDays(9), Today, "the date after nine days");
        Check(_longest > 0d, "no Monday check was timed");
    }

    private static IEnumerable<Wait> Owed()
    {
        foreach (var wait in TestCommands.Run("clubowes")) yield return wait;
        var clubs = ClubPlanTests.TheirPlans().Cast<object>().Select(p => DataTeams.Get(Read<string>(p, "Debtor")).Name).ToList();
        Same(2, clubs.Distinct().Count(), "clubs that owe you");
        foreach (var text in clubs.Append("Clubs owe you")) Check(IsShown(text), $"Finances doesn't show {text}");
        var strip = Active<TMP_Text>().First(t => t.text?.Contains("Clubs owe you", StringComparison.OrdinalIgnoreCase) == true).transform;
        while (strip.name != "Content") strip = strip.parent ?? throw new TestFailed("the box isn't in a part of the page");
        var (box, screen) = (strip.Cast<RectTransform>(), strip.GetComponentInParent<Canvas>().rootCanvas.GetComponent<RectTransform>());
        var graph = Active<FinancesWindow>().First()._diagram.GetComponent<RectTransform>();
        Check(Y(box, box.rect.yMin) >= screen.rect.yMin + 10f, $"the box ends {Y(box, box.rect.yMin) - screen.rect.yMin:0} above the end of the screen");
        Check(Y(box, box.rect.yMax) <= Y(graph, graph.rect.yMin), "the box covers the game's graph");

        Set(Mod, "QPContracts", false);
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        foreach (var wait in OpenFinances()) yield return wait;
        Check(!IsShown("Clubs owe you"), "the box is still there with QP Contracts off");

        float Y(RectTransform rect, float y) => screen.InverseTransformPoint(rect.TransformPoint(new Vector3(0f, y))).y;
        static bool IsShown(string text) => Active<TMP_Text>().Any(t => t.text?.Contains(text, StringComparison.OrdinalIgnoreCase) == true);
    }
}
