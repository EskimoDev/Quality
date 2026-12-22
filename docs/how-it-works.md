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

## Matches

Every match that isn't watched to the end is rolled from one plan, `MatchOddsCalculator.BuildPlan(match, maps)`, which holds a chance per map. QualityLib changes those chances. The match window and the casters read the same plan.

A watched match is a real simulation in `SimMod.dll`. Every bullet, grenade and bomb blast goes through `SimManager.PerformShooting`, so the side that must lose is made to miss there. Leaving early goes back to the plan.

## Offers

`OfferResponseEngine` answers the player in three places: a club about a bid, a person about a contract, and a club about the player's asking price. Talks keep a running score in `ContractOffer.Points`, where 5 is a yes and -5 a no. An offer that meets the other side's own latest quote is always taken, so QualityLib makes the offer its own quote and switches off the outright refusals while that one answer is worked out. When selling, a price far above market value is refused before the talks, and a club that agrees still backs out if it can't pay, so both are adjusted for that answer too.

## Quality's own screen layer

The options menu and screen buttons live on their own canvas, above the game's. They don't depend on how the game's screens are built, so another mod can restyle those freely. Only the button on the Settings page is added to a game screen.

Hotkeys are read once per frame from DOTween's updater, which runs on every screen. No component has to be added to the game.

## Skipping

A skip is one coroutine, `CalendarController.NextDayLoop`, that counts its days and stops at 7. QualityLib adjusts that count after each day.

## Things that are easy to get wrong

- **Chats** can have several rounds. Answers have a type (positive, negative or neutral), and the outcome is applied when `DataTalk.IsEnd` is set. Queued chats open one at a time, once no other chat is open.
- **Invitations** arrive 4 days before a tournament starts. The invitation's own button also opens a page, so QualityLib calls `TournamentEngine.TryRegisterPlayer` instead.
- **A signed-up team** counts as busy in the invitation email, although the game does let it switch.
- **Ranking points** are recalculated every day in `DataStandings.RecomputeAll`. QualityLib raises them just before `PublishStandingKeys`, which works out the places.
- **Potential** falls with age, so it is set with `SetAuthoredPotentialForCurrentAge`.
- **Settings** exists twice, in the main menu and in a career, with different layouts.
- **Morale** records don't know whose they are. QualityLib looks up the club's own once a day.
- **Lists** in the game change while you loop over them. Use `Snapshot()`.

## After a game update

Each patch is applied by itself, and `BepInEx/LogOutput.log` says which ones are ready. If one is not, look for its method in the new interop files.
