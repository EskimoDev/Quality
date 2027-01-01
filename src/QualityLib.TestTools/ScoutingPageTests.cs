using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlayerCareerTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>Clicks on Quality's Scouting page, and compares what it shows with counts made from the game's own data.</summary>
internal static class ScoutingPageTests
{
    private const string Mod = "eskimodev.quality", Option = "Scouting:ScoutingPage";
    private const string Usage = "scoutingpage [staff] [overview|form|contracts] [pick <nick>] [compare <nick> <nick>] or scoutingpage cost";
    private const float Calm = 0.4f; // What was removed is gone with the next frame, and a refresh comes with it.
    private const int RowsOnPage = 18;
    private const int Players = 0, Staff = 1, Overview = 2, Form = 3, Contracts = 4; // The tabs from the top down. Staff have no Form.
    private const int Role = 0, Age = 1, Place = 2, Price = 3, Wage = 4, Situation = 5; // The words of the sentence.
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Register()
    {
        TestCommands.Register("scoutingpage", Usage + ": opens Quality's Scouting page like that, for a picture. Cost: how long drawing it takes. The first number only counts if the page wasn't open since the game started.", Command);

        Test("comes and goes", ComesAndGoes);
        Test("everyone in the right order", Order);
        Test("each word of the sentence", Words);
        Test("sentence lists reach the right edge", SentenceLists);
        Test("what the scout can't judge", Hidden);
        Test("another page asks for a role", Arriving);
        Test("a star on and off", Star);
        Test("an offer on Quality's page and in the game's window", Offer);
        Test("an accepted bid goes on to the contract", Accepted);
        Test("an offer sent behind the page", SentMeanwhile);
        Test("released and listed while it is open", Changes);
        Test("at most so many stars, and a range of a skill", Limits);
        Test("drawn again while typing", Typing);
        Test("what the squad needs", Needs);
        Test("a saved search after loading", Saved);
        Test("comparison", Comparison);
        Test("staff by job", StaffJobs);

        static void Test(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn($"scouting page: {name}", Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    // The page

    private static ScoutingWindow Window => MainWindows._instance._scouting.Cast<ScoutingWindow>();
    private static Transform? Page => Window.transform.Find("QualityPart");

    private static RectTransform[] Starting(string name) =>
        Page is { } page ? page.GetComponentsInChildren<RectTransform>().Where(r => r.name.StartsWith(name)).ToArray() : Array.Empty<RectTransform>();

    private static RectTransform? Find(string name) => Starting(name).FirstOrDefault(r => r.name == name);
    internal static RectTransform Part(string name) => Find(name) ?? throw new TestFailed($"there is no {name} on the page");

    /// <summary>The ids in the table, from the top down.</summary>
    private static string[] Ids() => Starting("Row ").Where(r => r.parent.name == "ScoutingTable").OrderByDescending(r => r.position.y).Select(r => r.name["Row ".Length..]).ToArray();

    private static bool HasQuestionMark(string id) => Texts(Part($"Row {id}")).Contains("?");

    private static IEnumerable<Wait> Press(RectTransform part)
    {
        var button = part.GetComponentInChildren<Button>(true) ?? throw new TestFailed($"{part.name} can't be clicked");
        Check(button.interactable, $"{part.name} is grey");
        button.onClick.Invoke();
        yield return Wait.Pause(Calm);
    }

    internal static IEnumerable<Wait> Press(string name) => Press(Part(name));

    // By their place, as a tab is named after its text.
    private static IEnumerable<Wait> Tab(int index) => Press(Starting("Tab ")[index]);

    internal static IEnumerable<Wait> Open()
    {
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("scouting");
        yield return Shown();
        yield return Wait.Pause(Calm);
    }

    private static Wait Shown() => Wait.Until(() => GamePages.Current == "scouting" && Find("ScoutingTable") != null, "Quality's Scouting page", 10f);

    private static IEnumerable<Wait> Read()
    {
        yield return Wait.Until(() => !Statistics.IsReading, "the numbers from matches", 60f);
        yield return Wait.Pause(Calm);
    }

    /// <summary>Opens the menu of a word and picks the entry with this text.</summary>
    private static IEnumerable<Wait> Choose(int word, string text)
    {
        foreach (var wait in Press(Starting("Word ")[word])) yield return wait;
        var choice = Starting("Choice ").FirstOrDefault(r => Texts(r).Contains(text)) ?? throw new TestFailed($"the menu of word {word + 1} has no entry \"{text}\"");
        foreach (var wait in Press(choice)) yield return wait;
        CheckWord(word, text);
    }

    private static void CheckWord(int word, string text)
    {
        var (words, box) = (Texts(Part("Sentence")), Starting("Word "));
        Same(6, box.Length, "words that can be clicked");
        Check(words.Contains(text), $"word {word + 1} should be \"{text}\", but the sentence is \"{string.Join(" ", words)}\"");
    }

    private static IEnumerable<Wait> Search(string text)
    {
        Page!.GetComponentInChildren<TMP_InputField>().text = text;
        yield return Wait.Pause(2f * Calm);
    }

    private static void Found(int count, int of, string who)
    {
        Check(count > 0 && (count < of || who == "everyone"), $"this career has {count} of {of} {who}, so this proves nothing");
        Same($"{Number(count)} of {Number(of)} found", Texts(Part("Found"))[0], $"how many are found for {who}");
    }

    private static string Number(int value) => value.ToString("N0", Translations.Culture);
    private static string Two(double value) => value.ToString("0.00", Translations.Culture);

    private static object PageObject => GameParts.All.First(p => p.Part == GamePart.Scouting && p.ModId == Mod).Draw.Target!;

    /// <summary>Lets everyone go, only to begin a test or a command with nobody picked.</summary>
    private static IEnumerable<Wait> LetGo()
    {
        ((List<string>)(PageObject.GetType().GetField("_picked", Any) ?? throw new TestFailed("ScoutingPage._picked is gone")).GetValue(PageObject)!).Clear();
        GameParts.Refresh(GamePart.Scouting);
        yield return Wait.Pause(Calm);
    }

    // The game's own data

    private static List<DataPlayer> Everyone() => DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Where(p => !p.Retired).ToList();
    private static List<DataStaff> EveryStaff() => DataStaffs.List.Cast<Il2CppSystem.Collections.Generic.List<DataStaff>>().Snapshot();
    private static bool HasContract(DataPlayer player) => player.Contract is { IsContract: true };
    private static bool IsFree(DataPlayer player) => string.IsNullOrEmpty(player.TeamId) || !HasContract(player);
    private static int PriceOf(DataPlayer player) => HasContract(player) ? PlayerScouting.GetDisplayPrice(player) : 0;
    private static int WageOf(DataPlayer player) => HasContract(player) ? player.Contract.Salary : 0;

    /// <summary>Worked out by hand, so that a mistake in what the page asks the game shows up.</summary>
    private static bool IsHidden(DataPlayer player, int level) => !string.IsNullOrEmpty(player.TeamId) && !DataTeam.IsOwnedByUser(player.TeamId) && (int)player.Rating > level;

    private static int ScoutWith(int skill)
    {
        var scout = DataStaffs.GetMyStaffByRole(StaffRole.Scout);
        SkipIf(scout == null, "the club has no scout");
        scout!.Attributes.SetValue(AttributeType.Playerability, skill, false, false);
        return ScoutingRow.GetScoutAbilityLevel();
    }

    /// <summary>Someone on the open page of the table whom the game lets us bid for.</summary>
    internal static DataPlayer ForAnOffer() => Ids().Select(id => DataPlayers.Get(id))
        .FirstOrDefault(p => ScoutingActions.For(p).Any(a => a.Step == ScoutingStep.Offer && a.WhyNot == null)) ?? throw new TestSkipped("the game allows no bid for anyone at the top of the list");

    // The tests

    private static IEnumerable<Wait> ComesAndGoes()
    {
        foreach (var wait in Open()) yield return wait;
        Check(!GamePartsTests.IsSeen(Window._playerScouting), "the game's own list is still to be seen");

        Set(Mod, Option, false);
        yield return Wait.Pause(Calm);
        Original("with the option off");
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("scouting");
        yield return PageReady("scouting", 0.5f);
        Original("after opening it with the option off");
        Check(Window._playerScouting._searchedUsers.Count > RowsOnPage, "the game's list is empty");

        Set(Mod, Option, true);
        yield return Shown();
        yield return Wait.Pause(Calm);
        try
        {
            GlobalValues.IsTutorial = true;
            GameParts.Refresh();
            yield return Wait.Pause(Calm);
            Original("in the tutorial");
        }
        finally
        {
            GlobalValues.IsTutorial = false;
            GameParts.Refresh();
        }

        static void Original(string when) =>
            Check(Page == null && Window._playerScouting.gameObject.activeInHierarchy && GamePartsTests.IsSeen(Window._playerScouting), $"the game's own page isn't there {when}");
    }

    private static IEnumerable<Wait> Order()
    {
        var everyone = Everyone();
        foreach (var wait in Open()) yield return wait;
        Found(everyone.Count, everyone.Count, "everyone");
        InOrder(everyone.OrderByDescending(p => p.Rating), p => p.Rating, "the best first");
        foreach (var wait in Press("Title Skill")) yield return wait;
        InOrder(everyone.OrderBy(p => p.Rating), p => p.Rating, "the weakest first");
        foreach (var wait in Press("Title Age")) yield return wait;
        InOrder(everyone.OrderBy(p => p.Age), p => p.Age, "the youngest first");
        foreach (var wait in Press("Title Age")) yield return wait;
        InOrder(everyone.OrderByDescending(p => p.Age), p => p.Age, "the oldest first");

        // Several can have the same value, so the values count and not who it is.
        static void InOrder<T>(IEnumerable<DataPlayer> expected, Func<DataPlayer, T> value, string what) =>
            Same(string.Join(" ", expected.Take(RowsOnPage).Select(value)), string.Join(" ", Ids().Select(id => value(DataPlayers.Get(id)))), $"the first page with {what}");
    }

    private static IEnumerable<Wait> Words()
    {
        var level = ScoutWith(10);
        var everyone = Everyone();
        // No contract ends that soon in a new career.
        foreach (var player in everyone.Where(p => !string.IsNullOrEmpty(p.TeamId) && HasContract(p)).Take(3)) player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(3);
        foreach (var wait in Open()) yield return wait;
        foreach (var (word, text, who, fits) in new (int, string, string, Func<DataPlayer, bool>)[]
                 {
                     (Role, "an AWPer", "AWPers", p => p.MainRole == PlayerMainRole.AWPer),
                     (Age, "up to 20", "players up to 20", p => p.Age <= 20),
                     (Place, "Europe", "players from Europe", p => NationalityBarrier.GetRegion(p.Country) == NationalityBarrier.ERegion.EU),
                     (Price, $"up to ${Number(500_000)}", "players up to that price", p => !IsHidden(p, level) && PriceOf(p) <= 500_000),
                     (Wage, $"up to ${Number(20_000)}", "players up to that wage", p => !IsHidden(p, level) && WageOf(p) <= 20_000),
                     (Situation, "free agent", "free agents", IsFree),
                     (Situation, "contract ends within 6 months", "players whose contract ends soon", p => HasContract(p) && ContractHelper.GetContractMonthsRemaining(p) <= 6),
                 })
        {
            foreach (var wait in Choose(word, text)) yield return wait;
            var expected = everyone.Where(fits).ToList();
            Found(expected.Count, everyone.Count, who);
            foreach (var id in Ids()) Check(fits(DataPlayers.Get(id)), $"{DataPlayers.Get(id).Nick} is in the list of {who}");
            foreach (var wait in Press("Clear all")) yield return wait;
            Found(everyone.Count, everyone.Count, "everyone");
        }

        // Two at once.
        foreach (var wait in Choose(Role, "an AWPer")) yield return wait;
        foreach (var wait in Choose(Age, "up to 20")) yield return wait;
        Found(everyone.Count(p => p.MainRole == PlayerMainRole.AWPer && p.Age <= 20), everyone.Count, "AWPers up to 20");
    }

    private static IEnumerable<Wait> SentenceLists()
    {
        foreach (var wait in Open()) yield return wait;
        foreach (var word in new[] { Age, Place })
        {
            foreach (var wait in Press(Starting("Word ")[word])) yield return wait;
            Canvas.ForceUpdateCanvases();
            var list = Part("Sentence menu").GetChild(0).Cast<RectTransform>();
            var row = Part("Choice 0");
            var light = row.GetComponent<Button>().targetGraphic.rectTransform;
            Check(AtRight(row, list) && AtRight(light, list), "the choice and its highlight should reach the list's right edge");
            var bar = list.GetComponentInChildren<Scrollbar>();
            if (word == Age)
            {
                Check(bar == null, "the age list has a scrollbar");
                NativeTests.Press(row, 0.98f);
                yield return Wait.Pause(Calm);
                Check(Find("Sentence menu") == null, "the choice should respond at its right edge");
                continue;
            }

            Check(bar != null && bar.gameObject.activeInHierarchy, "the country list has no visible scrollbar");
            var handle = bar!.handleRect.GetComponentInChildren<Graphic>();
            Check(handle != null && handle.depth > row.GetComponent<Image>().depth && !handle.canvasRenderer.cull, "the handle should be drawn over the choices");
            Check(bar.GetComponent<Graphic>() is { } track && track.color.a == 0f, "the track should be transparent");
            var hit = NativeTests.Hit(NativeTests.Middle(bar.handleRect, 0.5f));
            Check(hit != null && hit.transform.IsChildOf(bar.transform), "the handle can't be reached with the mouse");
        }

        Set(Mod, Option, false);
        yield return Wait.Pause(Calm);
        Check(Find("Sentence menu") == null && GamePartsTests.IsSeen(Window._playerScouting), "the game's Scouting page should be back with the option off");

        static bool AtRight(RectTransform part, RectTransform list) =>
            Mathf.Abs(list.InverseTransformPoint(part.TransformPoint(new Vector3(part.rect.xMax, 0f, 0f))).x - list.rect.xMax) < 0.01f;
    }

    private static IEnumerable<Wait> Hidden()
    {
        var level = ScoutWith(10);
        // One club that fits on a page, with both kinds of players and a name that no other club has in its own.
        var names = DataTeams.ERSTable().Snapshot().Select(t => t.Name ?? "").ToList();
        var club = Everyone().Where(p => !string.IsNullOrEmpty(p.TeamId) && !DataTeam.IsOwnedByUser(p.TeamId) && HasContract(p)).GroupBy(p => p.TeamId)
            .Where(g => g.Count() <= RowsOnPage && g.Count(p => IsHidden(p, level)) >= 2 && g.Count(p => !IsHidden(p, level)) >= 2 && DataTeams.Get(g.Key)?.Name is { Length: > 5 } name
                && names.Count(n => n.Contains(name, StringComparison.OrdinalIgnoreCase)) == 1).FirstOrDefault();
        SkipIf(club == null, "no club has players the scout can judge and others");
        var hidden = club!.Where(p => IsHidden(p, level)).Select(p => p.Id).ToHashSet();

        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Search(DataTeams.Get(club!.Key).Name)) yield return wait;
        Check(club!.All(p => Ids().Contains(p.Id)), "the search for a club doesn't find its players");
        foreach (var player in club!)
            Same(hidden.Contains(player.Id) ? 2 : 0, Texts(Part($"Row {player.Id}")).Count(t => t == "?"), $"question marks for {player.Nick}, rated {player.Rating:0.0} at scout level {level}");

        foreach (var (title, value) in new (string, Func<DataPlayer, int>)[] { ("Wage", WageOf), ("Price", PriceOf) })
            foreach (var down in new[] { true, false })
            {
                foreach (var wait in Press($"Title {title}")) yield return wait;
                var ids = Ids();
                var known = ids.TakeWhile(id => !HasQuestionMark(id)).ToList();
                Check(known.Count > 0 && ids.Skip(known.Count).All(HasQuestionMark), $"the hidden ones aren't last by {title}, {(down ? "highest" : "lowest")} first");
                var values = known.Select(id => value(DataPlayers.Get(id))).ToList();
                Check(values.SequenceEqual(down ? values.OrderByDescending(v => v) : values.OrderBy(v => v)), $"by {title} the order is {string.Join(" ", values)}");
            }

        foreach (var wait in Choose(Price, "up to $10M")) yield return wait;
        var left = Ids();
        Check(!left.Any(hidden.Contains), "a price limit leaves a hidden player in the list");
        foreach (var player in club!.Where(p => !hidden.Contains(p.Id))) Same(PriceOf(player) <= 10_000_000, left.Contains(player.Id), $"{player.Nick} is found up to $10M");
    }

    private static IEnumerable<Wait> Arriving()
    {
        GamePages.Open("training");
        yield return PageReady("training", 0.5f);
        GamePages.FindStaff(StaffRole.Physiotherapist);
        yield return Shown();
        yield return Wait.Pause(Calm);
        CheckWord(Role, "a physiotherapist");
        var staff = EveryStaff();
        Found(staff.Count(s => s.Role == StaffRole.Physiotherapist), staff.Count, "physiotherapists");

        // What a page does that looks for a player. The game wants the role in a box.
        var memory = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(memory, (int)PlayerMainRole.AWPer);
            Window.ShowScoutingWindow(ScoutingType.Players, new Il2CppSystem.Object(IL2CPP.il2cpp_value_box(Il2CppClassPointerStore<PlayerMainRole>.NativeClassPtr, memory)));
        }
        finally { Marshal.FreeHGlobal(memory); }
        yield return Wait.Pause(2f * Calm);
        CheckWord(Role, "an AWPer");
        var everyone = Everyone();
        Found(everyone.Count(p => p.MainRole == PlayerMainRole.AWPer), everyone.Count, "AWPers");
    }

    private static IEnumerable<Wait> Star()
    {
        foreach (var wait in Open()) yield return wait;
        var player = DataPlayers.Get(Ids()[0]);
        SkipIf(DataSavedUsers.IsSaved(player), "the best player has a star already");
        foreach (var wait in Press($"Row {player.Id}")) yield return wait;
        foreach (var wait in Press($"Step {ScoutingStep.Star}")) yield return wait;
        Check(DataSavedUsers.IsSaved(player), "the game has no star for the player");
        Check(Texts(Part($"Row {player.Id}")).Contains("★"), "the row has no star");
        foreach (var wait in Press("Watchlist only")) yield return wait;
        var starred = Everyone().Where(p => DataSavedUsers.IsSaved(p)).ToList();
        Check(Ids().Length == Math.Min(RowsOnPage, starred.Count) && Ids().Contains(player.Id), "Watchlist only doesn't show the players with a star");
        Check(Texts(Page).Contains(starred.Count == 1 ? "1 player" : $"{starred.Count} players"), "the count at the top right isn't the number of players with a star");
        foreach (var wait in Press("Watchlist only")) yield return wait;
        foreach (var wait in Press($"Step {ScoutingStep.Star}")) yield return wait;
        Check(!DataSavedUsers.IsSaved(player), "the game still has the star");
        Check(!Texts(Part($"Row {player.Id}")).Contains("★"), "the row still has a star");
    }

    private static IEnumerable<Wait> Offer()
    {
        ScoutWith(20);
        Set(Mod, "OfferPage", true);
        foreach (var wait in Open()) yield return wait;
        var player = ForAnOffer();
        foreach (var wait in Press($"Row {player.Id}")) yield return wait;
        foreach (var wait in Press($"Step {ScoutingStep.Offer}")) yield return wait;
        yield return DealPageTests.Opened();
        Same(player.Id, OfferWindowTests.Popup._user?.Id, "whom Quality's offer page is for");

        Set(Mod, "OfferPage", false);
        foreach (var wait in Open()) yield return wait;
        foreach (var wait in LetGo()) yield return wait;
        foreach (var wait in Press($"Row {player.Id}")) yield return wait;
        try
        {
            foreach (var wait in Press($"Step {ScoutingStep.Offer}")) yield return wait;
            Check(OfferWindowTests.Popup.gameObject.activeInHierarchy && !ModPages.IsShown, "the game's window for an offer isn't open");
            Same(player.Id, OfferWindowTests.Popup._user?.Id, "whom the game's window is for");
        }
        finally { OfferWindowTests.Popup.gameObject.SetActive(false); }
    }

    private static IEnumerable<Wait> Accepted()
    {
        Set(Mod, "OfferPage", false);
        var id = ContractPageTests.AgreedBid().Offer.UserId;
        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Search(DataPlayers.Get(id).Nick)) yield return wait;
        foreach (var wait in Press($"Row {id}")) yield return wait;
        Check(Find($"Step {ScoutingStep.Offer}") == null, "there is still a button for another bid");
        try
        {
            foreach (var wait in Press($"Step {ScoutingStep.Contract}")) yield return wait;
            Check(PlusOfferTests.Popup.gameObject.activeInHierarchy, "the window for the contract isn't open");
            Same(id, PlusOfferTests.Popup._user?.Id, "whom the window is for");
        }
        finally { PlusOfferTests.Popup.gameObject.SetActive(false); }
    }

