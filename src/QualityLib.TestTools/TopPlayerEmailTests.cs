using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static QualityLib.TestTools.BuiltInCommands;
using static QualityLib.TestTools.Tests;

namespace QualityLib.TestTools;

/// <summary>The cards in the game's emails about the yearly top 20. The game chooses the players and writes the emails itself.</summary>
internal static class TopPlayerEmailTests
{
    private const string Mod = "eskimodev.quality", Plain = "Test top 20: an ordinary email";

    internal static void Register()
    {
        Tests.BuiltIn("top 20 email: the four cards", Mod, () => RealTop(Cards), fresh: true);
        Tests.BuiltIn("top 20 email: many trophies", Mod, () => RealTop(ManyTrophies), fresh: true);
        Tests.BuiltIn("top 20 email: the best rankings", Mod, () => RealTop(Rankings), fresh: true);
        Tests.BuiltIn("top 20 email: opened again, and other emails", Mod, () => RealTop(Again), fresh: true);
        Tests.BuiltIn("top 20 email: the option", Mod, () => RealTop(Option), fresh: true);
        Tests.BuiltIn("top 20 email: places still to come", Mod, () => RealTop(StillToCome), fresh: true);
        Tests.BuiltIn("top 20 email: a card that fails", Mod, () => RealTop(Failing), fresh: true);
        TestCommands.Register("top20email", "top20email <place> [trophies] [MVP awards]: opens the email about this place in the newest top 20. Without one yet, the game makes this year's early, and with numbers the player gets that many made-up wins, so don't save afterwards.", Show);
    }

    private static IEnumerable<Wait> Show(string[] a)
    {
        if (a.Length == 0 || !int.TryParse(a[0], out var place) || place is < 1 or > 20) throw new TestFailed("give a place from 1 to 20");
        var wins = a.Skip(1).Select(n => int.TryParse(n, out var count) && count is >= 0 and <= 50 ? count : throw new TestFailed("give 0 to 50 trophies and MVP awards")).ToArray();
        var engine = PlayerOfYearEngine.Instance;
        if (engine._topIds is not { Count: > 0 } || engine._frozenScores is not { Count: > 0 }) engine.FreezeTop(Seasons.ThisYear);
        Check(engine._topIds.Count >= place, $"the top 20 has only {engine._topIds.Count} players");
        engine._emailsSent = Math.Max(engine._emailsSent, 21 - place);
        var email = Send(place);
        if (wins.Length > 0) Win(email, wins[0], wins.Length > 1 ? wins[1] : 0);
        foreach (var wait in Inbox()) yield return wait;
        foreach (var wait in Click(email)) yield return wait;
        yield return Wait.Pause(1.5f); // The caster and the game's intro.
        TestCommands.Print($"#{place} {DataPlayers.Get(engine._topIds[place - 1])?.Nick}, {engine._frozenYear}");
    }

    internal static IEnumerable<Wait> RealTop(Func<PlayerOfYearEngine, IEnumerable<Wait>> run)
    {
        foreach (var wait in StatsTests.Played(_ => { }, toTheEnd: true)) yield return wait;
        var engine = PlayerOfYearEngine.Instance;
        var before = (engine._frozenYear, engine._topIds, engine._emailsSent, engine._frozenScores, engine._topHistory);
        try
        {
            engine._topHistory = new();
            engine.FreezeTop(Seasons.ThisYear);
            engine._emailsSent = 20;
            Check(engine._topIds.Count >= 5, "the game chose fewer than five players");
            foreach (var wait in run(engine)) yield return wait;
        }
        finally
        {
            Emails.Delete(e => e.Subject == Plain || e.Content?.TryCast<PlayerOfYearAwardContent>()?.Year == Seasons.ThisYear);
            (engine._frozenYear, engine._topIds, engine._emailsSent, engine._frozenScores, engine._topHistory) = before;
            GamePages.Open("home");
        }
    }

