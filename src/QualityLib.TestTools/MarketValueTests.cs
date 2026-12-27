using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.PlusOfferTests;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The market value beside Potential on the Attributes tab of a player's page, measured where it is drawn.</summary>
internal static class MarketValueTests
{
    private const string Mod = "eskimodev.quality";

    internal static void Register()
    {
        TestCommands.Register("playervalue", "playervalue [clause|character]: opens the page of one of your players, with a made-up release clause, or with a character that is known, if you like. Changes the open career.", Command);
        Add("market value on the player's pages", Pages);
        Add("market value beside a full page", Crowded);
        Add("market value with long words", LongWords);
        Add("release clause under the market value", Clause);

        static void Add(string name, Func<IEnumerable<Wait>> run) => Tests.BuiltIn("player page: " + name, Mod, () => LoanContractDateTests.WithCleanCareer(run), fresh: true);
    }

    private static IEnumerable<Wait> Command(string[] words)
    {
        Check(InCareer, "open a test career first");
        if (words.Length > 0 && words[0] is not ("clause" or "character")) TestCommands.Fail("use playervalue, playervalue clause or playervalue character");
        ModMenu.Close();
        Set(Mod, "MarketValue", true);
        On(PlusClauseTests.Clauses);
        var player = Renewing();
        if (words.Length > 0) PlusClauseTests.Clause(player, player.TransferCost * 5 / 4);
        if (words.FirstOrDefault() == "character")
        {
            PersonTests.Enable();
            foreach (var trait in new[] { "Roots", "Aim", "Word", "Voice" }) TrainingPageTests.Ask("PersonCharacter", "Learn", player.Id, TrainingPageTests.Choice("PersonTrait", trait));
        }
        foreach (var wait in Open(player)) yield return wait;
        yield return Wait.Pause(1f); // The photo loads by itself.
    }

    private static IEnumerable<Wait> Pages()
    {
        Set(Mod, "MarketValue", true);
        // Your own, one the scout can judge, and one they can't, if there is one. Then the first one again.
        var others = Experiments.Players().Where(p => !p.Retired && !p.WillRetire).ToList();
        var mine = GlobalValues.DataTeam.GetMainSquadPlayers().Snapshot().First();
        var players = new[] { mine, others.FirstOrDefault(p => MarketValue.Of(p) != null), others.FirstOrDefault(p => MarketValue.Of(p) == null), mine };
        foreach (var player in players.Where(p => p != null).Select(p => p!))
        {
            foreach (var wait in Open(player)) yield return wait;
            var shown = Words(player, "Value");
            CheckPlace(player, $"on the page of {player.Nick}");
            Check(!IsShown(player, "ClauseHeading") && !IsShown(player, "Sum"), $"{player.Nick}, who has no release clause, shows one");
            var page = PageOf(player);
            page._transferButton.GetComponentInChildren<Button>(true).onClick.Invoke();
            yield return Wait.Pause(0.3f);
            var price = page._transfer.Cast<PlayerTransferWindow>()._priceTxt.text;
            var expected = price.Contains('?') ? "?" : $"${price}";
            Same(expected, shown, $"the value on the page of {player.Nick}, whose Transfer tab says {price}");
            foreach (var wait in PlayerCareerTests.OpenCareer(player, "Rating")) yield return wait;
            var texts = PlayerCareerTests.Texts(PlayerCareerTests.Parts("Profile").FirstOrDefault());
            var at = Array.IndexOf(texts, "Market value");
            Check(at >= 0 && at + 1 < texts.Length && texts[at + 1] == expected, $"the market value at the top of the career of {player.Nick}: {string.Join(" | ", texts)}");
        }

        // The page is filled in before its first tab is switched on, so coming from another tab must not move anything.
        foreach (var wait in Open(mine)) yield return wait;
        var there = players[1] ?? mine;
        foreach (var wait in Open(there)) yield return wait;
        var usual = Drawn(Caption(there, "Heading"));
        foreach (var wait in Open(mine)) yield return wait;
        PageOf(mine)._transferButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(0.3f);
        foreach (var wait in Open(there)) yield return wait;
        var after = Drawn(Caption(there, "Heading"));
        Check(Math.Abs(usual.xMin - after.xMin) < 1f && Math.Abs(usual.center.y - after.center.y) < 1f && Math.Abs(usual.width - after.width) < 1f,
            $"the heading is at {after} after the Transfer tab, and at {usual} otherwise");

        var retired = others.First();
        foreach (var wait in Open(mine)) yield return wait;
        try
        {
            retired.Retired = true;
            foreach (var wait in Open(retired)) yield return wait;
            Same(0, Shown(retired).Length, "words of the section for a retired player");
        }
        finally { retired.Retired = false; }

        foreach (var wait in Open(mine)) yield return wait;
        Set(Mod, "MarketValue", false);
        foreach (var wait in Open(mine)) yield return wait;
        Same(0, Shown(mine).Length, "words of the section with the option off");
        Set(Mod, "MarketValue", true);
        foreach (var wait in Open(mine)) yield return wait;
        CheckPlace(mine, "with the option on again");
    }