    private static IEnumerable<Wait> SentMeanwhile()
    {
        ScoutWith(20);
        DataFinances.TransferBudget = 5_000_000;
        foreach (var wait in Open()) yield return wait;
        var player = ForAnOffer();
        foreach (var wait in Press($"Row {player.Id}")) yield return wait;
        ContractEngine.Instance.CreateTransferOffer(player, TypeContract.FULLTIME, 0, 100_000, GlobalValues.CurrentDate.AddDays(20), false);
        SkipIf(!DataOffers.HasActiveNegotiations(player), "the game didn't send the bid");
        foreach (var wait in Press($"Step {ScoutingStep.Offer}")) yield return wait;
        Check(!Part($"Step {ScoutingStep.Offer}").GetComponentInChildren<Button>(true).interactable, "the button for a second bid isn't grey");
    }

    private static IEnumerable<Wait> Changes()
    {
        var ours = GlobalValues.DataTeam.GetAllPlayers().Snapshot().Where(p => HasContract(p) && !ContractEngine.IsOnLoan(p) && !DataOffers.IsInPriceList(p)
            && MarketBook.MayStartListing(p) == MarketVerdict.Allowed).OrderBy(p => p.Age).Take(2).ToList();
        SkipIf(ours.Count < 2, "the game lets us list fewer than two players");
        var (released, listed) = (ours[0], ours[1]);
        listed.WantsTransfer = false;
        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Tab(Contracts)) yield return wait;

