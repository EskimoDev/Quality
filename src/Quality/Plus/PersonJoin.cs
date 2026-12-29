using System;
using System.Collections.Generic;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;
using static Quality.TrainingPage;

namespace Quality;

internal static partial class PlusCharacter
{
    internal static PlusContracts.Terms? ForJoining(DataPlayer player, ContractOffer offer)
    {
        var terms = PlusContracts.OpenTerms(offer);
        return terms == null ? null : Price(player, terms, offer.DurationMonth)?.Terms ?? terms;
    }

    internal sealed record Ways(bool Clause, bool Start, bool Full, DataPlayer? Mate, bool Promised, bool Either, bool Wait);

    internal static Ways? ToJoin(DataPlayer player, bool academy)
    {
        if (!PersonCharacter.Has(player.Id) || !PlusStars.IsAsked(player, TypeContract.FULLTIME)
            || PlayerPersonalWillingnessCalculator.IsFreeAgent(player) || Standing(player) is not { } star || star.Share >= star.Bar
            || star.Share >= Needed(star.Normal, 0, false, false, false, PersonCharacter.JoinCut(player))) return null;
        var aim = AimOf(player);
        var clause = aim <= 0 && PlusClauses.IsOn && player.TransferCost > 0;
        var start = aim >= 0 && !academy && PlusPlaces.IsOn && MayPromiseStarter(PlusContracts.Starters(player.Id));
        var mate = aim < 0 && PlusPlaces.IsOn ? Mate(player, promisedOnly: false) : null;
        var promised = mate != null && PlusContracts.For(mate)?.Promise.Place == PlusPlace.Starter;
        if (mate != null && !promised && !MayPromiseStarter(PlusContracts.Starters(mate.Id))) mate = null;
        bool Enough(bool low, bool together) => star.Share >= Needed(star.Normal, aim, low, start, together);
        if (!Negotiations.CanAddTerms || !Enough(clause, mate != null))
            return new(false, false, false, null, false, false, star.Share >= star.Normal * PlusNumbers.UnhappyFactor);
        var either = clause && mate != null && Enough(true, false) && Enough(false, true);
        return new(clause, start, aim > 0, mate, promised, either, false);
    }
}

internal static class PersonJoin
{
    internal static bool Draw(RectTransform into, DataPlayer player, float y, float width, bool academy, PlusCharacter.Quote? quote = null)
    {
        if (PlusCharacter.ToJoin(player, academy) is not { } route) return false;
        var terms = quote?.Terms;
        var club = GlobalValues.DataTeam;
        var rows = new List<(string Name, string Value)>();
        var needed = 0;
        var met = 0;
        var limit = (int)Math.Min(int.MaxValue, player.TransferCost * PlusNumbers.LowValue);
        if (route.Clause) Need(T($"Release clause up to ${limit:N0}"), terms?.Clause.Amount is > 0 and var price && price <= limit);
        if (route.Mate is { } mate) Need(T($"{mate.Nick} as a starter"), route.Promised, true);
        if (route.Start) Need(T("A promised starting place"), terms?.Promise.Place == PlusPlace.Starter);
        if (route.Full)
        {
            var wage = terms?.Reference ?? player.ComputeWage(club.Id, true);
            rows.Add((T("The full wage"), Deal.Money(wage)));
            if (terms != null && PlusCharacter.HasReduction(terms)) met = 0;
            rows.Add((T("Release clause"), T("changes nothing")));
        }
        else if (needed == 0)
        {
            rows.Add((T("No terms are enough today"), T($"{club.ERS:N0} and {DataTeams.Get(player.TeamId).ERS:N0} points")));
            if (route.Wait) rows.Add((T("Ask again"), T("last 6 contract months")));
        }
        else if (terms != null && met == needed && route.Clause)
            rows.Add((T("Wage with this clause"), Deal.Money(quote!.Value.Wage)));
        else rows.Add((T("More wage"), T("changes nothing")));

        var note = needed == 0 ? "" : route.Either ? T("either") : needed == 2 ? met == 2 ? T("both met") : T("both needed")
            : met == 1 ? T("offered") : T("needed");
        Title(into, T($"To join {club.Name}"), 0f, y, width, note);
        y += 39f;
        var height = Math.Min(36f, (950f - y) / rows.Count);
        foreach (var (name, value) in rows)
        {
            OneLine(into, name, 15f, Muted, 0f, y, width - 280f, height, least: Least);
            DealSides.Short(into, value, 16f, White, width - 280f, y, 280f, height, true, TextAlignmentOptions.MidlineRight);
            Fill(into, Line, 0f, y + height - 1f, width, 1f);
            y += height;
        }
        return true;

        void Need(string label, bool offered, bool teammate = false)
        {
            needed++;
            if (offered) met++;
            rows.Add((label, offered ? teammate ? T("promised") : T("offered") : T("not offered")));
        }
    }
}
