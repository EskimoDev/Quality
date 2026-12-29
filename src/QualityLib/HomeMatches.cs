using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QualityLib;

/// <summary>The middle of the game's Home for an arranged page: today's matches, the featured one and the last results, fitted to their places.</summary>
internal static class HomeMatches
{
    private const float HeadingHeight = 30f, LineStep = 38f, BoxHeight = 34f, Apart = 6f, Logo = 30f;
    private const float MvpHeight = 96f, MvpGap = 10f; // The gap is the one every box has below it.
    private const int InLine = 3, MostResults = 20;

    private static HomeWindow_rd2? Page => MainWindows._instance?._home?.TryCast<HomeWindow_rd2>();

    private static List<DataMatch> Today() => GlobalValues.TodayMatches.Snapshot();

    /// <summary>Another number when one of the three has something else to show, also on the same day.</summary>
    internal static int State()
    {
        var hash = new HashCode();
        foreach (var match in Today().Concat(Results()))
        {
            hash.Add(match.Id);
            hash.Add(match.IsMatchOver);
            hash.Add(match.Team1Score);
            hash.Add(match.Team2Score);
            hash.Add(MvpIdOf(match)); // A tournament can end after its final is listed.
        }
        foreach (var more in HomePanels.ReadResults())
        {
            hash.Add(more.Date);
            hash.Add(more.Name);
            hash.Add(more.Stage);
            hash.Add(more.One);
            hash.Add(more.Score);
            hash.Add(more.Two);
        }
        hash.Add(News()?.titleTxt.text);
        if (Featured() == null && Next() is { } next)
        {
            hash.Add(next.Event.Id);
            hash.Add(next.Date);
            hash.Add(next.RivalId);
        }
        return hash.ToHashCode();
    }

    /// <summary>False on a day without matches, or when the only one is over. The game then shows practice matches or the next tournaments.</summary>
    internal static bool HasToday() => Today() is { Count: > 0 } today && !(today.Count == 1 && today[0].IsMatchOver);

    /// <summary>The one the game puts at the top: the club's own first match, or the one with the most ERS points together.</summary>
    private static DataMatch? Featured()
    {
        var open = Today().Where(m => !m.IsMatchOver).ToList();
        return open.FirstOrDefault(IsClubs) ?? open.OrderByDescending(m => (m.Team1?.ERS ?? 0) + (m.Team2?.ERS ?? 0)).FirstOrDefault(); // The first one stays on a tie.
    }

    private static bool IsClubs(DataMatch match) => match.Team1Id == GlobalValues.TeamId || match.Team2Id == GlobalValues.TeamId;
    private static bool IsOwn(DataMatch match) => DataTeam.IsOwnedByUser(match.Team1Id) || DataTeam.IsOwnedByUser(match.Team2Id);

    internal static void DrawToday(Panel panel, HomeSize size)
    {
        var featured = HomeGrid.Layout.Find(HomeGrid.Featured) != null ? Featured()?.Id : null; // Without its own panel it is one of the others.
        var today = Today();
        var matches = today.Where(m => m.Id != featured).ToList();
        if (matches.Count == 0)
        {
            panel.Note(featured == null ? T("No matches today.") : T("No other matches today."));
            return;
        }
        var own = today.Where(IsOwn).Select(m => m.TournamentId).ToHashSet();
        var groups = matches.GroupBy(m => (m.TournamentId, m.Type)).OrderByDescending(g => g.Any(IsOwn)).ThenByDescending(g => own.Contains(g.Key.TournamentId)).Select(g => g.ToList()).ToList();

        // Headings and lines of boxes, from top to bottom.
        var (parts, height) = (new List<(float Top, Action<RectTransform> Draw)>(), 0f);
        foreach (var group in groups)
        {
            Add(HeadingHeight, (box, y) => Heading(box, group[0], y));
            foreach (var line in group.Chunk(InLine))
                Add(LineStep, (box, y) =>
                {
                    var width = (box.sizeDelta.x - (InLine - 1) * Apart) / InLine; // Narrower beside a scroll bar.
                    for (var i = 0; i < line.Length; i++) MatchBox(box, line[i], i * (width + Apart), y, width);
                });
        }
        height -= LineStep - BoxHeight;

        var room = HomePanels.Room(size);
        if (height <= room) panel.Box(height, box => { foreach (var part in parts) part.Draw(box); });
        else panel.Scroll(room, list => list.Box(height, box =>
            Panel.DrawWhenSeen(box.parent.GetComponent<RectTransform>(), room, parts.Count, i => parts[i].Top, i => parts[i].Draw(box))));

        void Add(float step, Action<RectTransform, float> draw)
        {
            var y = height;
            parts.Add((y, box => draw(box, y)));
            height += step;
        }
    }

