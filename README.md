<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/wordmark-white.png">
  <img src="docs/assets/wordmark-dark.png" alt="Quality" width="320">
</picture>

# Quality for Esports Manager 2026

**An all-in-one quality-of-life mod that keeps the game's own look.** It answers routine prompts while you skip days, adds player ratings and season stats, and lets you choose how each part works.

[Install](#installation) · [All options](https://eskimodev.github.io/Quality/players) · [For modders](#for-modders) · [Docs](https://eskimodev.github.io/Quality/)

![Version](https://img.shields.io/badge/version-0.14.5-orange)
![Game version](https://img.shields.io/badge/game-1.1.4.8-informational)
![Loader](https://img.shields.io/badge/loader-EM26%20ModKit-informational)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

<img src="docs/assets/home.png" alt="The game's Home page with Quality's panels: your season, squad ratings, and your ranking with the ten teams around you" width="100%">
<p><sub>The Home page with Quality's panels, in a test career.</sub></p>

</div>

## What it does

Quality began as a way to skip days without interruptions and has grown well past that. Each part has its own option in the game, under **Settings → Quality**. It's open source, and other mods can build on it.

Automatic answers start on **Ask me**, which keeps the game's normal prompt, and cheats start off. The ratings, player and team pages, Hall of fame, main Home panels, points preview, staff contract reminders, a short message after a skip and faster skipping are on from the start. Match reports, tactic results, the other Home panels, limits for scout reports, reasons to stop a skip, emails about saved players, page hotkeys, skipping the intro and fewer autosaves are yours to turn on.

### Skip days without the interruptions

| When the game stops you for | Quality can |
|---|---|
| Unallocated funds | Move them to the budget you pick |
| Income, sponsor emails and sponsor goals | Confirm the emails and claim the rewards |
| Legal cases | Pay the fine or go to court |
| Flights, hotels and promo events | Accept or decline |
| Raises, renewals and transfer requests | Agree or refuse |
| Contracts you already agreed terms for | Confirm them, if the squad and budget have room |
| Sickness, injuries, vacations and psychological help | Acknowledge, pick a treatment, or approve time off |
| Scout tips and staff requests | Accept or decline |
| Benched players, a short line-up and office complaints | Make the promise, or turn it down |
| Tournament invitations | Accept or decline by tier, separately for the main team and academy |

- **Conditions** for fines, flights, hotels, raises, renewals and office upgrades: pay only up to $50K, for example, or accept only with $200K or more in a budget. If the money isn't there, you still get the normal prompt.
- **Training plans:** fill in the empty ones, or keep every player on their weakest skills or the skills that count for their role.
- **Reasons to stop**, if you turn them on: end a skip when a budget runs low, a contract or promise is about to run out, or a player's mood falls.
- **Skip summary:** see your money, results, contracts running out and everything Quality handled.

<img src="docs/assets/menu-skip-day.png" alt="Quality's Skip day page, with a choice for each prompt" width="720">

### Follow your season

<img src="docs/assets/hall-of-fame.png" alt="The Hall of fame page, with a card for each of the best three players" width="100%">

- **Player pages:** a rating compared with everyone else, numbers for each map and side, every year, last matches, top 20 places, MVP awards and titles from tier 2 up.
- **Hall of fame:** the best players of your career, and every year's top 20.
- **Team pages:** the line-up, results and trophies of any team, who played for it over the years, and its world ranking over your whole career. Point at a month to see the five who played then.
- **Home panels:** your season, squad ratings, win rate on each map and the year's top players. A **Graph** tab beside the ranking shows the last year for you and the ten teams around you. Turn on more panels, such as what runs out soon, how players on loan are doing, and how many months your budgets will last.
- **Ratings closer to HLTV's:** 1.00 is average, and deaths count. They show on the player, match, tournament and statistics pages, and pick MVPs and the yearly top 20.
- **Points before a match:** see what a win or a loss would do to your world ranking.
- **Match report**, if you turn it on: both teams' maps, line-ups, last results and earlier meetings. **Why this win chance**, a second option, adds what raises or lowers the game's win chance and how often you really win at each chance.
- **Tactic results**, if you turn them on: how often each of your tactics wins rounds in matches you watched, by map, side and what the opponent bought.
- **Scout reports**, if you turn it on: only players from the regions, ages and roles you pick.
- **Contracts:** offer renewals to players and staff from one window, with the effect on your wage budget before you send anything.
- **Mail:** get reminders before staff contracts end. If you choose to, have transfer news weekly or not at all, hear about changes for players you saved, and clear out old emails you've read.

<details>
<summary>See the player page, team roster, ranking history, match window, match report, Contracts, skip summary, Tournaments page and Cheats page</summary>

<p>
  <a href="docs/assets/player-page.png"><img src="docs/assets/player-page.png" alt="A player's page, with their trophies and each number compared with the average" width="49%"></a>
  <a href="docs/assets/ranking-history.png"><img src="docs/assets/ranking-history.png" alt="A team's place in the world ranking over the whole career, with a card that shows its rank and line-up in one month" width="49%"></a>
</p>
<p>
  <a href="docs/assets/team-roster.png"><img src="docs/assets/team-roster.png" alt="A team's page, with a bar for each time a player was there" width="49%"></a>
  <a href="docs/assets/player-in-depth.png"><img src="docs/assets/player-in-depth.png" alt="A player's numbers for each map, on attack and on defence, compared with the average" width="49%"></a>
</p>
<p>
  <a href="docs/assets/match-preview.png"><img src="docs/assets/match-preview.png" alt="The window before a match, with the points and place after a win and after a loss" width="49%"></a>
  <a href="docs/assets/match-report.png"><img src="docs/assets/match-report.png" alt="The match report, with the points behind the win chance and what map training and favourite maps add on each map" width="49%"></a>
</p>
<p>
  <a href="docs/assets/contracts.png"><img src="docs/assets/contracts.png" alt="The Contracts window, with players and staff ticked and the wages before and after" width="49%"></a>
  <a href="docs/assets/skip-summary.png"><img src="docs/assets/skip-summary.png" alt="The summary after a skip, with the budget that changed and what was handled" width="49%"></a>
</p>
<p>
  <a href="docs/assets/menu-tournaments.png"><img src="docs/assets/menu-tournaments.png" alt="The Tournaments page, with a choice for each tier" width="49%"></a>
  <a href="docs/assets/menu-cheats.png"><img src="docs/assets/menu-cheats.png" alt="The Cheats page, with cheat mode, match results and deals" width="49%"></a>
</p>
</details>

### Wait less

- **Faster skipping:** 28 days took 38 seconds instead of 61 in a long career, with Quality's default settings. You can also turn off the short pause it leaves between days. [How it works →](https://eskimodev.github.io/Quality/how-it-works#speed)
- **Less waiting between pages:** Mail and trophy boards open faster in long careers, Scouting has less to work out, and a click in Talk took 50 ms instead of 132 in a test career.
- **Tab** moves between text boxes, such as length and wage in a contract offer.
- **Back** opens the previous page on the first click after a skip from Home.
- **Fewer autosaves**, if you turn it on: Continue saves every three days instead of every day. A crash can then lose more progress.
- **Skip the intro**, if you turn it on, and go straight to the main menu.
- **Page hotkeys**, if you turn them on, jump to a page with one key, such as F4 for Squad.

Quality doesn't reskin the game. Its own menu, windows and panels follow the game's design, or a plainer style if you prefer. [Every option explained →](https://eskimodev.github.io/Quality/players)

## Cheats

Cheats are off until you turn them on, and you pick each one separately. **Cheat mode** keeps them close while you play, with a button at the top of the screen and a key (F8).

- **Matches:** always win or always lose, for the main team or the academy.
- **Deals:** clubs, players, staff and sponsors say yes, and the shop is free and fully unlocked.
- **People:** no injuries, loyal players, every skill visible, and the best form, morale, fitness and cohesion.
- **Career:** money, maximum skills, ranking points and tournament invitations.
- **Time:** skip up to a year at once, or straight to a date.

> [!WARNING]
> Signings, sales, money and skill changes are saved in your career and can't be undone. Back up your save first if you might want it back.

[What each cheat does, and its limits →](https://eskimodev.github.io/Quality/players#cheats)

## Installation

**The first public beta isn't out yet,** so there is nothing to download under Releases. Until then, you can [build Quality yourself](#build-it-yourself). Back up any career you care about, and [report what goes wrong](#help-and-contributions).

### With the installer

1. Close the game.
2. Download **Quality-Installer** from the [latest release](https://github.com/EskimoDev/Quality/releases) and open it.
3. Click **Install**.
4. Start the game through Steam. The first start can take a minute or more, and ModKit opens a console window next to the game.
5. Open a career. A short message offers a quick setup, and all options are under **Settings → Quality**.

The installer finds the game through Steam. It downloads [EM26 ModKit](https://www.nexusmods.com/esportsmanager2026/mods/66), the mod loader Quality runs on, from its author's own release if you don't have it. Use the same installer to update or uninstall. It never touches your careers, other mods or their settings.

Windows may warn you about an unknown publisher, because the installer isn't signed. Its whole source is in [`installer`](installer), and you can [build it yourself](#build-it-yourself) or install by hand.

### By hand

1. Close the game and install [EM26 ModKit](https://www.nexusmods.com/esportsmanager2026/mods/66) 2.3.0 as its page says.
2. Download the zip from the [latest release](https://github.com/EskimoDev/Quality/releases).
3. Extract it into the game folder, the one with `EsportsManager.exe`.

**To update,** extract the new zip over the old one. **To remove it,** delete the `Quality` and `QualityLib` folders in `BepInEx/plugins`. Keep `QualityLib` if another mod uses it. Anything cheats changed stays in your career.

### Build it yourself

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and a game folder with ModKit that has been started once.

```
git clone https://github.com/EskimoDev/Quality
cd Quality
dotnet build src/Quality -c Release -p:Loader="<game folder>"
tools\package.ps1
```

The last line puts the zip and the installer in `dist`.

## For modders

Quality is built on **QualityLib**, a library any mod can use. Your options appear in the same menu, in the style the player picked.

| Build with | For example |
|---|---|
| [Menus and messages](https://eskimodev.github.io/Quality/menu) | Option pages, windows, hotkeys and screen buttons |
| [Prompts and days](https://eskimodev.github.io/Quality/prompts) | Answer chats, emails, invitations, bids and contracts, or stop a skip |
| [Career changes](https://eskimodev.github.io/Quality/career) | Match results, offers, injuries, scouting and training plans |
| [Events and saved data](https://eskimodev.github.io/Quality/events) | React to matches, tournaments, signings and injuries, and keep your own data with each career |
| [Ratings and panels](https://eskimodev.github.io/Quality/stats) | Player and team stats, rankings, and panels with tables and charts on Home or before a match |
| [Test tools](https://eskimodev.github.io/Quality/test-tools) | Automatic tests in a second copy of the game, with its own saves |

```csharp
ModMenu.Page("me.mymod", "My mod")
    .Toggle("Louder crowd", loud)
    .Slider("Crowd size", size, 0, 100);
```

If two mods answer the same prompt, the player picks which one goes first on the **Mod order** page. [What stays stable](https://eskimodev.github.io/Quality/stable) lists what a library update won't break.

Start with [your first mod](https://eskimodev.github.io/Quality/getting-started), the [starter template](template/MyMod) or the [example mod](src/ExampleMod). Coding agents should read [AGENTS.md](AGENTS.md) first.

## Coming next

Planned for later versions, so not in 0.14.5:

- An offer to pause a mod that keeps failing
- Short notes in the game on what changed after an update

## Common questions

<details>
<summary>Why does a skip still stop sometimes?</summary>

Match days, transfer bids and counteroffers still need you. So does anything left on **Ask me**, or that a budget can't cover. The game also stops every skip after 7 days, unless you change that under Cheats.
</details>

<details>
<summary>Is it safe for my career?</summary>

Automatic answers do what the game's own buttons do. Your options are kept outside your saves, and Quality keeps small files of its own with each career. Cheats change your career for good, so try them in one you don't mind changing.
</details>

<details>
<summary>Does it work with other mods?</summary>

Using Quality together with the [iamgri mod](https://www.nexusmods.com/esportsmanager2026/mods/86) isn't supported. The two do many of the same things in their own way, so pick the one you like best.
</details>

<details>
<summary>What happens after a game update?</summary>

Each part of Quality is attached separately, so a change in the game should only switch off the part it affects. The options menu tells you which parts are off.
</details>

## Help and contributions

[Report a problem](https://github.com/EskimoDev/Quality/issues/new) and say what you did and what you expected to happen. In the game, open **Settings → Quality → QualityLib** and click **Show** beside **Copy a problem report**. It has the versions, your changed settings and the last errors, without your user name, computer name or folders. You see it before you copy it, and nothing is sent. [What is in it →](https://eskimodev.github.io/Quality/players#reporting-a-problem)

If the game doesn't start, use `BepInEx/LogOutput.log` instead. That file can contain your Windows user name, so remove it before you post it.

**Quality speaks the language you play in.** So far that's English, Russian, German, Simplified Chinese, Brazilian Portuguese, French, Spanish, Polish and Turkish. In any other language you see English. The translations were made by a machine. If you see something wrong in yours, [here is how to correct it](https://eskimodev.github.io/Quality/correct-a-translation). It takes a minute and no programming.

To change Quality itself, start with [How it works](https://eskimodev.github.io/Quality/how-it-works) and run the [automatic tests](https://eskimodev.github.io/Quality/test-tools) in a second copy of the game.

## Licence

[MIT](LICENSE), so you can use it in your own mods as long as you keep the copyright notice. This is an unofficial fan project, not affiliated with the game's developer. No game code or data files are included.
