---
title: Events and saved data
nav_order: 7
---

# Events and saved data

## Know what happened

```csharp
GameEvents.CareerOpened += () => Log.LogInfo("A career is ready.");

GameEvents.MatchFinished += match =>
{
    if (match.Team1Id == GlobalValues.TeamId || match.Team2Id == GlobalValues.TeamId) Log.LogInfo("We played.");
};

GameEvents.Signed += signing =>
{
    if (!signing.IsRenewal) Log.LogInfo($"{signing.Person.Id} joined {signing.To?.Name}");
};
```

| Event | When |
|---|---|
| `CareerOpened` | A career is open and ready, loaded or new. Not raised again after watching a match |
| `MatchFinished` | A match has its final result, for any team |
| `Signed` | A contract starts at any club: a signing, renewal, loan, or return from one. `From` is null for someone without a team |

`signing.IsLoan` is true for a loan, and `signing.Contract` is the game's own record of the deal.

To act before or after each day, use [`DayAdvance`](prompts).

Events arrive on the next frame, on the main thread, when the game has finished with them. It is safe to change things then. Any events your handler causes wait for the following frame. A day can finish many matches, so keep `MatchFinished` quick.

## Keep data with each career

```csharp
public class Notes
{
    public int Wins { get; set; }
    public Dictionary<string, int> GoalsByPlayer { get; set; } = new();
}

static readonly CareerData<Notes> Saved = new("my.mod.id");

// Anywhere while a career is open:
Saved.Value.Wins++;
```

- **Each career has its own.** A career without any starts with a new `Notes`.
- **It is written when the game saves**, next to that save. Quit without saving and your changes are gone too, just like the career's.
- **The game's backups include it.** Going back to one brings your data back with it.
- **It can't break a save.** The game writes the career first, and your data goes in a file of its own: `Mods/my.mod.id.json` in the career's folder.
- **Keep ids, not game objects.** The data is stored as JSON, so save `player.Id` rather than the player.
- **Make one per mod**, when your mod loads. Ids that differ only in capital letters count as the same id. `Value` throws in the main menu, because no career is open there.

If you rename or remove a property later, old careers still load. Missing values keep their defaults.
