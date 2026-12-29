---
title: Test tools
nav_order: 8
---

# Test tools

`QualityLib.TestTools` runs commands and automatic tests inside the game, without a mouse or keyboard, and without a window on your screen.

{: .warning }
Install it only in a **second copy** of the game. It gives that copy its own saves in `TestSaves`, and turns off the game's cloud sync there. It does that before any other mod loads, and closes the game if it can't. Removing it from the copy makes that copy use your real saves again.

## Set up

1. Copy the whole game folder somewhere else, with BepInEx and QualityLib in it. Keep it out of Steam's `steamapps\common` folder, because the test script refuses to run there.
2. Add a file called `steam_appid.txt` containing `2749950`, so the copy starts by itself.
3. Build `src/QualityLib.TestTools` and copy the DLL into `BepInEx/plugins/QualityLib.TestTools`. It only loads with the QualityLib of the same version, so update both together.
4. Start `EsportsManager.exe` in the copy with Steam running, and create a career. Its slot number is the folder name in `TestSaves/Save`.
5. Run the command `baseline <slot>`. That keeps a clean copy of the career for the tests.

{: .note }
A mod can work out the save folder in its own way. When you test together with someone else's mod, look once at the dates in your real save folder (`LocalLow/NeuronaGames/EsportsManager/Save`, in your Windows user folder) to see that nothing changed there.

## Run the tests

```
tools\run-tests.ps1 -Game "D:\EM26 test"
```

This builds and installs Quality, QualityLib and the test tools in the copy, starts it on a hidden Windows desktop, runs every test and prints the results. The game never covers your screen or takes your mouse, and the test tools mute it. To have it on your own desktop, minimised, add `-Show`. It ends with exit code 1 if anything failed.

```
PASS skip day: legal cases, 0.0s
SKIP example: monthly stop in another career, 0.0s: the example mod isn't installed
FAIL cheats: free shop, 0.1s: the bill should be 0 but is 120
```

| Option | What it does |
|---|---|
| `-Mods "D:\My mod","D:\Another mod"` | Also build and install these mods. Each folder needs one `.csproj` |
| `-Commands "test cheats; test menu"` | Run only tests whose names start like that, or any commands from the list below |
| `-Games 4` | Share the tests between four games at once. The whole set then takes under two minutes. Each game needs about 3 GB of memory. From 1 to 8, only for `test` commands, and the games always close at the end |
| `-KeepOpen` | Leave the game open. The next run with `-NoBuild` then starts at once. A run that builds has to restart it |
| `-NoBuild` | Use the DLLs already in the copy |
| `-Timeout 300` | Give up after this many seconds. Normally 600 |

Every test starts with the mod on its default settings and nothing waiting, and your settings are put back afterwards. A test also fails if the game or a mod logs an error while it runs. The errors are listed after the reason if it failed for something else too, and an error inside a patched game function comes with where it happened.

Only the test output has `TIME` lines. They give seconds for each load, each Continue or Skip including retries, and each test. `prep` includes any load the runner does. `body` includes loads the test starts itself.

Quality's tests wait for the day to finish or the page to open. If they can't tell, they wait as long as before. They turn off the pause between days while advancing, except when checking the pause or comparing two weeks.

With `-Games`, each extra game gets a small folder in `_workers` that uses the same game data. To remove one, delete the `EsportsManager_Data` link inside it first, then the folder.

When several games share the tests, the script checks that each requested test gave one result, even if two commands asked for it.

For `test autosaves`, use a clean career with a quiet first week. The match test needs a career with a match for the main team within two weeks. Keep one with `baseline <slot> match` if the clean career has none. The Continue test clicks Back to Main Menu once and waits up to 20 seconds for that transition. It compares the career's MessagePack files and the test mod's data after leaving and again after reloading. It leaves out the slot metadata, which records the time of the save. Use `autosave-quit arm` and `autosave-quit verify` in two separate runs to check an actual window close.

For `test skip day: stops for`, use a clean career without a player match in the first two weeks.

Tests share one career unless they ask for a clean one with `fresh: true`. Loading takes most of the time, so ask only if an earlier test could get in the way.

The match-results cheat test starts from a clean career and checks the maps the game produces for a planned win and loss, for both squads.

The runner checks which built-in tests apply before loading. Two tests can use the clean career the previous test just opened. The finished matches test can follow the career opening test, and the damaged file test can follow the saved data test. You can still run each on its own.

