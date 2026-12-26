# SurpriseRaven · 惊喜渡鸦

**Version 0.4.7** lets the raven follow your pointer with its eyes. If the raven swallows your final offering in a treasure or elite room, reloading on that floor returns you to the lamp with all ten candles extinguished. The message panel moves below the last visible row of relics.

The previous save update restores stable lamp choices after completed normal/elite combats or a depleted chest. Reloading a Glass Eye or Sea Glass preview returns you to the lamp before pickup, with the same stake and offers. Shops, events, rest sites, bosses, remaining room rewards and unmatched saves use the native room checkpoint.

The previous audio update restores the lamp after a reload and includes louder candle effects and an offline audio review.

[简体中文](README.md)

SurpriseRaven adds a relic exchange to *Slay the Spire 2*. When you obtain a qualifying relic, a raven offers you a chance to gamble a relic you already own. It might bring back a better one, or swallow your offering.

**Development build 0.4.9-beta4** uses the [full RitsuLib 0.6.27 Workshop package](https://steamcommunity.com/sharedfiles/filedetails/?id=3747602295). One ZIP supports stable 0.111.1 and public-beta 0.115.0. Gameplay and visuals match the original beta3 release. All players should use the same beta4 build. [Compatibility and test coverage](docs/plans/v0.4.9-beta4-ritsulib.md)

**0.4.8** uses RitsuLib 0.6.16. The same DLL passed offline API and patch checks and isolated headless tests on stable 0.111.1 and public-beta 0.114.0. Manual GUI validation is pending.

**0.4.9-beta2** lets the raven fade out with its offering and fade back in with the reward at its full handoff size. Its marching legs bend at the joints. Broad pads and short, hooked toes grip the rail, then open into a flat sole at the top of each kick. After two higher hops it raises its head, opens its beak wide and pauses before closing it. Solo and shared visits use the same movements. Run `tools/preview-raven.ps1` to replay them against the starfield as it appeared in the earlier lamp scene. [Stage and animation checks](docs/plans/raven-beta2-feet-and-reference-sky.md)

**The 0.4.9 development build adds shared multiplayer visits.** The first player to start a drag can offer one of their own relics. They can take the reward or pass it to their teammates. If multiple teammates want it, the chest uses rock-paper-scissors to decide. A bonus draft awards one relic, and the contributor keeps their original. A disconnected contributor has 30 seconds to reconnect before teammates can roll.

The party gathers around the lamp in campfire seating order. Each character holds a pose from the current act. Acquired pets idle at their owner's feet and appear or leave when the corresponding relic changes hands.

**Published download for 0.4.8**　[Player ZIP](https://github.com/Clay666666/SurpriseRaven/releases/download/v0.4.8/SurpriseRaven-0.4.8.zip) · [Release notes and checksum](https://github.com/Clay666666/SurpriseRaven/releases/tag/v0.4.8)

## Installing or upgrading to 0.4.8

1. Use the Windows Steam edition of *Slay the Spire 2*, **stable 0.111.1 or public-beta 0.114.0**. Both versions use the same player ZIP. Subscribe to the full **RitsuLib 0.6.16** Workshop package, let Steam finish downloading it, and enable it. [RitsuLib on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3747602295)
2. Close the game. In your Steam library, right-click the game and choose **Manage → Browse local files**. If you previously installed the Raven Lamp development build, move its `mods/Sts2ModScaffold/` folder out of `mods` before installing this version. You can keep the old folder as a backup. Ongoing single-player runs use the same saved Raven progress.
3. Extract the `mods` folder from the player ZIP into the game's installation directory and merge the folders. Check the layout below. GitHub's separate **Source code** archives are for developers.
4. Start the game through Steam with mods enabled. Check that both RitsuLib and SurpriseRaven are enabled, then start or continue a single-player run. The in-game Raven interface is in Simplified Chinese.

```text
Slay the Spire 2/
└── mods/
    └── SurpriseRaven/
        ├── SurpriseRaven.dll
        ├── SurpriseRaven.json
        └── SurpriseRaven.pck
```

## Playing the Raven Lamp

- **Earn a visit.** Obtain an Uncommon, Rare, Ancient, or Shop relic. Once the game finishes the pickup and any choices, the lamp opens automatically. Each qualifying relic gives you one opportunity in that room. A direct Ancient gift from Neow, reloading a save, and rewards granted by the raven do not grant visits. In the 0.4.9 development build, a qualifying pickup by any teammate grants the party a visit.
- **Make an offering.** Drag a relic with a teal glow from the game's top relic bar onto the ring beneath the lamp, then release it. You can offer a relic you owned before the visit. Wax relics, starting relics and their upgrades, relics from Neow's gift pool, Event relics, registered quest relics, and 32 Ancients with immediate pickup benefits are ineligible. [Excluded Ancients by name and model ID](docs/plans/raven-ui-ancient-stakes.md#禁投名单核对)
- **Read the candles.** A visit starts with **0–5** lit gameplay candles. The four decorative candles do not affect the odds. Each round your offering survives has a chance to light one more, up to **6**. You can keep playing at six lights. Odds depend on the offering's rarity and the number of lit candles. Extra light can also increase the chance of losing the relic. [Packaged odds](src/Config/gameplay-odds.json)
- **Collect before leaving.** The raven can upgrade, trade, downgrade, or swallow your offering. Only Rare and Ancient offerings can trigger a choice of three bonus relics. Ancients cannot be swallowed. Once rewards land, click a relic, hover over it and press F, or focus it and press Confirm. On a bonus round, reclaim your original relic and pick one bonus reward separately. Escape or the back button leaves unclaimed relics behind.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| The ZIP contains source code with no DLL or PCK | Extract SurpriseRaven-0.4.8.zip from the release assets. |
| SurpriseRaven is missing from the mod list | Look for `mods/SurpriseRaven/SurpriseRaven.json`. The DLL and PCK belong beside it. Move the folder up if extraction added another `mods` folder or ZIP-name folder. |
| Missing dependency or startup error | Check the game version and that the full RitsuLib 0.6.16 Workshop package is installed and enabled. Its manifest ID is `STS2-RitsuLib`. On upgrades, check that the old development folder was moved out. |
| The lamp didn't open | Check the relic tier and finish combat, chest distribution and any pending reward choices. Shared visits require everyone to use the same 0.4.9 build. For diagnostics, search for `Hooks active` and `[Raven]` in `logs/mod_log.txt` under the game's user data directory. The engine log is `logs/godot.log` in the same location. |

## Development and credits

Edit the [repository odds table](src/Config/gameplay-odds.json) and run `.\tools\build-mod.ps1 -BuildOnly` to update the Workshop build. The build validates the JSON and embeds it in the DLL. After verification, use the complete mod payload listed in `artifacts/last-build.json`. [Field reference (Chinese)](README.md#调整工坊发布概率)

Building the mod requires a local 0.111.0 game installation and media inputs. The player ZIP only needs the supported game and Workshop dependency described above. The source retains the scaffold's MIT license. Third-party media is distributed inside the PCK as confirmed by the project maintainer. [Source build guide (Chinese)](docs/source-handoff.md) · [Code license](LICENSE) · [Media and third-party notices](THIRD_PARTY_NOTICES.md)
