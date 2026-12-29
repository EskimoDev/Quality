using System;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;

namespace Quality;

internal static class QualityPlus
{
    internal const string Id = Plugin.Id + ".plus";
    internal const string Option = "QA";
    private const string Logo = "quality-plus.png";
    private static ConfigEntry<bool> _enabled = null!, _contracts = null!;
    private static bool _unavailable, _failed, _waits, _asking; // The question waits for Home, or is on screen.
    internal static bool Available => !_unavailable;
    /// <summary>The one place that decides whether anything of Quality Plus acts in the open career: the main switch and a yes for this career.</summary>
    internal static bool IsOnHere => _enabled.Value && PlusCareer.Answer == true;
    /// <summary>The main switch is on, but the open career said no or hasn't answered. Only for words that say why something rests.</summary>
    internal static bool IsOnlyOffHere => _enabled.Value && GameEvents.IsCareerOpen && PlusCareer.Answer != true;
    private static MenuPage? _settings;

    internal static void Show() => ModMenu.Open(_settings);

    internal static void Load(ConfigFile file)
    {
        _enabled = file.Bind("Quality Plus", "QualityPlus", false, "Allow changes to how a career plays.");
        _contracts = file.Bind("Quality Plus", "QPContracts", false, "Keep extra terms with the contracts in each career.");

        // Before every other part hears of the new career, so that none asks while the one before still counts.
        GameEvents.CareerOpened += () =>
        {
            PlusCareer.Opened();
            PlusContracts.Rest();
        };

        PlusTerms.Load(file);
        PlusPlaces.Load(file);
        PlusStars.Load(file);
        PlusClauses.Load(file);
        PlusLoans.Load(file);
        CoreBuyouts.Load(file);
        PaymentPlans.Load(file);
        CoreReminder.Load(file);
        WorldCup.Load(file);

        var menu = ModMenu.Page(Id, T("Quality Plus"), Plugin.Id);
        _settings = menu.SubPage(T("Settings")).Picture(typeof(Plugin).Assembly, Logo, 96f);
        Switch(_settings, T("Quality Plus"), _enabled)
            .Group(() => GameEvents.IsCareerOpen && _enabled.Value, page => page.Toggle(T("In this career"), () => PlusCareer.Answer == true,
                on => Confirm(on, T("Quality Plus"), () => Answer(on), Show, null)))
            .Note(T("Quality Plus changes how a career plays. Choose the parts you want on their own pages."))
            .Note(T("Each career asks you once whether to use it."));
        var contracts = Switch(menu.SubPage(T("QP Contracts")), T("QP Contracts"), _contracts)
            .Note(T("Contract talks with a player open on their own page, with the parts you switch on here. Quality Plus has to be on too."))
            .Header(T("Terms"));
        foreach (var term in PlusTerms.All) contracts.Toggle(term.Name, term.Switch, term.Help);
        contracts.Toggle(PlusClauses.Name, PlusClauses.Switch, PlusClauses.Help)
            .Toggle(PlusLoans.Name, PlusLoans.Switch, PlusLoans.Help)
            .Toggle(PlusPlaces.Name, PlusPlaces.Switch, PlusPlaces.Help)
            .Toggle(CoreReminder.Name, CoreReminder.Switch, CoreReminder.Help)
            .Header(T("Who joins you"))
            .Toggle(PlusStars.Name, PlusStars.Switch, PlusStars.Help)
            .Toggle(CoreBuyouts.Name, CoreBuyouts.Switch, CoreBuyouts.Help)
            .Toggle(PaymentPlans.Name, () => PaymentPlans.Switch.Value,
                on => Confirm(on, T(PaymentPlans.Name), () => PaymentPlans.Switch.Value = on, () => ModMenu.Open(contracts), PaymentPlans.Switch, answers: false), PaymentPlans.Help)
            .Resets(PaymentPlans.Switch)
            .Note(T("A part you switch off rests, and the game's contracts and wages go on. Bonuses already offered or agreed are still paid, and agreed options to buy go on."));

        PersonSettings.Load(file, menu, _enabled);
        var worldCup = Switch(menu.SubPage(T("QP World Cup")), T("Counter-Strike World Cup"), WorldCup.Enabled)
            .Note(T("National teams play every other January. Your club keeps its players."));
        worldCup.Toggle(T("Nations Masters"), () => WorldCup.Masters.Value,
                on => Confirm(on, T("Nations Masters"), () => WorldCup.Masters.Value = on, () => ModMenu.Open(worldCup), WorldCup.Masters, answers: false),
                T("Every year, the eight best countries of the ranking play three days in late November or early December. Needs the World Cup on."))
            .Resets(WorldCup.Masters)
            .Toggle(T("Skips don't stop for my national matches"), WorldCup.Skip, T("Only about skipping days. With this on, a skip goes past your national team's match days and calculates those matches with your game plan. Continue always stops for them. Counts for the World Cup and the Nations Masters."));
        PlusContracts.Attach();
        PlusTerms.Attach();
        PlusPlaces.Attach();
        PersonCharacter.AfterPlaces();
        PlusStars.Attach();
        PlusClauses.Attach();
        PlusLoans.Attach();
        CoreBuyouts.Attach();
        PaymentPlans.Attach();
        CoreReminder.Attach();
        _ = new ContractPage();
        AgreedPage.Attach(file);
        ContractTerms.Attach(file);
        CorePage.Attach(file);
        CupPage.Attach();
        _enabled.SettingChanged += (_, _) =>
        {
            Refresh();
            PartsChanged();
            Ask(); // For a mode or Undo. A click in the settings has given the answer already.
        };
        _contracts.SettingChanged += (_, _) =>
        {
            Refresh();
            PartsChanged();
        };
        GameEvents.CareerOpened += () =>
        {
            if (_asking) ModMenu.Close();
            _waits = false; // What waited for Home went with the career before.
            Refresh();
            Ask();
        };
        DayAdvance.Before(Plugin.Id, day => { if (_asking && ModMenu.IsOpen) day.Stop(); });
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
            .Resets(setting).ConfirmReset(reset =>
            {
                // Reset can turn off Payment plans even if QP Contracts is already off, here or everywhere. Ask only once for the whole page.
                if (setting == _contracts && !(IsOnHere && setting.Value) && PaymentPlans.Switch.Value)
                    Confirm(false, T(PaymentPlans.Name), reset, () => ModMenu.Open(page), PaymentPlans.Switch);
                else Change(false, reset);
            })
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
        WorldCup.Refresh();
        if (_failed) PaymentPlans.EndBid(); // Its plan may not be in the file, and then nothing would know of it after a restart.
        GameParts.Refresh();
        Messages.Show(Unavailable, 15f, null, null, true);
    }