    private static void Heading(RectTransform box, DataMatch match, float y)
    {
        const float left = 40f, gap = 12f;
        var (logo, name, stage) = About(match);
        if (logo.HasPicture) Panel.Picture(box, logo, 9f, y + 1f, 22f);
        var title = Write(box, name, 18f, Look.Text);
        title.fontStyle = FontStyles.Bold;
        var width = name == "" ? 0f : Math.Min(260f, title.GetPreferredValues(name, box.sizeDelta.x, 0f).x + 2f);
        Ui.Place(title.rectTransform, left, y, width, 24f);
        var from = left + (width > 0f ? width + gap : 0f);
        Ui.Place(Write(box, stage, 18f, Look.Soft).rectTransform, from, y, box.sizeDelta.x - from, 24f);
        Ui.Rule(box, 0f, y + 25f, box.sizeDelta.x);
    }

    private static void MatchBox(RectTransform into, DataMatch match, float x, float y, float width)
    {
        var box = Tile(into, "Match", () => ShowDetails(match));
        Ui.Place(box, x, y, width, BoxHeight);
        if (IsOwn(match)) Ui.Layer(box, "Own", Look.OwnShape ?? Look.FadeRight, Look.Own);
        Camera(box, match, 6f, (BoxHeight - 18f) / 2f, 18f);
        TeamLogo(box, match.Team1Id, 35f, (BoxHeight - Logo) / 2f, Logo);
        Ui.Place(Write(box, match.IsMatchOver ? Score(match) : T("vs"), 15f, Look.Text, TextAlignmentOptions.Center).rectTransform, 66f, 0f, 49f, BoxHeight);
        TeamLogo(box, match.Team2Id, 116f, (BoxHeight - Logo) / 2f, Logo);
    }

    internal static void DrawFeatured(Panel panel, HomeSize size)
    {
        if (Featured() is { } match)
        {
            var (_, name, stage) = About(match);
            Large(panel, name, stage, match.Team1Id, match.Team2Id, () => ShowDetails(match), match);
        }
        else if (Next() is { } next)
            Large(panel, Short(next.Event), T($"{next.Date:d MMM yyyy}"), GlobalValues.TeamId, next.RivalId, () => GamePages.OpenTournament(next.Event));
        else panel.Note(T("No match today, and your next one isn't known yet."));
    }

    /// <summary>One box with the logos at its ends and the words between them.</summary>
    private static void Large(Panel panel, string name, string below, string one, string? other, Action onClick, DataMatch? match = null)
    {
        const float width = 386f, height = 119f, logo = 85f, pad = 18f, inner = width - 2f * (pad + logo + 8f);
        panel.Box(height, into =>
        {
            var box = Tile(into, "Featured", onClick);
            Ui.Place(box, (into.sizeDelta.x - width) / 2f, 0f, width, height);
            ColoredLogo(box, one, pad, (height - logo) / 2f, logo);
            if (string.IsNullOrEmpty(other)) Ui.Place(Write(box, T("Not drawn yet"), 14f, Look.Soft, TextAlignmentOptions.Center).rectTransform, width - pad - logo, 0f, logo, height);
            else ColoredLogo(box, other, width - pad - logo, (height - logo) / 2f, logo);
            var title = Write(box, name, 18f, Look.Text, TextAlignmentOptions.Center);
            title.fontStyle = FontStyles.Bold;
            Ui.Place(title.rectTransform, (width - inner) / 2f, 28f, inner, 24f);
            Ui.Place(Write(box, below, 17f, Look.Soft, TextAlignmentOptions.Center).rectTransform, (width - inner) / 2f, 52f, inner, 24f);
            if (match != null) Camera(box, match, (width - 22f) / 2f, 82f, 22f);
        });
    }

