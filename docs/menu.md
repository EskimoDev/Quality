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

## Hotkeys and screen buttons

```csharp
var key = Config.Bind("General", "Key", KeyCode.F11, "Opens my page.");
var page = ModMenu.Page(Id, "Your mod").Key("Open this page", key);

Hotkeys.Register(Id, key, () => ModMenu.Open(page));
ScreenButtons.Add(Id, "My mod", () => ModMenu.Open(page), () => showButton.Value);
```

- Hotkeys are ignored while the player is typing, or holding Ctrl, Alt or Shift. The optional last argument says when a key should work.
- Screen buttons sit at the top of the screen while a career is open. They hide in the main menu, in watched matches and behind the options menu.
- `GamePages.Open("squad")` opens one of the game's pages, as long as the player could click it at that moment.

## Reacting

- `OnChanged(action)` runs after the player changes anything on the page.
- `OnClosed(action)` runs when they leave the page or close the menu.
- `Status(() => text)` shows a line at the bottom of the window, such as the result of a button.
