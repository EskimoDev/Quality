---
title: How it works
nav_order: 8
---

# How it works

Notes on game version 1.1.4.8, for anyone changing QualityLib or repairing it after a game update.

The game is built with Unity 6000.5.10 and IL2CPP, so mods patch it with Harmony through BepInEx's generated interop files.

## The day check

`CalendarController.CheckForEvents` decides whether the day may advance, for Continue and for every day of a skip. It looks at, in order: bankruptcy, inactivity, open chats, queued chats, emails with a button, unallocated money, completed sponsor goals, and today's match.

QualityLib settles prompts in a prefix, lets the game's own check run on what is left, and runs `DayAdvance` in a postfix.

## The greyed-out button

While a prompt waits, the game calls `CalendarController.SetButtonActive(false)`, so a click never reaches the check. QualityLib changes that to `true` when every waiting prompt has an answer.

## Things that are easy to get wrong

- **Chats** can have several rounds. Answers have a type (positive, negative or neutral), and the outcome is applied when `DataTalk.IsEnd` is set. Queued chats open one at a time, once no other chat is open.
- **Invitations** arrive 4 days before a tournament starts. The invitation's own button also opens a page, so QualityLib calls `TournamentEngine.TryRegisterPlayer` instead.
- **A signed-up team** counts as busy in the invitation email, although the game does let it switch.
- **Ranking points** are recalculated every day in `DataStandings.RecomputeAll`. QualityLib raises them just before `PublishStandingKeys`, which works out the places.
- **Potential** falls with age, so it is set with `SetAuthoredPotentialForCurrentAge`.
- **Settings** exists twice, in the main menu and in a career, with different layouts.
- **Lists** in the game change while you loop over them. Use `Snapshot()`.

## After a game update

Each patch is applied by itself, and `BepInEx/LogOutput.log` says which ones are ready. If one is not, look for its method in the new interop files.
