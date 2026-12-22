# Quality 0.3.0

Stops routine prompts interrupting Continue and skip-day in Esports Manager 2026, and adds an options menu other mods can share. Built against v1.1.4.8.

**Install:** there is no packaged download yet, so [build it](#build) first. Quality needs [BepInEx 6](https://builds.bepinex.dev/projects/bepinex_be) for Unity IL2CPP (Windows x64). Build 794 is tested. Older builds may not support this game's Unity version. The first start with BepInEx is slower and needs internet once.

**Options:** Settings, "Quality". Everything starts on "Ask me", which keeps the game's normal prompt. The mod acts only when you press Continue or skip, so you can still answer a waiting prompt yourself first.

## Skip day

| Option | Choices |
|---|---|
| Unallocated funds | Transfers, Wages, Marketing, Operating |
| Income and sponsor emails | Confirm |
| Sponsor goal rewards | Claim |
| Legal cases | Pay the fine (half the claim), Go to court |
| Business-class flights | Decline, Accept |
| Five-star hotels | Decline, Accept |
| Promotional events (promo weeks, photoshoots, streams, social media) | Decline, Accept (players miss training while away) |
| Scout player tips | Decline, Accept (opens the offer window, so the skip stops there) |
| Staff requests (training, sponsors, transfer budget, equipment) | Decline, Accept (a promise you still have to keep) |
| Benched players asking for playing time | Be patient, Promise to play |

Declining a scout or travel offer has the game's usual morale effect, and declined travel is still booked at the standard price. If a budget cannot cover a fine or upgrade, the normal prompt appears.

## Tournaments

The main team and the academy each have a choice of Ask me, Decline or Accept for Majors and tiers 1 to 4.

- Better tiers come first. A team that is only signed up for a tournament switches if a better tier it accepts opens.
- "Wait for a better tier" declines a tournament if a better accepted tier opens within that many days and the two would clash. It starts at 14 days.
- If both teams are invited to the same tournament, the main team gets it.
- An invitation to an accepted tier is declined if the team is already playing or something better is taken.

**Still stops the skip:** players asking for raises or transfers, holiday and injury chats, transfer and contract offers, match days, and the game's own 7-day limit.

**For mod authors:** see [MODDING.md](MODDING.md).

**Uninstall:** delete the `Quality` and `QualityLib` folders from `BepInEx/plugins`. Nothing is stored in saves.

## Build

You need the .NET 8 SDK, and the game with BepInEx installed and started once, so that `BepInEx/interop` exists.

```
dotnet build src/Quality -c Release -p:Loader="<game folder>"
```

Copy `Quality.dll` and `QualityLib.dll` from their `bin/Release/net6.0` folders into `BepInEx/plugins/Quality` and `BepInEx/plugins/QualityLib`.

This is an unofficial fan project, not affiliated with the game's developer. No game files are included.
