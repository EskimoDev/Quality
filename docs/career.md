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
