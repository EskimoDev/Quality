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

A budget change or a change to the club's or academy's squad makes QualityLib check a greyed-out Continue again on the next frame.

## Matches

Every match that isn't watched to the end passes through `MatchesEngine.GenerateSeriesMaps` once, when its result is turned into maps and rounds. QualityLib corrects the result there if the wrong team won, and leaves it alone otherwise. Maps that were already watched stay as they were.

`MatchOddsCalculator` works out the odds before that. It looks like the better place, but mods that change the odds replace it.

`BuildPlan` there makes the percentage in the window before a match. For each map it takes the difference in `DataTeam.CalculateTeamPower`, with 5% better skills for a team at home. It adds the points for form, cohesion, the last six results, prestige, map training and the favourite map, together at most `MatchOddsConfig.MaxAdjustmentDiff` either way. `MapChance` turns that into a chance, and the chances of all maps make the one for the match. **Why this win chance** calls the function for each part. It leaves `BuildPlan` alone, because the plan holds the maps. `PrestigePoints` and the points for maps only exist as a difference between two teams.

The window before a match, `PopupStartDebugMatch`, shows `GlobalValues.CurrentMatch`. The day check opens it for the main team only (`GlobalValues.TryGetTodayMatch`). Like that window, the match report takes a team's results from the game's own list, `TeamStatsDatabase.Get(id).OverAll._matchHistory`, with the oldest first and without scrims. Two teams have met in the matches that are in both lists. `MatchStorage` keeps only a few months in memory, so older matches are read from disk.

`DataTournament.RecordResults` puts every match in `MatchIdList`, but returns before `RecordTournamentStats` for a qualifier (`TypeMatch.QUALIFICATION`). `TeamsStats` and `PlayersStats` therefore leave qualifiers out, and so do Quality's ratings and map shares. The report also leaves qualifiers out of the last results and earlier meetings. A tournament counts in full if it ended in the period or is still going on.

A watched match is a real simulation in `SimMod.dll`. Every bullet, grenade and bomb blast goes through `SimManager.PerformShooting`, so the side that must lose is made to miss there. If you leave early, the remaining maps go through `GenerateSeriesMaps`.

## Offers

`OfferResponseEngine` answers the player in three places: a club about a bid, a person about a contract, and a club about the player's asking price. Talks keep a running score in `ContractOffer.Points`, where 5 is a yes and -5 a no. An offer that meets the other side's own latest quote is always taken, so QualityLib makes the offer its own quote and switches off the outright refusals while that one answer is worked out. When selling, a price far above market value is refused before the talks, and a club that agrees still backs out if it can't pay, so both are adjusted for that answer too.

`TransferOfferPopup.InitByOffer` uses a positive `CounterOffer` for the fee. In a contract reply that figure is a wage, but `ContractOfferPopup.InitByOffer` passes the old salary to `SetupWindow`. QualityLib changes the arguments there. It also uses an outstanding wage or length demand, or raises a short term to the minimum the player checks when answering. The loan term is fixed. The first contract after a transfer still starts with a blank wage.

Bulk renewals use the same first offer as `ContractOfferPopup.CreateOffer`. Its full-time length is 3–60 months and the wage limit is twice the main wage budget. The game's window would send an offer of $0, but the bulk window leaves that person out. Academy players stay in the academy. The market column uses the base `ComputeWage` used by `ScoutAdvisor`, before its term adjustment and scout estimate. Payroll uses the members and separate budgets the game uses on payday.

`UserContextMenuBuilder` checks active talks, agreed deals, loans and refusal bans as well as `ContractEngine.IsContractOfferBlocked`. The bulk window also leaves out people who have announced retirement or have a live contract or wage promise. The game allows a renewal for some recent signings at your own club.

`CreateContractOffer` puts each offer in `DataOffers.ContractOffers` and writes an outgoing email carrying the offer's ID. The offer goes in first, and `EmailAuthorFactory.Create` throws if the player or their team has no `Nick`. The bulk window leaves those people out. If the email still fails, it takes the offer out again and doesn't count it as sent. `CreateContractOffer` leaves morale alone when it sends. `TickDueContractOfferReplies` checks each offer's own reply date and can answer several in one day. `OfferResponseEngine` can add a refusal to `DataOffers.BanPlayers`. It stops the game's next offer until that ban expires.
`ContractOfferPopup.CreateOffer` starts a fresh offer for personal terms and carries over only the agreed transfer fee. It carries the last counter-offer forward only within the personal talks.

