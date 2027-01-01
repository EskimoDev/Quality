---
title: Events and saved data
nav_order: 5.5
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

GameEvents.TournamentFinished += tournament =>
{
    if (tournament.FinalList.Snapshot().Any(p => p.Place == 1 && p.TeamId == GlobalValues.TeamId)) Log.LogInfo("We won!");
};
```

| Event | When |
|---|---|
| `CareerOpened` | A career is open and ready, loaded or new. Not raised again after watching a match |
| `MatchStarting` | A match of your main team is about to be played: skipped, with the quick result, or watched. Not for a walkover |
| `MatchFinished` | A match has its final result, for any team |
| `Signed` | A contract starts at any club: a signing, renewal, loan, or return from one. `From` is null for someone without a team |
| `Left` | Someone leaves any club without a new one: the contract ran out, they were released, or they retired. `Reason` says which |
| `Retired` | A player retires, at any club or without one |
| `Injured` | Someone in your main team gets injured or ill. `PhysicalStatus.CurrentStatus` says which |
| `TournamentFinished` | A tournament is over, whoever played in it. The prizes are paid and the ranking is updated |

`signing.IsLoan` is true for a loan, and `signing.Contract` is the game's own record of the deal.

What they don't cover:

- **`Left`**: a move to another club or the return from a loan, which are `Signed`, and moves between the main team and the academy. `LoanReturnFailed` means a loan ended and the player's own club had no place for them.
- **`Retired`**: staff. A player who retires at a club also raises `Left`, and its `Reason` can be `ContractExpired` or `ReleasedByClub`.
- **`Injured`**: the academy, other clubs, recovery and vacations. The game injures nobody while the main team is playing a tournament.
- **`TournamentFinished`**: qualifiers. `FinalList` only has the places that win a prize.

The hooks for these four and for `MatchStarting` are attached when a mod listens. Events wait while a scene is loading. When a different career opens, queued events from the old career are dropped. `TournamentFinished` is only raised when the tournament first enters the finished state.

To act before or after each day, use [`DayAdvance`](prompts). That also covers a new month, a new season and the ranking, which the game works out several times a day:

```csharp
DayAdvance.After("my.mod.id", () =>
{
    if (GlobalValues.CurrentDate.Day == 1) Log.LogInfo("A new month.");
});
```

Events arrive on the next frame, on the main thread, when the game has finished with them. It is safe to change things then. Any events your handler causes wait for the following frame. A day can finish many matches, so keep `MatchFinished` quick.

Two events run sooner. `GameEvents.MatchStarting` runs once per series in the open career, before the first map. Resuming a match doesn't raise it again. Restoring a save from before the match gives it a fresh start. Listen to this event to read who plays. Quality takes a foreign hook on the game's match functions for a mod that changes results and stops counting wins.

`GameEvents.ContractStarted` runs inside the signing, before a save in the same frame. Both can run on the day thread. Only update your own records there. `PreviousStart` and `PreviousOfferId` describe the old contract. On a loan return, `IsLoanReturn` is true and `From` can be empty. After subscribing to `Left` and `Retired`, check `GameEvents.CanTrackContracts` to see if the hooks for contracts, days and saving are in place.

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
- **The game's backups include it.** Going back to one brings your data back with it. While another program holds your file, the backup isn't restored and the player is told why.
- **It can't break a save.** The game writes the career first, and your data goes in a file of its own: `Mods/my.mod.id.json` in the career's folder.
- **Keep ids, not game objects.** The data is stored as JSON, so save `player.Id` rather than the player.
- **Make one per mod**, when your mod loads. Ids that differ only in capital letters count as the same id. `Value` throws in the main menu, because no career is open there.

If you rename or remove a property later, old careers still load. Missing values keep their defaults. If a file can't be read at all, the player gets a message, the data starts empty and the old file is kept with `.unreadable` after its name.

Check `GameEvents.IsCareerOpen` before reading `Saved.Value` from a menu. Set `Saved.SaveChanges = false` to leave the file alone even after reading it. This choice lasts until you change it again. The value in memory lasts until the career closes.

If your file has a version, use `Saved.ReadIf(json => json.GetProperty("Format").GetInt32() == 1)` before touching `Value`. It checks the file before reading your fields. A missing file gives you a new value. A rejected or unreadable file gives you `null`. In that case leave `Value` alone. Once loaded, the value in memory is returned without another check.

## Do something on a later day

```csharp
// When your mod loads:
Later.Register("my.mod.id", "review", playerId => Log.LogInfo($"Review player {playerId}"));

// On the main thread while a career is open, once the player asks:
var id = Later.In("my.mod.id", 7, "review", player.Id);
// Or choose a future System.DateTime with Later.On("my.mod.id", date, "review", player.Id).
var waiting = Later.Pending("my.mod.id");
Later.Cancel("my.mod.id", id);
```

The name belongs to your mod. Data is optional text. Asking again with the same name and data gives back the waiting call's id and keeps its date. Pass `allowDuplicate: true` to make another call.

Calls run after the game works out the new day, also during a skip. If the date was passed over, the call runs on the first day played after it. Each call is taken out before the handler runs. A handler that fails is logged.

Each career saves its own waiting calls. Calls without a handler are kept for 60 in-game days from the first day the library finds the handler missing, then dropped if the handler is still gone.

## Add a line to Key events on Home

```csharp
KeyEvents.Add("The scouting review is ready.", Tone.Good, days: 3);
```

Call this on the main thread in an open career. Use `Tone.Normal`, `Tone.Good` or `Tone.Bad`. Today counts as the first day. The game takes the line down when its days run out. Lines are kept only in the open scene and are gone when the career reloads.
