---
title: What stays stable
nav_order: 8.5
---

# What stays stable

Which parts of QualityLib your mod can rely on, and which can still change.

## The promise

Quality and QualityLib always have the same version number, such as 0.15.0.

| What goes up | When | If you play | If you make a mod |
|---|---|---|---|
| The last number, such as from 0.15.0 to 0.15.1 | Fixes and small additions | Your options are kept, and other mods that use QualityLib keep working | A mod you already built keeps working, unless it uses something that is [only there for Quality](#only-there-for-quality) |
| The middle number, such as from 0.15.1 to 0.16.0 | New features | Your options are kept. Another mod may need an update of its own | The same for everything [stable](#stable). Anything that [may still change](#may-still-change) can be different or gone |

**"-beta"** is only in the names of the downloads and the title of a release, such as `Quality-0.15.0-beta.zip`. It means that this version is still being tested by everyone who plays with it. All public versions so far are betas. In the game, in the log and in your mod's dependency the number is just 0.15.0.

For modders, this also holds:

- **When something stable is renamed**, the old name stays and does the same as the new one. Your mod keeps working, and the next time you build it a warning tells you the new name.
- **When something stable gets an extra argument**, the old form stays too, so you don't have to rebuild.
- **Lists of choices can grow**, such as `OfferKind` or `MenuStyle`. Leave a value you don't know alone. The existing ones keep their meaning.
- **Things only move up on this page**, from "may still change" to "stable".

`Plugin.ThisOrNewer` accepts the version you build with and every newer one. If you use something that may still change, test your mod again when the middle number goes up.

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
- `Messages.Show`, except the form with a check, `Hotkeys.Register` and `ScreenButtons.Add`
- `GamePages`: `Names`, `IsOpen`, `Open`, `OpenPlayer`, `OpenStaff`, `OpenTeam` and `OpenTournament`
- `Look.Style` and `MenuStyle`, for reading which style is on

**[Prompts and days](prompts)**
- `Chats`, `ChatQuestion` and `ChatReply`: everything except `Chats.Waiting`
- `Emails` and `EmailReply`: everything
- `Offers`, `PendingOffer`, `OfferKind` and `OfferReply`: everything except what is listed for `Offers` under [only there for Quality](#only-there-for-quality)
- `Invitations`, `Invitation` and `InviteReply`: everything except `BothTeamsMayEnter`
- `Money`: everything except `NameOf`
- `SponsorGoals`: everything
- `OnlyIf`: making one, and `Decide`
- `Fact`, `Facts.Budgets` and `Conditions.Read`
- `DayAdvance` and `DayAdvancing`: everything
- `Skips`, `SkipReport` and `JournalEntry`: everything
- `OtherMods`: everything except `HasReplaced`

**[Changing the career](career)**
- `Career`, `Matches`, `MatchOutcome`, `People` and `AcademyRules`: everything except `People.AskToLeave`, `AcademyRules.MayJoin` and `AcademyRules.AskAboutPromises`
- `Shop` includes `Free`, `Unlocked`, `BestUnlocked`, `BestPage`, `AutoInstall` and `AfterBasecamp`
- `Negotiations`: `AlwaysAccepted` and `SponsorAlwaysSigns`
- `Training`: `SetPlan`, `PlanFor`, `SkillsFor` and `Fill`
- `Trigger`: everything

**[Events and saved data](events)**
- `GameEvents`: `CareerOpened`, `MatchFinished` and `Signed`
- `Signing`: everything, including `PreviousStart`, `PreviousOfferId` and `IsLoanReturn`
- `CareerData`, including `SaveChanges` to leave a file untouched and `ReadIf` to check it before reading

**[Ratings, rankings and panels](stats)**
- `PlayerStats`: the numbers, `+`, and `Of` for one map. The formula behind `Rating` can be tuned, so don't rely on exact values
- `Ratings.InTournaments`
- `TeamStats`: everything
- `Rankings`: `History` and `Preview`, with `RankingMonth` and `Outlook`
- `HomePanels`, `HomeColumn` and `MatchPanels`: everything except `HomePanels.AddInsteadOfOrganization`, `HomePanels.AddRankingTab`, `HomePanels.AddResults`, `HomePanels.Arrange`, `HomePanels.DrawFinal`, `HomePanels.Edit`, `HomePanels.CanEdit`, `HomePanels.Placed`, `HomePanels.Scrolls`, `HomePanels.RefreshOnce`, `MatchPanels.ShowsOdds` and what has a `HomeSize`
- `Panel`: `Table`, `Row`, `Numbers`, `Bars`, `Graph`, `Note`, `Button` and `Space`
- `Column`, `Tone` and `Cell`: everything except `Cell.Number`, `Cell.Below`, `Cell.Ink`, `Cell.Flag`, `Cell.TournamentLogo`, `Cell.Honour`, `Cell.Embedded` and `Cell.Portrait`

## May still change

- `ClubMove.IsQuietDay`, `TryMove`, `Before` and `After` change clubs in the open career. Both events give the old and new teams, in that order.
- `ClubMove.HasQuietSchedule` checks both clubs and academies during a skip. Wait for the skip to end before calling `TryMove`.
- `ClubBudget` holds `Transfer`, `Operational`, `Wage` and `Marketing`. `ClubBudget.For(team)` gives the starting sums for a move. The amounts can change with the finance rules.

These are new, or Quality doesn't use them itself, so they are less proven. You can use them, but expect to adjust your mod.

- **Pages of your own:** `ModPages` and `ModPage`, with `ModPage.Under`
- **[The game's own parts](native):** `NativeUi`, `PageButtons` and `ButtonColor`, with `NativePart`, `NativeButton`, `NativeText`, `NativeControl`, `NativeTable`, `TableOptions`, `NativePages`, `NativeScroll` and `NativeWindow`. Newest are `NativeUi.ContractBox` with `ContractLine` and `ContractIcon`, before it `NativeUi.Say`, `Answer` and `RoundFace`, and before them `Tick`, `Face`, `Portrait`, `SkillMark`, `Lock` and `MapPicture`, `NativeTable.EmptyRow`, `TableOptions.TitleHeight` and `ButtonColor.Grey`
- **[Lines on the Continue tooltip](prompts#say-why-continue-is-greyed-out):** `ContinueTooltip`, and `Chats.Waiting`
- **Past seasons:** `Seasons`, `PlayerSeason`, `Rankings.LongHistory`, `Rankings.LineUps` and `RankingMonth.IsExact`
- **Career prize money:** `Seasons.PrizeMoneyOf`, `PlayerPrizeMoney` and the `Panel.Profile` overload with `factsPerRow`
- **The last days:** `Ratings.InLastDays`
- **Maps, sides and clutches:** `InDepth`, `PlayerDepth` and `Tally`
- **Accolades:** `Honours`, `Honour`, `HonourKind` and `Placing`
- **Buttons on the game's pages:** `TeamButtons`, `PlayerTabs`, and `TopPlayerEmails` except `Draw` and `ShowRating`
- **Mail** includes `MailPage` (snapshots, `GroupOf`, `RegisterCard`, `ContractReminder`, `MarkRead` and `AskDelete`), `MailItem`, `MailPeriod` and `MailGroup`. The switches for the page, badge and tracking belong to Quality.
- **[Cards in emails](stats#a-card-in-an-email):** `EmailCards` and `EmailCard`. Newest are `EmailCards.QueueRefresh`, `EmailCards.RegisterQuestion`, `Emails.Open`, `EmailCards.RegisterFor`, `EmailCards.Attach`, `EmailCard.HidesLetter` and `NativeUi.Sender`
- **A sponsor's logo:** `NativeUi.SponsorLogo`
- **[Entries in the menu on a person](menu#the-menu-on-a-player-or-staff-member):** `PersonMenu.Add`
- **Newer events:** `GameEvents.Left`, `Listed`, `Retired`, `Injured` and `TournamentFinished`, with `Departure`. Newest is `MatchStarting`, which runs once per series in the open career, immediately and sometimes on the day thread
- **Following contracts:** `GameEvents.IsCareerOpen`, `CanTrackContracts` and `ContractStarted`. This last event runs immediately on the thread that made the signing. Only update your own records there. `CanTrackContracts` only answers whether all of this works in the present game. What it looks at can change in any version.
- **[A message that goes when it no longer applies](menu#messages-on-screen):** `Messages.Show` with `applies`
- **Options:** `ModMenu.Page(modId, title, translationsFrom)` for another entry using the same translations, and `MenuPage.ConfirmReset` to ask before a reset
- **[One player at your academy](career):** `AcademyRules.MayJoin` and `AcademyRules.AskAboutPromises`
- **The odds in the window before a match:** `MatchPanels.ShowsOdds`
- **[Calls on a later day](events#do-something-on-a-later-day)** `Later` and `LaterCall`
- **[Key events on Home](events#add-a-line-to-key-events-on-home)** `KeyEvents.Add`
- **[Sizes on Home](stats#sizes-on-a-home-that-players-arrange):** `HomePanels.Add` with sizes, `HomePanels.Room` and `HomeSize`
- **Your own matches in Recent Results on an arranged Home:** `HomePanels.AddResults` with `HomeResult`
- **[Waiting for a free page](menu#hotkeys-and-screen-buttons):** `GamePages.WhenFree`
- **Panels in the menu, and newer parts of a window:** `MenuPage.Picture`, `MenuPage.Panel`, `WindowAction`, `StatusWithTone`, `Choices`, `LastButton`, `OnOpened`, and `Toggle` for a value you store yourself
- **[The scout's report](career#overriding-the-games-decisions):** `ScoutReports.LeftOut`
- **Newer parts of a panel:** `SortedTable`, `Sorting`, `Cell.Number`, `BarChart`, `Rows`, `CheckRow`, `Buttons`, `Graph` with `GraphPoint`, `StatBars` and `StatLines` with `StatBar`, `Timeline` with `TimelineRow`, `TimelineBar` and `TimelineLegend` (also their `Other`, for a second colour), `Profile`, `Trophies`, `Photos`, `Faces`, `Tabs`, `Results` with `MatchResult`, `Dropdown`, `Dropdowns`, `Card`, `Columns`, `Scroll`, `ScrollingTable`, `LongTable` with `LongRow`, `Tiles`, `Versus` with `VersusBar`, `Box`, `DrawIn`, `Cell.Flag`, `Cell.TournamentLogo`, `Cell.Honour`, `Cell.Below` and `Cell.Ink`
- **A picture of your own in a table or a trophy box:** `Cell.Embedded`
- **[Your own part in a game page](stats#in-place-of-a-part-of-the-games-pages)** includes `GameParts`, `GamePart` with `Training`, `PlayerAttributes`, `PlayerContract`, `PlayerContractBeside`, `Squad`, `Transfers`, `Scouting`, `Tournaments`, `Sponsors` and `Finances`, `FilledPart` with `AskedFor`, `Team`, `Visit` and `Work`, `ScoutingVisit`, and `GamePages.OpenPlayerStatistics`
- **[Starting a bid from your page](stats#in-place-of-a-part-of-the-games-pages)** uses `OfferPages.Open(DataPlayer)`
- **[A Squad page of your own](stats#in-place-of-the-squad-page):** `SquadActions` with `For`, `WhyNoSwap` and `Swap`, `SquadAction`, `SquadStep` and `TeamButtons.OnSquad`
- **[A Scouting page of your own](stats#in-place-of-a-part-of-the-games-pages):** `ScoutingPeople` with `Everyone`, `Renew` and `Find`, `ScoutingQuestion`, `ScoutingFound`, `ScoutingPerson`, `ScoutingSituation`, `ScoutingOrder`, `SkillRange`, `ScoutingActions` with `For` and `ShowMenu`, `ScoutingAction` and `ScoutingStep`
- **[A flag as cloth](native#pictures-and-player-cards):** `FlagCloth`
- **The search for a new member of staff:** `GamePages.FindStaff`
- **[Players and teams by time, tier and LAN](stats#players-and-teams-by-time-tier-and-lan):** `Statistics`, `StatsQuestion`, `StatsAnswer`, `PlayerLine`, `TeamLine`, `PlayerEvent`, `EventTiers` and `EventPlace`
- **[Names in the menu on the left](stats#names-in-the-menu-on-the-left):** `MenuSections`
- **Training for the role:** `Training.Fill` with `forRole`
- **[What training brings](career#what-training-brings):** `Training.Forecast` with `SkillForecast`, `TrainerFor`, `WeightFor`, `WeightWithoutRole`, `UsesAwp`, `IsFullyGrown`, `AbsenceOf` with `Absence` and `AbsenceReason`, and `Fill` for one trainer
- **[Map practice](career#map-practice):** `MapPractice` and `PracticeGain`
- **[Finding players](career#find-players-the-fair-way)** `PlayerSearch`, `PlayerQuestion`, `PlayersFound`, `FoundPlayer`, `PlayerRoles` and `PlayerOrder`
- **[Other languages](translations):** `Translations` and `Phrase`
- **[More for Reset page to put back](menu#rows-that-come-and-go):** `MenuPage.OnReset`
- **[Turning the shop off](career#overriding-the-games-decisions):** `Shop.TurnedOff` and `Shop.IsOff`
- **Stepping aside for another mod:** `Conflict`, `MenuPage.OffWhile`, and `OtherMods.HasReplaced` to ask before a hook of your own
- **Small parts the guides don't cover:** `Training.PlanSize`, `Training.Roles`, `OnlyIf.IsReadable`, `MenuPage.ModId`, `MenuPage.Title`, and `PlayerStats.Of` for one of the game's totals

## Only there for Quality

Quality uses only what is public, so a few things are public just for that. They can change in any version. Leave them alone in your own mod.

- Quality sets `MailPage.NewPage`, `MailPage.GroupTabs`, `MailPage.Highlights` and `MailPage.Badge` with `MailBadge`, and enables `MailPage.TrackKinds` to keep sender facts in the career.
- **Switches Quality sets from its own pages:** everything in `Speed`, `GameFixes.On`, `Ratings.OnGamePages`, `Negotiations.FillCounterOffers`, `TransferNews` except `Keep`, `TopPlayerEmails.Draw` with `TopPlayerCard`, `TopPlayerEmails.ShowRating`, `ReportEmails.Draw` with `ReportEmail`, `Hotkeys.TabBetweenFields`, and changing `Look.Style`. There is one of each for the whole game, so two mods would undo each other's choice
- **News as articles:** `NewsEmails.Read` and `Hold` with `NewsEmail` and `NewsKind`, and `TransferNews.Keep`. Only one mod can read them or choose which arrive
- **The Contracts window:** `ContractRenewals` and everything in it
- **Offers on their own page** covers the rest of `OfferPages`, including `Sent` and `CanWatchSent`, and `OfferWindow` with `Result` and `Card`. Only one mod can open its page in place of the game's window
- **Loans with an option to buy:** `LoanEnds` with `Ending` and `CanKeep`, and `LoanBidReceived`, `BidAnswered` and `CanWatchAnswers` in `Offers`. All of these events can run on the day thread. Only one mod can keep a player whose loan ends
- **The game's roster buyout:** `RosterBuyouts` with `WhyNot`, `Sent`, `Confirming`, `PaysNow` (the part of the price that is due at the sale, if your mod collects the rest; an error there stops the sale), `Refused`, `Bought`, `TurnedDown` (the club's own no, which can run on the day thread), `CanWatch`, `Quote`, `Chance`, `Sponsors`, `GameSays` (for players, or for a bid that is out) and `Send` (also with a chance of your own, for a bid above twice the value), `RosterPurchase`, and `BuyoutPages` with `Use`, `AddButton` and `AskToWithdraw`. Only decide in `WhyNot`, `Confirming` and `PaysNow`. Only one mod can open its page in place of the game's window
- **Selling an academy roster:** `RosterSales` with `Sell`, `Result` and `IsSale` (for a contract in a player's history). Look at `Moved` first: with false nobody has left your academy, and `Problem` says why. `Sold` and `Price` in the result say who moved and what was paid. `Playing` gives the tournament a team is playing in, from its qualifier until the team is out, or null
- **Contract talks on their own page:** `ContractPages` and `ContractForm`, and `AsksLess`, `AskedWage`, `WindowOpened`, `Sending`, `CanWatchWindow`, `ContractAgreed` and `CanAddTerms` in `Negotiations`. Only one mod can open its page in place of the game's window
- **Bids that count as another sum:** `CountsAs` and `CanCountAs` in `Negotiations`, for a bid that is paid in parts. It can run on the day thread, so only decide. The first answer counts, and other handlers see that sum in the offer while the club answers
- **Stopping bids with a fee:** `WhyNoFee` and `CanStopFees` in `Offers`, for the game's own transfer window. Give a reason or null, and only decide. The first reason counts, and it is only asked about a bid the game would allow. Check `CanStopFees` after subscribing
- **Clubs that offer payment plans:** `AnsweringPrice`, `CanAnswerPrice` and `MayNotBuy` in `Offers`. In `AnsweringPrice` a mod can answer the price you ask in the club's place. Only decide in `MayNotBuy`, which keeps a computer club from buying with a fee. Both can run on the day thread
- **Players with a will of their own:** `Refuses`, `CanRefuse` and `ScoutAdds` in `Negotiations`, and `People.AskToLeave`
- **Binding transfer prices** use `Negotiations.MeetsPrice`, `PriceAgreed` and `CanBindPrice`. `Offers.ClosedToBids` covers new bids including loans. `BidReceived` and `CanWatchBids` cover full-time bids, including replies to your price. In a reply use `Offer.CounterOffer` for the buyer's bid. These can run on the day thread. Only decide in `MeetsPrice` and `ClosedToBids`
- **Market value** includes `MarketValue.OnPlayerPages`, `Of` and `TextOf`. `MarketValue.Beside` adds one short public fact below the value on Attributes, and a line break in it splits a heading from its number
- **Organization on Home:** `HomePanels.AddInsteadOfOrganization` and `Cell.Portrait`. Only one panel can be in that place
- **Tabs beside the ranking on Home:** `HomePanels.AddRankingTab`
- **Home that players arrange:** `HomePanels.Arrange`, `HomePanels.Edit`, `HomePanels.CanEdit`, `HomePanels.Scrolls`, and `HomePanels.Placed` with `HomePlace`. Only one mod can turn it on, and the form of a saved layout may still change
- **The MVP below a final on Home:** `HomePanels.DrawFinal` with `HomeFinal`. Only one mod can draw it
- **Small helpers:** `Panel.Picture` (use [`NativeUi.Picture`](native#pictures-and-player-cards) in your own mod), `GamePages.Current`, `GamePages.IsCovered`, `GamePages.Refresh`, `HomePanels.RefreshOnce`, `Invitations.BothTeamsMayEnter`, `Money.NameOf`, `OnlyIf.IsSet` and `OnlyIf.Holds`

`CareerFile` and `Plugin.Load` are public only because C# and the loader need them to be.
