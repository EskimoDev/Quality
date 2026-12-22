<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/wordmark-white.png">
  <img src="docs/assets/wordmark-dark.png" alt="Quality" width="320">
</picture>

# Quality for Esports Manager 2026

**Skip days without the interruptions.** Quality answers routine prompts the way you choose, handles tournament invitations, and has optional cheats for when you want them.

[Install](#installation) · [All options](https://eskimodev.github.io/Quality/players) · [For modders](#for-modders) · [Docs](https://eskimodev.github.io/Quality/)

![Version](https://img.shields.io/badge/version-0.11.0-orange)
![Game version](https://img.shields.io/badge/game-1.1.4.8-informational)
![Loader](https://img.shields.io/badge/loader-BepInEx%206-informational)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

<img src="docs/assets/menu-skip-day.png" alt="Quality's Skip day page, with automatic answers for money, travel and events" width="720">
<p><sub>Quality's menu inside the game, under Settings</sub></p>

</div>

## What it does

Every answer starts on **Ask me**, which keeps the game's normal prompt, and training plans are left to you. You choose what to automate, and nothing is answered until you press Continue or skip.

| When the game stops you for | Quality can |
|---|---|
| Unallocated funds | Move them to the budget you pick |
| Income and sponsor emails | Confirm them, and claim sponsor goals |
| Legal cases | Pay the fine or go to court |
| Flights, hotels and promo events | Accept or decline |
| Scout tips and staff requests | Accept or decline |
| Benched players asking to play | Promise a place, or ask for patience |
| Tournament invitations | Accept or decline by tier, separately for the main team and academy |
| Training plans | Fill them in for every player and trainer |

**See more on Home:** the season's top players, your squad's ratings, your ranking over time and your win rate on each map, in the game's own look. Ratings are close to HLTV's, where 1.00 is average, and the window before a match shows what a win or a loss would do to your ranking.

**Set conditions**, such as paying fines only up to $50K or accepting hotels only with enough in the budget. After each skip, a summary shows your money, results and everything Quality handled.

If a budget can't cover a payment, you still get the normal prompt. There are also optional hotkeys that jump to a page, such as F4 for Squad. [Every option explained →](https://eskimodev.github.io/Quality/players)

<details>
<summary>See the Tournaments and Cheats pages</summary>

<p>
  <a href="docs/assets/menu-tournaments.png"><img src="docs/assets/menu-tournaments.png" alt="The Tournaments page, with a choice for each tier" width="49%"></a>
  <a href="docs/assets/menu-cheats.png"><img src="docs/assets/menu-cheats.png" alt="The Cheats page, with cheat mode, match results and deals" width="49%"></a>
</p>
</details>

## Faster game

- **Skipping days is about three times as fast.** 28 days took 20 seconds instead of 61 in a test career, with exactly the same results.
- **Skip the intro** and go straight to the main menu.

Each has a switch on the Speed page. [How it was measured →](https://eskimodev.github.io/Quality/how-it-works#speed)

## Cheats

Cheats are off until you turn them on. **Cheat mode** then keeps them one click away while you play, with a button at the top of the screen and a key (F8).

- **Matches:** always win or always lose, for the main team or the academy.
- **Deals:** clubs, players, staff and sponsors say yes, and the shop is free and fully unlocked.
- **People:** no injuries, loyal players, every skill visible, and the best form, morale, fitness and cohesion.
- **Career:** money, maximum skills, ranking points and tournament invitations.
- **Time:** skip up to a year at once, or straight to a date.

> [!WARNING]
> Signings, sales, money and skill changes are saved in your career and can't be undone. Back up your save first if you might want it back.

[What each cheat does, and its limits →](https://eskimodev.github.io/Quality/players#cheats)

## Installation

There is no packaged download yet, so for now you [build it yourself](#build-it). You also need a mod loader:

| Loader | Testing |
|---|---|
| [EM26 ModKit](https://www.nexusmods.com/esportsmanager2026/mods/66) 2.3.0 | **Recommended.** Tested, and other mods for this game need it. |
| [BepInEx 6](https://builds.bepinex.dev/projects/bepinex_be) build 794, Unity IL2CPP, Windows x64 | Also tested |

1. **Install one loader** by extracting it beside `EsportsManager.exe`. To move from BepInEx to ModKit, extract ModKit over it.
2. **Start the game once.** The first start takes longer while the loader prepares its files.
3. **Copy Quality in.** Put the `Quality` and `QualityLib` folders in `BepInEx/plugins`.
4. **Choose your answers** in the game under **Settings → Quality**.

To remove it, delete those two folders. Automatic answers store nothing in your saves, but changes made with cheats stay in your career.

## For modders

Quality comes with **QualityLib**, a library any mod can use:

- **A shared options menu** with sub-pages, lists, sliders, text boxes and keys
- **Windows and messages** of your own, in the same style
- **Hotkeys and screen buttons** for your own features
- **Rules for prompts:** answer chats, emails, invitations, bids and contracts, or hold the day
- **Career changes and overrides:** match results, offers, injuries, scouting and more
- **Game events and saved data:** finished matches, signings, and your own data kept with each career
- **Test tools** that run automatic tests in a second copy of the game, with its own saves

```csharp
ModMenu.Page("me.mymod", "My mod")
    .Toggle("Louder crowd", loud)
    .Slider("Crowd size", size, 0, 100);
```

[Your first mod →](https://eskimodev.github.io/Quality/getting-started) · [Starter template](template/MyMod) · [Example mod](src/ExampleMod) · Coding agents should start with [AGENTS.md](AGENTS.md).

### Build it

You need the .NET 8 SDK, and a game folder with a loader installed and started once.

```
dotnet build src/Quality -c Release -p:Loader="<game folder>"
```

Copy `Quality.dll` and `QualityLib.dll` from their `bin/Release/net6.0` folders into `BepInEx/plugins/Quality` and `BepInEx/plugins/QualityLib`.

To build it and run every test in a [separate copy of the game](https://eskimodev.github.io/Quality/test-tools):

```
tools\run-tests.ps1 -Game "<copy of the game>"
```

Add `-Mods "<mod folder>"` to build and test your own mod too. The [template](template/MyMod) includes a [sample test](https://eskimodev.github.io/Quality/test-tools#tests-for-your-own-mod).

## Common questions

<details>
<summary>Why does a skip still stop sometimes?</summary>

Match days, transfer and contract offers, holiday and injury chats, and requests for raises or transfers still need you. So does anything left on **Ask me**. The game also stops every skip after 7 days, unless you change that under Cheats.
</details>

<details>
<summary>Does it work with other mods?</summary>

It works together with the [iamgri mod](https://www.nexusmods.com/esportsmanager2026/mods/86), as a skin and with its Realism Pack. That mod does a few of the same things itself, such as tournament invitations. [See which ones](https://eskimodev.github.io/Quality/players#with-the-iamgri-mod).
</details>

<details>
<summary>Is it safe for my career?</summary>

Automatic answers do what the game's own buttons do. Cheats change your career for good, so try them in one you don't mind changing.
</details>

<details>
<summary>What happens after a game update?</summary>

Each part of Quality is attached separately, so a change in the game should only switch off the part it affects. `BepInEx/LogOutput.log` lists which parts are ready.
</details>

## Help

[Report a problem](https://github.com/EskimoDev/Quality/issues/new) with your game version, your loader and what you expected to happen. Logs can contain your Windows user name, so remove it before you post one.

## Licence

[MIT](LICENSE), so you can use it in your own mods as long as you keep the copyright notice. This is an unofficial fan project, not affiliated with the game's developer. No game code or data files are included.
