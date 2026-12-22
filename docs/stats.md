---
title: Ratings, rankings and panels
nav_order: 7.5
---

# Ratings, rankings and panels

## Player ratings

`PlayerStats` is what a player did on one map or over many. Add them up with `+`. `Rating` is 1.00 for an average player.

```csharp
var today = new DateTime(GlobalValues.CurrentDate.Ticks);
var year = new DateTime(today.Year, 1, 1);

// The best players in tier 1 tournaments and Majors this year.
var best = Ratings.InTournaments(year, today, t => t.Tier is TournamentType.Major or TournamentType.T1)
    .Where(p => p.Value.Maps >= 10)
    .OrderByDescending(p => p.Value.Rating);

PlayerStats one = Ratings.InTournaments(player, year, today); // Much quicker than asking for everyone
PlayerStats map = PlayerStats.Of(mapRecord);
```

- The rating weighs kills, deaths, damage, KAST, multi-kills, opening kills and clutches much like HLTV's 2.0 rating. HLTV doesn't publish its formula, so it is close but not the same.
- Skipped and watched maps are compared with their own averages, because the game plays them out differently.
- `Ratings.OnGamePages` puts these ratings on the game's own pages and in its MVP picks. The averages the game saves stay as they are.
- Squad uses the same year as the Home panel. All cards share the tournament list and each player's total is worked out once. A new day, match, signing, change to watched maps or change of career clears the totals.

`TeamStats.InTournaments(teamId, from, to)` has a team's tournaments, playoffs, titles, and wins on each map.

## World ranking

| | |
|---|---|
| `Rankings.History(team)` | Points and place at the end of each of the last twelve months, oldest first. The last one is now |
| `Rankings.Preview(match, team)` | Points and place after a win and after a loss, or `null` for a match that doesn't count, such as a scrim. The game shows the same estimate after a match |

## Panels on Home and before a match

```csharp
HomePanels.Add(Id, "Free agents", HomeColumn.Middle, () => enabled.Value, panel =>
{
    panel.Table(new("", 44f), new("Player"), new("Rating", 80f, Right: true));
    foreach (var (player, stats) in found)
        panel.Row(new Cell[] { Cell.Player(player.Id), player.Nick, Cell.Rating(stats.Rating) }, onClick: () => GamePages.OpenPlayer(player));
});
```

- A panel can also have `Numbers`, `Bars`, a `Graph`, a `Note` and a `Space`.
- A cell is a text, `Cell.Player(id)`, `Cell.Team(id)` or `Cell.Rating(value)`. `new Cell("+12", Tone.Good)` gives a text a colour. Leave one column without a width, and it gets the space that is left.
- Panels are drawn for each new day, match and signing. Call `HomePanels.Refresh()` when something else changes yours, such as an option.
- `MatchPanels.Add` puts a panel between the two logos in the window before a match. There is room for about five rows.
- Panels with a lower `order` come first.
- If a panel throws, the error is logged and the others are still drawn.

```csharp
MatchPanels.Add(Id, () => enabled.Value, (match, panel) => panel.Note($"{match.Team1.Name} against {match.Team2.Name}"));
```

## Emails

```csharp
Emails.Send("Training camp", $"{Emails.Link(player)} is back from the camp.");
Emails.Delete(email => email.IsRead && email.Subject == "Training camp");
```

An email you send never holds up the day, and stays readable without your mod. `Emails.Delete` leaves out emails that still wait for an answer.

`TransferNews.Days` is how many days of other clubs' transfers go in one email: 1 as in the game, 7 for once a week, 0 for none. Quality sets it from its Mail page.
