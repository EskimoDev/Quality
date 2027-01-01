#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityLib.TestTools;

internal static class RosterSaleTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        Tests.Register("roster sale: price limits", Mod, Price);
        Tests.Register("roster sale: who may be sold", Mod, Sold);
        Tests.Register("roster sale: who says no", Mod, Answers);
        Tests.Register("roster sale: which clubs fit", Mod, Clubs);
        Tests.Register("roster sale: reading a file", Mod, File);
        Tests.Register("roster sale: switch off while a letter is open", Mod, SwitchOff, true);
        Tests.Register("roster sale: a letter falls through", Mod, Falls, true);
        Tests.Register("roster sale: until is not an answer", Mod, Until, true);
        Tests.Register("roster sale: the letter's buttons", Mod, Buttons, true);
        Tests.Register("roster sale: main team after save and load", Mod, () => Sale(false, false), true);
        Tests.Register("roster sale: academy after save and load", Mod, () => Sale(true, false), true);
        Tests.Register("roster sale: academy, saved and loaded before the answer, the move and after it", Mod, AcademyLoaded, true);
        Tests.Register("roster sale: moved while the file was left behind", Mod, Behind, true);
        Tests.Register("roster sale: a sale that was never written down", Mod, Lost, true);
        Tests.Register("roster sale: one player three times is no roster", Mod, Thrice, true);
        Tests.Register("roster sale: one player can't sign", Mod, () => CantSign(null), true);
        Tests.Register("roster sale: only two can sign", Mod, () => CantSign(2), true);
        Tests.Register("roster sale: nobody can sign", Mod, () => CantSign(0), true);
        Tests.Register("roster sale: the fee can't be booked", Mod, NoBooking, true);
        Tests.Register("roster sale: no club agrees to an option to buy someone you sold", Mod, NoOption, true);
        Tests.Register("roster sale: an option to buy someone you sold can't be used", Mod, UnusedOption, true);
        Tests.Register("roster sale: with contracts and personality", Mod, () => Sale(false, true), true);
        Tests.Register("roster sale: the three replies", Mod, Replies);
        Tests.Register("roster sale: keeping players on the page", Mod, Keeping, true);
        Tests.Register("roster sale: halfway is the price paid, once", Mod, () => Asked("half"), true);
        Tests.Register("roster sale: a higher price is the price paid, once", Mod, () => Asked("yes"), true);
        Tests.Register("roster sale: the buyer walks away", Mod, WalksAway, true);
        Tests.Register("roster sale: reading your own offer", Mod, OwnOfferFile);
        Tests.Register("roster sale: a club answers your own offer", Mod, OwnOffer, true);
        Tests.Register("roster sale: your own offer, day by day", Mod, DayByDay, true);
        Tests.Register("roster sale: nobody wants the roster", Mod, NobodyWants, true);
        Tests.Register("roster sale: the button to offer the roster", Mod, OfferButton, true);
        Tests.Register("roster sale: waits while the academy is in a tournament", Mod, () => Waits(true, false), true);
        Tests.Register("roster sale: waits while the buyer is in a tournament", Mod, () => Waits(false, false), true);
        Tests.Register("roster sale: a player leaves while it waits", Mod, () => Waits(true, true), true);
        Tests.Register("roster sale: main team with a player due back from a loan", Mod, () => Room(false, true), true);
        Tests.Register("roster sale: main team with an agreed signing", Mod, () => Room(false, false), true);
        Tests.Register("roster sale: academy with a player due back from a loan", Mod, () => Room(true, true), true);
        Tests.Register("roster sale: academy with an agreed signing", Mod, () => Room(true, false), true);
    }

    internal static string Text(string command) => (string)TrainingPageTests.Ask("RosterSale", "Try", command);

    private static IEnumerable<Wait> Price()
    {
        Tests.Same("850", Text("offer 1000 0.85"), "low factor");
        Tests.Same("1150", Text("offer 1000 1.15"), "high factor");
        Tests.Same("1000", Text("limit 1150 1000"), "budget");
        Tests.Same("0", Text("limit 100 0"), "no budget");
        Tests.Same("0", Text("offer 0 1"), "no value");
        Tests.Check(Text("factor 0.85") == "yes" && Text("factor 1.15") == "yes" && Text("factor 1.30") == "no", "factor");
        Tests.Same("90", Text("chance 1 1 yes yes"), "no raise");
        Tests.Same("50", Text("chance 1.15 1 yes yes"), "halfway up");
        Tests.Same("10", Text("chance 1.30 1 yes yes"), "top");
        Tests.Same("10", Text("chance 1.40 1 yes yes"), "past the top");
        Tests.Same("75", Text("chance 1 1 no yes"), "no captain");
        Tests.Same("65", Text("chance 1 1 no no"), "no captain or best");
        Tests.Same("Very good chance", Text("words 90"), "very good");
        Tests.Same("Good chance", Text("words 50"), "good");
        Tests.Same("Small chance", Text("words 10"), "small");
        yield break;
    }

    private static IEnumerable<Wait> Sold()
    {
        Tests.Check(Text("cansell 179 no no 20 no") == "no", "179 days");
        Tests.Check(Text("cansell 180 no no 20 no") == "yes", "180 days");
        Tests.Check(Text("cansell null no no 20 no") == "yes", "unknown arrival");
        Tests.Same("900", Text("arrived 900"), "only the contract is known");
        Tests.Same("500", Text("arrived 900 900,club,club 700,academy,club 500,other,academy 300,club,other"), "a renewal and a move inside the club");
        Tests.Same("900", Text("arrived 900 900,,academy 700,club, 400,academy,club 300,,academy"), "back after leaving");
        Tests.Check(Text("cansell 180 yes no 20 no") == "no", "loan");
        Tests.Check(Text("cansell 180 no yes 20 no") == "no", "deal");
        Tests.Check(Text("cansell 180 no no 24 yes") == "no", "too old for an academy");
        Tests.Check(Text("cansell 180 no no 23 yes") == "yes", "23");
        Tests.Check(Text("cansell 180 no no 24 no") == "yes", "24 to a main team");
        Tests.Check(Text("enough 2") == "no" && Text("enough 3") == "yes", "three");
        Tests.Same("14", Text("span answer"), "14 days");
        Tests.Same("4", Text("span letter"), "four months");
        Tests.Same("12", Text("span sale"), "12 months");
        Tests.Same("60", Text("span again"), "60 days");
        Tests.Same("3", Text("span week"), "one in three");
        yield break;
    }

    private static IEnumerable<Wait> Answers()
    {
        Tests.Check(Text("yesmain no no") == "yes", "main yes");
        Tests.Check(Text("yesmain yes no") == "no", "promised");
        Tests.Check(Text("yesmain no yes") == "no", "own five");
        Tests.Check(Text("yesacademy 40 70") == "yes", "30 places");
        Tests.Check(Text("yesacademy 41 70") == "no", "29 places");
        Tests.Check(Text("yesacademy 0 100") == "no", "unranked academy buyer");
        yield break;
    }

    private static IEnumerable<Wait> Clubs()
    {
        Tests.Check(Text("mainfits 60 1000 950 90 100") == "yes", "main buyer");
        Tests.Check(Text("mainfits 59 1000 950 90 100") == "no", "place 59");
        Tests.Check(Text("mainfits 60 1051 950 90 100") == "no", "101 points");
        Tests.Check(Text("mainfits 60 1050 950 95 100") == "yes", "100 points and 5 percent");
        Tests.Check(Text("mainfits 60 1000 950 96 100") == "no", "not weaker");
        Tests.Check(Text("weaker 90 0") == "no", "no academy five");
        Tests.Check(Text("academyfits 80 90 90 100") == "yes", "better than you");
        Tests.Check(Text("academyfits 100 50 90 100") == "yes", "top 100");
        Tests.Check(Text("academyfits 101 50 90 100") == "no", "worse and outside 100");
        Tests.Check(Text("academyfits 10 90 100 100") == "no", "academy five not weaker");
        Tests.Check(Text("academyfits 0 200 90 100") == "no", "unranked club");
        Tests.Same("30", Text("placeafter 60 30"), "a better academy");
        Tests.Same("239", Text("placeafter 225 240"), "a worse academy, and the buyer's old place is free");
        Tests.Same("225", Text("placeafter 225 226"), "the next place");
        Tests.Same("30", Text("placeafter 0 30"), "a buyer without a place");
        Tests.Same("60", Text("placeafter 60 0"), "an academy without a place");
        yield break;
    }

    private static IEnumerable<Wait> File()
    {
        Tests.Same("ok;key=none;factor=none;players=-1;done=0;first=none;letter=0;sale=0;again=0;roll=0;back=0;firstback=none",
            Text("file\n1000\n7\n{\"Version\":1,\"World\":7}"), "missing parts");
        Tests.Same("ok;key=a;factor=0;players=0;done=0;first=none;letter=0;sale=0;again=0;roll=0;back=0;firstback=none",
            Text("file\n1000\n7\n{\"Open\":{\"Key\":\"a\",\"Buyer\":\"b\",\"Sent\":10}}"), "missing letter fields");
        Tests.Same("bad 1", Text("file\n1000\n7\n{"), "damaged");
        Tests.Same("bad 2", Text("file\n1000\n7\n{\"Version\":9,\"World\":7}"), "newer");
        Tests.Same("bad 3", Text("file\n1000\n7\n{\"Version\":1,\"World\":4}"), "other career");
        var json = "{\"Version\":1,\"World\":7,\"LastLetter\":40,\"LastSale\":5000,\"Again\":4000,\"RollWeek\":900,"
            + "\"Open\":{\"Key\":\"later\",\"Buyer\":\"c\",\"Sent\":2000,\"Deadline\":2014,\"Factor\":1},"
            + "\"Done\":[{\"Id\":\"old\",\"Day\":20,\"Ids\":[\"p\"],\"Money\":true,\"Points\":true},{\"Id\":\"ahead\",\"Day\":2000,\"Ids\":[\"q\"],\"Money\":true,\"Points\":true}],"
            + "\"BuyBack\":[{\"Id\":\"p\",\"From\":20,\"Until\":4000},{\"Id\":\"q\",\"From\":2000,\"Until\":3000}]}";
        Tests.Same("ok;key=none;factor=none;players=-1;done=1;first=old,yes,yes,1;letter=40;sale=0;again=0;roll=0;back=1;firstback=p,20,4000",
            Text("file\n1000\n7\n" + json), "entries later than today");
        Tests.Same("ok;key=none;factor=none;players=-1;done=1;first=keep,no,no,0;letter=0;sale=0;again=0;roll=0;back=0;firstback=none",
            Text("file\n1000\n7\n{\"Version\":1,\"World\":7,\"Done\":[{\"Id\":\"keep\",\"Day\":20}]}"), "missing ids stay empty");
        const string letter = "letter\n{\"Open\":{\"Key\":\"a\",\"Buyer\":\"b\",\"Sent\":990";
        Tests.Same("1004 no no 0", Text(letter + "}}"), "no deadline");
        Tests.Same("1000 yes yes 996", Text(letter + ",\"Deadline\":1000,\"Answered\":true,\"Accepted\":true,\"AnsweredOn\":995,\"Leave\":996}}"), "a yes");
        Tests.Same("1000 no no 0", Text(letter + ",\"Deadline\":1000,\"Answered\":true,\"Accepted\":true,\"AnsweredOn\":1001,\"Leave\":1002}}"), "a yes later than today");
        Tests.Same("1004 yes yes 996", Text(letter + ",\"Answered\":true,\"Accepted\":true,\"AnsweredOn\":995}}"), "a yes without its day");
        Tests.Same("none", Text(letter + ",\"Answered\":true,\"AnsweredOn\":995}}"), "a no is over");
        Tests.Same("1004 yes yes 1001", Text(letter + ",\"Answered\":true,\"Accepted\":true,\"AnsweredOn\":995,\"Leave\":2000000000}}"), "a day to leave that never comes");
        Tests.Same("bad 1", Text("file\n1000\n7\n{\"Open\":{\"Key\":\"a\",\"Buyer\":\"b\",\"Sent\":990,\"Players\":[{\"Id\":\"p\"},{\"Id\":\"q\"},{\"Id\":\"p\"}]}}"), "one player twice");
        yield break;
    }

    internal static void Ready(bool academy)
    {
        Tests.Check(RosterSaleCommands.Prepare(academy), "no club to prepare");
        Text("reset");
    }

    private static IEnumerable<Wait> SwitchOff()
    {
        using var on = new Hold();
        Ready(false);
        Text("force main");
        Tests.Check(Text("open") == "yes", "no letter");
        var home = Ids();
        Tests.Set(Mod, "SellingTheAcademy", false);
        Tests.Same("no", Text("sync"), "switch off does not write");
        Tests.Check(Text("answer yes") == "no", "switch off does not answer");
        Text("morning");
        Tests.Check(Text("open") == "yes", "letter stays");
        SamePlayers(home);
        Tests.Set(Mod, "SellingTheAcademy", true);
        Text("sync");
        Text("morning");
        Tests.Check(Text("open") == "yes" && Text("accepted") == "no", "still waiting");
        SamePlayers(home);
        yield break;
    }

    private static IEnumerable<Wait> Falls()
    {
        using var on = new Hold();
        Ready(false);
        Text("force main");
        Tests.Check(Text("open") == "yes", "no letter");
        var home = Ids();
        DataTeams.Get(Text("buyer"))._transferBudget = 0;
        Tests.Check(Text("answer yes") == "yes", "answer");
        Text("due");
        Text("morning");
        Tests.Check(Text("open") == "no", "letter ended");
        Tests.Check(Text("closed").Length > 0, "a reason");
        SamePlayers(home);
        yield break;
    }

    private static IEnumerable<Wait> Until()
    {
        using var on = new Hold();
        Ready(false);
        Text("force main");
        Tests.Check(Text("open") == "yes", "no letter");
        var home = Ids();
        Text("leave " + (int.Parse(Text("day")) + 3));
        Text("morning");
        Tests.Check(Text("open") == "yes" && Text("answered") == "no", "until is not an answer");
        SamePlayers(home);
        yield break;
    }

    /// <summary>The buttons are at the end of the letter, which scrolls in a small window.</summary>
    private static IEnumerable<Wait> Buttons()
    {
        using var on = new Hold();
        Ready(false);
        Tests.Check(Text("force main") == "yes", "no letter");
        RosterSaleCommands.OpenLetter();
        yield return Wait.Until(() => Find("Accept roster") != null, "the letter with its buttons", 10f);
        yield return Wait.Pause(1f);
        foreach (var list in BuiltInCommands.Active<ScrollRect>()) list.verticalNormalizedPosition = 0f;
        yield return Wait.Pause(0.5f);
        foreach (var wait in BuiltInCommands.Capture(Path.Combine(BepInEx.Paths.BepInExRootPath, "shot-rs-letter-end.png"))) yield return wait;
        foreach (var name in new[] { "Accept roster", "Decline roster", "Negotiate roster" }) Tests.Check(InView(Find(name)), $"{name} can't be reached");

        Find("Accept roster").onClick.Invoke();
        yield return Wait.Until(() => Find("Accept roster") == null && Find("Decline roster") == null, "the buttons to go", 10f);
        Tests.Check(Text("accepted") == "yes", "the button did not answer");

        static Button Find(string name) => BuiltInCommands.Active<Button>().FirstOrDefault(b => b.name == name);

        static bool InView(Button button)
        {
            var scroll = button == null ? null : button.GetComponentInParent<ScrollRect>();
            if (scroll == null) return false;
            var view = scroll.viewport != null ? scroll.viewport : scroll.GetComponent<RectTransform>();
            var part = button.GetComponent<RectTransform>();
            return view.rect.Contains(view.InverseTransformPoint(part.TransformPoint(part.rect.min)))
                && view.rect.Contains(view.InverseTransformPoint(part.TransformPoint(part.rect.max)));
        }
    }

    private static IEnumerable<Wait> Sale(bool academy, bool parts)
    {
        using var on = new Hold();
        Tests.Set(Mod, "QPContracts", parts);
        Tests.Set(Mod, "QPPersonality", parts);
        Ready(academy);
        Text(academy ? "force academy" : "force main");
        Tests.Check(Text("open") == "yes", "no letter");
        var yes = Text("yesids").Split(',');
        Tests.Check(yes.Length >= 3 && yes[0].Length > 0, "three yes");
        var buyer = Text("buyer");
        var key = Text("key");
        var price = int.Parse(Text("price"));
        Tests.Check(Text("answer yes") == "yes", "command answer");
        Text("due");
        Text("morning");
        Tests.Check(Text("open") == "no", "moved");
        Tests.Check(Text("result") == "ok", "once and the squads");
        var fees = Text("fees").Split(' ');
        Tests.Same(int.Parse(fees[0]) - price, int.Parse(fees[1]), "buyer fee");
        Tests.Same(int.Parse(fees[2]) + price, int.Parse(fees[3]), "academy fee");
        var buyerAfter = DataTeams.Get(buyer)._transferBudget;
        var ledger = DataFinances.LedgerOfUserSquad(GlobalValues.DataTeam.GetAcademyTeam()).TransferBudget;
        var home = GlobalValues.DataTeam.GetAcademyTeam().Id;
        foreach (var id in yes) Tests.Check(DataPlayers.Get(id).TeamId != home, id);
        var receiving = academy ? DataTeams.Get(buyer).GetAcademyTeam() : DataTeams.Get(buyer);
        Tests.Check(AiMarketRules.CommittedSquadSize(receiving, 0) <= AiMarketRules.MaxFullSquadSize, "no room for those who come back or have agreed to join");
        Tests.Same(1, int.Parse(Text("count " + key)), "one record");
        var json = Text("export");
        Text("morning");
        Tests.Same(buyerAfter, DataTeams.Get(buyer)._transferBudget, "second morning");
        Tests.Check(Text("import\n" + json) == "yes", "load");
        Text("morning");
        Tests.Same(buyerAfter, DataTeams.Get(buyer)._transferBudget, "after load");
        Tests.Same(ledger, DataFinances.LedgerOfUserSquad(GlobalValues.DataTeam.GetAcademyTeam()).TransferBudget, "academy after load");
        Tests.Same(1, int.Parse(Text("count " + key)), "still one record");
        Tests.Check(int.Parse(Text("backs")) >= yes.Length, "buy-back");
        yield break;
    }

    private static IEnumerable<Wait> AcademyLoaded()
    {
        using var on = new Hold();
        Ready(true);
        Tests.Check(Text("force academy") == "yes", "no letter");
        Tests.Check(Text("side").Contains(" academy "), "the buyer is a main team");
        var letter = Text("state");
        var (buyer, key, price, ids) = (Text("buyer"), Text("key"), int.Parse(Text("price")), Text("yesids").Split(','));
        Tests.Check(ids.Length >= 3, "fewer than three go");

        foreach (var wait in Reload()) yield return wait;
        using var second = new Hold();
        Tests.Same(letter, Text("state"), "the letter after loading");
        Tests.Check(Text("answer yes") == "yes", "answer");

        foreach (var wait in Reload()) yield return wait;
        using var third = new Hold();
        Tests.Check(Text("accepted") == "yes", "the yes after loading");
        var (paid, got) = (DataTeams.Get(buyer)._transferBudget - price, Budget() + price);
        Text("due");
        Text("morning");
        Tests.Same("ok", Text("result"), $"the sale, {Text("closed")}");
        Sold();

        foreach (var wait in Reload()) yield return wait;
        using var fourth = new Hold();
        Sold();
        Text("morning");
        Sold();

        void Sold()
        {
            var home = DataTeams.Get(buyer).GetAcademyTeam().Id;
            foreach (var id in ids)
            {
                Tests.Same(home, DataPlayers.Get(id).TeamId, id);
                Tests.Check(Text("held " + id) == "yes", $"{id} could come back");
            }
            Tests.Same((paid, got), (DataTeams.Get(buyer)._transferBudget, Budget()), "both budgets");
            Tests.Same("1", Text("count " + key), "sales written down");
            Tests.Same("no", Text("open"), "an open letter");
        }
    }

    /// <summary>The career was saved after the sale, and the file still has the letter with the yes.</summary>
    private static IEnumerable<Wait> Behind()
    {
        using var on = new Hold();
        Ready(false);
        Tests.Check(Text("force main") == "yes", "no letter");
        var (buyer, key) = (Text("buyer"), Text("key"));
        Tests.Check(Text("answer yes") == "yes", "answer");
        Text("due");
        var file = Text("export");
        Text("morning");
        Tests.Same("ok", Text("result"), "the sale");
        var money = (DataTeams.Get(buyer)._transferBudget, Budget());
        Tests.Check(Text("import\n" + file) == "yes" && Text("open") == "yes", "the older file");
        Text("due");
        Text("morning");
        Tests.Same("no", Text("open"), "an open letter");
        Tests.Same("1", Text("count " + key), "sales written down");
        Tests.Same(money, (DataTeams.Get(buyer)._transferBudget, Budget()), "both budgets");
        yield break;
    }

    /// <summary>The career has the sale and the file doesn't. One of those sold has left the buyer since, and it is a day later.</summary>
    private static IEnumerable<Wait> Lost()
    {
        using var on = new Hold();
        Ready(false);
        Tests.Check(Text("force main") == "yes", "no letter");
        var (buyer, price, ids) = (Text("buyer"), Text("price"), Going());
        Tests.Check(Text("answer yes") == "yes", "answer");
        Text("due");
        Text("morning");
        Tests.Same("ok", Text("result"), $"the sale, {Text("closed")}");
        var day = Text("day");
        Tests.Set(Mod, "SellingTheAcademy", false);
        Tests.Same("yes", Text("sync"), "a sale is written, also with the switch off");
        Tests.Set(Mod, "SellingTheAcademy", true);

        foreach (var wait in BuiltInCommands.OneDay()) yield return wait;
        Text("reset");
        Tests.Same("no none", $"{Text("held " + ids[0])} {Text("proof")}", "the empty file");
        ContractEngine.Instance.EndContract(DataPlayers.Get(ids[0]), false, default);
        foreach (var wait in Reload()) yield return wait;
        using var second = new Hold();
        Tests.Check(Text("day") != day, "still the day of the sale");
        Tests.Check(Text("state").Contains($"last sale {day};"), $"the day of the sale, {Text("state")}");
        var proof = Text("proof");
        Tests.Check(proof.StartsWith($"{buyer} main {price} "), $"the buyer and the price, {proof}");
        Tests.Same(ids.Length.ToString(), Text("backs"), "how many can't be bought");
        foreach (var id in ids) Tests.Same("yes", Text("held " + id), $"{id} could come back");
    }

    private static IEnumerable<Wait> Thrice()
    {
        using var on = new Hold();
        Ready(false);
        Tests.Check(Text("force main") == "yes", "no letter");
        var (home, buyer) = (Ids(), DataTeams.Get(Text("buyer")));
        var player = DataPlayers.Get(Going()[0]);
        var money = (buyer._transferBudget, Budget());
        var result = RosterSales.Sell(GlobalValues.DataTeam.GetAcademyTeam(), buyer, false, new[] { player, player, player }, 1000, true);
        Tests.Check(!result.Moved && result.Problem.Contains("twice"), $"sold, {result.Problem}");
        Tests.Same(money, (buyer._transferBudget, Budget()), "both budgets");
        SamePlayers(home);
        yield break;
    }

    /// <summary>The game doesn't let some of them sign.</summary>
    /// <param name="left">How many can. Without a number it is all but one.</param>
    private static IEnumerable<Wait> CantSign(int? left)
    {
        const string sold = "Your academy roster was sold", ended = "The academy offer has ended";
        using var on = new Hold();
        var ids = FourGo();
        var go = left ?? ids.Length - 1;
        // The first one signs, so that it fails in the middle.
        var stay = ids.Skip(go > 0 ? 1 : 0).Take(ids.Length - go).ToArray();
        var went = ids.Except(stay).ToArray();
        var (buyer, key, price, home) = (Text("buyer"), Text("key"), int.Parse(Text("price")), GlobalValues.DataTeam.GetAcademyTeam().Id);
        var team = DataTeams.Get(buyer);
        Fill(team);
        var theirs = Squad(team);
        var everyone = Ids().Concat(theirs).ToList();
        var others = Ids().Except(went).ToList();
        var release = Math.Max(0, AiMarketRules.CommittedSquadSize(team, go) - AiMarketRules.MaxFullSquadSize);
        var contracts = stay.Select(Contract).ToArray();
        var money = (Theirs: team._transferBudget, Yours: Budget());
        var mails = (Sold: Mails(sold).Count, Ended: Mails(ended).Count);

        Tests.Check(Text("answer yes") == "yes", "answer");
        Text("due");
        using (new Fault(false, stay)) Text("morning");
        Logged($"only {go} of {ids.Length} could sign");

        foreach (var id in went) Tests.Same($"{buyer} yes", $"{Clubs(id)} {Text("held " + id)}", $"{id}, who signed");
        foreach (var id in others) Tests.Same($"{home} no", $"{Clubs(id)} {Text("held " + id)}", $"{id}, who stayed");
        SamePlayers(others);
        Tests.Same(string.Join(" ", contracts), string.Join(" ", stay.Select(Contract)), "the contracts of those who stayed");
        Tests.Same(release, theirs.Count(id => Clubs(id) == ""), "how many the buyer released");
        var paid = went.Sum(Part);
        Tests.Check(paid < price && paid > 0 == go > 0, $"{paid} of {price} was paid");
        Tests.Same((money.Theirs - paid, money.Yours + paid), (team._transferBudget, Budget()), "both budgets");
        Tests.Same($"{(go > 0 ? 1 : 0)} no", $"{Text("count " + key)} {Text("open")}", "sales written down and an open letter");
        Tests.Same(go > 0 ? $"{buyer} main {paid} yes {(go >= 3 ? "yes" : "no")} {string.Join(",", went)}" : "none", Text("proof"), "the stored sale");
        Tests.Same((mails.Sold + (go > 0 ? 1 : 0), mails.Ended + (go > 0 ? 0 : 1)), (Mails(sold).Count, Mails(ended).Count), "letters about the sale and its end");
        if (go > 0)
        {
            var news = Mails(sold).OrderByDescending(m => m.Date.Ticks).First().BodyBeforeContent;
            foreach (var id in ids) Tests.Same(went.Contains(id), news.Contains(Emails.Link(DataPlayers.Get(id))), $"{id} in the news");
        }

        foreach (var wait in SameAfterLoading(buyer, everyone)) yield return wait;

        string Contract(string id) => $"{DataPlayers.Get(id).Contract.EndDate.Ticks}/{DataPlayers.Get(id).Contract.Salary}";
        int Part(string id) => DataPlayers.Get(id).Contract.History.Snapshot().Single(offer => RosterSales.IsSale(offer, home)).TransferPrice;
    }

    private static IEnumerable<Wait> NoBooking()
    {
        const string ended = "The academy offer has ended";
        using var on = new Hold();
        var ids = FourGo();
        var (buyer, key) = (Text("buyer"), Text("key"));
        var team = DataTeams.Get(buyer);
        Fill(team);
        Tests.Check(AiMarketRules.CommittedSquadSize(team, ids.Length) > AiMarketRules.MaxFullSquadSize, "the buyer doesn't have to release anyone");
        var everyone = Ids().Concat(Squad(team)).ToList();
        var (before, mails) = (Whole(buyer, everyone), Mails(ended).Count);

        Tests.Check(Text("answer yes") == "yes", "answer");
        Text("due");
        using (new Fault(true)) Text("morning");
        Logged("was not booked");
        Tests.Same(before, Whole(buyer, everyone), "clubs, budgets and stored sales");
        Tests.Same("0 no", $"{Text("count " + key)} {Text("open")}", "sales written down and an open letter");
        Tests.Same(mails + 1, Mails(ended).Count, "letters about the end");
        foreach (var id in ids) Tests.Same("no", Text("held " + id), $"{id} counts as sold");

        foreach (var wait in SameAfterLoading(buyer, everyone)) yield return wait;
    }

    private static IEnumerable<Wait> SameAfterLoading(string buyer, List<string> everyone)
    {
        var before = Whole(buyer, everyone);
        foreach (var wait in Reload()) yield return wait;
        using var on = new Hold();
        Tests.Same(before, Whole(buyer, everyone), "clubs, budgets and stored sales after loading");
        Text("morning");
        Tests.Same(before, Whole(buyer, everyone), "clubs, budgets and stored sales the next time it looks");
    }

    /// <summary>Both budgets, the stored sale and every team each of these players is in.</summary>
    private static string Whole(string buyer, List<string> everyone) =>
        $"{DataTeams.Get(buyer)._transferBudget} {Budget()} {Text("proof")} {string.Join(" ", everyone.Select(id => $"{id}:{Clubs(id)}"))}";

    private static string Clubs(string id) => string.Join("+", RosterSaleCommands.ClubsOf(id));

    private static List<string> Squad(DataTeam team) => team.FullSquad.Snapshot().Where(id => !string.IsNullOrEmpty(id)).ToList();

    /// <summary>Weak free agents for the buyer, who then has to release someone when four arrive.</summary>
    private static void Fill(DataTeam team)
    {
        foreach (var player in DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot())
        {
            if (AiMarketRules.CommittedSquadSize(team, 0) >= 8) break;
            if (player?.Attributes == null || player.Retired || player.WillRetire || player.Age <= 0 || !string.IsNullOrEmpty(player.TeamId) || DataOffers.HasActiveNegotiations(player)
                || DataOffers.HasLiveRowFor(player.Id) || MarketBook.MayJoinByGender(player, team) != MarketVerdict.Allowed || team.IsAcademy && player.Age > 23) continue;
            ContractEngine.CreateNewContractPlayer(PlusTests.Offer(player, team.Id));
            if (player.TeamId == team.Id) RosterSaleCommands.Level(player, 0f);
        }
        Tests.Check(AiMarketRules.CommittedSquadSize(team, 0) >= 8, "the buyer's squad could not be filled");
    }

    /// <summary>The one error the mod should have logged. Any other fails the test.</summary>
    private static void Logged(string words)
    {
        var errors = Errors.Take();
        Tests.Check(errors.Count == 1 && errors[0].Contains(words), $"\"{words}\" should be the only error, not: {string.Join(" | ", errors)}");
    }

    private static void LoanOptions()
    {
        Tests.Set(Mod, "QPContracts", true);
        Tests.Set(Mod, "LoanOptions", true);
        Tests.Check(TrainingPageTests.Ask("PlusLoans", "get_IsOn") is true, "loan options are off");
    }

    /// <summary>Someone just sold can't be asked for a loan yet, so here the file says that these players were sold.</summary>
    private static IEnumerable<Wait> NoOption()
    {
        using var on = new Hold();
        LoanOptions();
        Text("reset");
        DataFinances.TransferBudget = 1_000_000;
        var ids = PlusLoanTests.Targets().Select(p => p.Id).ToList();
        var today = int.Parse(Text("day"));

        Sold(300);
        var loan = PlusLoanTests.AgreedLoan(int.MaxValue / 10); // It fails if no club agrees to the loan itself.
        Tests.Same("yes", Text("held " + loan.Offer.UserId), "sold less than 12 months ago");
        var words = loan.Email.BodyBeforeContent ?? "";
        Tests.Check(words.Contains("won't give an option to buy") && words.Contains("less than 12 months ago"), $"the club's answer: {words}");
        Tests.Check(!IsAgreed(loan), "the option is agreed");

        Sold(30);
        loan = PlusLoanTests.AgreedLoan(int.MaxValue / 10);
        Tests.Same("yes", Text("held " + loan.Offer.UserId), "sold more than 11 months ago");
        Tests.Check(IsAgreed(loan), $"no option for a loan that ends after the 12 months: {loan.Email.BodyBeforeContent}");
        yield break;

        void Sold(int days)
        {
            var file = JsonNode.Parse(Text("export"));
            file["BuyBack"] = new JsonArray(ids.Select(id => (JsonNode)new JsonObject { ["Id"] = id, ["From"] = today, ["Until"] = today + days }).ToArray());
            Tests.Check(Text("import\n" + file.ToJsonString()) == "yes", "import");
        }

        static bool IsAgreed(PendingOffer loan) => Option(TrainingPageTests.Ask("PlusContracts", "OpenTerms", loan.Offer), "Agreed");
    }

    private static bool Option(object terms, string part)
    {
        var option = terms?.GetType().GetProperty("Option").GetValue(terms);
        return option?.GetType().GetProperty(part).GetValue(option) is true;
    }

    /// <summary>A real sale, then a loan back with an option that was agreed all the same.</summary>
    private static IEnumerable<Wait> UnusedOption()
    {
        using var on = new Hold();
        LoanOptions();
        Ready(false);
        Tests.Check(Text("force main") == "yes", "no letter");
        var (buyer, ids) = (DataTeams.Get(Text("buyer")), Going());
        Tests.Check(Text("answer yes") == "yes", "answer");
        Text("due");
        Text("morning");
        Tests.Same("ok", Text("result"), $"the sale, {Text("closed")}");

        Tests.Check(AiMarketRules.CommittedSquadSize(GlobalValues.DataTeam, 1) <= AiMarketRules.MaxFullSquadSize, "your squad has no room for a loan");
        var player = DataPlayers.Get(ids[0]);
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(400);
        DataFinances.TransferBudget = 100_000;
        PlusLoanTests.Lend(player, buyer, GlobalValues.DataTeam, PlusLoanTests.Price); // Fails if the loan doesn't start.
        player.Contract.EndDate = GlobalValues.CurrentDate.AddDays(20);
        PlusPlaceTests.Days(1);
        Tests.Same(100_000 - PlusLoanTests.Fee, DataFinances.TransferBudget, "the transfer budget after the fee for the option");
        Tests.Same("yes", Text("held " + player.Id), "sold less than 12 months ago");

        Tests.Check(!Asks(), "the page asks whether to buy");
        var file = Text("export");
        Text("reset");
        Tests.Check(Asks(), "no question for a player who wasn't sold");
        Tests.Check(Text("import\n" + file) == "yes" && Text("held " + player.Id) == "yes", "import");

        PlusLoanTests.Buy(player);
        Tests.Check(Option(PlusTests.Terms(player), "Buys"), "the choice to buy wasn't kept, so the last day proves nothing");
        var money = (DataFinances.TransferBudget, buyer._transferBudget);
        const string failed = "was not bought";
        var mails = PlusPlaceTests.Mails(failed);
        PlusLoanTests.LastDay(player);
        Tests.Check(PlusLoanTests.IsAt(player, buyer), "the player didn't go back");
        Tests.Same(money, (DataFinances.TransferBudget, buyer._transferBudget), "both budgets");
        Tests.Same(mails + 1, PlusPlaceTests.Mails(failed), "letters that say why");
        Tests.Check(DataEmails.Emails.Snapshot().Any(m => m?.Subject?.Contains(failed) == true && m.BodyBeforeContent?.Contains("less than 12 months ago") == true), "the letter doesn't give the reason");
        yield break;

        bool Asks()
        {
            ModMenu.Close();
            TrainingPageTests.Ask("PlusLoans", "AskToBuy", player, null);
            var asks = ModMenu.IsOpen;
            ModMenu.Close();
            return asks;
        }
    }

    private static IEnumerable<Wait> Replies()
    {
        Tests.Same("Accepts", Text("reply 50 49 yes"), "below the chance");
        Tests.Same("Halfway", Text("reply 50 50 yes"), "at the chance");
        Tests.Same("Halfway", Text("reply 50 74 yes"), "the last halfway");
        Tests.Same("Leaves", Text("reply 50 75 yes"), "above halfway");
        Tests.Same("Leaves", Text("reply 75 75 no"), "no higher price to meet at");
        Tests.Same("1150", Text("halfway 1000 1300"), "halfway");
        Tests.Same("1300", Text("highest 1000 900 5000"), "the highest price");
        Tests.Same("1100", Text("highest 1000 900 1100"), "never above the budget");
        Tests.Same("900", Text("highest 1000 900 800"), "never below the offer");
        Tests.Same("600", Text("share 1000 300 500"), "the price without two");
        Tests.Same("333 333 334", Text("split 1000 1 1 1"), "the parts add up");
        Tests.Same("3 3 4", Text("split 10 0 0 0"), "no values");
        const string letter = "deal\n{\"Open\":{\"Key\":\"a\",\"Buyer\":\"b\",\"Sent\":990,\"Price\":120,\"Offered\":100,\"Asked\":true,\"Players\":[{\"Id\":\"p\",\"Yes\":true,\"Kept\":true}],\"AskedOn\":";
        Tests.Same("120 yes 1", Text(letter + "1000}}"), "asked today");
        Tests.Same("100 no 0", Text(letter + "1001}}"), "asked later than today");
        yield break;
    }

    /// <summary>A letter to which at least four say yes: nobody in the academy is good enough for a main five this strong.</summary>
    internal static string[] FourGo()
    {
        StrongMain();
        Tests.Check(Text("force main") == "yes", "no letter");
        var ids = Going();
        Tests.Check(ids.Length >= 4, $"only {ids.Length} want to go");
        return ids;
    }

    private static void StrongMain()
    {
        Ready(false);
        foreach (var id in GlobalValues.DataTeam.MainSquad.Snapshot())
            if (!string.IsNullOrEmpty(id) && DataPlayers.Get(id) is { } player) RosterSaleCommands.Level(player, 20f);
    }

    private static string[] Going() => Text("yesids").Split(',', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Their offer, the highest price, the chance for both, and how many go.</summary>
    private static int[] Terms() => Text("terms").Split(' ').Select(int.Parse).ToArray();

    private static IEnumerable<Wait> Keeping()
    {
        using var on = new Hold();
        var ids = FourGo();
        var price = int.Parse(Text("price"));
        var all = Terms();
        Tests.Same((price, 90, ids.Length), (all[0], all[2], all[4]), "the offer as it came");
        Tests.Check(Text("page") == "yes", "the page did not open");
        yield return Wait.Until(() => Press("Send roster") != null, "the page", 10f);
        yield return Wait.Pause(1f);
        var nobodies = BuiltInCommands.Active<Image>().Where(i => i.sprite != null && i.sprite.texture.name == "Roster nobody").ToList();
        Tests.Check(nobodies.Count > 0, "no silhouette on the page");
        foreach (var image in nobodies)
        {
            var (room, shape) = (image.rectTransform.rect, image.sprite.rect);
            Tests.Check(Math.Abs(room.width / room.height - shape.width / shape.height) < 0.01f, "a silhouette does not fill its room, so it stands too far left");
        }

        // The best one is always the first card.
        var best = ids.OrderByDescending(id => DataPlayers.Get(id).Rating).First();
        Press($"Roster card {best}").onClick.Invoke();
        var fewer = Terms();
        Tests.Same(ids.Length - 1, fewer[4], "a click keeps");
        Tests.Check(fewer[0] < price && fewer[1] < all[1], "the price did not fall");
        Tests.Check(fewer[2] is 80 or 65, $"the chance without the best is {fewer[2]}");
        var contract = DataPlayers.Get(best).Contract;
        var end = contract.EndDate;
        contract.EndDate = GlobalValues.CurrentDate.AddDays(20);
        var later = Terms();
        contract.EndDate = end;
        Tests.Same(string.Join(" ", fewer), string.Join(" ", later), "the terms once the one who stays is worth less");
        yield return Wait.Pause(0.5f);
        Press($"Roster card {best}").onClick.Invoke();
        Tests.Same(string.Join(" ", all), string.Join(" ", Terms()), "a second click lets them go");
        yield return Wait.Pause(0.5f);
        Press($"Roster card {best}").onClick.Invoke();

        for (var left = ids.Length - 1; left > 3; left--) Tests.Check(Text("keep 1") == "yes", $"keeping one of {left}");
        var last = Terms();
        Tests.Same("no", Text("keep 1"), "keeping one of three");
        Tests.Same(3, last[4], "three go");
        Tests.Check(Text("ask same yes") == "yes", "asking");
        Tests.Same($"{last[0]} yes", $"{Text("price")} {Text("accepted")}", "the price for three");
        Tests.Same(last[0].ToString(), Text("first"), "the first offer for the same three");
        var go = Going();
        Tests.Check(go.Length == 3 && !go.Contains(best), "who goes");
        Paid(last[0], go);
        SamePlayers(ids.Except(go).ToList());
    }

    private static IEnumerable<Wait> Asked(string reply)
    {
        using var on = new Hold();
        var ids = FourGo();
        var terms = Terms();
        Tests.Check(terms[1] > terms[0] && terms[3] < terms[2], "no higher price");
        Tests.Check(Text("ask " + reply) == "yes", "asking");
        var price = reply == "yes" ? terms[1] : terms[0] + (terms[1] - terms[0]) / 2;
        Tests.Same(price.ToString(), Text("price"), "the new price");
        Tests.Same(reply, Text("accepted") == "yes" ? "yes" : "half", "whether it is agreed");
        Tests.Same("no", Text("ask yes"), "asking twice");
        Tests.Same("no", Text("keep 1"), "keeping someone afterwards");
        Tests.Check(Text("import\n" + Text("export")) == "yes", "load");
        Tests.Same($"{price} yes", $"{Text("price")} {Text("asked")}", "after loading");
        if (reply == "half")
        {
            Text("morning");
            Tests.Same("yes no", $"{Text("open")} {Text("answered")}", "halfway is not a yes");
            Tests.Check(Text("answer yes") == "yes", "answer");
        }
        Paid(price, ids);
        yield break;
    }

    /// <summary>The move, and that this price is paid once, also after another morning and a load.</summary>
    private static void Paid(int price, string[] ids)
    {
        var (buyer, key) = (Text("buyer"), Text("key"));
        var (paid, got) = (DataTeams.Get(buyer)._transferBudget - price, Budget() + price);
        const string sold = "Your academy roster was sold";
        var before = Mails(sold).Count;
        Text("due");
        Text("morning");
        Tests.Same("ok", Text("result"), $"the sale, {Text("closed")}");
        Once();
        var news = Mails(sold).OrderByDescending(m => m.Date.Ticks).First().BodyBeforeContent;
        foreach (var id in ids) Tests.Check(news.Contains(Emails.Link(DataPlayers.Get(id))), $"the news leaves out {id}");
        Tests.Check(news.Contains(Emails.Link(DataTeams.Get(buyer))) && news.Contains("needs five"), $"the news: {news}");
        Text("morning");
        Once();
        Tests.Check(Text("import\n" + Text("export")) == "yes", "load after the sale");
        Text("morning");
        Once();

        void Once()
        {
            Tests.Same((paid, got), (DataTeams.Get(buyer)._transferBudget, Budget()), "both budgets");
            Tests.Same("1 no", $"{Text("count " + key)} {Text("open")}", "sales written down and an open letter");
            Tests.Same(before + 1, Mails(sold).Count, "letters about the sale");
            foreach (var id in ids) Tests.Same(buyer, DataPlayers.Get(id).TeamId, id);
        }
    }

    private static IEnumerable<Wait> WalksAway()
    {
        using var on = new Hold();
        FourGo();
        var (home, buyer) = (Ids(), Text("buyer"));
        var money = (DataTeams.Get(buyer)._transferBudget, Budget());
        Tests.Check(Text("ask no") == "yes", "asking");
        Tests.Same("no", Text("open"), "an open letter");
        Tests.Check(Text("closed").Length > 0, "a reason");
        Text("morning");
        Tests.Same(money, (DataTeams.Get(buyer)._transferBudget, Budget()), "both budgets");
        SamePlayers(home);
        yield break;
    }

    private static IEnumerable<Wait> OwnOfferFile()
    {
        Tests.Same("995 998 0 yes", Text("onoffer\n{\"Again\":995,\"ReplyFrom\":998}"), "on offer");
        Tests.Same("995 998 999 no", Text("onoffer\n{\"Again\":995,\"ReplyFrom\":998,\"RepliedOn\":999}"), "answered");
        Tests.Same("995 998 0 yes", Text("onoffer\n{\"Again\":995,\"ReplyFrom\":998,\"RepliedOn\":1001}"), "answered later than today");
        Tests.Same("0 0 0 no", Text("onoffer\n{\"Again\":1001,\"ReplyFrom\":1004,\"RepliedOn\":1005}"), "offered later than today");
        Tests.Same("990 0 0 no", Text("onoffer\n{\"Again\":990}"), "no day for the answer");
        Tests.Same("990 1004 0 yes", Text("onoffer\n{\"Again\":990,\"ReplyFrom\":2000}"), "an answer after the 14 days");
        yield break;
    }

    private static IEnumerable<Wait> OwnOffer()
    {
        using var on = new Hold();
        StrongMain();
        var home = Ids();
        Tests.Check(Text("putup loose") == "yes", $"not offered: {Text("whynot loose")}");
        Tests.Same("no", Text("putup loose"), "offering twice");
        Text("morning");
        Tests.Same("no yes", $"{Text("open")} {Text("onoffer")}", "an answer on the same day");
        Tests.Check(Text("import\n" + Text("export")) == "yes", "load");
        Tests.Same("yes", Text("onoffer"), "on offer after loading");

        Text("age 7");
        Text("morning");
        Tests.Same("yes no", $"{Text("open")} {Text("onoffer")}", "the letter");
        Tests.Check(Going().Length >= 3 && int.Parse(Text("price")) > 0, "who goes and for how much");
        Tests.Check(Text("whynot loose").Length > 0, "offered again while a letter is open");
        SamePlayers(home);

        Tests.Check(Text("answer no") == "yes", "answer");
        Text("morning");
        Tests.Same("no", Text("open"), "a second letter");
        Tests.Same("no yes", $"{Text("putup")} {Text("mustwait")}", "offered again after 7 days");
        SamePlayers(home);
        yield break;
    }

    /// <summary>Real days from the offer to the news, with pictures of both letters.</summary>
    private static IEnumerable<Wait> DayByDay()
    {
        const string subject = "Your academy roster was sold";
        using var on = new Hold();
        StrongMain();
        var before = Mails(subject).Count;
        Tests.Check(Text("putup loose") == "yes", $"not offered: {Text("whynot loose")}");
        Text("replyin 2");
        for (var day = 1; day <= 14 && Text("open") == "no"; day++)
        {
            foreach (var wait in NextDay()) yield return wait;
            if (day == 1) Tests.Same("no", Text("open"), "a letter after one day");
        }
        Tests.Same("yes no", $"{Text("open")} {Text("onoffer")}", "the letter");
        var (buyer, key, price, ids) = (Text("buyer"), Text("key"), int.Parse(Text("price")), Going());
        var receiving = Text("side").Contains(" academy ") ? DataTeams.Get(buyer).GetAcademyTeam().Id : buyer;
        RosterSaleCommands.OpenLetter();
        yield return Wait.Until(() => Press("Accept roster") != null, "the letter with its buttons", 10f);
        foreach (var wait in Picture("own-letter")) yield return wait;

        Tests.Check(Text("answer yes") == "yes", "answer");
        for (var day = 1; day <= 14 && Text("open") == "yes"; day++)
            foreach (var wait in NextDay()) yield return wait;
        Tests.Same("no ok", $"{Text("open")} {Text("result")}", $"the sale, {Text("closed")}");
        var fees = Text("fees").Split(' ').Select(int.Parse).ToArray();
        Tests.Same((fees[0] - price, fees[2] + price), (fees[1], fees[3]), "both budgets");
        Moved();
        Tests.Same(before + 1, Mails(subject).Count, "news of the sale");
        Emails.Open(Mails(subject)[^1]);
        foreach (var wait in Picture("own-news")) yield return wait;

        foreach (var wait in Reload()) yield return wait;
        using var second = new Hold();
        Moved();
        foreach (var wait in NextDay()) yield return wait;
        Moved();
        Tests.Same(before + 1, Mails(subject).Count, "news after loading");

        void Moved()
        {
            foreach (var id in ids) Tests.Same(receiving, DataPlayers.Get(id).TeamId, id);
            Tests.Same("1 no", $"{Text("count " + key)} {Text("open")}", "sales written down and an open letter");
        }

        static IEnumerable<Wait> NextDay()
        {
            foreach (var wait in BuiltInCommands.OneDay()) yield return wait;
            // The result of a match would cover the pictures.
            if (PopupCreator.Instance._popupWinLose is { } result) result.gameObject.SetActive(false);
        }

        static IEnumerable<Wait> Picture(string name)
        {
            yield return Wait.Pause(1f);
            foreach (var wait in BuiltInCommands.Capture(Path.Combine(BepInEx.Paths.BepInExRootPath, $"shot-rs-{name}.png"))) yield return wait;
        }
    }

    private static IEnumerable<Wait> NobodyWants()
    {
        using var on = new Hold();
        Ready(false);
        foreach (var id in Ids()) RosterSaleCommands.Level(DataPlayers.Get(id), 0f); // No five is weaker than this.
        const string subject = "Nobody wants your academy roster";
        var before = Mails(subject).Count;
        Tests.Check(Text("putup loose") == "yes", $"not offered: {Text("whynot loose")}");
        Text("age 13");
        Text("morning");
        Tests.Same("no yes", $"{Text("open")} {Text("onoffer")}", "after 13 days");
        Tests.Same(before, Mails(subject).Count, "letters after 13 days");
        Text("age 1");
        Text("morning");
        Tests.Same("no no", $"{Text("open")} {Text("onoffer")}", "after 14 days");
        Tests.Same(before + 1, Mails(subject).Count, "letters after 14 days");
        Text("morning");
        Tests.Same(before + 1, Mails(subject).Count, "letters after another morning");
        Text("age 45");
        Tests.Same("yes", Text("mustwait"), "after 59 days");
        Text("age 1");
        Tests.Same("no", Text("mustwait"), "after 60 days");
        yield break;
    }

    private static IEnumerable<Wait> OfferButton()
    {
        const string offer = "Offer roster";
        using var on = new Hold();
        Ready(false);
        foreach (var id in Ids()) DataPlayers.Get(id).Contract.StartDate = GlobalValues.CurrentDate.AddDays(-400);
        var (main, academy) = (GlobalValues.DataTeam, GlobalValues.DataTeam.GetAcademyTeam());
        GamePages.OpenTeam(main);
        yield return Wait.Until(() => Shows(main), "your Squad page", 10f);
        yield return Wait.Pause(0.5f);
        Tests.Check(Press(offer) == null, "the button is on the main team's page");

        GamePages.OpenTeam(academy);
        yield return Wait.Until(() => Shows(academy) && Press(offer) != null, "the button on the academy's Squad page", 10f);
        yield return Wait.Pause(0.5f);
        foreach (var wait in BuiltInCommands.Capture(Path.Combine(BepInEx.Paths.BepInExRootPath, "shot-rs-offer.png"))) yield return wait;
        Tests.Set(Mod, "SellingTheAcademy", false);
        yield return Wait.Until(() => Press(offer) == null, "the button to go with the switch", 5f);
        Tests.Set(Mod, "SellingTheAcademy", true);
        yield return Wait.Until(() => Press(offer) != null, "the button again", 5f);

        var question = PopupCreator.Instance._popupYesNo;
        try
        {
            Press(offer).onClick.Invoke();
            yield return Wait.Until(() => question.gameObject.activeInHierarchy, "the question", 5f);
            Tests.Same("no", Text("onoffer"), "offered before the answer");
            yield return Wait.Pause(0.5f);
            foreach (var wait in BuiltInCommands.Capture(Path.Combine(BepInEx.Paths.BepInExRootPath, "shot-rs-question.png"))) yield return wait;
            question.ClickButtonYes();
            yield return Wait.Until(() => Text("onoffer") == "yes", "the offer", 5f);
        }
        finally { if (question != null) question.gameObject.SetActive(false); }

        static bool Shows(DataTeam team) => GamePages.Current == "squad" && MainWindows._instance._currentWindow.TryCast<SquadWindow>()?._team?.Id == team.Id;
    }

    /// <summary>Real days from the yes to the sale, while one of the teams plays a tournament. The academy is entered for a later one as well.</summary>
    /// <param name="ours">Whether your academy plays, and not the buyer.</param>
    /// <param name="leaves">Whether one of those sold leaves the academy meanwhile, so that the sale falls through.</param>
    private static IEnumerable<Wait> Waits(bool ours, bool leaves)
    {
        const string sold = "Your academy roster was sold", ended = "The academy offer has ended";
        using var on = new Hold();
        for (var day = 0; day < 60 && Soon() == null; day++)
            foreach (var wait in OneDay()) yield return wait;
        var first = Soon()?.Id;
        Tests.Check(first != null, "no tournament has its qualifier in the next ten days");
        var ids = FourGo();
        var (academy, buyer, key, price) = (GlobalValues.DataTeam.GetAcademyTeam().Id, Text("buyer"), Text("key"), int.Parse(Text("price")));
        var team = ours ? academy : buyer;
        string later = null;

        // The best half of the field doesn't have to play the qualifier.
        HeldPlaces.Hold(team, ours ? buyer : academy);
        Tournament(first).AddParticipant(team);
        for (var day = 0; day < 12 && !Plays(team); day++)
        {
            Keep();
            foreach (var wait in OneDay()) yield return wait;
        }
        Tests.Check(Plays(team), "the team isn't in the tournament once its qualifier has begun");
        HeldPlaces.Hold(academy, buyer);
        Career.RefreshRanking();
        var mails = (Sold: Mails(sold).Count, Ended: Mails(ended).Count);
        Tests.Same("yes no", $"{Text("open")} {Text("answered")}", "the letter before the answer");
        Tests.Check(Text("answer yes") == "yes", "answer");

        var (nights, entered, gone) = (0, 0, false);
        while (true)
        {
            Tests.Check(nights < 45, "the tournament isn't over after 45 days");
            Keep();
            Enter();
            gone = leaves && entered > 0;
            if (gone) ContractEngine.Instance.EndContract(DataPlayers.Get(ids[0]), false, default);
            foreach (var wait in OneDay()) yield return wait;
            if (gone || !Plays(academy) && !Plays(buyer)) break;
            nights++;
            if (later != null) entered++;
            Waiting();
            if (nights > 1) continue;

            Tests.Check(Text("page") == "yes", "the page did not open");
            yield return Wait.Until(() => BuiltInCommands.Active<TMP_Text>().Any(t => t.text?.Contains("The players leave once neither team is in a tournament.") == true), "the page to say what it waits for", 10f);
            foreach (var wait in Reload()) yield return wait;
            _ = new Hold(); // The first one releases both.
            Waiting();
        }
        Tests.Check(nights > 0 && entered > 0 && later != null, $"{nights} days of waiting, {entered} of them with a later tournament");
        TestCommands.Print($"waited {nights} days, {entered} of them with a later tournament");

        if (leaves)
        {
            Tests.Check(gone, "the tournament was over before the player left");
            FellThrough();
            foreach (var wait in Reload()) yield return wait;
            _ = new Hold();
            Text("morning");
            FellThrough();
            yield break;
        }

        Tests.Same("no ok", $"{Text("open")} {Text("result")}", $"the sale on the day after the tournament, {Text("closed")}");
        var fees = Text("fees").Split(' ').Select(int.Parse).ToArray();
        Tests.Same((fees[0] - price, fees[2] + price), (fees[1], fees[3]), "both budgets");
        Moved();
        foreach (var wait in OneDay()) yield return wait;
        Moved();

        void Waiting()
        {
            Tests.Same("yes yes 0", $"{Text("open")} {Text("accepted")} {Text("count " + key)}", "the letter, the yes and the sales while it waits");
            foreach (var id in ids) Tests.Same(academy, Clubs(id), $"{id} while it waits");
            Tests.Same(0, Fees(), "fees while it waits");
            Tests.Same(mails, (Mails(sold).Count, Mails(ended).Count), "letters while it waits");
            Tests.Check(IsIn(first, team), "the team lost the tournament it plays in");
            if (later != null) Tests.Check(IsIn(later, academy), "the academy left the later tournament before the sale");
        }

        void FellThrough()
        {
            Tests.Same("no 0", $"{Text("open")} {Text("count " + key)}", "an open letter and the sales");
            Tests.Same(0, Fees(), "fees");
            Tests.Same((mails.Sold, mails.Ended + 1), (Mails(sold).Count, Mails(ended).Count), "letters about a sale and its end");
            foreach (var id in ids.Skip(1)) Tests.Same(academy, Clubs(id), id);
            Tests.Check(IsIn(first, academy) && IsIn(later, academy), "the academy lost a tournament for a sale that fell through");
        }

        void Moved()
        {
            foreach (var id in ids) Tests.Same(buyer, Clubs(id), id);
            Tests.Same("no 1", $"{Text("open")} {Text("count " + key)}", "an open letter and the sales");
            Tests.Same(1, Fees(), "fees");
            Tests.Same((mails.Sold + 1, mails.Ended), (Mails(sold).Count, Mails(ended).Count), "letters about the sale and its end");
            Tests.Check(!IsIn(later, academy), "the academy is still entered for the later tournament");
            if (ours && Tournament(first) != null) Tests.Check(IsIn(first, academy), "the academy lost the tournament it played");
        }

        // What happens to clubs over the days must not end the sale: the buyer still fits, isn't entered for anything else, and nobody bids for those sold.
        void Keep()
        {
            var club = DataTeams.Get(buyer);
            club._transferBudget = 500_000_000;
            club.RosterFreezeUntil = default;
            foreach (var id in club.MainSquad.Snapshot())
                if (!string.IsNullOrEmpty(id) && DataPlayers.Get(id) is { } player) RosterSaleCommands.Level(player, 1f);
            foreach (var tournament in Registering())
                if ((ours || tournament.Id != first) && tournament.Participants.ContainsKey(buyer)) tournament.RemoveParticipant(buyer);
            foreach (var id in ids) RosterSaleCommands.ClearDeal(id);
        }

        // One the game lists before the running tournament, if there is one: it must not hide that one. Another takes its place before its qualifier.
        // The game opens registration only days before, often for none while this waits. So one is opened early, and given back before the game fills it.
        void Enter()
        {
            if (later != null && Stays(Tournament(later))) return;
            if (later != null)
            {
                var old = Tournament(later);
                old.RemoveParticipant(academy);
                if (DaysUntil(old.DateRegistration) > 0) old.State = TournamentState.Upcoming;
            }
            var all = Invitations.Scheduled.Select(t => t.Id).ToList();
            later = Invitations.Scheduled.Where(t => t.State is TournamentState.Upcoming or TournamentState.Registration)
                .Where(t => t.Id != first && t.Participants != null && Stays(t) && !t.Participants.ContainsKey(academy))
                .OrderBy(t => all.IndexOf(t.Id) > all.IndexOf(first)).ThenByDescending(DaysTo).FirstOrDefault()?.Id;
            if (later == null) return;
            Tournament(later).State = TournamentState.Registration;
            Tournament(later).AddParticipant(academy);
            TestCommands.Print($"later tournament listed {(all.IndexOf(later) < all.IndexOf(first) ? "before" : "after")} the running one");
        }

        int Fees() => DataFinances.LedgerOfUserSquad(DataTeams.Get(academy)).Transactions.Snapshot().Count(t => t.TypeTransaction == FinanceType.TRANSFER && t.Amount == price);

        static DataTournament Soon() => Registering().Where(t => t.Tier != TournamentType.Major && DaysTo(t) is >= 1 and <= 10).OrderBy(DaysTo).FirstOrDefault();

        static IEnumerable<DataTournament> Registering() => Invitations.Scheduled.Where(t => t.State == TournamentState.Registration && t.Participants != null);

        static DataTournament Tournament(string id) => Invitations.Scheduled.FirstOrDefault(t => t.Id == id);

        static bool IsIn(string id, string who) => Tournament(id)?.Participants.ContainsKey(who) == true;

        static bool Plays(string who) => Invitations.Scheduled.Any(t => t.State is TournamentState.Qualification or TournamentState.InProgress && t.IsActiveParticipant(who));

        static int DaysTo(DataTournament tournament) => DaysUntil(tournament.DateQualification);

        static int DaysUntil(Il2CppSystem.DateTime date) => (new DateTime(date.Ticks).Date - new DateTime(GlobalValues.CurrentDate.Ticks).Date).Days;

        // Whether a team can be in it for another day: the game neither fills it nor starts its qualifier.
        static bool Stays(DataTournament tournament) =>
            DaysUntil(tournament.DateRegistration) is var opens && (opens > 1 || opens <= 0 && tournament.State == TournamentState.Registration && DaysTo(tournament) > 1);

        static IEnumerable<Wait> OneDay()
        {
            var tomorrow = int.Parse(Text("day")) + 1;
            foreach (var wait in BuiltInCommands.OneDay()) yield return wait;
            Tests.Same(tomorrow.ToString(), Text("day"), "the next day");
        }
    }

    /// <summary>The buyer keeps room for someone who comes later, and the game then really brings them.</summary>
    /// <param name="loan">Whether they come back from a loan. Otherwise they have agreed to join.</param>
    private static IEnumerable<Wait> Room(bool academy, bool loan)
    {
        using var on = new Hold();
        var most = AiMarketRules.MaxFullSquadSize;
        if (academy)
        {
            Ready(true);
            Tests.Check(Text("force academy") == "yes", "no letter");
        }
        else FourGo();
        var (club, ids) = (DataTeams.Get(Text("buyer")), Going());
        var team = academy ? club.GetAcademyTeam() : club;
        RosterSaleCommands.ClearTournament(team); // The game holds back a signing while a team is in one.
        Fill(team);
        var late = loan ? Lent() : Agreed();
        var before = Squad(team);
        var release = AiMarketRules.CommittedSquadSize(team, ids.Length) - most;
        Tests.Check(release > 0 && before.Count + ids.Length - most < release, "the buyer has room without counting the one who comes later");

        Tests.Check(Text("answer yes") == "yes", "answer");
        Text("due");
        Text("morning");
        Tests.Same("ok", Text("result"), $"the sale, {Text("closed")}");
        Tests.Same(release, before.Count(id => Clubs(id) == ""), "how many the buyer released");
        Tests.Check(late.TeamId != team.Id, "the player was there before the day");

        if (loan)
        {
            late.Contract.EndDate = GlobalValues.CurrentDate.AddDays(5);
            PlusLoanTests.LastDay(late);
        }
        else
            for (var day = 0; day < 14 && late.TeamId != team.Id; day++)
            {
                PlusPlaceTests.Days(1);
                ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
                ContractEngine.Instance.TickDueTransfersForTest(GlobalValues.TeamId);
            }
        Tests.Check(PlusLoanTests.IsAt(late, team), $"the player is at \"{Clubs(late.Id)}\", not at the buyer for good");

        var after = Squad(team);
        Tests.Check(after.Count <= most, $"the buyer has {after.Count} players");
        foreach (var id in ids.Append(late.Id)) Tests.Same(team.Id, Clubs(id), id);
        Tests.Same(release, before.Count(id => Clubs(id) == ""), "how many are without a club at the end");
        foreach (var id in before.Where(id => Clubs(id) != "")) Tests.Same(team.Id, Clubs(id), id);
        yield break;

        // Also the weakest there is, so the first to go if the sale looked at them.
        DataPlayer Lent()
        {
            var player = Squad(team).Select(id => DataPlayers.Get(id)).Where(p => p?.Contract != null && !p.WillRetire && !team.MainSquad.Contains(p.Id)
                && !ContractEngine.IsOnLoan(p) && !DataOffers.HasLiveRowFor(p.Id)).OrderBy(p => p.Rating).FirstOrDefault();
            Tests.Check(player != null, "the buyer has nobody to lend");
            var host = Experiments.Rivals().FirstOrDefault(t => t.Id != club.Id && t.Id != team.Id && !t.IsAcademy && !t.IsDisbanded
                && AiMarketRules.CommittedSquadSize(t, 1) <= most && MarketBook.MayJoinByGender(player, t) == MarketVerdict.Allowed);
            Tests.Check(host != null, "no club has room for a loan");
            var size = AiMarketRules.CommittedSquadSize(team, 0);
            ComingUpTests.Lend(player, team, host);
            Tests.Check(ContractEngine.IsOnLoan(player) && Clubs(player.Id) == host.Id, "the loan didn't start");
            Tests.Same(size, AiMarketRules.CommittedSquadSize(team, 0), "the squad with the player on loan");
            return player;
        }

        // Someone from the bench of a club that isn't in a tournament, so that nothing in the game holds up the move.
        DataPlayer Agreed()
        {
            var player = Experiments.Players().Where(p => !p.Retired && !p.WillRetire && p.Contract != null && p.TeamId != team.Id && p.TeamId != club.Id && (!academy || p.Age <= 23)
                    && !ContractEngine.IsOnLoan(p) && !DataOffers.HasActiveNegotiations(p) && !DataOffers.HasLiveRowFor(p.Id)
                    && DataTeams.Get(p.TeamId) is { IsDisbanded: false } && !DataTournaments.IsTeamActiveInAnyTournament(p.TeamId)
                    && MarketBook.MayJoinByGender(p, team) == MarketVerdict.Allowed)
                .OrderBy(p => DataTeams.Get(p.TeamId).MainSquad.Contains(p.Id)).FirstOrDefault();
            Tests.Check(player != null, "nobody can agree to join");
            var size = AiMarketRules.CommittedSquadSize(team, 0);
            var deal = PlusTests.Offer(player, team.Id, 3);
            deal.IsActiveNegolations = true;
            DataOffers.ContractTransfers.Add(deal);
            DataOffers.BumpOfferActivityVersion(); // As the game does when it books one.
            Tests.Same(size + 1, AiMarketRules.CommittedSquadSize(team, 0), "the squad with the agreed signing");
            return player;
        }
    }

    internal static List<DataEmail> Mails(string subject) => DataEmails.Emails.Snapshot().Where(m => m != null && m.Subject == subject).ToList();

    private static Button Press(string name) => BuiltInCommands.Active<Button>().FirstOrDefault(b => b.name == name);

    internal static int Budget() => DataFinances.LedgerOfUserSquad(GlobalValues.DataTeam.GetAcademyTeam()).TransferBudget;

    internal static IEnumerable<Wait> Reload()
    {
        BuiltInCommands.SaveNow();
        return BuiltInCommands.Load(SlotController.CurrentSlot);
    }

    private static List<string> Ids()
    {
        var ids = new List<string>();
        var squad = GlobalValues.DataTeam.GetAcademyTeam()?.FullSquad;
        if (squad == null) return ids;
        foreach (var id in squad.Snapshot())
            if (!string.IsNullOrEmpty(id)) ids.Add(id);
        return ids;
    }

    private static void SamePlayers(List<string> ids)
    {
        var academy = GlobalValues.DataTeam.GetAcademyTeam().Id;
        foreach (var id in ids) Tests.Check(DataPlayers.Get(id)?.TeamId == academy, id);
    }

    /// <summary>Until it is disposed the game books nothing, or doesn't sign these players.</summary>
    private sealed class Fault : IDisposable
    {
        private static readonly HashSet<string> Unsigned = new();
        private readonly Harmony _harmony = new(Plugin.Id + ".salefault");

        public Fault(bool booking, params string[] ids)
        {
            var (type, method, prefix) = booking ? (typeof(FinancesEventEngine), nameof(FinancesEventEngine.FinanceOperation), nameof(Never))
                : (typeof(ContractEngine), nameof(ContractEngine.CreateNewContractPlayer), nameof(Signs));
            _harmony.Patch(AccessTools.Method(type, method), prefix: new HarmonyMethod(typeof(Fault), prefix));
            Unsigned.UnionWith(ids);
        }

        public void Dispose()
        {
            Unsigned.Clear();
            _harmony.UnpatchSelf();
        }

        private static bool Never() => false;

        private static bool Signs(ContractOffer __0) => !Unsigned.Contains(__0.UserId);
    }

    internal sealed class Hold : IDisposable
    {
        public Hold()
        {
            Text("hold");
            Tests.Set(Mod, "QualityPlus", true);
            Tests.Set(Mod, "SellingTheAcademy", true);
        }

        public void Dispose()
        {
            HeldPlaces.Clear();
            Text("release");
        }
    }
}
