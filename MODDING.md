# QualityLib for mod authors

A library for Esports Manager 2026 mods, included with Quality. Built against game v1.1.4.8.

## Set up

Reference `BepInEx/plugins/QualityLib/QualityLib.dll` and declare the dependency:

```csharp
[BepInPlugin("you.yourmod", "Your mod", "1.0.0")]
[BepInDependency(QualityLib.Plugin.Id)]
public class YourMod : BasePlugin
```

Call everything below from your plugin's `Load`. Players need Quality, or just the QualityLib folder, installed.

## Options menu

Players open it from Settings, "Quality". Your page appears in the list on the left.

```csharp
ModMenu.Page(Id, "Your mod")
    .Note("What this mod does.")
    .Header("Matches")
    .EnumChoice("Speed", speed)                        // ConfigEntry of any enum
    .Choice("Map", map)                                // ConfigEntry with an AcceptableValueList
    .Toggle("Show scores", showScores, "Help text.")   // ConfigEntry<bool>
    .Slider("Volume", volume, 0, 100, v => $"{v}%")    // ConfigEntry<int> or <float>
    .Text("Nickname", nickname)                        // ConfigEntry<string>
    .Button("Cache", "Clear", ClearCache)
    .OnChanged(Apply);
```

Values are saved to your own BepInEx config file, never to a save. Long pages and lists scroll by themselves.

## Prompts that stop the day

Your rule is asked what to do with each waiting prompt. Answers are applied when the player presses Continue or skip, and those buttons stay usable while every waiting prompt has an answer. Rules are asked often, so they must only decide, never change anything. The first mod to give an answer decides.

```csharp
Chats.Register(Id, q => q.Subject == DialogSubject.vacation ? ChatReply.Yes : ChatReply.Leave);
Invitations.Register(Id, i => i.ForAcademy ? InviteReply.Decline : InviteReply.Leave);
Emails.Register(Id, e => e.Content.TryCast<LawsuitEmailContent>() != null ? EmailReply.Confirm : EmailReply.Leave);
Money.RegisterAllocation(Id, () => BudgetType.TRANSFER);
SponsorGoals.Register(Id, () => true);
```

`EmailReply.Confirm` and `Cancel` press the email's own buttons, so try them by hand first to see what they do.

## Before each day

```csharp
DayAdvance.Before(Id, day => { if (SquadIsTired()) day.Stop(); });
```

Runs once per day, after every prompt is settled. `Stop` keeps the game on the current day and ends a skip. Call `DayAdvance.Refresh()` if something your rules depend on changes outside the options menu.

## Helpers

- `Money.Unallocated`, `Money.Allocate(budget)`, `Money.CanAfford(cost, amount)`
- `SponsorGoals.ClaimAll()`
- `Invitations.Pending`, `Scheduled`, `WouldInvite(tournament, team)`, `SignedUpFor(team)`
- `list.Snapshot()` copies a game list so you can loop over it safely

## Test tools

`QualityLib.TestTools` is a separate plugin for a **second copy** of the game. Build it with `dotnet build src/QualityLib.TestTools`. It keeps that copy's saves in its own `TestSaves` folder and turns off the game's cloud sync there, so it cannot touch real careers.

Write commands to `BepInEx/test-commands.txt` and read the results in `BepInEx/LogOutput.log`. Start with `help`. It works while the game is minimised. Add your own with `TestCommands.Register("name", "help", words => ...)`.
