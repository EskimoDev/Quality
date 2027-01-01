using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>
/// The Tournaments page in place of the game's calendar: a Major or tier 1 tournament on the stage, posters for what comes next, and what can be
/// done with the one that is picked. The game's page stays behind it, and the page of a single tournament is the game's own.
/// </summary>
internal sealed class TournamentsPage
{
    private enum Tab { Season, Winners, Calendar }
    private enum Filter { All, Main, Majors, Academy }

    private const float Wide = TournamentStage.Wide, StageTop = 51f, HeadTop = 393f, RowTop = 440f, ButtonsTop = 892f;

    private static FilledPart? _part;

    internal static bool IsShown => _part?.IsOpen == true;

    /// <summary>A national event has changed. While the page isn't open there is nothing to do, as it is drawn on every opening.</summary>
    internal static void Renew()
    {
        if (IsShown) _part!.Refresh();
    }

    private static bool _showsGames, _canReturn; // The game's own page for earlier years, until another page opens.

    private readonly ConfigEntry<bool> _on;
    private RectTransform? _box;
    private NativePart? _stage, _row, _bottom;
    private TournamentFacts? _facts;
    private Tab _tab;
    private Filter _filter;
    private string? _staged, _unfolded; // Ids. Without a staged one, the stage shows the usual one.
    private int _shift; // How far the row was moved from today.
    private DateTime _day; // What was picked only counts on this day.
    private TournamentCabinet _cabinet = new();
    private TournamentCalendar _calendar = new();

