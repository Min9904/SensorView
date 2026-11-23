# Sensor View

A [Sea Power](https://store.steampowered.com/app/1286220/) mod: a button (and a key, `]` by default) that switches the 3D view between the normal picture and a sensor view - dark sea grid, glowing unit models, sensor beams and seeker cones, datalinks, wakes and trails, and what the game will make each weapon do next (missile routes, torpedo search patterns, impact points, fuze depths, jamming), plus why each weapon ended. A side panel filters what is shown; by default you see only what your side tracks.

**Steam Workshop:** [Sensor View](https://steamcommunity.com/sharedfiles/filedetails/?id=3822119548) · **Requires:** [AnchorChain](https://steamcommunity.com/sharedfiles/filedetails/?id=3380210757) · **Game:** Sea Power 0.9.1

- Settings: `BepInEx/config/local.sensorview.cfg` and `local.sensorview.colors.cfg`
- What the mod does, feature by feature: [FEATURES.md](FEATURES.md)
- Changes: [CHANGELOG.md](CHANGELOG.md)
- Supporting mods (Extended Guidance, Euromod, Aegis Time Share, colour-blind palette): [SupportingMods/](SupportingMods/)
- Writing an addon: [EXTENSIONS.md](EXTENSIONS.md), samples in [examples/](examples/)

## Build

`dotnet build src/SensorView.csproj -c Release` with the game installed (the project references the game's and BepInEx's dlls). The optional shader bundle is built from `shaders/unity` (see [shaders/README.md](shaders/README.md)).

## License

MIT, see [LICENSE](LICENSE). Third-party parts: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
