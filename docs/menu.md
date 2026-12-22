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

## Hotkeys and screen buttons

```csharp
var key = Config.Bind("General", "Key", KeyCode.F11, "Opens my page.");
var page = ModMenu.Page(Id, "Your mod").Key("Open this page", key);

Hotkeys.Register(Id, key, () => ModMenu.Open(page));
ScreenButtons.Add(Id, "My mod", () => ModMenu.Open(page), () => showButton.Value);
```

- Hotkeys are ignored while the player is typing, or holding Ctrl, Alt or Shift. The optional last argument says when a key should work.
- Screen buttons sit at the top of the screen while a career is open. They hide in the main menu, in watched matches and behind the options menu.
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