## Academy age

- `PlayerSquadCard` checks for age 24 in `CanSendToAcademy`. The game copies that check into `Init`, `HasAcademyRoomNow` and `MovePlayerToAcademy`. The cheat caps the age read for that card at 23 on that thread. Birth dates stay the same.
- `TransferOfferPopup.ResolveSendBlock`, `CreateTransferOffer` and `SendAgainTransferOffer` call `ContractEngine.RefusesAcademyDestination`. It asks `WillingnessCalculator.RefusesAcademyOutright`, as does `OfferResponseEngine.CreateSigningContractEmail`. The cheat skips that refusal in these calls.
- `WillingnessCalculator.Calculate` and `GetAcademyDestinationPenalty` still take age into account. Older players can ask for more.
- `MarketBook.MayJoinAcademy` asks `AiMarketRules.AiAcademyAgeCompatible`. Its limit of 21, or 23 when short of players, is lifted only for your academy.
- `AIAcademyOveragePass` checks for players over 23 itself. It skips user-owned teams before doing that, as do `AIContractRenewalPass` and `TryLastChanceRenewal`. All three stay as they are.

## Quality's own screen layer

The options menu and screen buttons live on their own canvas, above the game's. The EM26 style reads the frame around the squad on Home and the image, lettering and hover settings of Continue. If it can't find them, it draws its own.

All menu windows use the same solid background in each style, including windows with a fixed action beside Close.

Startup messages wait for a game font before they appear.

`SettingsWindow.OnEnable` gives Quality the Settings page. DOTween's `LateUpdate` checks it after clicks, since a page can still be active when another has taken its place.

Hotkeys are read from DOTween's `Update`. Several game windows check Escape in their own `Update`, and `StyledDropdown` also gets `OnCancel`. Quality keeps the press for the whole frame, whichever runs first.

## Sharing the game with other mods

Harmony lets several mods change one function. Quality marks offers as accepted before other mods look at them, and gives its own answer after they have given theirs.

Some mods write a jump into the game's code themselves, which Harmony doesn't know about. Hooking that function again damages the other mod's code, and the game crashes the next time it is called. QualityLib checks for this before it attaches anything, leaves the function alone and says so in the log. Use the `hooks` command from the [test tools](test-tools) to see what is shared.

