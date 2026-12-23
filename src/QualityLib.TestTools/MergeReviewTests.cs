using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class MergeReviewTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("charts: comparison scale and flexible columns", Mod, ChartLayout);
        Tests.Register("skip day: office trade-in with an empty cart", Mod, OfficeTradeIn, fresh: true);
    }

    private static IEnumerable<Wait> OfficeTradeIn()
    {
        const DialogSubject subject = DialogSubject.player_complaints_about_office;
        var level = BasecampEngine.Instance.ReturnLevelBasecampItem(TypeShopItem.BOOTCAMP);
        var installed = DataShopItems.Equipped.Snapshot().FirstOrDefault(item => item.Type == TypeShopItem.BOOTCAMP);
        var office = installed ?? new DataShopItem { Type = TypeShopItem.BOOTCAMP };
        var upgrade = DataShopItems.All.Snapshot().Where(item => item.Type == TypeShopItem.BOOTCAMP
            && item.RatingItem >= level + 1 && item.RatingItem > office.RatingItem && item.Price >= 0).OrderBy(item => item.Price).First();
        Check(upgrade.Price > 1, "the fixture needs a paid upgrade");
        Check(!DataShopItems.Owned.Snapshot().Any(item => item.Type == TypeShopItem.BOOTCAMP && item.RatingItem >= level + 1),
            "an already owned upgrade would let the promise through without a trade-in");
        var (price, value) = (office.Price, office.BookValue);
        var budget = FinancesEventEngine.Instance.GetBudgetTypeByFinance(FinanceType.SHOP);
        var oldBudget = Situation.Budget(budget);
        try
        {
            office.Price = System.Math.Max(1, price);
            office.BookValue = upgrade.Price / 2;
            if (installed == null) DataShopItems.Equipped.Add(office);
            DataShopItems.ClearCart();
            DataShopItems.AddToCart(upgrade);
            var cost = DataShopItems.GetCartTotal();
            Check(cost > 0 && cost < upgrade.Price, "the game did not apply a trade-in to this upgrade");
            DataShopItems.ClearCart();
            Career.AddMoney(budget, cost - oldBudget);

            var author = GlobalValues.DataTeam.GetAllStaffs().Snapshot().First();
            TalkEventEngine.Instance.CreateDialogBySubject(subject, author, "");
            bool Promised() => DataTalks.Promises.Snapshot().Any(p => p.AuthorId == author.Id && p.Subject == subject);
            Check(Situation.DayIsHeld() && !Promised(), "the game should wait for an answer on Ask me");
            Set(Mod, "OfficeComplaints", "Agree");
            Situation.DayIsHeld();
            Check(Promised(), "the game did not record a promise for an upgrade the budget can cover with a trade-in");
            Same(0, DataShopItems.InCart.Count, "the cart after the answer");
            Same(cost, Situation.Budget(budget), "the budget after the promise");
            Same(level, BasecampEngine.Instance.ReturnLevelBasecampItem(TypeShopItem.BOOTCAMP), "office level after the promise");
        }
        finally
        {
            (office.Price, office.BookValue) = (price, value);
            if (installed == null) DataShopItems.Equipped.Remove(office);
            DataShopItems.ClearCart();
            Career.AddMoney(budget, oldBudget - Situation.Budget(budget));
        }
        yield break;
    }

    private static IEnumerable<Wait> ChartLayout()
    {
        try
        {
            foreach (var lowIsBest in new[] { false, true })
            {
                var others = new[] { (GlobalValues.TeamId, (IReadOnlyList<double>)new[] { 40d, 20d, 12d }) };
                var page = ModMenu.Window("test", "Comparison").Panel(panel => panel
                    .Table(new("Team"), new("Period"), new("Points", 100f, Right: true))
                    .Row(new Cell[] { "Club", "March", "12" })
                    .Graph(new[] { ("Jan", 10d), ("Feb", 11d), ("Mar", 12d) }, lowIsBest: lowIsBest, height: 100f, others: others));
                ModMenu.Open(page);
                yield return Ready(() => Find("Graph").Any(), 0.1f);

                var row = Find("Row").Single();
                var cells = row.GetComponentsInChildren<TMP_Text>().Select(t => t.rectTransform).ToArray();
                Same(3, cells.Length, "visible table cells");
                Check(cells[0].rect.width > 100f && cells[1].rect.width == cells[0].rect.width, "the flexible columns didn't share the space");
                Check(cells[2].anchoredPosition.x + cells[2].rect.width <= row.rect.width, "the last cell is outside the table");

                var graph = Find("Graph").Single();
                Check(graph.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "40"), "the earlier comparison value is outside the chart scale");
                var lines = graph.GetComponentsInChildren<RectTransform>().Where(r => r.name == "Line").ToArray();
                Same(4, lines.Length, "two segments on each team's line");
                var change = lines[1].anchoredPosition.y - lines[0].anchoredPosition.y;
                Check(lowIsBest ? change > 0f : change < 0f, "the comparison line is flat or moves in the wrong direction as its values fall");
                ModMenu.Close();
            }
        }
        finally { ModMenu.Close(); }

        static IEnumerable<RectTransform> Find(string name) => Active<RectTransform>().Where(r => r.name == name && r.IsChildOf(Overlay.Root));
    }
}
