# Instructions for coding agents

Quality is a BepInEx mod for Esports Manager 2026. Full docs: https://eskimodev.github.io/Quality/agents (source in `docs/`).

## Layout

- `src/QualityLib`: shared library (menu, prompt rules, day hook, career changes). Public API, so keep it compatible.
- `src/Quality`: the mod itself. Uses only the library's public API.
- `src/QualityLib.TestTools`: runs commands in a second copy of the game.
- `src/ExampleMod`: a working example. Keep it compiling.
- `template/MyMod`: the starter project for other modders. It only needs QualityLib.dll, not this repository.
- `docs`: the website. Update it in the same change as the code.
- `installer`: the Windows installer, a small .NET Framework program with no other dependencies.
- `tools`: scripts that run the tests, package a release and test the installer.
- `tools/nexus`: the texts of the Nexus Mods page and the script that publishes a release there.

## Build

```
dotnet build src/Quality -c Release -p:Loader="<game folder with BepInEx, started once>"
```

## Test

```
tools\run-tests.ps1 -Game "<second copy of the game>"
```

Builds, starts that copy on a hidden desktop, runs every test and exits with 1 if any failed. Add `-Games 4` to share the tests between four games at once, which takes under two minutes. Add a test for what you change to the file in `src/QualityLib.TestTools` that covers it, such as `SkipPromptTests.cs` or `MailTests.cs`, and break the code once to see it fail. A new test file has to be registered in `Plugin.cs` there.

After changing `tools/run-tests.ps1`, also run `tools\check-run-tests.ps1`. It checks how results are read and needs no game.

## Package

```
tools\package.ps1 -Label beta
tools\test-installer.ps1 -Installer dist\Quality-Installer-<version>-beta.exe
```

The first makes the zip and the installer from what was built. The second tries the installer on made-up game folders and needs no game. Run it after every change to `installer`.

## Nexus

The Nexus Mods page is updated by the workflow in `.github/workflows/nexus.yml`, after the GitHub release is out.

1. With each release, update `tools/nexus/description.txt` and `tools/nexus/changelog.txt`. The first line of the changelog is the version. Each line after the empty one is one entry.
2. Run it without publishing: `gh workflow run nexus.yml -f version=<version>`. Read the plan in the run's summary.
3. Publish only after the owner says yes: the same command with `-f publish=true`. If it fails, run it again. It only does what is missing.
4. Check the page. The gallery pictures and the summary are added by hand.

After changing `tools/nexus`, run `node tools/nexus/test.mjs`. It needs no key and no network.

## Texts

Every text a player sees goes through `T("...")`, see `docs/translations.md`. After changing one, run:

```
dotnet run --project tools/texts -- src/QualityLib src/Quality
```

It updates the files in `translations` and must end with "No mistakes." New texts stay English until someone translates them. Log lines, setting names and saved values stay English.

## Version

The version is in `src/Directory.Build.props`, and nowhere else. `QualityLib.Plugin.Version` is filled in from there when you build. The version badge in `README.md` is the file `docs/assets/readme/version.svg`. Replace it with each release: `curl -o docs/assets/readme/version.svg "https://img.shields.io/badge/version-v<version>--beta-35a55c"`.

The middle number goes up for new features, the last one for fixes and small additions. "-beta" is never part of the version: `-Label` only adds it to the names of the downloads. `docs/stable.md` says what each number promises to other mods. List every new public part of QualityLib there.

## Rules

1. Never test on a real career. Use a second copy of the game with `QualityLib.TestTools`.
2. Never commit user names, home folder paths, computer names, saves, logs, settings files or screenshots. The one exception is pictures in `docs/assets`: the Quality menu, cropped to its own window, and game pages with Quality's panels. Take them in a test career, with no manager or save name in view.
3. Never commit files from the game: DLLs, interop files, assets or class listings.
4. Every automatic answer defaults to "Ask me", and anything else that acts for the player defaults to off. Cheats default to off.
5. Rules only decide. They must not change anything.
6. Say plainly what you could not test.
