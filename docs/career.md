---
title: Changing the career
nav_order: 6
---

# Changing the career

`Career` holds the functions behind Quality's cheats. They are useful in mods and for setting up tests.

| Function | What it does | Saved? |
|---|---|---|
| `AddMoney(budget, amount)` | Adds to a budget, up to about $1 billion in all of them together. Negative amounts take away. | Yes |
| `MaxPlayers(team)` | Every player skill to 20, and potential to its maximum | Yes |
| `MaxStaff(team)` | Every staff skill to 20 | Yes |
| `MaxMorale(team)` | Best morale for everyone | Yes |
| `MaxForm(team)` | Best form for every player | Yes |
| `MakeAvailable(team)` | Heals people, and calls them back from holidays and events | Yes |

`GlobalValues.DataTeam` is the main team, and `GlobalValues.DataTeam.GetAcademyTeam()` is the academy, or `null`.

## Ranking and invitations

The game works out ranking points again from results every day, so setting them once does nothing lasting. Answer these events instead:

```csharp
Career.MinimumRankingPoints += team => team.Id == GlobalValues.TeamId ? 1500 : 0;
Career.AlwaysInvited += team => team.Id == GlobalValues.TeamId;
Career.RefreshRanking(); // After your answer changes
```

`MinimumRankingPoints` is asked only for the player's own teams. `AlwaysInvited` can be asked for any team, so check which one it is. When you stop answering, the game's own figures return.

The highest minimum wins. One `true` is enough for an invitation. If a mod throws, its answer is skipped and logged.

`Invitations.BothTeamsAllowed` lets the main team and the academy into the same tournament.

## Overriding the game's decisions

These events are asked each time the game is about to decide something. Return the marked answer to override it, or the other to leave the game alone. Nothing is changed when you stop answering.

| Event | Return | Effect |
|---|---|---|
| `Matches.Outcome` | `Win` or `Lose` | Fixes a team's results: skipped, background and watched matches |
| `Negotiations.AlwaysAccepted` | `true` | The other side accepts this offer as it stands |
| `Negotiations.SponsorAlwaysSigns` | `true` | A sponsor signs whatever the club's rating |
| `AcademyRules.AnyAge` | `true` | Players of any age can move or sign for your academy |
| `AcademyRules.MayJoin` | `true` | This player can sign for your academy at any age. The button on Squad keeps its limit |
| `People.NeverInjured` | `true` | Nobody in this team gets injured or ill |
| `People.MoraleHeld` | `true` | Morale in this team never drops |
| `People.NeverUnsettled` | `true` | Players in this team never ask for a transfer, playing time or a raise |
| `People.FullCohesion` | `true` | Players in this team understand each other perfectly |
| `People.FullyScouted` | `true` | Every skill of every player is shown |
| `ScoutReports.LeftOut` | `true` | This player isn't in the scout's regular report. If that leaves nobody, the game's own list is used |
| `Shop.TurnedOff` | `true` | No shop: gear and basecamps add nothing, nothing is bought, sold or installed, and nobody asks for them. Open chats and promises about new peripherals or the office are dropped from the save without a penalty. `Shop.IsOff` tells you whether it is off now |
| `Shop.Free` | `true` | Everything in the shop is free |
| `Shop.Unlocked` | `true` | Every item in the shop can be bought |
| `Shop.BestUnlocked` | `true` | Show Best unlocked and the extra controls in the game's cart |
| `Shop.BestPage` | `true` | Open a category on the page of its best unlocked item |
| `Shop.AutoInstall` | `true` | Tick better gear and basecamps added by hand. Players can still change the tick before Purchase |
| `Shop.AfterBasecamp` | An `Action<bool>` or `null` | Offer better gear after a basecamp upgrade. Return the action that changes your setting when the player clicks the tick, or `null` for no offer |
| `DayAdvance.KeepSkipping` | `true` or `false` | Carries on past 7 days, or stops here. `null` leaves the game's limit |

`Negotiations.FillCounterOffers` belongs to Quality's Mail page, so [leave it alone](stable#only-there-for-quality).

```csharp
// The academy always wins, and one skip can last a month.
Matches.Outcome += team => team.Id == GlobalValues.DataTeam?.GetAcademyTeam()?.Id ? MatchOutcome.Win : MatchOutcome.Normal;
DayAdvance.KeepSkipping += days => days < 30 ? true : null;

// Clubs accept any bid of yours of at least $50,000. Without the first check, buyers would also pay whatever you ask for your own players.
Negotiations.AlwaysAccepted += offer => !DataTeam.IsOwnedByUser(offer.TeamOutput) && offer.TransferPrice >= 50_000;
```

- While `BestUnlocked`, `BestPage`, `AutoInstall` or `AfterBasecamp` is on, the order also takes out items the player already owns.
- The library only changes the game once something subscribes, so subscribe when your feature is first turned on.
- Keep answers quick and don't change anything in them. Some are asked hundreds of times a day, and offers can be answered away from the main thread.
- If one throws, the library logs the error and asks the next mod.
- A move to the academy cancels what the player was promised in Talk. Before your mod moves someone, call `AcademyRules.AskAboutPromises(player, move)`. It asks like the button on Squad and runs `move` after Yes. `false` means there is nothing to ask.
- `Matches.Outcome` is asked for every team in the world, not only the player's.
- `Matches.OddsAreChanged(match)` is `true` if an answer to `Matches.Outcome` decides this match, or another mod has changed how the game works out the odds. Check it before you show the game's own odds.
- `Matches.ResultIsChanged(match)` is also `true` if another mod has changed one of the functions that make or record a result. It can't tell whether that mod only listens there. Check it before you count a result as the game's own.
- If a buyer can't afford your price, the library covers the shortfall while the club answers and again on sale day. The buyer keeps no unspent advance.