    internal TournamentsPage(ConfigFile file)
    {
        _on = file.Bind("Tournaments page", "TournamentsPage", true, "Replaces the game's Tournaments page with the season on posters, and the next big tournament at the top.");
        // The tutorial points at things on the game's own page.
        GameParts.Fill(Plugin.Id, GamePart.Tournaments, () => _on.Value && !GlobalValues.IsTutorial && !_showsGames, Draw);
        try
        {
            new Harmony($"{Plugin.Id}.tournaments-page").Patch(AccessTools.Method(typeof(MainWindows), nameof(MainWindows.Show)), new HarmonyMethod(typeof(TournamentsPage), nameof(Opening)));
            _canReturn = true;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not follow which page opens, so the Tournaments page has no way to earlier years. {e}"); }
        _on.SettingChanged += (_, _) => GameParts.Refresh();
        GameEvents.CareerOpened += () =>
        {
            (_part, _box, _stage, _row, _bottom, _facts) = (null, null, null, null, null, null);
            (_tab, _filter, _staged, _unfolded, _shift, _showsGames) = (Tab.Season, Filter.All, null, null, 0, false);
            (_cabinet, _calendar) = (new(), new());
            TournamentFacts.Forget();
        };
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Tournaments"))
        .Header(T("Page"))
        .Toggle(T("New Tournaments page"), _on, T("The next big tournament at the top, posters for what comes after it, and every move in one place. Turn it off to get the game's own page back."));

    /// <summary>The page of one tournament belongs to the list, so Back from there still finds the game's page.</summary>
    private static void Opening(Windows __0)
    {
        try
        {
            if (_showsGames && MainWindows._instance is { } windows && __0 != windows._tournaments && __0 != windows._tournament) _showsGames = false;
        }
        catch (Exception e) { Plugin.Logger.LogError($"Could not follow which page opens. {e}"); }
    }

    internal static bool HasEarlierYears(DateTime today) => _canReturn && Statistics.FirstYear < today.Year;

    internal static void OpenEarlierYears()
    {
        _showsGames = true;
        GameParts.Refresh();
    }

    private void Draw(FilledPart part, Panel panel) => panel.Box(part.Height, box =>
    {
        (_part, _box, _stage, _row, _bottom) = (part, box, null, null, null);
        _facts = new();
        if (_day != _facts.Today) (_day, _staged, _unfolded, _shift, _calendar) = (_facts.Today, null, null, 0, new());
        NativeUi.Tabs(box, new[] { T("Season"), T("Winners"), T("Calendar") }, (int)_tab, to =>
        {
            _tab = (Tab)to;
            part.Refresh();
        }).Place(0f, 0f);
        switch (_tab)
        {
            case Tab.Season:
                DrawYear(box, _facts);
                DrawSeason();
                break;
            case Tab.Winners:
                _cabinet.Draw(box, _facts, DrawButtons, part.Refresh);
                DrawButtons();
                break;
            default:
                _calendar.Draw(box, _facts, ShowInSeason);
                return;
        }
        if (TournamentFacts.HasMvps) return;
        part.Work = () =>
        {
            if (TournamentFacts.ReadMvps()) return true;
            // Now with the MVP.
            if (_tab == Tab.Season) DrawStage();
            else _cabinet.DrawSide();
            return false;
        };
    });

    /// <summary>Puts a tournament on the stage or unfolds its poster. One that has neither opens on the game's own page.</summary>
    private void ShowInSeason(YearEvent picked)
    {
        if (!picked.IsBig && !picked.IsOpenToUs)
        {
            GamePages.OpenTournament(picked.Event);
            return;
        }
        (_tab, _filter, _shift) = (Tab.Season, Filter.All, 0);
        if (picked.IsBig) (_staged, _unfolded) = (picked.Id, null);
        else
        {
            _unfolded = picked.Id;
            var (row, today) = Row();
            _shift = row.FindIndex(e => e.Id == picked.Id) - today;
        }
        _part?.Refresh();
    }

    /// <summary>Three numbers about our year, at the top right.</summary>
    private static void DrawYear(Transform into, TournamentFacts facts)
    {
        if (facts.Main is not { } team) return;
        var maps = Statistics.In(new(new DateTime(facts.Today.Year, 1, 1), facts.Today)).Teams.GetValueOrDefault(team.Id)?.Maps ?? default;
        var isReading = Statistics.IsReading;
        var place = TeamPage.PlaceOf(team);
        var x = Wide;
        foreach (var (label, value) in new[]
        {
            (T("Prize money this year"), isReading ? "..." : Deal.Money(SquadFacts.PrizeMoneyOf(team))),
            (T("Maps won and lost this year"), isReading ? "..." : T($"{maps.Won} - {maps.Played - maps.Won}")),
            (T("World ranking"), place > 0 ? $"#{place}" : "-"),
        })
        {
            Add(value, White, true, 10f);
            Add(label, SquadFacts.Grey, false, 30f);
        }

        void Add(string text, Color ink, bool bold, float gap)
        {
            var words = Label(into, text, 15f, ink, bold);
            var wide = WidthOf(words);
            words.Place(x - wide, 6f, wide, 24f);
            x -= wide + gap;
        }
    }

    // The season

    private void DrawSeason()
    {
        DrawStage();
        DrawRow();
        DrawButtons();
    }

    private YearEvent? Find(string? id) => id == null ? null : _facts!.Events.FirstOrDefault(e => e.Id == id);

    private YearEvent? OnStage => Find(_staged) ?? _facts!.Usual();

    private void DrawStage()
    {
        var into = Fresh(ref _stage, "TournamentStage", StageTop);
        if (OnStage is { } shown) TournamentStage.Draw(into, _facts!, shown);
        else OneLine(into, T("No Major or tier 1 tournament this year."), 18f, SquadFacts.Light, 0f, 0f, Wide, TournamentStage.High, TextAlignmentOptions.Midline, least: Least);
    }

    /// <summary>
    /// The tournaments and national events for the row, those that are over first, and where today is among them. What the stage shows by itself
    /// isn't in the row.
    /// </summary>
    private (List<SeasonPoster> Row, int Today) Row()
    {
        const int soon = 41; // Days. Less than six weeks.
        var usual = _facts!.Usual();
        var all = _facts.Events.Where(e => e.IsOpenToUs && Passes(e)).ToList();
        var (national, today) = (_filter == Filter.All ? CupLists.Season(soon) : new(), WorldCup.Today);
        var over = all.Where(e => e.IsOver).Select(Club).Concat(national.Where(n => n.IsOver(today)).Select(National)).OrderBy(p => p.Start).ToList();
        // A smaller one that we play in comes first.
        var coming = all.Where(e => !e.IsOver && e.Id != usual?.Id).Select(Club).Concat(national.Where(n => !n.IsOver(today)).Select(National))
            .OrderBy(p => p.Event is { IsBig: false, Part: OurPart.Playing or OurPart.Qualifier } ? 0 : 1).ThenBy(p => p.Start).ToList();
        // The national event that is on or comes soon is always among the first ones from today on.
        if (_filter == Filter.All && CupLists.Near(soon) is { } near)
        {
            const int latest = TournamentPosters.Places - 2;
            var id = National(near).Id;
            var at = coming.FindIndex(p => p.Id == id);
            if (at > latest)
            {
                var poster = coming[at];
                coming.RemoveAt(at);
                coming.Insert(latest, poster);
            }
        }
        return (over.Concat(coming).ToList(), over.Count);

        static SeasonPoster Club(YearEvent e) => new(e, null);
        static SeasonPoster National(CupListed n) => new(null, n);

        bool Passes(YearEvent e) => _filter switch
        {
            Filter.Main => e.MainCan, Filter.Majors => e.Tier == TournamentType.Major, Filter.Academy => e.AcademyCan || e.Event.IsAcademyParticipant, _ => true,
        };
    }

    private void DrawRow()
    {
        var into = Fresh(ref _row, "TournamentPosters", HeadTop);
        var (row, today) = Row();
        var from = Mathf.Clamp(today + _shift, 0, Mathf.Max(0, row.Count - 1));
        var first = from;
        if (_unfolded != null && row.FindIndex(e => e.Id == _unfolded) == from + TournamentPosters.Places - 1) first++; // Else there is only room for half of it.
        var posters = Fill(into, Color.clear, 0f, RowTop - HeadTop, 0f, 0f).Rect;
        var shown = TournamentPosters.Draw(posters, _facts!, row, first, _unfolded, _unfolded ?? _staged, Pick);

        var title = OneLine(into, T("Coming up"), 20f, White, 0f, 0f, 260f, 34f, bold: true, least: 15f);
        // Also those that are over, as they are nowhere else.
        var closed = _facts!.Events.Where(e => !e.IsOpenToUs && e.Id != OnStage?.Id).ToList();
        if (closed.Count > 0)
            OneLine(into, T(closed.Count, "1 not open to us", $"{closed.Count} not open to us"), 15f, SquadFacts.Grey, WidthOf(title) + 34f, 0f, 320f, 34f, least: Least).Clickable(() => OpenClosed(closed));

        const float list = 190f, arrow = 34f, dates = 200f, high = 30f;
        TrainingPage.SmallList(into, new[] { T("All tournaments"), T("Open to the main team"), T("Majors"), T("Academy") }, (int)_filter, to =>
        {
            (_filter, _shift, _unfolded) = ((Filter)to, 0, null);
            Redraw();
        }, Wide - list, 2f, list, high);
        var x = Wide - list - 20f - arrow;
        var next = TrainingPage.SmallButton(into, ">", () => Move(first + shown - today), ButtonColor.Grey, x, 2f, high, 15f, arrow);
        next.Rect.name = "Posters next";
        next.Enabled = first + shown < row.Count;
        x -= dates + 6f;
        if (shown > 0)
        {
            var seen = row.Skip(first).Take(shown).ToList();
            OneLine(into, TournamentStage.Dates(seen.Min(e => e.Start), seen.Max(e => e.End)), 15f, White, x, 0f, dates, 34f, TextAlignmentOptions.Midline, least: Least);
        }
        x -= arrow + 6f;
        var back = TrainingPage.SmallButton(into, "<", () => Move(Math.Max(0, first - TournamentPosters.Places) - today), ButtonColor.Grey, x, 2f, high, 15f, arrow);
        back.Enabled = first > 0;
        if (_shift != 0 || _staged != null)
            OneLine(into, T("Back to today"), 15f, SquadFacts.Light, x - 180f, 0f, 160f, 34f, TextAlignmentOptions.MidlineRight, least: Least).Clickable(() =>
            {
                (_shift, _staged, _unfolded) = (0, null, null);
                DrawSeason();
            });

        void Move(int shift)
        {
            (_shift, _unfolded) = (shift, null);
            Redraw();
        }

        void Redraw()
        {
            DrawRow();
            DrawButtons();
        }
    }

    /// <summary>A Major or tier 1 tournament goes on the stage. A smaller one unfolds, and folds again on a second click.</summary>
    private void Pick(YearEvent picked)
    {
        if (picked.IsBig)
        {
            (_staged, _unfolded) = (picked.Id, null);
            DrawSeason();
            return;
        }
        _unfolded = _unfolded == picked.Id ? null : picked.Id;
        DrawRow();
        DrawButtons();
    }

    private void OpenClosed(IReadOnlyList<YearEvent> closed) =>
        OpenList(T("Not open to us"), closed.Select(e => (e.Name, TournamentStage.TierOf(e.Tier), TournamentStage.Dates(e), (Action)(() => ShowInSeason(e)))));

    /// <summary>A plain list of tournaments in a window. A click closes it first.</summary>
    internal static void OpenList(string title, IEnumerable<(string Name, string Tier, string Dates, Action Open)> rows)
    {
        var all = rows.ToList();
        ModMenu.Open(ModMenu.Window(Plugin.Id, title).Panel(panel =>
        {
            panel.Table(new(T("Name"), 260f) { FitText = true }, new(T("Tier"), 90f), new(T("Date")) { FitText = true });
            foreach (var (name, tier, dates, open) in all)
                panel.Row(new Cell[] { name, new(tier, Tone.Soft), new(dates, Tone.Soft) }, onClick: () =>
                {
                    ModMenu.Close(); // The game's pages don't open behind a window.
                    open();
                });
        }));
    }

    // The buttons

    private void DrawButtons()
    {
        const float gap = 16f;
        var into = Fresh(ref _bottom, "TournamentButtons", ButtonsTop);
        var facts = _facts!;
        if ((_tab == Tab.Winners ? _cabinet.Picked : Find(_unfolded) ?? OnStage) is not { } picked) return;
        var x = 0f;
        Add(T("Details"), () => GamePages.OpenTournament(picked.Event), ButtonColor.Cyan);
        if (_tab == Tab.Winners)
        {
            var show = Add(T("Show in season"), () => ShowInSeason(picked), ButtonColor.Grey);
            if (picked.IsBig || picked.IsOpenToUs) return;
            show.Enabled = false;
            show.Tooltip(T("It isn't open to us, so it has no poster."));
            return;
        }
        Add(T("Show in calendar"), () =>
        {
            _calendar.Show(picked.Start);
            _tab = Tab.Calendar;
            _part?.Refresh();
        }, ButtonColor.Grey);
        if (picked.State == TournamentState.InProgress || picked.IsOver)
            if (HasGroups(picked.Event)) Add(T("Group stage"), () => OpenGroups(picked.Event), ButtonColor.Grey);

        if (picked.State is TournamentState.Upcoming or TournamentState.Registration)
        {
            AddMoves(facts.Main, false);
            AddMoves(facts.Academy, true);
        }
        Add(T("Invitation rules"), () => ModMenu.Open(ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Tournaments"))), ButtonColor.Grey);

        void AddMoves(DataTeam? team, bool isAcademy)
        {
            if (team == null) return;
            var (isIn, isOtherIn) = (picked.Event.IsParticipant, picked.Event.IsAcademyParticipant);
            if (isAcademy) (isIn, isOtherIn) = (isOtherIn, isIn);
            if (isIn)
            {
                if (picked.State == TournamentState.Registration) Add(isAcademy ? T("Withdraw the academy") : T("Withdraw"), () => AskToWithdraw(picked, team), ButtonColor.Grey);
                return;
            }
            // Only a cheat lets the second team in.
            if (isOtherIn && !Invitations.BothTeamsMayEnter(picked.Event)) return;
            var invite = facts.InvitationsTo(picked).FirstOrDefault(i => i.ForAcademy == isAcademy);
            // The academy of a strong club could enter little, so its button only comes where it can.
            if (!isAcademy) AddRegister(team, invite != null ? T("Accept the invitation") : T("Register"));
            else if (picked.AcademyCan) AddRegister(team, invite != null ? T("Accept for the academy") : T("Register the academy"));
            if (invite != null)
                Add(isAcademy ? T("Decline for the academy") : T("Decline"), () =>
                {
                    DataEmails.Deactivate(invite.Email);
                    _part?.Refresh();
                }, ButtonColor.Grey);
        }

        void AddRegister(DataTeam team, string caption)
        {
            // The game's own way: it refuses, asks or signs the team up, and closes the invitation.
            var button = Add(caption, () => PopupCreator.Instance.RegisterForTournament(picked.Event, team, (Action)(() => _part?.Refresh())), ButtonColor.Green);
            if (facts.WhyNot(picked, team) is not { } reason) return;
            button.Enabled = false;
            button.Tooltip(reason);
        }

        NativeButton Add(string caption, Action onClick, ButtonColor color)
        {
            var button = NativeUi.Button(into, caption, onClick, color);
            var width = Mathf.Max(170f, button.Rect.sizeDelta.x - (button.IsNative ? 16f : 0f));
            button.Place(x, 0f, width, 40f);
            x += width + gap;
            return button;
        }
    }

    /// <summary>The game's own button withdraws without a question.</summary>
    private static void AskToWithdraw(YearEvent picked, DataTeam team) => NativeUi.Ask(T("Withdraw"), T($"Do you want to withdraw {team.Name} from {picked.Name}?"), () =>
    {
        if (picked.Event.State == TournamentState.Registration) picked.Event.RemoveParticipant(team.Id);
        _part?.Refresh();
    });

    private static bool HasGroups(DataTournament tournament) => tournament.Stages.Snapshot().Exists(s => s != null && s.StageType != StageType.Playoff);

    private static void OpenGroups(DataTournament tournament)
    {
        GamePages.OpenTournament(tournament);
        // The page has its tournament as soon as it is open.
        if (MainWindows._instance._currentWindow is { } window && window.TryCast<TournamentWindow>() is { } page && page._tournament?.Id == tournament.Id) page.ShowGroupStage(0);
    }

    private RectTransform Fresh(ref NativePart? part, string name, float top)
    {
        part?.Remove();
        part = Fill(_box!, Color.clear, 0f, top, 0f, 0f);
        part.Rect.name = name;
        return part.Rect;
    }
}
