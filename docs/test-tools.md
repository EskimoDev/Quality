---
title: Test tools
nav_order: 7
---

# Test tools

`QualityLib.TestTools` runs commands inside the game, without a mouse or keyboard, even while the game is minimised.

{: .warning }
Install it only in a **second copy** of the game. It gives that copy its own saves in `TestSaves`, and turns off the game's cloud sync there. If it can't separate the saves, it closes the game. Removing it from the copy makes that copy use your real saves again.

## Set up

1. Copy the whole game folder somewhere else, with BepInEx and QualityLib in it.
2. Add a file called `steam_appid.txt` containing `2749950`, so the copy starts by itself.
3. Build `src/QualityLib.TestTools` and copy the DLL into `BepInEx/plugins/QualityLib.TestTools`.
4. Start `EsportsManager.exe` in the copy with Steam running, and create a career. Its slot number is the folder name in `TestSaves/Save`.

## Use

Write commands to `BepInEx/test-commands.txt`, one per line. The game runs them, deletes the file, and writes the results to `BepInEx/LogOutput.log`.

```
load 12345
chat five_star_hotel EventManager
lawsuit
set eskimodev.quality FiveStarHotels Decline
set eskimodev.quality LegalCases PayFine
settle
state
```

| Command | What it does |
|---|---|
| `help` | Lists every command |
| `load <slot>` | Opens a career from the main menu |
| `state`, `teams`, `invites`, `tournaments`, `lock` | Show the career, squads, invitations, schedule, and whether Continue can be pressed |
| `chat <subject> <role>`, `bench`, `lawsuit`, `bonus`, `sponsorincome` | Raise a prompt through the game's own functions |
| `invite <tournament id> main` or `academy` | Send an invitation early |
| `academy <points>` | Make sure there is an academy, and hold its ranking points at this number or more |
| `settle` | Answer waiting prompts without moving to the next day |
| `press continue`, `press skip` | Press the game's own buttons |
| `hold on`, `hold off` | Stop the day through `DayAdvance` |
| `set <plugin id> <key> <value>` | Change a mod's setting. Use `Section:Key` if sections share a key. |
| `buttons`, `click <text>`, `slide <row> <value>`, `type <row> <word>`, `scroll <0-1>` | Use menus |
| `shot <name>` | Save a screenshot in `BepInEx` |
| `ignore`, `clearemails`, `add <budget> <amount>` | Clear chats, clear emails, change a budget |

Give the game a moment after `load`, `press` and `shot` before the next command.

## Your own commands

```csharp
TestCommands.Register("tired", "Lists tired players.", words => TestCommands.Print("nobody is tired"));
```
