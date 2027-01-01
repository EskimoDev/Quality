using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using QualityLib;
using TMPro;
using UnityEngine;
using static Quality.CardParts;

namespace Quality;

/// <summary>
/// The Squad page in place of the game's own, for every club: the club at the top, the five as cards, the others in a table, and what can be done
/// with the player who is picked. The game's page stays behind it, and every move goes through its buttons.
/// </summary>
internal sealed class SquadPage
{
    private const float Wide = 1617f, CardsTop = 138f, TabsTop = 484f, TableTop = 536f, SideLeft = 1001f, ButtonsTop = 887f;
    private static readonly int[] Months = { 1, 3, 6, 12 };
    private const int UsualMonths = 1; // Its place in the list.

    private static FilledPart? _part;

    /// <summary>Whether the open Squad page is this one. Then the buttons Contracts and Agreed terms are on it, and not in the bar at the top.</summary>
    internal static bool IsShown => _part?.IsOpen == true;

    /// <summary>After something it shows has changed that the game's page knows nothing about, such as who is away with their country.</summary>
    internal static void Refresh() => _part?.Refresh();

    private readonly ConfigEntry<bool> _on, _whole;
    private readonly Dictionary<SquadTab, ConfigEntry<string>> _columns = new();
    private RectTransform? _box;
    private NativePart? _side, _bottom, _period;
    private SquadFacts? _facts;
    private SquadCards? _cards;
    private SquadTable? _table;
    private SquadTab _tab;
    private int _months = UsualMonths;
    private (SquadFigure Figure, bool Down)? _sorted;
    private readonly List<string> _picked = new(); // Ids of up to two players, in the order they were clicked.