    private static IEnumerable<Wait> Cards(PlayerOfYearEngine engine)
    {
        // The last place too, for a number with two digits.
        var emails = new[] { 1, 2, 3, 4, engine._topIds.Count }.Distinct().Select(place => (Place: place, Email: Send(place))).ToList();
        foreach (var wait in Inbox()) yield return wait;
        var titles = new[] { "PLAYER OF THE YEAR", "RUNNER-UP", "THIRD PLACE", "EMTV TOP 20" };
        foreach (var (place, email) in emails)
        {
            foreach (var wait in Click(email)) yield return wait;
            yield return Wait.Pause(1f); // Also for the check whether the email grew with the card.
            var (id, card) = (engine._topIds[place - 1], Card());
            var (score, texts) = (engine._frozenScores[id], Texts(card));
            Has($"{titles[Math.Min(place, titles.Length) - 1]} · {engine._frozenYear}");
            Has($"#{place}");
            CheckMedal(card, place);
            Has(DataPlayers.Get(id).Nick);
            Has($"{score.KD:0.00}");
            Has(score.Maps == 1 ? "1 map" : $"{score.Maps} maps");
            if (score.TournamentMvps == 0) Has("No MVP awards");
            if (place == 4 && card.Find("Whole/Frame").GetComponent<Image>().color is var frame) Check(frame.b > frame.r + 0.3f, $"the frame of #4 isn't blue but {frame}");
            if (Seasons.Of(id, engine._frozenYear) is { All.Rounds: > 0 } season) Has($"{season.All.Rating:0.00}");
            var matches = score.TopMatches?.Count ?? 0;
            Same(matches, matches == 0 ? 0 : texts.Count(t => score.TopMatches!.Snapshot().Any(m => t == $"{m.Kills}-{m.Deaths}")), $"matches on the card of #{place}");

            foreach (var text in card.GetComponentsInChildren<TMP_Text>())
            {
                Check(Shots.Fits(text) && !text.isTextTruncated, $"\"{text.text}\" is cut off on the card of #{place}");
                Check(Inside(text.rectTransform, card), $"\"{text.text}\" goes over the side of the card of #{place}");
            }
            var scroll = card.GetComponentInParent<ScrollRect>();
            if (scroll != null) Check(scroll.content.rect.height + 1f >= card.rect.height, $"the email doesn't scroll to the end of the card of #{place}");
            Check(!Inside(View()._rootLayout.GetComponent<RectTransform>(), card), $"the game's own card is still there for #{place}");

            void Has(string text) => Check(texts.Contains(text), $"the card of #{place} has no \"{text}\": {string.Join(" | ", texts)}");
        }
    }

    /// <summary>From the fourth place on the medal carries the number, inside it. The first three have a picture of their own.</summary>
    private static void CheckMedal(RectTransform card, int place)
    {
        var medal = card.GetComponentsInChildren<Image>().FirstOrDefault(i => i.sprite != null && i.sprite == View()._medal.sprite)
            ?? throw new TestFailed($"the card of #{place} has no medal");
        CheckNumber(medal, place > 3 ? $"{place}" : "", $"#{place}");
    }

    /// <summary>The number on a medal, or "" for none, with all of its digits inside the picture.</summary>
    internal static void CheckNumber(Image medal, string expected, string place)
    {
        var numbers = medal.GetComponentsInChildren<TMP_Text>().ToList();
        Same(expected, string.Join(", ", numbers.Select(t => t.text)), $"the number on the medal of {place}");
        foreach (var text in numbers)
        {
            text.ForceMeshUpdate(false, false);
            var seen = 0;
            for (var i = 0; i < text.textInfo.characterCount; i++)
            {
                var letter = text.textInfo.characterInfo[i];
                if (!letter.isVisible) continue;
                seen++;
                foreach (var corner in new[] { letter.bottomLeft, letter.topRight })
                    Check(medal.rectTransform.rect.Contains((Vector2)medal.rectTransform.InverseTransformPoint(text.rectTransform.TransformPoint(corner))), $"the number of {place} goes over the medal");
            }
            Same(text.text.Length, seen, $"digits to see on the medal of {place}");
        }
    }

