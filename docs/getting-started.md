---
title: Your first mod
nav_order: 3
---

# Your first mod

## What you need

- The game with a mod loader: [EM26 ModKit](https://www.nexusmods.com/esportsmanager2026/mods/66) 2.3.0, or [BepInEx 6](https://builds.bepinex.dev/projects/bepinex_be) for Unity IL2CPP, Windows x64. Build 794 is tested. One DLL works on both.
- The game started once with BepInEx, which creates `BepInEx/interop`. Your code compiles against those files.
- The .NET 8 SDK.
- `QualityLib.dll` in `BepInEx/plugins/QualityLib`.

## Start from the example

[`src/ExampleMod`](https://github.com/EskimoDev/Quality/tree/main/src/ExampleMod) is a small working mod. Clone the repository and build it:

```
dotnet build src/ExampleMod -c Release -p:Loader="<game folder>"
```

Copy `ExampleMod.dll` from `src/ExampleMod/bin/Release/net6.0` into `BepInEx/plugins/ExampleMod`, start the game, and open Settings, then Quality.

## The basics

```csharp
[BepInPlugin("you.yourmod", "Your mod", "1.0.0")]
[BepInDependency(QualityLib.Plugin.Id)]
public class Plugin : BasePlugin
{
    public override void Load() { /* register everything here */ }
}
```

- Use your own plugin id wherever QualityLib asks for a mod id. It appears in the log next to everything your mod does.
- Game types such as `DataTeam` and `DialogSubject` come from `EsportsManager.dll` in the interop folder, with no namespace.
- Errors in your rules and menu actions are caught and logged to `BepInEx/LogOutput.log` with your mod's name or id.

Test in a [second copy of the game](test-tools), not the one you play.