    /// <summary>The club's next match on a later day. The game makes a match on the day itself, so this one comes from the brackets.</summary>
    private static (DateTime Date, string? RivalId, DataTournament Event)? Next()
    {
        var (club, today) = (GlobalValues.TeamId, new DateTime(GlobalValues.CurrentDate.Ticks).Date);
        var found = new List<(DateTime Date, string? RivalId, DataTournament Event)>();
        foreach (var tournament in Invitations.Scheduled)
        {
            if (tournament.State == TournamentState.Finished || !tournament.Participants.TryGetValue(club, out var entry)) continue;
            if (tournament.State != TournamentState.InProgress)
            {
                if (entry.EntryState != TournamentEntryState.InQualifier) found.Add((new(tournament.DateStart.Ticks), null, tournament));
                continue;
            }
            if (tournament.CurrentStage is not { Rounds: { } rounds } stage) continue;
            // A Swiss round is drawn again on the day itself, and so is the first round of any stage.
            var drawn = stage.Round > 0 && stage.TryCast<SwissStage>() == null;
            foreach (var round in rounds)
            {
                if (round.Key < stage.Round) continue;
                foreach (var bucket in round.Value.Snapshot())
                    foreach (var pair in bucket.Pairs.Snapshot())
                        if (!pair.HasMatch && (pair.Team1Id == club || pair.Team2Id == club))
                            found.Add((new(bucket.DateTime.Ticks), drawn && round.Key == stage.Round ? pair.Team1Id == club ? pair.Team2Id : pair.Team1Id : null, tournament));
            }
        }
        return found.Where(m => m.Date.Date >= today).OrderBy(m => m.Date).Select(m => ((DateTime, string?, DataTournament)?)m).FirstOrDefault();
    }

    internal static void DrawResults(Panel panel, HomeSize size)
    {
        var results = Results().ToList();
        var more = HomePanels.ReadResults();
        if (results.Count + more.Count == 0)
        {
            panel.Note(T("No results in the last days."));
            return;
        }
        var room = HomePanels.Room(size);
        var (finals, below) = (new HomeFinal?[results.Count], new float[results.Count]);
        if (HomePanels.FinalDrawing is { } drawing)
        {
            for (var i = 0; i < results.Count; i++)
                Ui.Safely("the MVP on Home", () =>
                {
                    if (Final(results[i], size) is { } final) (finals[i], below[i]) = (final, Math.Max(0f, drawing.Height(final)));
                });
        }
        else if (size != HomeSize.Small && results.Count > 0 && News() is { } news)
        {
            panel.Box(MvpHeight, box => Mvp(box, news, results[0]));
            room -= MvpHeight + MvpGap;
        }
        // Each row is one of the game's or of a mod's. The game's keep their order.
        var lines = Merged(results, more);
        var tops = new float[lines.Count + 1];
        for (var i = 0; i < lines.Count; i++) tops[i + 1] = tops[i] + Panel.RowHeight + (lines[i].Mod == null ? below[lines[i].Game] : 0f);
        panel.ScrollingTable(room, new Column[] { new("", 44f), new(""), new("", 44f), new("", 54f), new("", 44f) }, lines.Count, (rows, line) =>
        {
            if (lines[line].Mod is { } mod)
            {
                rows.Row(new[] { "", $"<b>{mod.Name}</b>  {Stage(mod.Stage, mod.Own)}", mod.One, mod.Score, mod.Two }, mod.Own, () => Ui.Safely("a result on Home", mod.OnClick));
                return;
            }
            var at = lines[line].Game;
            var match = results[at];
            var own = IsClubs(match);
            var (logo, name, stage) = About(match);
            var cells = new[] { logo, $"<b>{name}</b>  {Stage(stage, own)}", TeamCell(match.Team1Id), Score(match), TeamCell(match.Team2Id) };
            if (below[at] > 0f) rows.TallRow(cells, own, () => ShowDetails(match), Panel.RowHeight + below[at], (box, row) => DrawFinal(box, row, finals[at]!, below[at]));
            else rows.Row(cells, own, () => ShowDetails(match));
        }, "", at => tops[at]);

        static string Stage(string stage, bool own) => own ? stage : $"<color=#{ColorUtility.ToHtmlStringRGBA(Look.Soft)}>{stage}</color>";
    }