    /// <summary>Gives the player exactly these wins, named after the game's own tournaments. An MVP award beyond the trophies is for a lost final.</summary>
    private static void Win(DataEmail email, int trophies, int mvps)
    {
        var award = email.Content.Cast<PlayerOfYearAwardContent>();
        var known = Ratings.Tournaments(new DateTime(Seasons.ThisYear, 1, 1), new DateTime(Seasons.ThisYear, 12, 31)).ToLookup(t => t.Tier);
        var honours = new Il2CppSystem.Collections.Generic.List<CareerHonour>();
        for (var i = 0; i < Math.Max(trophies, mvps); i++)
        {
            var tier = i < 2 ? TournamentType.Major : i < 6 ? TournamentType.T1 : TournamentType.T2;
            var like = known[tier].ElementAtOrDefault(i % Math.Max(1, known[tier].Count()));
            honours.Add(new CareerHonour
            {
                TournamentId = $"test-win-{i}", TournamentName = like?.Name ?? $"Test tournament {i + 1}", LogoKey = like?.LogoKey ?? "",
                Year = award.Year, Tier = tier, Place = i < trophies ? 1 : 2, IsMvp = i < mvps,
            });
        }
        StatsOf(award.PlayerId)._careerHonours = honours;
        (award.Trophies, award.TournamentMvps) = (trophies, mvps);
    }

    private static EntityStats StatsOf(string id) => PlayerStatsDatabase.Get(id) ?? throw new TestFailed("the player has no statistics");

    private static IEnumerable<Wait> ManyTrophies(PlayerOfYearEngine engine)
    {
        foreach (var place in new[] { 1, 2 })
        {
            var (email, stats) = (Send(place), StatsOf(engine._topIds[place - 1]));
            var before = stats._careerHonours;
            try
            {
                foreach (var wait in Inbox()) yield return wait;
                foreach (var wait in Click(email)) yield return wait;
                foreach (var trophies in new[] { 5, 6, 8, 12, 15 })
                    foreach (var mvps in new[] { 0, 2, 5 })
                    {
                        Win(email, trophies, mvps);
                        TopPlayerEmails.Refresh();
                        yield return Wait.Pause(0.1f);
                        CheckStage(place, trophies, mvps);
                    }
            }
            finally { stats._careerHonours = before; }
        }
    }

