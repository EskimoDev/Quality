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
/// The Scouting page in place of the game's own: a search in words, everyone it finds in a table, and what can be done with the person who is
/// picked. The game's page stays behind it.
/// </summary>
internal sealed class ScoutingPage
{
    private const float Wide = 1617f, SideLeft = 1003f, SentenceTop = 56f, SmallTop = 160f, TabsTop = 218f, TableTop = 268f, ButtonsTop = 889f, PagesWide = 460f;
    private const float SearchWait = 0.15f; // Seconds after the last letter.
    private const int MostOurs = 6; // In the group above the table.

    private readonly ConfigEntry<bool> _on;
    private readonly Dictionary<(SquadTab Tab, bool Staff), ConfigEntry<string>> _columns = new();
    private readonly StatFilters _filters = new(EventTiers.All, 3);
    private readonly List<string> _picked = new(); // Ids of up to two people. One of ours stands on the right.
    private FilledPart? _part;
    private RectTransform? _box;
    private NativePart? _small, _side, _bottom, _pages;
    private NativeControl<string>? _search;
    private ScoutingFacts? _facts;
    private ScoutingTable? _table;
    private ScoutingFound? _found;
    private ScoutingSentence _players = null!, _staff = null!;
    private List<ScoutingPerson> _ours = new(); // Shown above the table.
    private bool _isStaff, _isStale, _isSorted, _isTurned; // Stale after another question, sorted after another order, turned after another page of the same answer.
    private PlayerRoles _asked; // What the panel was drawn for.
    private SquadTab _tab;
    private (ScoutingColumn By, bool Down) _order;
    private int _page;
    private float? _searchAt;
    private int _seen; // The last frame the page was open in.
    private int? _caret; // Where it stands while the search field is typed in.

    internal ScoutingPage(ConfigFile file)
    {
        _on = file.Bind("Scouting", "ScoutingPage", true, "Replaces the game's Scouting page with a search in words, a table with form and contracts, and every move for a player in one place.");
        foreach (var staff in new[] { false, true })
            foreach (var tab in TabsOf(staff))
            {
                var setting = file.Bind("Scouting", $"Scouting{(staff ? "Staff" : "")}Columns{tab}", string.Join(", ", ScoutingFacts.ColumnsOf(tab, staff)),
                    $"The columns of the {(staff ? "staff" : "players")} on the tab {tab} of the new Scouting page, up to {ScoutingFacts.MostColumns} of: {string.Join(", ", ScoutingFacts.ChoicesOf(staff))}.");
                setting.SettingChanged += (_, _) => _part?.Refresh();
                _columns[(tab, staff)] = setting;
            }
        Reset();
        // The tutorial points at things on the game's own page.
        GameParts.Fill(Plugin.Id, GamePart.Scouting, () => _on.Value && !GlobalValues.IsTutorial, Draw);
        _on.SettingChanged += (_, _) => GameParts.Refresh();
        GameEvents.CareerOpened += Reset;
        // Unlike a signing, these don't draw the page again by themselves.
        GameEvents.Left += _ => ReadAgain();
        GameEvents.Listed += _ => ReadAgain();
    }

    /// <summary>Someone's club, contract or place on the transfer list may have changed.</summary>
    private void ReadAgain()
    {
        ScoutingPeople.Renew();
        _part?.Refresh();
    }

    internal void AddRow() => ModMenu.Page(Plugin.Id, "Quality").SubPage(T("Squad"))
        .Toggle(T("New Scouting page"), _on, T("Say in a sentence whom you look for, and see form, contracts and every move in one place. Turn it off to get the game's own page back."))
        .Resets(_columns.Values.Cast<ConfigEntryBase>().ToArray()); // They are chosen on the page itself.

    private ScoutingSentence Sentence => _isStaff ? _staff : _players;

    /// <summary>Staff play no matches.</summary>
    private static SquadTab[] TabsOf(bool staff) => staff ? new[] { SquadTab.Overview, SquadTab.Contracts } : Enum.GetValues<SquadTab>();