    /// <summary>The results of mods between the game's by date, on the same day above them. Each has the place in the game's list, or a mod's result.</summary>
    private static List<(int Game, HomeResult? Mod)> Merged(List<DataMatch> results, List<HomeResult> more)
    {
        var (lines, next) = (new List<(int, HomeResult?)>(), 0);
        for (var i = 0; i < results.Count; i++)
        {
            var date = new DateTime(results[i].Date.Ticks).Date;
            while (next < more.Count && more[next].Date.Date >= date) lines.Add((-1, more[next++]));
            lines.Add((i, null));
        }
        while (next < more.Count) lines.Add((-1, more[next++]));
        return lines;
    }

    /// <summary>The mod's drawing, and the two halves to click in front of it.</summary>
    private static void DrawFinal(RectTransform box, RectTransform row, HomeFinal final, float below)
    {
        const float light = 0.015f; // Fainter than elsewhere, as it lies over a dark picture.
        final.Row = row;
        Ui.Safely("the MVP on Home", () => HomePanels.FinalDrawing!.Value.Draw(box, final));
        var mvp = Ui.Box(box, "MVP", Color.clear);
        Ui.Place(mvp, 0f, Panel.RowHeight, box.sizeDelta.x, below);
        OnClick(mvp, () => GamePages.OpenPlayer(final.Player), light);
        Ui.Hover(row, light);
    }

    /// <summary>The game's news about the MVP of a final in the last days, or null if it has none. The game moves that final to the top of the results.</summary>
    private static HomeMvp? News() => Page?.newsMvp is { } news && news != null && news.gameObject.activeSelf ? news : null;

    /// <summary>The MVP of the tournament this match was the final of, once it is over. The game's own check answers for every match of it.</summary>
    private static string? MvpIdOf(DataMatch match) => match.Type is TypeMatch.FINAL or TypeMatch.UB_GRAND_FINAL ? HomeMvp.ResolveBannerMvpId(match) : null;

    private static DataPlayer? MvpOf(DataMatch final) => MvpIdOf(final) is { Length: > 0 } id ? DataPlayers.Get(id) : null;

    private static HomeFinal? Final(DataMatch match, HomeSize size) => MvpOf(match) is { } player ? new(match, DataTournaments.Get(match.TournamentId), player, size) : null;

    /// <summary>The same words and player as in the game's news, in less room.</summary>
    private static void Mvp(RectTransform into, HomeMvp news, DataMatch final)
    {
        const float photo = 84f, left = photo + 24f;
        var player = MvpOf(final);
        var box = Tile(into, "MVP", () => { if (player != null) GamePages.OpenPlayer(player); });
        var width = into.sizeDelta.x;
        Ui.Place(box, 0f, 0f, width, MvpHeight);
        if (player != null) Panel.Picture(box, Cell.Player(player.Id), 12f, (MvpHeight - photo) / 2f, photo);
        Ui.Place(Write(box, news.tourneyTxt.text, 14f, Look.Soft).rectTransform, left, 7f, width - left - 10f, 20f);
        var title = Write(box, news.titleTxt.text, 18f, Look.Text);
        title.fontStyle = FontStyles.Bold;
        Ui.Place(title.rectTransform, left, 26f, width - left - 10f, 24f);
        var text = Write(box, news.descTxt.text, 14f, Look.Soft, TextAlignmentOptions.TopLeft);
        text.textWrappingMode = TextWrappingModes.Normal;
        Ui.Place(text.rectTransform, left, 51f, width - left - 10f, 38f);
    }

