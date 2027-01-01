---
title: How it works
nav_order: 9
---

# How it works

Notes on game version 1.1.4.8, for anyone changing QualityLib or repairing it after a game update.

The game is built with Unity 6000.5.10 and IL2CPP, so mods patch it with Harmony through BepInEx's generated interop files.

## The day check

`CalendarController.CheckForEvents` decides whether the day may advance, for Continue and for every day of a skip. It looks at, in order: bankruptcy, inactivity, open chats, queued chats, emails with a button, unallocated money, completed sponsor goals, and today's match.

QualityLib settles prompts in a prefix, lets the game's own check run on what is left, and runs `DayAdvance` in a postfix.

## The greyed-out button

While a prompt waits, the game calls `CalendarController.SetButtonActive(false)`, so a click never reaches the check. QualityLib changes that to `true` when every waiting prompt has an answer.

A budget change or a change to the club's or academy's squad makes QualityLib check a greyed-out Continue again on the next frame.

The tooltip on a greyed-out Continue and skip is the game's own, from `ContinueBtnGetter.GetText` and `ContLoopBtnGetter.GetText`. QualityLib adds the lines of `ContinueTooltip` rules below it.

## Matches

Every match that isn't watched to the end passes through `MatchesEngine.GenerateSeriesMaps` once, when its result is turned into maps and rounds. QualityLib corrects the result there if the wrong team won, and leaves it alone otherwise. Maps that were already watched stay as they were.

`MatchOddsCalculator` works out the odds before that. It looks like the better place, but mods that change the odds replace it.

`BuildPlan` there makes the percentage in the window before a match. For each map it takes the difference in `DataTeam.CalculateTeamPower`, with 5% better skills for a team at home. It adds the points for form, cohesion, the last six results, prestige, map training and the favourite map, together at most `MatchOddsConfig.MaxAdjustmentDiff` either way. `MapChance` turns that into a chance, and the chances of all maps make the one for the match. **Why this win chance** calls the function for each part. It leaves `BuildPlan` alone, because the plan holds the maps. `PrestigePoints` and the points for maps only exist as a difference between two teams.

The window before a match, `PopupStartDebugMatch`, shows `GlobalValues.CurrentMatch`. The day check opens it for the main team only (`GlobalValues.TryGetTodayMatch`). Like that window, the match report takes a team's results from the game's own list, `TeamStatsDatabase.Get(id).OverAll._matchHistory`, with the oldest first and without scrims. Two teams have met in the matches that are in both lists. `MatchStorage` keeps only a few months in memory, so older matches are read from disk.

Head to head takes a copy of the other team's five player ids and our club's list of match ids when `Init` starts. The points forecast, win record and Report button work straight away. The button follows the table, so the waiting line leaves room for the second row as well. When the numbers arrive, only the inside of that box changes. Even a first meeting, which takes just one row, leaves the button in place.

After a frame with the window visible, `HeadToHead.Tick` runs the search a little at a time in `LateUpdate`, on the game's main thread. It builds a set of match ids from each of those players' histories and goes backwards through the club's list. For each match it stops checking the sets as soon as three players qualify or too few remain. It checks the maps to see which side they actually played on. `MatchStorage.Get` and `DataMatch.MapStats` can both open a whole month from disk. Each frame gets at most one of these reads and about two milliseconds for the other steps. A single read can take longer. While `SaveWriter` is still writing a save, a read would wait for all of it, so the search pauses until then.

The search and its answer belong to one opening. Closing or hiding the window, replacing the match, changing day or career, or switching the option off drops them. Switching it on takes effect at the next opening. Another `Init` starts afresh, even for the same match. An error ends that opening's search and removes the waiting line.

The window's `ClickQuickMatch` shows and hides the odds and moves the VS up, so `MatchPanels` draws its panels again after it. Head to head keeps the same search or result and remembers the new box. With the odds up there is room for one line, or none if Report needs the room.

`Init` clears both side panels. Each wing calls `FillHistoryColumn` the first time it opens. The game's own matches appear straight away. Since `Destroy` leaves the old rows there until the end of the frame, Quality remembers the actual rows added by that call. As soon as both the list and the meetings are ready, it puts the meetings first and hides their duplicates in the original list. It keeps the top at the top or tries to keep the first remaining visible match in place. A row asks for the logo of the tournament id it is given, and finding a tournament of a past year opens that whole year. Head to head gives rows of past years no tournament id.

`Init` of that window keeps the chance it shows in `_team1SeriesChance`, seen from the first team. **How often you really win** notes it there and counts the match when `RecordMatchResults` has run. `EndMatch` saves the career before mods hear of the result, so the noted chance is kept with the career too, and a match that was over but not counted yet is counted when the career opens. `ByTechicalIssue` marks a walkover. The game also sets it while a match is being watched.

`DataTournament.RecordResults` puts every match in `MatchIdList`, but returns before `RecordTournamentStats` for a qualifier (`TypeMatch.QUALIFICATION`). `TeamsStats` and `PlayersStats` therefore leave qualifiers out, and so do Quality's ratings and map shares. The report also leaves qualifiers out of the last results and earlier meetings. A tournament counts in full if it ended in the period or is still going on.

A watched match is a real simulation in `SimMod.dll`. Every bullet, grenade and bomb blast goes through `SimManager.PerformShooting`, so the side that must lose is made to miss there. If you leave early, the remaining maps go through `GenerateSeriesMaps`.

### Rounds and tactics

`TacticsUsageStats.records` has the last 30,000 rounds with the tactic, side, map, opponent and purchases. It is one list for all careers, saved outside the career's folder, so going back to a backup doesn't change it. **How your tactics do** takes the rounds whose match is in the open career's `MatchStorage`, with the same opponent. A full list keeps its length, so the page looks at the newest round to see that something was added. After opening an old month it waits ten frames before it counts on.

In a skipped match the tactic has no effect. `MatchAIGenerator` works out the round, and then `QuickMatchTacticsRecorder.Record` picks a random tactic from a strategy for that side and purchase. It leaves `opponentTacticId` empty. The page therefore counts a round only if its map was watched (`MapRecord.CountsAsLiveSim`) or it names the opponent's tactic. The second check is for a map you leave early, which the game can mark as skipped as a whole.

## Tournament MVP sponsor goals

`DataTournament.Finish` chooses the winner's MVP before `EntityStats.SetPlace` records the placement and calls `TournamentMVPQuest.OnStatsUpdated`. The goal checks the current starting five. QualityLib adds a step after that callback if the game added none, the tournament fits the goal, and the MVP played for your main team and is still in its `FullSquad`, the list the MVP news uses. The academy has its own list. The step goes through `Quest.Current`, so completion and claiming use the game's own code.

## Offers

`OfferPages` opens Quality's page for an offer where the game would open its transfer form. It looks at `PopupCreator.ShowOfferForEditTransfer`, which the button of an email calls, and at `ShowTransferOffer` when the player's page calls it. The right-click menu and the chats call the same method without a `PlayerTransferWindow`, and keep the game's window. So do staff, agreed deals and listings. If the page can't open or draw, it goes back and the game's window opens.

The game has only one transfer window, so a second offer needs the one the page is using. `TransferFormTakenPatch` runs before `Init`, `InitByOffer` and `InitForListing`, which every way to the window ends in. The page lets go of the window and closes, and the window opens as usual. For an offer that belongs on the page, `OfferPages` closes the first one before that and shows the new one. `OfferWindow` also remembers the player, offer and email in the window's fields. If they change, it isn't open or ready any more, so nothing can be sent or declined.

Behind the page, `OfferWindow` uses the game's transfer form. `OfferPages.For` opens it for the page and closes it again when the player leaves. Wait for `Ready` before changing fields. Unity runs `TransferOfferPopup.Start` on the first opening to connect the listeners. The game takes over a typed fee or loan length when the player leaves the field (`onEndEdit`), so `OfferWindow` raises that event after setting one. For a new loan the game counts with 3 months in `_loanDuration` but leaves the field empty, and refuses to send. `OfferWindow` writes the number into the field when Loan is chosen.

`PopupCreator` switches individual windows on and off. Each `PopupBgController` asks for shade on behalf of its own window. `SceneDimRequests` keeps the top request when another goes away. The form stays active with its shade off, invisible and out of reach of clicks. Notifications and the core warning keep their own controls. Escape goes back through the page history once the warning is gone. Leaving the page or advancing the day closes the form. A waiting email still holds up a skip.

`Send` calls `CreateOffer`. A refusal leaves the form open. A core warning waits for an answer and a completed send closes the form. When selling, keeping the original fee and loan length accepts an initial bid even if the date changed. `AddToTransfer` books the date in the bid, or ten days from now if that has passed. The form allows nothing sooner than ten days and shows that day instead, so Quality's page reads the date from the bid and never writes it into the form. It only lets you change the date together with the fee. For a sale that is only the day the contract talks start: `ProcessDueSellerSideTransfer` asks the player, and `CommitSellerSideAgreement` then moves `TransferDate` to `UserDealTransferDelayDays` (10) later. Loans out, academy players and accepted answers go the same way. So the page adds those days before it says when the player leaves, whether they are there for the next tournament, and when a loan ends. If the player makes demands, it takes longer. `TickDueTransfers` puts off both steps while either club is in a tournament, from the day it enters until it is out. If that holds up the talks, the ten days only start after them, so the move can be weeks later than the page says. When you buy, the date in your bid goes on into the contract offer, and the player arrives on it. If it has passed by the time you confirm the contract, the game takes ten days from then. `MayLeaveBeforeMajor` and `MayCompleteBeforeBigEvent` can delay only this side. That is why the page says "around".

The game takes fees, wages and places on the day of the move (`TickDueTransfers`), so the page counts the deals in `ContractTransfers` itself. `LedgerOfUserSquad` has the budgets of the team the player is at or would join, which for the academy are its own. `RefreshDealWarning` checks tournament clashes for listings and expired quotes for replies. The page can read the line the game shows.

The player's Transfer tab shows `TransferCost`, unless the scout's `Playerability` is below the player's rating. `MarketValue` follows the same rule. Contract shows wages by that rule too, and the game's overview has no price. Quality adds the market value there in a section of its own, in the gap between the Potential stars and the radar chart, under a copy of the game's Potential heading. A release clause has a second copy on the line of the Reputation heading, and both move up a little if the sum would touch the reputation's coloured strip. The section belongs to the same part as the stars and the radar, so it moves with them, and it finds its place from where they are drawn. A retired player has no market value there. For a player under contract elsewhere, Scouting uses `SellingTeamWillingnessCalculator.GetEffectiveMarketRate`. The game can replace a figure with a question mark. The scout's estimate in the offer window is separate. Use [offerfacts](test-tools) to compare them.

`OfferResponseEngine` answers the player in three places: a club about a bid, a person about a contract, and a club about the player's asking price. Talks keep a running score in `ContractOffer.Points`, where 5 is a yes and -5 a no. An offer that meets the other side's own latest quote is always taken, so QualityLib makes the offer its own quote and switches off the outright refusals while that one answer is worked out. When selling, a price far above market value is refused before the talks, and a club that agrees still backs out if it can't pay, so both are adjusted for that answer too.

`TransferOfferPopup.InitByOffer` uses a positive `CounterOffer` for the fee. In a contract reply that figure is a wage, but `ContractOfferPopup.InitByOffer` passes the old salary to `SetupWindow`. QualityLib changes the arguments there. It also uses an outstanding wage or length demand, or raises a short term to the minimum the player checks when answering. The loan term is fixed. The first contract after a transfer still starts with a blank wage.

Bulk renewals use the same first offer as `ContractOfferPopup.CreateOffer`. Its full-time length is 3 to 60 months and the wage limit is twice the main wage budget. `ValidateInputs` turns down a wage over that limit with a warning and doesn't lower it, so the bulk window leaves that person out too. The game's window would send an offer of $0, and the bulk window doesn't. Academy players stay in the academy. The market column uses the base `ComputeWage` used by `ScoutAdvisor`, before its term adjustment and scout estimate. On payday `UserEventEngine.PayAcademyWages` takes the academy's wages from `DataFinances.Academy`, and `FinancesEventEngine.CoverAcademyWageDebt` then takes whatever is missing there from the club's `WageBudget`. So the two only have separate budgets while the academy's purse has money.

`GlobalValues.CurrentDate` is also a clock: it moves on by minutes while a career is open. Compare days with `CurrentDate.Date`.

`UserContextMenuBuilder` checks active talks, agreed deals, loans and refusal bans as well as `ContractEngine.IsContractOfferBlocked`. The bulk window also leaves out people who have announced retirement or have a live contract or wage promise. The game allows a renewal for some recent signings at your own club.

`CreateContractOffer` puts each offer in `DataOffers.ContractOffers` and writes an outgoing email carrying the offer's ID. The offer goes in first, and `EmailAuthorFactory.Create` throws if the player or their team has no `Nick`. The bulk window leaves those people out. If the email still fails, it takes the offer out again and doesn't count it as sent. `CreateContractOffer` leaves morale alone when it sends. `TickDueContractOfferReplies` checks each offer's own reply date and can answer several in one day. `OfferResponseEngine` can add a refusal to `DataOffers.BanPlayers`. It stops the game's next offer until that ban expires.
`ContractOfferPopup.CreateOffer` starts a fresh offer for personal terms and carries over only the agreed transfer fee. It carries the last counter-offer forward only within the personal talks.

`ContractPages` and `ContractForm` do for the contract window what `OfferPages` and `OfferWindow` do for the transfer window. Quality's contract page uses them while QP Contracts is in use, and without it while **Offers on their own page** is on. Without QP Contracts the page shows only what the game has, its **Send** is `ContractForm.Send()` with no shares, and Quality Plus keeps nothing. The window is then hidden, so the page shows the line about the contract length that QP Personality adds to it, and counts it on Send. They look at the three ways `PopupCreator` has to that window: `ShowOffer` for free agents and renewals, `ShowOfferAfterTransfer` once a bid is agreed, and `EditContractOffer` for a reply. Staff keep the game's window. `ContractFormTakenPatch` gives the window back when something else needs it.

`MemberContract.NewContract` saves whole months and overwrites the old end date when a loan starts. For a new loan from your club or academy, QualityLib keeps the old end date and the loan's start day with the career through `CareerData`. `LoanEngine.ProcessLoanReturn` handles both scheduled and early returns. After it restores the parent contract, QualityLib puts back the days that were left, keeping the game's date if those days would give less than a month. Returns, sales, releases and retirements clear the note. An extension or a loan of a loan uses the game's dates because it replaces the loan and its parent details.

An open bid doesn't keep a player's contract from ending. On the day of the club's answer, `OfferLifecycle.TryCancelSellerlessTransferOffer` then closes the bid and returns true, and the answer is left out. `ClosedOffers` notes your own bids there and sends an email after the day, if the player is still a free agent. Nothing that calls the function handles its errors. The day loop only logs them.

`CheckRetirementAnnouncements` sets `WillRetire`, and nothing clears it. The offer windows never look at it, and there is no message for free agents or most players of other clubs. Everyone also gets a `RetirementLeaveDate`, but for a player under contract `TickContractedEarlyRetirements` only keeps to it with `IsEarlyRetirement`. The others retire when their contract ends, also a new one with you, so QualityLib shows the day for early retirements only. The line on the player's page is `_nowStaffText`, which `ShowNowStaff` empties and hides for everyone who isn't staff now.

### How a term lowers the asked wage

`OfferResponseEngine.CreateSigningContractEmail` multiplies `ComputeWage` by `NegotiationEngine.GetDurationWageMult(ContractOffer)`. It scores the offer, names a wage and writes the letter with the result. Nothing else in the game calls that version of the function, so `Negotiations.AsksLess` lowers its result, and all three fit together. A loan gets no terms.

The share is worked out when the offer is sent and kept under the offer's id. Bonuses count until the talks end, even if switched off. Places and clauses rest with their switches off. One term takes off at most as much as all together. The page never shows the game's own number. Its bonus limits and the player's view go by the wage the player named, the scout's estimate, the present wage at your club or the typed wage, in that order. The numbers are in `PlusNumbers`.

The game accepts an offer that meets the wage named last time, and marks down one below your last wage. A wage named for an offer with a bonus would then also buy the player without it. So `CounterOffer` always holds the named wage without terms. `NamedWagePatch` lowers it by the offer's share just before `CreateSigningContractEmail` and raises it again after, when the letter is written. The page shows it for the terms typed now. When `MarketValue.Of` is empty, a typed clause only counts on Send. A blank one hides nothing and counts at once. A term that is the same as in the last offer keeps its share even if the club's ranking has changed since. This way nothing has to change when Quality Plus is switched off between two rounds, or removed. `ContractForm.Send` converts your last wage to the new terms on its way into `CreateContractOffer`.

