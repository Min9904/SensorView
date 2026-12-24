# Sensor View addons ("mod mods")

Each folder is its own mod: support for one other mod, moved out of Sensor View 2026-11-09 so Sensor View itself never addresses
another mod (except the built-in Guided Shells and Metric Units support). They use Sensor View's extension API 8 only.

| Mod | For | What it gives Sensor View |
| --- | --- | --- |
| ExtendedGuidance | Euromod Anchorchain Expansion Pack (ExtendedGuidance) | guidance states + colours, tracking / fading cones, end-marker loss causes, Notching, seeker sweep, EG's dish, datalink-only radars, EG's radar-warning rule, chaff model, Problems lines |
| Satellite | Euromod SATCOM, satellite stand-ins (guiding systems > 50 nm up) | "SATCOM" / "satellite link" labels, a dish as their symbol (API 11), no target beam, datalink line; since 1.1 (API 14) flying decoys, laser rounds, empty Trident buses and the launch control of the Euromod packs (Pack.cs, by reflection) |
| AegisTimeShare | our Aegis Time Share mod | dish beams only to the dish's current target, at once |
| Map | everyone | a tactical map in Sensor View's look that turns and tilts (Ctrl + ]), and the same map in place of the game's own chart (SV button); API 9. Installs on its own as `SensorViewMap/`, not with the others (see Map/README.md) |

Build: `cd SupportingMods/<Name>/src && dotnet build` (needs SensorView/build/SensorView.dll) -> `<Name>/build/`.
Install: copy build/ to `Sea Power_Data/StreamingAssets/SensorViewSupportingMods/SensorView-<Name>/` (Satellite installs as `SensorView-Euromod`), tick it in the mod list after Sensor View. The colour-blind palette addon (`SensorView-ColourBlind`) is built from `examples/ColourBlindPalette`.
