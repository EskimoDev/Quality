---
title: Ratings, rankings and panels
nav_order: 4.3
---

# Ratings, rankings and panels

The first half of this page is about numbers: [ratings](#player-ratings), [any period and kind of tournament](#players-and-teams-by-time-tier-and-lan), [past seasons](#past-seasons), [maps and sides](#maps-sides-and-clutches), [accolades](#accolades) and the [ranking](#world-ranking). The second half is about places to show them: [Home and the window before a match](#panels-on-home-and-before-a-match), [emails](#emails), [a page of your own](#a-page-of-your-own) and [the game's Statistics pages](#in-place-of-a-part-of-the-games-pages).

| You want numbers for | Use |
|---|---|
| Any period, by tier and LAN, for players or teams | [`Statistics.In`](#players-and-teams-by-time-tier-and-lan) |
| Tournaments you pick with a condition of your own | [`Ratings.InTournaments`](#player-ratings) |
| The last few days | [`Ratings.InLastDays`](#player-ratings) |
| Whole years, also for a small panel on Home | [`Seasons`](#past-seasons) |
| A player on each map and side | [`InDepth`](#maps-sides-and-clutches) |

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
- `Ratings.InLastDays(7)` has what everyone did in the matches of today and the seven days before it, by player id. It is `null` while they are still being read, a little in every frame. Say so on your panel. Home and a [page of your own](#a-page-of-your-own) are drawn again once they are there.
- `Ratings.OnGamePages` puts these ratings on the game's own pages and in its MVP picks. The averages the game saves stay as they are. The titles there then say EMTV instead of IR or Impact Rating. Quality sets it from its Ratings page, so [leave it alone](stable#only-there-for-quality).
- Squad uses the same year as the Home panel. All cards share the tournament list and each player's total is worked out once. A new day, match, signing, change to watched maps or change of career clears the totals.

`TeamStats.InTournaments(teamId, from, to)` has a team's tournaments, playoffs, titles, and wins on each map. Like the game's own tournament statistics, this and the ratings above leave out qualifiers.

## Players and teams by time, tier and LAN

`Statistics` answers a question such as "who was best in big LAN tournaments in the last six months?". It is made for a page with filters. Quality's own Statistics page uses it.

```csharp
var today = new DateTime(GlobalValues.CurrentDate.Ticks);
var question = new StatsQuestion(today.AddMonths(-6), today) { Tiers = EventTiers.Big, Place = EventPlace.Lan };

var answer = Statistics.In(question);
if (Statistics.IsReading) panel.Note("Older tournaments are still being added up.");

panel.Table(new("", 44f), new("Player"), new("Maps", 80f, Right: true), new("Rating", 80f, Right: true));
foreach (var (id, line) in answer.Players.Where(p => p.Value.Stats.Maps >= 10).OrderByDescending(p => p.Value.Stats.Rating).Take(10))
    panel.Row(new Cell[] { Cell.Player(id), DataPlayers.Get(id)?.Nick ?? "", $"{line.Stats.Maps}", Cell.Rating(line.Stats.Rating) });

foreach (var played in Statistics.EventsOf(player.Id, question)) // One player's tournaments, newest first
    panel.Note($"{played.Name}: {played.Line.Stats.Rating:0.00}");
```

- **The question:** without `Tiers` every tier counts, and without `Place` LAN and online both do. `Big` is Majors and tier 1. Add tiers up for others, such as `EventTiers.Tier1 | EventTiers.Tier2`.
- **A tournament counts whole.** It is in the answer if it ended in the period, or was being played at the end of it. For single days, use `Ratings.InLastDays`. Qualifiers and scrims are never in it.
- **The answer** has `Players` and `Teams` by id, and how many `Events` and `Maps` were counted.
- **`PlayerLine`** has the player's `Stats`, which are `PlayerStats`, and `MapsWon`, `Headshots`, `MapMvps`, `Events` and `TeamId`, the last team they played for. `MapWinShare` and `HeadshotShare` go from 0 to 1. Add lines up with `+`, the older one first.
- **`TeamLine`** has `Events` and `Titles`. `Maps` is a [`Tally`](#maps-sides-and-clutches) of maps played and won, and `ByMap` has one for each map. `Attack`, `Defence` and `Pistols` are the same for rounds. `Players` is everything its players did, so its `Rating` is their average.
- **`PlayerEvent`** also has the tier, the end, `IsLan`, `IsMvp` and `Place`, which is 0 while it isn't known.
- **Ask for enough maps**, as the example does. After one good map, a player would be on top.
- **Past years are read once**, a little in every frame, and then [kept next to the save](how-it-works#speed). Opening a year that isn't kept yet holds the game up for about half a second. Your questions aren't read during a skip. Check `Statistics.IsReading` after you asked, not before.
- **Your page is drawn again** when there is more, if it is a [page of your own](#a-page-of-your-own) or [a part of a game page](#in-place-of-a-part-of-the-games-pages). A panel on Home isn't, so use `Seasons` there.
- `Statistics.FirstYear` is the first year a filter can offer, and `Statistics.TierOf(tournament.Tier)` turns the game's tier into one of these.
- If the tournaments can't be read, it throws until a career is opened again.

To build the filters, see [Filters on one line](menu#filters-on-one-line). For the list, see [Long tables](menu#long-tables).

## Past seasons

```csharp
foreach (var season in Seasons.Of(player.Id)) // Newest first
    Log.LogInfo($"{season.Year}: {season.All.Rating:0.00} in {season.All.Maps} maps, {season.Big.Maps} of them in big tournaments");
```

- `season.All` and `season.Big` are `PlayerStats`. Big tournaments are tier 1 and Majors, as in `Seasons.IsBig(tournament)`. `season.Teams` has the ids of the teams they played for.
- `Seasons.Of(player.Id, year)` gives one season, or `null` if they played no tournament that year or it hasn't been read yet.
- `Seasons.In(year)` has the seasons of everyone who played that year, by player id, to compare someone with. It is empty until that year has been read.
- `Seasons.Revision(year)` lets you cache comparisons for a finished year. It changes when the totals are replaced and returns `null` until the year has been read or while it is the current year.
- Past years are read from disk one at a time, a little in every frame, after something first asks for them. Until `Seasons.AllRead` is true, `Seasons.Years` and the lists can be missing some, so ask again later. The summaries are kept with the career, so this happens once.
- `Seasons.KnownTournamentName(tournamentId, teamId)` gives the name of an old tournament without opening its year. It is empty if the name isn't known.
- `Seasons.IsReading` is true while something you asked for is still on its way. Check it after getting your numbers and say so on your page. A [page of your own](#a-page-of-your-own) is drawn again each time another year is there.
- `Seasons.PrizeMoneyOf(player.Id)` gives a player's prize shares since the career began. `Years` gives exact dollar amounts by tournament end year, and `Total` adds them up. A null amount means coverage is missing or incomplete. `IsReading` says whether more prize data is on its way. Add `DataPlayer.CareerEarnings` to a complete total if you want to include the game's starting figure.

## Maps, sides and clutches

```csharp
if (InDepth.Of(wholeCareer: false).TryGetValue(player.Id, out var depth))
    foreach (var (map, stats) in depth.Maps)
        panel.Note($"{map}: {stats.Rating:0.00}, {depth.Rounds(Side.T, map).Share:P0} of attack rounds won");
if (InDepth.IsReading) panel.Note("Still reading.");
```

- `InDepth.Of` has everyone's `PlayerDepth` for this year or the whole career, by player id, as far as it has been read. Use it on a [page of your own](#a-page-of-your-own): it only reads while such a page or [your part of a game page](#in-place-of-a-part-of-the-games-pages) is open, and draws the page again when a year is complete.
- `Pistols`, `Rounds(side)`, `OpeningDuels(side)` and `Clutches(opponents)` are a `Tally`: how often it was played and won. `Share` is `null` if it never was.
- `InDepth.ReadBackTo` is the first day that has been read. Nothing is kept after the career is closed.

## Accolades

```csharp
foreach (var honour in Honours.Of(player.Id))
    panel.Row(new Cell[] { Cell.Honour(honour), $"{honour.Kind} {honour.Tournament}", $"{honour.Year}" });
```

- They come in this order, newest first within each: `Top20`, `Mvp`, `Major`, `Tier1`, `Tier2` and `Tier2Second`. An MVP award in a tournament they also won counts as both.
- The game keeps them in memory, so no past year has to be read. A top 20 place is left out until its email is there.
- `Cell.Honour` is the game's badge for a top 20 place or an MVP award, and the tournament's logo for a title. From the fourth place on, the medal gets the place on it, a frame after it is drawn.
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
TeamButtons.Add(Id, "My page", team => Board.Open(team), () => enabled.Value, onSquad: true);
```

Your action gets the team on screen. With `onSquad: true` the button is also beside Details on Squad, for your own team and others. Leave it out to have the button only beside the graph. Keep the caption short. Call `TeamButtons.Refresh()` after an option behind it changes.

Quality's New Statistics page has no ERS graph. The button is only on Statistics if the player turned that page off.

## Panels on Home and before a match

```csharp
HomePanels.Add(Id, "Free agents", HomeColumn.Middle, () => enabled.Value, panel =>
{
    panel.Table(new("", 44f), new("Player"), new("Rating", 80f, Right: true));
    foreach (var (player, stats) in found)
        panel.Row(new Cell[] { Cell.Player(player.Id), player.Nick, Cell.Rating(stats.Rating) }, onClick: () => GamePages.OpenPlayer(player));
});
```

![Home with Quality's panels Squad Ratings and Top Players, and the ranking graph](assets/home-arranged.png)

- [Tables and bars](menu#tables-and-bars) explains everything a panel can hold, with columns and cells. A panel on Home is 480 wide, so use at most five narrow columns. `Timeline`, `Profile`, `Photos`, `Results` and `Card` are too wide.
- Use a panel for something the player wants to see every day. Put the rest on a [page of your own](#a-page-of-your-own) and open it with a `Button`.
- Let the player turn it off. `isShown` is the fourth argument.
- Panels are drawn for each new day, match and signing. Call `HomePanels.Refresh()` when something else changes yours, such as an option.
- If a panel can change without you noticing, such as after an answer in Talk, pass a function after `draw` that returns a number for what it shows. It is asked each time Home opens. While Home stays open, it is also asked at the end of each day and after a change of a budget or your squads. Another number draws the panels again.
- `MatchPanels.Add` puts a panel between the two logos in the window before a match. There is room for about five rows. For more, add a `Button` that opens a [window](menu#a-window-of-your-own).
- While the window shows the odds there is less room, and `MatchPanels.ShowsOdds` is true. The panels are drawn again each time the odds are shown or hidden, so `isShown` and `draw` can run more than once for a window.
- Panels with a lower `order` come first.
- If a panel throws, the error is logged and the others are still drawn.

### Sizes on a Home that players arrange

With **Arrange Home yourself**, every panel has a fixed place in one of three sizes. Give your panel an id and the sizes it can have, and it fits itself to its place:

```csharp
HomePanels.Add(Id, "agents", "Free agents", HomeColumn.Middle, new[] { HomeSize.Small, HomeSize.Medium }, () => enabled.Value, (panel, size) =>
{
    panel.Table(new("", 44f), new(""), new("", 80f, Right: true));
    foreach (var (player, stats) in found.Take(size == HomeSize.Small ? 3 : 8))
        panel.Row(new Cell[] { Cell.Player(player.Id), player.Nick, Cell.Rating(stats.Rating) }, onClick: () => GamePages.OpenPlayer(player));
});
```

| Size | Room for the content | Rows without titles |
|---|---|---|
| `Small` | 125 | 3 |
| `Medium` | 325 | 8 |
| `Large` | 725 | 18 |

- The content must not be higher than `HomePanels.Room(size)`. A row is 40 high, the titles of a table 26 and `Numbers` 66. For a longer list, [`ScrollingTable`](menu#parts-beside-each-other) scrolls inside that room.
- `size` is null where Home isn't arranged. Then there is no limit.
- The id is saved in the player's layout, so never change it.
- On an arranged Home the layout says which panels are there, and `isShown` isn't asked. Draw a note if there is nothing to show.
- A panel added without sizes can be Medium or Large, and scrolls if it is higher.
- `HomePanels.Arrange` turns the whole thing on, and `HomePanels.Edit` opens the edit mode. Quality calls both, and only one mod can arrange Home. They [may still change](stable#only-there-for-quality).
- `HomePanels.AddResults(Id, () => results)` puts matches the game doesn't know, each a `HomeResult`, among its recent results. It is asked whenever Home opens, so keep the list ready and only give the last days.
- In the edit mode a panel that isn't on Home is a small picture, drawn in its smallest size. So `draw` can run for a panel the player doesn't have on Home. It must not change anything.

```csharp
MatchPanels.Add(Id, () => enabled.Value, (match, panel) => panel.Note($"{match.Team1.Name} against {match.Team2.Name}"));
```

![The window before a match, with a small table and a button between the logos](assets/match-preview.png)

## Emails

```csharp
Emails.Send("Training camp", $"{Emails.Link(player)} is back from the camp.");
Emails.Delete(email => email.IsRead && email.Subject == "Training camp");
```

An email you send never holds up the day, and stays readable without your mod. `Emails.Delete` leaves out emails that still wait for an answer, and returns how many it deleted. `Emails.Link` makes a name the player can click, for a person or a team.

To answer the game's own emails, see [Prompts and days](prompts#emails). For short news, a [message on screen](menu#messages-on-screen) is less in the way.

### A card in an email

`EmailCards` puts a panel of your own below the letter:

```csharp
// When your mod loads:
EmailCards.Register(Id, "camp", (panel, card) => panel.Numbers((card.Data, "days at the camp")));

// Later:
EmailCards.Send(Id, "camp", "12", "Training camp", $"{Emails.Link(player)} is back from the camp.");
```

- The text after the name is your card's data. It is kept with the career until the email is gone. Use JSON for more than one value, and keep it small.
- The name is saved with each email, so never change it.
- Without your mod, or if your drawing fails, only the letter shows. So write one that says enough.
- `card.Frame` is the colour of the line around the card. Call `EmailCards.Refresh()` after an option behind it changes. If you draw nothing, there is no card.
- `EmailCards.Attach` puts a card in an email that is already there, such as one of the game's. Set `card.HidesLetter` while you draw to show the card in place of the letter. `NativeUi.Sender` draws the sender's picture.
- `EmailCards.RegisterFor` shows a card in every email that fits a check of yours, such as some of the game's. It goes between the letter and what the game has below it, and nothing is saved.
- `EmailCards.RegisterQuestion(Id, "camp", card => IsOpen(card.Data))` says which of these emails still need an answer. They are under **To answer** on Quality's Mail page, count beside Mail, have the ribbon on the game's page and show as a bubble left of the date until they are read. They don't hold up the day. To stop a skip, use [`DayAdvance.Before`](prompts). Call `EmailCards.Refresh()` after an answer, or `EmailCards.QueueRefresh()` from a hook in the middle of something the game does, on any thread.
- `Emails.Open(email)` opens an email on the Mail page, the game's or Quality's.

### The group of an email

Quality's Mail page sorts emails into groups. `MailPage.GroupOf(email)` says which one an email is in. If your emails have a card, `MailPage.RegisterCard(Id, "camp", data => MailGroup.MyTeam)` chooses the group for that kind of card. This counts for plain letters while `MailPage.TrackKinds` is on, which Quality sets. `new MailPage()` has all emails by day and month, and only reads them.

### Emails about the yearly top 20

`TopPlayerEmails.AddButton` puts a button in the game's emails about the yearly top 20. It is below the medal on the game's card, and at the bottom of Quality's larger one:

```csharp
TopPlayerEmails.AddButton(Id, "My list", year => OpenYear(year), () => enabled.Value);
```

Your action gets the year the email is about. Call `TopPlayerEmails.Refresh()` after an option behind it changes.

`TopPlayerEmails.Draw`, `TopPlayerEmails.ShowRating` and `TransferNews.Days` belong to Quality's Mail page, so [leave them alone](stable#only-there-for-quality).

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

![A page made with Numbers, Tabs, Graph, Note and Buttons](assets/ranking-history.png)

- The page has the game's title and back button, and scrolls by itself. Fill it like [any panel](menu#tables-and-bars), or with [the game's own parts](native).
- Use a page when there is a lot to show or the player comes back to it. For something they look at once, a [window](elements#which-window) is enough.
- `Open` does nothing in the main menu, because these pages are only there in a career.
- `button` adds a button to the page list on the left, below the page named in `after`. The names are in `GamePages.Names`. Leave `button` out for a page you only open from somewhere else, such as a row on Home.
- `icon` is the name of a white PNG inside your DLL. In your `.csproj`: `<EmbeddedResource Include="icon.png" LogicalName="icon.png" />`.
- It is drawn when it opens, and again after each day, match and signing, and when another past year has been read. Call `Board.Refresh()` when something else changes it.
- Call `ModPages.Refresh()` after an option behind `isShown` changes, so the button comes or goes.
- For a page laid out like the game's own, set `Board.Canvas = new Vector2(1617, 980)`. It then starts in the top left corner without a margin and doesn't scroll. In a smaller window everything gets smaller.
- A page without a button leaves nothing lit on the left. If it belongs to a page of yours that has one, set `Details.Under = Board`. The button of `Board` then stays lit, and a click on it still opens `Board`.
- For something that takes long, such as counting a thousand players, set `Board.Work`. It runs once a frame while the page is open. Stop after a few milliseconds, and return `true` if there is more. Call `Board.Refresh()` when the result is there.
- [`Profile`, `Trophies`, `Tabs`, `Results`, `Dropdown` and `Card`](menu#parts-for-a-page) are made for pages like this.

`PlayerTabs.Add` puts a button beside Statistics on every player's page, for a page about that player:

```csharp
PlayerTabs.Add(Id, "Scouting", player => Board.Open(player), () => enabled.Value);
```

Call `PlayerTabs.Refresh()` after an option behind it changes.

## In place of a part of the game's pages

`GameParts.Fill` puts your panel on the game's Statistics, Training, Squad, Transfers, Scouting, Tournaments or Sponsors page, or on a player's Statistics, Attributes or Contract tab. Other places for a panel include the following.

- For something new, make a [page of your own](#a-page-of-your-own).
- For one more tab on a player's page, use `PlayerTabs.Add`.
- For Home or the window before a match, use [`HomePanels` or `MatchPanels`](#panels-on-home-and-before-a-match).

```csharp
GameParts.Fill(Id, GamePart.PlayerStatistics, () => enabled.Value, (part, panel) =>
{
    var stats = Seasons.Of(part.Player!.Id, Seasons.ThisYear)?.All ?? default;
    part.ShowOverview(stats);
    panel.Space(290f).Numbers((Cell.Rating(stats.Rating), "rating this year")); // Below the dial
});
```

![The Statistics tab of a player, with the game's dial and Quality's filters, bars and table](assets/player-statistics.png)

- `GamePart.Statistics` is the whole Statistics page, and scrolls like a page of your own. `GamePart.PlayerStatistics` is the Statistics tab of a player's page. It is 913 by 945 and doesn't scroll, so use [`Scroll`](menu#parts-beside-each-other) for a long list. The player is `part.Player`.
- `GamePart.Training` is the whole Training page, 1617 by 980 from the top left corner, without a margin. It doesn't scroll, and gets smaller if the window has less room. `part.AskedFor` is set while it is drawn if the game has asked for another tab of its page since the last time, the trainer's job or `StaffRole.Analyst` for the maps.
- `GamePart.Squad` is the whole Squad page, of the same size as Training. The team is `part.Team`, which can be an academy or another club. See [In place of the Squad page](#in-place-of-the-squad-page).
- `GamePart.Transfers` is the whole Transfers page, the same size as Training. The game's window stays open behind yours. To start a bid, first check that the game's right-click menu allows it. Then call `OfferPages.Open(player)` with a `DataPlayer`. It opens the offer page if one is on, otherwise the game's window.
- `GamePart.Scouting` is the whole Scouting page, the same size as Training, for players and staff. `part.Visit` is set while it is drawn if another page has sent the player there for a role. `ScoutingPeople.Find` filters and sorts everyone without giving away what the scout can't see, and `ScoutingActions.For` has the moves of the game's page. Call `ScoutingPeople.Renew` when your page opens.
- `GamePart.Tournaments` is the whole Tournaments page, the same size as Training and drawn on every opening. The page of one tournament isn't part of it.
- `GamePart.Sponsors` is the whole Sponsors page with both of its tabs, the same size as Training and drawn on every opening. The game's shirt isn't part of the interface, so it stays on screen behind your page.
- `GamePart.PlayerAttributes` fills the empty space below History & Comparison. You have 913 by 233. The game's charts stay on screen. Use `part.Player` for the player on the page. QP Personality can take this space even when it has nothing to show for that player.
- `GamePart.PlayerContract` fills the empty space below Wage history on the Contract tab, 913 by 233. It works like `PlayerAttributes`.
- `GamePart.PlayerContractBeside` fills the empty space right of the Contract box on the same tab. It is 440 wide, from the top of the box's heading to the bottom of the box, and gets smaller if the window has less room. The game's tab stays visible. It is drawn every time the tab opens. `NativeUi.ContractBox` makes a box like the game's Contract box for it, with up to five rows.
- `GamePart.Finances` is a strip at the bottom of the Finances page, 1617 by 132. The game's page stays visible above it and gets a little smaller to make room, only while your part is shown. Call `GameParts.Refresh()` when that changes.
- Quality uses `Statistics`, `PlayerStatistics`, `Training`, `Squad`, `Transfers`, `Scouting` and `Tournaments` from the start. QP Contracts uses `Finances` while clubs owe you money. QP Personality uses `PlayerAttributes` and `PlayerContract`. QP Contracts uses `PlayerContractBeside`, which can show alongside `PlayerContract`. If several mods fill the same part, the first one that wants to be shown is, in the order they called `Fill`.
- Leave the game's Training, Squad, Transfers, Scouting and Tournaments pages alone during the tutorial with `() => enabled.Value && !GlobalValues.IsTutorial`.
- The page keeps its button on the left, its title and the back button. The game's own comes back if `isShown` says false or your code throws.
- `part.Height` is how high your panel can be. On Statistics that is what fits without scrolling.
- The game's round dial stays in the top left corner of the player's tab, 456 by 282. Leave that corner empty. `ShowOverview` shows your numbers in it: kills, deaths, damage, KAST and the rating. Call it each time you draw, or the game's own numbers come back. On Statistics it does nothing.
- It is drawn when the page or tab opens for the first time, for another player, and whenever a [page of your own](#a-page-of-your-own) would be drawn again. `Training`, `Squad`, `Transfers`, `Scouting`, `Tournaments`, `Sponsors` and `PlayerContractBeside` are drawn on every opening because their content can change on other pages. The other parts keep what was drawn until something changes. Call `part.Refresh()` to redraw just that part, and `GameParts.Refresh()` after an option behind `isShown` changes.
- For a long list, set `part.Work` while drawing. It runs once a frame while the part is on screen and days aren't being skipped. Do a little and return `true` for another turn or `false` to stop. Each redraw clears `Work` before calling your drawing code. If the work throws, the game's page comes back.
- `GamePages.OpenPlayerStatistics(player)` opens a player's page on that tab.
- In the System style your panel is drawn plain, like everywhere. The dial stays the game's own.

### In place of the Squad page

`SquadActions` does what the buttons on the game's Squad page do. The game's page is still there behind yours, and everything goes through it. So the player gets the game's questions and refusals, and other mods notice the move.

```csharp
foreach (var action in SquadActions.For(player))
{
    var button = NativeUi.Button(box, $"{action.Move}", action.Run);
    button.Enabled = action.WhyNot == null;
}
```

- `For` lists what can be done with a player from where they are now. It is empty for another club, and while Squad isn't open.
- `WhyNot` is the reason why something can't be done now, in the player's language, or `null`. The game has a few more reasons and tells the player those itself after `Run`. So `Run` can end with nothing done.
- `Swap(one, other)` lets a starter and someone on the bench change places. It doesn't ask, so ask the player first. It returns whether they did, and `WhyNoSwap` says beforehand why they can't.
- `TeamButtons.OnSquad(team)` has the buttons that mods put beside Details. Yours covers them, so show them on your page.
- Buttons from `PageButtons` with a place on `squad` stay in front of your page.

## Names in the menu on the left

```csharp
MenuSections.Name(Id, () => enabled.Value, ("squad", "Team"), ("scouting", "Market"));
```

![The menu on the left with five names above its groups](assets/menu-sections.png)

This puts a name above each group of buttons on the left of the game's pages.

**Most mods should leave it alone.** There is one set of names for the whole game, and the last mod that calls it wins. Quality names the groups itself, unless the player turned off **Names in the left menu** on its Look page. Use this only if your mod is about that menu. For a button of your own there, use `button` of [`ModPages.Add`](#a-page-of-your-own).

- Give one page of each group, by its name in `GamePages.Names`, and the name above it. A wrong page name throws at once. A group you leave out keeps its space without a name.
- You can't make new groups or move buttons to another one.
- The names are shown in capitals. They are looked up in your mod's [translations](translations), and a long one ends in "...".
- The buttons get a little lower to make room.
- Call `MenuSections.Refresh()` after an option behind it changes.
- It works in both styles.
