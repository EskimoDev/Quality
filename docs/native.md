---
title: The game's own parts
nav_order: 4.5
---

# The game's own parts

`NativeUi` gives your mod real copies of the game's buttons, tables, graphs and windows. They look, light up and work the way the player knows. You choose where each part goes.

You don't always need it. The [options menu](menu) and [panels](menu#tables-and-bars) are less work and have the game's look too. Their tabs, lists, tick boxes, sliders and text boxes are these same copies. Their tables, bars and graphs are drawn by the library to match. [Which part do I need?](elements#panel-or-nativeui) helps you choose.

{: .note }
All of this [may still change](stable#may-still-change). Tell us what you miss.

![Every part on one page](assets/native-parts.png)

## Your first parts

Parts go on a [page of your own](stats#a-page-of-your-own), a [panel on Home](stats#panels-on-home-and-before-a-match), a [page of the options menu](menu#tables-and-bars) or in a [window](#windows). `Panel.Box` makes room for them:

```csharp
// A field of your class:
int days = 7;

// In Load:
ModPages.Add(Id, "training-camp", _ => "Training camp", (_, panel) => panel.Box(200f, box =>
{
    NativeUi.Heading(box, "Next camp");
    NativeUi.Slider(box, days, 1, 14, v => days = (int)v, whole: true).Place(0, 60, 300);
    NativeUi.Button(box, "Book it", Book).Place(0, 110);
}), button: "Training camp");
```

- `Place(x, y, width, height)` moves a part, counted from the top left corner of what it is in. Leave out the size to keep the game's own. Without `Place`, a part is in the top left corner. Sizes are for a screen 1920 wide, and the game scales them.
- `Tooltip("...")` shows a text while the mouse is over any part, in a small [box](#a-bubble) above it, or below it where there is no room. The game's own parts keep the game's tooltips.
- Every part has `Visible`, `Enabled` and `Remove()`, and `Rect` for anything else you want to do with it. `Exists` is false once its page was drawn again or closed, so check it if you keep a part in a field.
- Make parts when your page is drawn, not in `Load`. The game's fonts aren't there yet, and you get an error that says so.
- A box doesn't grow. Give it the height of everything you put in it.

In the examples below, `box` is the room you get from `Panel.Box`. Names such as `player`, `team` and `found` are your own.

## What there is

| Part | What it is | Usual size |
|---|---|---|
| [`Button`](#buttons-and-badges) | In eight colours | As wide as its caption, 44 high |
| [`Badge`](#buttons-and-badges) | A short word in a coloured frame | At least 76 x 27 |
| [`Toggle`](#things-to-set) | A tick box with words | 300 x 40 |
| [`Slider`](#things-to-set) | A number to drag | 188 x 20 |
| [`TextBox`](#things-to-set) | A line to type | 350 x 44 |
| [`SearchBox`](#search-and-filter) | Finds while the player types | 200 x 35 |
| [`Dropdown`](#search-and-filter) | A list to pick from | 200 x 44 |
| [`Tabs`](#search-and-filter) | The words along the top of a page | As wide as the words, 40 high |
| [`Table`](#tables) | Rows and columns | The width you give it |
| [`PageNumbers`](#tables) | The numbers below a long table | 460 x 50 |
| [`Scroll`](#a-place-that-scrolls) | A place that scrolls | The size you give it |
| [`Heading`, `Text`](#words-and-boxes) | Words | 464 x 38, and as big as the text |
| [`Panel`](#words-and-boxes) | The dark box behind graphs and lists | 540 x 250 |
| [`Bubble`](#a-bubble) | A small box in front of the page, with a panel in it | The width you give it |
| [`Graph`](#a-graph) | A curve over bars | 540 x 250 |
| [`Stars`, `Meter`](#stars-and-meters) | A rating, and a share | 62 x 16, and 208 x 20 |
| [`Box`](#words-and-boxes) | A flat colour behind other parts | The size you give it |
| `Fade` | A colour that is solid on one side and gone on the other | The size you give it |
| `Arrow` | A small triangle up or down, in the colour of a `Tone` | 10 x 8 |
| [`Photo`, `Logo`, `Flag`, `Picture`](#pictures-and-player-cards) | Pictures | 60 x 60 |
| [`PlayerCard`](#pictures-and-player-cards) | As on Squad | 274 x 416 |
| [`Tick`](#rows-with-parts-of-your-own) | A tick box without words | 24 x 24 |
| [`Face`](#rows-with-parts-of-your-own) | Someone's face, with the game's menu on a right-click | The side you give it |
| `RoundFace` | Someone's face in a circle, with the same menu | The side you give it |
| `Say` | What somebody says, in the bubble of the game's Talk page with their face beside it. `ours` puts the face on the right. The size you give is the most it takes: the bubble is as wide and high as its text needs (at least 120 x 54), in the middle of that height. A text too long for it gets smaller letters, down to 14, and after that ends in dots | up to 496 x 80 |
| `Answer` | The large button for an answer in a talk, with a second line for what it leads to. Red, yellow, green or blue | 408 x 120 |
| `Portrait` | The whole photo of a player or member of staff, with the same menu | 60 x 60 |
| [`SkillMark`](#rows-with-parts-of-your-own) | The teal mark behind a skill in a training plan | 236 x 38 |
| `Lock` | The game's small lock | 14 x 16 |
| `MapPicture` | A map from the map practice with its name on it, in colour or grey. Give the size when you make it. Another shape cuts the picture off, and below 100 high only the name is on it | 171 x 152 |

Anything the player sets has a `Value` you can read and change. `Stars` and `Meter` have one too. `PageNumbers` has `Page` and `Pages` instead. Changing any of them from code doesn't call your action.

## Buttons and badges

```csharp
var send = NativeUi.Button(box, "Send", Send);
NativeUi.Button(box, "Delete", Delete, ButtonColor.Red).Place(200, 0);
send.Enabled = found.Count > 0;
send.Caption = $"Send {found.Count}";

NativeUi.Badge(box, "Free agent", ButtonColor.Yellow).Place(0, 60);
```

- A button is as wide as its first caption. If you make the caption longer later, give it a width with `Place`.
- The colours are `Green`, `Cyan`, `Red`, `Yellow`, `Orange`, `Purple`, `Blue` and `Grey`. The game uses green for the main action and red for the one that can't be undone. Grey is for buttons that matter less, such as one in every row of a list.
- A badge only shows something. You can change its `Text`, but it doesn't grow.
- For a few buttons on one line, `Buttons` of a [panel](menu#tables-and-bars) is less work.

## Things to set

```csharp
NativeUi.Toggle(box, "Only free agents", onlyFree, on => { onlyFree = on; Fill(); });
NativeUi.Slider(box, share, 0f, 1f, v => share = v).Place(0, 50, 300);
NativeUi.TextBox(box, campName, text => campName = text, "Name of the camp").Place(0, 90);
```

- `Toggle`: a click on the words works too.
- `Slider`: your action runs for every step while it is dragged, so don't do anything slow in it. `whole: true` allows only whole numbers. It doesn't show its number. Put a `Text` beside it and change that in your action.
- `TextBox`: your action runs on Enter or a click elsewhere, and only if the text changed. The last text is the hint, shown in grey while the box is empty.

These don't save anything. For an option that is kept in your settings file, use a row of the [options menu](menu).

## Search and filter

```csharp
NativeUi.Tabs(box, new[] { "Everyone", "Free agents" }, tab, i => { tab = i; Fill(); });
NativeUi.SearchBox(box, words => { search = words; Fill(); }, "Name").Place(500, 4, 260).Value = search;
NativeUi.Dropdown(box, new[] { "Any role", "AWPer", "Rifler" }, role, i => { role = i; Fill(); }).Place(780, 0);
```

- `SearchBox` runs your action for every letter, `TextBox` once at the end. A search box starts empty, so set `Value` to show the last search again. The cross in it empties it and runs your action too.
- For a search above one long table, [`LongTable`](menu#long-tables) of a panel has the box, the table and the page numbers in one. Use `SearchBox` when it should do something else, or stand in another place.
- Take `Tabs` for two to about six choices the player should see at once, and `Dropdown` for more. Long lists scroll. Both count from 0.
- Tabs don't wrap to a second line.
- `Fill` stands for your own function that fills the table again. Don't draw the whole page again from a search box, because that takes the cursor out of it.

## Tables

```csharp
static readonly Sorting ByRating = new(1, down: true); // The second column, highest first
const int PerPage = 20;

NativeTable table = NativeUi.Table(box, 700f, new Column[] { new("Player"), new("Rating", 120f, Right: true) }, ByRating);
NativeUi.PageNumbers(box, (found.Count + PerPage - 1) / PerPage, 1, Fill).Place(120, 890);
Fill(1);

void Fill(int page)
{
    table.Clear();
    foreach (var player in found.Skip((page - 1) * PerPage).Take(PerPage))
        table.Row(new Cell[] { player.Nick, $"{player.Rating:0.0}" }, onClick: () => GamePages.OpenPlayer(player));
}
```

![A page with a search box, a table and page numbers](assets/native-page.png)

- Columns, cells and sorting work as in [a table the player can sort](menu#a-table-the-player-can-sort). Leave out the `Sorting` for a fixed order. Columns to the right are centred, as in the game.
- A click on a title sorts only the rows that are in the table now. With page numbers, sort `found` yourself first.
- `marked: true` lights a row up the way the game marks the chosen one. If a click chooses a row, set `table.Marked` to its number instead, counted from 0. That only moves the light, and nothing is drawn again.
- `new Cell(player.Nick) { Below = fullName }` adds the game's small second line. `Ink` gives a text a colour of your own.
- For a table in a fixed order, give `new TableOptions { SortedBy = 1, RowHeight = 40f, FramedRows = 17 }` instead of a `Sorting`. `SortedBy` puts the game's line below that title. `FramedRows` puts the game's box with its corners behind that many rows, also while there are fewer.
- `table.Title(1)` is a title, for a `Tooltip` or a picture beside it. `table.Rows` are the rows, to put things of your own in.
- The titles are 40 high and each row 42, unless you set `TitleHeight` and `RowHeight`. `table.Height` is what it takes now. Twenty rows need 880.
- A row takes about a millisecond, so show up to 20 at a time and put `PageNumbers` below. `Clear()` empties the table for the next page.
- `PageNumbers` counts from 1. If the number of pages changes, set `Pages`. With fewer pages than before, the last one opens.
- If something above the table changes, fill only the table again.
- For a short table that never changes on its own, use `Table` of a [panel](menu#tables-and-bars). For a long one that takes the full width, [`LongTable`](menu#long-tables) is less work and sorts all rows for you.

### Rows with parts of your own

`EmptyRow` adds a row without words and returns it, for buttons, tick boxes and pictures. It needs a table in a fixed order.

```csharp
var table = NativeUi.Table(box, 500f, new Column[] { new("Player"), new("Invited", 100f, Right: true) }, new TableOptions { RowHeight = 48f });
foreach (var player in found)
{
    var row = table.EmptyRow(() => Choose(player));
    NativeUi.Face(row, player, 42f, 300f).Place(10, 5);
    NativeUi.Text(row, player.Nick).Place(62, 12);
    NativeUi.Tick(row, invited.Contains(player.Id), on => Invite(player, on)).Place(428, 12);
}
```

- The first column starts 10 from the left.
- A click on a button or tick box in the row doesn't count as a click on the row.
- `Face` enlarges the photo of a player or coach, because it shows them down to the waist. Other staff often only show the head, so their whole photo is shown. `Portrait` shows the whole photo of anyone.
- The last number of `Face` is how far to the right the right-click works, here also over the name. A left click still goes to the row.
- An empty `Tick` has a thin edge. With `framed: true` it keeps the edge while it is ticked, for a box that stands alone.
- `SkillMark` belongs behind the words, so add it first.

## A place that scrolls

```csharp
var list = NativeUi.Scroll(box, 500f, 300f, names.Count * 40f);
for (var i = 0; i < names.Count; i++)
{
    var name = names[i];
    NativeUi.Toggle(list.Content, name, chosen.Contains(name), on => { if (on) chosen.Add(name); else chosen.Remove(name); }).Place(0, i * 40);
}
```

- Put your parts in its `Content`. The last number is how high all of them are together. Set `ContentHeight` if that changes.
- A [page of your own](stats#a-page-of-your-own) and the options menu scroll by themselves. You need this in a `NativeUi.Window`, or for a list beside something that stays. In a panel, [`Scroll`](menu#parts-beside-each-other) does the same and works out the height itself.
- It doesn't save time. Everything in it is made at once, also what can't be seen yet.

## Words and boxes

```csharp
NativeUi.Heading(box, "Next camp");
NativeUi.Text(box, "Costs $20,000.", 16f, Tone.Soft).Place(0, 40, 340, 60);

var frame = NativeUi.Panel(box, "A panel with a title").Place(400, 0, 300, 200);
NativeUi.Meter(frame.Rect, 0.85f).Place(16, 60);
```

- `Text` wraps at the width you give it. Without one it stays on one line up to 1000 wide.
- Both have a `Text` you can change. Neither makes more room by itself.
- `Panel` is only the box. Put parts in its `Rect`, below the title, which is about 40 high. It is not the [panel](menu#tables-and-bars) that draws tables for you. To draw one of those inside, use `Panel.DrawIn` with a part you have given a width. It returns the height it needs.
- `Fade` is a `Box` that gets clear towards the right, or towards the left with `solidLeft: false`. `Arrow` says that something went up or down: `NativeUi.Arrow(box, up: true, Tone.Good).Place(0, 8)`.
- `Clickable` lets the player click a part that isn't a button: `NativeUi.Text(box, "More").Clickable(ShowMore)`.

## A bubble

```csharp
var bubble = NativeUi.Bubble(box, 320f, inside =>
{
    inside.Note("The line-up in January");
    inside.Faces(squad.Select(p => (Cell.Player(p.Id), p.Nick)).ToList());
}).Place(0, 60);
bubble.Visible = false;
NativeUi.Button(box, "Line-up", () => bubble.Visible = !bubble.Visible);
```

- It holds a small [panel](menu#tables-and-bars), so use it when a line of text isn't enough. For only text, use `Tooltip`.
- It is as high as what you put in. You place it, and you show and hide it. It doesn't follow the mouse.
- Clicks go through it, so buttons and rows in it can't be clicked.
- Make it last, or parts you add later lie on top of it.
- For a bubble on a graph, use the `Card` of a [`GraphPoint`](menu#graphs-and-bar-charts). That one follows the mouse.

## A graph

```csharp
NativeUi.Graph(box, "Wins", new[] { ("Jan", 12.0), ("Feb", 30.0), ("Mar", 22.0) }, 600f, 250f);
```

- Give the size here. `Place` only moves it, because the curve is drawn to fit.
- It has one line and no action. For more teams, a text of your own under the mouse, or ranks with 1 at the top, use `Graph` of a [panel](menu#graphs-and-bar-charts).
- To change the numbers, `Remove()` it and make a new one.

## Stars and meters

```csharp
var stars = NativeUi.Stars(box, player.Rating / 4f).Place(0, 0, 126, 33);
var morale = NativeUi.Meter(box, 0.85f).Place(0, 50);
morale.Value = 0.2f;
```

- `Stars` goes from 0 to 5, and parts of a star work. The game rates players from 0 to 20, so divide by 4.
- `Meter` goes from 0 to 1. It shows the percentage and goes from red to green by itself. For a number where low is good, use `StatBars` of a [panel](menu#bars-with-an-average).
- The player can't change either of them.

## Pictures and player cards

```csharp
NativeUi.Photo(box, player, open: true);
NativeUi.Logo(box, team, open: true).Place(70, 0);
NativeUi.Flag(box, player.Country).Place(140, 0);

NativeUi.PlayerCard(box, player, left: ($"Age {player.Age}", ButtonColor.Cyan)).Place(0, 80);
```

- With `open: true`, a click on a photo or logo opens that page.
- `Picture` shows the picture of a cell, such as `Cell.TournamentLogo(key)` or `Cell.Honour(honour)`, or one from inside your mod: `NativeUi.Picture(box, typeof(Plugin).Assembly, "cup.png")`. Embed it with a `LogicalName`, as for the [icon of a page](stats#a-page-of-your-own). It is loaded once.
- `PlayerCard` has a photo, flag, role, name and stars, and room for two badges of yours: `left` and `right`. A click on the photo opens the player's page, unless you give it an `onClick`. A name that is too long ends in dots.
- A copied card has no buttons to change the squad.
- Cards take a moment to make. For a whole line-up, `Photos` of a [panel](menu#parts-for-a-page) is quicker.

`FlagCloth` is the flag of a country as dark cloth with folds, 350 by 290, to put behind a person:

```csharp
FlagCloth.Get(player.Country, cloth =>
{
    if (image != null) image.sprite = cloth.Sprite;
});
```

- The first time it comes some frames later, and after that at once. What you wanted to put it on can be gone by then, so check that first.
- It never comes if the game has no flag for the country.
- With a third argument, a function that says whether you still want it, no work is done for a page that is closed.
- `Average(x, y, width, height)` is the average colour of a part of it, to choose a colour for words on top.
- Each one is made once and kept until the game closes. Don't change or destroy the `Sprite`.

## Windows

```csharp
var window = NativeUi.Window("Training camp", 700f, 420f);
NativeUi.Text(window.Content, "Everyone leaves on Monday.");
NativeUi.Button(window.Content, "Close", window.Close, ButtonColor.Red).Place(260, 290);
window.Closed += () => Log.LogInfo("The window is closed.");

NativeUi.Ask("Cancel the camp?", "You won't get your money back.", () => Cancel());
NativeUi.Tell("Camp booked", "It starts on Monday.");
```

![A window with a player card](assets/native-window.png)

- `Window` opens right away. The cross and Escape close it, and `Closed` tells you, also when the career is left. Put your parts in its `Content`, which is 60 less wide and 86 less high than the window.
- `Ask` and `Tell` use the game's own two windows, with Cancel and Yes, or with OK. Nothing runs on Cancel. Your code goes on at once and doesn't wait for the answer.
- In the main menu there is no such game window, so `Ask` and `Tell` open one of the options menu instead.
- The options menu lies above everything of the game's. Call `ModMenu.Close()` before you open one of these from a page of the menu.
- [Which window?](elements#which-window) compares this with a [window of the options menu](menu#a-window-of-your-own), which is less work for a list of settings.

## A button on one of the game's pages

```csharp
PageButtons.Add(Id, "squad", "Find players", Board.Open);
PageButtons.Add(Id, "finances", "Forecast", ShowForecast, () => enabled.Value, ButtonColor.Cyan, new Vector2(1200, 20));
```

![A button in the bar above Squad](assets/native-page-button.png)

- Call it once, in `Load`. The button comes and goes with its page, and windows cover it like the rest of the page.
- Without a place it goes in the bar at the top. Give it one to put it on the page itself.
- Page names are in `GamePages.Names`. A wrong name throws at once.
- `squad` is also the page of other teams. Your action isn't told which team is open. Use [`TeamButtons`](stats#world-ranking) if you need that. Quality's new Squad page covers the game's, but your button stays in front of it. Look at the place you gave it with that option on and off.
- [Which button?](elements#which-button) lists the other places for a button.

## When a part can't be copied

The library then draws its own version, and your code keeps working:

- The player chose the System style under Look.
- A game update changed the part. The log says which one.
- In the main menu, until a career has been opened. Only the parts from Settings are there from the start.

`IsNative` tells you which one you got. To see your page both ways, change the style in Quality's Look page.

Sizes and actions stay the same. This is different:

- **`Button`** always has the same colour, so don't let the colour alone say what a button does.
- **`Badge`** is coloured words in a plain frame. Cyan, purple and blue all look white.
- **`Stars`** is a text such as "3.5 / 5".
- **`PageNumbers`** is an arrow on each side of "2 of 5".
- **`SearchBox`** has no magnifier and no cross to empty it.
- **`Graph`** is the graph of a [panel](menu#graphs-and-bar-charts) in a box.
- **`PlayerCard`** has the rating as a number, without stars.
- **`Ask` and `Tell`** still use the game's windows while a career is open.

`Text`, `Photo`, `Logo` and `Flag` are the same everywhere, and their `IsNative` is always true.

## Good to know

- The first copy of each part takes a few milliseconds, and the next ones much less than one. Tables, graphs and player cards take the longest.
- In the options menu, use the `help` text rather than a tooltip.
- An error in one of your actions is logged and doesn't reach the game.
- [`PlayerFinder.cs`](https://github.com/EskimoDev/Quality/blob/main/src/ExampleMod/PlayerFinder.cs) in the example mod is a whole page made this way.