    /// <summary>The game's own list for Home, which it draws from the end. It only looks at the last days, and only at matches with a result.</summary>
    private static IEnumerable<DataMatch> Results()
    {
        if (Page?.recentMatchesList is not { } all) yield break;
        for (var i = all.Count - 1; i >= Math.Max(0, all.Count - MostResults); i--) yield return all[i];
    }

    /// <summary>What the game writes about a match in its rows on Home.</summary>
    private static (Cell Logo, string Name, string Stage) About(DataMatch match)
    {
        var tournament = string.IsNullOrEmpty(match.TournamentId) ? null : DataTournaments.Get(match.TournamentId);
        return (string.IsNullOrEmpty(tournament?.LogoKey) ? "" : Cell.TournamentLogo(tournament!.LogoKey), tournament == null ? "" : Short(tournament),
            CreatorDataEmails.Emails?.GetMatchTypeName(match.Type) ?? "");
    }

    private static string Short(DataTournament tournament) => Page?.Abbreviate(tournament.Name) ?? tournament.Name;

    private static string Score(DataMatch match)
    {
        var (one, two) = (match.Team1Score, match.Team2Score);
        return one > two ? $"<b>{one}</b> : {two}" : one < two ? $"{one} : <b>{two}</b>" : $"{one} : {two}";
    }

    private static Cell TeamCell(string? id) => string.IsNullOrEmpty(id) ? "" : Cell.Team(id);

    private static void TeamLogo(RectTransform box, string? id, float x, float y, float side)
    {
        if (TeamCell(id) is { HasPicture: true } logo) Panel.Picture(box, logo, x, y, side);
    }

    /// <summary>A large logo on the club's own colour, as the game has it. White without one.</summary>
    private static void ColoredLogo(RectTransform box, string? id, float x, float y, float side)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (!ColorUtility.TryParseHtmlString(DataTeams.Get(id)?.HexColor ?? "", out var color)) color = Color.white;
        Ui.Place(Ui.Box(box, "Color", color with { a = 0.85f }), x, y, side, side);
        TeamLogo(box, id, x, y, side);
    }

    private static void ShowDetails(DataMatch match) => PopupCreator.Instance.ShowMatchDetails(match.Id);

    /// <summary>The game's sign for watching a match, only where the game would have it too.</summary>
    private static void Camera(RectTransform box, DataMatch match, float x, float y, float side)
    {
        if (!MatchWatch.CanWatch(match)) return;
        var game = Page?.todayMatchPrefab?._watchBtn;
        if (game == null || game.GetComponentsInChildren<Image>(true).LastOrDefault(i => i.sprite != null) is not { } sign) return;
        var area = Ui.Box(box, "Watch", Color.clear); // Clear, but it catches the click before the box does.
        Ui.Place(area, x - 4f, y - 4f, side + 8f, side + 8f);
        area.gameObject.AddComponent<Button>().onClick.AddListener((UnityAction)(() => Ui.Safely("watching a match", () => MatchWatch.Start(match))));
        var picture = Ui.Layer(area, "Sign", null!, Color.white, 4f).GetComponent<Image>();
        Ui.CopyImage(sign, picture);
        picture.preserveAspect = true;
    }

    private static RectTransform Tile(RectTransform into, string name, Action onClick)
    {
        var box = Ui.Layer(into, name, Look.Box(6), Look.Tile);
        box.GetComponent<Image>().raycastTarget = true;
        OnClick(box, onClick);
        return box;
    }

    private static void OnClick(RectTransform box, Action run, float light = 0.07f)
    {
        box.gameObject.AddComponent<Button>().onClick.AddListener((UnityAction)(() => Ui.Safely("a match on Home", run)));
        Ui.Hover(box, light);
    }

    private static TextMeshProUGUI Write(RectTransform box, string what, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
    {
        var text = Ui.Text(box, what, size, color, align);
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        Ui.Shrink(text);
        return text;
    }
}
