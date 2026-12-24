---
title: For coding agents
nav_order: 10
---

# For coding agents

Read this before changing the repository or writing a mod with QualityLib. [`AGENTS.md`](https://github.com/EskimoDev/Quality/blob/main/AGENTS.md) in the repository has the build commands and the full rules for changing Quality itself.

## Rules

1. **Never touch a real career.** Test in a second copy of the game with [the test tools](test-tools), which keep their own saves.
2. **Keep private things out of commits.** No user names, home folder paths, computer names, saves, logs, settings files or screenshots. The one exception is pictures in `docs/assets`: the Quality menu, cropped to its own window, and game pages with Quality's panels. Take them in a test career, with no manager or save name in view.
3. **Keep the game's files out too.** No DLLs, interop files, extracted assets or class listings.
4. **Leave the player in charge.** Automatic answers start on "Ask me", and cheats start off.
5. **Rules only decide.** They must not change anything.
6. **Don't take over the screen.** `run-tests.ps1` starts the game on a hidden desktop, and the test tools work there.

## Finding things

| You want to | Look at |
|---|---|
| Pick the right part for something the player sees | [Which part do I need?](elements) |
| Add options | [Options menu](menu) |
| Answer or stop on prompts | [Prompts and days](prompts) |
| Set up money, squads or ranking | [Changing the career](career) |
| React to matches and signings, or save your own data | [Events and saved data](events) |
| Work with ratings, rankings, past seasons or emails | [Ratings, rankings and panels](stats) |
| Add a panel to Home or a page of your own | [Panels](stats#panels-on-home-and-before-a-match) and [pages](stats#a-page-of-your-own) |
| Understand why something happens | [How it works](how-it-works) |
| Use the game's own buttons, tables and windows | [The game's own parts](native) |
| Show texts in the player's language | [Other languages](translations) |
| Copy a working mod | [`src/ExampleMod`](https://github.com/EskimoDev/Quality/tree/main/src/ExampleMod) |

## Build

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and a game folder with [EM26 ModKit](https://www.nexusmods.com/esportsmanager2026/mods/66) that has been started once.

```
git clone https://github.com/EskimoDev/Quality
cd Quality
dotnet build src/Quality -c Release -p:Loader="<game folder>"
tools\package.ps1
```

The build line makes Quality and QualityLib. The last line puts the zip and the installer in `dist`.

## Testing a change

1. Run `tools\run-tests.ps1 -Game "<copy folder>"`. It builds, starts the copy and [runs every test](test-tools#run-the-tests). Add `-Mods "<mod folder>"` to build and test your own mod too.
2. Add a test for what you changed. Check three cases: "Ask me" still stops the day, each answer does the right thing, and money or dates changed by the right amount.
3. Make sure your test can fail. Break the code on purpose once and run it again.
4. Never let a test read back a value the mod itself sets. Look at what it leads to, such as rounds won, money spent or emails sent.
5. For menu changes, use `click` and `shot`, and look at the screenshot.
6. Finish with a natural run using `press skip`, and check the logs for errors.

Say plainly what you could not test.
