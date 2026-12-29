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

![A page with headers, a note, choices with a help text and a condition](assets/menu-skip-day.png)

| Row | Setting type |
|---|---|
| `EnumChoice(label, setting)` | Any enum. Every value is listed. |
| `Choice(label, setting)` | Any type with an `AcceptableValueList` |
| `Choice(label, choices, get, set)` | A list you store yourself |
| `Toggle(label, setting)` | `bool` |
| `Toggle(label, get, set)` | An on/off value you store yourself |
| `Slider(label, setting, min, max)` | `int` or `float` |
| `Text(label, setting)` | `string`. Saved on Enter or a click elsewhere. |
| `Text(label, get, set)` | A text you store yourself |
| `Key(label, setting)` | `KeyCode`. The player clicks it and presses a key. |
| `Button(label, caption, onClick)` | None |
| `Line(label, value)` | None. Shows a fact with its value on the right. |
| `Panel(draw)` | None. Holds [tables, bars and graphs](#tables-and-bars). |
| `Picture(typeof(Plugin).Assembly, "logo.png", 96f)` | None. An embedded picture at the given height, left aligned. A missing picture takes no space. As the first row of a question, it only appears if everything fits without scrolling. |
| `Header(text)`, `Note(text)` | None |

Settings are BepInEx `ConfigEntry` values, saved to your mod's own file in `BepInEx/config`. Every control takes an optional `help` text, shown under its label. Choices take an optional `name` function to turn a value into display text. Long pages and long lists scroll by themselves.

Sliders save when the page closes. If you turn off `SaveOnConfigSet`, your mod handles saving.

A choice that isn't on its default is shown in green, so the player sees what they changed. For a list you store yourself, `quiet` says which one is the default:

```csharp
page.Choice("Greeting", new[] { "None", "Short", "Long" }, () => greeting, i => greeting = i, "Shown after a win.", quiet: 0)
    .Text("Your name", () => name, text => name = text);
```

For an answer with a limit, such as "only if the fine is at most $50K", use [`OnlyIf`](prompts#let-the-player-set-a-condition).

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

**Reset page** puts back every setting you gave to a row. If a row changes a setting in code of its own, name it with `.Resets(setting)`. For something you don't keep in a setting, such as data of the open career, use `.OnReset(() => ...)`.

A group can't be placed inside another group. Put both conditions in one instead.

`OffWhile(conflict)` is a ready-made group that says why a feature is off while another mod is installed. See [Step aside for another mod](prompts#step-aside-for-another-mod). [`OnlyIf`](prompts#let-the-player-set-a-condition) is made of groups too, so neither of them goes inside a `Group`.

## Tables and bars

A **panel** draws tables, numbers, bars and graphs from top to bottom. You get one on a page of the options menu, in a window, [on Home, before a match](stats#panels-on-home-and-before-a-match) and on a [page of your own](stats#a-page-of-your-own). It has the same parts everywhere.

```csharp
page.Panel(panel =>
{
    panel.Numbers(("55%", "maps won"), (Cell.Rating(1.14), "rating"), (new Cell("+1", Tone.Good), "this month"));
    panel.Table(new("Player"), new("Rating", 80f, Right: true));
    foreach (var (player, rating) in found) panel.Row(new Cell[] { player.Nick, Cell.Rating(rating) });
    panel.Bars(new[] { ("Dust", 0.7, "7 of 10"), ("Train", 0.25, "1 of 4") });
    panel.Note("Only matches of this year.");
    panel.Buttons(("Show all", ShowAll), ("Clear the list", () => { found.Clear(); ModMenu.Refresh(); }));
});
```

| Part | Use it for |
|---|---|
| `Numbers` | Up to about four important numbers, each with a word or two below it. Shows texts only, no pictures |
| `Table`, `Row` | Facts about several people or things |
| [`SortedTable`](#a-table-the-player-can-sort) | The same, if the player may want another order |
| [`LongTable`](#long-tables) | More than about twenty rows, with page numbers and a search |
| [`CheckRow`](#rows-to-tick) | A table to pick from |
| `Bars` | Shares of a whole, such as maps won. The number goes from 0 to 1 |
| [`StatBars`](#bars-with-an-average) | Numbers that only mean something beside an average |
| [`Versus`](#two-side-by-side) | Two people or teams compared, number by number |
| [`Tiles`](#who-stands-out) | Who leads in each number |
| [`BarChart`](#graphs-and-bar-charts) | A few separate amounts, such as money in each month |
| [`Graph`](#graphs-and-bar-charts) | One thing over time |
| [`Timeline`](#bars-over-time) | Who was there, and when |
| [`Dropdowns`](#filters-on-one-line) | Several filters |
| [`Columns`, `Card`, `Scroll`](#parts-beside-each-other) | Panels beside each other, and a part that scrolls |
| `Note` | A sentence. It wraps |
| `Button`, `Buttons` | One button in the middle, or several of the same width on one line |
| `Space` | Some room |
| `Box` | [The game's own parts](native) or anything else of yours, in the height you give it |

[Parts for a page](#parts-for-a-page) has the ones for people, trophies, matches and tabs.

**Columns and cells**

- A column without a width gets the space that is left. If several have none, they share it. Put numbers on the right with `Right: true`.
- Every row needs a cell for each column, or it throws.
- A long text ends in "...". `new Column("Name") { FitText = true }` first tries a smaller font.
- A cell is a text, `Cell.Player(id)`, `Cell.Team(id)`, `Cell.Flag(country)`, `Cell.TournamentLogo(logoKey)`, `Cell.Honour(honour)` or `Cell.Rating(value)`. `new Cell("+12", Tone.Good)` gives a text a colour. For a picture and a name, use two columns, with an empty title and a width of 44 for the picture.
- `Row(cells, own: true)` marks the player's own team, and `onClick` makes the row clickable.
- For more than fifteen rows in a [`Scroll`](#parts-beside-each-other), `Rows(count, (rows, at) => rows.Row(...))` opens faster. The first fifteen are there at once, and the rest come a few in every frame. Draw one `Row` for each number, on the panel you get. In a `SortedTable` all of them come at once.

**When it is drawn**

- A page or window can hold any number of panels, between its other rows. They take the full width. [How much room is there?](elements#how-much-room-is-there) has the width in each place.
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

### Rows to tick

```csharp
static readonly HashSet<string> Ticked = new();

panel.Table(new("", 42f), new("Name"), new("Age", 80f, Right: true));
foreach (var player in squad)
    panel.CheckRow(() => new Cell[] { player.Nick, $"{player.Age}" },
        () => Ticked.Contains(player.Id),
        on => { if (on) Ticked.Add(player.Id); else Ticked.Remove(player.Id); });
```

![A window with rows to tick, a line of buttons, a summary and an action beside Close](assets/contracts.png)

- Leave the first column of the table blank and at least 40 wide. The cells are for the other columns, so there is one fewer. They show texts only, no pictures.
- You keep what is ticked. The cells and ticks are read again after a change, so one row can change what another one shows.
- `enabled: false` greys a row out. Say why in one of its cells.
- For one or two switches, a `Toggle` row is simpler.

### Graphs and bar charts

```csharp
panel.Graph(new[] { ("Jan", 12.0), ("Feb", 18.0), ("Mar", 9.0) }, v => $"{v:0} pts");
panel.BarChart(new[] { ("Jan", 40.0), ("Feb", -15.0), ("Mar", 85.0) }, v => $"{v:0}K");

// Places in the ranking, compared with another team:
panel.Graph(new[] { ("Jan", 5.0), ("Feb", 4.0), ("Mar", 2.0) }, v => $"#{v:0}", lowIsBest: true, height: 160f,
    others: new[] { (rival.Id, (IReadOnlyList<double>)new[] { 4.0, 3.0, 3.0 }) }, team: club.Id);
```

![A graph over a whole career, with a card on one month](assets/ranking-history.png)

- The second argument says how a number is written. `height` is 60 if you leave it out, which is low. `lowIsBest` puts 1 at the top.
- A graph needs at least two points. With fewer it shows a sentence that says so.
- `Graph` shows the label and number of a point while the mouse is over it. It leaves that out when the points are less than 8 pixels apart. The scale on the left has the lowest and the highest number, and round ones in between where there is room.
- For a long history, give it a list of `GraphPoint` instead. `Tip` is your own text under the mouse, on as many lines as you like, and works down to 4 pixels between points. `Mark` draws an upright line, such as at each new year. `Faint` makes the line paler up to the next point, for numbers that are less exact: `new GraphPoint("2027", 4) { Tip = "January 2027\n#4, up 2", Mark = true }`.
- `Card` fills a small panel that is shown in place of `Tip`, for example with a line-up: `Card = card => card.Note("January 2027").Faces(people)`. It runs once the mouse is over the point, so a long graph costs nothing extra. The panel is 500 wide, and clicks go through it. Give the points as a `List`, and set `Tip` too if they can be less than 8 pixels apart.
- `others` adds a line for each team you compare with: its id and its numbers. They end at the same point as yours and may start later. `team` is the id of the team your own line is about, for its logo. All lines share one scale. A thin line in the team's colour leads from the end of each to its logo, because logos need more room than lines that end close together.
- `BarChart` draws upright bars with the number above and the label below. Negative numbers hang down in red. About twelve bars fit on a menu page and six on Home.

### Bars with an average

```csharp
panel.StatBars(new StatBar[]
{
    new("Kills per round", 0.81, 0.68, 0.45, 0.95, "0.81"),
    new("Deaths per round", 0.60, 0.68, 0.80, 0.55, "0.60"), // Low is best, so the highest comes first
});
```

![Numbers with a mark at the average, in three columns](assets/player-page.png)

After the label come the number, the average, and the numbers at the left and right end. The last text is how the number is written. A mark shows the average, and the colour says whether the number is clearly better or worse. With `columns: 3` each number gets a box of its own, and `Compared` adds a small text below it, such as "average 0.68": `new StatBar("Kills per round", 0.81, 0.68, 0.45, 0.95, "0.81") { Compared = "average 0.68" }`. With one column that text isn't shown. `thick: true` makes the words larger and the lines thicker, in one column. `StatLines` puts the label, the bar and the number on one line each, for a narrow part of a page.

### Bars over time

```csharp
panel.Timeline(new[]
{
    new TimelineRow(Cell.Player(player.Id), player.Nick, new[]
    {
        new TimelineBar(joined, left) { Tip = "Here for a year", Thin = new[] { (benched, playedAgain) } },
        new TimelineBar(back, today) { OpenStart = true, Faint = true },
    }) { OnClick = () => GamePages.OpenPlayer(player) },
}, careerStart, today, new TimelineLegend("Played", "On the bench", "Not exact"));
```

![A row for each player with a bar for each stay, below tabs, photos and trophies](assets/team-roster.png)

- `Timeline` draws a row for each person or thing, with a picture and a name on the left and a line at each new year. The two dates at the end are the left and right side. Bars are cut off there.
- `OpenStart` and `OpenEnd` let a bar fade out where a date isn't known. `Faint` makes it paler, for dates that are less exact. `Tone` changes its colour.
- `Thin` lists the times in which the bar is only a thin line in the middle of the row. Each one, and what is between them, stays at least 4 pixels wide unless the bar is too short for that. It works together with the others.
- `Other` draws a bar in a second colour, for time of another kind. The Roster tab uses it for time in the academy.
- `TimelineLegend` adds a line below the bars with your words for full, thin and paler bars, in the normal colour, and with `Other` for bars in the second one. It lists only what is drawn. Leave it out for no legend.
- `Tip` is your text under the mouse, on as many lines as you like. `OnClick` works on the whole row.
- About twenty rows fit. It needs the width of a [page](stats#a-page-of-your-own), and is too wide for Home.

### Parts for a page

```csharp
panel.Profile(Cell.Player(player.Id), $"{player.Name} {player.Surname}", ("Team", Cell.Team(team.Id) with { Text = team.Name }), ("Age", $"{player.Age}"));
panel.Trophies(new[] { (Cell.Honour(best), 3, "MVP awards") });
panel.Photos(squad.Select(p => (Cell.Player(p.Id), p.Nick, $"Age {p.Age}", (Action?)(() => GamePages.OpenPlayer(p)))).ToList());
panel.Tabs(new[] { "Rating", "Matches" }, open, tab => { open = tab; page.Refresh(); });
panel.Results(new[] { new MatchResult(date, rival.Id, 2, 1, "Tournament") { Rating = 1.12 } });
panel.Dropdown(new[] { "2028", "2027" }, year, at => { year = at; page.Refresh(); });
panel.Card((2f, left => left.Note("Twice as wide")), (1f, right => right.StatBars(bars)));
```

- `Profile` is the top of a page about one player or team: a large picture, a name and a few facts.
- `Trophies` shows what someone won on one line, each with a picture and how often. About six fit. Give it `onClick` to do something when one is clicked.
- `Photos` puts people beside each other with a large photo, a name and one or two lines of text. About five fit. The last part is what a click does, or `null`.
- `Faces` is the small version, with only a photo and a name: `panel.Faces(squad.Select(p => (Cell.Player(p.Id), p.Nick)).ToList())`. It fits on Home and in the `Card` of a graph too.
- `Tabs` only draws the line of tabs. Keep the open one in a field and draw the page again when it changes.
- `Results` lists matches, with the score green for a win. The tournament and the rating only get a column if a match has one. `Stats` adds a player's kills, deaths and damage per round. `OnClick` makes a row clickable.
- `Dropdown` is the game's own, for a list too long for tabs. It works like `Tabs`: keep the chosen one in a field and draw the page again when it changes. For more than one, use [`Dropdowns`](#filters-on-one-line).
- `Card` puts panels beside each other in one frame. The numbers say how wide each is compared with the others. Every part of a panel works inside, but a page with many cards takes a moment to draw, so spread them over tabs.
- `Profile`, `Photos`, `Results` and `Card` need the width of a [page](stats#a-page-of-your-own), and are too wide for Home.

### Filters on one line

```csharp
panel.Dropdowns(
    ("Year", new[] { "2028", "2027" }, year, at => { year = at; page.Refresh(); }),
    ("Role", new[] { "Everyone", "AWPers" }, role, at => { role = at; page.Refresh(); }));
```

- Each dropdown has a small label above it, the choices, the chosen one counted from 0, and what a pick does. Keep the chosen one in a field and draw the page again.
- They share the line, and none is wider than 260. Quality's Statistics page has six beside each other. On Home, two fit.
- If every label is empty, no room is left above them.
- For two to about six choices the player should see at once, `Tabs` are better. To place a dropdown yourself, use [`NativeUi.Dropdown`](native#search-and-filter).
- For numbers behind such filters, see [Players and teams by time, tier and LAN](stats#players-and-teams-by-time-tier-and-lan).

### Long tables

```csharp
static readonly LongTable Everyone = new() { Sorting = new(1, down: true) }; // The second column, highest first

panel.LongTable(Everyone, new Column[] { new("Player"), new("Rating", 90f, Right: true) },
    found.Select(p => new LongRow(new Cell[] { p.Player.Nick, Cell.Rating(p.Stats.Rating) }, p.Player.Nick, OnClick: () => GamePages.OpenPlayer(p.Player))).ToList(),
    perPage: 15, count: $"{found.Count} players", search: true);
```

![Filters on one line, a long table with a search box and page numbers, and bars with an average](assets/statistics-players.png)

`LongTable` is for hundreds or thousands of rows. The player sorts and searches all of them, and only one page is drawn.

- Keep the `LongTable` in a field. It holds the order, the open page and the search, so they stay when the panel is drawn again. Set `Page` to 1 when a filter changes. For another order, put a new `LongTable` in the field.
- A `LongRow` has the cells and the name the search looks in. `Own: true` marks a row like the player's own team, and `Marked: true` like the chosen row in the game's tables. If a click chooses a row, set `Marked` of the `LongTable` to it instead. That only moves the light, and nothing is drawn again.
- Columns, cells and sorting work as in [a table the player can sort](#a-table-the-player-can-sort).
- `perPage` is 20 if you leave it out. Page numbers only show if there are more rows than that. The table keeps the height of a full page, so the numbers don't jump.
- `count` is a small text above the table. `search: true` adds the search box beside it. Typing changes only the table, so the cursor stays in the box.
- With thousands of rows, keep the list of `LongRow` in a field while its numbers are the same. Then the table keeps its order too, and doesn't sort again each time it is drawn.
- It has no rows to tick. Use [`CheckRow`](#rows-to-tick) in a `SortedTable` for that.
- For up to about twenty rows, `Table` or `SortedTable` is simpler. To put the search box, the table and the page numbers in places of your own, use the [parts from `NativeUi`](native#tables).
- The page numbers are 460 wide, so on Home keep the table below one page.

### Parts beside each other

```csharp
panel.Columns(
    (2f, left => left.Scroll(300f, list => list.Results(results))),
    (1f, right => right.Note("This stays while the list scrolls.")));
```

- `Columns` puts panels beside each other, with 24 between them. The numbers say how wide each is compared with the others. Every part of a panel works inside. It is a `Card` without the frame: take `Card` for things that belong together, and `Columns` to divide a whole page.
- If a click in one column only changes another, `Columns(columns, out var again)` gives you a function for that. `again(1)` draws the second one again and leaves the others alone. If it returns false, the column has become too high, so draw the whole page.
- `Scroll` has the height you give it and scrolls by itself. The panel inside is a little narrower, because of the scroll bar.
- Pages of your own, options pages and windows scroll already, so use `Scroll` only for a list beside something that stays, or in [the Statistics tab of a player](stats#in-place-of-a-part-of-the-games-pages).
- `ScrollingTable(room, columns, count, (rows, at) => rows.Row(...))` is a table whose titles stay while its rows scroll, for a place with a fixed height such as [a panel on an arranged Home](stats#sizes-on-a-home-that-players-arrange). `room` is the height with the titles. If everything fits, there is no scroll bar. Otherwise a row is drawn when the player scrolls to it. Draw one `Row` for each number, on the panel you get. `note` is a text below the last row.
- `Scroll` starts at the top each time the panel is drawn. It doesn't save time, because everything in it is drawn, also what can't be seen. Use `Rows` for a table of more than fifteen rows, and a [`LongTable`](#long-tables) for very long lists.

### Who stands out

```csharp
panel.Tiles(new (Cell, string, string, string, Action?)[]
{
    (Cell.Player(player.Id), "Most kills per round", player.Nick, "0.92", () => GamePages.OpenPlayer(player)),
    (Cell.Team(team.Id), "Most titles", team.Name, "4", null),
});
```

![Two tables beside each other, and tiles with the leaders below them](assets/statistics-overview.png)

- Each tile is a picture, what it is for, the name, the number, and what a click does, or `null`.
- Four fit on a line of a [page](stats#a-page-of-your-own). `perLine` changes that. More tiles go on the next line.
- The picture and the number take about 160 of each tile, and the rest is for the texts. On Home, use a [table](#tables-and-bars).
- For the numbers of one person, use `Numbers`. For a large photo, use `Photos`.

### Two side by side

```csharp
panel.Versus(new VersusBar[]
{
    new("Kills per round", 0.81, 0.68, 0.45, 0.95, "0.81", "0.68"),
    new("Deaths per round", 0.60, 0.68, 0.80, 0.55, "0.60", "0.68"), // Low is best, so the highest comes first
});
```

![Two players, with the lines between them](assets/statistics-compare.png)

- After the label come the number on the left, the number on the right, the numbers at which a bar is empty and full, and how both are written.
- The better number is green, with a longer bar. If both are written the same, they count as equal.
- `Versus` draws only the lines. Put the names or photos of the two above or beside it.
- It needs the width of a page. In a narrow panel there is almost no room for the bars.
- To compare one person with an average, use [`StatBars`](#bars-with-an-average).

All of these work in the System style too, with the same sizes. The library then draws the dropdowns, the search box and the page numbers itself. [When a part can't be copied](native#when-a-part-cant-be-copied) says what looks different.

## Hotkeys and screen buttons

```csharp
var key = Config.Bind("General", "Key", KeyCode.F11, "Opens my page.");
var page = ModMenu.Page(Id, "Your mod").Key("Open this page", key);

Hotkeys.Register(Id, key, () => ModMenu.Open(page));
ScreenButtons.Add(Id, "My mod", () => ModMenu.Open(page), () => showButton.Value);
```

- Hotkeys are ignored while the player is typing, or holding Ctrl, Alt or Shift. The optional last argument says when a key should work.
- Screen buttons sit at the top of the screen while a career is open and make room for their captions. They hide in the main menu, in watched matches and behind the options menu.
- For a button on just one of the game's pages, use [`PageButtons`](native#a-button-on-one-of-the-games-pages).
- `GamePages.Open("squad")` opens one of the game's pages, as long as the player could click it at that moment. `GamePages.Names` lists the names, and `GamePages.IsOpen` is true while those pages are on screen.
- `GamePages.OpenPlayer(player)`, `OpenStaff(staff)`, `OpenTeam(team)` and `OpenTournament(tournament)` open the page of one of those, as a click on their picture or logo does. `GamePages.OpenPlayerStatistics(player)` opens the player's Statistics tab.
- `GamePages.WhenFree("home", run)` runs something once, as soon as that page is on screen with no window or question over it and no day passing. Use it for a window that opens by itself. It is dropped when the career is closed.
- `ModMenu.IsOpen` tells you whether the menu or a window is open, and `ModMenu.Close()` closes it. Escape closes it too.

## The menu on a player or staff member

```csharp
PersonMenu.Add(Id, "Scouting report", person => ShowReport(person),
    isShown: person => enabled.Value && person.TryCast<DataPlayer>() != null,
    whyNot: person => HasScout() ? null : "You need a scout");
```

- Adds an entry to the menu the game opens on a right-click on a person. Call it when your mod loads.
- `isShown` says for whom it is there. Leave it out for everyone, players and staff.
- `whyNot` gives the reason it can't be used now, or `null` if it can. The entry is then grey, and the reason shows beside it under the mouse.
- Both are asked each time the menu opens, so keep them quick.
- Your entries come below the game's own. Several mods follow the [Mod order](prompts#when-several-mods-answer) page.
- An entry that throws is logged and left out. The menu still opens.
- The menu grows with its rows and stays on the screen. Keep captions short, as the game cuts off long ones.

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
- Only one window or menu is open at a time. Opening another one closes it.
- `Line("Transfers", "+$20,000")` shows a fact with its value on the right. Pass `good: false` for bad news.
- `Clear()` empties it, so you can fill it again with what is true now. It only removes the rows. Call `OnChanged` and `OnClosed` once, not each time you fill it, or they run several times.
- `Note(() => text)` is read again each time the window is drawn. `ModMenu.Refresh()` draws it again.
- `Panel(panel => ...)` adds a [panel](#tables-and-bars), also with [rows to tick](#rows-to-tick).

![A window with headers, notes and a line](assets/skip-summary.png)

An action that should stay in view goes beside Close, with a summary next to it:

```csharp
Report.WindowAction("Send", Send, () => Ticked.Count > 0)
    .StatusWithTone(() => ($"{Ticked.Count} selected", Ticked.Count > 5 ? Tone.Bad : Tone.Soft));
```

- `WindowAction` is for windows only, and each has one. It is grey while the last function returns false.
- `LastButton("Cancel", GoBack)` puts something else in the place of Close, for example to go back to your page. The cross and Escape still close the window.
- `Status(() => text)` is the same as `StatusWithTone` in the usual colour. Long text wraps, and the window makes room for it below the scrolling area.

[Which window?](elements#which-window) says when a `NativeUi.Window` fits better.

### A question with a few buttons

```csharp
static readonly MenuPage Question = ModMenu.Window(Id, "Old notes").Choices(400f, close: false)
    .Note("There are notes from a player who has retired.")
    .Button("Keep them in the list", "Keep", ModMenu.Close)
    .Button("They can't be brought back", "Delete", () => { ModMenu.Close(); DeleteNotes(); }); // DeleteNotes is static too

// When you want to ask:
ModMenu.Open(Question);
```

- `Choices(height)` makes the window lower, with each button beside the middle of its text. The height goes from 300 to 820, which is what any other window has.
- `close: false` leaves out the Close button, so nobody presses it by habit. The cross and Escape still close the window, so closing must be a safe answer. In the System style the button is always there, because that style has no cross.
- For only Yes and Cancel, [`NativeUi.Ask`](native#windows) is less work.

## Styles

The player picks a style for every mod at once, so use the menu's own rows and leave colours out of your text. `Look.Style` says which one is on. Every row and every part of a panel works in both styles, with the same sizes. [When a part can't be copied](native#when-a-part-cant-be-copied) lists what looks different.

## Messages on screen

```csharp
Messages.Show("Three players are out of contract soon.", 8f, "Show me", ShowReport);
```

Messages appear in the bottom right corner. They go away by themselves, when clicked, and when the player moves on: to the next day, another page or window, or a match. One that you show while a skip is going on goes when the skip carries on to another day. The button is optional.

For a message that must stay its full time, give all five arguments: `Messages.Show("Saved.", 8f, null, null, stay: true)`. For one that is only true for a while, give a check instead: `Messages.Show("A bid waits.", 20f, null, null, () => bidWaits)`. It then also stays when the player moves on, but goes as soon as the check says false. The check runs every frame, so keep it cheap.

You can call this from any thread, and more than four messages at once wait their turn.

A message can be missed. For something the player must see or answer, use [`NativeUi.Tell` or `Ask`](native#windows).

## Reacting

- `OnOpened(action)` runs each time the player opens the page, before it is drawn. Fill the page again there if it shows something that changes elsewhere.
- `OnChanged(action)` runs after the player changes anything on the page.
- `OnClosed(action)` runs when they leave the page or close the menu. If it opens a window, that window takes priority over the one being opened.
- `Status(() => text)` shows a line at the bottom of the window, such as the result of a button.