## Find players the fair way

`PlayerSearch.Find` looks for players with the filters of the Scouting page, and doesn't give away what the club's own scout can't see.

```csharp
var answer = PlayerSearch.Find(new()
{
    Roles = PlayerRoles.AWPer | PlayerRoles.Sniper, // One of them is enough
    AgeTo = 22,
    PriceTo = 200_000,
    MonthsTo = 12,
    Regions = new[] { NationalityBarrier.ERegion.EU, NationalityBarrier.ERegion.CIS },
    SortBy = PlayerOrder.Rating,
    Descending = true,
});
foreach (var player in answer.Players.Take(5)) Log.LogInfo($"{player.Player.Nick}, {player.Age}, ${player.Price}");
if (answer.LeftOut > 0) Log.LogInfo($"Your scout can't tell the price of {answer.LeftOut} more.");
```

There are also `AgeFrom`, `PriceFrom`, `MonthsFrom`, `WageFrom`, `WageTo`, `TeamId` and `FreeAgentsOnly`. Anything you leave out sets no limit. Your own players are in the answer too, as on the page. Players who have retired aren't.

- **Hidden means the price and the wage**, as on the Scouting page. `IsHidden` is then `true`, and `Price` and `Wage` are `null`. Free agents and your own players are never hidden.
- **With a limit on the price or the wage**, hidden players are left out. `LeftOut` says how many fit the rest of the question. If you sort by one of those, they come last.
- **Take the price and the wage from the answer.** `Player` is the game's own object and knows everything.
- **You can ask often.** The library keeps the answer for the day. It works it out again after a match or a signing, or when your scout sees more or less. Someone released without a new club can show up a day late.
- `answer.Has(player)` tells if one player is in it.

## Training plans

A plan is up to three skills that a coach, psychologist or physiotherapist works on with one player.

```csharp
var coach = DataStaffs.GetMyStaffByRole(StaffRole.Coach);
Training.SetPlan(player, coach, new[] { AttributeType.Rifle, AttributeType.Clutch });
Training.Fill(replace: false); // Everyone without a plan trains their weakest skills
Training.Fill(replace: false, forRole: true); // The same, with the skills that count most for their role
```

`GetMyStaffByRole` gives `null` if you don't employ one. `Training.PlanFor(player, trainer)` reads a plan, and `Training.SkillsFor(role)` lists what each kind of trainer can work on.

To fill the plans of one trainer, say whom to leave out and, if you like, which skills to pick. Nothing happens while that trainer is away.

```csharp
Training.Fill(coach, replace: false, leaveOut: p => p.Age > 30); // Also fills the open places of a plan with one or two skills
Training.Fill(coach, replace: true, choose: (p, now) => MyThreeSkills(p));
```

### What training brings

```csharp
var rifle = Training.Forecast(player, AttributeType.Rifle); // With the plan the player has now
var better = Training.Forecast(player, AttributeType.Rifle, new[] { AttributeType.Rifle });
if (better.PerMonth > rifle.PerMonth) { }
```

The gain is the game's own number. The loss is what decay takes on average: the game draws other skills every week, so a single week can differ. A forecast doesn't know about holidays or injuries to come.

- `Training.WeightFor(player, skill)` says how much a skill counts for the player's role, from 0 to 1, and `WeightWithoutRole(skill)` how much it counts without one.
- `Training.AbsenceOf(person)` says why a player or trainer can't train today, and until when if the game knows. It is `null` if they can.
- `Training.IsFullyGrown(player)` is something the game never shows, so think twice before you do.

## Map practice

`MapPractice` reads and changes what your main team practises. Every map has a level from 0 to 100, and up to three are practised a day.

```csharp
var lowest = MapPractice.Pool.Where(map => !MapPractice.IsBan(map)).OrderBy(MapPractice.LevelOf).Take(MapPractice.MostMaps);
if (MapPractice.CanChange) MapPractice.Choose(lowest); // From the next day on
MapPractice.ChooseAuto(); // The game picks again
```

`ChangePerDay(map, practised)` and `LevelAfter(map, days, practised)` look ahead, `Gain` says who adds how much, and `WorthInMatch(map)` turns a level into percentage points for a match against an equal team. That last one is measured, not a number the game has. `TogglePick` and `ToggleBan` work as on the game's page: with `MostPicks` or `MostBans` in the list, one more takes the place of the oldest.

## Setting off events

`Trigger` sends the game's own events straight away: `LegalCase()`, `MediaRevenue()`, `ScoutReport()`, `ScoutTip()`, `Invitation(team)` and `SponsorGoalsMet()`. The first four return `false` if the club can't have that event, for example a scout report without a scout. `Invitation` picks the next tournament, or takes one as a second argument. It returns the tournament, or `null` if there is none left. `SponsorGoalsMet` returns how many goals it completed.