    private static string NameOf(SquadTab tab) => tab switch { SquadTab.Form => T("Form"), SquadTab.Contracts => T("Contracts"), _ => T("Overview") };

    private void Reset()
    {
        (_part, _box, _small, _side, _bottom, _pages, _search, _facts, _table, _found) = (null, null, null, null, null, null, null, null, null, null);
        (_isStaff, _isStale, _isSorted, _isTurned, _tab, _order, _page, _searchAt, _seen) = (false, false, false, false, SquadTab.Overview, (ScoutingColumn.Skill, true), 1, null, 0);
        _picked.Clear();
        _ours = new();
        _players = new(false, Changed);
        _staff = new(true, Changed);
    }

    /// <summary>The question is another one, so the first page is shown on the next frame.</summary>
    private void Changed() => (_page, _isStale) = (1, true);

    private void Draw(FilledPart part, Panel panel) => panel.Box(part.Height, box =>
    {
        // This is also drawn again while it is open, and then nobody has to be read again.
        if (Time.frameCount > _seen + 2)
        {
            ScoutingPeople.Renew();
            _caret = null;
        }
        _seen = Time.frameCount;
        if (_searchAt != null) _page = 1; // The letters typed last count from now on.
        (_part, _box, _small, _side, _bottom, _pages, _table, _searchAt) = (part, box, null, null, null, null, null, null);
        if (part.Visit is { } visit)
        {
            (_isStaff, _page) = (visit.Staff, 1);
            _picked.Clear();
            Sentence.Arrive(visit);
        }
        if (_isStaff && _tab == SquadTab.Form) _tab = SquadTab.Overview;
        var time = _filters.Time();
        _facts = new(_filters.Question, time.Choices[time.Current]);
        KeepOrder();
        NativeUi.Tabs(box, new[] { T("Players"), T("Staff") }, _isStaff ? 1 : 0, to =>
        {
            (_isStaff, _page, _order) = (to == 1, 1, (ScoutingColumn.Skill, true));
            _picked.Clear();
            part.Refresh();
        }).Place(0f, 0f);
        var club = ScoutingFacts.Club();
        for (var i = 0; i < club.Count; i++) TransfersPage.Pair(box, i < 3 ? 1080f : 1362f, i % 3 * 36f, i < 3 ? 240f : Wide - 1362f, club[i].Label, club[i].Value);
        _search = NativeUi.SearchBox(box, typed =>
        {
            Sentence.Search(typed);
            _searchAt = Time.unscaledTime + SearchWait;
        }, T("Search")).Place(751f, SmallTop - 3f, 200f, 34f);
        ShowSearch();
        var field = _search.Rect.GetComponentInChildren<TMP_InputField>(true);
        if (_caret is { } caret && field != null)
        {
            // The page was drawn again in the middle of a word.
            field.onFocusSelectAll = false;
            field.ActivateInputField();
            field.caretPosition = caret;
        }

        var tabs = TabsOf(_isStaff);
        NativeUi.Tabs(box, tabs.Select(NameOf).ToList(), Array.IndexOf(tabs, _tab), to =>
        {
            _tab = tabs[to];
            if (KeepOrder()) Changed();
            else DrawTable();
        }).Place(0f, TabsTop);
        DrawFilters(box, part);
        Show();

        var (checkAt, starred, wasCovered) = (0f, DataSavedUsers.Saved.Count, GamePages.IsCovered());
        part.Work = () =>
        {
            _seen = Time.frameCount;
            _caret = field != null && field.isFocused ? field.caretPosition : null;
            if (Time.unscaledTime >= checkAt)
            {
                checkAt = Time.unscaledTime + 0.4f;
                // An offer may have been sent in the window that was open, or someone taken off the transfer list.
                var isCovered = GamePages.IsCovered();
                if (wasCovered && !isCovered)
                {
                    ReadAgain();
                    return false;
                }
                wasCovered = isCovered;
                // A star can also change in the game's menu on a right-click.
                if (DataSavedUsers.Saved.Count != starred)
                {
                    part.Refresh();
                    return false;
                }
            }
            if (Time.unscaledTime >= _searchAt)
            {
                _searchAt = null;
                Changed();
            }
            if (_isStale || _isSorted) Show();
            else if (_isTurned) DrawTable();
            return true;
        };
    });

