---
title: The game's own parts
nav_order: 4.5
---

# The game's own parts

`NativeUi` gives your mod real copies of the game's buttons, tables, graphs and windows. They look, light up and work the way the player knows.

The [options menu](menu) and [panels](stats#panels-on-home-and-before-a-match) are already made of them, so a mod that uses those gets this look without any extra work. Use `NativeUi` when you want to put things together yourself.

{: .note }
All of this [may still change](stable#may-still-change). Tell us what you miss.

![Every part on one page](assets/native-parts.png)

## Your first parts

Parts go on a [page of your own](stats#a-page-of-your-own), a [panel on Home](stats#panels-on-home-and-before-a-match), a [page of the options menu](menu#tables-and-bars) or in a [window](#windows). `Panel.Box` makes room for them:

```csharp
ModPages.Add(Id, "training-camp", _ => "Training camp", (_, panel) => panel.Box(200f, box =>
{
    NativeUi.Heading(box, "Next camp");
    NativeUi.Slider(box, days, 1, 14, v => days = (int)v, whole: true).Place(0, 60, 300);
    NativeUi.Button(box, "Book it", Book).Place(0, 110);
}), button: "Training camp");
```

- `Place(x, y, width, height)` moves a part, counted from the top left corner of what it is in. Leave out the size to keep the game's own. Sizes are for a screen 1920 wide, and the game scales them.
- `Tooltip("...")` shows a text while the mouse is over any part.
- Every part has `Visible`, `Enabled` and `Remove()`, and `Rect` for anything else you want to do with it.
- Make parts when your page is drawn, not in `Load`. The game's fonts aren't there yet.

## What there is

| Part | What it is |
|---|---|
| `Button(into, caption, onClick, color)` | In seven colours. As wide as its caption, unless you give it a width |
| `Toggle(into, caption, on, onChanged)` | A tick box. A click on the words works too |
| `Slider(into, value, min, max, onChanged, whole)` | Your action runs for every step while it is dragged |
| `Dropdown(into, choices, selected, onChanged)` | A list to pick from. Long lists scroll |
| `TextBox(into, value, onDone, hint)` | Your action runs on Enter or a click elsewhere |
| `SearchBox(into, onTyped, hint)` | Your action runs for every letter |
| `Tabs(into, names, selected, onChanged)` | The words along the top of a page |
| `Table(into, width, columns, sorting)` | See [tables](#tables) |
| `PageNumbers(into, pages, page, onChanged)` | The numbers below a long table, counted from 1 |
| `Scroll(into, width, height, contentHeight)` | Put your parts in its `Content` |
| `Heading(into, text)`, `Text(into, text, size, tone)` | Words. `Text` wraps at the width you give it |
| `Badge(into, text, color)` | A short word in a coloured frame |
| `Panel(into, title)` | The dark box behind graphs and lists |
| `Bubble(into, width, panel => ...)` | The box of the game's tooltip with a small [panel](stats#panels-on-home-and-before-a-match) in it, such as photos and a few numbers. Show and hide it with `Visible` |
| `Graph(into, title, points, width, height)` | A curve over bars |
| `Stars(into, stars)`, `Meter(into, share)` | From 0 to 5, and from 0 to 1 |
| `Photo(into, player)`, `Logo(into, team)`, `Flag(into, country)` | With `open: true`, a click on a photo or logo opens that page |
| `PlayerCard(into, player, onClick, left, right)` | As on Squad, with up to two badges of yours |

Anything the player sets has a `Value` you can read and change. Changing it from code doesn't call your action.

## Tables

```csharp
static readonly Sorting ByRating = new(1, down: true); // The second column, highest first

var table = NativeUi.Table(box, 700f, new Column[] { new("Player"), new("Rating", 120f, Right: true) }, ByRating);
foreach (var player in found.Take(20))
    table.Row(new Cell[] { player.Nick, $"{player.Rating:0.0}" }, onClick: () => GamePages.OpenPlayer(player));
```

![A page with a search box, a table and page numbers](assets/native-page.png)

- Columns, cells and sorting work as in [a table the player can sort](menu#a-table-the-player-can-sort). Leave out the `Sorting` for a fixed order. Columns to the right are centred, as in the game.
- `marked: true` lights a row up the way the game marks the chosen one.
- A row takes about a millisecond, so show up to 20 at a time and put `PageNumbers` below. `Clear()` empties the table for the next page.
- If something above the table changes, fill only the table again. Drawing the whole page again takes the cursor out of a search box.

## Windows

```csharp
var window = NativeUi.Window("Training camp", 700f, 420f);
NativeUi.Button(window.Content, "Close", window.Close, ButtonColor.Red).Place(260, 290);

NativeUi.Ask("Cancel the camp?", "You won't get your money back.", () => Cancel());
NativeUi.Tell("Camp booked", "It starts on Monday.");
```

![A window with a player card](assets/native-window.png)

- `Window` opens right away. The cross and Escape close it, and `Closed` tells you. Put your parts in its `Content`.
- `Ask` and `Tell` use the game's own two windows, with Cancel and Yes, or with OK.
- For a list of settings, a [window of the options menu](menu#a-window-of-your-own) is less work.

## A button on one of the game's pages

```csharp
PageButtons.Add(Id, "squad", "Find players", Board.Open);
PageButtons.Add(Id, "finances", "Forecast", ShowForecast, () => enabled.Value, ButtonColor.Cyan, new Vector2(1200, 20));
```

![A button in the bar above Squad](assets/native-page-button.png)

- Call it once, in `Load`. The button comes and goes with its page, and windows cover it like the rest of the page.
- Without a place it goes in the bar at the top. Give it one to put it on the page itself.
- Page names are in `GamePages.Names`.
- [`ScreenButtons`](menu#hotkeys-and-screen-buttons) share that bar, and are for something that should be there on every page.

## When a part can't be copied

The library then draws its own version, and your code keeps working:

- The player chose the System style under Look.
- A game update changed the part. The log says which one.
- In the main menu, until a career has been opened. Only the parts from Settings are there from the start.

`IsNative` tells you which one you got. To see your page both ways, change the style in Quality's Look page.

## Good to know

- The first copy of each part takes a few milliseconds, and the next ones much less than one. Tables, graphs and player cards take the longest.
- A copied player card has no buttons to change the squad.
- Tooltips don't show in the options menu, because the menu lies above everything of the game's. Use the `help` text there.
- [`PlayerFinder.cs`](https://github.com/EskimoDev/Quality/blob/main/src/ExampleMod/PlayerFinder.cs) in the example mod is a whole page made this way.
