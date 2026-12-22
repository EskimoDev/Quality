# Instructions for coding agents

Quality is a BepInEx mod for Esports Manager 2026. Full docs: https://eskimodev.github.io/Quality/agents (source in `docs/`).

## Layout

- `src/QualityLib`: shared library (menu, prompt rules, day hook, career changes). Public API, so keep it compatible.
- `src/Quality`: the mod itself. Uses only the library's public API.
- `src/QualityLib.TestTools`: runs commands in a second copy of the game.
- `src/ExampleMod`: a working example. Keep it compiling.
- `template/MyMod`: the starter project for other modders. It only needs QualityLib.dll, not this repository.
- `docs`: the website. Update it in the same change as the code.

## Build

```
dotnet build src/Quality -c Release -p:Loader="<game folder with BepInEx, started once>"
```

## Test

```
tools\run-tests.ps1 -Game "<second copy of the game>"
```

Builds, starts that copy minimised, runs every test and exits with 1 if any failed. Add `-Games 4` to share the tests between four games at once, which takes under two minutes. Add a test for what you change in `src/QualityLib.TestTools/QualityTests.cs`, and break the code once to see it fail.

## Rules

1. Never test on a real career. Use a second copy of the game with `QualityLib.TestTools`.
2. Never commit user names, home folder paths, computer names, saves, logs, settings files or screenshots. The one exception is pictures of the Quality menu, cropped to its own window, in `docs/assets`.
3. Never commit files from the game: DLLs, interop files, assets or class listings.
4. Every automatic answer defaults to "Ask me", and anything else that acts for the player defaults to off. Cheats default to off.
5. Rules only decide. They must not change anything.
6. Say plainly what you could not test.