    /// <summary>Puts the text of the question into the search field.</summary>
    private void ShowSearch() => _search!.Value = Sentence.Question.Text ?? "";

    /// <summary>Which matches count, and the columns.</summary>
    private void DrawFilters(Transform box, FilledPart part)
    {
        const float words = 125f, gap = 8f, top = TabsTop + 5f, high = 30f;
        var x = SquadTable.Wide - words;
        var columns = OneLine(box, T("Choose columns"), 15f, SquadFacts.Light, x, top, words, high, TextAlignmentOptions.Right, least: Least);
        columns.Rect.name = "Columns";
        columns.Clickable(ChooseColumns);
        if (_isStaff) return;
        // Wide enough for the longest choice in English, with the arrow.
        List(_filters.Time(), 155f, "Period");
        List(_filters.Places(), 160f, "Places");
        List(_filters.Events(), 170f, "Events");

        void List((string Label, IReadOnlyList<string> Choices, int Current, Action<int> Pick) filter, float width, string name)
        {
            x -= width + gap;
            TrainingPage.SmallList(box, filter.Choices, filter.Current, to =>
            {
                filter.Pick(to);
                _page = 1;
                part.Refresh();
            }, x, top, width, high).Rect.name = name;
        }
    }

    // The columns

    /// <summary>The chosen columns of the open tab, or the usual ones if none of what is in the settings file can be used.</summary>
    private List<ScoutingColumn> Columns()
    {
        var choices = ScoutingFacts.ChoicesOf(_isStaff);
        var chosen = _columns[(_tab, _isStaff)].Value.Split(',').Select(name => Enum.TryParse<ScoutingColumn>(name.Trim(), true, out var column) ? column : ScoutingColumn.Nick)
            .Where(choices.Contains).Distinct().Take(ScoutingFacts.MostColumns).ToList();
        return chosen.Count > 0 ? chosen : ScoutingFacts.ColumnsOf(_tab, _isStaff).ToList();
    }

    /// <summary>Goes back to the skill if the column of the order has gone.</summary>
    /// <returns>Whether the order is another one now.</returns>
    private bool KeepOrder()
    {
        if (_order.By <= ScoutingColumn.Skill || Columns().Contains(_order.By)) return false;
        _order = (ScoutingColumn.Skill, true);
        return true;
    }

    private void ChooseColumns()
    {
        var (setting, staff, name) = (_columns[(_tab, _isStaff)], _isStaff, NameOf(_tab));
        var window = ModMenu.Window(Plugin.Id, T("Choose columns")).Note(T($"For the table on {name}, from one to {ScoutingFacts.MostColumns} of them."));
        foreach (var column in ScoutingFacts.ChoicesOf(staff))
            window.Toggle(ScoutingFacts.NameOf(column, staff), () => Columns().Contains(column), on =>
            {
                // With too many or none nothing changes, and the switch goes back by itself.
                var columns = Columns();
                if (on && columns.Count < ScoutingFacts.MostColumns) columns.Add(column);
                else if (!on && columns.Count > 1) columns.Remove(column);
                setting.Value = string.Join(", ", columns.OrderBy(c => c));
            });
        ModMenu.Open(window.WindowAction(T("Usual columns"), () =>
        {
            setting.Value = (string)setting.DefaultValue;
            ModMenu.Refresh();
        }, () => true));
    }

    // The answer

    /// <summary>Asks the question and draws what depends on the answer.</summary>
    private void Show()
    {
        var onlyOrder = _isSorted && !_isStale;
        (_isStale, _isSorted) = (false, false);
        _found = ScoutingPeople.Find(_facts!.Sorted(Sentence.Question, _order.By, _order.Down));
        DrawTable();
        if (onlyOrder) return;
        DrawSmall();
        if (_side == null || _asked != Sentence.Question.Roles) DrawPicked(); // Nothing else of the question changes the panel.
        Sentence.Draw(_box!, SentenceTop); // Last, as its menus lie above the rest.
    }