    private static IEnumerable<Wait> Crowded()
    {
        Set(Mod, "MarketValue", true);
        // A player outside every academy, under contract, whose trophies can be made up.
        var fitting = Experiments.Players().Where(p => !p.Retired && p.Contract is { IsContract: true } && DataTeams.Get(p.TeamId) is { IsAcademy: false }
            && PlayerStatsDatabase.Get(p.Id) != null).ToList();
        SkipIf(fitting.Count == 0, "the game has no trophies of any player");
        var player = fitting.FirstOrDefault(p => MarketValue.Of(p) != null) ?? fitting[0];
        var (team, stats) = (DataTeams.Get(player.TeamId), PlayerStatsDatabase.Get(player.Id));
        var (retires, honours, name) = (player.WillRetire, stats._careerHonours, team.Name);
        try
        {
            team.IsAcademy = true;
            team.Name = "The Very Long Named Electronic Sports Club Of The Northern Lands";
            player.WillRetire = true;
            stats._careerHonours = new();
            for (var i = 0; i < 12; i++)
                stats._careerHonours.Add(new CareerHonour { TournamentId = $"test{i}", TournamentName = "Test Major", LogoKey = "", Year = Seasons.ThisYear - i, Tier = TournamentType.Major, Place = 1 });
            foreach (var wait in Open(player)) yield return wait;
            CheckPlace(player, "with trophies, a long club name and both notices");
            // And with a release clause, on the same full page.
            static string? Fact(DataPlayer _) => "Release clause\n$2.7M";
            MarketValue.Beside += Fact;
            try
            {
                foreach (var wait in Open(player)) yield return wait;
                CheckPlace(player, "on a full page with a release clause");
            }
            finally { MarketValue.Beside -= Fact; }
        }
        finally
        {
            (team.IsAcademy, team.Name, player.WillRetire, stats._careerHonours) = (false, name, retires, honours);
        }
    }

    private static IEnumerable<Wait> LongWords()
    {
        Set(Mod, "MarketValue", true);
        On(PlusClauseTests.Clauses);
        var player = Renewing();
        PlusClauseTests.Clause(player, 123_456_789);
        var language = Translations.Language;
        try
        {
            // Every text of the mods is a good third longer in it.
            Translations.Language = Translations.Pretend;
            foreach (var wait in Open(player)) yield return wait;
            foreach (var heading in new[] { "Heading", "ClauseHeading" })
            {
                var caption = Caption(player, heading);
                Check(caption.text.Contains('~'), $"the heading isn't in the made-up language: {caption.text}");
                Check(caption.fontSize >= 12f, $"the heading is too small to read: {caption.fontSize}");
            }
            CheckPlace(player, "in the made-up language");
        }
        finally { Translations.Language = language; }
    }