        foreach (var wait in Search(listed.Nick)) yield return wait;
        Check(MarketBook.List(listed), "the game didn't list the player");
        yield return Wait.Pause(2f * Calm);
        Check(Texts(Part($"Row {listed.Id}")).Contains("listed"), "the row doesn't say that the player is listed");
        DataOffers.MarkPricelistLoanListing(listed.Id);
        foreach (var wait in Open()) yield return wait;
        Check(Texts(Part($"Row {listed.Id}")).Contains("for loan"), "a player listed for a loan isn't shown as one");

        foreach (var wait in Search(released.Nick)) yield return wait;
        ContractEngine.Instance.FirePlayer(released);
        yield return Wait.Pause(2f * Calm);
        Check(Texts(Part($"Row {released.Id}")).Contains("free agent"), "the row doesn't say that the player is free");
        Same(0, ScoutingPeople.Everyone(false).First(p => p.Id == released.Id).Wage, "the wage of a released player");
    }

    private static IEnumerable<Wait> Limits()
    {
        var everyone = Everyone();
        var stars = everyone.Count(p => p.Rating / 4f <= 3f && p.Potential * 5f >= 4f);
        Check(stars > 0 && stars < everyone.Count, "this career has nobody to tell apart by stars");
        Same(stars, ScoutingPeople.Find(new() { RatingStarsTo = 3f, PotentialStarsFrom = 4f }).People.Count, "players of up to 3 stars who can reach 4");

        const string field = "8-14";
        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Press("More conditions")) yield return wait;
        try
        {
            var input = Overlay.Root.GetComponentsInChildren<TMP_InputField>(true).Last();
            input.text = field;
            input.onEndEdit.Invoke(field);
            yield return Wait.Pause(Calm);
            Same(field, Overlay.Root.GetComponentsInChildren<TMP_InputField>(true).Last().text, "the range of the last skill");
        }
        finally { ModMenu.Close(); }
        yield return Wait.Pause(2f * Calm);
        Check(Texts(Part("Found"))[0] != $"{Number(everyone.Count)} of {Number(everyone.Count)} found", "a range of a skill leaves nobody out");
    }

    private static IEnumerable<Wait> Typing()
    {
        foreach (var wait in Open()) yield return wait;
        var field = Page!.GetComponentInChildren<TMP_InputField>();
        field.ActivateInputField();
        yield return Wait.Until(() => field.isFocused, "focus on the search field", 3f);
        field.text = "ab";
        field.caretPosition = 1;
        yield return Wait.Pause(0.05f);
        GameParts.Refresh(GamePart.Scouting);
        yield return Wait.Pause(Calm);
        var now = Page!.GetComponentInChildren<TMP_InputField>();
        Check(now != field, "the page wasn't drawn again, so this proves nothing");
        Check(now.isFocused, "the search field lost the focus");
        Same(("ab", 1), (now.text, now.caretPosition), "the text and the place of the caret");
    }

    private static IEnumerable<Wait> Needs()
    {
        var starters = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot();
        Same(5, starters.Count, "starters before the test");
        SkipIf(starters.Any(p => !HasContract(p)), "a starter has no contract");
        DataOffers.ContractTransfers.Clear(); // Someone who is agreed takes a place.
        foreach (var player in starters)
        {
            player.Contract.EndDate = GlobalValues.CurrentDate.AddMonths(22);
            (player.MainRole, player.IsIGL) = (PlayerMainRole.Rifler, false);
        }
        starters[0].MainRole = PlayerMainRole.AWPer;
        starters[1].IsIGL = true;
        var level = ScoutWith(10);
        foreach (var wait in Open()) yield return wait;
        Check(!Rows().Any(r => r.Contains("missing") || r.Any(t => t.StartsWith("Contract ends"))), "a full squad with long contracts needs someone");

        starters[0].MainRole = PlayerMainRole.Rifler;
        starters[2].Contract.EndDate = GlobalValues.CurrentDate.AddDays(52);
        SkipIf(ScoutWith(20) == level, "the scout's level didn't change"); // The library keeps the roles for the day, until the scout sees more.
        foreach (var wait in Open()) yield return wait;
        Check(Rows()[0].Contains(starters[2].Nick) && Rows()[0].Contains("52 days"), $"the contract that ends isn't at the top: {string.Join(" | ", Rows()[0])}");
        var at = Array.FindIndex(Rows(), r => r.Contains("AWPer") && r.Contains("missing"));
        Check(at > 0, "nothing says that the AWPer is missing");
        foreach (var wait in Press($"Need {at}")) yield return wait;
        CheckWord(Role, "an AWPer");
        CheckWord(Situation, "within our budget");
        Check(Ids().All(id => DataPlayers.Get(id).MainRole == PlayerMainRole.AWPer), "the search for the need shows others, too");

        static string[][] Rows() => Starting("Need ").Select(r => Texts(r)).ToArray();
    }

    private static IEnumerable<Wait> Saved()
    {
        const string name = "an AWPer, aged up to 20";
        var everyone = Everyone();
        var expected = everyone.Count(p => p.MainRole == PlayerMainRole.AWPer && p.Age <= 20);
        try
        {
            foreach (var wait in Open()) yield return wait;
            foreach (var wait in Choose(Role, "an AWPer")) yield return wait;
            foreach (var wait in Choose(Age, "up to 20")) yield return wait;
            foreach (var wait in Press("Saved searches")) yield return wait;
            Same(0, Buttons(), "saved searches before the test");
            ModesTests.Click("Save this search");
            yield return Wait.Pause(Calm);
            Same(2, Buttons(), "buttons to open and to delete the new search");
            ModMenu.Close();
            yield return Wait.Pause(Calm);

            var slot = SlotController.CurrentSlot;
            SaveNow();
            foreach (var wait in Load(slot)) yield return wait;
            foreach (var wait in Open()) yield return wait;
            Found(everyone.Count, everyone.Count, "everyone"); // The sentence itself is new again.
            foreach (var wait in Press("Saved searches")) yield return wait;
            ModesTests.Click(name);
            yield return Wait.Pause(Calm);
            Check(!ModMenu.IsOpen, "the window stays open");
            CheckWord(Role, "an AWPer");
            CheckWord(Age, "up to 20");
            Found(expected, everyone.Count, "AWPers up to 20");

            foreach (var wait in Press("Saved searches")) yield return wait;
            Overlay.Root.GetComponentsInChildren<Button>().Last(b => b.name == name).onClick.Invoke();
            yield return Wait.Pause(Calm);
            Same(0, Buttons(), "saved searches after deleting the only one");
        }
        finally { ModMenu.Close(); }

        static int Buttons() => Overlay.Root.GetComponentsInChildren<Button>().Count(b => b.name == name);
    }

    private static IEnumerable<Wait> Comparison()
    {
        foreach (var wait in Open()) yield return wait;
        // Early in a career hardly anyone has played, so take those who have played most.
        foreach (var wait in Tab(Form)) yield return wait;
        foreach (var wait in Read()) yield return wait;
        foreach (var wait in Press("Title Maps")) yield return wait;
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var lines = Statistics.In(new(today.AddMonths(-3), today)).Players; // What the page starts with.
        var two = Ids().Where(id => lines.TryGetValue(id, out var line) && line.Stats.Rounds > 0 && line.Stats.Deaths > 0 && !DataTeam.IsOwnedByUser(DataPlayers.Get(id).TeamId ?? "")).Take(2).ToArray();
        SkipIf(two.Length < 2, "nobody at another club has played in the last three months");
        foreach (var id in two)
            foreach (var wait in Press($"Row {id}")) yield return wait;

        Numbers("EMTV rating", s => Two(s.Rating));
        Numbers("K/D", s => Two((double)s.Kills / s.Deaths));
        Check(two.All(id => Texts(Part("ScoutingSide")).Contains(DataPlayers.Get(id).Nick)), "the panel doesn't show both nicks");
        foreach (var wait in Press("Back")) yield return wait;
        Check(Find("Full comparison") == null && Find($"Step {ScoutingStep.Profile}") != null, "Back doesn't show the first player alone");

        void Numbers(string label, Func<PlayerStats, string> write)
        {
            var text = Part("ScoutingSide").GetComponentsInChildren<TMP_Text>().FirstOrDefault(t => t.text == label) ?? throw new TestFailed($"the comparison has no row {label}");
            var row = Texts(text.transform.parent);
            Same($"{write(lines[two[0]].Stats)} {write(lines[two[1]].Stats)}", $"{row[0]} {row[1]}", label);
        }
    }

    private static IEnumerable<Wait> StaffJobs()
    {
        var lawyer = DataStaffs.GetMyStaffByRole(StaffRole.Lawyer);
        if (lawyer != null) lawyer.Role = StaffRole.None;
        try
        {
            var staff = EveryStaff();
            foreach (var wait in Open()) yield return wait;
            foreach (var wait in Tab(Staff)) yield return wait;
            Found(staff.Count, staff.Count, "everyone");
            foreach (var wait in Choose(Role, "an event manager")) yield return wait;
            Found(staff.Count(s => s.Role == StaffRole.EventManager), staff.Count, "event managers");
            Check(Ids().All(id => DataStaffs.Get(id).Role == StaffRole.EventManager && Texts(Part($"Row {id}")).Contains("Event Manager")), "a row isn't an Event Manager");

            var free = Starting("Need ").FirstOrDefault(r => Texts(r).Contains("Lawyer") && Texts(r).Contains("missing")) ?? throw new TestFailed("Our staff doesn't say that the lawyer is missing");
            foreach (var wait in Press(free)) yield return wait;
            CheckWord(Role, "a lawyer");
            Found(staff.Count(s => s.Role == StaffRole.Lawyer), staff.Count, "lawyers");
        }
        finally { if (lawyer != null) lawyer.Role = StaffRole.Lawyer; }
    }

    // The command

    private static IEnumerable<Wait> Command(string[] words)
    {
        // A career that was just loaded can still ask about Quality Plus, and that window covers the way to the page.
        if (MenuWindow.Current?.Page is { IsWindow: true, Title: "Quality Plus" })
        {
            ModesTests.Click("Close"); // It says "Not here".
            yield return Wait.Pause(Calm);
        }
        if (words.Length == 1 && words[0] == "cost")
        {
            foreach (var wait in Cost()) yield return wait;
            yield break;
        }
        var (staff, tab, nicks) = (false, Overview, new List<string>());
        for (var i = 0; i < words.Length; i++)
            switch (words[i])
            {
                case "staff": staff = true; break;
                case "overview": tab = Overview; break;
                case "form": tab = Form; break;
                case "contracts": tab = Contracts; break;
                case "pick" when i + 1 < words.Length: nicks.Add(words[++i]); break;
                case "compare" when i + 2 < words.Length: nicks.AddRange(new[] { words[++i], words[++i] }); break;
                default: throw new TestFailed("use " + Usage);
            }
        if (staff && (tab == Form || nicks.Count > 1)) throw new TestFailed("staff have no form and no comparison");
        foreach (var wait in Open()) yield return wait;
        foreach (var wait in Tab(staff ? Staff : Players)) yield return wait;
        foreach (var wait in Tab(staff && tab == Contracts ? Form : tab)) yield return wait; // The tab after Overview.
        foreach (var wait in Press("Clear all")) yield return wait;
        foreach (var wait in LetGo()) yield return wait;
        foreach (var nick in nicks)
        {
            // Staff have a full name, and one word of it is enough.
            var people = ScoutingPeople.Everyone(staff);
            var person = people.FirstOrDefault(p => string.Equals(p.Nick, nick, StringComparison.OrdinalIgnoreCase))
                ?? (staff ? people.FirstOrDefault(p => p.Nick.Contains(nick, StringComparison.OrdinalIgnoreCase)) : null) ?? throw new TestFailed($"nobody is called {nick}");
            if (Find($"Row {person.Id}") == null)
                foreach (var wait in Search(person.Nick)) yield return wait;
            foreach (var wait in Press($"Row {person.Id}")) yield return wait;
            foreach (var wait in Search("")) yield return wait;
        }
        if (!staff)
            foreach (var wait in Read()) yield return wait;
    }

    private static readonly List<double> Drawn = new(), Asked = new();
    private static bool _isTimed;

    private static void Began(out long __state) => __state = Stopwatch.GetTimestamp();
    private static void Drew(long __state) => Drawn.Add(Since(__state));
    private static void Showed(long __state) => Asked.Add(Since(__state));
    private static double Since(long began) => (Stopwatch.GetTimestamp() - began) * 1000d / Stopwatch.Frequency;

    /// <summary>Only what Quality does. The game goes through everyone for its own page before that, with or without ours.</summary>
    private static IEnumerable<Wait> Cost()
    {
        const int times = 10;
        if (!_isTimed)
        {
            var harmony = new Harmony(Plugin.Id + ".scoutingpagecost");
            foreach (var (name, ended) in new[] { ("Draw", nameof(Drew)), ("Show", nameof(Showed)) })
                harmony.Patch(AccessTools.Method(AccessTools.TypeByName("Quality.ScoutingPage"), name) ?? throw new TestFailed($"Quality.ScoutingPage.{name} is gone"),
                    prefix: new HarmonyMethod(typeof(ScoutingPageTests), nameof(Began)), postfix: new HarmonyMethod(typeof(ScoutingPageTests), ended));
            _isTimed = true;
        }
        var opened = new List<double>();
        for (var i = 0; i <= times; i++)
        {
            Drawn.Clear();
            foreach (var wait in Open()) yield return wait;
            Check(Drawn.Count > 0, "the page wasn't drawn");
            if (i == 0) TestCommands.Print($"first opening {Drawn[0]:0.0} ms, drawn {Drawn.Count} times");
            else opened.Add(Drawn[0]);
        }
        Print($"{times} later openings", opened);

        foreach (var title in new[] { "Skill", "Club", "Price" })
        {
            Asked.Clear();
            for (var i = 0; i < times; i++)
                foreach (var wait in Press($"Title {title}")) yield return wait;
            Check(Asked.Count > 0, "a click on a title didn't ask again");
            Print($"{Asked.Count} changes of the order by {title}", Asked);
        }

        static void Print(string what, List<double> spent)
        {
            var sorted = spent.OrderBy(ms => ms).ToList();
            TestCommands.Print($"{what}: {sorted[sorted.Count / 2]:0.0} ms in the middle, {sorted[^1]:0.0} ms at most");
        }
    }
}
