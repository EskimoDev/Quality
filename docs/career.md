---
title: Changing the career
nav_order: 6
---

# Changing the career

`Career` holds the functions behind Quality's cheats. They are useful in mods and for setting up tests.

| Function | What it does | Saved? |
|---|---|---|
| `AddMoney(budget, amount)` | Adds to a budget. Negative amounts take away. | Yes |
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
| `People.NeverInjured` | `true` | Nobody in this team gets injured or ill |
| `People.MoraleHeld` | `true` | Morale in this team never drops |
| `People.NeverUnsettled` | `true` | Players in this team never ask for a transfer, playing time or a raise |
| `People.FullCohesion` | `true` | Players in this team understand each other perfectly |
| `People.FullyScouted` | `true` | Every skill of every player is shown |
| `Shop.Free` | `true` | Everything in the shop is free |
| `Shop.Unlocked` | `true` | Every item in the shop can be bought |
| `DayAdvance.KeepSkipping` | `true` or `false` | Carries on past 7 days, or stops here. `null` leaves the game's limit |

Set `Negotiations.FillCounterOffers` to `true` to fill in the terms asked for when a contract reply opens. This never sends an offer.

```csharp
// The academy always wins, and one skip can last a month.
Matches.Outcome += team => team.Id == GlobalValues.DataTeam?.GetAcademyTeam()?.Id ? MatchOutcome.Win : MatchOutcome.Normal;
DayAdvance.KeepSkipping += days => days < 30 ? true : null;

// Clubs accept any bid of yours of at least $50,000. Without the first check, buyers would also pay whatever you ask for your own players.
Negotiations.AlwaysAccepted += offer => !DataTeam.IsOwnedByUser(offer.TeamOutput) && offer.TransferPrice >= 50_000;
```

- The library only changes the game once something subscribes, so subscribe when your feature is first turned on.
- Keep answers quick and don't change anything in them. Some are asked hundreds of times a day, and offers can be answered away from the main thread.
- If one throws, the library logs the error and asks the next mod.
- `Matches.Outcome` is asked for every team in the world, not only the player's.
- `Matches.OddsAreChanged(match)` is `true` if an answer to `Matches.Outcome` decides this match, or another mod has changed how the game works out the odds. Check it before you show the game's own odds.
- If a buyer can't afford your price, the library covers the shortfall while the club answers and again on sale day. The buyer keeps no unspent advance.

## Training plans

A plan is up to three skills that a coach, psychologist or physiotherapist works on with one player.

```csharp
var coach = DataStaffs.GetMyStaffByRole(StaffRole.Coach);
Training.SetPlan(player, coach, new[] { AttributeType.Rifle, AttributeType.Clutch });
Training.Fill(replace: false); // Everyone without a plan trains their weakest skills
Training.Fill(replace: false, forRole: true); // The same, with the skills that count most for their role
```

`GetMyStaffByRole` gives `null` if you don't employ one. `Training.PlanFor(player, trainer)` reads a plan, and `Training.SkillsFor(role)` lists what each kind of trainer can work on.

## Setting off events

`Trigger` sends the game's own events straight away: `LegalCase()`, `MediaRevenue()`, `ScoutReport()`, `ScoutTip()`, `Invitation(team)` and `SponsorGoalsMet()`. The first four return `false` if the club can't have that event, for example a scout report without a scout. `Invitation` picks the next tournament, or takes one as a second argument. It returns the tournament, or `null` if there is none left. `SponsorGoalsMet` returns how many goals it completed.
