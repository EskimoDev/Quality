---
title: How it works
nav_order: 9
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

Every match that isn't watched to the end passes through `MatchesEngine.GenerateSeriesMaps` once, when its result is turned into maps and rounds. QualityLib corrects the result there if the wrong team won, and leaves it alone otherwise. Maps that were already watched stay as they were.

`MatchOddsCalculator` works out the odds before that. It looks like the better place, but mods that change the odds replace it.

A watched match is a real simulation in `SimMod.dll`. Every bullet, grenade and bomb blast goes through `SimManager.PerformShooting`, so the side that must lose is made to miss there. If you leave early, the remaining maps go through `GenerateSeriesMaps`.

## Offers

`OfferResponseEngine` answers the player in three places: a club about a bid, a person about a contract, and a club about the player's asking price. Talks keep a running score in `ContractOffer.Points`, where 5 is a yes and -5 a no. An offer that meets the other side's own latest quote is always taken, so QualityLib makes the offer its own quote and switches off the outright refusals while that one answer is worked out. When selling, a price far above market value is refused before the talks, and a club that agrees still backs out if it can't pay, so both are adjusted for that answer too.

## Quality's own screen layer

The options menu and screen buttons live on their own canvas, above the game's. They don't depend on how the game's screens are built, so another mod can restyle those freely.

Hotkeys are read once per frame from DOTween's updater, which runs on every screen. No component has to be added to the game.

## Sharing the game with other mods

Harmony lets several mods change one function. Quality marks offers as accepted before other mods look at them, and gives its own answer after they have given theirs.

Some mods write a jump into the game's code themselves, which Harmony doesn't know about. Hooking that function again damages the other mod's code, and the game crashes the next time it is called. QualityLib checks for this before it attaches anything, leaves the function alone and says so in the log. Use the `hooks` command from the [test tools](test-tools) to see what is shared.

To step aside for another mod, use `OtherMods.IsLoaded(id)` and `OtherMods.Setting(id, key)`. Add `[BepInDependency("their.mod.id", BepInDependency.DependencyFlags.SoftDependency)]` to your plugin, or yours may load first and not see it.

## Skipping

A skip is one coroutine, `CalendarController.NextDayLoop`, that counts its days and stops at 7. QualityLib adjusts that count after each day.

## Speed

`CalendarController` waits one second after each day (`WaitForSeconds(1)` in `NextDay` and `NextDayLoop`), whatever happened. `Speed.PauseBetweenDays` shortens that.

Nearly all the other time is `ContractEngine.NextDay`, the other clubs' transfers. It asks for `DataPlayer.CalculatePower` and `RatingEngine.ComputeRating` millions of times for the same players. While that step runs, on its thread only, the answers are kept. They are forgotten when anyone's club, contract or skills change, and when the step ends. Both functions are hooked natively, because Harmony creates an object for every call.

The game seeds its dice for each day, so the same career always plays out the same way. The test `speed: a week ends the same` relies on that: it compares every player and club after a week with and without the change, and works out every remembered answer again.

Use `bench days 28`, `bench load 2`, `bench save 3`, `bench pages` and `bench frames 30` from the [test tools](test-tools) to measure.

Changes that only cheats need are attached the first time a mod subscribes to their event, not at startup.

## Saving

`SlotController.AutoSave` builds a list of files and `SaveWriter` writes them on a thread of its own. If one file fails, the whole save fails, so QualityLib never adds to that list. It copies each mod's data in `SaveWriter.Enqueue` and writes it after `SaveWriter.Write` has succeeded.

`BackupStorage` copies every file in the career's folder and puts them all back, so files next to the save are included. `SlotController.GetCurrentSlotPath` is a storage key, not a folder. Use `BackupStorage.GetSlotPath`.

## Things that are easy to get wrong

- **Chats** can have several rounds. Answers have a type (positive, negative or neutral), and the outcome is applied when `DataTalk.IsEnd` is set. Queued chats open one at a time, once no other chat is open.
- **Invitations** arrive 4 days before a tournament starts. The invitation's own button also opens a page, so QualityLib calls `TournamentEngine.TryRegisterPlayer` instead.
- **A signed-up team** counts as busy in the invitation email, although the game does let it switch.
- **Ranking points** are recalculated every day in `DataStandings.RecomputeAll`. QualityLib raises them just before `PublishStandingKeys`, which works out the places. It checks again after `RecomputeAll`, for mods that replace the calculation.
- **Potential** falls with age, so it is set with `SetAuthoredPotentialForCurrentAge`.
- **Settings** exists twice, in the main menu and in a career, with different layouts.
- **Morale** records don't know whose they are. QualityLib looks up the club's own each day and after a contract changes at the club.
- **Lists** in the game change while you loop over them. Use `Snapshot()`.

## After a game update

Each patch is applied by itself, so one that no longer fits leaves the others working. The top of the options menu then says which parts are off, and `BepInEx/LogOutput.log` says why. Look for the method in the new interop files.

Your mod can check too: `GameCheck.Version` is the game's version, `GameCheck.TestedOn` the one QualityLib was tested on, and `GameCheck.PartsOff` lists what isn't working.
