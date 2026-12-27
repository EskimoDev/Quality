using System;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

internal static class QualityPlus
{
    internal const string Id = Plugin.Id + ".plus";
    internal const string Option = "QA";
    private static ConfigEntry<bool> _enabled = null!, _contracts = null!;
    private static bool _unavailable, _failed;
    internal static bool Available => !_unavailable;
    private static MenuPage? _settings;

    internal static void Show() => ModMenu.Open(_settings);

    internal static void Load(ConfigFile file)
    {
        _enabled = file.Bind("Quality Plus", "QualityPlus", false, "Allow changes to how a career plays.");
        _contracts = file.Bind("Quality Plus", "QPContracts", false, "Keep extra terms with the contracts in each career.");

        PlusTerms.Load(file);
        PlusPlaces.Load(file);
        PlusStars.Load(file);
        PlusClauses.Load(file);
        PlusLoans.Load(file);
        CoreBuyouts.Load(file);

        var menu = ModMenu.Page(Id, T("Quality Plus"), Plugin.Id);
        Switch(_settings = menu.SubPage(T("Settings")), T("Quality Plus"), _enabled)
            .Note(T("Quality Plus changes how a career plays. Choose the parts you want on their own pages."));
        var contracts = Switch(menu.SubPage(T("QP Contracts")), T("QP Contracts"), _contracts)
            .Note(T("Contract talks with a player open on their own page, with the parts you switch on here. Quality Plus has to be on too."))
            .Header(T("Terms"));
        foreach (var term in PlusTerms.All) contracts.Toggle(term.Name, term.Switch, term.Help);
        contracts.Toggle(PlusClauses.Name, PlusClauses.Switch, PlusClauses.Help)
            .Toggle(PlusLoans.Name, PlusLoans.Switch, PlusLoans.Help)
            .Toggle(PlusPlaces.Name, PlusPlaces.Switch, PlusPlaces.Help)
            .Header(T("Who joins you"))
            .Toggle(PlusStars.Name, PlusStars.Switch, PlusStars.Help)
            .Toggle(CoreBuyouts.Name, CoreBuyouts.Switch, CoreBuyouts.Help)
            .Note(T("A part you switch off rests, and the game's contracts and wages go on. Bonuses already offered or agreed are still paid, and agreed options to buy go on."));

        PersonSettings.Load(file, menu, _enabled);
        PlusContracts.Attach();
        PlusTerms.Attach();
        PlusPlaces.Attach();
        PersonCharacter.AfterPlaces();
        PlusStars.Attach();
        PlusClauses.Attach();
        PlusLoans.Attach();
        CoreBuyouts.Attach();
        _ = new ContractPage();
        AgreedPage.Attach(file);
        CorePage.Attach(file);
        _enabled.SettingChanged += (_, _) => Refresh();
        _contracts.SettingChanged += (_, _) => Refresh();
        GameEvents.CareerOpened += Refresh;
        Refresh();
    }

    internal static MenuPage Switch(MenuPage page, string name, ConfigEntry<bool> setting)
    {
        void Change(bool on, Action apply)
        {
            if (setting.Value == on) { apply(); return; }
            Confirm(on, name, apply, () => ModMenu.Open(page), setting);
        }

        return page.Header(name).Toggle(name, () => setting.Value, on => Change(on, () => setting.Value = on))
            .Resets(setting).ConfirmReset(reset => Change(false, reset))
            .Status(() => _unavailable ? Unavailable : setting == PersonCharacter.Enabled ? PersonCharacter.Status : PlusContracts.Status);
    }

    private static string Unavailable => _failed
        ? T("Quality Plus is off until you restart the game, because of an error. Changes to extra terms since your last save are lost.")
        : T("Quality Plus is off until you restart the game. A game function it needs is unavailable. Your data is safe.");

    internal static void Stop(Exception? error = null)
    {
        if (error != null) Plugin.Logger.LogError($"Quality Plus stopped. {error}");
        PlusContracts.Drop();
        if (_unavailable) return;
        (_unavailable, _failed) = (true, error != null);
        PersonCharacter.Unavailable();
        GameParts.Refresh();
        Messages.Show(Unavailable, 15f, null, null, true);
    }

    private static void Refresh()
    {
        if (!_enabled.Value || !_contracts.Value) PlusClauses.Rest();
        PlusContracts.Rest();
        if (!_enabled.Value || _unavailable) return;
        if (!GameEvents.CanTrackContracts) { Stop(); return; }
        if (_contracts.Value && GameEvents.IsCareerOpen)
        {
            PlusContracts.Open();
            if (!PlusClauses.IsOn) PlusClauses.Rest();
        }
        PersonCharacter.CloseOutdated(); // It can put release clauses back, so the contracts come first.
    }

    internal static void ConfirmMode(bool on, Action apply, Action back)
    {
        if (_enabled.Value == on) { apply(); return; }
        Confirm(on, T("Quality Plus"), apply, back, _enabled);
    }

    private static void Confirm(bool on, string name, Action apply, Action back, ConfigEntry<bool> setting)
    {
        // A part works while its own switch and Quality Plus are both on. Only a part that starts or stops with this click is worth a warning.
        bool Changes(ConfigEntry<bool> part) => (_enabled.Value && part.Value) != ((setting == _enabled ? on : _enabled.Value) && (setting == part ? on : part.Value));

        var (contracts, person) = (Changes(_contracts), Changes(PersonCharacter.Enabled));
        if (!GameEvents.IsCareerOpen || !contracts && !person) { apply(); return; }
        var window = ModMenu.Window(Plugin.Id, name).Choices(380f);
        if (contracts && on) window.Note(T("From today, new contracts can have extra terms. Contracts you already have stay as they are."))
            .Note(T("Choose the terms you want to offer on the page QP Contracts."));
        else if (contracts)
        {
            var count = PlusContracts.Count;
            window.Note(T(count, "1 contract with terms will rest.", $"{count} contracts with terms will rest."))
                .Note(T("Wages, lengths, fees paid and confirmed moves stay as agreed."));
            if (PlusContracts.Options is > 0 and var options)
                window.Note(T(options, "1 loan has an option to buy. It is over if the loan ends while this is off, or if its fee isn't paid within 2 days of the loan's first day.", $"{options} loans have an option to buy. An option is over if the loan ends while this is off, or if its fee isn't paid within 2 days of the loan's first day."));
        }
        if (person) window.Note(PersonSettings.Notice(on));
        var closed = false;
        ModMenu.Open(window.OnClosed(() => closed = true).WindowAction(on ? T("Switch on") : T("Switch off"), () =>
        {
            apply();
            if (!closed) back();
        }, () => true).LastButton(T("Cancel"), back));
    }
}
