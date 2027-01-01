using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using QualityLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

/// <summary>
/// Promised places. The main team's maps are counted as they are played, each Monday looks at the last 8 weeks, and a promise that isn't kept leads
/// to a warning and, four weeks later, to its consequences. With the switch off all of it rests.
/// </summary>
internal static class PlusPlaces
{
    internal static readonly string Name = Mark("Promised places");
    internal static readonly string Help = Mark("Each new contract promises a place in the team. A better place than the player expects lowers the asked wage, a worse one raises it. Quality counts the maps they play, and they warn you before a promise is broken.");
    private const string Card = "promise", WayOutId = "way-out";
    internal const string BrokenId = "promise-broken";
    private static ConfigEntry<bool> _switch = null!;
    private static readonly List<DataPlayer> New = new(); // Warned since the last look, for the skip.

    internal static ConfigEntry<bool> Switch => _switch;
    internal static bool IsOn => _switch.Value;
    private static DateTime Today => LoanWatch.DateOf(GlobalValues.CurrentDate);

    internal static void Load(ConfigFile file) =>
        _switch = file.Bind("Quality Plus", "PromisedPlaces", false, "Promise players a place in the team with each new contract.");

    internal static void Attach()
    {
        GameEvents.MatchFinished += match =>
        {
            if (IsOn) PlusContracts.Run(() => Count(match));
        };
        GameEvents.CareerOpened += New.Clear;
        _switch.SettingChanged += (_, _) => PlusContracts.Run(() => PlusContracts.CountedTo = default); // The next day starts a new count.
        _switch.SettingChanged += (_, _) => RedrawCards();
        try
        {
            new Harmony($"{Plugin.Id}.places").Patch(AccessTools.Method(typeof(PlayerSquadCard), nameof(PlayerSquadCard.Init)),
                postfix: new HarmonyMethod(typeof(PlusPlaces), nameof(CardDrawn)));
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not put promised places on the Squad page: {e}"); }
        DayAdvance.After(Plugin.Id, () => PlusContracts.Run(DayDone));
        DayAdvance.Before(Plugin.Id, StopSkip);
        EmailCards.Register(Plugin.Id, Card, DrawCard);
    }

    internal static string NameOf(PlusPlace place) => place switch
    {
        PlusPlace.Starter => T("Starter"),
        PlusPlace.Rotation => T("Rotation"),
        PlusPlace.Academy => T("Academy"),
        _ => T("No promise"),
    };

    /// <summary>The percent of the maps a promise is about. 0 for none.</summary>
    internal static int ShareOf(PlusPlace place) => place switch { PlusPlace.Starter => PlusNumbers.StarterMaps, PlusPlace.Rotation => PlusNumbers.RotationMaps, _ => 0 };

    /// <summary>What a place in an offer is worth to this player.</summary>
    internal static PlusContracts.Promise Offer(DataPlayer player, PlusPlace place)
    {
        var expected = PersonCharacter.IsLeading(player.Id) ? place : PlusCharacter.Expects(player);
        return new(place, expected, PlusCharacter.LessFor(place, expected));
    }

    internal static bool Refuses(ContractOffer offer) =>
        IsOn && PlusContracts.OpenTerms(offer) is { } terms && PlusCharacter.Refuses(terms.Promise.Place, terms.Promise.Expected);

    // The mark on the cards of the Squad page

    /// <summary>The name of the mark on a card. QualityLib's copies of a card leave it out by this name.</summary>
    private const string CardMark = "Quality card mark";

    /// <summary>The game draws a card again when a switch changes what its mark says.</summary>
    internal static void RedrawCards()
    {
        try
        {
            if (MainWindows._instance?._currentWindow?.TryCast<SquadWindow>() is { } squad) squad.Renew();
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not draw the Squad page again: {e}"); }
    }

    /// <summary>Cards are used again for other players, so each time the old mark goes first.</summary>
    private static void CardDrawn(PlayerSquadCard __instance, DataPlayer? player)
    {
        try
        {
            var content = __instance._content.transform;
            if (content.Find(CardMark) is { } old && old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            if (player == null || MarkOf(player) is not { } promised) return;

            // The first line stands level with the role words, inside the card's frame. The maps come below the role words, beside the flag.
            const float width = 130f, line = 17f, right = 20f, top = 32f;
            var mark = Fill(content, Color.clear, 0f, 0f, width, 2f * line).Rect;
            mark.name = CardMark;
            mark.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            (mark.anchorMin, mark.anchorMax, mark.pivot) = (Vector2.one, Vector2.one, Vector2.one);
            mark.anchoredPosition = new Vector2(-right, -top);

            OneLine(mark, promised.Place.ToUpper(), 13f, White, 0f, 0f, width, line, TextAlignmentOptions.MidlineRight, bold: true);
            OneLine(mark, promised.Maps, 13f, promised.Ink, 0f, line, width, line, TextAlignmentOptions.MidlineRight);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not mark a promised place: {e}"); }
    }

    /// <summary>What a card on Squad says about the place this player of the club was promised, or null without one.</summary>
    internal static (string Place, string Maps, string Brief, Color Ink)? MarkOf(DataPlayer player)
    {
        if (PromisedTo(player) is not { } place) return null;
        var maps = MapsOf(player);
        var missing = MapsFor(place, maps.Of) - maps.Played;
        var (words, color) = maps.Of == 0 ? (T("no maps yet"), Muted)
            : missing > 0 ? (T($"{maps.Played} of {maps.Of}, {missing} short"), Mid)
            : (T($"{maps.Played} of {maps.Of} maps"), Good);
        return (NameOf(place), words, maps.Of == 0 ? words : T($"{maps.Played} of {maps.Of}"), color);
    }

    /// <summary>The place a player of the club was promised maps with, or null without one.</summary>
    private static PlusPlace? PromisedTo(DataPlayer player) =>
        IsOn && PlusContracts.IsActive && DataTeam.IsOwnedByUser(player.TeamId ?? "") && PlusContracts.For(player) is { } terms && ShareOf(terms.Promise.Place) > 0 ? terms.Promise.Place : null;

    /// <summary>The maps of a promise that isn't kept as things stand, or null. With too few maps nothing is judged.</summary>
    internal static (int Played, int Needed, int Of)? ShortOf(DataPlayer player)
    {
        if (PromisedTo(player) is not { } place) return null;
        var maps = MapsOf(player);
        var needed = MapsFor(place, maps.Of);
        return maps.Of >= PlusNumbers.FewestMaps && maps.Played < needed ? (maps.Played, needed, maps.Of) : null;
    }

    // Counting

    /// <summary>Not a scrim, and no walkover without maps. Qualifiers count.</summary>
    private static void Count(DataMatch match)
    {
        if (!PersonCharacter.Official(match) || PlusContracts.Matches.Exists(m => m.Id == match.Id)) return;
        var players = PlusContracts.InUse(LoanWatch.DateOf(match.Date))
            .Where(p => ShareOf(p.Terms.Promise.Place) > 0 && PlusContracts.For(p.Person) == p.Terms)
            .Select(p => p.Person);
        if (PersonCharacter.CountMatch(match, players) is { } counted) PlusContracts.Matches.Add(counted);
    }

    /// <summary>The maps someone could have played in the last 8 weeks, and those they did.</summary>
    internal static (int Played, int Of) MapsOf(DataUser person)
    {
        var maps = (Played: 0, Of: 0);
        PlusContracts.Run(() =>
        {
            foreach (var match in PlusContracts.Matches)
                if (match.Day > Today.AddDays(-PlusNumbers.CountedDays) && match.Played.TryGetValue(person.Id, out var played)) maps = (maps.Played + played, maps.Of + match.Maps);
        });
        return maps;
    }

    /// <summary>How many of these maps a promise is kept with.</summary>
    internal static int MapsFor(PlusPlace place, int of) => (of * ShareOf(place) + 99) / 100;

    /// <summary>The Monday that decides about an open warning, or null without one. With too few maps it moves on, a week at a time.</summary>
    internal static DateTime? WarningEnds(PlusContracts.Terms terms)
    {
        if (!IsOn || terms.Warned is not { } warned) return null;
        var end = warned.AddDays(PlusNumbers.WarnedDays);
        while (end <= Today) end = end.AddDays(7);
        return end;
    }

    private static void DayDone()
    {
        if (!IsOn) return;
        var today = Today;
        var gap = (today - PlusContracts.CountedTo).Days;
        PlusContracts.CountedTo = today;
        // Mods hear of a match one frame late, which can be after this or after a save.
        foreach (var match in MatchStorage.GetByDateRange(new(today.AddDays(-PlusNumbers.LongestGap).Ticks), new(today.AddDays(1).AddTicks(-1).Ticks), null).Snapshot()) Count(match);
        if (gap is < 0 or > PlusNumbers.LongestGap)
        {
            // Nobody counted for a while, so what is there says too little. The matches stay, so that none of them counts tomorrow.
            foreach (var match in PlusContracts.Matches) match.Played.Clear();
            foreach (var (person, terms) in PlusContracts.InUse())
                if (!PersonCharacter.Warned(person.Id)) terms.Warned = null;
            return;
        }

        PlusContracts.Matches.RemoveAll(m => m.Day <= today.AddDays(-PlusNumbers.CountedDays));
        if (today.DayOfWeek != DayOfWeek.Monday) return;
        foreach (var (person, terms) in PlusContracts.InUse())
            if (person.TryCast<DataPlayer>() is { } player) Judge(player, terms, today);
    }

    private static void Judge(DataPlayer player, PlusContracts.Terms terms, DateTime today)
    {
        if (PersonCharacter.Judging(player.Id)) return;
        var maps = MapsOf(player);
        if (ShareOf(terms.Promise.Place) == 0) return;
        if (maps.Of < PlusNumbers.FewestMaps)
        {
            // A warning waits for enough maps, until the first ones after it no longer count.
            if (terms.Warned is { } open && today >= open.AddDays(PlusNumbers.CountedDays)) terms.Warned = null;
            return;
        }
        var isKept = maps.Played >= MapsFor(terms.Promise.Place, maps.Of);
        if (terms.Warned is not { } warned)
        {
            if (isKept) return;
            terms.Warned = today;
            PersonCharacter.Warning(player, terms, maps);
            PlusContracts.Recount(player.Id); // Only what happens from now on can still be changed.
            if (!PersonCharacter.Judging(player.Id)) Warn(player, terms, maps, today.AddDays(PlusNumbers.WarnedDays));
        }
        else if (today >= warned.AddDays(PlusNumbers.WarnedDays))
        {
            terms.Warned = null;
            if (!isKept && !PersonCharacter.Broken(player, terms, maps)) Break(player, terms, maps);
        }
    }

    private static string PlaceInWords(PlusPlace place) => place == PlusPlace.Starter ? T("a place in the starting five") : T("a place in the rotation");

    private static void Warn(DataPlayer player, PlusContracts.Terms terms, (int Played, int Of) maps, DateTime until)
    {
        New.Add(player);
        var place = terms.Promise.Place;
        var body = T($"You promised me {PlaceInWords(place)}. I could have played {maps.Of} maps in the last 8 weeks, and I played {maps.Played}. It should be {ShareOf(place)}%.")
            + "\n\n" + (PlusClauses.Has(terms)
                ? T($"Only maps from today count. If you haven't put it right by {until:d MMMM yyyy}, my release clause falls by a quarter.")
                : T($"I will look at it again on {until:d MMMM yyyy}, and only maps from today on will count. If nothing has changed by then, I will want to leave."));
        if (WayOut(player) is { } way)
            body += "\n\n" + (way.Promise.Place == PlusPlace.Rotation
                ? T($"If you can't keep your word, pay me ${way.Price:N0} and I will settle for the rotation.")
                : T($"If you can't keep your word, pay me ${way.Price:N0} and we forget the promise."));
        EmailCards.Send(Plugin.Id, Card, player.Id, T($"{player.Nick}: you promised me more maps"), $"{body}\n\n{Emails.Link(player)}", EmailAuthorFactory.Create(player));
    }

    internal static int ClauseIfBroken(PlusContracts.Terms terms) => (int)Math.Round(terms.Clause.Amount * (1 - PlusNumbers.BrokenCut));

    private static void Break(DataPlayer player, PlusContracts.Terms terms, (int Played, int Of) maps)
    {
        var place = terms.Promise.Place;
        terms.Promise = new(); // Nothing is left to count.
        if (!PlusContracts.Once(terms, BrokenId)) return;
        player.ApplyMentalShift(-PlusNumbers.BrokenMorale, MentalChangeReason.PromiseFailed);
        var falls = PlusClauses.Has(terms);
        if (falls) terms.Clause = new(ClauseIfBroken(terms));
        var leaves = PlusCharacter.AsksToLeave(falls) && People.AskToLeave(player, PlusNumbers.WishDays, TransferRequestReason.MoraleCollapse);
        var body = T($"You promised me {PlaceInWords(place)}. I played {maps.Played} of {maps.Of} maps since I warned you. You broke your word.");
        if (falls) body += "\n\n" + T($"My release clause is now ${terms.Clause.Amount:N0}.");
        if (leaves) body += "\n\n" + T("I want to leave the club.");
        Emails.Send(T($"{player.Nick}: you broke your promise"), $"{body}\n\n{Emails.Link(player)}", EmailAuthorFactory.Create(player));
    }

    /// <summary>Also runs before Continue, which it never stops: then the player has had time to see the mail.</summary>
    private static void StopSkip(DayAdvancing day)
    {
        var warned = New.ToList();
        New.Clear();
        if (warned.Count == 0 || !IsOn || !Skips.IsSkipping) return;
        day.Stop();
        var names = string.Join(", ", warned.Select(p => LinkFormatter.DisplayName(p)));
        Messages.Show($"{T("Skip stopped")}\n{names}: {T("a promised place is about to be broken. Your inbox has the details.")}", 20f, T("Open page"), () => AgreedPage.Show(warned[0]));
    }

    // The way out

    /// <summary>
    /// The promise a player settles for in place of the one in these terms, and its price: a month's wage, or what the lower place would have cost
    /// for the months left if that is more. Otherwise a promise nobody means to keep would be the cheapest.
    /// </summary>
    internal static (PlusContracts.Promise Promise, int Price) WayOut(PlusContracts.Terms terms, int wage, int months)
    {
        var (place, expected) = (PlusCharacter.WayOut(terms.Promise.Place), terms.Promise.Expected);
        var lower = terms.Copy();
        lower.Promise = new(place, expected, PlusCharacter.LessFor(place, expected));
        var less = PlusTerms.Less(terms);
        var saved = wage / (1d - less) * (less - PlusTerms.Less(lower)) * months;
        return (lower.Promise, (int)Math.Min(int.MaxValue, Math.Max((double)wage * PlusNumbers.WayOutWages, Math.Round(saved))));
    }

    /// <summary>The same for a player now, or null while there is nothing to settle.</summary>
    internal static (PlusContracts.Promise Promise, int Price)? WayOut(DataPlayer player) =>
        IsOn && PlusContracts.For(player) is { Warned: not null } terms && !PlusContracts.Has(terms, WayOutId)
            ? WayOut(terms, player.Salary, Math.Max(0, ContractHelper.GetContractMonthsRemaining(player))) : null;

    private static void DrawCard(Panel panel, EmailCard card)
    {
        if (DataPlayers.Get(card.Data) is not { } player || WayOut(player) is not { } way) return;
        panel.Note(way.Promise.Place == PlusPlace.None ? T($"End the promise for ${way.Price:N0}") : T($"Agree on the rotation for ${way.Price:N0}"));
        panel.Button(T("Settle it"), () => AskToSettle(player));
    }

    internal static bool CanSettle(DataPlayer player) => WayOut(player) != null;

    /// <param name="after">Runs once it is paid.</param>
    internal static void AskToSettle(DataPlayer player, Action? after = null)
    {
        if (WayOut(player) is not { } way) return;
        var price = way.Price;
        var window = ModMenu.Window(Plugin.Id, T("Promised place")).Choices(380f)
            .Note(way.Promise.Place == PlusPlace.None ? T($"{player.Nick} gives up the promise.") : T($"{player.Nick} settles for the rotation, {PlusNumbers.RotationMaps}% of the maps."))
            .Note(T($"You pay ${price:N0} from the operating budget. This works once per contract."))
            .Note(T("That is one month's wage, or what the lower place would have cost for the months left if that is more."));
        ModMenu.Open(window.WindowAction(T("Pay"), () =>
        {
            ModMenu.Close();
            Settle(player);
            EmailCards.Refresh();
            after?.Invoke();
        }, () => DataFinances.Club.OperationalBudget >= price)
            .Status(() => DataFinances.Club.OperationalBudget >= price ? "" : T("The operating budget can't pay this.")).LastButton(T("Cancel"), () => ModMenu.Close()));
    }

    private static void Settle(DataPlayer player) => PlusContracts.Run(() =>
    {
        if (WayOut(player) is not { } way || DataFinances.Club.OperationalBudget < way.Price || PlusContracts.For(player) is not { } terms) return;
        PlusContracts.TryPay(terms, WayOutId, tag => PlusTerms.Book(way.Price, T($"Promised place settled with {player.Nick}"), tag));
        // Also if the game's books already had the payment, and only our note of it was lost.
        if (!PlusContracts.Has(terms, WayOutId)) return;
        (terms.Promise, terms.Warned) = (way.Promise, null);
        PersonCharacter.Lowered(player.Id, way.Price);
        PlusContracts.Recount(player.Id);
    });
}