    private static IEnumerable<Wait> Clause()
    {
        Set(Mod, "MarketValue", true);
        On(PlusClauseTests.Clauses);
        var player = Renewing();
        var other = PlusTests.Players(20).First(p => p.Id != player.Id);
        const int price = 2_700_000;
        PlusClauseTests.Clause(player, price);
        // The heading of the clause is made for the first time, after another player's Transfer tab.
        foreach (var wait in Open(other)) yield return wait;
        if (Section(other).Find("ClauseHeading") is { } old && old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
        PageOf(other)._transferButton.GetComponentInChildren<Button>(true).onClick.Invoke();
        yield return Wait.Pause(0.3f);
        foreach (var wait in Open(player)) yield return wait;
        Check(Caption(player, "ClauseHeading").text.Contains("Release clause"), $"the heading of the clause: {Caption(player, "ClauseHeading").text}");
        Same($"${StaticEngine.FormatNumber(price)}", Words(player, "Sum"), "the sum of the clause");
        CheckPlace(player, "with a release clause");

        foreach (var wait in Open(other)) yield return wait;
        Check(!IsShown(other, "ClauseHeading") && !IsShown(other, "Sum"), "a player without a release clause shows one");
        foreach (var wait in Open(player)) yield return wait;
        CheckPlace(player, "after going to another player and back");

        // A fact without a line break has no heading.
        static string? OneLine(DataPlayer _) => "one line";
        MarketValue.Beside += OneLine;
        try
        {
            foreach (var wait in Open(other)) yield return wait;
            Same("one line", Words(other, "Sum"), "a fact without a line break");
            Check(!IsShown(other, "ClauseHeading"), "a fact without a line break has a heading");
        }
        finally { MarketValue.Beside -= OneLine; }

        Set(Mod, "MarketValue", false);
        foreach (var wait in Open(player)) yield return wait;
        Check(!IsShown(player, "Value") && !IsShown(player, "Heading"), "the market value is left over with the option off");
        CheckPlace(player, "with the market value off");
    }

    private static IEnumerable<Wait> Open(DataPlayer player)
    {
        foreach (var wait in PlayerCareerTests.OpenProfile(player)) yield return wait;
        yield return Wait.Pause(0.5f);
    }

    private static Player PageOf(DataPlayer player) => Active<Player>().First(p => p._player?.Id == player.Id);

    private static PlayerOverview Tab(DataPlayer player) => PageOf(player)._overview.Cast<PlayerOverview>();

    private static Transform Section(DataPlayer player)
    {
        var sections = Tab(player).GetComponentsInChildren<RectTransform>(true).Where(r => r.name == MarketValue.Name).ToArray();
        Same(1, sections.Length, $"sections for the market value on the page of {player.Nick}");
        return sections[0];
    }

    /// <summary>The words of the section the player can see.</summary>
    private static TMP_Text[] Shown(DataPlayer player) => Tab(player).GetComponentsInChildren<RectTransform>(true).Where(r => r.name == MarketValue.Name)
        .SelectMany(r => r.GetComponentsInChildren<TMP_Text>(true)).Where(t => t.gameObject.activeInHierarchy && !string.IsNullOrWhiteSpace(t.text)).ToArray();

    private static string Words(DataPlayer player, string part) =>
        Section(player).Find(part) is { } found && found != null && found.gameObject.activeInHierarchy ? found.GetComponent<TMP_Text>().text : "";

    private static TMP_Text Caption(DataPlayer player, string heading) => Section(player).Find(heading).GetComponentsInChildren<TMP_Text>().Last(t => t.text.Any(char.IsLetter));

    private static bool IsShown(DataPlayer player, string part) => Section(player).Find(part) is { } found && found != null && found.gameObject.activeInHierarchy;

    private static void CheckPlace(DataPlayer player, string when)
    {
        Canvas.ForceUpdateCanvases();
        var (tab, section) = (Tab(player), Section(player));
        var unit = section.lossyScale.x;
        var stars = Drawn(tab._potential);
        var others = tab.GetComponentsInChildren<TMP_Text>().Where(t => !t.transform.IsChildOf(section) && !string.IsNullOrWhiteSpace(t.text))
            .Select(t => (t.text, At: Drawn(t))).ToList();
        var strips = tab._reputationBackGos.Where(g => g != null && g.activeInHierarchy).Select(g => Drawn(g.GetComponent<RectTransform>())).ToList();
        Check(strips.Count > 0, $"the Reputation strip wasn't found {when}");
        // The game's two headings: the words above the stars, and the ones between the stars and the strip that start there too.
        var potential = others.Where(o => o.At.center.y > stars.center.y && o.At.xMin < stars.xMax && o.At.xMax > stars.xMin).OrderBy(o => o.At.center.y).First().At;
        var reputation = others.Where(o => o.At.center.y < stars.yMin && o.At.center.y > strips.Max(s => s.yMax) && Math.Abs(o.At.xMin - potential.xMin) < 40f * unit)
            .OrderBy(o => o.At.center.y).First().At;

        var groups = new List<(string Name, Rect Heading, Rect Number)>();
        foreach (var (heading, number) in new[] { ("Heading", "Value"), ("ClauseHeading", "Sum") })
        {
            var found = section.Find(heading);
            var shown = found != null && found.gameObject.activeInHierarchy;
            Same(shown, Words(player, number) != "", $"a heading and its number come together: {number} {when}");
            if (!shown) continue;
            var at = found!.GetComponentsInChildren<Graphic>().Where(g => g.enabled && g.color.a > 0f && Has(g)).Select(g => Drawn(g)).Aggregate(Union);
            var text = section.Find(number).GetComponent<TMP_Text>();
            Check(text.color == Look.Text && (text.fontStyle & FontStyles.Bold) != 0 && text.fontSize > Caption(player, heading).fontSize, $"the {number} isn't white, bold and large {when}");
            groups.Add((number, at, Drawn(text)));
        }
        Check(groups.Count > 0, $"there is nothing {when}");

        foreach (var (name, heading, number) in groups)
        {
            if (groups.Count == 1) Check(Math.Abs(number.center.x - heading.center.x) < 3f * unit, $"the {name} isn't in the middle under its heading {when}");
            Check(heading.center.y > number.center.y, $"the heading isn't above the {name} {when}");
            var line = name == "Value" ? potential : reputation;
            // The clause may be a little higher, to stay clear of the strip.
            var higher = heading.center.y - line.center.y;
            Check(higher > -5f * unit && higher < (name == "Value" ? 5f : 16f) * unit, $"the heading of the {name} isn't on the line of the game's {when}: {higher / unit}");
            if (name == "Value") Check(Math.Abs(number.center.y - stars.center.y) < 8f * unit, $"the value isn't on the line of the stars {when}");
            Check(others.Any(o => o.At.xMin > stars.xMax) && heading.xMin > stars.xMax && number.xMin > stars.xMax, $"the {name} isn't between the stars and the radar {when}");
            foreach (var at in new[] { heading, number })
            {
                Check(!at.Overlaps(stars), $"the {name} is over the stars {when}");
                foreach (var other in others) Check(!at.Overlaps(other.At), $"the {name} is over \"{other.text}\" {when}");
                foreach (var strip in strips) Check(!at.Overlaps(strip), $"the {name} is over the Reputation strip {when}");
            }
        }
        if (groups.Count == 2)
        {
            Check(Math.Abs(groups[0].Heading.xMin - groups[1].Heading.xMin) < 2f * unit, $"the headings don't start at the same place {when}");
            var (words, sums) = (Union(groups[0].Heading, groups[1].Heading), Union(groups[0].Number, groups[1].Number));
            Check(Math.Abs(groups[0].Number.xMin - groups[1].Number.xMin) < 0.5f * unit, $"the dollar signs aren't in one line {when}: {groups[0].Number.xMin / unit} and {groups[1].Number.xMin / unit}");
            Check(Math.Abs(sums.center.x - words.center.x) < 3f * unit, $"the numbers aren't in the middle under the headings {when}");
            Check(Math.Abs(Caption(player, "Heading").fontSize - Caption(player, "ClauseHeading").fontSize) < 0.1f, $"the headings aren't the same size {when}");
            Check(!groups[1].Heading.Overlaps(groups[0].Number), $"the clause is over the market value {when}");
        }

        static bool Has(Graphic graphic) => graphic.TryCast<TMP_SubMeshUI>() == null && (graphic.TryCast<TMP_Text>() is not { } text || !string.IsNullOrWhiteSpace(text.text));
        static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Math.Min(a.xMin, b.xMin), Math.Min(a.yMin, b.yMin), Math.Max(a.xMax, b.xMax), Math.Max(a.yMax, b.yMax));
    }

    private static Rect Drawn(RectTransform part) => Between(part, part.rect.min, part.rect.max);

    /// <summary>Where something is on the screen: the letters of a text, not the box around them.</summary>
    private static Rect Drawn(Graphic graphic)
    {
        if (graphic.TryCast<TMP_Text>() is not { } text) return Drawn(graphic.rectTransform);
        text.ForceMeshUpdate();
        var letters = text.textBounds;
        return Between(text.rectTransform, letters.min, letters.max);
    }

    private static Rect Between(Transform part, Vector3 low, Vector3 high)
    {
        var (from, to) = (part.TransformPoint(low), part.TransformPoint(high));
        return Rect.MinMaxRect(from.x, from.y, to.x, to.y);
    }
}