`ContractEngine.AddToTransfer` books an agreed deal, but can still refuse. `Negotiations.ContractAgreed` only counts a deal that is in `ContractTransfers` afterwards. The terms then move from the offer to the deal. After each day, the terms of talks that ended are dropped.

`PlusClauses` checks the price against `TransferCost` when the contract starts. Other clubs draw once there, on a signing only. Their clauses are indexed by player in `Away`, with the same contract and loan checks. No daily search through those squads is needed. `Uses` keeps the buyer, selling club, player and day across renewals.

For a bid of yours, `Negotiations.MeetsPrice` lends `CreateSigningTransferEmail` the bid as today's quote. The core roll is inlined but still calls `StandingsCore.SaleChance`. Only that roll always wins. The game can still refuse earlier, including before an event. The quote is restored after the answer. The contract talks still run.

Between two other clubs, `PlusClauses.UseEachOthers` reads only `Away` on Mondays, in random order, and stops after 0.8 seconds, as the game can take 15 ms to work out one value. It asks the same as for your players, plus the player's wish to move, the region draw and the seller's squad. It leaves out the seller's own wish to sell, as a clause can't be refused. `AiDealSettlement.SettleAiSigning` then takes the fee from the buyer, pays the seller, books the deal and sets the cooldowns. It is the function for the game's own deals between clubs, and the fee moves on that day, not on the move. The deal also goes into `_dailyTransferNewsBuffer`. The game writes and clears that list during a day and keeps it in the save, so the deal is in the next day's news. `Uses` limits the moves to two a week and tells the article that the fee was a clause.

On Mondays a club that would improve at the player's role can bid through `CreateAIOfferToUserPlayer`, up to 1.5 times today's `TransferCost`. The game's own bids pass there too, without that limit. A reply to your price goes through `CreateAIResponseToUserCounterEmail`. The club's new bid is in `CounterOffer`, while `TransferPrice` is what you asked for. Both paths raise `Offers.BidReceived` before automatic replies.

Quality closes the club talks in the original email. The game fills a missing wage with the player's present pay, so the rival offers at least `ComputeWage` at that club. Where no place was promised, the five best ratings decide the likely place. The bid and your latest renewal wait on the contract. `ClosedToBids` keeps other bids and loans out.

Only on day seven can Quality book a deal through `AddToTransfer`. An overdue bid or a buyer dropping out puts your renewal back in ordinary talks if the player is free to negotiate. A winning renewal is marked by offer id so it gets a fresh 90 days when it starts. Other renewals keep the first usable day of the newest clause in the same line of renewals, which all have the original signing's offer id. For a sale, `CommitSellerSideAgreement` tells the game the player has already decided. The usual transfer tick handles delays, the two budgets and the move. No roster buyout runs.

`SyncBenchedDates` sets a date even for people who arrived on the bench. Only a date after `JoinDate` counts as recently losing a starting place. A renewal leaves that date of arrival alone.

The signing bonus is paid in the frame after the contract starts. If it began while QP Contracts was off, it is paid after the first day with it on. Title bonuses follow `GameEvents.TournamentFinished`, also during a skip. They go by the terms in use on the tournament's `DateStart`, so an ended entry keeps the day it ended. Terms note whether they were offered for the main team or the academy, and only that team's titles count. A title won while QP Contracts is off isn't paid later. Both come from the club's operating budget as `FinanceType.CONTRACT`.

### Rival bids

`ContractOfferPopup.CreateOffer` closes the agreed bid and sends a contract with its price. `CreateContractOffer` removes earlier offers for that player. Quality takes the offer out of talks for the market checks, then keeps the same game offer active with `CheckDate` one day past the decision. This reserves the player and lets the game answer even without Quality. `TickDueContractOfferReplies` calls `IsOfferDue` before it asks the player.

`RivalBids.Compare` takes the difference in monthly pay, including the bonus spread over the term, as a share of the higher pay. A start counts for 10%. A lead of 30 ranking places counts for 8%, twice that for an ambitious player. A friend counts for 6%. For a player who wants a long contract, 24 more months count for 5%. Smaller gaps count in proportion. The first offer wins a tie.

On decision day Quality checks the two clubs again. The game gets the same offer back for the next day's reply, or `SettleAiSigning` books the rival's move and pays the fee. It accepts a missing seller for a free agent. Quality deducts the bonus separately. A zero entry in the books keeps the contest with the game's offer and budgets, as for club plans. With the cheat **Offers always accepted** no contest starts, and an open one ends after the next day. A contest that ends before its letter ends without a word.

### Promised places and stars

`PlusPlaces` counts a match of the main team when `GameEvents.MatchFinished` comes, and notes for everyone with a promise how many of its maps they played. Whoever wasn't `Active` or `OnEvent` and didn't play isn't noted. That event can come after the save of its day, so the matches of the last two days are looked up in `MatchStorage` after each day. A match counts once, by its id. After more than two days without a count, everything counted so far is dropped, and open warnings with it. A warning, a settled promise and a new or higher one start a new count for that player. The matches themselves stay noted, so none of them is counted again. The consequences of a broken promise use the same receipts as the payments. The morale drop goes through `ApplyMentalShift`, and the game can spare a player from it. The game has no function for a wish to leave, so `People.AskToLeave` sets the same three fields as its own check does. It never sets `WantsTransfer` back, so a wish is over once `WantsTransferExpiry` has passed.

For a contract offer of yours the game only asks a free agent whether they would join so weak a club, and Quality leaves that answer alone. `CreateSigningContractEmail` asks `FreeAgentRefusesBuyer` about everyone after it has scored the offer, also when the named wage is met. `Negotiations.Refuses` sets the offer's `Points` to -5 there, and the game writes its normal refusal and ends the talks. `PlusCharacter` holds every answer that will depend on a player's character one day. Until then everyone answers the same.

`PlusContracts.Starters` counts the others who are promised a start: contracts that run, agreed deals, open offers, and answers to a rival bid. Open offers have to count, or several sent on one day could go over the limit of five together. Someone in `ContractTransfers` with another club as the destination is left out. The contract page checks the limit when it sends, but not for a player whose contract or last offer promises a start already, as the number stays the same. A parked contract doesn't count during a loan, so a return can lead to six. The window Contracts sends no terms, so it can't promise a start.

### The page Agreed terms

`AgreedPage` lists running payment plans separately from contracts. A plan for a core has one row and one balance for everyone in it. **Pay off** checks the plan and price again after confirmation and refuses while a day is in progress. The monthly payment runs after the day is worked out, while the game still calls it a day in progress.

For a sale, including a release clause, the game credits the seller before `ContractStarted`. `PaymentPlans.Sold` checks the player's link, day and fee in the club's transfer budget. A borrower who uses an option signs the player before paying, so `PlusLoans.Buy` records the sale when the price reaches that budget. Both only note the fee in `Plan.Sales` during the day.

After the day, `Look` settles sales before monthly payments. `SoldShare` limits the fee by the player's share of the debt. `Lump` pays the oldest late payment first, starting with its fee. A partial booking leaves the unpaid part of that share for tomorrow. Each sale payment has a note with the player's position in the plan and the amount still waiting before the usual receipt of kind `s`. If the game's save is ahead, `Recover` uses the receipt sum and that note without paying or sending a letter again.

`PaymentPlans.Pay` uses the club's transfer budget and unallocated money, up to what all five budgets hold together. If the booking fails, both budgets go back to their old amounts. The receipt records the plan, payment number, kind (`m` monthly or `o` paid off) and sum. Only a new booking credits the seller and sends the final letter. If the game saved before Quality did, `Recover` applies the receipts in order without repeating either. A payment that only comes due there counts for no more than its receipt, as a sale may have paid the rest of it.

`PlanRules.IsStopped` is true from 60 days late, and `PaymentPlans.FeeStop` has the words. It asks while QP Contracts is active, also with **Payment plans** off, as running plans go on then. The offer page asks at Send, with `PlusLoans.WantsOption` for a free loan whose option costs a fee. `RosterBuyouts.WhyNot` asks for a new core, and `PaymentPlans.Objection` at Confirm for one that is out. In the game's own window `Offers.WhyNoFee` patches `TransferOfferPopup.ResolveSendBlock`. It returns the game's block for a budget that is too small, and `DescribeSendBlock` then gives our reason, so a real budget refusal keeps the game's words. Arrivals aren't asked, as those deals are agreed.

`QualityPlus.Confirm` asks before a switch goes off, and gets the lines about plans from `PaymentPlans.SwitchOff`. The switches, **In this career**, **Reset page** and the mode Off all go through it, each with one question. It names what is owed only if the click stops the payments, or if it switches off **Payment plans** itself. Switching **Payment plans** on is never a yes for the career. Share codes leave these switches out.

`ClubPlans` is the other direction: a club owes you. `ClubPlanRules` finds the terms with the arithmetic of `PlanRules`. `Offers.BidReceived` adds a plan to a large bid. `Offers.AnsweringPrice` comes before the game answers your price, and there the bid is made again in cash with a plan beside it. The highest price is the one `CreateAIResponseToUserCounterEmail` would agree to, without the budget. After **Accept** the game's deal holds the part up front, so the game books that itself, and the whole price goes into the history when the player moves.

`OfferLifecycle.CompleteAiBuyerSellerSideTransfer` takes the first part when the player moves. It doesn't check the budget again. `BeforeMove` limits the price to what the club still has and your budget can hold. The rest is late from that day. `Offers.MayNotBuy` stops a club that is 60 days late, in the game's own deals and in those of release clauses. `RosterSale.Frozen` asks the same for the academy sale.

When you change clubs, `PlusContracts.ChangeClub` ends the plans of both directions and an open rival bid before the books are replaced, also with QP Contracts off. The zero entries stay in the old books. The computer clubs don't go on paying each other. `ClubMove` takes your open offer back.

The game's save holds both budgets. From the first bid with a plan, one entry for zero in the club's books also holds the plans and which clubs paid on time. `Recover` takes these from the game even if Quality's file is newer. It checks the deals and the player's history for moves and sales while Quality was off. The file has format 3 while a club has a plan. Older versions then leave it alone. If the entry is damaged, a message says so, and only these plans rest until the career is opened again. The entry and the plans in the file stay as they are.

Each payment first leaves the buyer's transfer budget. `FinanceOperation` credits yours and adds the receipt `[QP:owed:<deal>:<number>:<left>:<sum>]`. Without that receipt both budgets go back. Even during the booking the entry for zero says which payment to look for and whether it came from a sale. With the receipt, `Recover` takes it off the debt once. A sale comes before the payment of the 25th.

For contract terms the page asks `PlusContracts`, `PlusPlaces`, `PlusClauses`, `PlusLoans` and `PlusTerms`. It is drawn when it opens, after a day or a signing, and when a setting of Quality Plus or the chosen player changes. A new contract goes through `PopupCreator.ShowOffer`, as from the player's page. `ContractRenewals.WhyNotAlone` says when that isn't possible. A promise from Talk only keeps someone out of the bulk window, as the game itself never asks for it before an offer. `InboxWindow` ignores what it is opened with, so for an email the page opens the inbox and then calls `ShowWithoutTurning`. A bid's email is found by the id of its `ContractOffer`.

### Loans with an option to buy

`AiRosterLifecyclePasses.TickPlayerContractExpiries` ends every loan with `ContractEngine.EndContract` and the reason `ContractExpired`, also one the game held back for a tournament. That function first takes the player out of the team and then looks for the parent club. So `LoanEnds.Ending` runs before it. `PlusLoans` signs the player with `CreateNewContractPlayer`: full-time, at the team they are in, with the owner in `TeamOutput`. Nobody moves, and the loan is gone. The game's function is then skipped, but only if the player really has that contract. After any error the loan ends as usual.

The fee and the price go through `FinanceOperation` with a receipt each, first the contract and then the price. `CreditSellerOfUserPurchase` pays the owner. If another club buys, its `TransferBudget` goes down as in the game's own transfers. It compares the price with `GetTransferCost` without the contract length, because `TransferCost` is far lower on a loan's last day.

The fee can only be paid until two days after `StartDate`. Otherwise you could switch QP Contracts off, wait to see what the player is worth, and pay later. `CreateNewContractPlayer` skips the join cooldown and `TransferLockUntil` for someone who stays at the same team, so `PlusLoans` sets both after buying. The game's clubs leave out players with either when they look for someone to bid for.

An offer page can't tell the game about an option, so `OfferPages.Sent` says which offer came out of it, and the option is kept under its id. A bid of another club keeps its id until the loan starts. Yours becomes a contract offer with a new id, and the contract page carries the option over. Only an option with `Agreed` counts, and for your own players only the page sets it. The option belongs to the borrower's entry, while the parent's terms are parked beside it.

### Buying a core

`RosterBuyout.Execute` moves players, points, contracts and money at once and can't be undone, so Quality never changes or repeats it. `RosterBuyouts` in the library asks before two clicks: `RosterBuyoutWindow.OnSend` and `RosterBuyoutEmailActions.Confirm`, the only caller of `Execute`. `Execute` takes the offer off its list before anyone moves. So a sale only counts if the offer is gone and every player in it is at your club.

`BuyoutPages` takes over `OrganizationWindow.OnBuyoutRosterClick`, the only way to the game's window, and opens `CorePage`. `BuyoutPages.AddButton` puts a button in the bar at the top on that page and on the club's Squad page, for the clubs where `RosterBuyout.ButtonFor` isn't `Hidden`, and keeps the game's `_buyoutBtn` hidden meanwhile. The page's Withdraw asks through the game's `OrganizationWindow`, which also works while another page is on screen. If the page can't be drawn, it goes back, calls `RosterBuyoutWindow.Open` and shows the game's button again until the page has been drawn or the career is closed. The page works nothing out itself: price, wages and releases come from `RosterBuyoutQuote`, the chance from `RosterBuyoutWillingness` and the refusals from `RosterBuyout.GetRefusal`. `RosterBuyouts.Send` checks what the window checks and calls the game's `CreateOffer`. The window only warns about a transfer budget that is too small, and `Send` allows it, but the page keeps its own Send grey then. Which sponsors follow is fixed for each month, so the bid has the ones that were shown. For an open bid the page takes the players from the offer, not from today's five, and passes its sponsors through the game's `StillFollowing`. Without a record it shows no answers, bonuses or promises.

Twice the value is only the end of the slider in the game's window. `CreateOffer` takes any multiplier and saves `Price` and `WillingnessPercent` in the offer, `TickDueReplies` rolls against that percent, and `Execute` takes that price. Nothing works them out again. So for more than twice the value `RosterBuyouts.Send` lets the game create the offer and then only sets the percent, which `CoreBuyouts.ChanceAt` works out from the game's chance at 2. The slider ends earlier if the price, together with the seller's budget, would no longer fit into an int.

The game forgets a bid once the club has said no, so you could bid again at once. `TickDueReplies` calls `SendDeclineEmail` with `NotWilling` only after its failed roll. A bid it can't settle any more comes with another reason, and a withdrawal or a letter that runs out sends nothing. So `RosterBuyouts.TurnedDown` tells of a real no, on the day thread. While **Buying a core** is on, `CoreBuyouts` notes its day for the club in `CoreRefusals`, in the file of Quality Plus, and `WhyNot` refuses a new bid there for 60 days. If the game's function can't be changed, there is no wait. A version without it skips the list, and leaves it out when it saves.

If asking a player fails while the page is drawn, it discards all the answers and blocks Send. Changing a tick asks everyone again.

To find the open page, `ModPages.Tick` reads the window's name once and takes the first registered page with that name. While a career closes, `GlobalValues.Reset` clears your club and the day before the pages are gone. A page drawn then fails, and so does `OrganizationWindow.Renew` after `GoBack`, so `ModPages` draws nothing without a club.

A page's button on the left is a copy of the game's button above it. The copy loses its `Indicator`, or it would show the red mark of the other page.

`CoreBuyouts` keeps a record for each bid sent with the switch on, under the id of the game's offer. A bid without one is the game's alone. `PlusCharacter.JoinsCore` holds each player's answer. After each day, a no ends the bid through `RosterBuyout.Withdraw`, which also closes the letter. The contract lengths are kept with the bid, so they stay as shown. An error while the players are asked, at Send or at Confirm, counts as a no, and so does a bid that is now for other players.

`Execute` first releases bench players if you would have more than 10, and their severance comes from the operating budget, like the bonuses. The game doesn't check it, so `CoreBuyouts` asks `RosterBuyout.ComputeReleases` and counts both.