## Write a test

```csharp
Tests.Register("my mod: tired players rest", "my.mod.id", RestTest);

static IEnumerable<Wait> RestTest()
{
    Tests.Set("my.mod.id", "Rest", true);
    // Set up the situation, then wait for something instead of guessing how long it takes.
    yield return Wait.Until(() => IsDone(), "the players to rest"); // Fails after 30 seconds, or the number you add.
    Tests.Same(0, CountTired(), "tired players");
}
```

`Tests.Set` can also change another mod's settings. The runner puts them back when the test ends, even if it fails or skips.

`Tests.Check` fails with your own message, and `Tests.SkipIf` ends a test that doesn't apply. Check something your mod doesn't set itself, and check that it does *not* happen with the option off.

`Situation` helps to set things up and look at the result:

| | |
|---|---|
| `Situation.Clear()` | Nothing waits for an answer, and no window is open |
| `Situation.DayIsHeld()` | Settles prompts as a click on Continue would, and says whether something still holds the day up |
| `ContinueIsUsable`, `WaitingEmails`, `OpenChats`, `Budget(budget)` | What the player would see |

[`Trigger`](career#setting-off-events) raises prompts.

If you add a finished match to the career, give it the `TournamentId` of a tournament that exists, such as one from `Invitations.Scheduled`. Home looks up the tournament of every recent match, and stops halfway if there is none. Panels are then missing too.

### Tests for your own mod

Try the [template](https://github.com/EskimoDev/Quality/tree/main/template/MyMod) from the root of the Quality repository:

```
tools\run-tests.ps1 -Game "D:\EM26 test" -Mods "template\MyMod" -Commands "test my mod"
```

`WinTest.cs` checks which matches count as wins. Leave out `-Commands` to run all registered tests, including Quality's.

The script sets both `Game` and `Loader` to the test copy and passes `-p:BuildTests=true`. It installs each DLL in `BepInEx/plugins/<assembly name>`. With `-NoBuild` it asks MSBuild for the assembly names and checks the DLLs already there. The mod stays in the test copy until you delete its folder, so later runs include its tests.

To build the template by hand, set `Game` to the test copy with the test tools installed and run `dotnet build -p:BuildTests=true`. For players, run `dotnet build`. That leaves out both `WinTest.cs` and the reference to `QualityLib.TestTools.dll`.

## Run commands yourself

Write commands to `BepInEx/test-commands.txt`, one per line. Lines that start with `#` are left out. The game deletes the file, runs them one after another, and writes to `BepInEx/test-output.txt`. Each command waits until what it started has finished, and ends with `= ok` or `= FAILED` and the reason. The last line starts with `DONE`. Quality's message for new players counts as seen from the first command on.

```
fresh
chat five_star_hotel EventManager
lawsuit
set eskimodev.quality FiveStarHotels Decline
set eskimodev.quality LegalCases PayFine
settle
state
```

| Command | What it does |
|---|---|
| `help` | Lists every command |
| `test <start of a name>`, `tests` | Run tests, or list them |
| `fresh [name]` | Put the clean career back and open it, or an extra one you kept under a name |
| `load <slot>`, `menu` | Open a career, or go back to the main menu without saving |
| `baseline <slot> [name]` | Keep this career as the clean one, or as an extra one under a name |
| `save` | Save the career |
| `plussettings` | Open Quality Plus on Settings for a picture. |
| `careerask new`, `careerask copy` | Show the Quality Plus question for a picture in the open career, with both parts on. The copy also shows three contracts, characters and money owed for payment plans. Both buttons just close it. It changes no settings or saves. |
| `plus sample` | With Quality Plus and QP Contracts on, add empty sets of terms to up to three players at your club and save |
| `plus state` | List each entry beside the person's real contract. With Plus off, read the saved file |
| `autosave-quit arm`, `autosave-quit verify` | Prepare an omitted Continue save, close the test game's window, then verify the career and mod data after restarting. Use `autosave-quit quit` in place of `arm` to ask Unity to quit from the command, or `autosave-quit match` to quit during a watched match |
| `until <yyyy-mm-dd>` | Skip a long time to get an older career. The club's matches get an instant result, contracts are extended and prompts are ignored. After three minutes on one date it prints the state and fails |
| `cswcrun <days>` | Switch Quality Plus, the World Cup and the Nations Masters on, take the job offers that arrive, and skip that many days as `until` does. National matches are calculated. Then list every edition with its dates, champions and your results, and every error that was logged. For November to January, start in late October with `cswcrun 80`. The switches stay on and the career changes, so use `fresh` afterwards |
| `cswcday [masters] <screen>` | Show what a national event adds to the game, on a made-up date: `popup`, `own`, `skip`, `list`, `home`, `results`, `title`, `offer`, `daily`, `news` or `cancel`. Don't save afterwards. `cswcshow real` puts the career's own events back |
| `cswcshow intl-job`, `cswcshow intl-offer`, `cswcshow intl-none` | Open International on match day as coach, with an unanswered offer, or before offers arrive. Use a test career and return with `cswcshow real` without saving. |
| `newyear` | Show what can stop the day, including dismissal for inactivity or bankruptcy. Leaves the career alone |
| `newyear resume` | If the game dismissed the manager for inactivity alone, restart that clock today in the open test copy. The next autosave keeps the change |
| `wait <seconds>` | Only needed for things no command waits for |
| `hooks`, `hooks <text>` | List game functions that more than one mod changes, or everything changed with that text in its name |
| `state`, `teams`, `invites`, `tournaments`, `lock` | Show the career, squads, invitations, schedule, and whether Continue can be pressed |
| `chat <subject> <role>`, `benchchat`, `lawsuit`, `bonus`, `sponsorincome` | Raise a prompt through the game's own functions. With `benchchat`, a player asks for playing time |
| `invite <tournament id> main` or `academy` | Send an invitation early |
| `academy <points>` | Make sure there is an academy, and hold its ranking points at this number or more |
| `settle` | Answer waiting prompts without moving to the next day |
| `press continue`, `press skip` | Press the game's own buttons |
| `hold on`, `hold off` | Stop the day through `DayAdvance` |
| `set <plugin id> <key> <value>` | Change a mod's setting. Use `Section:Key` if sections share a key. |
| `matches main <count>` or `academy` | Play that many matches against the best teams and a few of the weakest, and count the wins, without saving |
| `bids <fee> <count>`, `terms <wage> <months> <count>` | Make that many offers and count the answers. Both take `staff` at the end, and `bids` also takes `loan` |
| `sell <price> <count>` | Ask that price for that many of your players and see which clubs pay it. Add `loan` for loans. |
| `sale` | Sell a player for far more than the buyer has, and follow the deal until the player moves |
| `condition`, `condition spoil` | Show the team's form, morale, fitness and cohesion, after ruining them if you ask |
| `training`, `training clear`, `training fill`, `training weakest` | List training plans, after clearing or filling them |
| `training overview`, `training players [player]`, `training maps` | Open that tab of Quality's Training page, with this player |
| `training example` | Give the club an ordinary team to look at there: a bench of two, an academy, skills from 8 to 18, an empty slot, a skill at 20, a player without a plan, one who is injured, and a physiotherapist on vacation. It changes the open career, but doesn't save it |
| `offerfacts <player>` | Open a player by nickname or ID. Compare both transfer costs with the player's tabs and a Scouting row, including what the scout hides. Leaves the Transfer tab open |
| `dealpage bid`, `dealpage offer` or `dealpage loan` | Have a club bid for one of your players, answer a bid of yours with a price, or start a loan offer, and open Quality's page for it twice. Writes down how many milliseconds each time took from the click, and how many of them went into the other club's last deals. `dealpage mail bid` and `dealpage mail offer` open the email instead, on the new Mail page if that is on. Works several times in a row. It changes the open career, but doesn't save it |
| `contractpage signing`, `contractpage renewal` or `contractpage counter` | With Quality Plus and QP Contracts on, open Quality's page for a contract offer to a free agent or one of your players, or for a player's counter-offer. Switch the bonuses on first to see their rows. It changes the open career, but doesn't save it |
| `termsbox full`, `warned`, `core`, `none` or `other` | Give one of your players those terms, or with `other` another club's player a release clause, and open their Contract tab. `core` is a promise, a core they came in and a payment plan. It switches Quality Plus and its parts on. It changes the open career, but doesn't save it |
| `plusterms`, `plusterms empty` | Open Quality's page Agreed terms with made-up terms for your players: a warning, a bid, a low clause and a borrowed player with an option to buy. With `empty`, nobody has terms. It switches Quality Plus and its parts on. It changes the open career, but doesn't save it |
| `corepage`, `corepage no`, `corepage club` or `corepage squad` | Open Quality's page Buy a core for a club that fits, with three players chosen. With `no`, your club has too few ranking points for a star among them. With `club` or `squad`, it stops at the button on that page of the club. It switches Quality Plus and Buying a core on, and works while your club is at a tournament too. It writes down the notice on the page, or why the page can't be shown. It changes the open career, but doesn't save it |
| `playervalue`, `playervalue clause` or `playervalue character` | Open the page of one of your players to see the market value beside Potential. With `clause` or `character`, the player gets a release clause of 1.25 times the value. With `character`, QP Personality is switched on too and everything about the player is known. It switches Quality Plus and release clauses on. It changes the open career, but doesn't save it |
| `trainingfacts`, `trainingfacts plans [days]` | Show each skill of the main five with its weight for the role and what a month brings, now and in a plan, what to expect of each map, and how long the automatic training takes before a day with everything on. With `plans`, measure what different plans do to some players' ratings over 180 days or that many, and put everything back |
| `modespage page`, `confirm`, `share`, `paste`, `damaged` or `newer` | Open Quality's page Modes or one of its windows, without changing an option |
| `unrest` | Give your players every reason to complain, and count who does |
| `bid <fee>`, `wage <wage> <months>`, `sign`, `target` | Sign one player step by step, over several days |
| `deals` | List open offers, agreed moves and the newest emails |
| `sponsors <count>`, `injuries`, `sadden`, `scouted`, `shop` | Put the game in that situation and count what happens |
| `shoppic` | Run after `fresh` on the next line. Buys a basecamp in the test career. Saves seven `shot-shop-*.png` pictures in `BepInEx` covering a category, ORDER, ORDER with a basecamp and its trade-in, a short budget, the offer, Shop settings and ORDER in German. Restores the language and settings. |
| `shopoffpic` | Run after `fresh` on the next line. Turns the shop off and saves `shot-shopoff-shop.png`, `shot-shopoff-basecamp.png` and `shot-shopoff-settings.png` in `BepInEx`. Restores the settings. |
| `test shop off:` | Checks turning the shop off: the gear bonus, also while a save loads, buying, selling and installing, complaints, open and unrelated chats and promises, Continue and skip, the top 20 by strength, and both pages. |
| `test shop:` | Checks the shop controls, money, trade-ins, ownership and installation. One test saves and reloads a full cart in the test slot. |
| `bench`, `bench days 28`, `bench load 2`, `bench save 3`, `bench pages`, `bench scouting 10`, `bench statistics`, `bench frames 30` | Measure the game's speed. `bench` alone measures frames for one second. `bench scouting` opens Scouting and changes its sort order that many times with its speed-up off, then on, and counts how often one change draws the rows. `bench statistics` opens the Statistics page and a player's Statistics tab in every way, next to some of the game's own pages, and shows what each click costs. Add a number after the days to limit frames a second |
| `speed on`, `speed off`, `speed check`, `checked` | Turn the speed-ups on or off, or check every remembered answer |
| `play 2026-06-01` | Skip to a date the way a player would. Matches get an instant result, and it stops at anything the mods leave open |
| `timing SquadWindow.Renew` | From then on, show how long each call of a game function takes. Takes several names |
| `mailfill` | Add about 26 emails over four days for screenshots in a test career. Existing requests count towards the three waiting for answers. The game can open registration, make a bid and pay income. Reload without saving afterwards. |
| `mailshow overview`, `mailshow quiet`, `mailshow open`, `mailshow tab` | Show the new Mail page after `mailfill`: the overview, the same with nothing to answer, an open email, or the tab Transfer news. `quiet` clears what is waiting, and `open` marks that email read. Reload without saving afterwards |
| `clicks 20` | Time repeat clicks in Mail and Talk. The last two Talk lines show the change from turning on Faster portraits and logos |
| `world` | Print a fingerprint of every player and club, to compare two runs |
| `started`, `years`, `chunks` | Show how long the game took to reach the main menu, and time adding up each year or reading each month of this year |
| `unhook` | Take out every change QualityLib makes until the next start, to compare speed |
| `expect`, `expect more`, `reported` | Remember today's matches, add another day's, then check that each one was reported as finished |
| `nextmatch`, `watch`, `live <speed>` | Show today's match, watch it, and follow the score. For `watch`, open the match first with `press continue` |
| `watchall [speed]` | Watch the whole match by itself. More than 4 times the normal speed makes the results unreliable |
| `stats [days]`, `top`, `mvps` | Averages of every map, the best players of the year, and the MVPs with the game's rating and with ours |
| `mvpemail <major\|tier1\|tier2\|small> [end]` | Send and open the email about the MVP of the newest finished tournament of this size. With `end` it scrolls to the end. If no such tournament has ended this year, the newest one of tier 1 is drawn as one, and the output says so |
| `careeremail <best\|club\|normal\|short\|full\|legend>` | Retire a fitting player and open the email about their career: the one with the most honours, one of your own, one with a few titles, or one with at most two seasons and no title. Don't save afterwards. `full` and `legend` show careers made by hand and retire nobody: one with as much as fits on the card, and a great one of nine seasons. `careeremail count` says how many players of 29 and older are big names |
| `newsmail <leave\|renew\|rumour\|signing\|sale\|farewell\|aisigning\|aifarewell\|airumour\|light\|dark\|nophoto\|nologo\|trophies>` | Make this news email about real players and open its article. The three with `ai` are Quality's own articles about another club. The last five are `leave` with a white or nearly black club colour, without the player's photo or the club's logo, or with made-up trophies and MVP awards of every kind. `transfers`, `academysale`, `retirement` and `seasonend` work too. Don't save afterwards |
| `endmail <third\|won\|absent\|out\|bare\|old>` | Make an email about the end of a tournament with real clubs and made-up results, and open it: your club third, winner of a Major, not there, or 9th to 12th, and an email without the details. `old` is `third` with the game's own tables, and leaves the option off. Don't save afterwards |
| `cardmail <email> <kind> [old]` | Make one of the game's other report emails about real clubs with made-up results, and open it. `cardmail prematch full\|few` is your analyst's report before a match, with 7 known maps, a pick and a ban, or with only 2 maps. `cardmail monthly normal\|few` is the monthly report with 8 matches or 1. `cardmail digest normal\|one\|week` is the transfer news with 8 deals, 1, or 60 with "Show all". `cardmail reputation normal\|small\|none` is the reputation news with 29 players, 3, or 9 of whom none is yours. `cardmail finance month\|loss\|all` is the finance report about a good month, a month with a loss, or all time with 13 kinds of income and expenses. It also replaces the operations in the club's books. `cardmail stickers normal\|revival\|final` is the sticker money when the stickers come out, the letter about older ones that sell again, which has no card, or the final sale. `cardmail rating changed\|same` is the news that clubs are rated in a new way, with another rating for your club or the same one. `old` shows the game's own view, and leaves the option off. Don't save afterwards |
| `mvphome <major\|tier1\|tier2\|small> [small]` | Show Home with the newest final of this size and its MVP, or a tier 1 final in its place as above. A second `small` shows the smallest panel, as in `mvphome major small`. This changes your layout of Home, and the final goes away when the game fills Home again |
| `top20email <place> [trophies] [MVP awards]` | Open the email about this place in the newest yearly top 20. Without one yet, the game makes this year's early, so don't save afterwards. With numbers, the player's wins are replaced with that many made-up ones until you load the career again, such as `top20email 1 8 2` for a picture |
| `accolades <place> [<place>...]` | Give the first of your main squad these top 20 places in past years, newest first, and open the Accolades of their career, such as `accolades 1 3 7 18` for a picture. Don't save afterwards |
| `hall <year or best> [place]` | Open the Hall of fame on the best players or a year's top 20, with the player in that place chosen, such as `hall 2028 7` for a picture |
| `together` | Enter both teams in one tournament, or show how they are doing |
| `message <text>`, `menuclose` | Show a message in the corner, or close the options menu |
| `promises`, `promises clear` | List or forget promises made to staff and players |
| `page <name>` | Open one of the game's pages, such as `page squad` |
| `h2h [first\|old]` | Open the window before a match against the rival your club has met most, with both side panels open, for `shot`. With `first` it is a rival never met, with `old` one met only in earlier years. Don't continue or save afterwards |
| `tap <x> <y>` | Click a spot that isn't a button. Both go from 0 to 1, from the top left |
| `buttons`, `click <text>`, `slide <row> <value>`, `type <row> <word>`, `scroll <0-1>` | Use menus |
| `shot <name>` | Save a screenshot in `BepInEx`. For pictures of the menu, first run `set eskimodev.qualitylib.testtools ShowDemoPage false` and restart, so the test tools' own page isn't listed |
| `shots [em26, system or both] [filter]` | Save a [picture of every page](#pictures-of-every-page) |
| `talkshots` | Save pictures of the windows and letters around an IGL change in `BepInEx/shots`. It uses a fresh test career |
| `language <code>` | Show the game in [another language](translations#try-it), such as `language ru`, until it closes |
| `tree <object> [depth]` | List what is inside something on screen, with sizes |
| `point <object or tooltip>` | Put the mouse over something, named by the object or by the text of its tooltip, such as to show it |
| `tips` | List the tooltips of everything on screen, to use with `point` |
| `gallery`, `gallerywindow`, `gallerycost` | Open a page or a window with every one of [the game's own parts](native), or say how long each takes to make |
| `pagebuttons on` or `off` | Show two extra buttons on Squad |
| `census <type> [text]` | List every loaded interface part of a type, such as `Button` or `StyledDropdown`, also on pages that aren't open |
| `dump <part of a path> [depth]` | Write what is inside something to `BepInEx/test-dump.txt`, also when it isn't on screen. Use ? for a space |
| `scrollto <object> <0 to 1>` | Scroll the list this object is in. 0 is the top |
| `tournament <name> [players or teams]` | Open a tournament of this year, or its statistics |
| `ignore`, `clearemails`, `add <budget> <amount>` | Clear chats, clear emails, change a budget |

### Checking Quality Plus across restarts

Quality Plus asks in each career whether to use it. While tests run, `PlusAnswer` says yes in every career they open, without saving it. Tests about the question itself set `PlusAnswer.IsLeftToTest`. Outside tests the question comes as in the game.

Use a test career. Run `plus sample`, switch Quality Plus off and restart. Play a few days, renew one of the contracts, save and run `plus state`. The entries should still be the old ones. Repeat with the Quality plugin removed. Keep QualityLib and the test tools installed so the copy still uses TestSaves.

Put Quality back and turn both switches on. Look for one message about the players whose terms ended. Run `plus state` again. Only unchanged contracts should still have their terms. Save and reopen to check that the message doesn't come back.

## Pictures of every page

`shots` opens one page after another, waits until nothing moves, and saves numbered pictures in `BepInEx/shots`. It works on the hidden desktop and while the game is minimised. Open a career first.

```
shots
shots both
shots system menu:
shots em26 home
```

It covers every page of the mod menu, each page made with `ModPages`, Quality's windows, and the game's pages that Quality adds to. Without a style it uses the one you have now. The filter is part of a page's name: `menu:`, `page:`, `window:` and `game:` pick a whole group.

A long page is scrolled and gets up to 8 pictures. Each picture gets one line in the output:

```
shot-004-em26-menu-quality-home.png: Menu: Quality, Home
shot-009-em26-page-my-mod-id-board.png: Page: my.mod.id.board. WARNING: text is cut off: "A very long name"
```

It warns about text that is cut off or runs over its box, rows that overlap, and errors in the log while the page was open. Warnings are about the whole page and are on its first line. Text and rows are only checked in what mods draw, not in the game's own parts. The command fails if a page doesn't open, but not because of a warning.

- Rows of the menu that are hidden by another option are not in the picture.
- The window before a match and the match report show a match that doesn't exist. They need a tournament with results, so a new career has to move on a few days first.
- **Your skip** shows your last skip, or an example if there is none.
- The window after sending contract offers is left out, because it would mean sending them.
- A page without a button on the left opens for one of your players.

Nothing in the career changes, and your settings and style are put back. At the end the game is on the page you had open, or on Home after a page about one player or tournament. Each run replaces the pictures of the last one. They show names from the career, so don't add them to a repository.

## Your own commands

Command names ignore case. If two commands have the same name, the first one stays and the test tools log an error.

```csharp
TestCommands.Register("tired", "Lists tired players.", words => TestCommands.Print("nobody is tired"));
```

`TestCommands.Fail(reason)` ends a command as failed. For one that has to wait for the game, return `IEnumerable<Wait>` as a test does.