    /// <summary>The line below the sentence.</summary>
    private void DrawSmall()
    {
        const float high = 28f, most = 125f, countLeft = 565f;
        _small?.Remove();
        _small = Fill(_box!, Color.clear, 0f, SmallTop, 0f, 0f);
        var sentence = Sentence;
        var x = 0f;
        Word(T("Watchlist only"), sentence.Question.StarredOnly, "Watchlist only", () =>
        {
            sentence.SwitchStarred();
            Changed();
        });
        Word(T("More conditions"), ScoutingConditions.Count(sentence.Question) > 0, "More conditions", () => ScoutingConditions.Open(sentence));
        Word(T("Saved searches"), false, "Saved searches", () => ScoutingConditions.OpenSaved(sentence, ShowSearch));
        Word(T("Clear all"), false, "Clear all", () =>
        {
            sentence.Clear();
            ShowSearch();
            Changed();
        });
        var (found, all) = (_found!.People.Count, ScoutingPeople.Everyone(_isStaff).Count);
        var count = OneLine(_small.Rect, T($"{found:N0} of {all:N0} found"), 15f, SquadFacts.Grey, countLeft, 0f, 735f - countLeft, high, TextAlignmentOptions.Right, least: Least);
        count.Rect.name = "Found";
        if (_found.LeftOut is > 0 and var hidden) count.Tooltip(T(hidden, "1 more fits the rest, but our scout can't judge them.", $"{hidden:N0} more fit the rest, but our scout can't judge them."));

        void Word(string text, bool isSet, string name, Action click)
        {
            var label = OneLine(_small!.Rect, text, 15f, isSet ? SquadFacts.Orange : SquadFacts.Light, x, 0f, most, high, TextAlignmentOptions.Left, bold: isSet, least: Least);
            var width = Mathf.Min(most, WidthOf(label));
            label.Rect.sizeDelta = new Vector2(width, label.Rect.sizeDelta.y);
            label.Rect.name = name;
            label.Clickable(click);
            x += width + 20f;
        }
    }

    private void DrawTable()
    {
        _isTurned = false;
        _table?.Part.Remove();
        _pages?.Remove();
        _pages = null;
        _ours = OursToShow();
        var (people, room) = (Below(), ScoutingTable.RoomBelow(_ours.Count));
        var pages = Math.Max(1, (people.Count + room - 1) / room);
        _page = Math.Clamp(_page, 1, pages);
        var name = _ours.Count == 0 ? "" : ScoutingFacts.NameOfOurs(ScoutingFacts.PlaceOf(Picked()[0], Sentence.Question.Roles));
        _table = new(_box!, _facts!, people.Skip((_page - 1) * room).Take(room).ToList(), Columns(), _isStaff, _order, TableTop, Sort, Pick, _ours, name);
        _table.Mark(_picked);
        if (pages > 1) _pages = NativeUi.PageNumbers(_box!, pages, _page, to => (_page, _isTurned) = (to, true)).Place(SquadTable.Wide - PagesWide, ButtonsTop - 5f);
    }

    /// <summary>Who was found, without those who stand above already.</summary>
    private IReadOnlyList<ScoutingPerson> Below() => _ours.Count == 0 ? _found!.People : _found!.People.Where(p => _ours.All(o => o.Id != p.Id)).ToList();

    /// <summary>While someone is compared with one of ours: all of ours for that place, and the one of the comparison in any case.</summary>
    private List<ScoutingPerson> OursToShow()
    {
        var picked = Picked();
        if (picked.Count < 2 || !ScoutingFacts.IsOurs(picked[1]) || ScoutingFacts.IsOurs(picked[0])) return new();
        var ours = _facts!.OursOf(ScoutingFacts.PlaceOf(picked[0], Sentence.Question.Roles)).Take(MostOurs).ToList();
        if (ours.All(p => p.Id != picked[1].Id))
        {
            if (ours.Count == MostOurs) ours.RemoveAt(MostOurs - 1);
            ours.Insert(0, picked[1]);
        }
        return ours;
    }