The game gives everyone the months they had left. Quality only moves `EndDate` for those who asked for more, then starts the terms and pays the bonuses with a receipt each. A bonus that didn't get into the books is tried again after the next day.

With a payment plan the game's offer holds the whole price all the time, and `WillingnessPercent` is the chance at the plan's worth, from the same `ChanceAt`. `RosterBuyouts.PaysNow` names the part up front just before the sale. `BuyoutConfirmPatch` puts it into `Price` as its last step, so `Execute` checks, books and passes on only that part, and the finalizer puts the whole price back first of all. An error before the sale stops it. `PaymentPlans.Objection` finds the plan also while Quality Plus is off, because the game would take the whole price then. During the sale `Execute` splits the first part among the players as their fees, so `ContractStarted` gives each one their part of the whole price. `RosterBuyouts.Bought` starts the plan. After an error that stops Quality Plus the bid is withdrawn, as its plan may not have been saved. If the sale was done but the start of its plan was lost, `DropBids` finds the part up front in the game's books and starts the plan from that day. The game starts a bankruptcy when all five budgets together are below zero, so neither the part up front, with the severance and the moving bonuses of the same click, nor a monthly payment may bring them there.

For one player it is the other way round: the game's bid holds only the part up front, so the game itself checks and books just that. While the club answers, `Negotiations.CountsAs` puts the plan's worth into `TransferPrice`, and that of the bid before into `PrevTransferPrice`. `CountedBidPatch` is the outermost patch of `CreateSigningTransferEmail`, and its finalizer puts both numbers back, also after an error. Each offer in the contract talks has a new id, so `PaymentPlans` finds them by player, club and part up front until `ContractAgreed` gives the id of the deal. In `ContractStarted` the part up front is paid. Then the whole price goes into the same offer for the history, and the plan starts. If Quality Plus was off on that day, `FollowDeals` finds the deal in the player's history later. For an open bid it stops at the player's last move to the seller, as you may have bought them from that club before. On the page the cards are worked out from the plan you made yourself, which is kept while one of them is picked. Without Quality the player simply comes for the part up front.

`NewContract` sets `TransferLockUntil` to 180 days, but the game ignores that lock with 6 months or less on the contract. `Offers.ClosedToBids` covers those. A sale to a friend's club is no bid, so `PlusSale` asks `CoreBuyouts.IsKept` itself.

### Selling the academy roster

`RosterSales.Sell` in the library moves the players in one day. It checks everything first, and with `Moved` false nobody has left your academy. The money is booked once, from the buyer's `_transferBudget` to the ledger of your academy, and without it nobody moves or is released. Then each player signs with `CreateNewContractPlayer`. Before each of them the buyer's weakest player is released if `AiMarketRules.CommittedSquadSize` would go over ten, so there is also room for those who come back from a loan or have agreed to join. Those contracts carry a part of the price for the records. If the game doesn't let someone sign, they stay, their part is paid back and an error is logged. Nothing else is put right: if a budget or a squad doesn't fit, it logs an error.

While `RosterSales.Playing` finds a tournament for your academy or the buying team, the sale waits and looks again each morning. A tournament counts from its qualifier, because its field is final then, until the team is out. The game's `TryGetTeamActiveTournament` isn't enough: it gives only the first tournament a team is entered for, also one that hasn't begun. Your academy leaves the tournaments it is only entered for once the players have moved, so it keeps them if the sale falls through.

The contracts stay in the players' history, and `RosterSales.IsSale` knows them by their id. If the career was saved after a sale and Quality's file wasn't, the day, the buyer and the price come from there. A sale is also written to the file if the option is switched off before the next save.

For three players or more, `DataStandings.MoveResults` gives the academy's results to the buyer and retires the buyer's own, as in the game's buyout. So a buyer can also fall in the ranking.

`RosterSale` looks after the day has passed. An open letter comes first, then your own offer, then the weekly chance of a letter. Every check runs again on the day of the move. While one of the two teams plays a tournament, the move waits for the next day.

`RosterSaleOffer` has the button. It isn't a `PageButtons` button, because the club's own page has no name there, so it looks at the team of the open window. An offer notes its day in `Again` and draws the first day for an answer, 2 to 7 days later, in `ReplyFrom`. From then on it looks for a club each morning, as buyers can be in a tournament. After 14 days it gives up. `RepliedOn` is the day of the letter or of the no. The four months between letters don't hold up your own offer, but its letter counts for them.

After your yes `Offers.ClosedToBids` keeps other clubs from bidding for those who go, with release clauses too. A clause that was met before is held outside the game's talks, so `Eligible` asks `PlusClauses.BidFor`, and the sale ends.

The file notes the club of the last letter or offer. If you have another club, `LeaveClub` ends both, right after the move or once the option is on again. The 12 months without buying back end for players who are at your new club, because they would refuse a new contract there. The fee is a `TRANSFER` in the academy's books. QP Finances doesn't count those as income, nor `ACADEMY_TRANSFER`, which moves money between the club and its academy.

All of it is in a file of its own beside the career's other Quality files. On loading, everything dated after the career's day is dropped, because it hasn't happened there: a letter, a sale, a wait or an answer. An offer whose answer is dropped is open again. If the players of an accepted letter are already at the buyer, the sale is only written down. A damaged or newer file is left alone, and nothing happens then.

### Which contract a set of terms belongs to

`MemberContract.NewContract` copies the offer's `TransferDate` to `StartDate`. A renewal does this too, but skips adding the offer to `History`. So `CurrentOffer`, the last item there, can still be the old signing. For terms in use, QP Contracts checks the person, the club, the start day and the offer id.

An agreed deal has no fixed start day. `ContractEngine.TickDueTransfers` holds it back while one of the clubs plays a tournament or before a big event, and `StampActualMoveDay` then writes the real day into `TransferDate`. So QP Contracts knows a waiting deal by the person, the club and the offer's id, and takes the start day from the contract. The deal waits while it is active in `DataOffers.ContractTransfers`. A finished deal stays in that list as inactive, and a cancelled one is taken out. That is how a renewal that began while Quality Plus was off is found: the contract has the offer id from before the renewal, and starts on the day of that finished deal. If two finished deals fit, the terms end.

The academy is a team of its own. The Squad page moves a player with `RemoveUser` and `AddUser`, and `DataOffers.MoveSellerSide` changes the teams in open deals, but the contract stays the same. So the club is always the one `DataTeam.ResolveOwningClub` gives.

A loan replaces the contract. `ContractEngine.EndContract` calls `DataTeam.RemoveUser`, which clears `TeamId`, before `LoanEngine.ProcessLoanReturn` signs the player back. The return offer gets the borrower's id in `TeamOutput`. Quality parks the parent terms against that exact loan and moves them to the new start day only during a real return. `GameEvents.ContractStarted` runs inside the signing, so even a save before the next frame sees the change.

On opening, on switching back on and after each day, Quality checks the entries in `Mods/eskimodev.quality.plus.json` against the game. A mismatch ends the terms, and a loan that began or ended unseen is one. The player gets one message, except after a release or a contract that ran out. Contracts start on the day thread, so one lock covers the entries, and departures during a day wait for the check after it. So does the check for switching on during a day.

A payment id counts for one person and contract. It is checked against the file and the descriptions in both the club and academy books, and a payment that isn't in the books afterwards doesn't count.

Switching off during a career freezes the entries, and saves keep writing them as they were. In a career opened with either switch off, or without a yes, the file stays untouched. One exception is **Not here** with QP Contracts on. If a clause bid still matches the contract, the game gets the bid or your renewal back and the next save clears the bid from the file. The contracts stay inactive throughout. A newer or damaged file stays untouched, as it does after an error.

### Whether a career uses Quality Plus

`QualityPlus.IsOnHere` requires the main switch and a yes for the open career. QP Contracts, QP Personality, QP Finances and the CSWC each also check their own switch. The Nations Masters requires the CSWC. `IsOnlyOffHere` is only for texts that say why something rests. `PaymentPlans.OwedNow` has the sum for the question and reads the plans without starting them. So does `PaymentPlans.CoreAtRisk`, for a bid for a core that is still out. `JobAtRisk` reads the saved cup file without opening it and finds a national job whose squads can still be chosen.

Cup squad selection reads the current relationships under Personality's lock. For the Nations Masters and May Cup, the player ID and edition year give a repeatable draw. About one in ten players with a self-leaning Word trait declines. The CSWC and January Cup skip this check.

The January and May Cups share an optional switch and require the CSWC. `CupBook.Ahead` holds the January Cup offer while the CSWC is still running. Both small cups use rounds 7 and 8. If both rounds fall on the same day, calculating a semi-final leaves a coach's final waiting for a separate choice. National duty uses the locked squad through the final day, including a final already in the archive.

Each cup edition in the file has its own `CupFormat`. Without that word it is an older one: squads of five, and 16 countries at a CSWC. A CSWC of 32 counts its qualifier rounds as days -2 and -1, so the day numbers of older editions keep their meaning. The file's `Format` is 2 once it holds anything an older Quality can't read, which then leaves the file alone. `CupSquads.Playing` decides who plays a match, for live and calculated ones alike. Starting points are given once in a career, by the strength of each country's five, and `CupBook` adds them wherever ranking points are read.

`PlusCareer` keeps the answer in `Mods/eskimodev.quality.plus.career.json`, with the slot and the `WorldSeed` it was given for. It only counts if both match the open career, and a seed of 0 never does. The file is written once there is an answer. A newer one is never written over, so an answer given over it only counts until the career closes.

- A slot id is a random number from 10000 to 99998 and the name of the career's folder. `SlotController.AddNewSlot` sets the slot and draws the seed long before `GameEvents.CareerOpened`.
- The game itself never copies or moves a career to another slot, except that `CloudSync` can put a downloaded one in a new slot. Then it asks once more. Saving and `SlotController.Restore` keep the slot.
- An old save without a seed gets one while it loads, and keeps it from the next save on. Playing never changes it.
- The first `CareerOpened` handler of Quality Plus puts the contracts of the career before to rest, so that nothing of it is left when the next one asks. The game goes back to a backup only from the main menu.

The question waits with `GamePages.WhenFree`, and `DayAdvance.Before` holds the day while it is open.

## Shop

`ShopItemView.Init` checks both owned and installed basecamps. At 1, 2, 3 and 4 stars the last gear on sale was 1.2, 2.2, 3.2 and 4.2 in every category. `ShopRules` counts in tenths. The game lists 50 paid items per category and ten per page. A prize above the shop's level still counts as installed.

`ShopWindow_v2.Sort` applies the filters and sets page zero. After that, QualityLib finds the best unlocked item in `_dataItems` and calls `SetPage` with its position divided by `ItemsPerPage`. It leaves All and Favorites alone. No page goes into the history.

`ShopItemView.AddToCart` calls `DataShopItems.AddToCart`. The cart event can refill the card before the call returns, so the hook remembers the item first. `RemoveFromCart` takes the tick off an item, but `ClearCart` leaves it. So while any shop shortcut is on, QualityLib takes the ticks off in `ClearCart`, and an item starts without one in `AddToCart`. Loading a save brings back the cart in order but loses the ticks. Best unlocked puts them back on upgrades that came with the save, except where the player has changed the tick since.

`ItemReward.Claim` calls `AddToOwned` and leaves the cart alone. `BuyBucket` charges for an item you already own and installs ticked items without comparing levels. So while any shop shortcut is on, `ShopCart.Tidy` runs before `PopupOrder.Renew` draws the rows and before the cart is filled. It takes out items you own, and automatic picks once the slot has something at least as good, owned, installed or added by hand. Other items added by hand stay. They only lose a tick the player didn't set, from Auto-install from the start or from before a Clear with the shortcuts off. That happens once, if something at least as good is installed or ticked by then, or the player ticked another item for the slot. A row reports a click to `PopupOrder.MarkedAsAuto`. An item whose tick the player changes there or with Auto-install all counts as added by hand from then on, also one from a save or from the button. How an item came into the cart is remembered until the career is closed, and isn't saved. The options menu can open over ORDER, so switching a shortcut on there draws the order again.

`PopupOrder.Renew` runs on opening, changing the cart and ticking a row. The scroll view has a fixed height, so it grows separately from the window. When short, the game disables the whole footer. Only Clear ignores that group. Purchase still calls `Confirm`, which calls `ShopEngine.BuyBucket`, then the button closes the window.

The game's Auto-install label gets its light letters from a TextMeshPro text style, which puts a tag around the words. Copies of it keep `richText` on. Without it the tag itself is shown. The names of skipped categories are read from the shop's tabs, because `GetShopItemTypeName` gives the word for one item.

Before `BuyBucket`, QualityLib remembers a new camp above the best one owned or installed. After the purchase it checks that the cart is empty and the camp is owned. On the shop page it waits for ORDER to close, then checks for upgrades once. Show items uses the same code as Best unlocked. Neither calls `BuyBucket`.

With the free starter basecamp the new camp has an ordinary tick. Left unticked it becomes yours but the starter stays installed, and the next camp gets no trade-in. So Auto-install from the start ticks camps too. With a trade-in the tick is fixed on. The game takes the old camp back and books the credit and price separately against the operating budget. A free order drops only the price, so the credit is still paid in.

## Fixed monthly costs

