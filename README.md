<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/wordmark-white.png">
  <img src="docs/assets/wordmark-dark.png" alt="Quality" width="360">
</picture>

# Quality 0.5.0

Stops routine prompts interrupting Continue and skip-day in Esports Manager 2026, and adds an options menu other mods can share. Built against v1.1.4.8.

**Install:** there is no packaged download yet, so [build it](#build) first. Quality needs [BepInEx 6](https://builds.bepinex.dev/projects/bepinex_be) for Unity IL2CPP (Windows x64). Build 794 is tested. Older builds may not support this game's Unity version. The first start with BepInEx is slower and needs internet once.

**Options:** Settings, "Quality". Everything starts on "Ask me", which keeps the game's normal prompt. The mod acts only when you press Continue or skip, so you can still answer a waiting prompt yourself first.

- **Skip day:** automatic answers for money, travel, scouts, staff, benched players and legal cases.
- **Tournaments:** accept or decline invitations by tier, separately for the main team and the academy.
- **Cheats:** match results, transfers, money, skills, scouting, longer skips and more. Off until you turn them on.

**Docs:** [eskimodev.github.io/Quality](https://eskimodev.github.io/Quality/) covers every option, and how to use QualityLib in your own mod. Coding agents should read [AGENTS.md](AGENTS.md).

**Uninstall:** delete the `Quality` and `QualityLib` folders from `BepInEx/plugins`. Automatic answers store nothing in saves, but changes made with cheats stay in your career.

## Build

You need the .NET 8 SDK, and the game with BepInEx installed and started once, so that `BepInEx/interop` exists.

```
dotnet build src/Quality -c Release -p:Loader="<game folder>"
```

Copy `Quality.dll` and `QualityLib.dll` from their `bin/Release/net6.0` folders into `BepInEx/plugins/Quality` and `BepInEx/plugins/QualityLib`.

Licensed under [MIT](LICENSE), so you can use it in your own mods as long as you keep the copyright notice. This is an unofficial fan project, not affiliated with the game's developer. No game files are included.