    private static void Refresh()
    {
        WorldCup.Refresh();
        if (!IsOnHere || !_contracts.Value) PlusContracts.RestBids();
        PlusContracts.Rest();
        if (!_enabled.Value || _unavailable) return;
        if (!GameEvents.CanTrackContracts) { Stop(); return; }
        if (!IsOnHere) return;
        if (_contracts.Value)
        {
            PlusContracts.Open();
            if (!PlusClauses.IsOn) PlusContracts.RestBids();
        }
        PersonCharacter.CloseOutdated(); // It can put release clauses back, so the contracts come first.
    }

    // The question for each career

    private static bool Personality => PersonCharacter.HooksAttached && PersonCharacter.Enabled.Value;

    private static bool NeedsAnswer => _enabled.Value && (_contracts.Value || Personality || WorldCup.Enabled.Value) && !_unavailable
        && GameEvents.IsCareerOpen && PlusCareer.Answer == null;

    private static void Ask()
    {
        if (_waits || !NeedsAnswer) return;
        _waits = true;
        GamePages.WhenFree("home", () =>
        {
            _waits = false;
            if (GlobalValues.IsTutorial) Ask(); // Looks again until it is over.
            else if (NeedsAnswer) ShowQuestion(_contracts.Value, Personality, PlusCareer.IsCopy,
                _contracts.Value ? PlusContracts.Count : 0, _contracts.Value ? PlusContracts.Options : 0, _contracts.Value ? PaymentPlans.OwedNow() : 0L,
                Personality && PersonCharacter.IsKept, Answer);
        });
    }

    /// <summary>Closed without one of its buttons, it is no answer. It comes back the next time the career is opened.</summary>
    /// <param name="owed">What is still owed on payment plans that run.</param>
    private static void ShowQuestion(bool contracts, bool personality, bool copy, int count, int options, long owed, bool characters, Action<bool> answer)
    {
        var parts = string.Join(", ", new[] { (On: contracts, Name: T("QP Contracts")), (On: personality, Name: T("QP Personality")),
            (On: WorldCup.Enabled.Value, Name: T("Counter-Strike World Cup")), (On: WorldCup.Enabled.Value && WorldCup.Masters.Value, Name: T("Nations Masters")) }
            .Where(p => p.On).Select(p => p.Name));
        var resting = count > 0 || owed > 0 || characters;
        var window = ModMenu.Window(Plugin.Id, T("Quality Plus")).Choices(!resting ? 330f : owed > 0 ? 580f : 540f)
            .Picture(typeof(Plugin).Assembly, Logo, resting ? 48f : 30f)
            .Header(T("Use Quality Plus in this career?"))
            .Note(T($"It changes how a career plays. On in your settings: {parts}"));
        if (copy) window.Status(() => T("This save is a copy of a career that uses Quality Plus."));
        if (resting) window.Note(T("This career already has something from Quality Plus. If you choose \"Not here\":"));
        if (count > 0) AddResting(window, count, options);
        if (owed > 0) window.Note(T($"{Deal.Money(owed)} is still owed for payment plans. Payments wait."));
        if (characters) window.Note(PersonSettings.Notice(false));
        ModMenu.Open(window.Note(T("Your answer counts only for this career. You can change it in the settings under Quality Plus."))
            .OnClosed(() => _asking = false)
            .WindowAction(T("Use it here"), () => Choose(true), () => true).LastButton(T("Not here"), () => Choose(false)));
        _asking = true;

        void Choose(bool yes)
        {
            ModMenu.Close();
            answer(yes);
        }
    }