Wages are the only cost the game books every month. On the 1st, `UserEventEngine.CheckEvents` takes the `Salary` of everyone in the main team and staff, the CEO included, from the club's `WageBudget`. That is the list `GetFirstTeamPayroll` gives, but its code is compiled into `CheckEvents`, so a hook on it doesn't see payday. The academy follows, as described under [Offers](#offers).

`FinancesEventEngine.FinanceToBudgetMap` says which budget pays for what: `TRANSFER` for transfer and loan fees, and `OPERATIONAL` for travel, hotels, the shop, ended contracts, events and fines. Those are all booked once, when they happen. Nothing in the map uses `MARKETING`. **How long the money lasts** therefore only counts wages.

Quality's Home panels with a state, such as this one, are checked again on the frame after a budget or squad change while Home is open.

They are also checked at the end of each day, after the `DayAdvance.After` handlers. `MainWindows.NextDayEvent` fills an open Home while the day is still being worked out, which is before **Loan watch** looks at the day's matches.

## Sponsors with QP Finances

The game pays sponsors in `SponsorsEventEngine.SendPassiveIncome`, which `NextDay` calls on the 20th, and only those for which `HasAllCompletedQuests` is true. While `Finances.IsActive`, a hook skips that function and `Finances.Settle` pays after the day instead, with one `FinanceOperation` of type `SPONSOR` for each sponsor.

- **Once a month:** each booking ends with a tag that has the sponsor and the month. The deal notes the month too, but the game's books are asked first, because the game writes its file before ours. If the game paid that day itself, because Quality was missing, its booking has the text `SponsorshipRevenue`, and sponsors with all goals completed aren't paid again.
- **An open last day:** the game saves before the `DayAdvance.After` handlers run. If such a save is opened with the option off, `Refresh` settles that day first, because the game's own payment was skipped.
- **The bonus:** `SendMonthlyBonus` has its sum worked out inline, so a hook on `ComputeMonthlyBonus` would never fire. The hook halves `_monthlyBonusRange` before the call and puts it back after it. The letter and the booking then agree.
- **Yes or no:** `ReturnAnswerSponsor` returns a pair, which can't be hooked safely. A no arrives in `UnavailableSponsor`, where `Negotiations.SponsorAlwaysSigns` can turn it round. A yes arrives in `ContractSponsor`, where a hook sends it to `UnavailableSponsor`. The draw comes from the career, the day and the sponsor, so both give the same answer. If another mod turns that no round, the sponsor arrives in `ContractSponsor` a second time and signs.
- **The game's goals:** `SponsorQuest.OnQuestCompleted` is skipped once `Quest.Current` has reached the target. Switched off, `GoalsBack` calls it for each of those. The cheat calls it before the target is reached, so it still works.
- **The file:** `Mods/eskimodev.quality.finances.json`, with a format number, the `WorldSeed` and the last day that was settled. `Rests` says that it was off since. The dates then move, and nothing is paid for that time. `DaysOn` counts the days of each month it was on, for merchandise and the audience payment. Off and on again on the same day changes nothing. A file that is damaged, newer or from a later day is never written over.

### The Sponsors page

`SponsorsPage` fills `GamePart.Sponsors` for My sponsors and Offers while `Finances.IsActive` outside the tutorial. Both use `Finances.Sights` and the same `Finances.Choose` as the email.

- **Overview** leaves the list to the game. All three tabs use `PageSize` for their position and scale. After `ChooseOfSponsors.ChooseSponor`, `RenewStatus`, `Init` or settlement, the card is drawn again, even if it has to wait for a match to end. The card catches clicks within its edges. The game's tabs, details, Offer and Fire are hidden only after drawing succeeds. Ask, Fire and Claim call `ClickOffer`, `ClickFireSponsor` and `SponsorQuestView.Claim`.
- **Preview** adds the candidate to the list for `Bases` and uses `GoalsFor`, `Fit` and `BonusOf` for 12 months on Safe. While you search, it keeps the year's event count and the players it looks through for the country goal. It checks the squad and sponsors again each time. A signing always reads everything afresh. `Wants` gives today's answer. The answer day has its own draw.
- **View contract** and My sponsors read the last payment from the tagged bookings only once the deal has paid. A renewal keeps that payment. The window asks `Room` for what can still be paid. Only dark club logos get a light background. The dates under the line are measured in the game's font so they can sit under their marks without touching.
- **The shirt** is a 3D model behind the interface, so hiding the game's page doesn't hide it. `SponsorShirt` moves it with the game's `ShirtController.UpdatePosition` and `SetViewScale`. The game skips a shirt that is already on screen unless it is told to turn it to the front. The game also places it a moment after the page opens, so ours follows for a second and a half. After that the game turns it by itself, 30 degrees a second, so half of the sponsors are on the side you don't see. On return to Overview, even after switching finances off, the shirt comes back only if no sponsor is selected.
- **The colours** of a card come from the logo: the strongest hue in a copy of 24 by 24 pixels, darkened until white words can be read on it. Logos without a colour get slate.
- **The arena** behind an offer is `major-arena.jpg`, which Quality already has for its cards about a Major.

### Fans, popularity and stickers

Fans don't exist in the game. `FanBase.cs` keeps them for every club with a team, in the same file. Their first number comes from place and popularity, 40% of them loyal. On the 1st, `CountMonth` reads the matches of the month that ended and moves them once:

- **Stars:** the club of everyone with a popularity of 70 or more is noted. If one above 80 is somewhere else a month later, up to 5% of the casual fans leave the old club and as large a part joins the new one.
- **Titles:** 5% more casual fans for a Major, 2% for tier 1 and 1% for the others.
- **Viewers:** the last six months are compared with the six before, for at most 8% up or down. Early in a career both halves are shorter, and nothing happens before there are three months in each. The month a career starts in is left out.
- **The brake:** new fans are multiplied by 1 - fans / 15 million.
- **Merchandise:** $0.02 for each loyal fan and $0.004 for each casual one, booked as `SPONSOR` with a tag for the month. The finance report of the 1st is written before that, so it shows up in the next one.

The page Fans is a `ModPage` below Finances. It reads everything through `Finances.FansNow`, which changes nothing. `CountMonth` notes your club's fans and what moved them in `History` in the same file, for the count and the twelve months before it. A file without it starts with the next count. `Past` has the same numbers for every club, without what moved them, and becomes the curve after a move. Only the largest change of a month gets a mark, and a slump of several months gets one. The curve is one picture, made again only after a count. The starter banners reuse Squad's flags, portraits and name colours. The red light of the stage takes the colour of the club's logo.

The game only moves a player's popularity in `UserEventEngine.ApplyMonthlyPrPass`: a point down each month above `GetPrFloorByRating`, and a gain each quarter in computer clubs. That stays. `MoveFame` runs after it. It ranks the players by their club's viewers, matches as MVP and places, and moves everyone up to three points towards the popularity of that rank, never above `GetPrCeilingByCareer`. Every point somebody gains is one that somebody else loses, so the average of the world is what the game made it. Players at 80 or more with a ceiling of at least 95 don't fall there, and can get back a point every second month.

`StickerMoney.Build` makes a payout once for each club and Major. Its sums are inline, so a hook on `AmountFor` or `MatchesWorth` would do nothing. The hook runs after `Build`, only for your club, and replaces every copy of the sum: `Amount`, `Remaining`, the amount of each match and the stickers. The payments, revivals and the last sale are the game's own. A payout that exists isn't built again, so it ends by the old sum.

### Prizes, the audience payment and the rescue plan

`TournamentEngine.CreatePrizeFundFinalList` calls `PayUserTournamentPrize` for the player's main team and academy, once for each tournament. That books the `Money` of the `TournamentFinalData` row. A hook puts the club's part there before the call, adds the players' part to the text, and puts the whole prize back after it. Everything else that reads the row, such as emails and career earnings, sees the whole prize. Computer clubs are paid elsewhere in that function and keep theirs.

- **Morale:** `CountEvents` sees each finished tournament once. Those with a map there get one step with `FinancialBonus`. `ApplyMatchMoodShifts` gives one step for a win, and up to two more against a better team.
- **The audience payment:** booked on 2 January as `SPONSOR`, with a tag for the year.
- **The rescue plan:** `CheckRescue` runs after the sponsors have paid. The advance and its parts are `SPONSOR` bookings, because `CREDIT` belongs to the operating budget, which can't pay wages. For lower wages the game pays as always, and a fifth of what it booked that day comes back as `WAGE`. Every booking has the day of the email and its number in its tag. An answer also looks for the tag of the advance, so an older file can't bring a second one. None of this counts as income for the shared limit. For payment plans, neither the advance nor the audience payment is regular income.
- **Morale at lower wages:** one step with `PromiseFailed` through `ApplyMentalShift`, where the game lets some characters shrug it off.

### Another club

`Finances.ChangeClub` listens to `ClubMove.After`. The day was settled for the old club by then, so it only changes what the file says, and the next day is an ordinary one. That way a payday right after a move isn't missed, and none comes twice.

- **Ends:** the deals, `Extras` for the shared limit and `DaysOn`. The books of the new club begin empty, so the limit starts with its regular income. A sponsor that both clubs share gets a new deal too.
- **Sponsors that were asked:** `AwaitingResponse` goes back to `Available`, because `ContractSponsor` signs for the club you have on that day. With the option off this stays as the game has it.
- **The rescue plan:** the answer becomes `Ended`, and its day stays for the 24 months. `TakeBack` takes the rest of an advance from the four sums the computer runs the old club with. `Since` is the day of the move, for the first 60 days.
- **Moved while it was off,** or with a file older than the save: `Settle` finds another club in the file and starts anew without a payment for that day. The old club then gives nothing back.
- **The starting budget** is still `ClubBudget.For` alone. It counts on no bonus and no sponsor. Six months of wages are above the two months where a rescue plan is offered.

## Organization on Home

`HomeWindow_rd2.Renew` fills this part in two steps. `SetupAlerts` makes two lists of lines, and `SetupOrg` destroys the old `HomeTeamAlert` objects and makes new ones in `orgRt`:

- **Above the portraits** (`currentOrgAlerts`): fewer than five starters, a budget below zero, open promises, training (`GetTrainingMessage`), and staff who aren't well. Each new line goes to the top, so the last one in the list comes first.
- **Below them** (`_currentTeamAlerts`): a starter who is away, sick or injured, has a low mood or poor health, or is out of form. Only the first of these is shown for each player. If there are none, it says that all players are in good condition.

A portrait (`HomeTeamMember`) gets a red or yellow ring from its player's line, and a white one without.

**Squad ratings instead of the squad pictures** hides `orgRt` and its title, and puts copies of the line objects around the table. It doesn't move them, because `SetupOrg` fails on a line that is already gone. The words and colours of the lines are part of what decides whether the panels are drawn again, so they follow when the game fills Home on the same day. If a part isn't where it should be, the game's own view stays and the log says so once.

## Matches on an arranged Home

`HomeMatches` draws the middle of Home again for fixed places. It shows the matches that `HomeWindow_rd2.SetupMatches` shows:

- **Today** is `GlobalValues.TodayMatches`. The game only makes rows for the ones that aren't over. Quality keeps those that are and shows their score. Names come from the game's `Abbreviate`, and stages from `EmailsDatabase.GetMatchTypeName`.
- **The featured match** is the main team's first match that isn't over, or else the one with the most ERS points of both teams together. The academy doesn't count for this. Without one, Quality looks for the club's next match in the brackets, because the game only makes a match on its day.
- **The results** are `recentMatchesList`, which the game has already filled with the last days and draws from the end. So nothing goes through the matches of the whole career.
- **The MVP** is in the row of every final or grand final in that list whose tournament is over and has an MVP. `HomeMvp.ResolveBannerMvpId` reads `DataTournament.MVPId`, which stays with the tournament, but answers for each of its matches, so Quality only asks for `FINAL` and `UB_GRAND_FINAL`, as `SetupMatches` does. A tournament has one of them: the grand final is never played again. Quality draws the players through `HomePanels.DrawFinal`. The numbers are the game's total for the tournament (`PlayersStats`), read once for each final. The game's own page keeps its news about one final, because the final's row is in another part there, and `SetupMatches` works out how many results fit from the height of the news. Without `HomePanels.DrawFinal`, that news is above the results: `SetupMatches` moves its final to the end of the list, so it is the first result.

The camera sign is only there if `MatchWatch.CanWatch` says so, and calls `MatchWatch.Start`.

A list that is higher than its place scrolls. `ImageLoader.Init` loads a picture at once, also where nobody can see it, so rows and lines of matches are only drawn when the player scrolls to them. `Panel.DrawSeen` checks that in every frame.

On an arranged Home, **Loan watch** looks at the loans each day if the layout has its panel, whatever its own switch says.

## An arranged Home

When a mod calls `HomePanels.Arrange`, a layer (`HomeGrid`) lies over the three columns of `HomeWindow_rd2`. It has two pages of three columns with four places each. A place is 520 by 200, and its position comes from the page's own columns. The next task and the tournaments above stay as they are.

- **The columns** turn invisible with a `CanvasGroup`, but stay switched on. `SetupMatches` works out the number of recent results from the middle one, and uses all of its parts without a check.
- **The game's own parts** are never destroyed. `orgRt` with the key events, the ranking, the practice matches and the upcoming tournaments move into their places. One that isn't on Home waits on an invisible shelf.
- **After every `Renew`**, also while days are skipped, the parts are put in order again, as the game has changed their heights and switched some on. The panels are only drawn again when something they show has changed.
- **The lights** behind the featured match go out. One frame after `SetupMatches`, `SetFeaturedLights` checks whether `featuredMatch` is switched on, and turns them off itself if it isn't.
- **The second page** is drawn when it is first shown.
- **Columns that scroll** are the other way to arrange Home. A saved layout then starts with the word `scroll`. Each column is a `ScrollRect` of its own, there is only one page, and a panel is drawn once its column is scrolled to within a place of it.
- **The mouse wheel:** Unity gives it to the list under the mouse, also when that list is at its end. The lists on an arranged Home therefore have a `scrollSensitivity` of 0, and `HomeGrid.Turn` decides. A list that can still move that way comes first, then its column. With fixed places the page turns, but only with a new turn of the wheel. The game's own lists get their speed back when Home isn't arranged.

Until the player has changed something, the layout is worked out each time and not saved: the one to start with, and on the second page the other panels that are on. The first change saves what is there then, so **Loan watch** is there without loans too.

When Home isn't arranged, in the tutorial, or if a part can't be found, every part goes back to its old parent, order, anchors and size. `Renew` then runs once more, so the game fills its own page. The columns are found once for each page object, before anything moves, because the parts in them lead there.

### Another shape of screen

The game's canvas scales with the screen, and sizes on it are for a screen 1920 wide. `LineDrawer` works out the scale as the smaller of the width and the height, each divided by the one in `CanvasScaler.referenceResolution`. So another resolution of the same shape changes nothing in the units of the canvas. On a wider or narrower shape, the canvas has more units across or down, and the columns can move.

- **`PageSize`** compares the size of the open page in every frame. When it has changed and then stayed the same for a frame, the page is drawn again. This covers Home, mod pages and parts of the game's pages.
- **An arranged Home** puts the game's parts back for a moment, because its columns can only be measured with them in place. Then it arranges the page again. The page shown and how far the columns are scrolled stay.
- **The edit mode** goes on, and undo still works. A drag ends as soon as the size changes, and the panel goes back.

### The edit mode

`HomePanels.Edit` opens it (`HomeEditor`). It is one object beside the layer, and closing destroys that object.

- **Clicks** land on a clear layer over the places, so the panels don't get them. Quality reads the mouse itself in every frame, and turns it into the units of the layer.
- **While a panel is dragged**, only what is already drawn moves. When the place under it changes, `HomeLayout.Drop` works out the new layout, always from the one before the drag. The setting is only written when you let go.
- **The page turns during a drag** with the wheel, at the top or bottom edge and over a dot, all through `HomeEditor.TurnPage`. From the press on, only the edit mode reads the wheel. After a turn, the edge does nothing until the mouse has left it, and calling the drag off shows the page it began on.
- **After a change**, only a panel that is new or has another size is drawn. **Today's matches** is drawn again too when the featured match comes or goes, because it leaves that one out while it has its own panel.
- **One screen or columns that scroll** is part of the layout, so undo covers it. After a switch the edit mode is built again, as its outlines are drawn for one of the two.
- **In columns that scroll**, all panels are drawn while Home is edited. The outlines are in a box for each column, which cuts them off and follows the column in every frame. Points on the screen are turned into places with `HomeGrid.ScrollOf`.
- **The cards** are copies, so the game's own parts stay on their shelf until the panel is let go on Home.
- **Continue and skip** both call `CalendarController.ClickContinue`. Quality stops it while Home is edited.
- **If Home is filled again** and its panels are drawn anew, a drag is called off and the edit mode goes on with the new ones. Another page, a day that starts or an error closes it. A panel in the hand goes back to its place first.

## Closing the academy

`CloseOwnAcademyRefusal` and `CloseOwnAcademy` both read the club's operating budget after checking for deals. Just for those reads, QualityLib returns the total of all five academy budgets plus any positive club operating money. The game's deal checks and the cost shown in its confirmation still apply.

The game books the full fee to the academy. Before `SweepAcademyPurseIntoClub`, QualityLib uses `TransferAcademyFunds` to cover a deficit from the club's operating budget. The game sweeps a surplus to the club's unallocated money as usual. QualityLib clears offsetting academy balances when the total is zero, which the game would skip.

## Academy age

- `PlayerSquadCard` checks for age 24 in `CanSendToAcademy`. The game copies that check into `Init`, `HasAcademyRoomNow` and `MovePlayerToAcademy`. The cheat caps the age read for that card at 23 on that thread. Birth dates stay the same.
- `TransferOfferPopup.ResolveSendBlock`, `CreateTransferOffer` and `SendAgainTransferOffer` call `ContractEngine.RefusesAcademyDestination`. It asks `WillingnessCalculator.RefusesAcademyOutright`, as does `OfferResponseEngine.CreateSigningContractEmail`. The cheat skips that refusal in these calls.
- `WillingnessCalculator.Calculate` and `GetAcademyDestinationPenalty` still take age into account. Older players can ask for more.
- `MarketBook.MayJoinAcademy` asks `AiMarketRules.AiAcademyAgeCompatible`. Its limit of 21, or 23 when short of players, is lifted only for your academy.
- `AIAcademyOveragePass` checks for players over 23 itself. It skips user-owned teams before doing that, as do `AIContractRenewalPass` and `TryLastChanceRenewal`. All three stay as they are.
- `AcademyRules.MayJoin` lifts only the refusal in those offer calls, for one player at a time.
- `ContractEngine.AddToTransfer` drops a contract that would take someone from your main team to your academy, because both teams are yours. QP Personality therefore sends an ordinary renewal. After it starts, it calls `DataTeam.RemoveUser`, `DataTeam.AddUser` and `DataOffers.MoveSellerSide`, as `MovePlayerToAcademy` does. Contracts start on the day thread while the rest of the day still works with the squads, so the move waits until the day is over. `PlayerSquadCard.TryAdd` brings someone back from the academy with the same three steps and no contract.

## The psychologist

QP Personality keeps a separate `Words` section in the characters' file. It checks the version, club and last day as for the IGL. On opening it can finish one pending day. Days before the update, in an older Quality or with Personality off add nothing.

`GetAllPlayersAndAcademy` includes the bench. `DataStaffs.GetMyStaffByRole(StaffRole.Psychologist, true)` leaves out anyone unable to work. Each day adds one share of the time at today's Psychology level. All 21 durations divide the same whole number, so changing staff costs no rounding days.

`PersonCharacter.Trait` rules out blocked preferences. Of Aim, Roots and Voice, the largest score in absolute hundredths comes first. Ties follow that order. Word only decides what happens after a missed date. Each finding keeps its own word, date and psychologist. The email card draws just that day's findings for the club, with the player's face and what the word means. It checks Hide and neutral again when opened.

## The IGL

- The tick on Squad is `PlayerSquadCard.SetIGL`, which calls `DataTeam.SetIGL`. When the role is empty, `NormalizeIGL` calls `AssignIGLBySkill`, and that ends in `DataTeam.SetIGL` too. A hook on `AssignIGLBySkill` tells the two apart. A roster buyout chooses the five anew and can bench the IGL. A hook on `RosterBuyoutEmailActions.Confirm` tells that from a benching by the manager, so nobody complains about it.
- `DataPlayer.Rating` depends on who is IGL and is worked out each time. `CalculateTeamPower` doesn't. For the rating before and after, QP Personality sets `IsIGL` for a moment, without the game's event, and puts it back.
- A series of yours starts in one of three places: `MatchesEngine.ResolveSeries` when it is skipped, `MatchesEngine.FastSimulation` for the quick result and `PopupStartDebugMatch.StartSimulation` when you watch. QualityLib hooks all three for `GameEvents.MatchStarting`, and QP Personality writes down there who leads and which agreement holds, once for each match. A walkover uses none of them. With hooks of its own in Quality, the win report would take it for another mod that changes results and stop counting.
- After each day it compares the IGL of the last day with those leaders and with the IGL of the evening. The evening is written down in `DayAdvance.Before`, as the game heals and injures people before mods hear that the day is over. The game also saves before that, so a save opened later can still have its last day to settle.
- Falls in morale go through `DataUser.ApplyMentalShift`, where `StressResistance` can cancel all of one. Each change is saved as begun before the first fall and as done after the last. If a file says begun, nothing more is done for that change: no answer, no step back and no hold.
- A wage in the club's transactions closes its letter. Paying a new one gives each player at most one step, up to their old level, even after a good chat. A save with a day still to settle counts today's falls in `MentalStatus` by player and reason. On loading, a fall is skipped only if that count has gone up. An older save without counts treats any matching fall as already taken.
- An agreed price belongs to the club and the player's `JoinDate`. If either is missing or different, the price ends. Changing **Who has one** leaves it in place. Opening with Personality off clears a wish to leave only when its reason and expiry still match.
- All of this is in four sections of the characters' file: `IglTalk`, `IglBreak`, `IglSwitch` and `IglFacts`. Each is checked alone. A damaged or newer one rests and stays in the file as it is.
- The game lifts low morale by itself: `UserEventEngine.ApplyMoraleDrift` calls `MentalStatus.ShiftStatus` with one step and the reason `MoraleRecovery`. A hook there skips that step for someone who is at the level a change left them at. Every other reason goes through.
- Someone whose agreement was broken is refused through `Negotiations.Refuses`, `ContractEngine.AddToTransfer` and both kinds of roster buyout, where the game asks no player. They are asked again at `ContractEmailActions.Confirm`, as a yes can be older than the break, and on the last day of a loan with an option to buy.
- The talk window uses copies of the parts of the game's Talk page. Nothing is added to a real chat. The letters save only a plain sentence, and their card draws what somebody thinks, so **Hide** works at once.
- The list opens once the page the player is on, or Home, is free. A skip stops through `DayAdvance.Before` the morning after, once for the list and once for the reminder. The letters that ask something are registered with `EmailCards.RegisterQuestion` and stop every skip together with the other letters of players, until `Answer` in their section is filled.
- The wage for an agreed change is booked once the day is over, before payment plans look at the budgets. Until then `PaymentPlans` counts all five budgets without it, so paying off a plan on that day can't spend it.

## Shared work in QP Personality

Who played together comes from the ledger behind the game's ranking, `DataStandings.Ledger`, for every club. It holds the line-ups of the last 180 days. The first count reads all of them. Each weekly count then starts where the last one stopped, up to yesterday, and skips older rows by their date. No match is opened. Series that 0.21 had counted are taken over once.

A title needs an entry in `Ledger.Events` and the first place in the tournament's `FinalList`, so a qualifier is none. It goes to the line-up of the champion's last win there.

`Duos` keeps five numbers for each pair: series, wins, titles, draws so far and the day they were first seen apart. Pairs apart with under 10 series are dropped, others after 24 months. A friendship is a row of its own with a level, friend or best friend, and the first day of that level. A row without a level reads as best friends. How many friends somebody may have is checked when one is made, not when the file is read. The weekly count fades first, then makes best friends, then new friends. One index from player to rows serves every lookup. The draw comes from the career's seed, both ids and the number of the draw, so loading again gives the same answer. An open follow or join matter between those two players can delay fading. Ordinary deals still lock the partner cheat during talks. The starting pairs need the game's id and the birth date to fit. They aren't saved, only their removal is.

`Requests`, `Duos`, `Rivals`, `AcademyChances` and `Moves` each keep their own version, club and last day in the characters' file. They run in that order after the IGL is settled and before the letters go out. A save from earlier that morning can still have a day to settle. A pause moves open dates on. A gap ends open questions. A damaged or newer section stays unread. An error keeps the work so far and stops just that part until the career is opened again.

A step of morale belongs to the part that took it. Requests, Duos, Rivals and AcademyChances share one try per player a day through `ApplyMentalShift`, including a handover made on request. The same hook as for the IGL holds off ordinary recovery for four weeks. A return ends the hold and gives back at most one step, up to the earlier level. Counts of falls and rises on the day of the save let a replayed departure claim a fall already in the game once.

### Requests and release

- A request reads the last ten rows of `IglFacts`, each with the chance to win from before the first map. It keeps its own list of the series that count for it, as `IglFacts` holds only ten. The first series that starts after the day of the letter ends the time to answer.
- The hook that turns the game's requests to leave into notices holds back `BadStreak` while ten series are on record. Other reasons go on as before.
- An agreement made during a request keeps the request's id in `Asked`. It has no fee and waits a week at most, and the one step of the old IGL is booked with the change.
- `ContractEngine.FirePlayer` asks `MemberContract.ReturnPenaltyAmountSum` for the price, books it and ends the contract. A hook there halves the result only for that contract, on that thread, while Quality's own call runs. Quality books nothing itself. If the hook is missing or gives another sum, the letter opens the game's own release window.
- Before that call the 12 months without a contract are saved as begun, and after it as done. Afterwards Quality checks that the player has left and what was paid. If something is wrong, it writes one error to the log and never tries again. If a file says begun on loading, a player who is gone was released. One who is still there wasn't, and the letter stays open unless the money was booked.
- `Negotiations.Refuses` and the other places that ask about a broken agreement also ask about those 12 months.

### A friend who leaves or wants to join

`Duos` keeps who was with you on the last day and compares the next morning. A hook on `MemberContract.AddDeparture` records each player released during `RosterBuyoutEmailActions.Confirm`. A clause sale stores the id of the booked offer and checks the player's new contract for that id. A failed bid leaves the ordinary release rules in place. The new squad list is stored before anything is judged. After a gap the list starts anew.

During follow talks, `Offers.ClosedToBids` keeps other clubs from bidding, including the weekly clause search. Each attempt checks for existing commitments. A sale makes a `ContractOffer` and hands it to `ContractEngine.AddToTransfer`. It counts once the offer is in `DataOffers.ContractTransfers`. Then `CommitSellerSideAgreement` reserves the player. The game moves the player on the day of the deal and books the fee for both clubs. The section says "booked" before the attempt. On recovery it looks for a full-time transfer to the friend's club, and checks the contract when the player arrives. The decision after a release clause uses the same booking function.

The follow letter and the wage for more time use the same id, from the club, both players and the morning of the departure. On loading and before taking an answer, the game transactions and pending deals can settle an older copy of the question. The 26 weeks run from the payment day. The friend must still be at the club when time is bought and on each morning while it lasts. An open join letter keeps its own deadline independently of the pair setting.

The player is the sender when both friends are visible. Otherwise the board sends a generic subject and the card checks visibility each time it is drawn. The line before a release is added after `ContractFirePopup.Init` and also in the half-price confirmation.

Only one player at your club counts for a contract: a rival before a friend, then the level, the rating and the id. The wage and the star bar read that one. A postfix on `WillingnessCalculator.Calculate` raises the answer for your own team, and leaves a refusal of the game's alone. The game calls it for every club, so it returns early for the others.

A benching is read from the game's `BenchedSinceDate`. `Duos` keeps a row with that day, the friends the letter named and the day of the step. The letter is saved as sent, and the step's day is written before the step, so neither happens twice.

### Rivals and nemeses

`Rivals` gets its results from the weekly count of `Duos`, so the ledger is read once. It counts from its own first day and never looks back, and that day is written before the points, so an error can lose a week but never counts one twice. For each pair it keeps six numbers: points, the day of the last rise, its cause, finals lost in a row, who lost them, and the day of the last talk. Whether a pair can clash at all is drawn from the career's seed and both ids. A final is the champion's last win in a tournament that has an entry in `Ledger.Events` with the tier Major or T1, against the team in second place in `FinalList`.

The day of a defeat's cost, of a letter and of a talk is each written before the step, so loading can't take a second one. A nemesis is refused through `Negotiations.Refuses`, only for a full contract with your team and only by somebody who isn't yours yet.

The demand of a nemesis keeps its own date, and its notice is an ordinary one afterwards. **Review release** only calls `PopupCreator.ShowFirePopup`. The game books the price and ends the contract itself after its own Confirm, and Quality writes nothing down for it. The next morning finds the player gone and ends the question.

### Academy chances

`AcademyChances` keeps the ratings of the last ten official series itself, as `IglFacts` holds none. They come from `PlayerStats` over all maps of a series, in hundredths, and are written down on the morning it is counted. A starter who misses a map or a record has no rating for that series, which isn't a poor one. Nothing is worked out for the time before, so the first letter needs ten new series. A pause or a day with the setting off starts the ten anew.

Two players have the same role if both `MainRole` and `RatingEngine.ResolveRole` agree. Whether the writer could play is noted in `GameEvents.MatchStarting`, because the next morning can heal somebody. Each promise keeps the ids of the series that counted, so none counts twice.

`PlayerSquadCard.TryAdd` would move a player right away, so the answers only ask what it asks: `LanHoldingTheMove` and the ten places in a team. The step of morale and the notice go through the same functions as those of `Requests`. Once the notice is out, it is an ordinary one, and only its text comes from here.

## Quality's own screen layer

The options menu lives on its own canvas, above the game's. Screen buttons are in the game's bar at the top. The EM26 style reads the frame around the squad on Home and the image, lettering and hover settings of Continue. If it can't find them, it draws its own.

In the EM26 style, the menu and its windows are a copy of the game's message window, with the game's own lists, tick boxes, sliders and text boxes in them. See [copying the game's interface](#copying-the-games-interface). The page behind them is blurred, so nothing on it can be read through the window. Before a career has been opened, and in the System style, they are drawn on a solid background instead.

Startup messages wait for a game font before they appear.

`SettingsWindow.OnEnable` gives Quality the Settings page. DOTween's `LateUpdate` checks it after clicks, since a page can still be active when another has taken its place.

The message for new players waits with `GamePages.WhenFree`. Twice a second that checks for windows, lists and a passing day, and whether a click on the page list would land on it, since the loading screen and some of the game's windows can't be told apart otherwise. Quality looks for its settings file before the first `Bind`, which creates it. Without one, `WelcomeAnswered` is turned off until one of the buttons in the message is pressed, and the message comes back with each career until then. On is the default, so an older file counts as answered. `QualityPlusSeen` works the same way: a file that doesn't have it yet turns it off, and the short message about Quality Plus turns it on as soon as it is shown.

Hotkeys are read from DOTween's `Update`. Several game windows check Escape in their own `Update`, and `StyledDropdown` also gets `OnCancel`. Quality keeps the press for the whole frame, whichever runs first.

## Copying the game's interface

[`NativeUi`](native) looks up a part on one of the game's pages, open or not, and copies it into a holder that is switched off, so nothing in it wakes up. There it takes out every script that isn't Unity's own, except the few that do the work, such as `StyledDropdown` and `DiagramWithGradLine`. Clicks get a new event, because a copied one still calls the original. The cleaned copy is kept, and later parts are made from it, also in the main menu. The first copy takes the longest, so `GameParts` has the ones for Statistics and Training made ahead, one in a frame, once Home has been open for a second.

The sources are fields where possible, such as `SettingsWindow._musicSlider`, `StatisticTeams._rows` and `PopupCreator._notification`. If one is gone after an update, only that part is drawn instead.

`MainWindows` doesn't close the last three pages, but parks them 100,000 to the right. So a page can be active while the player looks at another one. What is on a page moves away with it. The buttons in the bar at the top belong to no page, so `ScreenButtons` looks at `_currentWindow` at the end of every frame.

The game's question and message windows are used directly, through `PopupCreator.ShowConfirmation` and `ShowInfoPopup`. A tooltip of ours is kept in a `StatusTooltip` on the part. Its `OnPointerEnter` and `OnPointerExit` are patched for our parts only, to show the text in a bubble and not in the game's `TooltipController`.

## The new Squad page

`GameParts` puts the page into the game's `SquadWindow` and makes the game's own parts invisible with a `CanvasGroup`. They stay switched on, and the game goes on filling its cards. Buttons that mods put on the page stay in front. The page is drawn when it opens, and again on the next frame after the game has filled its own page, for example after a move. Nothing of it is drawn while another page is open.

- **Moves:** `SquadActions` finds the player's `PlayerSquadCard` and calls what its buttons call: `ClickAdd`, `ClickRemove`, `ClickAddToAcademy` and `SetIGL`. So the game's questions and refusals come up, and hooks of other mods run. Contract talks, the transfer list and a release come from `UserContextMenuBuilder.BuildItems`, the menu on a right-click, which also knows why one of them is grey. The card is looked up again at the click, since the game can have given it to somebody else by then.
- **Swap:** the starter goes to the bench first, because the game takes no sixth starter. If the other one then doesn't start, the first is put back, and is made the IGL again if they were. Someone on vacation can't be swapped in: the game asks about that, and the first player would sit on the bench until the answer.
- **Another club:** the game's cards say whether a team is yours, and without that there are no moves. `ScoutingVisibility.IsHiddenFromScout` decides what is a question mark, as on Scouting.
- **Numbers** come from `Statistics.In`. While it still reads, the page shows three dots and is drawn again afterwards.
- **The flag behind a player** is a `FlagCloth`. The graphics card makes a small copy of the game's flag, since its colours can't be read directly. Another thread lays it in folds, one country at a time, and the picture is kept until the game closes. Until it is ready, the card has a dark background.
- **The large name** has the first colour of the club that can be told from the flag on both sides of the player: the club's first, its second, the first a little lighter, or white.

## The new Transfers page

`GameParts` hides the game's `TransfersWindow` as it does Squad. The window stays alive. Quality leaves it alone in the tutorial and gives it back if drawing or `FilledPart.Work` fails.

**My transfers** matches open offers with active mail. `CalendarController.CheckForEvents` calls `DataEmails.GetActive()` before the next day. Only offers with active mail get **Your turn**. In both transfer and contract talks, `OfferLifecycle.IsOfferDue` uses `CheckDate` to decide when to check for a reply. A club's price has its own date, 14 days after `CounterOfferDate`.

Clicking a bid calls `ShowOfferForEditTransfer`, an accepted bid calls `ShowOfferAfterTransfer` and a reply about a contract calls `EditContractOffer`, just as in the mail. Agreed terms open the email. For a new bid, `OfferPages.Open` lets the offer page take it before falling back to the game's window.

**World transfers** and **Transfer list** share one reading of `DataOffers.ContractTransfers` per career day. Like `TransfersWindow.BuildWorldTransferRows`, World leaves out `MemberContract.DealMovesNobody` and keeps the first move for each person and destination. The list takes signed contracts and deals for a fee before that last step. The top 50 come from today's `DataTeams.ERSTable()`.

`FilledPart.Work` reads up to 32 offers or filters up to 256 rows at a time. Market values come three at a time and **Rating since** takes one player at a time. The work stops when the page closes.

**Change price** calls `PopupCreator.ShowSellListing` for the existing listing. **Remove** gives a `TransferListMemberRow` the person and calls its `RemoveUserFromTransferList`. The game asks the question and clears the listing and its terms if the player agrees.

## The new Scouting page

`GameParts` hides the game's `ScoutingWindow` as it does Squad. The window stays alive and still goes through everyone when it opens, because other parts and other mods hook `MemberScouting.Renew`.

- **People:** `ScoutingPeople` makes one light record for each person when the page opens, and filters and sorts those. Prices are only worked out for everyone when a search needs them. Roles, ages and wages come from `PlayerSearch`, which keeps its answer for the day, until a match, a signing or a change of the scout's level. The page also reads everyone again after `GameEvents.Left`, `GameEvents.Listed` and the closing of a window of the game.
- **What is hidden** is decided by `ScoutingVisibility.IsHiddenFromScout`. The record of a hidden person has no price and no wage, so no search or order can give them away.
- **Another page asks for a role:** every way into Scouting ends in `ScoutingWindow.ShowScoutingWindow`. Its second value is the role in a box, or null. `FilledPart.Visit` has it for the next drawing.
- **Moves** come from `UserContextMenuBuilder.BuildItems`, like those of the Squad page. An accepted bid has no entry there, so the button presses the one in its email. For anyone else at another club, an enabled Contract entry goes before the bid. Each row has the game's `ScoutingRow` with its `_user`, so a right-click finds the person.
- **The sentence** is one text for each line, with a letter that no language uses in place of each word. The page puts the words where the translation has these letters.
- **Our scout** asks `ScoutAdvisor.QuoteContractWage` and `TryGetWillingnessText`, as the card in the game's offer windows does, for a contract of 12 months.
- **A grey offer button** is the menu's own refusal. The menu only gives a reason for foreigners, so `ScoutingActions` looks at the same things to name it: a loan, a deal or talks, `BanTeams` and `BanPlayers` after a refusal, a taken staff job, and `MarketBook` for recent moves and releases.

## The new Tournaments page

`GameParts` hides the game's `Tournaments` window as it does Squad. The window stays alive and goes on filling its list and calendar behind ours. The page of one tournament stays the game's.

- **This year:** `DataTournaments.GetByDateRange`. `TournamentEngine.CanParticipateInTournament` only looks at the tier and the place in the ranking, so it is asked once for each tier and team.
- **Champions and MVPs** come from `_careerHonours`, which the game keeps in memory for every team and player, by the name of the tournament and the year. No old year is read from disk. The MVPs are looked through over several frames. Tier 3 and 4 have no honours, or only some, so their posters may not say who holds them.
- **Buttons:** Register and Accept call `PopupCreator.RegisterForTournament`, as the game's own buttons do. It asks, refuses or signs the team up. Withdraw calls `RemoveParticipant`, after a question that the game doesn't ask. Decline closes the email.
- **The picture behind a Major** is worked out from `GlobalValues.WorldSeed` and all Majors of the career up to that one. Each moves on by one or two of the three pictures, so none comes twice in a row, and nothing is saved.
- **The calendar** asks the game's own `Tournaments.FilterForCalendar`, and adds what is open to your teams.
- **National events** come from `CupLists`, as on the game's page behind it, where `CupTournaments` still adds its copied rows. When an event changes while the page is open, both are drawn again.
- **Dark layers:** the game mixes colours in linear light, where a see-through black does much less than in a drawing program. `TournamentStage.Shade` makes up for that.

## The menu on a person

`UserContextMenuInput` finds the person under a right-click and calls `UserContextMenuBuilder.ShowFor`. `BuildItems` makes the list, `ShowFor` looks up every label and hint in the game's translations, and `UserContextMenu.Show` draws it. A mod's caption isn't in those tables, so QualityLib remembers the list after `BuildItems` and adds to it just before `Show`. The quick filter in Scouting uses `Show` too, with a list of its own, which is left alone.

`Show` makes a row for every item, 30 high, and sets the height from their number. `Place` opens the menu to the other side of the mouse at the right and bottom edge, then keeps it inside the screen.

## Sharing the game with other mods

Harmony lets several mods change one function. Quality marks offers as accepted before other mods look at them, and gives its own answer after they have given theirs.

Some mods write a jump into the game's code themselves, which Harmony doesn't know about. Hooking that function again damages the other mod's code, and the game crashes the next time it is called. QualityLib checks for this before it attaches anything, leaves the function alone and says so in the log. Use the `hooks` command from the [test tools](test-tools) to see what is shared.

To step aside for another mod, use a [`Conflict`](prompts#step-aside-for-another-mod), or `OtherMods.IsLoaded(id)` and `OtherMods.Setting(id, key)`. Add `[BepInDependency("their.mod.id", BepInDependency.DependencyFlags.SoftDependency)]` to your plugin, or yours may load first and not see it.

## Opening a message

`EmailRow.OnClick` calls `DataEmails.MarkAsRead`, which raises `OnChanged` even for an email that was already read. The inbox then draws its whole page of up to 100 rows and the email that was open, before the click opens the new one. `Speed.FasterMessages` leaves unchanged inbox rows and the unchanged rows in Talk's conversation list alone during a click.

In the open conversation, `TalkContent.Renew` still calls `TalkChatRow.Init` for every message. That sets the date, text, link and portrait from current game data. `ImageLoader` already skips face detection if the same portrait is still in that row.

## The new Mail page

`InboxWindow.Init` calls `Renew` and then `ShowWithoutTurning` with the first email to answer or the newest unread one, which marks it read. With `MailPage.NewPage` on, QualityLib skips both and puts its own part into the game's window. The game's list is only made invisible. Its search box, history and `EmailView` stay, and an email opens with `DataEmails.MarkAsRead` and `EmailView.Init`, as a click on the game's row does.

The page reads `DataEmails.Emails` and never changes its order or adds to it. `DataEmails.OnChanged` only marks the page as out of date. The next frame draws it if an email, the search, the day or an option is different. Lists only build the rows in view. Only the reader is refreshed at once when the open email was answered, so that its buttons don't stay during a skip. With everything read, `Init` opens no email, so a hook on `MainWindows.SwitchWindows(string)` takes a click on Mail in the side menu to the overview. If anything fails, the game's page comes back and the log has one warning.

`DataEmail.IsActive` is the game's mark for an email that needs an answer. It is saved and holds up the day, so without the mod nothing could end it. Emails from `EmailCards.RegisterQuestion` never get it. The Mail page, the number beside Mail and the ribbon in the game's list (`EmailRow.Init`) ask the mod instead.

The bubbles left of the date are the `DayTaskView`s of `DayTaskVC`. `OnEmailMessage` fills the one for emails from `DataEmails.GetActive()` only, and while it shows, `CheckContinueButtonState` greys out Continue. So QualityLib puts a copy beside it for the newest unread email of a mod that needs an answer. If that fails, there is no bubble and the log has one error.

A letter of QP Personality has no question while an offer that answers it has `_isActiveNegolations` set in `ContractOffers`, `TransferOffers` or `ContractTransfers`. That is a contract offered since the matter began, or the loan chosen in the letter. Nothing in the game reports a sent offer to the inbox, so a hook on `ContractOfferPopup.CreateOffer` has the emails counted again.

## Saved players

`DataSavedUsers.Saved` has the players and staff starred in Scouting, as link ids. `LinkHelper.ResolveUserLink` finds the person. `ScoutingVisibility.IsHiddenFromScout` compares a player's rating with the scout's level. `ScoutingQuickFilter` asks it before it looks at sales, loans and players who want to leave, but `ScoutingRow` shows the club and the end of the contract to everyone. **Watch my saved players** does the same. What it already told is kept with the career, in `Mods/eskimodev.quality.json`.

## Finding players

`ScoutingRow` shows a question mark for the price and the wage if `ScoutingVisibility.IsHiddenFromScout` says so, and the rest of the row to everyone. The number filters of the page (`MemberScouting.IsFitFilters`) don't ask, so there a hidden wage can be found by moving the limit. `PlayerSearch` leaves those players out instead. It uses the game's functions for each fact: `PlayerScouting.GetDisplayPrice`, `ContractHelper.GetContractMonthsRemaining` and `NationalityBarrier.GetRegion`. It compares them with the limits itself, because `IsFitFilters` reads its limits from the controls on the page.

## Scout reports

`ScoutEventEngine.TryScoutReport` counts the days and sends the report on the 14th. The scout must not be ill, injured, away, Crushed or in Burnout, and needs at least 1 in Evaluation. If something is missing, no email comes and the count starts again. The report doesn't look at the season, the tutorial or the room in the inbox. Above 500 emails, `DataEmails.Add` drops the oldest one that needs no answer.

`CollectReportCandidates` lists free agents and players with at most 14 days left on their contract, rated from 3 below to 5 above `DataTeam.Rating`. That number follows the club's place in the ranking (`TeamRatingDrift`). Players on loan, with a transfer agreed or who have just moved don't count, nor do foreigners in a career with compatriots only. A strong club can therefore have nobody on the list, and then gets no report. The game shuffles the list and takes as many as the scout's Evaluation. `ScoutReports.LeftOut` takes players off the list before that and never adds any, so the report can't name anyone the game wouldn't have named by itself. `SendScoutReportEmail` writes the email straight after, and QualityLib adds a line to it if nobody was left.

`NationalityBarrier.GetRegion` gives the region that the Scouting page filters by. Scout tips in Talk come from `ScoutChatFeed`, which gets its players from the other clubs' weekly transfer checks.

## Map practice

`MapTrainingEngine.NextDay` changes the level of every map once a day, from 0 to 100. A practised map gains 2.5, plus up to 1.2 for the coach's Tactic and up to 1.2 for the analyst's Insight. Someone who is away adds nothing. Every map loses (level / 50)^1.3, practised or not, so a high level needs more practice to stay.

`DataTeam` holds at most three maps to practise. While that list is empty, `IsAutoMode` is true and the game takes the three lowest of the pool each day, bans last. So **Lowest maps** hands over an empty list. For the other two rules Quality picks the maps itself, and hands over three before each day through `DayAdvance.Before`. The maps ticked for **Selected maps** are kept with the career, in `Mods/eskimodev.quality.json`, and so are Auto and the rule. The settings `MapsAuto` and `MapsRule` only count in a career where the player hasn't touched them. If they counted everywhere, a click in one career would replace maps ticked by hand in another.

- `SetTrainingMaps` raises no event, so the Training page draws itself again after a click.
- `TogglePermaPick` and `TogglePermaBan` do nothing for maps outside the pool. With three in the list, the oldest goes. A ban also takes the map out of the practice and the picks.
- `MapTrainingMonthAgo` is a copy of all levels that is up to 30 days old. `MapTrainingMonthCounter` has its age, and the Maps tab shows its date.
- In a match a map counts by its distance to `GetOwnMapAverage`, from 5 below to 10 above. What a level is worth there, 0.14 percentage points, and the 3.5 of the first pick are measured, against an equal team.

## Skipping

A skip is one coroutine, `CalendarController.NextDayLoop`, that counts its days and stops at 7. QualityLib adjusts that count after each day.

If the first day check stops the skip, Home panels can update again after 30 frames. No skip report is shown when no day passed.

### Stopping for a reason

The loop calls `CheckForEvents` before the first day and after each day, also after the last one. **Stop the skip when...** looks once in each of those checks, through `DayAdvance.Before`. If the game already holds the day for something else, such as a match, it looks at the next check. What has already stopped a skip is kept with the career, in `Mods/eskimodev.quality.json`, and removed as soon as it is no longer true.

Mood is `MentalStatus.CurrentStatus`. Its ten steps are in order from `Crushed` (0) to `Charged` (9), and `ShiftStatus` adds to that number.

### Pay raises

`CheckWageDemands` looks at players only. The chat carries the new monthly wage in `DynamicValue`. The game copies that value to each new message, including after a manual reply. A positive reply makes `CheckDialogResult` call `MemberContract.SetWage`, clear the demand and start the cooldown. A neutral answer makes a promise instead.

Without a positive quote the game uses `GetWageDemandTarget`. It takes the higher of 150% of current pay and 60% of market pay, caps it at market pay, dampens the increase and rounds it. Quality uses the same function. Payday charges the wage budget for players and staff together.

### Agreed terms

`ContractEmailActions.Confirm` checks that talks are active and the score is at least 5. It calls `AddToTransfer`, switches pages and deactivates the email. QualityLib leaves out the page change.

The button itself doesn't check the squad or the money. `TickDueTransfers` checks the academy fee and a full squad on arrival. A renewal needs no new place. Quality checks before booking, including the destination squad's payroll and active bookings. For the main team it adds the academy wages that the academy's own purse can't pay. Members without a contract add no wages. The game marks completed bookings inactive, and a booking can stay active past its due date if the teams are still playing. A later change at the club can still stop a transfer.

### What runs out

- `TickPlayerContractExpiries` and `TickStaffContractExpiries` end a contract on its `EndDate`. A player's contract waits while the club plays a tournament, and one with an agreed deal waits for that. A CEO gets five more years instead.
- A loan is a `MemberContract` of type `LOAN`. `LoanParentTeamId` is the club that lent the person, but it stays filled in after the loan, so check the type first. `LoanEngine.ResolveLoanParentId` also covers loans without it. The return is a new contract and can wait for a tournament too. **Loan watch** tells one loan from the next by the `Id` of the contract's `CurrentOffer`, which is saved with the career.
- `LoanEngine.ProcessLoanReturn` looks at the `FullSquad` of the club that lent the player. With ten there it ends the contract, without a fee or a try at the academy. The game's only warning is in its letter one month before. `ContractEngine.CheckEvents` brings in the day's transfers first and then ends contracts and loans, so **Loan return warnings** counts an arrival on the same day, but not a seat that another loan frees on that day. `AiMarketRules.CommittedSquadSize` counts arrivals and returning players without looking at their dates, so Quality counts them itself.
- `CheckPromises` breaks a promise on its `FinishDate`, so the day before is the last one to keep it.
- `DataTeam.RemoveUser` deletes the talks and promises of anyone who leaves the main team, also for the academy. The only way there by hand is `PlayerSquadCard.ClickAddToAcademy`, so QualityLib asks in that click and leaves `MovePlayerToAcademy` alone. QP Personality asks the same through `AcademyRules.AskAboutPromises` before the offer to lead the academy team.
- `DataSponsor` has no end date. `NextDateAvailable` is when a sponsor that refused can be asked again.

`CheckContractExpiryNotifications` and `CheckLoanReturnNotifications` write if today plus 6, 3 or 1 months is exactly the end date. `AddMonths` stops at the last day of a shorter month, so from 30 June six months are 30 December, and no day leads to the 31st. `MissedNotices` looks on the last day of each month for ends that are missed this way, and sends the letter with the game's texts from `EmailTexts`. It hooks nothing. The game's functions can't be called for such a player, because they compare the same dates again.

### Who was where

- `MemberContract.History` gets an entry when someone changes clubs, not for a renewal. `Departures` gets one when they leave without a new club. `TransferDate` is the day it happened in both, and `TeamOutput` the club they left. The end of a loan is an entry in `History` too.
- The contracts a career starts with aren't in `History`, and their start dates are made up.
- A signing for the academy has `ToAcademy` set and the club in `TeamInput`. `ResolveDestinationTeamId` looks up the academy the club has now, and answers with the club itself if it has none. After an academy closes, the Roster tab goes by the team they left instead.
- A move between a club and its academy isn't noted anywhere: `PlayerSquadCard.MovePlayerToAcademy` and `TryAdd` only call `DataTeam.RemoveUser` and `AddUser`, and so does the AI. `SquadMoves` compares who is in each academy and its club with the last look, before and after each day, when a career opens and when the Roster tab is drawn. A contract move since that look says where someone should be. The moves are kept with the career. After more than a day without a look, nothing is noted. For moves it missed, the Roster tab only has the monthly line-ups to go by.
- The game doesn't note who was benched either. The Roster tab takes that from the same line-ups, and from `MainSquad` for the current month. In the month someone came or left, a line-up without them says nothing, because the tournament can have been before or after.

### Requests in Talk

The Skip day page checks the loaded dialog definitions for a neutral reply. It reuses that check until the game reloads the list. When a chat opens, `TalkContent.AnswersOffered` still decides which replies are available for that person.

- `contract_renewal` and `contract_renewal_newcomer` create a promise for the author. `CheckPromises` looks for a changed contract start date. The player still has to negotiate the new contract. The separate `contract_expiry_interest` chat can open the contract offer window.
- `psychological_help` gives `WorkWithPsychologist` the player id from `DynamicValue`. The session raises morale and the psychologist sends a report.
- `mainsquad_not_full`, `players_not_active` and `player_complaints_about_office` create promises. The game checks for five starters, active starters and a higher office level, respectively. It records the current office level when making the promise. The office cost check uses the installed office's trade-in value, even with an empty cart.
- A positive reply to a transfer request calls `MarketBook.List`. `TalkContent.AnswersOffered` filters that reply when the market blocks it. Quality only gives it with **List for sale** selected. This covers `transfer_request_bad_streak`, `transfer_request_prestige_decline`, `transfer_request_morale_collapse`, `transfer_request_ambition_mismatch` and `transfer_request_low_loyalty`.

### Chats without a Skip day option

- `fire_sale_news`, `form_surge_interest` and `contract_expiry_interest` from anyone other than a scout.
- `buying_a_new_player`, `selling_a_weak_player` and `trophy_ambition_break` would also wait. No regular trigger was found for these in this version.
- `tutorial_training` belongs to the tutorial, where Quality leaves every prompt alone.

## Speed

`CustomAssetOverride.TryLoadOverride` checks the local custom picture folder and the active Workshop folders. It tries different names, folders and file types. `Speed.FasterPictures` remembers a miss by image type, lookup key, surname and staff role. The game still loads pictures it finds and retries files it could not read.

Changes on disk, a change to the Workshop folders, a database import or opening a career clear the remembered misses. The cache only runs while the picture folders can be watched. It forgets old misses every ten seconds in case a file change goes unreported, and at once when there are too many changes to report. A picture another mod has already found is left alone.

The game keeps old tournaments on disk and takes about half a second to open a year. `Seasons` therefore reads each finished year once and keeps a summary in `Mods/eskimodev.qualitylib.seasons.json`. The game also forgets a team's ranking points after a year, so older ones come from what each tournament noted when the team entered. Trophy boards open every past year in full as well, for names, places and logos. With `Speed.FasterTrophies` those are kept in the same file and put in `DataTournaments._pastHistoryRows`.

The same option fills **Stickers** on a club's page and the trophy room over several frames, as both look up tournaments of every past year. Nothing is kept between visits.

- `OrganizationStickersSection.Build` makes the sums at once. Quality holds back its calls of `Card` and makes them afterwards, in the same order. A frame starts no new card after 2 milliseconds. Until the last one is there, `_builtGeneration` has a number the game never uses, so a section left halfway is made again.
- `TrophyRoomWindow.Init` opens the room empty, with a waiting line. Quality then does what `TrophyRoomData.Collect` does, with the game's own functions for place, money and opponent, one year file per frame. It starts with the newest and goes back until there is a trophy, and then reads the others from the oldest on, because the game keeps only the last old year it opened and looks the shown trophy up again at the end. The room is filled twice: with the newest year that has a trophy, and with everything at the end. Filling it builds the whole 3D room again, so it isn't done for each year. The filter, the search, the chosen trophy and the camera stay as they are. `Renew` reads everything again in the same way, and fills the room only if the number of trophies has changed.

Opening a year is a single call and still holds up its frame. Both stop when the page closes, and wait during a save or while a day passes. If something fails, the game's own function gets one try at all of it, and the page is made again the next time it opens if that fails too.

Asking for history during the first season still leaves that season to be read after New Year.
The game keeps only one past year open at a time (`GetMaxColdChunks`), so a question that crosses New Year opens two and closes them again. `Seasons` takes everything from a year in one go, then works through its tournaments for at most 4 milliseconds a frame. Opening a year is a single call and still holds up one frame. The game keeps no old line-ups. They come from `PlayersStats` of each tournament, which has every player's team and maps.

The same scan adds prize shares from finished tournaments. It matches the team in each player's tournament stats to the saved final payouts and gives a fifth of the payout to each player with a main-event map for that team. The year comes from the tournament's end date. Older season summaries get their prize data the next time a page needs it and keep their existing statistics, rankings and line-ups. If a tournament with a past end date finishes late, its year's prize summary is read again. The Career and offer pages add the player's starting earnings to the complete sum for display. Prize summaries are stored in the QualityLib sidecar.

`Statistics` keeps every tournament of a finished year in `Mods/eskimodev.qualitylib.statistics.json`, with the numbers of its players and teams, so it doesn't have to open that year again. Last year is read behind the loading screen when a career is opened from the main menu, or at the end of a day. That takes about a second, once a year. Older years are read when a page asks for them. This year is added up ahead for at most 2 milliseconds a frame, but not while a day passes. Listing its tournaments is a single call and can take longer.

A year goes into that file once its tournaments are over, or in February at the latest. After installing, QualityLib looks for watched maps one month further back each day. They change ratings, so no year is kept until that has gone back a whole year, and kept years are read again if it starts over. Going back to an older save forgets the years that haven't happened yet. A file that can't be read is made again.

The game adds up players by tournament only, so `Ratings.InLastDays` goes through the maps of each match (`MapOverallRecord._playerStats`). It reads each match once, for at most 10 milliseconds when asked and 4 in each frame after that. Matches and maps are in a file for each month, and opening one holds up a frame.

The game's totals don't say which maps were watched, so QualityLib keeps what each watched map adds to a rating. `CloseWatchedMatch` saves the career before mods hear of the result. Today's matches are therefore looked through again when a career opens, and one that is missing is added. If looking back finds a watched map, `Seasons` adds up this year again, and forgets the finished years since then, so that they are read again when a page asks.

`InDepth` goes through the same maps for **In depth** on the career page, from now back in time. `MapRecord.AddRoundStats` adds each round to the player's map. It keeps rounds won by side (`_statsBySide`) and by purchase (`_roundPerformanceByType`), the first kill and first death by side (`EntryStats`) and clutches by the number of opponents. Kills, damage and KAST are for the whole map, and `RoundPerformance.Kills` is never filled in, so there can't be a rating for a side or for pistol rounds. In a skipped match the time to a kill is a random number and no kill is a trade. It opens one month at a time with ten frames in between, works for at most 8 milliseconds a frame, and stops when the page draws something else.

What was read or added up stays in memory while the career is open, so memory grows over a season. Most of it is this year's tournaments in `Statistics`. Finished years stay too, because their file is written as a whole. When the career is closed, or a backup takes its place, `GameEvents` lets go of the library's part. The lists on Quality's Statistics page stay until the next career opens.

`DataTournaments.ActiveTournaments` only has tournaments that end this year. A tournament starts on its `DateStart`, which the game works out from `DateEnd` and its stages. Season totals count a whole tournament in its end year. Older Quality totals that could count a New Year tournament twice are read again, one year at a time.

`StatisticEngine.OnNextDayHandler` notes the ranking on the first day of a month only. Team links open Squad. `SquadWindow.Init` sets the team ID and calls `Renew` through the game's virtual table. Quality adds Overview after Details and moves the status bars to the right to make room. If the screen is too narrow for that, the bars stay and the button goes after them. Details opens Organization. `OrganizationWindow.Renew` fills the graph and calls `SetupMatches`, where Quality adds the graph buttons. On Statistics they are added after `StatisticTeams.OnRowClickHandler`.

Mod pages use the game's back history. Escape closes an open dropdown first, then goes back. Leaving a page closes its shared dropdown list even if the game keeps the page built off screen. The left menu's layout group places extra buttons under their game buttons. Its spacers shrink evenly first, then the buttons get shorter if more room is needed. Hiding the extra buttons restores that space. The gold bar follows the selected button.

`DayScreenPresenter.ShowOutcome` opens Home after a skip of more than one day, even if Home is already open. The game still fills Home again and scrolls to the top. If the page name and its argument are the same afterwards and `_historyBack` gained one entry, QualityLib takes that entry off.

A player's page keeps its objects after it closes. `Player.Init` fills it and then calls `SwapWindow`, as each click on a tab does. The Career button is a copy of the Statistics tab, made after the first of those calls. Titles, places and MVP awards are in `EntityStats._careerHonours`, and the yearly top 20 is in `PlayerOfYearEngine._topHistory`. That list is complete before the emails about it are sent, so `IsPlaceAnnounced` decides what may be shown.

`_careerHonours` has first to third places and MVP awards, but no fourth places. Those are in `TournamentStats.Place` of each player in the tournament, so they are noted while a past year is read. A year read by an older version is read once more for them.

Teams have `_careerHonours` too, in `TeamStatsDatabase`. The game fills in older ones for players only (`ApplyHonourTiers`), so in an old career `GetTotalPlaces(1)` can count more wins than the list has.

A `DataMatch` is made on the day it is played. Later matches are pairs in `Stage.Rounds` of the tournament's `CurrentStage`. `CreateCurrentRoundMatches` moves `Stage.Round` on before it makes the matches, so an unplayed match can be in the round just before it. `PrepareCurrentRound` can change the pairs on the day in a `SwissStage` and in the first round of other stages. The team page names an opponent from a made match or a settled pairing in the next round.

For past results the team page looks up the tournament ID in `SeasonArchive.Now.Finishes`, the game's trophy board cache and the team's career honours. These lookups leave the old tournament files closed.

The card in an email about the top 20 is `EmailPlayerOfYearAwardView`. `Init` runs at every click on such an email, but fills the card only if it is another one than `_shownKey`. `TopPlayerEmails` puts its own card in the same place after `Init` and moves the game's away, out of the layout but still filled in. Quality's card takes the medal, the matches and the caster's line from there. The caster loads a moment later, so `TopPlayerEmails.Tick` looks for them each frame while such an email is open, and draws the card again once. If the email doesn't grow with the card, the card scrolls inside the game's space. If drawing fails, the error is logged once and the game's card stays.

One `EmailView` shows every email, and `Init` runs for each, also with null when none is chosen. `EmailCards` draws a mod's card there, next to `_contentBlock`, which the game turns off in an email without `Content`. The game's save only has the letter. The card's data is in QualityLib's file for the career, under the email's date and subject, as emails have no id. Data of deleted emails goes once a day, after the game is done with it. `EmailCardHost` holds this card and the one about the top 20.

The email about the end of a tournament has a `TournamentFinalContent`, which the game shows as `EmailTournamentResultsView` inside `_contentBlock`. `ReportEmails` draws above the letter after `EmailView.Init` and turns that block off. The letter ends with a heading for the game's tables, so that line is left out on the screen, but not in the email. Without a card, or if drawing fails, both are put back. `TournamentFinalRecord.Ers` is a `Nullable`, so it is only read through the game's `ErsMoveOf`. A short email has no scroll bar and gives its room to the content. `EmailCardHost` leaves that room free, so a card has the same width in every email.

The report before a match (`MapStatsReportContent`) and the monthly report (`MonthlyReportContent`) get their cards the same way: `ReportEmails.Draw` takes one drawing for each class of content. Their letters lead to the report ("Here is our summary:"), so these two cards set `ReportEmail.IsBelowLetter` and are below it. The first pick and ban are empty `Nullable`s if the analyst isn't good enough, and reading one of those throws. `ReportEmails.FirstPick` and `FirstBan` read the game's memory instead: a byte that says whether there is a value, and the value 4 bytes later. All win rates in the report before a match are the opponent's. It only counts the maps the analyst doesn't know, and neither the email nor the career keeps when the pool changed. So Quality notes the pool in the career as each report is sent, and the card names them from that. A report without it, such as an older one, only says how many there are.

The transfer news (`TransferNewsContent`) only saves the ids of its deals and looks them up when it loads, so an old one can be empty. Then the game's own view stays. `TransferNewsDigest.Build` sorts the deals and adds them up, for the game's view and for the card. Whether a player can't move yet comes back in a `Nullable`, so the card has an empty `EmailTransferNewsView` of its own: its `LockBadge` writes the text into a part that is removed again, and its `LoadCasterAndShow` loads the caster's picture and lets go of it when the card goes. This email can also have an article from `EmailCards` in place of its letter. The report's card is then directly below that (`ReportEmail.IsBelowCard`), and is drawn again each time the article is. The reputation changes (`ReputationChangesContent`) hold everything the card shows, apart from the badges, which come from `EmailReputationChangesView.BadgeSprite`.

The finance report (`FinanceReportContent`) only has the sums for each `FinanceType`. The operations are in the club's books (`DataFinances.Transactions`), and `FinanceReportDigest.Build` puts both together, for the game's view and for the card. If they no longer add up to the sums, `DetailMatchesTotals` is false and there are no operations, budgets or days, so the card leaves those out. A report about all time starts at `DateTime.MinValue`.

The sticker money (`StickerMoneyContent`) comes with the club's own `StickerPayout`. Its `Amount` is what the stickers bring in altogether, and `History` has the payments. The club adds one every month, so the card takes the first payment for the launch and the one with `FinalSale` for the end, not the last in the list. The stickers are the game's `StickerView`. `StickerArt` throws their pictures away once nothing holds them, so the card has an empty `EmailStickerMoneyView` that does. A click does what it does in the game's own view of the email, which is hidden behind the card (`ReportEmail.GameView`): each sticker takes over its `Clicked`. Don't make a game list of `StickerZoomItem`, `StickerPlayer` or `ClubRatingRecalcSnapshot.Row` for this. They are structs that hold texts, which a mod gets as classes, so the list ends up with the wrong memory in it and the whole game can close. The email about older stickers that sell again has no payout, so nothing is drawn. The new club ratings (`ClubRatingRecalcContent`) hold everything the card shows, apart from your own place in the curve. That only has every fifth or tenth place, so the card adds yours from the same rules, `TeamRatingDrift.ShareTarget` and `ComputeTarget`. The game sends that email once, when it loads a career from before the change.

The email about an MVP is made after the day in which the tournament ended. It reads the player's matches there once and keeps the numbers, so opening it later reads no old matches.

The email about a career starts with `Retired`, which also comes for players the game retires without a word. By then `TeamId` is empty, so the last club is the newest entry in `Departures`. The seasons and the totals beside them are both from `Seasons`, without qualifiers. The headshots, the maps won, the club of each title and the maps and seasons for the user's club are from `Statistics`, and are left out unless it has the same number of maps for every season. The best map is the game's own count in `EntityStats`, which includes qualifiers. The game keeps no kills by map there, so the best map goes by maps won. `CloseOwnAcademy` keeps the team but takes away its link to the club. Only `IsDisbanded` is left, and the game sets that for no other team, so such a team counts as the user's.

If a year is missing, the email waits up to three days. No old years are read during a skip, so the days count from its end. After that it goes out, and the letter and the card say that years are missing. `Statistics` is only asked once `Seasons` has every year, and only from the player's first season on, as opening a year holds up a frame. A top 20 place is often announced after the email, so the card looks it up each time it is drawn. Loading can make a retired player active again (`HealRetiredOnRoster`), so the ids of everyone who had an email are kept with the career, in `Mods/eskimodev.quality.json`.

The game's news emails keep no player or club, only text. So `NewsEmails` notes what each of the game's senders was given while it runs, and `DataEmails.Add` hands that over with the email. The facts are read right then, as they change within the same day, and the card is attached in the next frame, on the main thread. Rumours are the exception: `AIYoungTalentScoutingPass` writes them itself, so the player and club are found by their names in the text, and without exactly one of each the letter stays. `SendBenchAndListEmail` runs after the line-up has changed, and `SendTransferAgreedEmail` before the player leaves. That one always gets the main team, so for someone from the academy `NewsEmails` takes the player's own team. The article hides the letter by turning off its four texts, which `EmailView.SetupBody` sets again for every email.

`EndContract` sends no email. The farewell starts with `Left`, waits in `Mods/eskimodev.quality.json` until the day is over, and is dropped if the player has retired or is back by then. Closing the academy releases its players and unlinks it at once, so a disbanded team counts as the user's. The day the player joined comes from the moves on record. Without one it is `JoinDate`, which `EndContract` leaves alone. For someone at the club since the career began that is usually empty, so the article then has no years.

Which other clubs the news is about goes by `DataTeam.PrevRank`, as in the game's own `ShouldFilterNewsEmail`. The game writes it down before each day, and 0 means no rank. `NewsEmails.Hold` is asked before `DataEmails.Add` and can keep a benching, a contract that isn't renewed or a retirement out of the inbox. It is never asked about an email with `Content` or `IsActive`, from anyone but a news site, or about the user's own club. The game goes on to use its list of the day's deals, so `TransferNews.Keep` leaves that alone and has `CreateDailyTransferNewsEmail` run with a shorter copy. `SendBenchAndListEmail` itself sends nothing for a club below place 30 of the ranking.

The articles about other clubs start with `Signed`, `Left` and `Listed`. Their handlers only note ids, the fee and the day in `Mods/eskimodev.quality.json`, so nobody goes through all players. Once the day is over, what isn't true any more is dropped, and only the few that are sent read honours and seasons. The end of a loan is a new contract too, so a signing is left out if the contract before it was a loan from the same club. Other clubs agree on a deal at once (`SilentAINegotiation`), and the game keeps no interest between them. The transfer list is the only sign of a move it does keep, so rumours rest on that. The daily news reports a deal 8 to 15 days before the player joins. That is why a player who had the article there gets none on joining, for 30 days. The log has a debug line each day with what was sent and held back.

The game knows no followers of a club. The likes, replies and time on the club's post in an article are made from its world rank when the email is sent, and saved with it, so they never change.

The trophies and MVP awards in the club's thank-you graphic are the club's and the player's `Honours` since the player joined, also read when the email is sent. The game only keeps the year of each. So if one is from the year the player joined, it could be from before, and that number is left out: the trophies and the MVP awards each on their own.

The game mixes see-through colours in linear light, so a little white over a dark ground comes out much brighter than in a drawing program. The MVP cards therefore use solid colours or finished pictures where the background is known, and very low alphas elsewhere. `ImageLoader.loadedDefault` tells that a player has no photo. The silhouette the game shows then is see-through, so the cards draw it several times over itself. For a team without a logo it stays false, so the articles look at whether `LogoKey` is empty. `ImageLoader` looks for a player's photo under the player's id before `PhotoKey`, unless `IsCustomPhoto` is on.

`StyledDropdown` styles itself and shares one list between all fields, so a page can add one with `AddComponent`. Setting `value` calls whoever listens, so listen only after that.

`MatchAIGenerator` plays skipped matches. It records opening kills, clutches and the weapon of each kill, but never marks a kill as a trade, and only rolls dice for flash assists. A comparison of trading or utility would say nothing, so the career page has none.

`CalendarController` waits one second after each day (`WaitForSeconds(1)` in `NextDay` and `NextDayLoop`), whatever happened. `Speed.PauseBetweenDays` shortens that. Quality sets this and the other `Speed` switches from its own page, so another mod should leave them alone.

Contract reminders, skip summaries, stop checks, loan seats and Coming up use `Contracts.Running`. Finished deals stay in `ContractTransfers`. Each pass of `Contracts.Running` reads the active agreements once for both squads and forgets them at the end. People lent out are still checked one by one with `HasSigned`. Even two lists on the same day can see different deals.

`ContractEngine.NextDay` handles the other clubs' transfers. It asks for `DataPlayer.CalculatePower` and `RatingEngine.ComputeRating` millions of times for the same players. While that step runs, on its thread only, the answers are kept. They are forgotten when anyone's club, contract or skills change, and when the step ends. Both functions are hooked natively, because Harmony creates an object for every call.

On 1 January `PlayerOfYearEngine.FreezeTop` makes the yearly top 20 in one call. `DefaultYearData` asks `MapRecord.GetImpactRating` once for each player on each map of the year, and `ComputeScores` turns the average into -30 to 80 points. So our rating of every map counts there, and none can be left out. `PlayerStats.RatingOf` only looks up what the rating needs. It avoids going through the game's dictionaries, which makes several objects for each entry: it asks for the usual numbers of kills, and lets `GameStats.GetSuccessfulClutches` add up the clutches.

The game seeds its dice for each day, so the same career always plays out the same way. The test `speed: a week ends the same` relies on that: it compares every player and club after a week with and without the change, and works out every remembered answer again.

`MemberScouting.Renew` fills the Scouting list on every opening, search, filter and sort. It calls `PlayerScouting.BeginPass`, which empties the page's own `_priceCache`, so that cache only helps within one pass. Then `GetDisplayPriceCached` asks `GetEffectiveMarketRate` for each player. That works out `TransferCost` twice, and `GetPlayerRankOnTeam` lists and sorts the whole club with its academy again for each of its players.

A price depends on the date, contract, age, roles, skills, results, titles, a wish to leave, the price list, the club's budget and ranking points, and the rank in the club. Many of those are fields the game writes directly, so no hook can say when one changes. `Speed.FasterScouting` therefore remembers ranks and ratings for one pass only, and `TransferCost` only within one price. A pass is a single call in one frame. The next one starts empty, and nothing is remembered while a day passes. Only calls from `GetDisplayPriceCached` get a remembered answer. The rows on screen and deals always ask the game.

After a change, `Renew` calls `Pagination.SetTotalItems`, which goes to the first page and raises `OnChangePage`. That calls `Refresh`, which fills every row, and `Renew` then calls `Refresh` itself. `ScoutingRows` leaves out the first of the two. Nothing in between reads the rows. In the tutorial `Renew` only shows a few chosen players and has no `Refresh` of its own, so the one left out is made up for at the end. `MemberScouting` is generic, and the game has one copy of its code for players and staff, so the hooks are native.

What `GameParts` has drawn on Statistics or a player's page stays there when the player leaves, and is only shown again if nothing it depends on has changed. Training is drawn each time it opens, because roles, picks and bans can change on other pages without a sign. Each time Statistics opens, the game fills and sorts its own two lists of all teams and players (`FillTeams`, `FillPlayerStatContexts` and `Renew`). While a mod's page covers them, `CoveredLists` leaves that out. When the game's page comes back, it calls `Init` of both once, or the game does so itself as the page opens. On a player's page, `PlayerStatsView.Setup` fills `TournamentHistoryListView` by opening every year the player has played in. In a career of seven years that took three seconds for each player. `CoveredHistory` leaves that list and the list of matches out while a part covers them, and has the game fill them when its own tab comes back.

Use `bench days 28`, `bench load 2`, `bench save 3`, `bench pages`, `bench scouting 10`, `bench statistics` and `bench frames 30` from the [test tools](test-tools) to measure.

Changes that only cheats or the `Injured` and `TournamentFinished` events need are attached on first use. The loan fix uses `Left` and `Retired` from startup.

## Saving

`SlotController.AutoSave` builds a list of files and `SaveWriter` writes them on a thread of its own. If one file fails, the whole save fails, so QualityLib never adds to that list. It copies each mod's data in `SaveWriter.Enqueue` and writes it at the end of `SaveWriter.Run`, if the game's own files were written. Never patch `SaveWriter.Write`: the loader swallows an error in a patched function, and the game needs that error to tell the player and to save the same matches again next time.

`BackupStorage` copies every file in the career's folder and puts them all back, so files next to the save are included. It stops at the first file it can't replace, with the career half restored. So before `SlotController.Restore` begins, QualityLib checks whether another program holds a mod's file. If so, nothing is restored and a message says which file it is. `SlotController.GetCurrentSlotPath` is a storage key, not a folder. Use `BackupStorage.GetSlotPath`.

## Changing clubs

With **Switch clubs** on, Quality keeps your jobs in the career's Mods folder. Your reputation starts at your club's standing. First place is worth 100 and 200th place is worth zero. Each month you move a twelfth of the way towards your current club's standing plus up to ten places gained and the titles you won in the last two years. A Major adds six, tier 1 four, tier 2 three, tier 3 two and tier 4 one.

The top eight aim for the Major play-offs. Other clubs aim for the next multiple of five in the world ranking. In January you gain three points for reaching the goal or lose three for missing it. The first year counts only if you started before 1 July. Turn the switch back on in another year and you get a fresh goal. Leaving within a year costs five and dismissal costs ten. With dismissal for results on, missing the goal by more than half its places brings a warning in July and can cost you the job in January.

On 12 January and 8 July, up to seven clubs open jobs. The first three are the best clubs at least five points below your reputation, if there are three. The rest usually range from ten points above you to 25 below. Within each range, clubs that fell furthest in six months come first. Only managers with ten points or less see openings below 200th place. Up to two clubs write to you.

At five points above the club you have a very good chance, down to three below a good chance, and down to ten below a small chance. Clubs out of reach stay out of the list. The round, replies and deadlines stay with the save.

The offer takes its colour from the crest. It shows the club's short name behind the players and its full name beside its world ranking. In a short mail window the date moves beside the buttons so you can answer without scrolling. You can still accept on the date in the letter, six days after it came. The next day only the letter remains.

**Jobs** follows Finances. Offers come first, then openings in order of chance. You can have three applications out. The club and date decide the delay of three to seven days and the answer. The three chances give 90%, 65% and 25%. Both poster sizes deepen the club colour and fade to a dark shade behind the text. Grey crests get a slate background.

Both dismissal engines call `EndCareer` before setting their ended flag. Quality leaves the last warning in force so the game can still dismiss you if you turn the switch off. An accepted job stands. Otherwise Quality records the dismissal and offers three clubs on the main thread. You keep any offers you already had. Resigning gives the same choice without the ten-point penalty. The letter links to Jobs. `DayAdvance.Before` explains the wait and opens Jobs until you choose.

`ClubMove.After` closes the old entry in **Your record**. Each stay keeps its dates, first and last places, titles, last goal, annual goals reached and reason for leaving. The title count stays when older titles stop counting for reputation.

Accepting an offer stops new deals in the transfer and contract windows, in the replies and for whole squads. The first quiet day from a week later stops a skip. After dismissal you can start at once if the day is quiet. Once the calendar is idle the move can go ahead. The old club and its academy are off limits for bids for 180 days.

`ClubMove.TryMove` runs on the main thread between days. Both clubs and both academies must be clear of matches today and out of qualification and play. A registration for later is fine. An open match stops the move.

QualityLib waits for the save writer. If it can't open `SlotData.mpack` for reading, it stops before starting the backup. It makes and checks a manual backup of the last save before calling `ClubMove.Before`. The two CEOs leave, `GlobalValues.SetTeam` changes the club, and each CEO joins the other club. `ClubMove.After` runs once the money, warnings, training and talks are in order. The next save keeps the move.

After a failed backup, Continue stops the day and asks the next idle frame to try again. A permanent refusal cancels the job. From `Before` through `After`, QualityLib blocks `SlotController.AutoSave`. If a step or listener throws, saving stays off until reload and a window names the manual backup.

An omitted save follows the manager to the new club. If saving is still blocked when you quit, **Fewer autosaves** lets the game close without trying to save or offering a retry.

Sponsors stay with their clubs. `DataSponsor.Dispose` stops tracking goals for sponsors left behind. A sponsor shared by both clubs keeps tracking the same goals. Once the new budgets are in place, `DataTeam.InitSponsors` starts the new club's goals as on loading. On the 20th the game pays once for all sponsors whose goals are complete or claimed. With QP Finances on, [its own rules](#another-club) count instead.

The computer keeps four sums on each team. The player uses `DataFinances.Club` and `Academy`. Each outgoing team covers debts from its other budgets and keeps at least zero. `ClubBudget.For` limits transfer money to between a quarter and all of the yearly grant. Wages cover six months. Operations get two fifths of the transfer money and marketing gets one fifth.

Finished deals stay in `DataOffers.ContractTransfers`. Only the active ones involving these teams end. Computer clubs already paid on agreement, so the seller returns the recorded fee, including for a loan. The new budget takes this into account. Open lawsuit letters close and pending verdicts end. Shop items, saved players and the national job follow the manager. Terms and payments end. Squad and training notes start again.

## Where events come from

- **`Later`** uses `DayAdvance.After`, after the day engine and before the usual autosave. Its queue goes in `Mods/eskimodev.qualitylib.later.json` through `CareerData`.
- **`KeyEvents.Add`** uses `KeyEventsEngine.AddEvent`. The engine keeps its own dictionary in the scene, and `ClearEvents` takes a day off each entry before the next day. The slot save never reads that dictionary. `HomeWindow_rd2.SetupOrg` reads the text and icon key, so the library puts the good and bad colours in the text.
- **`Left`**: `MemberContract.AddDeparture`, which every way out of a club without a new one goes through. Loading an older save also calls it, in `SlotController.ReleaseStrandedAcademyStaff`, and that is left out. Going back to a backup loads while the old career is still open.
- **`Retired`**: `RetirementRoll.ForceRetire`, only if the player had not retired yet.
- **`Injured`**: `UserEventEngine.TryStartUserClubSpell`, when it returns true.
- **`TournamentFinished`**: `DataTournament.Finish`, which runs after the prizes are paid. The final email is sent later that day.

## Fewer autosaves

`Speed.FewerAutosaves` is off by default. `TimeController` moves the time of day on while a day is on screen, so two saves of the same day can differ by a minute with the option on or off. The table lists the game's calls to `SlotController.AutoSave` in 1.1.4.8.

| Caller | Save and decision |
|---|---|
| `CalendarController.AutoSaveMeasured` from `NextDay.MoveNext` | Saves after Continue. With the option on, keep the 1st, 4th, 7th and every third day after that, and keep every month change. With **One save per match** also on, keep a day with a match you can watch too. The game creates the day's matches before this save. |
| `CalendarController.AutoSaveMeasured` from `NextDayLoop.MoveNext` | Saves when a skip stops. Always keep it. |
| `PopupStartDebugMatch.StartSimulation` | Saves the match flags after asking to open the watched scene. **One save per match** can leave this out. |
| `MatchesEngine.EndMatch` | Saves a completed result, including quick results and forfeits. **One save per match** can leave this out when the same skip step saves the result again. |
| `MatchesEngine.CloseWatchedMatch` | Saves after recording a watched result and any maps the game finishes for you. Keep it. |
| `HomeSkrimInvite.StartMatch` | Saves when starting a practice match. Keep this recovery point too. |
| `BackToMainMenuBtn.OnClick` | Saves before leaving the career. Always keep it. |
| `BankruptcyEventEngine.EndCareer` | Saves the end of a career after bankruptcy. Always keep it. |
| `InactivityEventEngine.EndCareer` | Saves the end of a career after inactivity. Always keep it. |
| `SlotController.AddNewSlot` | Writes the first save of a new career. Always keep it. |

QualityLib skips the measured save only in the single-day coroutine. Direct save requests still go through `AutoSave`. A normal save always prepares `SlotData` and `SlotMeta`, along with the current and dirty chunks. Skipping the call leaves the chunk flags alone. The monthly `SafeBackup` still waits for a new save, including mod files, and the backup made before a load repair keeps its normal behavior.

Back to Main Menu calls `AutoSave` before it starts changing scenes. That save includes any omitted days. QualityLib lets the button and the scene change run as usual.

On quit, QualityLib gives an omitted save up to 10 seconds. It checks the day and the writer between frames, reuses a save that covers the omission, or calls `AutoSave` once the career and writer are idle. Then the game's own quit handlers take over, including cloud sync. If the save fails or runs out of time, QualityLib logs it, keeps the game open and asks: try again, keep playing or quit without saving. Closing the game again while the question is open also quits without saving, and so does a question that can't be shown, so the game can always be closed.

## One save per match

`Speed.OneSavePerMatch` starts off. A quick result saves once in `EndMatch`. A watched match first saves its starting flags in `StartSimulation`, then saves when the game closes the match. `EndMatch` records your result and `CloseWatchedMatch` saves the watched-result path. The option skips the starting save for a new match of your club or academy. A scrim starts with `HomeSkrimInvite.StartMatch` and can return through the training branch without a result save, so its starting save stays.

When `CheckForEvents` ends a match inside `NextDayLoop.MoveNext`, `EndMatch` saves and the same step calls `AutoSaveMeasured`. The option keeps this second save, including on a month change before the backup. A separate Continue after the match follows the usual day save rules. The option keeps saves while the last write is running or a save failure is awaiting a successful retry. If you quit during a match whose starting save was omitted, the game's quit handlers use the save from before the match. The starting save stays while **Fewer autosaves** still owes a skipped day, so quitting never loses the days before the match.

## Things that are easy to get wrong

- **Chats** can have several rounds. Answers have a type (positive, negative or neutral), and the outcome is applied when `DataTalk.IsEnd` is set. Queued chats open one at a time, once no other chat is open.
- **Invitations** arrive 4 days before a tournament starts. The invitation's own button also opens a page, so QualityLib calls `TournamentEngine.TryRegisterPlayer` instead.
- **A signed-up team** counts as busy in the invitation email, although the game does let it switch.
- **Ranking points** are recalculated every day in `DataStandings.RecomputeAll`. QualityLib raises them just before `PublishStandingKeys`, which works out the places. It checks again after `RecomputeAll`, for mods that replace the calculation.
- **Potential** falls with age, so it is set with `SetAuthoredPotentialForCurrentAge`.
- **Settings** exists twice, in the main menu and in a career, with different layouts.
- **Morale** records don't know whose they are. QualityLib looks up the club's own each day and after a contract changes at the club.
- **Lists** in the game change while you loop over them. Use `Snapshot()`.
- **Nullable results** can't be read. The interop throws on an empty one, so don't call game functions that return a `Nullable`, such as `DataOffers.IsInBanPlayer`. Read what they look at instead, here `BanPlayers`. Functions that take one can't be hooked either: the game closes, as with `FinancesEventEngine.SendActivityLetter`.

## After a game update

Each patch is applied by itself, so one that no longer fits leaves the others working. The top of the options menu then says which parts are off, and the [problem report](players#reporting-a-problem) and `BepInEx/LogOutput.log` say why. Look for the method in the new interop files.

Your mod can check too: `GameCheck.Version` is the game's version, `GameCheck.TestedOn` the one QualityLib was tested on, and `GameCheck.PartsOff` lists what isn't working.