    /// <summary>Measures the top of the card in its own units.</summary>
    private static void CheckStage(int place, int trophies, int mvps)
    {
        const float slack = 2f;
        var card = $"the card of #{place} with {trophies} trophies and {mvps} MVP awards";
        var stage = (Card().GetComponentsInChildren<TMP_Text>().FirstOrDefault(t => t.text == $"{trophies} trophies") ?? throw new TestFailed($"{card} doesn't count the trophies")).transform.parent.GetComponent<RectTransform>();
        var (parts, boxes, shelf) = (new List<(string Name, Rect At, bool IsPhoto)>(), new List<Rect>(), new List<Rect>());
        var (more, names) = ("", 0);
        for (var i = 0; i < stage.childCount; i++)
        {
            var part = stage.GetChild(i).GetComponent<RectTransform>();
            if (!part.gameObject.activeSelf) continue;
            var tip = part.GetComponent<StatusTooltip>();
            var at = On(part, part.rect.min, part.rect.max);
            if (part.GetComponent<TMP_Text>() is { } text)
            {
                if (string.IsNullOrWhiteSpace(text.text)) continue;
                Check(Shots.Fits(text) && !text.isTextTruncated, $"\"{text.text}\" is cut off on {card}");
                at = Letters(text);
                var words = Regex.Replace(text.text, "<[^>]+>", "");
                if (Regex.IsMatch(words, @"^\+\d+$")) more += words;
                if (tip != null)
                {
                    names = tip._statusText.Split('\n').Length;
                    if (trophies > 5) Same(1, text.textInfo.lineCount, $"lines of MVP names on {card}");
                }
                parts.Add((words, at, false));
            }
            else if (part.GetComponent<Image>() is { enabled: true } image)
            {
                if (image.sprite == null)
                {
                    if (at.width > 10f && at.height > 10f) boxes.Add(at);
                }
                else if (at.width < stage.rect.width - 1f) // The art fills the stage.
                {
                    var isPhoto = part.GetComponent<Button>() != null;
                    // A photo can be wider than the player, who stands in the middle.
                    if (isPhoto && at.width > 240f) at = new Rect(at.center.x - 120f, at.y, 240f, at.height);
                    if (tip != null) shelf.Add(at);
                    parts.Add((tip != null ? $"trophy {shelf.Count}" : isPhoto ? "the photo" : $"picture {i}", at, isPhoto));
                }
            }
            Check(Holds(stage.rect, at), $"part {i} at {at} leaves the stage {stage.rect} on {card}");
        }

        var shown = trophies == 15 ? 12 : trophies;
        Same(shown, shelf.Count, $"trophies on {card}");
        Same(shown < trophies ? $"+{trophies - shown}" : "", more, $"the number after the trophies on {card}");
        var least = trophies == 8 ? place == 1 ? 46f : 44f : 30f;
        Check(shelf.All(t => t.width >= least - 0.01f), $"trophies are only {shelf.Min(t => t.width):0.0} wide on {card}");
        var rows = shelf.GroupBy(t => Mathf.RoundToInt(t.yMin)).OrderByDescending(r => r.Key).Select(r => r.Count()).ToList();
        Same(trophies > 5 ? 2 : 1, rows.Count, $"rows of trophies on {card}");
        Check(rows[0] <= rows[^1] + (shown < trophies ? 1 : 0), $"the longer row is at the top on {card}");
        if (mvps > 1) Same(mvps, names, $"names in the tooltip of the MVP awards on {card}");

        for (var i = 0; i < parts.Count; i++)
        {
            foreach (var other in parts.Skip(i + 1).Where(o => Meet(parts[i].At, o.At)))
                Check(IsFootOfPhoto(parts[i], other) || IsFootOfPhoto(other, parts[i]), $"\"{parts[i].Name}\" at {parts[i].At} and \"{other.Name}\" at {other.At} overlap on {card}");
            if (!parts[i].IsPhoto)
                foreach (var box in boxes.Where(b => Meet(b, parts[i].At)))
                    Check(Holds(box, parts[i].At), $"\"{parts[i].Name}\" at {parts[i].At} goes over the edge of the box at {box} on {card}");
        }
        for (var i = 0; i < boxes.Count; i++)
            Check(!boxes.Skip(i + 1).Any(b => Meet(boxes[i], b)), $"the box at {boxes[i]} overlaps another on {card}");

        // The second place has its maps and points across the bottom of the photo.
        bool IsFootOfPhoto((string Name, Rect At, bool IsPhoto) photo, (string Name, Rect At, bool IsPhoto) words) =>
            place == 2 && photo.IsPhoto && Regex.IsMatch(words.Name, @"^\d+ (map|point)s?$");
        bool Meet(Rect a, Rect b) => Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin) > slack && Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin) > slack;
        bool Holds(Rect box, Rect part) => part.xMin >= box.xMin - slack && part.xMax <= box.xMax + slack && part.yMin >= box.yMin - slack && part.yMax <= box.yMax + slack;
        Rect On(RectTransform part, Vector2 min, Vector2 max)
        {
            var (a, b) = (stage.InverseTransformPoint(part.TransformPoint(new Vector3(min.x, min.y, 0f))), stage.InverseTransformPoint(part.TransformPoint(new Vector3(max.x, max.y, 0f))));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        // The box of a text is much higher than its letters, and so are its textBounds.
        Rect Letters(TMP_Text text)
        {
            text.ForceMeshUpdate(false, false);
            var info = text.textInfo;
            var (min, max) = (new Vector2(float.MaxValue, float.MaxValue), new Vector2(float.MinValue, float.MinValue));
            for (var i = 0; i < info.characterCount; i++)
            {
                var letter = info.characterInfo[i];
                if (!letter.isVisible) continue;
                min = new Vector2(Mathf.Min(min.x, letter.bottomLeft.x), Mathf.Min(min.y, letter.bottomLeft.y));
                max = new Vector2(Mathf.Max(max.x, letter.topRight.x), Mathf.Max(max.y, letter.topRight.y));
            }
            Check(min.x <= max.x, $"\"{text.text}\" has no letters to see on {card}");
            return On(text.rectTransform, min, max);
        }
    }

    /// <summary>
    /// Last year gets made-up numbers. Of 25 top players the first is the best in everything, the second the worst, and the third is second in four
    /// measures and near the end in the others. Five more have better numbers than all of them, but too few maps at Majors and tier 1.
    /// </summary>
    private static IEnumerable<Wait> Rankings(PlayerOfYearEngine engine)
    {
        const string best = "40,1000,800,500,150,90000,800,150,100,200,10,1300,0,0", worst = "40,1000,400,700,50,50000,500,50,100,60,1,800,0,0",
            mixed = "40,1000,590,610,140,69000,640,140,100,190,9,990,0,0", usual = "40,1000,600,600,100,70000,650,100,100,120,5,1000,0,0",
            better = "1000,900,400,200,100000,900,200,100,250,15,1500,0,0"; // Without the maps.
        const int usuals = 22, outsiders = 5;
        var (year, kept) = (Seasons.ThisYear - 1, SeasonArchive.Now);
        var before = (kept.First, kept.Years);
        try
        {
            var top = engine._topIds.Snapshot().Take(3).ToList();
            var others = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot().Select(p => p.Id).Where(id => !top.Contains(id)).Distinct().Take(usuals + outsiders).ToList();
            Same(usuals + outsiders, others.Count, "other players in the game");
            var season = new SeasonArchive.Year { LineUps = new(), Fourths = new() };
            foreach (var (id, line) in top.Zip(new[] { best, worst, mixed }).Concat(others.Take(usuals).Select(id => (id, usual)))) season.Players[id] = $"{line}|{line}|";
            foreach (var (id, i) in others.Skip(usuals).Select((id, i) => (id, i))) season.Players[id] = $"40,{better}|{(i == 0 ? "" : $"9,{better}")}|";
            (kept.First, kept.Years) = (year, new() { [year] = season });

            var history = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.Collections.Generic.List<string>>();
            history[year] = engine._topIds;
            (engine._topHistory, engine._frozenYear) = (history, year);
            var emails = new[] { 1, 2, 3 }.Select(Send).ToList();
            foreach (var wait in Inbox()) yield return wait;
            foreach (var (email, expected) in emails.Zip(new[] { Enumerable.Repeat("#1", 7), Enumerable.Repeat("#25", 3), Enumerable.Repeat("#2", 4) }))
            {
                foreach (var wait in Click(email)) yield return wait;
                var heading = Card().GetComponentsInChildren<TMP_Text>().FirstOrDefault(t => t.text == "Among 25 top players")
                    ?? throw new TestFailed($"the card doesn't say who is compared: {string.Join(" | ", Texts(Card()))}");
                Same(string.Join(", ", expected), string.Join(", ", Texts(heading.transform.parent).Where(t => Regex.IsMatch(t, @"^#\d+$"))), $"rankings for {email.Subject}");
            }
        }
        finally
        {
            Emails.Delete(e => e.Content?.TryCast<PlayerOfYearAwardContent>()?.Year == year);
            (kept.First, kept.Years) = before;
        }
    }

    private static IEnumerable<Wait> Again(PlayerOfYearEngine engine)
    {
        var (first, other) = (Send(1), Send(3));
        var plain = Emails.Send(Plain, "Nothing about players.");
        foreach (var wait in Inbox()) yield return wait;
        foreach (var wait in Click(first)) yield return wait;
        yield return Wait.Pause(1f);
        var before = string.Join(" | ", Texts(Card()));
        foreach (var wait in Click(first)) yield return wait;
        yield return Wait.Pause(1f);
        Same(before, string.Join(" | ", Texts(Card())), "the same card opened twice");

        foreach (var wait in Click(other)) yield return wait;
        Check(Texts(Card()).Contains(DataPlayers.Get(engine._topIds[2]).Nick) && !Texts(Card()).Contains(Winner), "the card of the first place stayed for the third");

        Row(plain).OnClick();
        yield return Wait.Until(() => Hosts().Length == 0, "the card to go away for an ordinary email", 5f);
        foreach (var wait in Click(first)) yield return wait;
        Check(Texts(Card()).Contains(Winner), "the first card didn't come back");
    }

    private static IEnumerable<Wait> Option(PlayerOfYearEngine engine)
    {
        var email = Send(1);
        var score = engine._frozenScores[engine._topIds[0]];
        foreach (var wait in Inbox()) yield return wait;
        foreach (var wait in Click(email)) yield return wait;

        Set(Mod, "TopPlayerRating", false);
        yield return Wait.Pause(0.5f);
        OwnCard(score);

        Set(Mod, "TopPlayerRating", true);
        yield return Wait.Pause(0.5f);
        Check(Texts(Card()).Contains(Winner), "the card didn't come back with the option on");

        Set(Mod, "HallOfFame", false);
        yield return Wait.Pause(0.1f);
        Check(Ladder() == null, "the twenty places can be clicked without the Hall of fame");
        Check(Texts(Card()).Contains($"Top 20 of {engine._frozenYear}"), "the twenty places are gone without the Hall of fame");
        Set(Mod, "HallOfFame", true);
        yield return Wait.Pause(0.1f);
        (Ladder() ?? throw new TestFailed("the twenty places can't be clicked")).onClick.Invoke();
        yield return Wait.Until(() => MainWindows._instance._nameWindow.text == $"Top 20 of {engine._frozenYear}" && HallOfFameTests.Parts("HallPlayer").Length == 1, "that year's top 20", 10f);
        HallOfFameTests.IsChosen(DataPlayers.Get(engine._topIds[0]).Nick, 1);

        // The first is chosen anyway, so also from the email about another place.
        var later = Send(5);
        foreach (var wait in Inbox()) yield return wait;
        foreach (var wait in Click(later)) yield return wait;
        (Ladder() ?? throw new TestFailed("the twenty places can't be clicked for #5")).onClick.Invoke();
        yield return Wait.Pause(0f);
        yield return Wait.Until(() => HallOfFameTests.Parts("HallPlayer").Length == 1, "the top 20 again", 10f);
        HallOfFameTests.IsChosen(DataPlayers.Get(engine._topIds[4]).Nick, 5);
    }

    private static IEnumerable<Wait> StillToCome(PlayerOfYearEngine engine)
    {
        engine._emailsSent = 17;
        var email = Send(4);
        foreach (var wait in Inbox()) yield return wait;
        foreach (var wait in Click(email)) yield return wait;
        var tips = Card().GetComponentsInChildren<StatusTooltip>(true).Select(t => t._statusText ?? "").ToList();
        var fifth = $"#5 {DataPlayers.Get(engine._topIds[4]).Nick}";
        Check(tips.Contains(fifth), $"the fifth place isn't among {string.Join(" | ", tips)}");
        var mark = Card().GetComponentsInChildren<StatusTooltip>().First(t => t._statusText == fifth).gameObject;
        var pointer = new PointerEventData(EventSystem.current);
        ExecuteEvents.Execute(mark, pointer, ExecuteEvents.pointerEnterHandler);
        yield return Wait.Pause(0.2f);
        NativeTests.CheckTooltip(fifth);
        ExecuteEvents.Execute(mark, pointer, ExecuteEvents.pointerExitHandler);
        yield return Wait.Pause(0.2f);
        Check(Tooltips.Shown == null, "the tooltip of the mark stayed");
        for (var place = 1; place <= 3; place++)
        {
            var nick = DataPlayers.Get(engine._topIds[place - 1]).Nick;
            Check(!tips.Any(t => t.StartsWith($"#{place} ")) && !Texts(Card()).Contains(nick), $"the card gives away that {nick} is #{place}");
        }
    }

    private static IEnumerable<Wait> Failing(PlayerOfYearEngine engine)
    {
        var email = Send(2);
        var draw = TopPlayerEmails.Draw;
        try
        {
            TopPlayerEmails.Draw = (_, _) => throw new InvalidOperationException("on purpose");
            foreach (var wait in Inbox()) yield return wait;
            foreach (var wait in Click(email, own: true)) yield return wait;
            OwnCard(engine._frozenScores[engine._topIds[1]]);
            Check(Errors.Take().Any(e => e.Contains("on purpose")), "the log doesn't say why"); // Also keeps this one from failing the test.
            TopPlayerEmails.Refresh();
            Same(0, Errors.Take().Count, "errors logged for the second try");
        }
        finally { TopPlayerEmails.Draw = draw; }
    }

    /// <summary>The game's card with the game's numbers, in its own place.</summary>
    private static void OwnCard(PlayerOfYearFrozenScore score)
    {
        Same(0, Hosts().Length, "cards of Quality");
        var view = View();
        Same($"{score.Maps}, {score.MatchMvps}, {score.TournamentMvps}", $"{view._mapsValue.text}, {view._matchMvpValue.text}, {view._tournamentMvpValue.text}", "the numbers on the game's card");
        var root = view._rootLayout.GetComponent<RectTransform>();
        Check(!view._rootLayout.ignoreLayout && Inside(root, root.parent.GetComponent<RectTransform>()), "the game's card isn't back in its place");
    }

    internal static DataEmail Send(int place)
    {
        var engine = PlayerOfYearEngine.Instance;
        DataEmail? Find() => DataEmails.Emails.Snapshot().LastOrDefault(e => e.Content?.TryCast<PlayerOfYearAwardContent>() is { } award && award.Place == place && award.Year == engine._frozenYear);
        if (Find() is { } known) return known;
        engine.SendPlaceEmail(place, engine._topIds[place - 1]);
        return Find() ?? throw new TestFailed($"the game sent no email about #{place}");
    }

    internal static IEnumerable<Wait> Inbox()
    {
        Set("eskimodev.quality", "NewMailPage", false); // The cards are the same there, and these click the game's own rows.
        GamePages.Open("home");
        yield return PageReady("home", 0.5f);
        GamePages.Open("inbox");
        yield return PageReady("inbox", 0.5f);
    }

    internal static EmailRow Row(DataEmail email) => Active<EmailRow>().FirstOrDefault(r => r._email?.Pointer == email.Pointer) ?? throw new TestFailed($"{email.Subject} isn't in the list");

    internal static IEnumerable<Wait> Click(DataEmail email, bool own = false)
    {
        Row(email).OnClick();
        yield return Wait.Until(() => Active<EmailPlayerOfYearAwardView>().Length == 1 && Hosts().Length == (own ? 0 : 1), own ? "the game's card" : "one card", 5f);
        yield return Wait.Pause(0.5f);
    }

    /// <summary>The title that only the first place has. "#1" can also be a ranking on another card.</summary>
    private static string Winner => $"PLAYER OF THE YEAR · {PlayerOfYearEngine.Instance._frozenYear}";

    private static RectTransform[] Hosts() => Active<RectTransform>().Where(r => r.name == "QualityTopPlayer").ToArray();
    private static RectTransform Card() => Hosts() is { Length: 1 } hosts ? hosts[0] : throw new TestFailed($"there are {Hosts().Length} cards");
    private static EmailPlayerOfYearAwardView View() => Active<EmailPlayerOfYearAwardView>().Single();
    private static Button? Ladder() => Card().GetComponentsInChildren<Button>().FirstOrDefault(b => Texts(b).Any(t => t.StartsWith("Top 20 of ")));

    internal static string[] Texts(Component part) => HallOfFameTests.Texts(part).Select(t => Regex.Replace(t, "<[^>]+>", "")).ToArray();

    /// <summary>Whether a part is between the left and right side of another.</summary>
    internal static bool Inside(RectTransform part, RectTransform box)
    {
        float X(RectTransform of, float x) => box.InverseTransformPoint(of.TransformPoint(new Vector3(x, 0f, 0f))).x;
        const float slack = 3f;
        return X(part, part.rect.xMin) >= box.rect.xMin - slack && X(part, part.rect.xMax) <= box.rect.xMax + slack;
    }
}
