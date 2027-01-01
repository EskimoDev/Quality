using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class ContractWindowTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register() => Tests.BuiltIn("contracts: window layout in both styles", Mod, Layout, fresh: true);

    private static IEnumerable<Wait> Layout()
    {
        var payroll = UserEventEngine.GetFirstTeamPayroll(GlobalValues.DataTeam).Snapshot();
        var staff = payroll.Select(p => p.TryCast<DataStaff>()).Where(p => p != null).Take(2).ToArray();
        Same(2, staff.Length, "staff members for the test");
        var physio = staff[0]!;
        var events = staff[1]!;
        var original = (physio.Nick, physio.Name, physio.Surname, physio.Role, events.Role, DataFinances.WageBudget);
        var wages = payroll.Sum(p => (long)(p.Contract?.Salary ?? 0));
        Check(wages > 1 && wages <= int.MaxValue, "expected a positive first-team payroll");
        var offers = DataOffers.ContractOffers.Count;
        var emails = DataEmails.Emails.Count;
        Set(Mod, "SquadPage", false); // Quality's page has a button of its own instead.
        try
        {
            physio.Nick = "";
            physio.Name = "Alexandria";
            physio.Surname = "Montgomery-Worthington";
            physio.Role = StaffRole.Physiotherapist;
            events.Role = StaffRole.EventManager;
            DataFinances.WageBudget = (int)wages - 1;
            var longName = LinkFormatter.DisplayName(physio);
            var longRole = StaffRoleExtension.ToDisplayString(physio.Role, physio.IsMale);
            var eventRole = StaffRoleExtension.ToDisplayString(events.Role, events.IsMale);

            foreach (var style in new[] { MenuStyle.EM26, MenuStyle.System })
            {
                Set(Mod, "Look:Style", style);
                Check(GamePages.Open("squad"), "could not open Squad");
                yield return PageReady("squad", 0.5f);
                OpenContracts();
                yield return Wait.Pause(0f);

                var box = Overlay.Root.Find("ModOptionsWindow/Box").GetComponent<RectTransform>();
                // The game's windows have a blurred picture of the page behind them.
                var fill = box.Find(style == MenuStyle.EM26 ? "bg (1)" : "Fill")?.GetComponent<Image>();
                Check(fill != null && fill.isActiveAndEnabled && !fill.canvasRenderer.cull
                    && fill.color.a == 1f && fill.canvasRenderer.GetColor().a == 1f,
                    $"{style} Contracts did not draw an opaque background");
                Check(fill!.rectTransform.rect.width >= box.rect.width - 2f && fill.rectTransform.rect.height >= box.rect.height - 2f,
                    $"{style} background did not cover the window");

                var labels = box.GetComponentsInChildren<TMP_Text>();
                var name = labels.Single(t => t.text == longName);
                Check(name.transform.parent.GetComponentsInChildren<TMP_Text>().Any(t => t.text == longRole), "the long name was not on the Physiotherapist row");
                Check(labels.Any(t => t.text == eventRole), "the Event Manager role was missing");
                var offer = labels.Single(t => t.text == "Offer / mo");
                var availability = labels.Single(t => t.text == "Availability");
                Check(Left(box, availability.rectTransform) - Right(box, offer.rectTransform) >= 10f, "the Offer and Availability headings were too close");

                var footer = labels.Single(t => t.text.StartsWith("Monthly wages"));
                var send = box.GetComponentsInChildren<Button>().Single(b => b.name == "Send offers");
                var close = box.GetComponentsInChildren<Button>().Single(b => b.name == "Close");
                Check(footer.text.Contains("0 selected") && footer.text.Contains("Already over the wage budget.")
                    && !footer.text.Contains("The selected offers") && footer.color == Look.Soft,
                    "the empty selection should only show the existing shortfall");
                Check(!send.interactable, "Send offers was enabled with no selection");
                send.onClick.Invoke();
                Same(offers, DataOffers.ContractOffers.Count, "game offers with no selection");
                Same(emails, DataEmails.Emails.Count, "game emails with no selection");
                var emptyHeight = footer.rectTransform.rect.height;
                CheckFooter(box, footer, send);
                foreach (var label in labels) Fits(label);

                Click("Everyone");
                Check(send.interactable, "no one was eligible for a renewal");
                Check(!footer.text.Contains("The selected offers"), "unchanged wages warned about a new shortfall");
                Click("Monthly wage");
                Click("Above market value");
                var percent = box.GetComponentInChildren<TMP_InputField>();
                percent.text = "100"; // More than the budget together, but nobody over the limit for one offer.
                percent.onEndEdit.Invoke(percent.text);
                yield return Wait.Pause(0f);
                // Changing the wage can draw the window again, so look its parts up again.
                box = Overlay.Root.Find("ModOptionsWindow/Box").GetComponent<RectTransform>();
                footer = box.GetComponentsInChildren<TMP_Text>().Single(t => t.text.StartsWith("Monthly wages"));
                send = box.GetComponentsInChildren<Button>().Single(b => b.name == "Send offers");
                close = box.GetComponentsInChildren<Button>().Single(b => b.name == "Close");
                Check(footer.text.Contains("The selected offers go over the wage budget.") && footer.color == Look.Bad,
                    "the footer missed an increase to the shortfall");
                Check(footer.rectTransform.rect.height > emptyHeight, "the footer did not grow for the warning");
                CheckFooter(box, footer, send);
                foreach (var label in box.GetComponentsInChildren<TMP_Text>()) Fits(label);
                Click("Nobody");
                Check(!send.interactable && !footer.text.Contains("The selected offers"), "clearing the selection left the warning or Send enabled");
                close.onClick.Invoke();

                Check(GamePages.Open("staffsquad"), "could not open Staff");
                yield return PageReady("staffsquad", 0.5f);
                OpenContracts();
                ModMenu.Close();
            }
            Same(offers, DataOffers.ContractOffers.Count, "game offers after previewing and closing");
            Same(emails, DataEmails.Emails.Count, "game emails after previewing and closing");
        }
        finally
        {
            ModMenu.Close();
            (physio.Nick, physio.Name, physio.Surname, physio.Role, events.Role, DataFinances.WageBudget) = original;
        }
    }

    private static void OpenContracts()
    {
        ScreenButtons.Refresh();
        var button = Active<Button>().Single(b => b.name == "Contracts");
        var caption = button.GetComponentInChildren<TMP_Text>();
        Same("CONTRACTS", caption.text.ToUpperInvariant(), "top button caption");
        Fits(caption);
        button.onClick.Invoke();
        Check(ModMenu.IsOpen, "the Contracts button did not open its window");
    }

    private static void CheckFooter(RectTransform box, TMP_Text footer, Button send)
    {
        Fits(footer);
        var label = footer.rectTransform;
        Check(footer.GetPreferredValues(footer.text, label.rect.width, 0f).y <= label.rect.height, "the footer needs more height");
        var viewport = box.GetComponentInChildren<ScrollRect>().viewport;
        var bottom = box.InverseTransformPoint(viewport.TransformPoint(viewport.rect.min)).y;
        var top = box.InverseTransformPoint(label.TransformPoint(label.rect.max)).y;
        Check(bottom - top >= 10f, "the list was too close to the footer");
        Check(Left(box, send.GetComponent<RectTransform>()) - Right(box, label) >= 10f, "the footer was too close to Send offers");
    }

    private static void Fits(TMP_Text text)
    {
        if (string.IsNullOrWhiteSpace(text.text)) return;
        text.ForceMeshUpdate(false, false);
        var rect = text.rectTransform.rect;
        var size = text.textBounds.size;
        Check(!text.isTextTruncated && size.x <= rect.width + 2f && size.y <= rect.height + 2f, $"'{text.text}' did not fit its box");
    }

    private static float Left(RectTransform box, RectTransform child) => box.InverseTransformPoint(child.TransformPoint(child.rect.min)).x;
    private static float Right(RectTransform box, RectTransform child) => box.InverseTransformPoint(child.TransformPoint(child.rect.max)).x;
}
