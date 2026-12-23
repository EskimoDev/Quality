using System;
using System.Collections.Generic;
using System.Linq;
using QualityLib;
using UnityEngine;

namespace ExampleMod;

/// <summary>A page made of the game's own parts: search and filter every player, page through the table, and open a window about one of them.</summary>
internal sealed class PlayerFinder
{
    private const int PerPage = 14;
    private static readonly string[] Teams = { "Everyone", "Free agents", "With a team" };
    private static readonly Sorting ByRating = new(2, down: true); // The third column, highest first.

    private readonly ModPage _page;

    // What the player chose. It stays when they leave the page and come back.
    private string _search = "";
    private int _team, _role;

    private List<DataPlayer> _found = new();
    private NativeTable _table = null!;
    private NativePages _pages = null!;
    private NativeText _count = null!;

    internal PlayerFinder(string modId)
    {
        _page = ModPages.Add(modId, "player-finder", _ => "Player finder", (_, panel) => panel.Box(900f, Draw), button: "Player finder", after: "scouting");
        // In the bar at the top of Squad. It leaves together with Squad.
        PageButtons.Add(modId, "squad", "Find players", _page.Open);
    }

    private void Draw(RectTransform box)
    {
        var roles = Enum.GetValues<PlayerMainRole>();
        NativeUi.Tabs(box, Teams, _team, i => { _team = i; Find(); });
        NativeUi.SearchBox(box, words => { _search = words; Find(); }, "Name").Place(900f, 4f, 260f).Value = _search;
        NativeUi.Dropdown(box, roles.Select(r => r.ToString()).Prepend("Any role").ToArray(), _role, i => { _role = i; Find(); }).Place(1180f, 0f, 200f);

        _table = NativeUi.Table(box, 1380f, new Column[] { new("", 50f), new("Player"), new("Rating", 140f, Right: true), new("Age", 120f, Right: true), new("Role", 160f, Right: true) }, ByRating).Place(0f, 60f);
        _pages = NativeUi.PageNumbers(box, 1, 1, _ => Fill()).Place(460f, 710f);
        _count = NativeUi.Text(box, "", 14f, Tone.Soft).Place(1180f, 722f, 200f);
        Find();
    }

    // Only the table and the numbers change while the player types. Drawing the whole page again would take the cursor out of the search box.
    private void Find()
    {
        var roles = Enum.GetValues<PlayerMainRole>();
        _found = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.List<DataPlayer>>().Snapshot()
            .Where(p => p.Nick.Contains(_search, StringComparison.OrdinalIgnoreCase))
            .Where(p => _team == 0 || string.IsNullOrEmpty(p.TeamId) == (_team == 1))
            .Where(p => _role == 0 || p.MainRole == roles[_role - 1])
            .OrderByDescending(p => p.Rating).ToList();
        (_pages.Pages, _pages.Page) = ((_found.Count + PerPage - 1) / PerPage, 1);
        _count.Text = $"{_found.Count} players";
        Fill();
    }

    private void Fill()
    {
        _table.Clear();
        foreach (var player in _found.Skip((_pages.Page - 1) * PerPage).Take(PerPage))
            _table.Row(new Cell[] { Cell.Player(player.Id), player.Nick, $"{player.Rating:0.0}", $"{player.Age}", player.MainRole.ToString() }, marked: player.TeamId == GlobalValues.TeamId, onClick: () => Show(player));
    }

    private static void Show(DataPlayer player)
    {
        var window = NativeUi.Window(player.Nick, 720f, 520f);
        NativeUi.PlayerCard(window.Content, player, left: ($"Age {player.Age}", ButtonColor.Cyan));
        NativeUi.Heading(window.Content, $"{player.Name} {player.Surname}").Place(310f, 0f, 340f);
        NativeUi.Stars(window.Content, player.Rating / 4f).Place(310f, 50f, 126f, 33f).Tooltip("A rating of 20 is five stars.");
        NativeUi.Text(window.Content, string.IsNullOrEmpty(player.TeamId) ? "Without a team, so there is no transfer fee." : $"Plays for {DataTeams.Get(player.TeamId).Name}.", 16f, Tone.Soft).Place(310f, 100f, 340f, 60f);
        NativeUi.Button(window.Content, "Open page", () => { window.Close(); GamePages.OpenPlayer(player); }).Place(310f, 372f, 160f);
        NativeUi.Button(window.Content, "Close", window.Close, ButtonColor.Red).Place(490f, 372f, 160f);
    }
}
