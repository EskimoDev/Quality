using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Continue with Home on screen all the time. The other Home tests open the page again after each day, which hides an old panel.</summary>
internal static class OpenHomeTests
{
    private const string Mod = "eskimodev.quality", Option = "LoanWatch", Title = "Loan Watch";

    internal static void Register() =>
        Tests.BuiltIn("home: loan watch, Home stays open over a day", Mod, StaysOpen, fresh: true, applies: StatsTests.HomeApplies);

    private static RectTransform? Find() =>
        Active<RectTransform>().FirstOrDefault(r => r.name == "QualityPanel" && r.GetChild(1).GetComponent<TMP_Text>().text == Title);

    /// <summary>The change in skills on the player's row, or null if the player isn't on the panel.</summary>
    private static string? Change(string nick) => Find()?.GetComponentsInChildren<RectTransform>()
        .Where(r => r.name == "Row").Select(r => r.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToArray())
        .FirstOrDefault(t => t[0] == nick)?[3];

    private static IEnumerable<Wait> StaysOpen()
    {
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().Last(p => !ContractEngine.IsOnLoan(p));
        ComingUpTests.Lend(player, GlobalValues.DataTeam, Experiments.Rivals().First());
        var skill = Training.SkillsFor(Training.Roles.First()).OrderBy(s => player.Attributes.GetValue(s)).First();
        foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;

        // The game's own page is one of these handlers. A later one changes the player when Home has already been filled.
        var (improve, ran, filled) = (false, 0, (string?)null);
        var late = (Il2CppSystem.Action)(Action)(() =>
        {
            ran++;
            filled = Change(player.Nick);
            if (improve) player.Attributes.SetValue(skill, player.Attributes.GetValue(skill) + 2f, false, false);
        });
        var calendar = CalendarController.Instance;
        calendar.add_eventNextDay(late);
        try
        {
            foreach (var wait in Continue()) yield return wait;
            Same(1, ran, "times the late change could run");
            Check(Find() == null, "the panel is there with the option off");

            Set(Mod, Option, true);
            var before = Change(player.Nick);
            Check(before != null, "the player on loan isn't on the panel");
            improve = true;
            foreach (var wait in Continue()) yield return wait;
            Same(2, ran, "times the late change could run");
            Same("home", GamePages.Current, "the page on screen");
            var shown = Change(player.Nick);
            Check(shown != filled, $"the panel still shows {filled}, from before the day was done");

            // Opening the page again always worked, so it gives the right number.
            foreach (var wait in ComingUpTests.ReopenHome()) yield return wait;
            Same(Change(player.Nick), shown, "the change in skills without opening Home again");
        }
        finally { if (calendar != null) calendar.remove_eventNextDay(late); }
    }

    private static IEnumerable<Wait> Continue()
    {
        Situation.Clear();
        foreach (var wait in QualityTests.AdvanceWithoutPause(skip: false)) yield return wait;
        Same("home", GamePages.Current, "the page after Continue");
    }
}
