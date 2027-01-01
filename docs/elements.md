---
title: Which part do I need?
nav_order: 3.5
---

# Which part do I need?

Find what you want to do, then follow the link to an example you can copy.

| I want | Use | Explained in |
|---|---|---|
| Options for my mod | `ModMenu.Page` | [Options menu](menu) |
| A table | `Table` and `Row` of a panel | [Tables and bars](menu#tables-and-bars) |
| A table the player can sort | `SortedTable` | [A table the player can sort](menu#a-table-the-player-can-sort) |
| A long table with page numbers and a search | `LongTable` | [Long tables](menu#long-tables) |
| The same, with each part where I put it | `NativeUi.Table`, `PageNumbers`, `SearchBox` | [Tables](native#tables) |
| Rows to tick | `CheckRow` | [Rows to tick](menu#rows-to-tick) |
| A line graph or a bar chart | `Graph`, `BarChart` | [Graphs and bar charts](menu#graphs-and-bar-charts) |
| Numbers compared with an average | `StatBars` | [Bars with an average](menu#bars-with-an-average) |
| Two players or teams compared | `Versus` | [Two side by side](menu#two-side-by-side) |
| The leader in each number | `Tiles` | [Who stands out](menu#who-stands-out) |
| Who was where, and when | `Timeline` | [Bars over time](menu#bars-over-time) |
| A page about a player or team | `Profile`, `Trophies`, `Photos`, `Results`, `Card` | [Parts for a page](menu#parts-for-a-page) |
| Things beside each other | `Columns`, or `Card` with a frame | [Parts beside each other](menu#parts-beside-each-other) |
| A list that scrolls beside something else | `Scroll` | [Parts beside each other](menu#parts-beside-each-other) |
| A table that scrolls below its titles | `ScrollingTable` | [Parts beside each other](menu#parts-beside-each-other) |
| A search box | `NativeUi.SearchBox`, or `LongTable` for a table | [Search and filter](native#search-and-filter) |
| One filter | `Tabs` or `Dropdown` | [Parts for a page](menu#parts-for-a-page) |
| Several filters | `Dropdowns` | [Filters on one line](menu#filters-on-one-line) |
| Numbers by time, tier and LAN | `Statistics.In` | [Players and teams by time, tier and LAN](stats#players-and-teams-by-time-tier-and-lan) |
| A window | `ModMenu.Window` or `NativeUi.Window` | [Which window?](#which-window) |
| A yes or no question | `NativeUi.Ask` | [Windows](native#windows) |
| A message | `Messages.Show` | [Messages on screen](menu#messages-on-screen) |
| A button on a game page | `PageButtons`, `TeamButtons`, `PlayerTabs` | [Which button?](#which-button) |
| An entry in the right-click menu on a person | `PersonMenu.Add` | [The menu on a player or staff member](menu#the-menu-on-a-player-or-staff-member) |
| A page of my own | `ModPages.Add` | [A page of your own](stats#a-page-of-your-own) |
| My own part on Home or before a match | `HomePanels`, `MatchPanels` | [Panels on Home and before a match](stats#panels-on-home-and-before-a-match) |
| My own part in place of the game's statistics, Training or Squad | `GameParts.Fill` | [In place of a part of the game's pages](stats#in-place-of-a-part-of-the-games-pages) |
| Names above the buttons on the left | `MenuSections.Name` | [Names in the menu on the left](stats#names-in-the-menu-on-the-left) |
| A key that does something | `Hotkeys.Register` | [Hotkeys and screen buttons](menu#hotkeys-and-screen-buttons) |

## First the place, then the parts

Almost everything you show is a **place** with **parts** in it.

1. Pick a place: an options page, a window, a page of your own, Home, or the window before a match.
2. The library gives you a `Panel` there. Call its functions from top to bottom, and it puts each part below the last one.
3. If a panel doesn't have the part you need, call `panel.Box(height, box => ...)` and put parts from `NativeUi` in it.

```csharp
ModPages.Add(Id, "my-page", _ => "My page", (_, panel) =>
{
    panel.Numbers(("12", "matches"), ("58%", "won"));
    panel.Table(new("Map"), new("Won", 100f, Right: true));
    panel.Row(new Cell[] { "Dust", "7 of 12" });
    panel.Box(60f, box => NativeUi.Button(box, "Say hello", () => Messages.Show("Hello.")).Place(0, 8));
}, button: "My page");
```

This goes in `Load`. It adds a page with a button in the list on the left.

## Panel or NativeUi?

**Start with a [panel](menu#tables-and-bars).** You give it the facts and it takes care of places, widths and text that is too long. It is the only one with `StatBars`, `Versus`, `Tiles`, `Timeline`, `Results`, `Profile` and rows to tick. `Dropdowns` and `LongTable` put the game's dropdowns, search box and page numbers in a panel for you.

**Use [`NativeUi`](native)** when you want to:

- place parts yourself, for example a search box beside a filter
- change one part without drawing the page again, for example a table while the player types
- have a slider, a text box, a search box, stars, a badge or a player card outside the options menu

Both follow the style the player picked. You can use both on one page.

## How much room is there?

Sizes are for a screen 1920 wide. The game scales them.

| Place | Width of the panel | Good for |
|---|---|---|
| The window before a match | 390 | About five short rows |
| Home | 480 | A small table, four numbers, a graph |
| The card of a graph | 500 | A few numbers and faces |
| A page of the options menu | about 890 | Tables with up to six columns |
| A window of the options menu | about 1170 | Wide tables |
| The Statistics tab of a player's page | 913 | A table, with the game's dial in the top left corner |
| A page of your own, or the Statistics page | 1380 or more | Everything |

## Which window?

| | `ModMenu.Window` | `NativeUi.Window` |
|---|---|---|
| What is in it | Rows and panels, from top to bottom | Your own parts, where you put them |
| Size | Always the same width. As high as the menu, or lower with `Choices` | You choose |
| Scrolls | By itself | Only with a `Scroll` in it |
| In the main menu | Yes | Yes |
| Example | [A window of your own](menu#a-window-of-your-own) | [Windows](native#windows) |

Take `ModMenu.Window` for lists, reports and settings. Take `NativeUi.Window` for something small, such as a card about one player.

For less than a window:

- **`Messages.Show`** is for news that can be missed. It goes away by itself and never stops the player.
- **`NativeUi.Tell`** is for something the player must see. It has an OK button.
- **`NativeUi.Ask`** is for a question before something that can't be undone. It has Cancel and Yes.
- **`ModMenu.Window` with [`Choices`](menu#a-question-with-a-few-buttons)** is for a question with more than two answers, or with a text for each.
- **[`KeyEvents.Add`](events#add-a-line-to-key-events-on-home)** puts a line on Home that stays for some days.
- **[`Emails.Send`](stats#emails)** is for something the player may want to read again later. [`EmailCards`](stats#a-card-in-an-email) adds a card of your own to it.

## Which button?

| Where it should be | Use |
|---|---|
| On one of the game's pages | [`PageButtons.Add`](native#a-button-on-one-of-the-games-pages) |
| On every page, in the bar at the top | [`ScreenButtons.Add`](menu#hotkeys-and-screen-buttons) |
| Beside the ERS graph of a team, and on Squad if you like | [`TeamButtons.Add`](stats#world-ranking). Your action gets the team |
| Beside Statistics on a player's page | [`PlayerTabs.Add`](stats#a-page-of-your-own). Your action gets the player |
| In the list of pages on the left | `button` of [`ModPages.Add`](stats#a-page-of-your-own) |
| In the emails about the yearly top 20 | [`TopPlayerEmails.AddButton`](stats#emails-about-the-yearly-top-20). Your action gets the year |
| Inside a panel | `Button` or `Buttons` of the [panel](menu#tables-and-bars) |
| In a row of the options menu | `Button` of the [page](menu) |

If you need to know which team or player is on screen, don't use `PageButtons`. It doesn't tell you.

## If the player picks the System style

The player can turn the game's look off for all mods at once. You don't have to do anything: every part on this page still works, but the library draws it. Read [When a part can't be copied](native#when-a-part-cant-be-copied) for what looks different, and look at your page once in each style.
