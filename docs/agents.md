---
title: For coding agents
nav_order: 9
---

# For coding agents

Read this before changing the repository or writing a mod with QualityLib. The same rules are in [`AGENTS.md`](https://github.com/EskimoDev/Quality/blob/main/AGENTS.md).

## Rules

1. **Never touch a real career.** Test in a second copy of the game with [the test tools](test-tools), which keep their own saves.
2. **Keep private things out of commits.** No user names, home folder paths, computer names, saves, logs, settings files or screenshots.
3. **Keep the game's files out too.** No DLLs, interop files, extracted assets or class listings.
4. **Don't take over the screen.** The test tools work while the game is minimised.

## Finding things

| You want to | Look at |
|---|---|
| Add options | [Options menu](menu) |
| Answer or stop on prompts | [Prompts and days](prompts) |
| Set up money, squads or ranking | [Changing the career](career) |
| Understand why something happens | [How it works](how-it-works) |
| Copy a working mod | [`src/ExampleMod`](https://github.com/EskimoDev/Quality/tree/main/src/ExampleMod) |

## Testing a change

1. Build with `-p:Loader="<copy folder>"` and copy the DLLs into the copy's `BepInEx/plugins`.
2. Start the copy, wait for "Chainloader startup complete" in the log, then `load` a test career.
3. Set up the situation with commands, use `settle` or `press continue`, and check with `state`.
4. Check three cases: "Ask me" still stops the day, each answer does the right thing, and money or dates changed by the right amount.
5. For menu changes, use `click` and `shot`, and look at the screenshot.
6. Finish with a natural run using `press skip`, and check the logs for errors.

Say plainly what you could not test.
