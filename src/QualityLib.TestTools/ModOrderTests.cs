using System;
using System.Linq;
using TMPro;
using UnityEngine.UI;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Quality and the test tools both answer for unallocated money here. The budget it ends up in shows who was asked first.</summary>
internal static class ModOrderTests
{
    private const string Quality = "eskimodev.quality", Removed = "test.removed.mod";
    private static BudgetType? _ours, _removed;
    private static Conflict? _conflict;
    private static bool _isBack;

    internal static void Register()
    {
        // The rule does nothing until a test sets an answer.
        Money.RegisterAllocation(Plugin.Id, () => _conflict?.IsActive == true ? null : _ours);
        Test("the higher mod decides", HigherDecides);
        Test("buttons on the page", Buttons);
        Test("stepping aside for another mod", StepsAside);
    }

    private static void Test(string name, Action run) => Tests.Register($"mod order: {name}", Quality, () =>
    {
        try { run(); }
        finally
        {
            ModMenu.Close();
            (_ours, _removed, _conflict) = (null, null, null);
        }
        return Enumerable.Empty<Wait>();
    });

    private static void Order(params string[] ids) => Set(QualityLib.Plugin.Id, "Order", string.Join(", ", ids));

    private static void GoesTo(BudgetType budget, string when)
    {
        Career.AddMoney(BudgetType.UNALLOCATED, 5000);
        var before = Situation.Budget(budget);
        Check(!Situation.DayIsHeld(), $"the money held the day up {when}");
        Same(before + 5000, Situation.Budget(budget), $"the {budget} budget {when}");
    }

    private static void HigherDecides()
    {
        Order(Plugin.Id, Quality);
        Career.AddMoney(BudgetType.UNALLOCATED, 5000);
        Check(Situation.DayIsHeld(), "the money was moved although no mod has an answer");
        Situation.Clear();

        Set(Quality, "UnallocatedFunds", "Transfers");
        GoesTo(BudgetType.TRANSFER, "while the first mod leaves it alone");
        _ours = BudgetType.MARKETING;
        GoesTo(BudgetType.MARKETING, "with the test tools first");
        Order(Quality, Plugin.Id);
        GoesTo(BudgetType.TRANSFER, "with Quality first");
        Order(Plugin.Id);
        GoesTo(BudgetType.MARKETING, "with Quality not in the list");
        Order(Quality);
        GoesTo(BudgetType.TRANSFER, "with the test tools not in the list");
        Set(Quality, "UnallocatedFunds", "AskMe");
        GoesTo(BudgetType.MARKETING, "with Quality first, but on Ask me");
    }

    private static void Buttons()
    {
        static void Click(string name) =>
            (BuiltInCommands.Active<Button>().FirstOrDefault(b => b.name == name) ?? throw new TestFailed($"there is no button {name}")).onClick.Invoke();

        Set(Quality, "UnallocatedFunds", "Transfers");
        _ours = BudgetType.MARKETING;
        Order(Removed, Plugin.Id, Quality);
        ModMenu.Open(ModMenu.Pages.Single(p => p.Title == "Mod order"));
        var name = OtherMods.NameOf(Plugin.Id);
        Click($"Ask {name} later");
        GoesTo(BudgetType.TRANSFER, "after moving the test tools down");
        Click($"Ask {name} earlier");
        GoesTo(BudgetType.MARKETING, "after moving the test tools up again");

        // A mod can't be taken out again, so on a second run it is already there.
        if (!_isBack) Money.RegisterAllocation(Removed, () => _removed);
        _isBack = true;
        _removed = BudgetType.WAGE;
        GoesTo(BudgetType.WAGE, "after the removed mod came back to its first place");

        Click("Reset");
        var before = Situation.Budget(BudgetType.WAGE);
        Career.AddMoney(BudgetType.UNALLOCATED, 5000);
        Check(!Situation.DayIsHeld(), "the money held the day up after a reset");
        Same(before, Situation.Budget(BudgetType.WAGE), "the wage budget after a reset, when the mod that came last is asked last");
    }

    private static void StepsAside()
    {
        static bool Shows(string text) => BuiltInCommands.Active<TMP_Text>().Any(t => t.text.Contains(text));

        Set(Quality, "UnallocatedFunds", "Transfers");
        _ours = BudgetType.MARKETING;
        Order(Plugin.Id, Quality);
        foreach (var (other, isHere) in new[] { ("test.never.installed", false), (Quality, true) })
        {
            _conflict = new(other, "it moves money of its own");
            GoesTo(isHere ? BudgetType.TRANSFER : BudgetType.MARKETING, isHere ? "with the other mod running" : "without the other mod");
            ModMenu.Open(ModMenu.Window(Plugin.Id, "Conflict").Note("Always here").OffWhile(_conflict));
            Check(Shows("Always here"), "the window didn't open");
            Same(isHere, Shows("Off while Quality is installed, because it moves money of its own."), "the reason is shown");
        }
    }
}