To step aside for another mod, use a [`Conflict`](prompts#step-aside-for-another-mod), or `OtherMods.IsLoaded(id)` and `OtherMods.Setting(id, key)`. Add `[BepInDependency("their.mod.id", BepInDependency.DependencyFlags.SoftDependency)]` to your plugin, or yours may load first and not see it.

## Opening a message

`EmailRow.OnClick` calls `DataEmails.MarkAsRead`, which raises `OnChanged` even for an email that was already read. The inbox then draws its whole page of up to 100 rows and the email that was open, before the click opens the new one. In Talk, `TalkContent.Renew` draws every conversation again, and each row sends its portrait through face detection. `Speed.FasterMessages` skips the rows whose email or conversation, read state and day are the same as when they were drawn. It only does that inside a click.

## Skipping

A skip is one coroutine, `CalendarController.NextDayLoop`, that counts its days and stops at 7. QualityLib adjusts that count after each day.

If the first day check stops the skip, Home panels can update again after 30 frames. No skip report is shown when no day passed.

### Pay raises

`CheckWageDemands` looks at players only. The chat carries the new monthly wage in `DynamicValue`. The game copies that value to each new message, including after a manual reply. A positive reply makes `CheckDialogResult` call `MemberContract.SetWage`, clear the demand and start the cooldown. A neutral answer makes a promise instead.

Without a positive quote the game uses `GetWageDemandTarget`. It takes the higher of 150% of current pay and 60% of market pay, caps it at market pay, dampens the increase and rounds it. Quality uses the same function. Payday charges the wage budget for players and staff together.

### Agreed terms

`ContractEmailActions.Confirm` checks that talks are active and the score is at least 5. It calls `AddToTransfer`, switches pages and deactivates the email. QualityLib leaves out the page change.

The button itself doesn't check the squad or the money. `TickDueTransfers` checks the academy fee and a full squad on arrival. A renewal needs no new place. Quality checks before booking, including the destination squad's payroll and active bookings. Members without a contract add no wages. The game marks completed bookings inactive, and a booking can stay active past its due date if the teams are still playing. A later change at the club can still stop a transfer.

### Requests in Talk

The Skip day page checks the loaded dialog definitions for a neutral reply. It reuses that check until the game reloads the list. When a chat opens, `TalkContent.AnswersOffered` still decides which replies are available for that person.

- `contract_renewal` and `contract_renewal_newcomer` create a promise for the author. `CheckPromises` looks for a changed contract start date. The player still has to negotiate the new contract. The separate `contract_expiry_interest` chat can open the contract offer window.
- `psychological_help` gives `WorkWithPsychologist` the player id from `DynamicValue`. The session raises morale and the psychologist sends a report.
- `mainsquad_not_full`, `players_not_active` and `player_complaints_about_office` create promises. The game checks for five starters, active starters and a higher office level, respectively. It records the current office level when making the promise. The office cost check uses the installed office's trade-in value, even with an empty cart.
- A positive reply to a transfer request calls `MarketBook.List`. `TalkContent.AnswersOffered` filters that reply when the market blocks it. Quality only gives it with **List for sale** selected. This covers `transfer_request_bad_streak`, `transfer_request_prestige_decline`, `transfer_request_morale_collapse`, `transfer_request_ambition_mismatch` and `transfer_request_low_loyalty`.

### Chats without a Skip day option

- `fire_sale_news`, `form_surge_interest` and `contract_expiry_interest` from anyone other than a scout.
- `buying_a_new_player`, `selling_a_weak_player` and `trophy_ambition_break` would also wait. No regular trigger was found for these in this version.
- `tutorial_training` belongs to the tutorial, where Quality leaves every prompt alone.

## Speed

The game keeps old tournaments on disk and takes about half a second to open a year. `Seasons` therefore reads each finished year once and keeps a summary in `Mods/eskimodev.qualitylib.seasons.json`. The game also forgets a team's ranking points after a year, so older ones come from what each tournament noted when the team entered. Trophy boards open every past year in full as well, for names, places and logos. With `Speed.FasterTrophies` those are kept in the same file and put in `DataTournaments._pastHistoryRows`.

Asking for history during the first season still leaves that season to be read after New Year.

`CalendarController` waits one second after each day (`WaitForSeconds(1)` in `NextDay` and `NextDayLoop`), whatever happened. `Speed.PauseBetweenDays` shortens that. Quality sets this and the other `Speed` switches from its own page, so another mod should leave them alone.

Nearly all the other time is `ContractEngine.NextDay`, the other clubs' transfers. It asks for `DataPlayer.CalculatePower` and `RatingEngine.ComputeRating` millions of times for the same players. While that step runs, on its thread only, the answers are kept. They are forgotten when anyone's club, contract or skills change, and when the step ends. Both functions are hooked natively, because Harmony creates an object for every call.

The game seeds its dice for each day, so the same career always plays out the same way. The test `speed: a week ends the same` relies on that: it compares every player and club after a week with and without the change, and works out every remembered answer again.

Use `bench days 28`, `bench load 2`, `bench save 3`, `bench pages` and `bench frames 30` from the [test tools](test-tools) to measure.

Changes that only cheats need, and those for `Left`, `Retired`, `Injured` and `TournamentFinished`, are attached the first time a mod subscribes to their event, not at startup.

## Saving

`SlotController.AutoSave` builds a list of files and `SaveWriter` writes them on a thread of its own. If one file fails, the whole save fails, so QualityLib never adds to that list. It copies each mod's data in `SaveWriter.Enqueue` and writes it after `SaveWriter.Write` has succeeded.

`BackupStorage` copies every file in the career's folder and puts them all back, so files next to the save are included. `SlotController.GetCurrentSlotPath` is a storage key, not a folder. Use `BackupStorage.GetSlotPath`.

## Where events come from

- **`Left`**: `MemberContract.AddDeparture`, which every way out of a club without a new one goes through. Loading an older save also calls it, in `SlotController.ReleaseStrandedAcademyStaff`, and that is left out. Going back to a backup loads while the old career is still open.
- **`Retired`**: `RetirementRoll.ForceRetire`, only if the player had not retired yet.
- **`Injured`**: `UserEventEngine.TryStartUserClubSpell`, when it returns true.
- **`TournamentFinished`**: `DataTournament.Finish`, which runs after the prizes are paid. The final email is sent later that day.
### Fewer autosaves

`Speed.FewerAutosaves` is off by default. `TimeController` moves the time of day on while a day is on screen, so two saves of the same day can differ by a minute with the option on or off. The table lists the game's calls to `SlotController.AutoSave` in 1.1.4.8.

| Caller | Save and decision |
|---|---|
| `CalendarController.AutoSaveMeasured` from `NextDay.MoveNext` | Saves after Continue. With the option on, keep the 1st, 4th, 7th and every third day after that, and keep every month change. |
| `CalendarController.AutoSaveMeasured` from `NextDayLoop.MoveNext` | Saves when a skip stops. Always keep it. |
| `PopupStartDebugMatch.StartSimulation` | Saves the match flags after starting the watched scene. Keep this recovery point. |
| `MatchesEngine.EndMatch` | Saves a completed result, including quick results and forfeits. Keep the result and its changes to the career. |
| `MatchesEngine.CloseWatchedMatch` | Saves after recording a watched result and any maps the game finishes for you. Keep it. |
| `HomeSkrimInvite.StartMatch` | Saves when starting a practice match. Keep this recovery point too. |
| `BackToMainMenuBtn.OnClick` | Saves before leaving the career. Always keep it. |
| `BankruptcyEventEngine.EndCareer` | Saves the end of a career after bankruptcy. Always keep it. |
| `InactivityEventEngine.EndCareer` | Saves the end of a career after inactivity. Always keep it. |
| `SlotController.AddNewSlot` | Writes the first save of a new career. Always keep it. |

QualityLib skips the measured save only in the single-day coroutine. Direct save requests still go through `AutoSave`. A normal save always prepares `SlotData` and `SlotMeta`, along with the current and dirty chunks. Skipping the call leaves the chunk flags alone. The monthly `SafeBackup` still waits for a new save, including mod files, and the backup made before a load repair keeps its normal behavior.

Back to Main Menu calls `AutoSave` before it starts changing scenes. That save includes any omitted days. QualityLib lets the button and the scene change run as usual.

On quit, QualityLib gives an omitted save up to 10 seconds. It checks the day and the writer between frames, reuses a save that covers the omission, or calls `AutoSave` once the career and writer are idle. Then the game's own quit handlers take over, including cloud sync. If the save fails or runs out of time, QualityLib logs it and hands quit back to the game.

## Things that are easy to get wrong

- **Chats** can have several rounds. Answers have a type (positive, negative or neutral), and the outcome is applied when `DataTalk.IsEnd` is set. Queued chats open one at a time, once no other chat is open.
- **Invitations** arrive 4 days before a tournament starts. The invitation's own button also opens a page, so QualityLib calls `TournamentEngine.TryRegisterPlayer` instead.
- **A signed-up team** counts as busy in the invitation email, although the game does let it switch.
- **Ranking points** are recalculated every day in `DataStandings.RecomputeAll`. QualityLib raises them just before `PublishStandingKeys`, which works out the places. It checks again after `RecomputeAll`, for mods that replace the calculation.
- **Potential** falls with age, so it is set with `SetAuthoredPotentialForCurrentAge`.
- **Settings** exists twice, in the main menu and in a career, with different layouts.
- **Morale** records don't know whose they are. QualityLib looks up the club's own each day and after a contract changes at the club.
- **Lists** in the game change while you loop over them. Use `Snapshot()`.
- **Nullable results** can't be read. The interop throws on an empty one, so don't call game functions that return a `Nullable`, such as `DataOffers.IsInBanPlayer`. Read what they look at instead, here `BanPlayers`.

## After a game update

Each patch is applied by itself, so one that no longer fits leaves the others working. The top of the options menu then says which parts are off, and `BepInEx/LogOutput.log` says why. Look for the method in the new interop files.

Your mod can check too: `GameCheck.Version` is the game's version, `GameCheck.TestedOn` the one QualityLib was tested on, and `GameCheck.PartsOff` lists what isn't working.
