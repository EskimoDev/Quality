using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

internal static class TextFieldTabTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        BuiltIn("tab: contract offer", Mod, ContractOffer, fresh: true);
        BuiltIn("tab: direction with three text boxes", Mod, Menu);
    }

    private static IEnumerable<Wait> ContractOffer()
    {
        var player = GlobalValues.DataTeam.GetAllPlayers().Snapshot().First(p =>
            p.Contract is { IsContract: true } && !ContractEngine.IsContractOfferBlocked(p));
        Set(Mod, "OfferPage", false); // The game's own window.
        var creator = PopupCreator.Instance;
        creator.ShowOffer(player);
        var popup = creator._popupContractOffer;
        var duration = popup._durationTxt;
        var wage = popup._wageTxt;
        var ended = new List<string>();
        var recordEdit = (UnityAction<string>)(Action<string>)ended.Add;
        try
        {
            Check(popup.gameObject.activeInHierarchy, "the contract offer did not open");
            popup.SetupWindow(player, 700, GlobalValues.CurrentDate, TypeContract.LOAN, 6, false, false);
            yield return Wait.Pause(0f);
            Check(!duration.IsInteractable(), "the game did not lock the loan duration");
            Click(wage);
            yield return Wait.Until(() => wage.isFocused, "focus on loan wage", 3f);
            Tab();
            yield return Wait.Pause(0f);
            Check(wage.isFocused && !duration.isFocused, "Tab moved to the locked loan duration");

            EventSystem.current.SetSelectedGameObject(null);
            creator.ShowOffer(player);
            yield return Wait.Pause(0f);
            wage.text = "700";
            duration.onEndEdit.AddListener(recordEdit);
            Click(duration);
            yield return Wait.Until(() => duration.isFocused, "focus on contract duration", 3f);
            duration.text = "19";

            Set(Mod, "Page hotkeys:TabBetweenFields", false);
            Tab();
            yield return Wait.Pause(0f);
            Check(duration.isFocused && !wage.isFocused, "Tab moved with the option off");
            Same(0, ended.Count, "end edits with the option off");

            Set(Mod, "Page hotkeys:TabBetweenFields", true);
            ModMenu.Open(ModMenu.Window(Plugin.Id, "Cover the offer").Note("Tab test"));
            yield return Wait.Pause(0f);
            Tab();
            yield return Wait.Pause(0f);
            Check(!wage.isFocused && ended.Count == 0, "Tab moved through the window covering the offer");
            ModMenu.Close();
            yield return Wait.Pause(0f);

            Tab();
            yield return Wait.Until(() => wage.isFocused, "Tab from Duration to Wage", 3f);
            Same("19", ended.Single(), "the text passed to Duration's end-edit event");
            Same(wage.text.Length, Math.Abs(wage.selectionStringFocusPosition - wage.selectionStringAnchorPosition), "selected wage text");
            wage.text = "937";
            Tab();
            yield return Wait.Until(() => duration.isFocused, "Tab from Wage back to Duration", 3f);
            Same("19", duration.text, "duration after returning to it");
            Tab(backwards: true);
            yield return Wait.Until(() => wage.isFocused, "Shift+Tab from Duration to Wage", 3f);
            Same("937", wage.text, "wage after returning to it");

            EventSystem.current.SetSelectedGameObject(null);
            var before = DataOffers.ContractOffers.Count;
            popup.CreateOffer();
            Same(before + 1, DataOffers.ContractOffers.Count, "offers queued by the game");
            var offer = DataOffers.ContractOffers[before];
            Same(19, offer.DurationMonth, "the duration the game read");
            Same(937, offer.Salary, "the wage the game read");
        }
        finally
        {
            duration.onEndEdit.RemoveListener(recordEdit);
            EventSystem.current.SetSelectedGameObject(null);
            ModMenu.Close();
            popup.gameObject.SetActive(false);
        }
    }

    private static IEnumerable<Wait> Menu()
    {
        ModMenu.Open(ModMenu.Window(Plugin.Id, "Tab test")
            .Text("First", () => "one", _ => { })
            .Text("Second", () => "two", _ => { })
            .Text("Third", () => "three", _ => { }));
        try
        {
            yield return Wait.Pause(0f);
            var fields = Overlay.Root.GetComponentsInChildren<TMP_InputField>().ToArray();
            var first = fields.Single(f => f.name == "First");
            var second = fields.Single(f => f.name == "Second");
            var third = fields.Single(f => f.name == "Third");
            EventSystem.current.SetSelectedGameObject(null);
            Tab();
            yield return Wait.Pause(0f);
            Check(EventSystem.current.currentSelectedGameObject == null, "Tab selected a box before editing began");
            Click(second);
            yield return Wait.Until(() => second.isFocused, "focus on the second text box", 3f);
            Tab(backwards: true);
            yield return Wait.Until(() => first.isFocused, "Shift+Tab moves to the first box", 3f);
            Tab(backwards: true);
            yield return Wait.Until(() => third.isFocused, "Shift+Tab wraps to the last box", 3f);
            Tab();
            yield return Wait.Until(() => first.isFocused, "Tab wraps back to the first box", 3f);
        }
        finally { ModMenu.Close(); }
    }

    private static void Click(TMP_InputField field) => field.OnPointerClick(new PointerEventData(EventSystem.current)
        { button = PointerEventData.InputButton.Left });

    private static void Tab(bool backwards = false) => Hotkeys.Run(key => key == KeyCode.Tab, key => backwards && key == KeyCode.LeftShift);
}
