using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusTests;
using static QualityLib.TestTools.Tests;
using static QualityLib.TestTools.TrainingPageTests;

namespace QualityLib.TestTools;

/// <summary>Quality Plus's box of agreed terms on the Contract tab of a player's page.</summary>
internal static class TermsBoxTests
{
    private const string Use = "use termsbox full, warned, core, none or other";

    internal static void Register()
    {
        TestCommands.Register("termsbox", "termsbox full|warned|core|none|other: gives one of your players those terms, or another club's player a release clause, and opens their Contract tab. Changes the open career.", Command);
        Tests.BuiltIn("plus: terms on the Contract tab", Mod, () => LoanContractDateTests.WithCleanCareer(Box), fresh: true);
    }

    private static IEnumerable<Wait> Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        if (words.Length != 1 || words[0] is not ("full" or "warned" or "core" or "none" or "other"))
        {
            TestCommands.Fail(Use);
            yield break;
        }
        ModMenu.Close();
        foreach (var wait in Show(words[0])) yield return wait;
    }

    private static IEnumerable<Wait> Show(string state)
    {
        PlusOfferTests.On(PlusPlaceTests.Places, PlusClauseTests.Clauses, PlusOfferTests.Signing, PlusOfferTests.Title);
        var book = Read<object>(Ask(Store, "get_Data")!, "Value");
        foreach (var list in new[] { "Entries", "Plans", "Cores" }) Read<IList>(book, list).Clear();
        Read<IDictionary>(book, "Offers").Clear();

        var player = state == "other" ? Theirs() : PlusOfferTests.Renewing();
        switch (state)
        {
            case "full" or "warned":
                Add(player);
                var terms = PlusPlaceTests.Promised("Starter", "Starter", 0d);
                PlusAgreedTests.Put(terms, "Signing", 5_000);
                PlusAgreedTests.Put(terms, "Title", 1_234);
                AccessTools.Method(terms.GetType(), "Take").Invoke(Terms(player), new[] { terms });
                PlusClauseTests.Clause(player, 2_700_000, 60);
                PlusPlaceTests.Play(4, player);
                yield return Wait.Pause(0.3f); // Quality hears of the matches a frame later.
                if (state == "full") break;
                // Short of the promise, as someone with a warning is: they played one map in four.
                var count = 0;
                foreach (var match in Read<IList>(book, "Matches"))
                    if (count++ % 4 != 0) Read<IDictionary>(match!, "Played")[player.Id] = 0; // Left out would mean they couldn't play.
                var today = new DateTime(GlobalValues.CurrentDate.Date.Ticks);
                Terms(player)!.GetType().GetProperty("Warned")!.SetValue(Terms(player), today.AddDays(-((int)today.DayOfWeek + 6) % 7));
                break;
            case "core":
                Add(player);
                var promise = PlusPlaceTests.Promised("Starter", "Starter", 0d);
                AccessTools.Method(promise.GetType(), "Take").Invoke(Terms(player), new[] { promise });
                Core(book, player);
                break;
            case "other":
                PlusClauseTests.Clause(player, 2_700_000, 60);
                break;
        }

        foreach (var wait in Tab(player)) yield return wait;
    }

    private static DataPlayer Theirs() => Experiments.Players().First(p => !p.Retired && p.Contract is { IsContract: true, TypeContract: TypeContract.FULLTIME }
        && !string.IsNullOrEmpty(p.TeamId) && !DataTeam.IsOwnedByUser(p.TeamId));

    /// <summary>The player came in a core today, which is still being paid for.</summary>
    private static void Core(object book, DataPlayer player)
    {
        var seller = Experiments.Rivals().First(t => !t.IsAcademy && !t.IsDisbanded && !DataTeam.IsOwnedByUser(t));
        var today = new DateTime(GlobalValues.CurrentDate.Date.Ticks);
        var mates = Players(20).Where(p => p.Id != player.Id).Take(2).ToList();
        Check(mates.Count == 2, "the squad needs three players of its own");

        var plan = MadeUpPlan("termsbox", 3);
        var parts = plan["Players"]!.AsArray();
        for (var i = 0; i < 3; i++) parts[i]!["Id"] = i == 0 ? player.Id : mates[i - 1].Id;
        (plan["Seller"], plan["Sales"], plan["Late"]) = (seller.Id, new JsonObject(), new JsonArray());
        (plan["Started"], plan["Seen"], plan["Next"]) = (today, today, today.AddDays(18));
        var real = Real(plan);
        Check(Read<bool>(real, "Valid"), "invalid plan for the box");
        Plans().Add(real);

        var cores = Read<IList>(book, "Cores");
        var core = JsonSerializer.Serialize(new { Offer = "termsbox", Seller = seller.Id, Sent = today, Bought = today, Players = new Dictionary<string, int> { [player.Id] = 0 } });
        cores.Add(JsonSerializer.Deserialize(core, cores.GetType().GetGenericArguments()[0]));
    }

    // The tab

    private static Player PageOf(DataPlayer player) => Active<Player>().First(p => p._player?.Id == player.Id);

    private static IEnumerable<Wait> Tab(DataPlayer player)
    {
        foreach (var wait in PlayerCareerTests.OpenProfile(player)) yield return wait;
        PageOf(player)._contractButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(1f);
    }

    private static List<RectTransform> Boxes(DataPlayer player) => PageOf(player)._contract.GetComponentsInChildren<RectTransform>()
        .Where(r => r.name == "ContractBox" && GamePartsTests.IsSeen(r)).ToList();

    private static DataPlayer Shown() => Active<Player>().First(p => p._contract != null && p._contract.gameObject.activeInHierarchy)._player;

    /// <summary>There is one box, with rows of these labels in this order.</summary>
    private static void Has(DataPlayer player, params string[] labels)
    {
        var boxes = Boxes(player);
        Same(1, boxes.Count, "boxes of terms");
        var found = boxes[0].GetComponentsInChildren<TMP_Text>().Where(t => t.name == "Label").OrderByDescending(t => t.transform.position.y).Select(t => t.text);
        Same(string.Join(" | ", labels), string.Join(" | ", found), "the rows of the box");
    }

    /// <summary>The box's button leads to the page Agreed terms, which says the same about a core. Then back to the tab.</summary>
    private static IEnumerable<Wait> AllTerms(DataPlayer player)
    {
        yield return Wait.Pause(0.2f); // What was drawn in this frame can't be hit yet.
        var button = PageOf(player)._contract.GetComponentsInChildren<Button>()
            .FirstOrDefault(b => BuiltInCommands.Caption(b).Equals("All terms", StringComparison.OrdinalIgnoreCase)) ?? throw new TestFailed("there is no button All terms");
        NativeTests.Press(button.GetComponent<RectTransform>());
        yield return Wait.Until(() => Active<RectTransform>().FirstOrDefault(r => r.name == "eskimodev.quality.agreed")
            ?.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "Can't be sold until") == true, "Can't be sold until on the page Agreed terms", 10f);
        foreach (var wait in Tab(player)) yield return wait;
    }

    private static IEnumerable<Wait> Box()
    {
        foreach (var (state, labels) in new[]
        {
            ("full", new[] { "Promised place", "Maps, last 8 weeks", "Release clause", "Title bonus, tier 1 win", "Signing bonus" }),
            ("warned", new[] { "Promised place", "Maps, last 8 weeks", "Decision on", "Release clause", "Title bonus, tier 1 win" }),
            ("core", new[] { "Promised place", "Maps, last 8 weeks", "Core payment plan", "Still owed", "Can't be sold until" }),
            ("other", new[] { "Release clause", "Usable from" }),
            ("none", Array.Empty<string>()),
        })
        {
            foreach (var wait in Show(state)) yield return wait;
            Has(Shown(), labels);
            if (state == "core")
                foreach (var wait in AllTerms(Shown())) yield return wait;
        }
        var player = Shown();
        Check(Boxes(player)[0].GetComponentsInChildren<TMP_Text>().Any(t => t.text == "No extra terms"), "the empty box doesn't say so");
        player.BirthDate = GlobalValues.CurrentDate.AddYears(-32);
        PersonTests.Enable();
        int Roles() => PageOf(player)._contract.GetComponentsInChildren<TMP_Text>().Count(t => t.text == "Roles" && GamePartsTests.IsSeen(t));
        yield return Wait.Until(() => Roles() == 1, "roles alongside agreed terms", 5f);

        // Another of the game's tabs, and back.
        PageOf(player)._transferButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(0.5f);
        PageOf(player)._contractButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(0.5f);
        Has(player);
        Same(1, Roles(), "roles when reopening the tab");

        Set(Mod, "QPContracts", false);
        yield return Wait.Until(() => Boxes(player).Count == 0, "no box with QP Contracts off", 5f);
        Same(1, Roles(), "roles with QP Contracts off");
        foreach (var wait in Tab(player)) yield return wait;
        Same(0, Boxes(player).Count, "boxes after opening the tab with QP Contracts off");
        Set(Mod, "QPContracts", true);
        yield return Wait.Until(() => Boxes(player).Count == 1, "the box again", 5f);
        Set(Mod, "QPPersonality", false);
        yield return Wait.Until(() => Roles() == 0, "no roles with Personality off", 5f);
        Has(player);
    }
}