    private void Sort(ScoutingColumn by)
    {
        _order = (by, _order.By == by ? !_order.Down : ScoutingFacts.StartsDown(by));
        (_page, _isSorted) = (1, true);
    }

    // Who is picked

    /// <summary>Whoever is picked stays, also when the search no longer finds them.</summary>
    private List<ScoutingPerson> Picked()
    {
        if (_picked.Count == 0) return new();
        var everyone = ScoutingPeople.Everyone(_isStaff);
        var people = _picked.Select(id => everyone.FirstOrDefault(p => p.Id == id)).OfType<ScoutingPerson>().ToList();
        if (people.Count < _picked.Count) _picked.RemoveAll(id => people.All(p => p.Id != id)); // They have retired.
        return people;
    }

    /// <summary>A second player is compared with the first, and a third takes the place of the second. Someone who is picked is let go. Staff aren't compared.</summary>
    private void Pick(ScoutingPerson person)
    {
        if (!_picked.Remove(person.Id))
        {
            if (_isStaff) _picked.Clear();
            else if (_picked.Count == 2) _picked.RemoveAt(1);
            _picked.Add(person.Id);
            if (Picked() is { Count: 2 } two && ScoutingFacts.IsOurs(two[0]) && !ScoutingFacts.IsOurs(two[1])) _picked.Reverse();
        }
        ShowPicked();
    }

    /// <summary>Only moves the light in the table, unless our own players come or go above it.</summary>
    private void ShowPicked()
    {
        var ours = OursToShow();
        if (ours.Select(p => p.Id).SequenceEqual(_ours.Select(p => p.Id))) _table!.Mark(_picked);
        else
        {
            _ours = ours;
            // Other people fit on a page now, so turn to the one with the first who is picked.
            var at = _picked.Count == 0 ? -1 : Below().ToList().FindIndex(p => p.Id == _picked[0]);
            if (at >= 0) _page = at / ScoutingTable.RoomBelow(ours.Count) + 1;
            _isTurned = true;
        }
        DrawPicked();
    }