    internal SquadPage(ConfigFile file)
    {
        _on = file.Bind("Squad", "SquadPage", true, "Replaces the game's Squad page with one that shows form, contracts and every move for a player in one place.");
        _whole = file.Bind("Squad", "SquadWholeClub", false, "Whether the table on the new Squad page also has the starters, and not only the bench and the academy.");
        foreach (var tab in Enum.GetValues<SquadTab>())
        {
            var usual = string.Join(", ", SquadFacts.FiguresOf(tab));
            _columns[tab] = file.Bind("Squad", $"SquadColumns{tab}", usual, $"The columns of the table on the tab {tab} of the new Squad page, up to {SquadTable.MostFigures} of: {string.Join(", ", Enum.GetNames<SquadFigure>())}.");
        }
        foreach (var setting in _columns.Values) setting.SettingChanged += (_, _) => _part?.Refresh();
        _whole.SettingChanged += (_, _) => _part?.Refresh();
        // The tutorial points at things on the game's own page.
        GameParts.Fill(Plugin.Id, GamePart.Squad, () => _on.Value && !GlobalValues.IsTutorial, Draw);
        _on.SettingChanged += (_, _) => GameParts.Refresh();
        GameEvents.CareerOpened += () =>
        {
            (_tab, _months, _sorted) = (SquadTab.Overview, UsualMonths, null);
            _picked.Clear();
            (_part, _box, _side, _bottom, _period, _facts, _cards, _table) = (null, null, null, null, null, null, null, null);
        };
        // Unlike a signing, these don't draw the page again by themselves.
        GameEvents.Left += _ => _part?.Refresh();
        GameEvents.Listed += _ => _part?.Refresh();
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Squad"))
        .Toggle(T("New Squad page"), _on, T("The five as large cards, bench and academy in a table, and form, contracts and every move in one place. Turn it off to get the game's own page back."))
        .Resets(_columns.Values.Append<ConfigEntryBase>(_whole).ToArray()); // Both are chosen on the page itself.

    private void Draw(FilledPart part, Panel panel) => panel.Box(part.Height, box =>
    {
        (_part, _box, _side, _bottom, _table) = (part, box, null, null, null);
        _facts = new(part.Team!, Months[_months]);
        _picked.RemoveAll(id => _facts.People.All(p => p.Player.Id != id)); // They have left, or this is another club.
        DrawClub(box, _facts);
        _cards = new(box, _facts, CardsTop, Wide, Pick);
        NativeUi.Tabs(box, new[] { T("Overview"), T("Form"), T("Contracts") }, (int)_tab, to => Open((SquadTab)to)).Place(0f, TabsTop);
        const float months = 180f, people = 200f, words = 150f, gap = 12f, listTop = TabsTop + 5f, listHigh = 30f;
        _period = TrainingPage.SmallList(box, Months.Select(SquadSide.PeriodName).ToList(), _months, to =>
        {
            _months = to;
            _part?.Refresh();
        }, SquadTable.Wide - words - people - months - 2f * gap, listTop, months, listHigh);
        _period.Rect.name = "Period";
        TrainingPage.SmallList(box, new[] { T("Bench and academy"), T("Whole club") }, _whole.Value ? 1 : 0, to => _whole.Value = to == 1, SquadTable.Wide - words - people - gap, listTop, people, listHigh)
            .Rect.name = "People";
        var columns = OneLine(box, T("Choose columns"), 15f, SquadFacts.Light, SquadTable.Wide - words, listTop, words, listHigh, TextAlignmentOptions.MidlineRight, least: Least);
        columns.Rect.name = "Columns";
        columns.Clickable(ChooseColumns);
        DrawTab();
    });

    // The columns

    /// <summary>The chosen columns of the open tab, or the usual ones if none of what is in the settings file can be used.</summary>
    private List<SquadFigure> Columns()
    {
        var chosen = _columns[_tab].Value.Split(',').Select(name => Enum.TryParse<SquadFigure>(name.Trim(), true, out var figure) && Enum.IsDefined(figure) ? figure : (SquadFigure?)null)
            .OfType<SquadFigure>().Distinct().Take(SquadTable.MostFigures).ToList();
        return chosen.Count > 0 ? chosen : SquadFacts.FiguresOf(_tab).ToList();
    }

    private void ChooseColumns()
    {
        var name = _tab switch { SquadTab.Form => T("Form"), SquadTab.Contracts => T("Contracts"), _ => T("Overview") };
        var window = ModMenu.Window(Plugin.Id, T("Choose columns")).Note(T($"For the table on {name}, from one to {SquadTable.MostFigures} of them."));
        foreach (var figure in Enum.GetValues<SquadFigure>())
            window.Toggle(SquadFacts.NameOf(figure), () => Columns().Contains(figure), on =>
            {
                // With too many or none nothing changes, and the switch goes back by itself.
                var columns = Columns();
                if (on && columns.Count < SquadTable.MostFigures) columns.Add(figure);
                else if (!on && columns.Count > 1) columns.Remove(figure);
                _columns[_tab].Value = string.Join(", ", columns.OrderBy(f => f));
            });
        ModMenu.Open(window.WindowAction(T("Usual columns"), () =>
        {
            _columns[_tab].Value = (string)_columns[_tab].DefaultValue;
            ModMenu.Refresh();
        }, () => true));
    }

    private void Open(SquadTab tab)
    {
        (_tab, _sorted) = (tab, null);
        DrawTab();
    }

    /// <summary>A second player is compared with the first, and a third takes the place of the second. Someone who is picked is let go.</summary>
    private void Pick(DataPlayer player)
    {
        if (!_picked.Remove(player.Id))
        {
            if (_picked.Count == 2) _picked.RemoveAt(1);
            _picked.Add(player.Id);
        }
        DrawPicked();
    }

    private void Sort(SquadFigure figure)
    {
        // The best first, and for a contract the one that ends first.
        var down = figure != SquadFigure.Ends;
        _sorted = _sorted is not { } now || now.Figure != figure ? (figure, down) : now.Down == down ? (figure, !down) : null;
        DrawTable();
        _table!.Mark(_picked);
    }

    /// <summary>What the open tab changes. The cards keep all but their figures.</summary>
    private void DrawTab()
    {
        _cards!.ShowFigures(_tab);
        DrawTable();
        DrawPicked();
    }

    private void DrawTable()
    {
        _table?.Part.Remove();
        var columns = Columns();
        if (_sorted is { } by && !columns.Contains(by.Figure)) _sorted = null; // Its column has gone.
        _table = new(_box!, _facts!, columns, _whole.Value, _sorted, 0f, TableTop, Sort, Pick);
    }

    private void DrawPicked()
    {
        _cards!.Mark(_picked);
        _table!.Mark(_picked);
        // Contracts only has something about a period in a chosen column or in the comparison.
        _period!.Enabled = _tab != SquadTab.Contracts || _picked.Count == 2 || Columns().Any(c => c is SquadFigure.Rating or SquadFigure.KillsPerDeath or SquadFigure.Maps);
        var picked = _picked.Select(id => _facts!.People.First(p => p.Player.Id == id)).ToList();
        SquadSide.Draw(Fresh(ref _side, "SquadSide"), _facts!, _tab, picked, SideLeft, TableTop, Wide - SideLeft, Pick);
        DrawButtons(Fresh(ref _bottom, "SquadButtons"), _facts!, picked.Select(p => p.Player).ToList());
    }

    private RectTransform Fresh(ref NativePart? part, string name)
    {
        part?.Remove();
        part = Fill(_box!, Color.clear, 0f, 0f, 0f, 0f);
        part.Rect.name = name;
        return part.Rect;
    }

    // The club

    private static void DrawClub(Transform into, SquadFacts facts)
    {
        var team = facts.Team;
        // The game's page has just been filled with this club, so its words and stars are right, and in the player's language.
        var page = MainWindows._instance._currentWindow.TryCast<SquadWindow>()!;
        const float logo = 111f, left = 126f;
        Fill(into, SquadCards.ColorOf(team.HexColor) ?? Hex(0x1b1e29), 0f, 0f, logo, logo);
        NativeUi.Logo(into, team).PlaceInMiddle(0f, 0f, logo, logo);
        if (!string.IsNullOrEmpty(team.Country)) NativeUi.Flag(into, team.Country).PlaceInMiddle(left, 10f, 29f, 20f);
        OneLine(into, page._teamName.text, page._teamName.fontSize, White, left + 43f, 0f, 850f, 40f, least: 15f);
        NativeUi.Stars(into, page._rating.fillAmount * 5f).Place(left, 43f, 120f, 30f);

        var x = left;
        foreach (var (caption, open) in TeamButtons.OnSquad(team).Prepend((page._moreInfoButtonText.text, () => page.OnMoreInfo())))
        {
            var button = TrainingPage.SmallButton(into, caption, open, ButtonColor.Cyan, x, 81f);
            x += button.Rect.sizeDelta.x + 4f;
        }

        var (health, morale, cohesion) = facts.Bars();
        x = Mathf.Max(x + 10f, 391f);
        var each = Mathf.Min(228f, (1070f - x) / 3f);
        foreach (var (label, share, kind) in new[]
        {
            (page._physicalLabel.text, health, SquadStateHoverTooltip.StateKind.Physical), (page._moraleLabel.text, morale, SquadStateHoverTooltip.StateKind.Morale),
            (page._cohesionLabel.text, cohesion, SquadStateHoverTooltip.StateKind.Cohesion),
        })
        {
            var bar = Fill(into, Color.clear, x, 48f, each - 12f, 50f);
            bar.Rect.gameObject.AddComponent<SquadStateHoverTooltip>()._kind = kind; // The game's own words about it.
            bar.Rect.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
            OneLine(bar.Rect, label, 15f, SquadFacts.Light, 0f, 0f, each - 16f, 22f, least: Least);
            NativeUi.Meter(bar.Rect, share).Place(0f, 27f, Mathf.Min(208f, each - 14f), 20f);
            x += each;
        }

        var club = facts.Club();
        for (var i = 0; i < club.Count; i++)
        {
            const float high = 22f, step = 36f;
            var (at, width) = i < 3 ? (1080f, 240f) : (1362f, Wide - 1362f);
            var y = 8f + i % 3 * step;
            var value = Label(into, club[i].Value, 16f, White, bold: true);
            var taken = Mathf.Min(width * 0.5f, WidthOf(value));
            value.Remove();
            OneLine(into, club[i].Label, 15f, SquadFacts.Grey, at, y, width - taken - 8f, high, least: Least);
            OneLine(into, club[i].Value, 16f, White, at + width - taken, y, taken, high, TextAlignmentOptions.MidlineRight, bold: true, least: Least);
        }
    }

    // The buttons

    private void DrawButtons(Transform into, SquadFacts facts, IReadOnlyList<DataPlayer> picked)
    {
        const float gap = 16f;
        var x = 0f;
        var row = Fill(into, Color.clear, 0f, ButtonsTop, 0f, 0f).Rect;
        if (picked.Count == 2)
        {
            var (one, other) = (picked[0], picked[1]);
            if (facts.IsOwn)
            {
                var swap = Add(T("Swap the two"), () => AskToSwap(one, other), ButtonColor.Cyan);
                if (SquadActions.WhyNoSwap(one, other) is { } reason)
                {
                    swap.Enabled = false;
                    swap.Tooltip(reason);
                }
            }
            var full = Add(T("Full comparison"), () => UserComparisonWindow.Show(one, other), ButtonColor.Grey); // Where the game's menu on a right-click leads, too.
            if (facts.IsHidden(one) || facts.IsHidden(other))
            {
                // That window shows wages and potential of everyone.
                full.Enabled = false;
                full.Tooltip(T("Your scout can't judge both of them."));
            }
            return;
        }
        if (picked.Count == 1)
        {
            var player = picked[0];
            // The list is empty for another club.
            foreach (var action in SquadActions.For(player))
            {
                var isMain = action.Move is SquadStep.Bench or SquadStep.Start or SquadStep.CallUp;
                var isLeader = action.Move == SquadStep.MakeIgl && player.IsIGL;
                var button = Add(isLeader ? T("Is the IGL") : NameOf(action.Move), action.Run, isMain ? ButtonColor.Cyan : ButtonColor.Grey);
                button.Rect.name = $"Move {action.Move}";
                if (action.WhyNot is not { } reason) continue;
                button.Enabled = false;
                button.Tooltip(reason);
            }
            // They all stay left of the panel, which can be higher than the table.
            if (x - gap > SquadTable.Wide) row.localScale = new Vector3(SquadTable.Wide / (x - gap), SquadTable.Wide / (x - gap), 1f);
            return;
        }
        if (_tab == SquadTab.Contracts && facts.IsOwn)
        {
            if (ContractWindow.HasButton) Add(T("Renew contracts"), ContractWindow.Open, ButtonColor.Cyan);
            if (AgreedPage.HasButton) Add(T("All agreed terms"), () => AgreedPage.Show(null), ButtonColor.Grey);
        }
        if (x == 0f)
            OneLine(row, facts.IsOwn ? T("Click a player for facts and moves, click a second one to compare the two.") : T("Click a player for facts, click a second one to compare the two."),
                15f, SquadFacts.Grey, 0f, 0f, SquadTable.Wide, 24f, least: Least);

        NativeButton Add(string caption, Action onClick, ButtonColor color)
        {
            var button = NativeUi.Button(row, caption, onClick, color);
            var width = Mathf.Max(170f, button.Rect.sizeDelta.x - (button.IsNative ? 16f : 0f));
            button.Place(x, 0f, width, 40f);
            x += width + gap;
            return button;
        }
    }

    private void AskToSwap(DataPlayer one, DataPlayer other)
    {
        var (leaves, enters) = _facts!.In(SquadGroup.Starters).Any(p => p.Player.Id == one.Id) ? (one, other) : (other, one);
        var window = ModMenu.Window(Plugin.Id, T("Swap the two")).Choices(380f).Note(T($"{leaves.Nick} goes to the bench and {enters.Nick} starts."));
        if (leaves.IsIGL) window.Note(T($"{leaves.Nick} is the in-game leader. The game picks a new one."));
        ModMenu.Open(window.WindowAction(T("Swap"), () =>
        {
            ModMenu.Close();
            if (!SquadActions.Swap(one, other)) Messages.Show(T("The two could not be swapped."));
        }, () => SquadActions.WhyNoSwap(one, other) == null).LastButton(T("Cancel"), () => ModMenu.Close()));
    }

    private static string NameOf(SquadStep move) => move switch
    {
        SquadStep.Bench => T("Put on the bench"), SquadStep.Start => T("Make a starter"), SquadStep.CallUp => T("Call up"), SquadStep.ToAcademy => T("Send to academy"),
        SquadStep.MakeIgl => T("Make IGL"), SquadStep.ContractTalks => T("Contract talks"), SquadStep.TransferList => T("Transfer list"), SquadStep.EndLoan => T("End the loan"), _ => T("Release"),
    };
}
