using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using QualityLib;
using TMPro;

namespace Quality;

/// <summary>The agreed terms beside the game's Contract box on the Contract tab of a player's page. Drawing it changes nothing.</summary>
internal static class ContractTerms
{
    private const float Wide = 440f, BoxHigh = 225f, HeadingHigh = 32f;

    private static DateTime Today => LoanWatch.DateOf(GlobalValues.CurrentDate);
    // As the game writes them in its Contract box, right beside.
    private static string Day(DateTime day) => day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    internal static void Attach(ConfigFile file)
    {
        GameParts.Fill(Plugin.Id, GamePart.PlayerContractBeside, () => PlusContracts.IsActive, Draw);
        file.SettingChanged += (_, changed) => { if (changed.ChangedSetting.Definition.Section == "Quality Plus") GameParts.Refresh(); };
    }

    private static void Draw(FilledPart part, Panel panel)
    {
        if (part.Player is not { Retired: false } player || string.IsNullOrEmpty(player.TeamId)) return;
        var rows = new List<ContractLine>();
        var (empty, hint, button) = ("", "", false);
        if (PlusContracts.Resting(player) != null) empty = T("Terms rest during the loan");
        else if (DataTeam.IsOwnedByUser(player.TeamId))
        {
            rows = Rows(player);
            if (rows.Count == 0)
            {
                empty = T("No extra terms");
                if (!ContractEngine.IsOnLoan(player) && (PlusTerms.HasSigning || PlusTerms.HasTitle || PlusPlaces.IsOn || PlusClauses.IsOn))
                    hint = T("Add them in a new contract offer");
            }
            button = AgreedPage.HasSomething(player);
        }
        else
        {
            if (PlusClauses.Price(player) is not { } price) return;
            rows.Add(new(ContractIcon.Document, T("Release clause"), Deal.Money(price)));
            if (PlusContracts.For(player)?.UsableFrom is { } from && from > Today) rows.Add(new(ContractIcon.Calendar, T("Usable from"), Day(from)));
        }

        panel.Box(part.Height, area =>
        {
            var room = Wide;
            if (button)
            {
                var all = NativeUi.Button(area, T("All terms"), () => AgreedPage.Show(player), ButtonColor.Cyan);
                var wide = all.Rect.sizeDelta.x - (all.IsNative ? 16f : 0f); // Its glow lies outside.
                all.Place(Wide - wide, 0f, wide, HeadingHigh);
                // Like Offer and Fire below, which aren't in capitals.
                foreach (var words in all.Rect.GetComponentsInChildren<TMP_Text>(true)) words.fontStyle &= ~FontStyles.UpperCase;
                room -= wide + 8f;
            }
            NativeUi.Heading(area, T("Agreed terms")).Place(0f, 0f, room, HeadingHigh);
            NativeUi.ContractBox(area, rows, empty, hint).Place(0f, part.Height - BoxHigh);
        });
    }

    /// <summary>What one of your own players has, the most pressing first. The box shows the first five.</summary>
    private static List<ContractLine> Rows(DataPlayer player)
    {
        var rows = new List<ContractLine>();
        var terms = PlusContracts.For(player) ?? new();
        var place = terms.Promise.Place;
        var plans = AgreedPage.Running().FindAll(plan => AgreedPage.ForPlayer(plan, player.Id));
        if (place != PlusPlace.None)
        {
            Add(ContractIcon.Document, T("Promised place"), Resting(PlusPlaces.NameOf(place), !PlusPlaces.IsOn));
            if (PlusPlaces.IsOn && PlusPlaces.ShareOf(place) > 0)
            {
                var maps = PlusPlaces.MapsOf(player);
                Add(ContractIcon.Calendar, T("Maps, last 8 weeks"), T($"{maps.Played} of {maps.Of} maps"), terms.Warned != null);
            }
        }

        if (PlusPlaces.WarningEnds(terms) is { } end) Add(ContractIcon.Calendar, T("Decision on"), Day(end), true);
        if (PlusClauses.BidFor(player) is { } bid) Add(ContractIcon.Envelope, T("Clause met, decide by"), Day(bid.Until), true);
        foreach (var plan in plans)
            if (plan.Late.Count > 0) rows.Add(new(ContractIcon.Coins, T("Late payment"), Deal.Money(PlanRules.Owed(plan) - plan.Left), TrainingPage.Bad));

        if (terms.Clause.Amount > 0) Add(ContractIcon.Document, T("Release clause"), Resting(Deal.Money(terms.Clause.Amount), !PlusClauses.IsOn));
        if (terms.Title.Amount > 0) Add(ContractIcon.Coins, T("Title bonus, tier 1 win"), Deal.Money(terms.Title.Amount));
        foreach (var plan in plans)
        {
            // A core's plan has one sum for all of its players.
            if (plan.Left > 0) Add(ContractIcon.Coins, plan.IsCore ? T("Core payment plan") : T("Payment plan"), T($"{Deal.Money(plan.Monthly)} a month"));
            Add(ContractIcon.Coins, T("Still owed"), Deal.Money(PlanRules.Owed(plan)));
        }
        if (terms.Option.Agreed) Add(ContractIcon.Document, T("Option to buy"), Deal.Money(terms.Option.Price));
        if (terms.Signing.Amount > 0) Add(ContractIcon.Coins, PlusTerms.IsSigningPaid(terms) ? T("Signing bonus, paid") : T("Signing bonus"), Deal.Money(terms.Signing.Amount));

        if (AgreedPage.CoreOf(player.Id) is { Bought: { } bought } core)
        {
            Add(ContractIcon.Calendar, T("Can't be sold until"), Day(bought.AddDays(CoreNumbers.KeptDays)));
            Add(ContractIcon.Envelope, T("Came in a core from"), DataTeams.Get(core.Seller)?.Name ?? T("Former club"));
        }
        return rows;

        void Add(ContractIcon icon, string label, string value, bool warns = false) => rows.Add(new(icon, label, value, warns ? TrainingPage.Mid : null));
        static string Resting(string value, bool rests) => rests ? string.Join(", ", value, T("resting")) : value;
    }
}
