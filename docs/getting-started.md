---
title: Your first mod
nav_order: 3
---

# Your first mod

## What you need

- The game with [EM26 ModKit](https://www.nexusmods.com/esportsmanager2026/mods/66) 2.3.0, a mod loader based on BepInEx 6.
- The game started once with ModKit, which creates `BepInEx/interop`. Your code compiles against those files.
- The .NET 8 SDK.
- `QualityLib.dll` in `BepInEx/plugins/QualityLib`. Every [Quality download](https://github.com/EskimoDev/Quality/releases) has it, with the XML file that gives your editor the descriptions.

## Start from the template

[`template/MyMod`](https://github.com/EskimoDev/Quality/tree/main/template/MyMod) is an empty mod with a page of options, a saved counter and a message on screen. Copy the folder, set `Game` in `MyMod.csproj` to your game folder, and run:

```
dotnet build
```

That also copies the mod into the game. Start it, then open Settings and Quality.

The template includes a test of which matches count as wins. After [setting up a second copy](test-tools#set-up), run this from the Quality repository with the path to your mod:

```
tools\run-tests.ps1 -Game "D:\EM26 test" -Mods "D:\My mod" -Commands "test my mod"
```

The script turns on [the tests](test-tools#tests-for-your-own-mod) for that build. An ordinary `dotnet build` leaves them out and needs only QualityLib and the game with its loader.

## Or look at the example

[`src/ExampleMod`](https://github.com/EskimoDev/Quality/tree/main/src/ExampleMod) is a small working mod. Clone the repository and build it:

```
dotnet build src/ExampleMod -c Release -p:Loader="<game folder>"
```

Copy `ExampleMod.dll` from `src/ExampleMod/bin/Release/net6.0` into `BepInEx/plugins/ExampleMod`, start the game, and open Settings, then Quality. In a career it also adds a Player finder page, made of [the game's own parts](native).

## The basics

```csharp
[BepInPlugin("you.yourmod", "Your mod", "1.0.0")]
[BepInDependency(QualityLib.Plugin.Id, QualityLib.Plugin.ThisOrNewer)]
public class Plugin : BasePlugin
{
    public override void Load() { /* register everything here */ }
}
```

- `ThisOrNewer` asks for the QualityLib you build with, or a newer one. If a player has an older one, the loader leaves your mod out and says why in the log. If your mod also works with an older version, write that one yourself, such as `">=0.14.5"`, the first public version. A plain `"0.15.0"` accepts only that one. Leave out "-beta", which is only in the [names of the downloads](stable#the-promise).
- Use your own plugin id wherever QualityLib asks for a mod id. It appears in the log next to everything your mod does.
- Game types such as `DataTeam` and `DialogSubject` come from `EsportsManager.dll` in the interop folder, with no namespace.
- The game's lists can change while you loop over them. Loop over a copy: `foreach (var email in DataEmails.Emails.Snapshot())`.
- The game has a date type of its own. `new DateTime(GlobalValues.CurrentDate.Ticks)` turns it into an ordinary one, which QualityLib's functions take.
- Errors in your code are caught and logged to `BepInEx/LogOutput.log`, so they don't reach the game. Rules are logged under your mod's id, events under the name of your class, and menu rows under their label.

Test in a [second copy of the game](test-tools), not the one you play.

## What next

- [Which part do I need?](elements) goes from what you want to show to an example.
- [Prompts and days](prompts) and [Events and saved data](events) are for what your mod does by itself.
- [What stays stable](stable) says which parts can still change.
