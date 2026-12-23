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
- `ClutchesPlayed` and `SniperKills` are 0 in past years that were read by version 0.11.3 or older. If they are 0 for everyone, leave them out.
- `Ratings.InLastDays(7)` has what everyone did in the matches of today and the seven days before it, by player id. It is `null` while they are still being read, a little in every frame. Say so on your panel. Home and a [page of your own](#a-page-of-your-own) are drawn again once they are there.
- `Ratings.OnGamePages` puts these ratings on the game's own pages and in its MVP picks. The averages the game saves stay as they are.
- Squad uses the same year as the Home panel. All cards share the tournament list and each player's total is worked out once. A new day, match, signing, change to watched maps or change of career clears the totals.

`TeamStats.InTournaments(teamId, from, to)` has a team's tournaments, playoffs, titles, and wins on each map. Like the game's own tournament statistics, this and the ratings above leave out qualifiers.

## Past seasons

```csharp
foreach (var season in Seasons.Of(player.Id)) // Newest first
    Log.LogInfo($"{season.Year}: {season.All.Rating:0.00} in {season.All.Maps} maps, {season.Big.Maps} of them in big tournaments");
```

- `season.All` and `season.Big` are `PlayerStats`. Big tournaments are tier 1 and Majors, as in `Seasons.IsBig(tournament)`. `season.Teams` has the ids of the teams they played for.
- `Seasons.Of(player.Id, year)` gives one season, or `null` if they played no tournament that year or it hasn't been read yet.
- `Seasons.In(year)` has the seasons of everyone who played that year, by player id, to compare someone with. It is empty until that year has been read.
- Past years are read from disk one at a time, a little in every frame, after something first asks for them. Until `Seasons.AllRead` is true, `Seasons.Years` and the lists can be missing some, so ask again later. The summaries are kept with the career, so this happens once.
- `Seasons.IsReading` is true while something you asked for is still on its way. Check it after getting your numbers and say so on your page. A [page of your own](#a-page-of-your-own) is drawn again each time another year is there.

## Maps, sides and clutches

```csharp
if (InDepth.Of(wholeCareer: false).TryGetValue(player.Id, out var depth))
    foreach (var (map, stats) in depth.Maps)
        panel.Note($"{map}: {stats.Rating:0.00}, {depth.Rounds(Side.T, map).Share:P0} of attack rounds won");
if (InDepth.IsReading) panel.Note("Still reading.");
```

- `InDepth.Of` has everyone's `PlayerDepth` for this year or the whole career, by player id, as far as it has been read. Use it on a [page of your own](#a-page-of-your-own): it only reads while the page that asked is open, and draws the page again when a year is complete.
- `Pistols`, `Rounds(side)`, `OpeningDuels(side)` and `Clutches(opponents)` are a `Tally`: how often it was played and won. `Share` is `null` if it never was.
- `InDepth.ReadBackTo` is the first day that has been read. Nothing is kept after the career is closed.

## Accolades

```csharp
foreach (var honour in Honours.Of(player.Id))
    panel.Row(new Cell[] { Cell.Honour(honour), $"{honour.Kind} {honour.Tournament}", $"{honour.Year}" });
```

- They come in this order, newest first within each: `Top20`, `Mvp`, `Major`, `Tier1`, `Tier2` and `Tier2Second`. An MVP award in a tournament they also won counts as both.
- The game keeps them in memory, so no past year has to be read. A top 20 place is left out until its email is there.
- `Cell.Honour` is the game's badge for a top 20 place or an MVP award, and the tournament's logo for a title.
- `honour.Tier` is how big the tournament was, also for an MVP award.
- `Honours.OfTeam(team.Id)` has what a team has won, from `Major` on. In a career begun on an old version of the game, older wins can be missing.
- `Honours.Top20(year)` has the places and player ids of a yearly top 20, and `Honours.Top20Years` the years that have one. Both leave out places whose email isn't there yet.
- `Honours.Placings(player.Id, year)` has the Majors, tier 1 and tier 2 tournaments their team finished first to fourth in. Fourth places of past years are read as for `Seasons`, so they can come later.
- `Honours.Everyone()` has the ids of all players who may have won something. In a long career that can be a thousand, so go through them over a few frames.

## World ranking

| | |
|---|---|
| `Rankings.History(team)` | Points and place at the end of each of the last twelve months, oldest first. The last one is now |
| `Rankings.LongHistory(team)` | The same, as far back as the career goes. Months from more than a year ago are put together from tournament entries, so they are less exact and `IsExact` is false. Past years are read as for `Seasons` |
| `Rankings.LineUps(team)` | The ids of the five who played most in the last tournament the team finished in each month, by the first day of that month. Months without one are left out. Past years are read as for `Seasons` |
| `Rankings.Preview(match, team)` | Points and place after a win and after a loss, or `null` for a match that doesn't count, such as a scrim. The game shows the same estimate after a match |

The game makes up the months before a career's first day, `GlobalValues.StartGameDate`. Leave them out if you show a whole career.

`TeamButtons.Add` puts a small button beside the game's ERS graph, on every team's page and on Statistics:

```csharp
TeamButtons.Add(Id, "My page", team => Board.Open(team), () => enabled.Value);
```

With `onSquad: true` at the end, the button is also beside Details on Squad. Call `TeamButtons.Refresh()` after an option behind it changes.

## Panels on Home and before a match

```csharp
HomePanels.Add(Id, "Free agents", HomeColumn.Middle, () => enabled.Value, panel =>
{
    panel.Table(new("", 44f), new("Player"), new("Rating", 80f, Right: true));
    foreach (var (player, stats) in found)
        panel.Row(new Cell[] { Cell.Player(player.Id), player.Nick, Cell.Rating(stats.Rating) }, onClick: () => GamePages.OpenPlayer(player));
});
```

- A panel can also have `Numbers`, `Bars`, a `Graph`, a `Note`, a `Button` and a `Space`, and a [`SortedTable`](menu#a-table-the-player-can-sort) or a [`BarChart`](menu#graphs-and-bar-charts). [Pages of the options menu](menu#tables-and-bars) can hold panels too.
- A cell is a text, `Cell.Player(id)`, `Cell.Team(id)`, `Cell.Flag(country)`, `Cell.TournamentLogo(logoKey)`, `Cell.Honour(honour)` or `Cell.Rating(value)`. `new Cell("+12", Tone.Good)` gives a text a colour. Leave one column without a width, and it gets the space that is left.
- Panels are drawn for each new day, match and signing. Call `HomePanels.Refresh()` when something else changes yours, such as an option.
- If a panel can change without you noticing, such as after an answer in Talk, pass a function after `draw` that returns a number for what it shows. It is asked each time Home opens. While Home stays open, it is also asked at the end of each day and after a change of a budget or your squads. Another number draws the panels again.
- `HomePanels.AddRankingTab` adds a tab beside the game's own ranking on Home. Your panel takes the whole place of the ranking while the tab is open. `draw` also gets the height that is left over, for a graph that uses all the room.
- `MatchPanels.Add` puts a panel between the two logos in the window before a match. There is room for about five rows. For more, add a `Button` that opens a [window](menu#a-window-of-your-own).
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

`TopPlayerEmails.AddButton` puts a button below the medal in the game's emails about the yearly top 20:

```csharp
TopPlayerEmails.AddButton(Id, "My list", year => OpenYear(year), () => enabled.Value);
```

Call `TopPlayerEmails.Refresh()` after an option behind it changes. `TopPlayerEmails.ShowRating` shows the rating and damage per round there instead of points and match MVPs. Quality sets it from its Mail page.

`TransferNews.Days` is how many days of other clubs' transfers go in one email: 1 as in the game, 7 for once a week, 0 for none. Quality sets it from its Mail page.

## A page of your own

```csharp
static ModPage Board = null!;

// In Load:
Board = ModPages.Add(Id, "scouting-board", page => page.Player == null ? "Scouting board" : page.Player.Nick, (page, panel) =>
{
    if (page.Player is { } player) panel.Numbers((Cell.Rating(Seasons.Of(player.Id, Seasons.ThisYear)?.All.Rating ?? 0), "rating this year"));
    else panel.Note("Pick a player on Home.");
}, button: "Scouting board", after: "scouting", isShown: () => enabled.Value);

Board.Open();        // As a click on its button does
Board.Open(player);  // For one player, who is then page.Player
Board.Open(team);    // For one team, which is then page.Team
```

- The page has the game's title and back button, and scrolls by itself. Fill it like a panel, or with [the game's own parts](native).
- `button` adds a button to the page list on the left, below the page named in `after`. The names are in `GamePages.Names`. Leave `button` out for a page you only open from somewhere else, such as a row on Home.
- `icon` is the name of a white PNG inside your DLL. In your `.csproj`: `<EmbeddedResource Include="icon.png" LogicalName="icon.png" />`.
- It is drawn when it opens, and again after each day, match and signing, and when another past year has been read. Call `Board.Refresh()` when something else changes it.
- Call `ModPages.Refresh()` after an option behind `isShown` changes, so the button comes or goes.
- [`Profile`, `Trophies`, `Tabs`, `Results`, `Dropdown` and `Card`](menu#parts-for-a-page) are made for pages like this.

`PlayerTabs.Add` puts a button beside Statistic on every player's page, for a page about that player:

```csharp
PlayerTabs.Add(Id, "Scouting", player => Board.Open(player), () => enabled.Value);
```

Call `PlayerTabs.Refresh()` after an option behind it changes.