    private static void Answer(bool yes)
    {
        if (PlusCareer.Answer == yes) return;
        if (!yes && PlusCareer.Answer == null && _contracts.Value && Available) PlusContracts.RestBids(fromFile: true);
        PlusCareer.Give(yes);
        PersonCharacter.Refresh();
        Refresh();
        GamePages.Refresh();
        GameParts.Refresh();
        EmailCards.Refresh(); // What the letters of players ask rests with a no and is back with a yes.
        PartsChanged();
    }

    /// <summary>After QP Contracts starts or stops in the open career.</summary>
    private static void PartsChanged()
    {
        PlusPlaces.RedrawCards();
        CoreReminder.Check();
    }

    /// <summary>A mode or Undo carries only the main switch. It never answers for the open career.</summary>
    internal static void ConfirmMode(bool on, Action apply, Action back)
    {
        if (_enabled.Value == on) { apply(); return; }
        Confirm(on, T("Quality Plus"), apply, back, _enabled, answers: false);
    }

    private static void AddResting(MenuPage window, int count, int options)
    {
        window.Note(T(count, "1 contract with terms will rest.", $"{count} contracts with terms will rest."))
            .Note(T("Wages, lengths, fees paid and confirmed moves stay as agreed."));
        if (options > 0)
            window.Note(T(options, "1 loan has an option to buy. It is over if the loan ends while this is off, or if its fee isn't paid within 2 days of the loan's first day.", $"{options} loans have an option to buy. An option is over if the loan ends while this is off, or if its fee isn't paid within 2 days of the loan's first day."));
    }

    /// <param name="setting">The switch that changes, or null for the answer of the open career.</param>
    /// <param name="answers">Whether switching on is also the yes for the open career.</param>
    private static void Confirm(bool on, string name, Action apply, Action back, ConfigEntry<bool>? setting, bool answers = true)
    {
        // A part works while its own switch and Quality Plus are both on and this career has a yes. Only a part that starts or stops with this click is
        // worth a warning.
        var yes = setting == null || on && answers ? on : PlusCareer.Answer == true;
        bool After(ConfigEntry<bool> one) => one == setting ? on : one.Value;
        bool Changes(ConfigEntry<bool> part) => (IsOnHere && part.Value) != (yes && After(_enabled) && After(part));

        var (contracts, person) = (Changes(_contracts), PersonCharacter.HooksAttached && Changes(PersonCharacter.Enabled));
        // What is owed on payment plans, if this click stops the payments. Payment plans itself says it too: no new ones, and a bid for a core is stuck.
        var plans = GameEvents.IsCareerOpen && !on && (contracts || setting == PaymentPlans.Switch && setting.Value) ? PaymentPlans.SwitchOff(setting) : null;
        var cup = Changes(WorldCup.Enabled);
        var masters = !on && setting == WorldCup.Masters && WorldCup.Current is { IsMasters: true };
        if (!GameEvents.IsCareerOpen || !contracts && !person && !cup && !masters && plans == null) { apply(); return; }
        var window = ModMenu.Window(Plugin.Id, name).Choices(plans == null ? 380f : 600f);
        if (contracts && on) window.Note(T("From today, new contracts can have extra terms. Contracts you already have stay as they are."))
            .Note(T("Choose the terms you want to offer on the page QP Contracts."));
        else if (contracts) AddResting(window, PlusContracts.Count, PlusContracts.Options);
        if (plans != null) window.Note(plans);
        if (person) window.Note(PersonSettings.Notice(on));
        if (cup) window.Note(on ? T("The World Cup runs every other January. Your club keeps its players.") : T("The World Cup will rest in this career."));
        if (masters) window.Note(T("This year's Nations Masters will rest. If it is still off when the squads lock or after the last day, it is cancelled. A national job and results are lost then."));
        var closed = false;
        ModMenu.Open(window.OnClosed(() => closed = true).WindowAction(on ? T("Switch on") : T("Switch off"), () =>
        {
            if (on && answers) Answer(true);
            apply();
            if (!closed) back();
        }, () => true).LastButton(T("Cancel"), back));
    }
}
