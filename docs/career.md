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
| `MakeAvailable(team)` | Heals people, and calls them back from holidays and events | Yes |

`GlobalValues.DataTeam` is the main team, and `GlobalValues.DataTeam.GetAcademyTeam()` is the academy, or `null`.

## Ranking and invitations

The game works out ranking points again from results every day, so setting them once does nothing lasting. Answer these events instead:

```csharp
Career.MinimumRankingPoints += team => team.Id == GlobalValues.TeamId ? 1500 : 0;
Career.AlwaysInvited += team => team.Id == GlobalValues.TeamId;
Career.RefreshRanking(); // After your answer changes
```

These are asked only for the player's own teams. When you stop answering, the game's own figures return.

## Overriding the game's decisions

These events are asked each time the game is about to decide something. Return the marked answer to override it, or the other to leave the game alone. Nothing is changed when you stop answering.

| Event | Return | Effect |
|---|---|---|
| `Matches.Outcome` | `Win` or `Lose` | Fixes a team's results: skipped, background and watched matches |
| `Negotiations.AlwaysAccepted` | `true` | The other side accepts this offer as it stands |
| `Negotiations.SponsorAlwaysSigns` | `true` | A sponsor signs whatever the club's rating |
| `People.NeverInjured` | `true` | Nobody in this team gets injured or ill |
| `People.MoraleHeld` | `true` | Morale in this team never drops |
| `People.NeverUnsettled` | `true` | Players in this team never ask for a transfer, playing time or a raise |
| `People.FullyScouted` | `true` | Every skill of every player is shown |
| `Shop.Free` | `true` | Everything in the shop is free |
| `DayAdvance.KeepSkipping` | `true` or `false` | Carries on past 7 days, or stops here. `null` leaves the game's limit |

```csharp
// The academy always wins, and one skip can last a month.
Matches.Outcome += team => team.Id == GlobalValues.DataTeam?.GetAcademyTeam()?.Id ? MatchOutcome.Win : MatchOutcome.Normal;
DayAdvance.KeepSkipping += days => days < 30 ? true : null;

// Clubs accept any bid of at least $50,000.
Negotiations.AlwaysAccepted += offer => offer.TransferPrice >= 50_000;
```

- Keep answers quick and don't change anything in them. Some are asked hundreds of times a day, and offers can be answered away from the main thread.
- If one of them throws, it is logged and the game decides as usual.
- `Matches.Outcome` is asked for every team in the world, not only the player's.
- When a sale is accepted at a price the buyer can't afford, the buyer's transfer budget is raised to that price.

## Setting off events

`Trigger` sends the game's own events straight away: `LegalCase()`, `MediaRevenue()`, `ScoutReport()`, `ScoutTip()`, `Invitation(team)` and `SponsorGoalsMet()`. The first four return `false` if the club can't have that event, for example a scout report without a scout. `Invitation` returns the tournament, or `null` if there is none left.
