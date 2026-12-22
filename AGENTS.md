# Instructions for coding agents

Quality is a BepInEx mod for Esports Manager 2026. Full docs: https://eskimodev.github.io/Quality/agents (source in `docs/`).

## Layout

- `src/QualityLib`: shared library (menu, prompt rules, day hook, career changes). Public API, so keep it compatible.
- `src/Quality`: the mod itself. Uses only the library's public API.
- `src/QualityLib.TestTools`: runs commands in a second copy of the game.
- `src/ExampleMod`: a working example. Keep it compiling.
- `template/MyMod`: the starter project for other modders. It only needs QualityLib.dll, not this repository.
- `docs`: the website. Update it in the same change as the code.
- `tools`: the script that builds, starts the copy and runs the tests.

## Build

```
dotnet build src/Quality -c Release -p:Loader="<game folder with BepInEx, started once>"
```

## Test

```
tools\run-tests.ps1 -Game "<second copy of the game>"
```

Builds, starts that copy minimised, runs every test and exits with 1 if any failed. Add `-Games 4` to share the tests between four games at once, which takes under two minutes. Add a test for what you change to the file in `src/QualityLib.TestTools` that covers it, such as `SkipPromptTests.cs` or `MailTests.cs`, and break the code once to see it fail. A new test file has to be registered in `Plugin.cs` there.

After changing `tools/run-tests.ps1`, also run `tools\check-run-tests.ps1`. It checks how results are read and needs no game.

## Version

The version is in `src/Directory.Build.props`, in `Version` in `src/QualityLib/Plugin.cs` and on the badge in `README.md`. Change all three together.

## Rules

1. Never test on a real career. Use a second copy of the game with `QualityLib.TestTools`.
2. Never commit user names, home folder paths, computer names, saves, logs, settings files or screenshots. The one exception is pictures in `docs/assets`: the Quality menu, cropped to its own window, and game pages with Quality's panels. Take them in a test career, with no manager or save name in view.
3. Never commit files from the game: DLLs, interop files, assets or class listings.
4. Every automatic answer defaults to "Ask me", and anything else that acts for the player defaults to off. Cheats default to off.
5. Rules only decide. They must not change anything.
6. Say plainly what you could not test.
