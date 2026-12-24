---
title: What stays stable
nav_order: 8.5
---

# What stays stable

Which parts of QualityLib your mod can rely on, and which can still change.

## The promise

| Version change | What it means for your mod |
|---|---|
| Last number, 0.11.3 to 0.11.4 | Fixes and additions. A mod you already built keeps working, unless it uses something that is [only there for Quality](#only-there-for-quality) |
| Middle number, 0.11 to 0.12 | The same for everything [stable](#stable). Anything that [may still change](#may-still-change) can be different or gone |
| First number, 0 to 1 | Old names can be removed, but only ones that were already marked as old in an earlier middle number |

- **When something stable is renamed**, the old name stays and does the same as the new one. Your mod keeps working, and the next time you build it a warning tells you the new name.
- **When something stable gets an extra argument**, the old form stays too, so you don't have to rebuild. `Panel.Graph` still has its form from 0.11.2 this way.
- **Lists of choices can grow**, such as `OfferKind` or `MenuStyle`. Leave a value you don't know alone. The existing ones keep their meaning.
- **Things only move up on this page**, from "may still change" to "stable".

`Plugin.ThisOrNewer` accepts every newer version, also one with a new first or middle number. If you use something that may still change, test your mod again when the middle number goes up.

Not covered: the game's own types, such as `DataTeam`, what a game update breaks, and how things look. [The test tools](test-tools) need the QualityLib of the same version.

## Stable

**Start**
- `Plugin`: `Id`, `Version` and `ThisOrNewer`
- `GameCheck`: everything
- `GameLists.Snapshot`

**[Menu, windows and messages](menu)**
- `ModMenu`: everything
- `MenuPage` rows: `Header`, `Note`, `Line`, `Choice`, `EnumChoice`, `Toggle`, `Slider`, `Text`, `Key`, `Button` and `OnlyIf`
- `MenuPage`, the rest: `SubPage`, `Group`, `Clear`, `Resets`, `Status`, `OnChanged` and `OnClosed`
- `Messages.Show`, `Hotkeys.Register` and `ScreenButtons.Add`
- `GamePages`: `Names`, `IsOpen`, `Open`, `OpenPlayer`, `OpenStaff`, `OpenTeam` and `OpenTournament`
- `Look.Style` and `MenuStyle`, for reading which style is on

**[Prompts and days](prompts)**
- `Chats`, `ChatQuestion` and `ChatReply`: everything
- `Emails` and `EmailReply`: everything
- `Offers`, `PendingOffer`, `OfferKind` and `OfferReply`: everything
- `Invitations`, `Invitation` and `InviteReply`: everything except `BothTeamsMayEnter`
- `Money`: everything except `NameOf`
- `SponsorGoals`: everything
- `OnlyIf`: making one, and `Decide`
- `Fact`, `Facts.Budgets` and `Conditions.Read`
- `DayAdvance` and `DayAdvancing`: everything
- `Skips`, `SkipReport` and `JournalEntry`: everything
- `OtherMods`: everything

**[Changing the career](career)**
- `Career`, `Matches`, `MatchOutcome`, `People`, `Shop` and `AcademyRules`: everything
- `Negotiations`: `AlwaysAccepted` and `SponsorAlwaysSigns`
- `Training`: `SetPlan`, `PlanFor`, `SkillsFor` and `Fill`
- `Trigger`: everything

**[Events and saved data](events)**
- `GameEvents`: `CareerOpened`, `MatchFinished` and `Signed`
- `Signing`: everything
- `CareerData`: everything

**[Ratings, rankings and panels](stats)**
- `PlayerStats`: the numbers, `+`, and `Of` for one map. The formula behind `Rating` can be tuned, so don't rely on exact values
- `Ratings.InTournaments`
- `TeamStats`: everything
- `Rankings`: `History` and `Preview`, with `RankingMonth` and `Outlook`
- `HomePanels`, `HomeColumn` and `MatchPanels`: everything except `HomePanels.AddInsteadOfOrganization`, `HomePanels.AddRankingTab`, `HomePanels.Arrange`, `HomePanels.Edit`, `HomePanels.CanEdit` and what has a `HomeSize`
- `Panel`: `Table`, `Row`, `Numbers`, `Bars`, `Graph`, `Note`, `Button` and `Space`
- `Column`, `Tone` and `Cell`: everything except `Cell.Number`, `Cell.Flag`, `Cell.TournamentLogo`, `Cell.Honour` and `Cell.Portrait`

## May still change

These are new, or Quality doesn't use them itself, so they are less proven. You can use them, but expect to adjust your mod.

- **Pages of your own:** `ModPages` and `ModPage`
- **[The game's own parts](native):** `NativeUi`, `PageButtons` and `ButtonColor`, with `NativePart`, `NativeButton`, `NativeText`, `NativeControl`, `NativeTable`, `NativePages`, `NativeScroll` and `NativeWindow`
- **Past seasons:** `Seasons`, `PlayerSeason`, `Rankings.LongHistory`, `Rankings.LineUps` and `RankingMonth.IsExact`
- **The last days:** `Ratings.InLastDays`
- **Maps, sides and clutches:** `InDepth`, `PlayerDepth` and `Tally`
- **Accolades:** `Honours`, `Honour`, `HonourKind` and `Placing`
- **Buttons on the game's pages:** `TeamButtons`, `PlayerTabs`, and `TopPlayerEmails` except `ShowRating`
- **[Entries in the menu on a person](menu#the-menu-on-a-player-or-staff-member):** `PersonMenu.Add`
- **Newer events:** `GameEvents.Left`, `Retired`, `Injured` and `TournamentFinished`, with `Departure`
- **[Calls on a later day](events#do-something-on-a-later-day)** `Later` and `LaterCall`
- **[Key events on Home](events#add-a-line-to-key-events-on-home)** `KeyEvents.Add`
- **[Sizes on Home](stats#sizes-on-a-home-that-players-arrange):** `HomePanels.Add` with sizes, `HomePanels.Room` and `HomeSize`
- **[Waiting for a free page](menu#hotkeys-and-screen-buttons):** `GamePages.WhenFree`
- **Panels in the menu, and newer parts of a window:** `MenuPage.Panel`, `WindowAction`, `StatusWithTone` and `Choices`
- **[The scout's report](career#overriding-the-games-decisions):** `ScoutReports.LeftOut`
- **Newer parts of a panel:** `SortedTable`, `Sorting`, `Cell.Number`, `BarChart`, `Rows`, `CheckRow`, `Buttons`, `Graph` with `GraphPoint`, `StatBars` with `StatBar`, `Timeline` with `TimelineRow`, `TimelineBar` and `TimelineLegend`, `Profile`, `Trophies`, `Photos`, `Faces`, `Tabs`, `Results` with `MatchResult`, `Dropdown`, `Dropdowns`, `Card`, `Columns`, `Scroll`, `ScrollingTable`, `LongTable` with `LongRow`, `Tiles`, `Versus` with `VersusBar`, `Box`, `Cell.Flag`, `Cell.TournamentLogo` and `Cell.Honour`
- **[Your own part in a game page](stats#in-place-of-a-part-of-the-games-pages):** `GameParts`, `GamePart` and `FilledPart`, and `GamePages.OpenPlayerStatistics`
- **[Players and teams by time, tier and LAN](stats#players-and-teams-by-time-tier-and-lan):** `Statistics`, `StatsQuestion`, `StatsAnswer`, `PlayerLine`, `TeamLine`, `PlayerEvent`, `EventTiers` and `EventPlace`
- **[Names in the menu on the left](stats#names-in-the-menu-on-the-left):** `MenuSections`
- **Training for the role:** `Training.Fill` with `forRole`
- **[Finding players](career#find-players-the-fair-way)** `PlayerSearch`, `PlayerQuestion`, `PlayersFound`, `FoundPlayer`, `PlayerRoles` and `PlayerOrder`
- **[Other languages](translations):** `Translations` and `Phrase`
- **Stepping aside for another mod:** `Conflict` and `MenuPage.OffWhile`
- **Small parts the guides don't cover:** `Training.PlanSize`, `Training.Roles`, `OnlyIf.IsReadable`, `MenuPage.ModId`, `MenuPage.Title`, and `PlayerStats.Of` for one of the game's totals

## Only there for Quality

Quality uses only what is public, so a few things are public just for that. They can change in any version. Leave them alone in your own mod.

- **Switches Quality sets from its own pages:** everything in `Speed`, `Ratings.OnGamePages`, `Negotiations.FillCounterOffers`, `TransferNews`, `TopPlayerEmails.ShowRating`, `Hotkeys.TabBetweenFields`, and changing `Look.Style`. There is one of each for the whole game, so two mods would undo each other's choice
- **The Contracts window:** `ContractRenewals` and everything in it
- **Organization on Home:** `HomePanels.AddInsteadOfOrganization` and `Cell.Portrait`. Only one panel can be in that place
- **Tabs beside the ranking on Home:** `HomePanels.AddRankingTab`
- **Home that players arrange:** `HomePanels.Arrange`, `HomePanels.Edit` and `HomePanels.CanEdit`. Only one mod can turn it on, and the form of a saved layout may still change
- **Small helpers:** `GamePages.Current`, `GamePages.IsCovered`, `GamePages.Refresh`, `Invitations.BothTeamsMayEnter`, `Money.NameOf`, `OnlyIf.IsSet` and `OnlyIf.Holds`

`CareerFile` and `Plugin.Load` are public only because C# and the loader need them to be.
