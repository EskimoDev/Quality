---
title: Options menu
nav_order: 4
---

# Options menu

Players open one shared menu from Settings, then Quality. Your mod can also open it with `ModMenu.Open(page)`. Each mod gets a page, in the order the mods load.

```csharp
ModMenu.Page(Id, "Your mod")
    .Note("What this mod does.")
    .Header("Matches")
    .EnumChoice("Speed", speed)
    .Toggle("Show scores", showScores, "Shown above the map.")
    .Slider("Volume", volume, 0, 100, v => $"{v}%");
```

| Row | Setting type |
|---|---|
| `EnumChoice(label, setting)` | Any enum. Every value is listed. |
| `Choice(label, setting)` | Any type with an `AcceptableValueList` |
| `Choice(label, choices, get, set)` | A list you store yourself |
| `Toggle(label, setting)` | `bool` |
| `Slider(label, setting, min, max)` | `int` or `float` |
| `Text(label, setting)` | `string` |
| `Key(label, setting)` | `KeyCode`. The player clicks it and presses a key. |
| `Button(label, caption, onClick)` | None |
| `Panel(draw)` | None. Holds [tables, bars and graphs](#tables-and-bars). |
| `Header(text)`, `Note(text)` | None |

Settings are BepInEx `ConfigEntry` values, saved to your mod's own file in `BepInEx/config`. Every control takes an optional `help` text, shown under its label. Choices take an optional `name` function to turn a value into display text. Long pages and long lists scroll by themselves.

Sliders save when the page closes. If you turn off `SaveOnConfigSet`, your mod handles saving.

## Sub-pages

```csharp
var page = ModMenu.Page(Id, "Your mod");
page.SubPage("Matches").Toggle("Show scores", showScores);
page.SubPage("Training").Slider("Hours", hours, 1, 8);
```

Sub-pages are listed under your mod while it is open. If the main page has no rows, it opens on the first sub-page. Sub-pages can't be nested.

## Rows that come and go

```csharp
page.Toggle("Advanced", advanced)
    .Group(() => advanced.Value, p => p.Slider("Detail", detail, 1, 10));
```

**Reset page** puts back every setting you gave to a row. If a row changes a setting in code of its own, name it with `.Resets(setting)`.

A group can't be placed inside another group. Put both conditions in one instead.

`OffWhile(conflict)` is a ready-made group that says why a feature is off while another mod is installed. See [Step aside for another mod](prompts#step-aside-for-another-mod).

## Tables and bars

```csharp
page.Panel(panel =>
{
    panel.Table(new("Player"), new("Rating", 80f, Right: true));
    foreach (var (player, rating) in found) panel.Row(new Cell[] { player.Nick, Cell.Rating(rating) });
    panel.Button("Clear the list", () => { found.Clear(); ModMenu.Refresh(); });
});
```

- A page or window can hold any number of panels, between its other rows. They take the full width.
- A panel here has the same parts as [one on Home](stats#panels-on-home-and-before-a-match): `Table` and `Row`, `SortedTable`, `Numbers`, `Bars`, `BarChart`, `Graph`, `Note`, `Space` and `Button`. It can also have [tick boxes and a line of buttons](#a-window-of-your-own).
- It is drawn again each time the page is, so work out anything slow beforehand. A change on the page only updates its check rows. If a choice above changes the rest, call `ModMenu.Refresh()` from [`OnChanged`](#reacting).
- `Button(caption, onClick)` doesn't draw the page again by itself. Call `ModMenu.Refresh()` if the click changes what it shows.
- `GamePages.OpenPlayer` and the like do nothing while the menu is open. Call `ModMenu.Close()` first.
- If a panel throws, the error is logged and the other rows are still drawn.

### A table the player can sort

```csharp
static readonly Sorting ByFee = new(1, down: true); // The second column, highest first

panel.SortedTable(ByFee, new("Player"), new("Fee", 120f, Right: true));
foreach (var (player, fee) in found) panel.Row(new Cell[] { player.Nick, new($"${fee:N0}") { Number = fee } });
```

- A click on a title sorts by that column, and another click turns it around. Columns to the right start with the highest. Columns without a title can't be clicked.
- Keep the `Sorting` in a field, so the order stays when the page is drawn again.
- Plain numbers in a column to the right and `Cell.Rating` sort by themselves. Give any other number, such as an amount or a date, a `Number`.
- Cells without a number, such as "-", stay at the bottom of a column with numbers.
- Columns without a width share the space left by columns with a fixed width.
- `CheckRow` works here too. Ticking a box doesn't move rows, only a click on a title does.

### Graphs and bar charts

```csharp
panel.Graph(new[] { ("Jan", 12.0), ("Feb", 18.0), ("Mar", 9.0) }, v => $"{v:0} pts");
panel.BarChart(new[] { ("Jan", 40.0), ("Feb", -15.0), ("Mar", 85.0) }, v => $"{v:0}K");
```

- `Graph` shows the label and number of a point while the mouse is over it. It leaves that out when the points are less than 8 pixels apart.
- Comparison lines share the same scale for all the values shown, including earlier results.
- `BarChart` draws upright bars with the number above and the label below. Negative numbers hang down in red. About twelve bars fit on a menu page and six on Home.

## Hotkeys and screen buttons

```csharp
var key = Config.Bind("General", "Key", KeyCode.F11, "Opens my page.");
var page = ModMenu.Page(Id, "Your mod").Key("Open this page", key);

Hotkeys.Register(Id, key, () => ModMenu.Open(page));
ScreenButtons.Add(Id, "My mod", () => ModMenu.Open(page), () => showButton.Value);
```

- Hotkeys are ignored while the player is typing, or holding Ctrl, Alt or Shift. The optional last argument says when a key should work.
- Screen buttons sit at the top of the screen while a career is open and make room for their captions. They hide in the main menu, in watched matches and behind the options menu.
- `GamePages.Open("squad")` opens one of the game's pages, as long as the player could click it at that moment. `GamePages.Names` lists the names, and `GamePages.IsOpen` is true while those pages are on screen.
- `GamePages.OpenPlayer(player)`, `OpenTeam(team)` and `OpenTournament(tournament)` open the page of one of those, as a click on their picture or logo does.
- `ModMenu.IsOpen` tells you whether the menu or a window is open, and `ModMenu.Close()` closes it. Escape closes it too.

## A window of your own

```csharp
static readonly MenuPage Report = ModMenu.Window(Id, "Scouting report");

void ShowReport()
{
    Report.Clear().Note(() => $"{found.Count} players found");
    foreach (var player in found.ToList())
        Report.Button(player.Id, "Remove", () => { found.Remove(player); ShowReport(); });
    ModMenu.Open(Report);
}
```

- A window takes the same rows as an options page, but isn't listed in the menu.
- `Line("Transfers", "+$20,000")` shows a fact with its value on the right. Pass `good: false` for bad news.
- `Clear()` empties it, so you can fill it again with what is true now.
- `Note(() => text)` is read again each time the window is drawn. `ModMenu.Refresh()` draws it again.
- `Panel(panel => ...)` adds a panel with the same tables, rows and charts as game pages. Give a table a blank first column at least 40 wide and use `CheckRow` for tick boxes. The cells and ticks are read again after a change. Set `Column.FitText` to let long text use a smaller font. `Buttons` puts several actions on one line.
- `WindowAction(caption, run, enabled)` keeps an action beside Close. `Status(() => text)` wraps the summary beside the buttons and makes room for it below the scrolling area. Use `StatusWithTone(() => (text, tone))` to choose its colour.

## Styles

The player picks a style for every mod at once, so use the menu's own rows and leave colours out of your text. `Look.Style` says which one is on.

## Messages on screen

```csharp
Messages.Show("Three players are out of contract soon.", 8f, "Show me", ShowReport);
```

Messages appear in the bottom right corner. They go away by themselves, when clicked, and when the player moves on: to the next day, another page or window, or a match. The button is optional.

For a message that must stay its full time, give all five arguments: `Messages.Show("Saved.", 8f, null, null, stay: true)`.

You can call this from any thread, and more than four messages at once wait their turn.

## Reacting

- `OnChanged(action)` runs after the player changes anything on the page.
- `OnClosed(action)` runs when they leave the page or close the menu. If it opens a window, that window takes priority over the one being opened.
- `Status(() => text)` shows a line at the bottom of the window, such as the result of a button.