    /// <summary>The panel and the buttons.</summary>
    private void DrawPicked()
    {
        _side?.Remove();
        _bottom?.Remove();
        _side = Fill(_box!, Color.clear, 0f, 0f, 0f, 0f);
        _side.Rect.name = "ScoutingSide";
        _bottom = Fill(_box!, Color.clear, 0f, ButtonsTop, 0f, 0f);
        _bottom.Rect.name = "ScoutingButtons";
        const float width = Wide - SideLeft;
        _asked = Sentence.Question.Roles;
        var picked = Picked();
        if (picked.Count == 0)
        {
            OneLine(_bottom.Rect, _isStaff ? T("Click someone for facts and moves, or a job to search for it.") : T("Click a player for facts and moves, or a need to search for it."), 15f, SquadFacts.Grey, 0f, 0f, 470f, 40f, least: Least);
            if (_isStaff) ScoutingSide.DrawOurStaff(_side.Rect, SideLeft, TableTop, width, Search);
            else ScoutingSide.DrawNobody(_side.Rect, _facts!, SideLeft, TableTop, width, Search, Pick);
            return;
        }
        var (person, asked) = (picked[0], Sentence.Question.Roles);
        var buttons = new List<(string Text, string Name, string? Hint, bool IsOn, Action Run)>();
        if (picked.Count == 2)
        {
            var other = picked[1];
            ScoutingSide.DrawTwo(_side.Rect, _facts!, person, other, SideLeft, TableTop, width);
            // The names are under the mouse, as a long one doesn't fit. Only two of ours need them on the buttons.
            var (offer, renew) = (T($"Offer for {person.Nick}"), T($"Renew {other.Nick}"));
            if (ScoutingFacts.IsOurs(person)) Deal(person, T($"Renew {person.Nick}"));
            else Deal(person, null, offer);
            if (ScoutingFacts.IsOurs(other)) Deal(other, ScoutingFacts.IsOurs(person) ? renew : T("Renew"), renew);
            // That window shows wages and potential of everyone.
            var whyNot = person.IsHidden || other.IsHidden ? T("Your scout can't judge both of them.") : null;
            buttons.Add((T("Full comparison"), "Full comparison", whyNot, whyNot == null, () => UserComparisonWindow.Show(person.Person, other.Person)));
            buttons.Add((T("Back"), "Back", T($"Back to {person.Nick}"), true, () =>
            {
                _picked.RemoveAt(1);
                ShowPicked();
            }));
        }
        else
        {
            ScoutingSide.Draw(_side.Rect, _facts!, person, asked, SideLeft, TableTop, width, () => _part?.IsOpen == true);
            foreach (var action in ScoutingActions.For(person.Person))
                if (action.Step != ScoutingStep.Team) buttons.Add((NameOf(action.Step, person), $"Step {action.Step}", action.WhyNot, action.WhyNot == null, action.Run)); // The name of the club in the row leads there.
            if (!_isStaff && !ScoutingFacts.IsOurs(person))
            {
                var ours = _facts!.OursOf(ScoutingFacts.PlaceOf(person, asked)).FirstOrDefault();
                buttons.Insert(1, (T("Compare"), "Compare", ours == null ? T("Nobody at our club has this role.") : null, ours != null, () => Pick(ours!)));
            }
        }

        // Each is as wide as its words. If all of them together would reach the page numbers, they share the room in the same proportion.
        const float gap = 8f, high = 40f;
        var made = buttons.Select(b => Make(b, null)).ToList();
        // The glow around a button is in the size of its box, as much across as down.
        var wide = made.Select(b => b.Rect.sizeDelta.x - (b.Rect.sizeDelta.y - high)).ToList();
        var share = (SquadTable.Wide - PagesWide - gap * buttons.Count) / wide.Sum();
        if (share < 1f)
        {
            wide = wide.Select(w => w * share).ToList();
            foreach (var button in made) button.Remove();
            made = buttons.Select((b, i) => Make(b, wide[i])).ToList();
        }
        var x = 0f;
        for (var i = 0; i < buttons.Count; i++)
        {
            var (_, name, hint, isOn, _) = buttons[i];
            var button = made[i];
            button.Place(x, 0f, wide[i], high);
            x += wide[i] + gap;
            button.Rect.name = name;
            if (!isOn) button.Enabled = false;
            if (hint != null) button.Tooltip(hint);
        }

        NativeButton Make((string Text, string Name, string? Hint, bool IsOn, Action Run) button, float? width) =>
            TrainingPage.SmallButton(_bottom!.Rect, button.Text, button.Run, button == buttons[0] ? ButtonColor.Cyan : ButtonColor.Grey, 0f, 0f, high, 15f, width);

        void Deal(ScoutingPerson with, string? text, string? hint = null)
        {
            if (ScoutingActions.For(with.Person).FirstOrDefault(a => a.Step is ScoutingStep.Offer or ScoutingStep.Contract) is { } deal)
                buttons.Add((text ?? NameOf(deal.Step, with), $"{deal.Step} {with.Id}", deal.WhyNot ?? hint, deal.WhyNot == null, deal.Run));
        }
    }

    /// <summary>Looks for what the club needs, and for nothing else.</summary>
    private void Search(ScoutingNeed need)
    {
        Sentence.Change(new() { Staff = _isStaff, Roles = need.Role, Job = need.Job, Situation = need.Situation });
        ShowSearch();
    }

    private static string NameOf(ScoutingStep step, ScoutingPerson person) => step switch
    {
        ScoutingStep.Offer => T("Make an offer"), ScoutingStep.Contract => person.TeamId == null ? T("Offer a contract") : T("Contract talks"),
        ScoutingStep.Star => person.IsStarred ? T("Remove star") : T("Add star"), _ => T("Profile"),
    };
}
