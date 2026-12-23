# Sensor View — full feature list (for debugging)

**Every change must also go into `CHANGELOG.md` (same session).** State as of 2026-10-22 (rounds up to 40 plus the 2026-10-22 batch). Every feature the mod has, including the ones with no setting. Each line:
what it does — **setting** (`SensorView.cfg`; `—` = always on) — `code` (`SensorView/src/`).
Colours: `SensorViewColors.cfg` (re-read at every mission start, Runner.Style). Deep notes with game-code references:
`ANCHORCHAIN_MODDING_NOTES.txt`, section 93, rounds 2–33.

---

## 0. Debugging basics


**Units (user 2026-11-03: "here we always work with ingame units"):** everything shown - menu rows, labels, previews, end markers,
help text - uses the game's own units: feet (altitude, height, depth), nautical miles (range, distance), knots (speed), degrees.
Metres and Unity units (1 unit = 67.2 m) are internal only and converted for display (MenuItem.Scale).

- **Installed files:** `Sea Power_Data/StreamingAssets/SensorView/` (`SensorView.dll`, `SensorView.cfg`, `SensorViewColors.cfg`).
- **Load order:** the local mod (Mods list entry `SensorView`) must be listed **above** the Workshop copy (3822119548, unticked).
  Both use plugin id `local.sensorview`; the first one listed wins, and the log then warns "duplicate plugin".
- **Loaded check:** `BepInEx/LogOutput.log` → `Sensor View 0.1.0 loaded. Config: ...StreamingAssets\SensorView\SensorView.cfg`.
- **Camera takeover check:** `Camera swapped: mask ... effects switched off: ...` each time the view takes a camera.
- **Errors:** each drawing step is wrapped; its first exception is logged once as `[SensorView] <key>: ...`. Keys:
  `precull`, `restore`, `beams`, `vds`, `decoy-cable`, `plans`, `grid`, `terrain-copy`, `noise`, `seabed`,
  `fresh-sensors`, `esm-signal`, `watts`, plus others named after their feature.
- **Build:** `<scratchpad>/dotnet/dotnet build SensorView/src/SensorView.csproj -c Release --no-incremental` → `SensorView/build/SensorView.dll`.
  Install by copying it over the installed dll **with the game closed**.

---

## 1. The view itself

- Master switch — **[General] Enabled** — Plugin.cs (`Active` = enabled and ticked in the Mods menu).
- Toggle with `]` — **[General] ToggleKey** — Runner.Toggle.
- Toggle with `]`; Shift + `]` opens / closes the options menu — **[General] ToggleKey** — Runner.Toggle, OptionsMenu.Toggle.
- Salvo symbols (2026-12-22, to-do 130): nearby missiles of one displayed type, side and course as one symbol with a count, per view
  (main / top view) — **[Display] GroupSalvos, SalvoRadiusPixels** — SalvoGroups.cs.
- **Layers** of the view in the world (2026-12-23; options menu, Tactical view, first block): terrain, sea grid, 3D models, symbols, labels, trails, beams (with jamming), seeker cones, guidance lines,
  weapon effects, decoys, underwater gear. Terrain, models and grid alone = a plain 3D map — **[Menu] Symbols, WeaponEffects, UnderwaterGear**, the others by their existing settings — Layers.cs,
  asked in Features.Ours; a camera view has its own list (SensorViewCameraView.Layers).
- Map: an addon since 2026-12-22 (SupportingMods/Map/README.md), on the camera views of API 9 / 10 — Views.cs. Since 2026-12-23 in as many of the game's own tactical displays as wanted, with its settings
  in their menu; painted ground (SensorViewGround.Paint, TerrainBake.cs), symbols of the game map's size (SceneStrokes.cs), its own label style and the flat map's texts. In 3D: waypoints and courses at
  their height or depth, the attack preview along the weapon's flight, models at true scale, every label always, at its symbol's right (LabelField.cs; the main view with [Display] EveryLabel).
- Overlapping symbols of one formation as one with their number, on the map (2026-12-23; the game's Auto Label Placement) — **the map's "Merge overlapping symbols"** — SymbolStacks.cs.
- CPU model style: matte, sun fixed in the world, silhouette line (2026-12-23) — **[Models] ShadeLightFixed, ShadeOutline, Shade...** — ModelShade.cs.
- Towed gear is its wire and the game's model of it, glowing in its colour (2026-12-23) — **[Menu] TowedDecoys, TowedArrays, Vds, DippingSonar, Mad, TowCables** — SceneCables.DrawTow, Models.DrawBodies.
- Crowded trails fade out sooner (2026-12-23) — **[Menu] ShortenCrowdedTrails** — Trails.MakeRoom.
- Halo round seeker cones on / off (2026-12-23) — **[Menu] ConeGlow** — SceneUnits.Frustum (_ofSeeker).
- The chart's (✓), seconds or wait behind a contact's name (2026-12-23) — **[Menu] CrewReaction** — Reaction.cs.
- Terrain as in the game (2026-12-23) — **[Menu] Terrain = Game**, the map's "Terrain colours" — TerrainGame.cs, the map's Cover.cs.
- A key for the next label style (2026-12-23) — **[General] LabelStyleKey** — Runner.Update.
- Contacts with a fix move every frame in Fair and Strict (2026-12-22) — **[Visibility] SteadyContacts** — Runner.Collect.
- Fixed land sites with the game's own ground, fence and building textures (2026-12-22), in every model style (Plastic: 2026-12-23) — **[Models] LandSiteDetail** — Models.SiteList / PictureOf /
  IsGround (what is ground: judged by the part's triangles since 2026-12-23) / LitDepth.
- Land-site ground plates left out while LandSiteDetail is off (2026-12-22, to-do 143) — **[Models] SkipLandGroundPlates** — Models.IsGround.
- Main button, top right (2026-11-02: with a gear beside it, the old switch panel gone; 2026-11-03: plain six-tooth gear, fold
  arrow): button = view on / off, gear = options menu, arrow at the right end folds it all down to the arrow and back; drag the
  button (or the arrow) to move it — **[General] ShowButton, ButtonCollapsed, ButtonOffsetX/Y, PanelOpacity** — Runner.BuildControls,
  ButtonGL, GearGL, ArrowGL, UpdateMouse. Clicks on them never reach the 3D world; they ignore clicks on the game's own UI
  (Runner.GameUiUnderMouse).
- **Options menu since 2026-12-22: the simple menu** (menu editor layout 201): Tactical view, Weapons & gear, Appearance, General, Mods, Developer cut; one row for all types, finer
  settings behind a gear, black tint on what hybrid view rules out — **[Menu]**, **[Seekers]** — OptionsMenu.cs, SettingsCatalog.cs, MenuSettings.cs. Menu places named elsewhere in this
  file (Etc, Ship tab, "?" pictures, syncs, presets) are the older menu's; the settings behind them still exist in the file.
- Options menu (2026-11-02, TODO 57; plan SensorView/PLAN-options-menu.md; tabs regrouped 2026-11-03): a solid IMGUI window on top
  of the game's windows, sized with the screen height x **[General] MenuScale**, draggable (**MenuX / MenuY**), last tab kept
  (**MenuTabName**). **Units** (2026-11-05, Etc / Labels and symbols): Auto (metric with the Metric Units mod) / Imperial / Metric,
  metric speed km/h or m/s - all text in the view and the unit rows of the menu follow (Units.cs). Every setting: switches, sliders with a value box, enum buttons, key capture, colours as hex boxes (clicking the swatch opens a colour wheel picker: hue/saturation wheel, brightness slider; alpha kept) with a
  preview box (applied live). **Menu layout v4 (2026-11-25)**: tabs Surface | Subsurface | Air | Ground; missiles split SAM / SSM
  (aircraft AAM / ASM) by designed target; the weapon-only Etc look settings have one copy per weapon / countermeasure section
  (LookSettings: Cones and beams look heading, trail length, end markers, explosions, jets, munitions solid / carried, cut at the sea,
  countermeasure rows); sub-headings inside heading cards; ships' gear split (Jammers / MAD / Towed arrays / VDS / Towed decoys /
  Cables, colours TowedArray / Vds / TowedCable); ships' models in Etc > Render; **menu syncs** ("Sync settings with" on every heading
  card, "Sync this tab with" on unit tabs, warning dialog, SYNCED labels, automatic Synced / Only in sub-headings, [General]
  MenuSyncs) - OptionsMenuSync. Earlier tabs (2026-11-03): **Surface / Ground** (ships, then their weapons by weapon class (2026-11-24): missiles / guns and CIWS / torpedo-ASW,
  and countermeasures; ground units and their weapons), **Subsurface**, **Air** (same pattern; laser designators and
  sonobuoys under the aircraft's weapons) - each one long page of foldable sections (**[General] MenuFolds**) with All on / All
  off and headings On the launcher / In flight / Effects / Munition models / For every unit -, **General** (view, key, start in
  view, show all units / fair, horizon limit, draw distance, sound, hide unidentified in 3D, fair-mode details, side and weapon
  filters, menu size, button opacity / fold, search across all tabs, presets, reset all), **Etc** (a **Problems** card on top: missing / switched-off mods incl. ExtendedGuidance, features off after a game update, failed patches, extensions off after an error, old-API addons, logged errors - also a "!" on the gear, a banner on every tab and a note at mission start; other units, scene, labels,
  cone and model look, times, off-by-default features, colours, debug), **Exceptions** (the SensorViewExceptions.ini files read and
  every entry, read only; "Read the files again"), **Mods** (mod extensions on / off, one switch per registered extension -
  **[Display] ModExtensionsOff** -, mods with their own exceptions / text / layout files, Write the templates). Layout (redesigned
  2026-11-03): a side list (search across every tab, the tabs, the open tab's sections - click to scroll there, a dot = changed,
  reset tab), the page as section bands with a card per heading, or grids of section cards, in two columns; a help line under the
  page with the hovered setting's description. Rows: colour preview + hex box where the setting draws in a colour (cards with
  colour rows keep the column), text, reset arrow when not the default, control on the right (slider on a line under the text);
  clicking a switch's text flips it. Countermeasures per launching unit kind
  (**[Ship|Submarine|Air.Countermeasures]**). Reset per row (when not default), per tab, all (second click within 3 s confirms).
  Presets: StreamingAssets/SensorView/presets/<name>.ini (every menu setting; since 2026-11-05 not the colours - older presets that
  have colour lines still load them). **Colour presets** (2026-11-05, General tab card): presets/colours/<name>.ini, only colours;
  built in: "Sensor View default colours"; addons offer palettes (API 7, OfferColourPreset - the colour-blind palette moved to
  examples/ColourBlindPalette 2026-11-09). The mouse over the menu is the menu's;
  while one of its text boxes has focus the game's InputHandler.typingActive keeps its hotkeys quiet. Changes are saved when done
  (mouse released), not every frame of a slider drag — OptionsMenu, SettingsCatalog.
- Per-unit / per-weapon-group settings (2026-11-02): Labels, Models (+ opacity, glow, from size, front surface only, hide symbol),
  Trails, Beams, Drop lines, Sea bed columns, Search / Tracking cones, Routes, End markers, Weapon data / state, Gun rounds,
  Explosions, Splashes each have a copy per slot = unit kind (Ship / Submarine / Air / Etc; a weapon takes its launcher's) x role
  (the unit, then by weapon class since 2026-11-24: missiles, guns (ships, ground units, aircraft), bombs and rockets (aircraft), torpedoes
  and ASW): [Ship], [Ship.Missiles], [Air.Bombs], [Air.ASW] ... sections of SensorView.cfg; the old shared keys seeded them once
  ([General] PerTypeLayout) and are no longer read; layout 5 (2026-11-24, dev phase) dropped the old [*.AntiAir] / [*.AntiSurface]
  values (new sections start at defaults, file copied to *.before-weapon-classes first). Weapon class (Cats.Of): Torpedo, ASROC, RBU,
  depth charges and sonobuoys = ASW; Bomb / UnguidedRocket = bombs and rockets (from ships / subs a Bomb is a depth charge = ASW, other
  rockets go with the missiles); any other weapon = missiles; gun shells (guided too) and CIWS rounds = guns; a class the kind has no
  section for = its missiles. Beams: a radar's beam on a target = the radar's unit kind + guns when only guns / CIWS use that radar,
  ASW when on a submarine, else missiles; a unit's own jammers / towed cables / MAD = the unit; guidance lines and seeker cones = the
  weapon; CIWS = its unit's guns — Cats, PerCat, Plugin.BindPerType / MigrateLayout.
- Full mode removed (2026-11-02, user: "the menu also means no more full mode"): its parts are switches — Routes of every weapon and
  Guidance lines of every unit (each weapon group: **RoutesForAll, LinksForAll**), Sea bed columns under every sub / torpedo
  (**SeabedColumnsForAll**), **[Submarine] CavitationForAll**, **[Etc] KeepDestroyedUnits**; a Full mode that was on turned
  them all on once. Plugin.Full now means all of them are on (QA log, extension API FullMode).
- Fair mode with the game's Hide Unidentified In 3D on: hidden units (other side, unidentified) - no beams from their radars, links / cones end on their stand-in or not at all if untracked, no cavitation bubbles; untracked anti-air missiles and bare anti-ship models not drawn — — Runner.HideActive, HiddenUnit, Collected; Scene.LinkEnd.
- Unidentified contacts named by track number (Vehicle.Id) — — Runner.UnidentifiedName, TrackText.
- **Exceptions** (2026-10-26): per-thing switches in `SensorViewExceptions.ini` (`[Radar:Top_Dome]` / `[Weapon:<ammo file>]` /
  `[Unit:<unit ini>]`, `key = value`), read at mission start from our folder and every ticked mod folder (FileManager.Directories; first
  listed mod wins, mods over ours), code mods via the public `SensorViewApi.SetException / GetException` (wins over files). Keys: Radar
  `TrackViaMissile` (since 2026-12-21, to-do 129: the green dashed radio-command line from the radar to each missile in its weapon channels, `_associatedWeapons`, no solid beam; default Top_Dome) — installed file
  `SensorViewExceptions.ini` — Exceptions.cs; Scene.TracksItsMissiles, WeaponLinks (with the missile, so fair mode as the illuminator beam).
  `CommandLink` (2026-10-27: a guidance pod / command transmitter draws no beam on the target; on its own for every Mode=RadioCommand
  system on an aircraft, ships unchanged; `= true` / `= false` overrides, set by the mod that owns the system) — Scene.IsCommandLink, TargetBeam.
- **Extensions** (2026-10-27): other mods add logic - `[Rule:name]` sections (Weapon / Unit, When on any field path incl. mods'
  per-missile tables - a value that does not exist makes the condition false, 2026-12-15 - Label with {path}, Draw ring / cone /
  line / dashed, Color, Opacity, FairMode) and code extensions
  (`SensorViewApi.RegisterExtension`, ISensorViewExtension Label + Draw) — **[Display] ModExtensions** / Mods tab — Extensions.cs,
  Rules.cs; guide SensorView/EXTENSIONS.md. Labels (2026-11-03): mods can change them, not only add - every line has a kind
  (name, speed, altitude, noise ...); code: Set / Remove / Insert / Rename / Replace / Hide / SetColor / ColorAll on
  SensorViewLabel; rules: Rename, Hide, Replace.<kind>, Color.<kind>, LabelColor, Position. Runs on every label (also with one stat
  per line off, failed weapons, decoys / buoys / mines).
  Modules (API 2, 2026-11-04): `SensorViewModule` bricks (`SensorViewApi.RegisterModule`) with their own settings rows in the
  Mods tab (SensorViewExtensions.cfg, [ext.<id>]), a per-frame Frame call, screen drawing (pixels, corner panels), events (mission
  start / end, contact appeared / lost, weapon ended + reason) and `SensorViewInfo` (what is shown and where, targets, weapons at a
  unit, time to impact, EG state, notching, illumination, colours; fair-mode safe, cached per frame); time per frame per module
  in the Mods tab and the Perf line; `ApiVersion` / `Has` / `MinApi`. Examples: examples/ThreatPanel, examples/CosmeticSearch (look-only filter, 2026-11-11). Design: DESIGN-extensions-v2.md.
  API 3 (2026-11-04): modules take over any of 24 built-in features (`Replaces`; ours off, its rows greyed "handled by"; Mods tab
  chooser, [Display] FeatureOwners), put rows into built-in tabs (`InTab`) and offer presets the user saves (`OfferPreset`).
  API 4 (2026-11-04): truth providers (IsLighting, Illuminator, SeekerTracking, GuidanceState, DatalinkOnly; Truth.cs, cached per
  frame, game / ExtendedGuidance rules as the fallback) and cosmetic display filters on beams, cones and links (FilterShape).
  API 5 (2026-11-04): cone and beam cross-sections (`CrossSection`, Rectangle = flat-ended pyramid), `[Guidance:name]` sections
  for new guidance types without code, module "?" previews, and two-colour lines / triangles / horizon fade on the canvas.
- **Label styles** (2026-12-23): short labels in words (Labels), symbols with units (Symbols) or without (SymbolsOnly), 2 / 3 / 4 rows, speed / relative speed / both; Classic = the layouts
  below, the default (**[Menu] LabelStyle, LabelRows, LabelSpeed**) - LabelStyle.cs, LabelSymbols.cs; design and symbols: tools/LabelViewer.
- **Label layouts and text table** (2026-11-03): every label is drawn from a layout (rows of {field} values; Layout.cs, defaults in
  Layouts.Defaults) that SensorViewLayout.ini in our folder or any mod can replace per label type or per unit / weapon file, with
  colours, offset and row spacing; every word (labels, end markers, notes, button, the whole options menu) has a key a
  SensorViewText.ini can replace, plus [Replace] find / replace and [Options] TitleCase — Text.cs, Texts.cs, Layout.cs; templates
  from the Mods tab; API SetText / AddTextReplace / SetLayout / RegisterField; guide EXTENSIONS.md.
- Start missions in the sensor view — **[General] StartInSensorView**.
- **Hybrid view** (2026-11-04, to-do 82): the game's own 3D picture stays (camera, models, terrain, water, effects untouched) and
  Sensor View draws only its overlay on top (beams, cones, links, routes, symbols, labels, rings, end markers, rounds, explosions) —
  **[General] HybridView** (menu General / View, "Keep the game's 3D picture") — Runner.OnPreCull, DrawWorld. Since 2026-11-10
  (to-do 104) hybrid is a preset: presets/Hybrid.ini and presets/Sensor view.ini; three settings add Sensor View's own world
  layers over the game's picture — **[General] HybridTerrain, HybridGrid, HybridModels** (game-lighting model shading not in hybrid).
- **Preset key** (2026-11-10, to-do 73): each press loads the next preset (name order, or the comma list **[General] PresetCycle**),
  a note "Preset: <name>" under the main button for 3 s — **[General] PresetKey** (default none) — OptionsMenu.CyclePreset, Runner.Flash.
- Camera takeover: solid background colour, the game's scene culled (culling mask 0), post effects switched off (flare layer,
  underwater effect, ambient occlusion, colour grading, fog, sun shafts, SSMS, fullscreen shaders), all restored on exit — bloom
  can be kept — **[Models] GlowBloom** — Runner.OnPreCull, Apply, Restore.
- **Raw game-effects overlay** (2026-11-05, to-do 35, testing only): the game's own effects (tracers, smoke, splashes, explosions, fires, missile exhaust) draw in the sensor view by letting their render layers through the camera culling mask; Sensor View's own drawings stay. Layers are collected from active particle / trail / line renderers every 2 s and unit-mesh layers are excluded — **[Display] GameEffectsOverlay** (menu General / Debug "Game's own effects (raw, testing)", default off) — Runner.GameEffectLayers, GameEffectsChanged, OnPreCull.
- Camera far plane pushed out past the farthest contact while the view is on (else the game's own), restored on exit (2026-10-24) — — Runner.FarPlaneFor, OnPreCull, Restore.
- Waits for the terrain's first load so the normal view does not flash through — — Runner.OnPreCull.
- Everything is drawn with GL in `Camera.onPostRender`, so the game's own windows and panels stay on top — — Runner.OnPostRender,
  DrawWorld; TextGL (its own text renderer with the built-in font, no OnGUI).
- Draw order: terrain (depth-tested) → sea grid (depth-tested, so land hides it) → depth cleared → models → lines,
  symbols, labels — — Runner.DrawWorld.

## 2. What is shown (visibility)

- **Fair mode** (`PlayerTracks`): only own units and what your side's plotting table holds; **Everything**: every object —
  **[Visibility] Mode** (installed: `Everything`) — Runner.Collect.
- **Map positions** (2026-12-17, Fair and Strict): other sides' tracks at the map's position only (solid with a precise fix, else
  dashed), on the sea or at a fixed 5,000 ft in the air (no height on their labels) — Runner.MapPlace, MapAirFeet. Strict: estimated
  tracks (bearing / ESM only, contact ellipse) get a thin yellow ring round the dashed symbol; lost tracks are not drawn —
  Looks.UncertainRing, Contact.Ring. Test mission 24. Spectated identified track: model at its true position (symbol stays on
  the map spot); Strict with the camera on an outsider: own / allied units, wakes, rounds, range rings hidden — Runner.HideOurs.
  Precise symbols follow course and speed between updates and ease toward a new spot over one real second. When the game
  moves the world origin, an unchanged geographic fix keeps its glide and trail aligned. Lost map contacts stay anchored
  while fading, including buoys, mines and parachutists. A foreign buoy’s cable hangs under its plotted position.
  The ten-second precision and range holds expire independently. An unavailable sensor reading cannot start a new hold.
  Strict shows only allied models (Bare) and keeps the semi-active missile’s receive cone while hiding its target’s
  illuminator beam. See Runner.SmoothMap, Runner.FreshSensors and Scene.SarhTargets.
- **Strict fair** (`Strict`, 2026-12-17, to-do 120): no more than the game's map / 3D view show. Own units everything; identified
  allies and neutrals the fair rules; every other contact only its map symbol (dashed while estimated) and name label at the map's position
  (no model, vector, beams, trails, end X ...); own beams / cones / lasers / jammers end on that label; own labels and end marks without truth-only values
  (time to impact, decoyed, jammed, why it missed). Menu: General > View "Mode" (Cheat / Fair / Strict fair); choosing Strict turns the game's Hide Unidentified In 3D on,
  leaving it puts that option back (**[Visibility] StrictReturn** = on / off before Strict); the option never forces the mode — Runner.StrictOutsider, FollowHideOption, Contact.LabelOnly;
  LabelFields.StrictHidden; Scene.LinkEnd.
- Fair and Strict: beams, seeker and receive cones, jammer and salvo lines start and end where a contact is drawn (its symbol at the map's 5,000 ft; the model of a followed one at its
  real place), never at a height the map does not show (2026-12-22) — Scene.LinkEnd, DrawnOff. Another side's torpedo shows no plan (aim point, seeker enable, search pattern) — Scene.Draw.
- Horizon limit (a switch of "Show all units, enemy", listed only while that is on and reset to on when it is turned off; never in fair mode): a contact must be inside the camera's horizon plus its own (3 nm floor); no limit while the camera is under
  water; since 2026-10-26 only with Show all units on (fair mode draws your side's tracks wherever they are) — **[Visibility] HorizonLimit**
  — Plugin.Horizon, Runner.WithinHorizon, HorizonMeters.
- Options menu drawn in the game's own UI look (2026-11-02: colours, check boxes, sliders, buttons from the game's NoesisGUI theme; 2026-11-03 cards, side list, help line) — OptionsMenu.Styles.
- "?" on settings that need explaining (2026-11-10; redone 2026-11-11 with the game's own models, assembled as the game builds a unit, in side colours, close camera, cases in turn, no text in the picture): a live 3D picture per setting since 2026-11-11 morning (the scene of the row's group, framed on and drawing only what the clicked row changes - Scene.DemoFocus; beside it only that row, the rows sharing its picture and its master switch; picture at least 340 high on a scrolling page) (ScenePreviewDemos.cs, 19 scenes; Labels and Routes rows keep text help); no "?" where there is no picture. Presets and colour presets: quick pickers in the side list on every tab (full cards on General); self-explanatory rows have none — SettingsCatalog.Obvious, MenuItem.NeedsHelp, OptionsMenu.HelpBoxH.
- CIWS beams only from a mount whose firing arc holds the target (2026-11-09, Scene.InCiwsArc); ARM cones keep the last emitter
  (Scene.ArmEmitter); CIWS ricochets drawn (Rounds.DrawSystem); unknown guidance on its own label line ({unknownguidance}).
- Model shading (2026-11-09, to-do 58 option 2): light from the camera's side, soft falloff, surface glow, rim light, contrast /
  saturation, per vertex on the CPU (on worker threads since 2026-11-10, off the game's thread), reshaded only on change — **[Models] Shading + Shade*** (Etc / Model shading) — ModelShade.cs,
  Models.DrawShaded.
- Iowa surprise (2026-11-09, gameplay, off): 10 % of Iowas (player and enemy side) become the supercharged test Iowa — **[Debug] IowaSurprise** —
  IowaSurprise.cs (needs the SensorViewTests data folder).
- Iowa guns (2026-11-13, gameplay, only while Iowa surprise is on; removable block): stock Iowa 5 inch mounts fire 133-round bursts, guns on
  any Iowa keep their real fire rate at low fps / high time compression, Iowa 5 inch shells are radio-command guided while the mount's
  radar holds the target — **[Debug] IowaSurprise** — IowaGuns.cs (no data files; off = its patches are not installed).
- Soft beams (2026-11-09): radar target / CIWS / command beams and laser beams get a soft 3D glow (3 nested shells fading at
  their outlines) round the normal solid beam — **[Display] BeamGlowWidth / BeamGlowStrength** — **[Display] SoftBeams** (Etc / Cones and beams look) — Scene.Soft, Frustum. Laser designator = tube of **[Weapons]
  LaserRadiusM** 0.5 m real size + **LaserMinWidthPx** 3 (Air / bombs and rockets since 2026-11-24, shown in ft; 0 = thin line); laser seeker receive cone in the laser colour: a tube as wide as the seeker, from the seeker to the lit spot (2026-12-15).
  2026-12-21: every beam and cone glows (user: "supposed to exist on all"; Frustum, by the section's SoftBeams), incl. a semi-active
  missile's radar return (receive cone) and a searching seeker's sweep beam (to-do 132); a beam whose
  glow is thin on screen gets fewer shells (3 to 10, Scene.GlowShellsFor).
- Beam pass drawing (2026-12-21): the beams' and routes' fills go out as one mesh a frame (Scene.FlushFills; was one GL call per
  corner), shapes wholly off screen build no geometry (Scene.OffScreen). Overlap cap (to-do 131): where beams and cones overlap, a
  spot takes at most N filled layers, counted in the stencil buffer — **[Display] FillLayerCap** 4 (0 = off; menu Etc, after
  Jamming) — glow shells and routes not counted; no stencil buffer = no cap.
- Game lighting for models (2026-11-09): the game's own shader, lit by its sun and sky, with sun shadows, the game models' own normal /
  occlusion maps and a metallic slider — **[Models] ShadeGameLighting, ShadeGameSmoothness, ShadeGameMetallic, ShadeGameShadows,
  ShadeGameDetail** (Etc / Model shading) — Models.Submit / SubmitLit, Runner.OnPreCull.
- Mod support as separate addon mods (2026-11-09, API 8): ExtendedGuidance, Satellite (Euromod SATCOM + stand-ins) and Aegis Time
  Share support moved out of Sensor View into SensorViewAddons/ (each its own mod); the features below marked (addon) need it.
- Built-in mod support switches (2026-11-09): Mods tab "Built-in support for other mods" - **[Compat] GuidedShells, MetricUnits**
  (default on); off = Sensor View's own behaviour. (ExtendedGuidance / Satellite / Aegis Time Share moved to addons.)
- Unknown guidance types (2026-11-09, to-do 76): no cone for a seeker type the game does not define; label "Sensor View does not
  recognise this guidance type"; Problems hint per type — Unknown.cs, Runner.GuidanceText, Scene.WeaponLinks.
- Extension debug view (2026-11-09, to-do 80): each extension's drawing / screen panels / changed label lines in its own colour,
  name + ms at its first drawn point, top-left list of all extensions (ms avg / worst, shapes, label lines, off reason) —
  **[Debug] ExtensionDebug** (Etc / Debug, default off) — ExtDebug.cs. Etc / Debug "Debug status" card: draw ms, extension totals,
  game check, Problems count + "Show problems", log file places, "Reset worst times" — OptionsMenu.DebugCard.
- Performance line (2026-11-02): every 10 real s in a mission, LogOutput.log "Perf": fps, frame avg / worst, Sensor View draw and collect ms (avg / worst, draws), last frame's contacts, cones, triangles, shells, models, text — **[Debug] PerfLog** (default off since 2026-11-12) — Perf.cs.
- Debug commands: debug-command.txt beside the dll is read once a second only with **[Debug] DebugCommands** = true (default off, 2026-11-12).
- Seeker search cones as long as the game map's sector (max of active / passive seeker range) — Scene.MapSeekerRange.
- Semi-active seekers (2026-11-05): no search cone ever - nothing before the seeker has acquired its target or after it lost it,
  the yellow receive cone while it holds it (the whole seeker sector, e.g. 37 nm x 61 deg for an AA-6C, was drawn before). — Scene.WeaponLinks.
- Draw distance (2026-11-02): contacts, weapons, rounds, explosions and end markers only up to this far from the camera, both modes;
  the selected unit always drawn; 0 = no limit — **[Visibility] DrawDistanceNm** (menu General / View) — Runner.OutOfView.
- Volume of the unit the camera follows (2026-12-23, to-do 160), with or without the view: never quieter than a minimum, or always the same - **[Sound] MinimumVolume, FixedVolume** (menu General / Measurements and
  sound) - SoundListener.cs.
- **Full mode** (2026-10-26; replaces [Weapons] FullView): nothing held back to declutter - routes of every weapon (fair: every own
  weapon), every unit's datalink / radio-command / wire lines (fair: own munitions only, LinkShown), cavitation at any range, seabed
  columns under every submarine and torpedo, destroyed units
  stay until the game removes them — **[Display] FullMode** — Plugin.Full; Scene.Draw, FromLinkUnit; SceneUnits.DrawCavitation;
  Runner.CollectWake, GoneLongDead. Game 0.9.1 wake bubbles come from WakeBubbleRegistry (Runner.CollectRegistryWakes, 2026-12-15).
- Kind filters — **[Filters] Air / Surface (ships) / Ground (land units, 2026-10-26) / Subsurface** — Runner.KindShown (also bearing fans).
- Side filters for other sides' units (2026-10-26; allies always shown and in your colour, neutral green, 2026-12-23) — **[Filters] Neutral / Hostile / Unknown** — Runner.SideShown.
- Weapon filters (2026-10-26; replace [Filters] Weapons): your side's, other sides' aimed (commanded or locked) at one of your units or
  weapons, the rest; countermeasures follow Own / Other; end markers follow the weapon's group — **[Filters] OwnWeapons / WeaponsAimedAtUs
  / OtherWeapons** — Runner.WeaponShown, AimedAtUs, LastSeen.Own / AtUs.
- Own units can be hidden (the selected one stays) — **[Display] OwnUnits**.
- Weapons going for one of your aircraft are shown even with no track on them (the crew sees them) — — Runner.Collect, AtOwnAircraft.
- Countermeasures: your own, and those dropped by a unit your side tracks — **[Ship|Submarine|Air.Countermeasures] Countermeasures** (per launching unit kind, 2026-11-03) — Runner.Collect.
- Fair-mode links: every beam, illuminator, seeker / receive cone is drawn from and to where its units are drawn (section 2, 2026-12-22; 2026-10-24 to then: where they really are), none to a unit your side does not hold; datalink and wire lines only for your own munitions — — Scene.LinkEnd, DrawnOff; LinkShown (datalinks, wires).
- Fair mode shows every anti-air missile in flight (AAM, SAM at an air target; not a dual-mode SAM at a ship / land) — — Runner.AntiAir, Visible, Collect. Since 2026-12-23 one your side has not detected is its model only (Contact.Bare), and so are the undetected members of a tracked salvo.
- Fair mode: a missile group is drawn whole when one member is tracked; untracked anti-ship missiles within 5 nm of the camera are drawn as a bare model; beams of a unit drawn at an estimated spot start from its stand-in (2026-10-24) — — Runner._seenGroups, ModelOnly, DrawnShift; Models.DrawOne; Scene.SensorBeam.
- Other sides' surface tracks are drawn at sea level; land units keep their ground height (real spot: own height; estimated spot: Terrain.HeightAt) — — Runner.Add.
- Bearing-only tracks (passive sonar / ESM with no fix) drawn as the game's bearing fan from the sensor — **[Visibility] BearingFans** — Runner.AddFan, Scene.DrawFans.
  2026-12-21 (to-do 128): with a map estimate the track is also drawn there (dashed, yellow ring, its own label, always from the map's
  estimate - never the true spot) and the fan has no label; a fan with no estimate (or a weapon's) keeps its label.
- (Until 2026-12-17, now Map positions above) Tracks with a position drawn at the real position, every frame — — Runner.Collect.
- Fresh sensor flags only: the game keeps a stale "detected by" set, so the view rebuilds it from tracks within their max age (about 4 s) — — Runner.FreshSensors.
- Class names in fair mode: what your side classified it as (right class → the unit's short name, else the game's name for that class) — — Runner.ClassDisplayName.

- **Untracked missiles at the followed unit are bare in fair mode** (2026-12-07, written, not built): a missile your side has no
  track on, aimed (commanded or locked) at the unit you follow, shows only its model and seeker guidance (cones, the guiding radar's
  beam on the target) - no label, symbol, needle, velocity vector, drop line, trail, end X, datalink line or radio-command beam to
  it; all back once your side detects it — Contact.Bare / LastSeen.Bare / Runner.Bare (Runner Collect `_addBare`, AtSpectated,
  Reap), Scene contact loop, WeaponLinks, Beam, Trails.HasTrail.
## 3. Symbols

- Fixed real-world sizes (to-do 107, 2026-11-10): far marks shrink with a real size (SymbolFeet), never below FixedMinPixels and never bigger than the normal screen size — [Display] FixedSizes, SymbolFeet, FixedMinPixels — Scene.Sz.
- The game's own NTDS map symbols, copied from its UI files: outline by side (allied circle/arcs, hostile diamond/chevrons, neutral
  cross, unknown square) and type (surface, sub, air, helicopter, missile, torpedo; land units: airbase, SAM, AAA, mobile AAA,
  installation, mobile unit, radar, port, bridge; unknown land = big X); centre circle on units, M on missiles, T on torpedoes;
  whales use the sub symbol, guided bombs the missile one; unguided munitions get the outline by where they are, no letter —
  **[Display] IconPixels** — Scene.Symbol, MapType; Ntds.cs (path table + SVG/XAML path parser).
- Side colours: own, friendly, hostile, neutral, unknown; lost tracks at half opacity — colours cfg.
- Selection corner brackets around the selected unit — — Scene.Symbol.
- Heading needle from the symbol's centre: the contact's own heading (its track, or its bow when barely moving, bow only for own /
  Everything), a 3D line, so it shortens on screen when the contact moves towards or away from the camera; hidden when the relative speed is 0 kts and when the model replaces the symbol — **[Display] RadialSpeed** —
  Scene.HeadingNeedle.
- Symbol hidden while the unit's model is drawn — **[Models] HideSymbolWithModel**.
- Models drawn front surface only (depth first, then colour where nearest; model depth cleared afterwards) — **[Models] FrontSurfaceOnly** —
  Models.DrawOne / DrawParts / FrontMaterials (2026-11-02).
- Illuminator beams with ExtendedGuidance: the dish EG reserves for a semi-active missile draws its beam at once (no wait for the dish
  to turn); every target beam held 1.5 s against one-frame drops, ending at once on a hit, a target switch or a released channel —
  SceneIlluminators.EgIlluminator / HeldBeams (2026-11-02).
- Gun shell hitting a ship: explosion sphere at the shell's own impact size, not the game's target-resized blast — Explosions BlastPatch (2026-11-02).
- Sonobuoy: small diamond, line down to the hydrophone with a tick (your own; another side's has no line, 2026-12-23) — **[Menu] Sonobuoys** Off / SymbolOnly / Labels; labels in the label styles: LabelStyle.Buoy.
  Label (capitalized): name, `Below Layer` / `Above Layer` (hydrophone) or `Falling`, `Passive: x nm    Active: y nm`, timer `HH:MM` (own buoys / Everything) — Runner.Add, Scene.LayerSide.
- Sea mine: ring with six horns — **[Weapons] SeaMines**.
- Countermeasures (2026-11-05, to-do 65), each kind its own look: **chaff** = a cloud - a mark ring, rings at 1 and 2 sigma of its
  spread and every puff the game laid, held where laid (**[Weapons] ChaffPuffs**); strength / spread over its life from
  ExtendedGuidance's ChaffModel when EG runs, else Sensor View's estimate (1.5 s bloom, fade over the last 30 % of the ammo's
  DefensiveEffectTime, size from the puffs); label `CHAFF  34 s` (life left). **Powered decoys** (chaff-type objects faster than
  25 m/s, e.g. EnhancedDecoyMod's flying decoys): a diamond with a line the way it flies, `POWERED DECOY`. **Noisemakers / sea
  decoys**: small ring + pulse, under water a drop line to the surface and the depth in the label. **Capture lines**
  (**[Weapons] DecoyCaptureLines**): a dashed Spoofed-colour line from a weapon's seeker to the countermeasure it is locked on,
  `decoyed (IR / radar / sonar)` (fair mode: only to a countermeasure that is drawn, or from your own weapon). Vanilla has no
  separate IR flares: air chaff carries both RCS and IRSignature. — SceneCountermeasures.cs, Runner.CountermeasureState.
- Drop line from airborne / submerged contacts to the sea surface, with a tick at the foot — **[Display] DropLines**.
- Velocity vector — **[Display] VelocityVectors, VelocityVectorSeconds**.
- Destroyed units stay (gray) for 10 minutes, then disappear — **[Display] DestroyedUnits, DestroyedSeconds (600)** — Runner.GoneLongDead, PruneDead.
  Panel Show tab row "Destroyed units" (2026-10-29) switches DestroyedUnits: off hides every destroyed unit at once (symbol, label, model).

## 4. Labels

- Label store: one stat per line, each line its own colour, inline parts on one row, title-cased (units and small words stay
  lower case) — **[Display] Labels** — Runner.Lines, DrawLabels, Shadowed, Title.
- Declutter: labels placed most important first; an overlapping label is dropped (its symbol stays) — switchable since 2026-10-26,
  **[Display] HideOverlappingLabels** (false = every label drawn). Order: spectated, selected,
  own units and weapons at the spectated unit, end markers, tow labels, then the rest nearest first — — Runner.DrawLabels, Candidate.
- Unit trails (2026-10-26): a fading line behind each ship, submarine, aircraft and land unit through where the view drew it over the
  last TrailSeconds of game time (fair mode: the track's drawn positions); about 120 points per trail; recorded while the view is on
  even with trails off; other sides' start over when the view mode changes (2026-12-22) — **[Display] Trails, TrailSeconds (300)** — Trails.cs.
- **Unit label** (with **[Display] UnitStats**): name (+ `(lost)` / `(est)`), `DESTROYED`, `SPD: n kts   RTS: ±n kts`,
  `n dB` (+ inline `Emission: <W>`), `Depth: n ft` / `Alt: n ft`, then orange `Active Sonar`, `Cavitating` — Runner.Add.
- RTS = speed relative to the followed munition when you follow one, else to the selected unit; closing positive, opening negative; not on the reference or the spectated object —
  **[Display] RadialSpeed** — Runner.Add (`hasRel`), SpeedRow.
- Noise `n dB` (the game's getNoise; ships and subs; your units / Everything, or heard on passive sonar); orange while cavitating
  or pinging — —.
- `Emission:` in watts with the game's SI prefixes (pW … TW): own units = full transmit power of the strongest radar / jammer
  radiating; anything else = the strongest signal your ESM receives from it, only while an ESM hears it — — Runner.EmissionWatts,
  EsmSignal, WattsText. Radiating = the game's ESM rule (radar transmitting or guiding; fire-control radar only while guiding;
  jammer jamming or self-screening) — Runner.Emitting.
- Orange lines are held 3 real s / 6 game s after they stop, against flicker (Emission keeps its last value) — — Runner.Held.
- Submarine depth red `Depth: 0ft SURFACED` when the game says it is surfaced or within 5 ft (not whales, not sunk) — —.
- **Torpedo label**: name, speed row, depth / altitude, then for own / Everything `Fuel: n.nn nm` and `Impact in 1h 2m 3s`
  (zero parts hidden; `-` while the estimate is going up — 10 s / 15 % buffer, trusted again after 10 s of counting down), then
  `On Wire` / red `WIRE OUT` inline with the stage (Cruising, searching, decoy run, re-attack (straight) …) and flags
  (`SPOOFED`, `NO LINK`) — **[Weapons] WeaponStates** — Runner.TorpedoLines, TimeToImpact, EtaReliable, PhaseText.
- **Missile label** (2026-10-23; guided bombs and rockets too; since 2026-10-27 also missiles with no seeker and no link, e.g. Tomahawk land attack, Scud, Trident): name, speed row, `Alt`, own / Everything: `Impact in`, stage + `seeker on`, guidance (`illuminated`, `datalink`, `radar command`, none in the launch / first turn, `inertial` …, red `NO LINK: <the game's reason>` e.g. `below radar horizon`, after 2 s lost), red problems line — Runner.MissileLines, StageReference, GuidanceText.
- **Other weapon labels** (not missiles or torpedoes): name, speed, `t n s d n nm` (time and distance flown since the launch: the game's own count, WeaponBase._traveledDistance; bombs straight from the release), `DESTROYED`, `SPOOFED` / `NO LINK`, owner-only
  flags (run left, set depth, malfunctions, jamming, wire); unguided munitions show only their name —
  **[Display] WeaponData**, **[Weapons] WeaponStates** — Runner.Add, WeaponFlags, IsSpoofed.
- Plain two-line labels: chaff / noisemaker names, sonobuoy (`active` / `passive` / `falling`, hydrophone depth), mine (depth),
  ejected pilot / paratrooper — — Runner.AddPlain, CountermeasureName.
- World notes (route notes, "splash", "release", "spiral search circle", "n ft to seabed" …) drawn with the labels — — Scene.Notes.

## 5. Sensors and links

- Sensor beams on/off as a group (sweeps, lock lines, seeker cones, sonar rings) — **[Display] SensorBeams** — Scene.Beams.
- **Radar beam on a target = the game's radar warning** (2026-10-26; replaces the per-type rules - aircraft radars and Phoenix, home on jam,
  SARH only once its seeker is on): any radar (fire-control dish, phased array, gun fire control) draws its beam on a target exactly
  while the game's RWR rule holds - the radar is guiding (`_isGuiding`), holds the target in a channel, and either has no missile at it
  (a plain lock) or one of its missiles gives the warning (`Missile.IsGivingRWRWarning`: semi-active or radio command while linked, an
  active radar seeker once on). From Lists (drawn units) and from WeaponLinks (so fair mode shows it for missiles you see); tracking
  radars of a guiding radar too; out-of-range targets (GetRange) still skipped — — Scene.RadarWarns, TargetBeam.
  Semi-active missiles with a mid-course link (R-27ER, AIM-7P ...) keep the beam all flight like full-course ones (the aircraft-only
  "no beam until the seeker is on" rule of 2026-10-30 was removed 2026-11-02).
- **Radio-command link line** (2026-12-16, to-do 126): dashed, colour **[Sensors] RadioCommand** (green), from the guiding unit's model
  centre to each radio-command missile (ships, land, aircraft); datalink missiles keep the light-blue dashed **Datalink** line — Scene.cs.
- **Sensor points from the model's shape** (2026-12-16, to-do 125): seeker cones from the nose-cone end (missiles,
  torpedoes), aircraft weapons radars / designators / tail radars from named parts, bulges and nose faces, ground tracking radars
  without a mount point from the guided weapon's mount, twin-dish radars (Head Light, Hawk HPI) from the dish pair / transmit dish.
  Radar role from game data: Track / Search+Track / Search (SceneUnits.RoleOf) — **[Display] ShapeRules** off = old rules —
  Radome, ShapeCore, SceneUnits.GroundRadar / TurretRadar / TwinShape.
  Always from the most detailed model (2026-12-23), so it no longer matters how far away a unit was first seen: the game shows simpler models with distance (aircraft from about 0.5 nm),
  and those have no laser turret or pod. Locked parts are copied back from the graphics card for it. A-6E: laser from the turret under the nose; F-111C: from the Pave Tack pod;
  Su-24M: no sensor on its model, average place under the nose — Models.DetailedOf / DetailedUnder, Radome.Read.
- **Afterburner / motor flames are not drawn** (2026-11-10, to-do 100; before: drawn as lit, Models.FlameLevel, removed): aircraft
  (AircraftParameters._afterburnerObject) and weapons, also munitions still on a launcher (WeaponInstance sub-models of type
  AFTERBURNER, e.g. the P-700 Shipwreck) — Models.AddWeaponFlames, UnderFlame.
- **Pilots black** (2026-11-10, to-do 110): aircraft crew parts drawn near-black after the body, depth-tested — Models Cache.Pilots.
- **Cut at the sea surface** (2026-11-01): every beam and cone is clipped at the sea - radar / seeker / laser / jamming shapes keep the
  part above, sonar-coloured ones (torpedo sonar / wake seekers) the part below — **[Display] ClipAtSea**, Draw tab "Cut at sea surface"
  — SceneUnits.SeaTri. A surface shot's search cone is also cut by a ceiling rising ahead of the seeker at **[Display]
  SurfaceSearchFanDeg** (3 deg): a thick fan along the sea — Scene.SurfaceFan.
  Each cut is closed by a filled cap on the plane — SceneUnits.FinishCuts.
- **Malfunctions** (2026-11-01): LAUNCH FAIL / SEEKER FAIL in every label and the end X ("launch failed", "seeker failed", "dud") —
  Runner.FailText. An anti-ship missile before its terminal run shows its search cone even when its passive back-up has locked an
  emitter (no home-on-jam cone then) — Scene.WeaponLinks.
- **Dish beams follow the game's own dish** (2026-11-01, replaced the 2026-10-31 drawn time-share): a single-target fire-control /
  illuminator dish (Targeting, one target channel, not an array, a mount the game turns: SPG-62, SPG-51, eu_SPG-62 ...) draws its beam
  on a target only once the game's mount faces it within **[Display] DishAimTolerance** (10 deg, left / right) - the game turns the
  dish to the target it guides on (AlignToTarget, slowing as it closes in). Base game: on its SM-2's target from before launch to
  impact; Euromod ExtendedGuidance: a dish is reserved only near the end, so the beam shows once it has swung over (notes 199).
  Aegis-type ships (a guiding array SPY-1A / SYR-1 / eu_AEGIS_BL* plus dish illuminators): the array draws no beam on targets, only
  its datalink line (user: "hide the spy1") — Scene.DishOffTarget, HiddenArray (SceneIlluminators.cs); Scene.TargetBeam.
- **Array faces** (2026-10-31): a fixed array's datalink / command line (and any beam from it) leaves from the face looking that way,
  its base flat on the face. Faces from the model (flat, leaning 5-35 deg, 2.5-6 m, octagon-like, 3+ of the same size facing apart:
  base Ticonderoga / Bunker Hill / Alaska, Euromod Burke), else 3+ hit boxes, else the module point as before; one "Array faces" log
  line per type — Arrays.cs; Scene.BeamStart, UplinkStart.
- **Locked models read from the graphics card** (2026-10-31): ~45 % of base-game meshes are not CPU-readable (Bunker Hill, Japanese /
  Chinese ships ...); their vertices are copied back once per mesh (AsyncGPUReadback) for the shape rules (array faces, dish size; since 2026-12-23 also aircraft lasers, radar bulges, tail
  radars and missile seekers).
  Mods' OBJ models are readable anyway — MeshReader.cs.
- CIWS radar beams (2026-10-29): a beam onto the target a firing CIWS mount engages, from its working director's dish (AK-630 + Bass
  Tilt) or the top of the mount (Phalanx); none under local control. Ships and shore only: aircraft / helicopter guns get no beam
  since 2026-10-30 (the game ties no radar to them, many have none) — **[Display] CiwsRadarBeams** — Scene.CiwsBeams, CiwsDome.
- Aircraft radar beams start behind the radome, found from each model's shape (one rule for all: nose-cone base where the body
  stops growing fast; rotor blades left out; models with locked parts by their drawn outline) (2026-10-30) — Radome.cs.
  Radars elsewhere: **exceptions [Unit:<ini>] RadarPosition = Chin | Belly | Top** (biggest bulge there; base game: Tu-16K Chin).
- Missile seeker cones start from the missile's nose shape, same rule (2026-10-30; since 2026-11-02 15 % of the nose cone's length behind its base) — **[Display] SeekerFromShape** (off: SeekerFramePosition) — Radome.SeekerStart.
- Radar search / targeting systems: frustum from the radar to what it tracks; target end wide enough to hold the whole target. Start
  (2026-10-31, to-do 19): a separate dish part from its own shape (principal axes: true radius = half the face, start = face middle;
  SPG-62 2.5 m, was a 6.2 m box); no dish part: the mount's own size (a round, not flat mount = a radome: start inside it), not the
  whole chain of parents up to 12 m; else the module as before; "Beam start" log lines — — Scene.Lists, Beam; SceneUnits.SensorBeamAtUnit,
  DishShape, Link, Frustum, CaptureRadius.
- Dashed lines (datalink, swarm, cables ...) keep the same dash size on screen all along: laid out on screen (4 px dash, 4 px gap; the
  datalink twice as dense), cut at exact pixel distances along the line's projection and mapped back onto the 3D line, only over the
  part on screen (2026-11-01; before, 3D steps sized from a guess gave long jittering dashes near the camera). The datalink's pattern
  is fixed at the ship and flows out to its missile — Scene.Dashed.
- Weapon links (2026-10-26: a checklist of independent checks, so any seeker + mid-course combination draws all that applies): the
  radar's beam on the target (RadarWarns, above); the beam on the missile for radio command; the TrackViaMissile exception beam; the
  SARH receive link (red) once the seeker is on; the dashed datalink / aircraft radio-command line (twice as dense since 2026-10-26;
  no radar-to-target line for datalink missiles since 2026-10-26); the wire (dashed, from the bay inside the launcher hull); seeker /
  home-on-jam cones — — Scene.WeaponLinks; SceneCables.Wire, WireBays (Models.InsideHull).
- The datalink line starts at the datalink module: a guidance pod (the Walleye II's AN/AWW-9 on its pylon; any container whose sensor is
  the guiding system) from the pod's station, found from the unit's ini the way the game places it; without a module, radio command from
  an aircraft from the middle of its model (2026-10-24), else the radar. The pod's beam on the target starts there too (2026-10-26) —
  — Modules.TryPod; Scene.WeaponLinks, TargetBeam.
- Missile group: dashed links from the group leader to each member — — Scene.SwarmLinks.
- Seeker frustum from the weapon (half its width at the weapon end) to its target; colour by seeker (radar green, IR / TV / laser
  amber, sonar blue) — **[Display] MunitionConeEndWidth** — Scene.TargetCone; SceneUnits.MunitionEndRadius.
- Munition seeker cones start 80 % of the way from the tail to the nose and are cut obliquely: the flat cap at the seeker end is the section by the plane square to the weapon's heading; every cone ends rounded (2026-11-02: the end that is not the seeker's cut end - the target end on radar-bounce / receive cones; wide cones a range-true dome, narrow cones a half-radius nose) — **[Display] RoundedConeEnds** — **[Display] SeekerFramePosition (0.8), ObliqueSeekerCones (true)** — SceneUnits.Frustum, Models.SeekerPointOf.
- Seeker frustum narrows close in by the seeker's own field of view — **[Display] SeekerFovFill (1; was 0.5 until 2026-10-22)** — SceneUnits.DiveCapture.
- Anti-radiation seekers: the tracking frustum ends on the emitter they home on (its AimPointPosition, 1.5 x its dish / module), not the whole unit (2026-10-24) — — Scene.WeaponLinks, EmitterRadius.
- Munitions at land units: cones end at the weapon's target point (WeaponBase._currentTargetPoint) as wide as the part there (hit boxes, else model, else ~10 m) — — Scene.LandAim, TargetPointRadius.
- Home on jam, semi-active: a SARH missile with a back-up type at a noise-jamming target, guided only because the game ignores that jamming (jammed GetMaxRangeForFCR < distance), drawn as home on jam: purple tracking cone, label, no illuminator / receive cone / radar beam to that target — — HomeOnJam.SemiActive, Scene.CollectRadarUse.
- Home on jam: a seeker homing on a jammer / emitter with its passive back-up draws a Jamming-coloured tracking frustum to it (like other seekers'), no illuminator or receive cone; label `home on jam` / `home on emitter` — — HomeOnJam.cs (JamEchoPatch), Scene.WeaponLinks, Runner.GuidanceText.
- Tracking frustum hidden when the target is outside the seeker's widest view (FOV or gimbal); passive seekers (IR, TV, anti-radiation, passive sonar) use the same scaled target frustum as active ones since 2026-10-23 — — SceneUnits.InSeekerView.
- Seeker search cones while searching — **[Display] SeekerSearchCones, SeekerConeOpacity, ReceiveConeOpacity** — Scene.Cone.
- Seeker tracking cones on what the seeker is on (lock / echo cone, semi-active and laser receive cones, home-on-jam cone); off hides
  only these, radar beams and datalink lines stay (2026-10-30) — **[Display] SeekerTrackingCones** (Draw tab "Tracking cones") — Scene.WeaponLinks.
- No seeker cones at all from a munition whose seeker or launch failed, or that a CIWS has wrecked (label WRECKED, 2026-10-30) —
  Scene.WeaponLinks `failed`.
- (Removed 2026-10-23) Anti-radiation missiles: line to the radar they home on; passive seekers' dashed line to their target.
- Radar coverage rings at effective range (surface solid, air dashed at an altitude), labelled — **[Radar rings] RadarRings,
  RingsFor, SurfaceRings, AirRings, AirRingAltitudeMeters** — Scene.SensorRing, DrawRadarRingLabels.
- Range rings with nm labels and bearing ticks around the selected unit — **[Display] RangeRings** — Scene.DrawRingLabels, Compass.
- Jammers: wedge on the sea toward the jammed point (offensive) and zigzag to each weapon being self-screened against —
  **[Weapons] Jamming** — SceneWeapons.Jammers, JamWedge, Zigzag.
- Laser designators: beam to what they illuminate; faint red with `laser out of range x/y nm` / `laser not on target` when the game's own lase test fails (what laser seekers see) — **[Weapons] LaserDesignators** — SceneWeapons.Lasers, LaserBeam.

## 6. Sonar and ASW

- Sonar layer: translucent grid at the game's layer depth under the selected ship / sub, labelled in ft — **[Display] SonarLayer** — Scene.DrawLayer.
  The Hybrid preset turns it off (2026-12-07); towed ends / sonobuoys keep their "above / below layer" text.
- Active sonar pings: a sphere front (cut at the surface) from each pinging sonar at 1500 m/s out to active range, echo arcs from
  held targets; hull, dipping, towed / VDS that transmit, active buoys — **[Display] SonarPings** (off by default) — SceneSonar.DrawPings, PingShell.
- `Active Sonar` orange line on pinging units (hull or dipping sonar) — — Runner.HullPinging.
- Tow cables along the game's own cable points: towed arrays, VDS, dipping sonar, towed decoys, towed MAD; end mark by kind;
  label with "above / below layer" for sonars and `Active Sonar` for pinging towed sonars — **[Display] TowedCables** —
  SceneCables.TowedCables, DrawTow, LayerSide, TowedPinging.
- MAD: stadium mark at the towed bird and at tail-boom MADs (P-3C, S-3A, Il-38, Tu-142) while on, labelled — **[Display] TowedCables** — SceneCables.MadGlyph, FixedMad.
- Fair mode: an enemy VDS is drawn (cable + `Active Sonar`) when its mothership is on your sonar and the VDS is pinging — — SceneCables.DetectedVds.
- Cavitation: since 2026-12-21 (to-do 101 change) the game's own cavitation particles as the game draws them (its texture and
  colours, on a plain shader because the game's own only works under water), above and below the water - only while the selected /
  spectated unit is a ship or a submarine (also with CavitationForAll, which only lifts the 10 nm limit); not drawn while the game's
  particle camera shows them itself (near / under the water). Bubble circles when the game's material cannot be drawn, the old plume
  for a unit with no such effect. Only when your side knows it cavitates — — SceneUnits.DrawCavitation, GameCavitation,
  GameFx.GameParticlesAnyMedium, GameBubbles, Plume.
- Mach vapour cone (2026-11-10, to-do 111): the game's own [Particles] ShockCone particles (played at Mach 0.99-1.01) drawn in the
  full sensor view — **[Display] ShockCones** — SceneUnits.DrawShockCones, ConeSystem.
- Seabed column: spectated sub / torpedo and the spectated unit's torpedoes (Full mode: every one), down to the sea bed, `n ft to seabed`, only within 300 ft of the bottom —
  **[Display] SeabedColumns** — Scene.Draw.
- Wake-homing torpedo: the wake bubble it locks, its turn-delay run, and the target ship's wake as dots, one per bubble, in the ship's colour — **[Display] WakeBubbles**
  (only for ships a wake homer runs at; "Wakes of every ship" removed 2026-12-22) — Scene.WakeHomer, DrawWakes; Runner.CollectWake, FindWakeTargets.


## 7. Weapons and torpedoes

- (Removed 2026-10-23) Missile stage marks (no route line since 2026-10-23): hollow camera-facing rings where the game changes the flight, measured to its intercept position (SARH vs air: the target in 3D) — SceneWeapons.MissilePlan, DrawStages, StageRing.
- (Old, until 2026-10-23) Weapon routes: remaining waypoints with planned heights, ticks where the game changes the flight (seeker on, terminal, pop-up,
  dive, sea-skim, final altitude); focused (spectated weapon and weapons at the spectated unit) or full (all own) —
  **[Weapons] WeaponPlans, FullView** — SceneWeapons.WeaponPlan, MissilePlan, BuildRoute, DrawRoute, DrawTicks.
  SAM / AAM (TargetType AAW): only the followed missile — Scene.Draw (airMissile).
- Anti-ship / land-attack missile plans: only the followed missile or those at the followed / selected unit — Scene.Draw (AtSelected).
- Datalinks only for the munitions of the unit you follow / whose munition you follow / have selected (Guidance lines: Selected; All = everyone's) — Scene.FromLinkUnit.
- (Removed 2026-10-23, see Removed) Predicted flight path (missiles, guided bombs / rockets, torpedo run-out): loft by climb / descent angles, coarse steps drawn as an eased Catmull-Rom curve; dual-mode SAMs at ships as ASMs (IsAirShot); height profile from the game's waypoints for surface targets, nothing drawn when it will miss, curve flown by the game's steering rules, `intercept Ns` cross, dashed target run, ticks on the curve — ScenePredict.PredictPath, DrawPredicted; SceneWeapons.GuidedPlan.
- Torpedo route at torpedo depth (not on the sea bed) and the seeker switch-on mark — — SceneWeapons.TorpedoPlan, EnableZone.
- Torpedo search areas, fixed in the world, from the game's own search states:
  - snake: the whole snake track from the search start + the band it scans — SceneScan.SnakeScan, SnakeTrack, DrawSnake;
  - circle: geometric loops, centre held steady (no shaking), capsule scan area — SceneScan.CircleScan, DrawLoops;
  - re-attack: ring + the ring its seeker covers — SceneScan.ReattackScan;
  - spiral: circle ring + scan ring + I-shaped search-depth column on the ring's north point, hung from the surface and labelled,
    plus a plain column at the torpedo — SceneWeapons.TorpedoPlan, DepthColumn;
  - ladder: nothing drawn.
  - scan areas (band, capsule, ring) are dashed borders only, no fill, like the wake homer's ring (2026-11-10, to-do 108) — SceneScan.DashedLoop.
- Straight run (dashed, run left, up to 20 nm) for decoy torpedoes and `ReattackMode None` torpedoes — — SceneWeapons.StraightRun, RunLeft.
- ASROC / SS-N-15/16: ballistic flight → release cross → parachute → splash cross, then the search area from the splash; also
  kept while the torpedo is under its parachute — — SceneAsroc.AsrocDrop, ParachuteFall; SceneScan.SplashScan.
- Free-fall bombs / unguided rockets: arc and impact point by the game's estimator; RBU / depth charges: splash and fuze depth —
  — SceneWeapons.FallPlan, SplashPoint, DepthFuze.
- Unguided munitions always show their line, label is just the name — — SceneWeapons.IsDumb.
- Gun shells and CIWS rounds as bright streaks; CIWS rounds as thin tracer dashes (no line between rounds since 2026-10-22; 1.5x bigger since 2026-10-26: at least 15 px long, ~1.5 px thick); aim cross for gun shells only (the CIWS aim cross was dropped 2026-10-29; none for guns at **[Display] FastGunRpm** (110) rpm or faster since 2026-10-30). Since 2026-11-02 gun shells take the game's own tracer mesh's shape read live (length / width from the mesh: shell_tiny / small / medium / large, x 0.85; colour stays the view's yellow / guided red) and drawn as the same soft glow as the CIWS game tracers, x CiwsTracerScale / CiwsTracerBrightness; LogOutput.log "Shell look" once per shell type — Rounds.GameShell, LookOf (the old calibre-sized streak, Rounds.SizeOf / Streak, is no longer used). Guided shells (laser-guided, or radio-command with the Guided Shells mod) in red — **[Sensors] GuidedShell** (SensorViewColors.cfg) — Rounds.IsGuided. Since 2026-10-29 CIWS fire is drawn like the game's own tracer effect by default: its particle stream copied (one tracer per 5 rounds from the barrel, the mount's spread, drop and range), long bright streaks, a spark at self-destruct, a splash on the sea — **[Display] CiwsGameTracers, CiwsTracerDensity, CiwsTracerLength** — Rounds.Simulate, GameTracer, DrawPops. Test mission 17. — **[Display] GunRounds** — Rounds.cs.
- Failed munitions (seeker or launch failure, owner's knowledge): label is only the name (red, X) and the speed / RTS row; failed
  torpedoes draw no attack path or search pattern — — Runner.Add, SceneWeapons.WeaponPlan.
- Weapon end markers: a fading X where a weapon ended, with the game's own reason (since 2026-10-26): `dud (warhead failed)`, `hit <unit>` (+N),
  `shot down <weapon>` / `destroyed <torpedo>` (+N, splash kills too), `shot down by <weapon | NNmm gun | name CIWS>` (torpedo `destroyed by`),
  `burst on <weapon>, no kill`, `burst, no hit`; else "what happened, how it ended": `missed <target>` (the anti-air hit roll, `(jammed)`),
  `decoyed`, `jammed`, `seeker failed`, `guidance lost: <game's reason>`, `wrecked by CIWS` + `hit the sea`, `hit land`, `out of fuel` /
  `end of run`, `max flight time`, `self-destructed`, `self-destructed by order`, `too deep`; `ended` when the game said nothing. Guesses
  (fuel nearly gone, self-destruct stage) only when the game's log gave no reason. Fair mode: another side's weapon whose track was lost
  before its end leaves no X unless it hit one of yours —
  **[Display] WeaponEndMarkers, WeaponEndMarkerSeconds** — Runner.Reap, AddMarker, EndReason, HitName; Ends.cs (Outcome; KillPatch,
  ShellHitPatch, CiwsKillPatch, HitUnitPatch, DecoyedPatch, JammedPatch, DestructionLogPatch; the blast is the killer while BlastPatch runs);
  Explosions.EndPos (the exact spot, DestructionPatch / DestroyedFlagPatch).
- Explosions: red sphere growing to the game's real blast radius and fading; a malfunctioning warhead small and gray —
  **[Explosions] Explosions, Seconds, Opacity** — Explosions.cs (Harmony patch on Blastzone.CreateExplosion).
  Blasts with no weapon or shell (CIWS rounds hitting a ship, magazines) show in fair mode when their platform is yours or tracked.
  CIWS / gun hits on missiles and aircraft (no blast in the game: the target's _ciwsHitsTaken goes up) draw a small burst per hit,
  and a CIWS kill a bigger one at the target (2026-10-29) — Explosions.PollAirHits, AddKill (CiwsKillPatch).
- Shell splashes: ring spreading on the sea + water column. A gun shell is a splash when the game flagged it as ending on the water (_hitShip without
  _hitShipDisplacement; 2026-10-22, was a position test), a hit on a ship / land / ground stays an explosion; other weapons still use the position test
  (a burst within blast radius + extents of a ship = hit); drop tanks, aircrew and sonobuoys are not splashes — **[Weapons] ShellSplashes** — Explosions.IsWaterBurst, DrawSplashes, NearUnit, NotAMunition.
- Fires on board: columns of squares rising from each burning compartment, 3 / 5 / 8 boxes by severity; land units at each fire the game lit on a destroyed system (LandUnit._fires) — **[Display] Fires** — SceneFire.cs (DrawFires, LandFires).

## 8. Models

- Units' real meshes (current level of detail, damage, moving parts; ships' crew figures left out, aircraft pilots kept) as translucent glowing solids in the contact's colour;
  nothing on the game's own renderers is changed — **[Models] Models, Opacity, Glow, MinPixels** — Models.cs.
- Everything mode: units the game hides because they are unidentified get their model back while the view is on — **[Models] ForceHiddenModels**.
- Fair mode: identified tracks get models too — **[Models] FairModeModels**.
- Model measurements used elsewhere: nose, stern / propellers, centre, length, width, hull box (wire start), cone radius — — Models.NoseOf, SternOf, CenterOf, LengthOf, WidthOf, InsideHull, ConeRadiusOf.
- Fair mode: an unidentified submarine of another side never gets its model, whatever Hide unidentified in 3D says (2026-10-29) — Models.Draw.

## 9. Countermeasures
- 2026-11-10 (to-do 109): ship chaff = 3D cumulus cloud (flat base, one outline) built from the game's puffs; aircraft chaff/flare
- The game's own effects in Sensor View colours (2026-11-10): missile jets, chaff / flares, noisemaker and towed decoy bubbles, Mach vapour cone - [Display] GameLookEffects, GameLookJets, GameLookCountermeasures, GameLookTint - GameFx.cs.
  bundle = dipole dot smear + flare diamond on a dashed falling track; noisemakers = bubbles radiating in every direction;
  no text labels unless **[Weapons] CountermeasureLabels** —
  SceneCountermeasures.CumulusChaff, AirBundle, Bubbles. Fires = the game's own fire and smoke as they are (GameFx.GameFires, 2026-12-15); heat cells only where the game has no effect — CoreModules FiresModule.FireAt. Chaff and flares: the game's own effect only, no marks or labels (2026-12-15). Noisemakers, towed decoys, towed MAD birds, dipping sonars: their model glowing see-through (yellow / orange / sonar blue), labels kept (2026-12-15). Trails stay 5 s after their object is gone (2026-12-15).

- Chaff and noisemakers: double ring + two rings pulsing out in turn (each on its own beat), labelled — **[Ship|Submarine|Air.Countermeasures] Countermeasures** — Scene.Draw, SceneUnits.Pulse.
- Decoy torpedoes (MOSS, MG-44, MG-74 …) pulse in their side's colour and show a straight run (another side's in Fair / Strict: pulse only once identified, no run; 2026-12-22) — — SceneUnits.IsDecoyTorpedo.
- Towed decoys: with their cable while streamed (not when retracted); enemy ones in fair mode when your side holds them; pulsing like the other decoys while the game runs them (Noisemaker._hasControl) — **[Display] TowedCables** — Runner.TowedDecoyOut, SceneCables.DetectedDecoyCable, DrawTow.
- `SPOOFED` on weapons locked on a countermeasure — — Runner.IsSpoofed.

## 10. Environment

- Overlapping units of one formation as one symbol with their number — view in the world **[Display] GroupUnits** (off), map "Group units" — SymbolStacks.cs. Munitions: **[Display] GroupSalvos**, map "Group munitions".
- Map addon: tilt from straight down to 5 degrees past level, a pivot that can leave the sea (Ctrl + left or middle drag; a drag without Ctrl never changes the height), radar warning and jamming as solids — SupportingMods/Map: Skin, Picture, Marks.Warnings.
- Sea grid, locked to the spectated unit (only zooming changes it, not tilting), faded to the horizon — **[Display] Grid** — Scene.DrawGridPass, DrawGrid, Fade, HorizonFactor.
- Terrain: the game's visible terrain chunks recoloured by height, deepest sea bed into the background — **[Display] Terrain** — Terrain.cs.
  Since 2026-11-10 (to-do 17) **[Display] TerrainLook**: Topographic (colours + hill-shading rule of the Topographic Map mod, MIT,
  THIRD-PARTY-NOTICES.md), Shaded (War Thunder-like gray land lit by the sun), Classic (the old green → brown ramp); hill shading
  **TerrainHillshade**, **TerrainRelief** (height exaggeration), cast shadows **TerrainShadows** (height grid over the loaded area,
  rays to the sun), sun **TerrainSunAzimuth / TerrainSunHeight**; contour lines **TerrainContours / TerrainContourFeet** (every fifth
  and the coast bold; sea-bed depth contours 50 … 20000 ft) — TerrainLook.cs.

## 11. Test / QA

- Test missions under Missions > Sensor View tests — Mods list entry `SensorViewTests` — `Sea Power_Data/StreamingAssets/SensorViewTests`.
- Launch transients (LaunchTransient markers) are not drawn; nameless objects are labelled without the game's "[id=N]" tag — — Runner.Add, FallbackName.
- Towed arrays / decoys (TowedSystem._attachedObject) and attached units (aircraft / helicopters aboard) are not part of the ship's model or size — — Models.Refresh, UnderTow.
- Model parts far from the unit are left out of its model and size (outside the model root: > 500 m; any: > 10 km), logged once
  per type as "Model parts: ... left out far part" — — Models.Refresh, FarReport.
- Draw log: `drawlog.txt` beside the dll - every cone, beam, jam wedge and bearing fan, with the unit / system that drew it,
  length and width in nm and the setting that hides it; NEW / GREW lines as shapes appear, the 10 biggest every 10 s
  (capped at 20,000 lines, restarted each game launch) — **[Debug] DrawLog** (default off) — DrawLog.cs, hooked in Frustum, Cone, JamWedge, DrawFans.
- Unattended QA harness: requests in `SensorView/qa-requests`, screenshots, state log (counts, draw time, font) — — QA.cs, Runner.ContactCount, TextGL.LastItems.
  Since 2026-10-31: `attack <attacker ini> , <ammo part> , <target ini>[/n] , <shots>` orders shots (Bench's order code; '#' is a
  comment in requests); waits 900 s for the menu / mission (41 mods ticked take > 5 min to start); `tools/run-batch.sh` runs several
  requests in a row and copies each run's logs.
- Draw log extras (2026-10-31): "End marker" lines (which position an end X took and how far the others were - to-do 50),
  "Illuminators" lines (targets in their terminal phase, dishes, each dish's turn and arrival), "Array faces", "Mesh read".

---

## Removed (don't look for them)

Predicted flight paths and straight weapon route lines (2026-10-23, `removed-ScenePredict.cs.txt`).

Error ellipses (rounds 21–22), step-on-tick positions (round 20), wake-homer whole-course prediction (round 31), the torpedo enable
ring, the label's ring-and-pointer icon (now the needle in the symbol), the separate `Emission` line (now inline after the noise),
the manual-based NTDS symbols (round 23, replaced by the game's own).
Known stale text (setting descriptions fixed 2026-10-29): some code comments (SceneWeapons header, Runner.SpeedRow / Icon)
still mention the ring-and-pointer icon or the enable ring.

## Researched, not built (round 33)

Sonar baffles, convergence zones (30 nm rings, 10 nm wide, deep water, per-sonar `MaxConvergenceZones`), bottom bounce, surface duct,
shadow zone, sub masts / snorkel, crush and periscope depth, torpedo min / max depth, launch transients.
(Towed decoy pulse: built 2026-10-24.)

- 2026-10-22: CIWS rounds are thin tracer dashes without the line to the previous round (Rounds.Tracer); tiny impacts draw as small short sparks (Explosions.MinPixels/LifeOf); gun shells that burst in the air draw an explosion sphere (Explosions AirburstPatch on Projectile.MoveProjectile).
- 2026-10-22: illuminator / radar beams to a target start at the middle of the radar's own dish object when the unit has one, as wide as the dish; other radars start at the sensor as wide as the whole module; all 20 % narrower — **[Display] BeamFromDish (true)** — SceneUnits.SensorBeam. Air-burst spheres: any shell that ends without a blast and not on the sea (Explosions.AirburstPatch).
- (Removed 2026-10-23) 2026-10-22: every fire-control radar is labelled with its name and beam-start kind (dish / mount only / no model) — **[Display] RadarLabels (true)** — Scene.Lists, SceneUnits.BeamKind; own radars logged as "Beam start ..." in LogOutput.log.
- 2026-10-22: munition seeker cap 30 % of the missile's width (**MunitionConeEndWidth 0.3**), cone start 85 % (**SeekerFramePosition 0.85**), munitions drawn solid (**MunitionsOpaque true**, Models.Draw); air bursts registered in Plugin (AirburstPatch, Explosions.cs) with probes ShellFiredProbe / "Shell end" logs.
- Munitions still on a unit (pylon missiles and bombs, loaded launchers) drawn with its model, not part of its size / shape (2026-11-03) — **[Display] CarriedMunitions** — Models.Refresh (Cache.Carried).
- Survivors (life rafts, ejected pilots) and sea mines: their own switches (Etc / Other units; cfg [Misc] Labels / Trails / Models ..., ShowSurvivors) (2026-11-03) — Cats.KindOf (Kind.Misc).
- Towed gear per unit kind — **[Ship|Submarine|Air] TowedGear** (2026-11-03) — Plugin.TowedOn, SceneCables.
- Sea-skimmer search cone as the strip of sea its seeker looks at (projected from the seeker: under a line to 75 m above the sea at the seeker range, above a line down to the sea at 5 % of it, above the sea; faces filled; sea-skimmers by missile type) (2026-11-03) — **[Display] SeaSkimmerCut, SeaSkimmerSeaPercent, SeaSkimmerEndHeightM** — Scene.SkimNear / SeaSkimming, SceneUnits.FovFrustum.
- No surface cuts (surface fan ceiling, sea-skimmer strip) on anti-air missiles (SAM, air-to-air, dual-mode SAMs even fired at a ship); an anti-air-only missile always counts as an air shot (2026-11-03) — Scene.AntiAirMissile, IsAirShot, SurfaceFan, SkimNear.
- No illuminator beam for a missile that has flown past its target (target behind it, range opening), and no "Impact in" then (2026-11-03) — Scene.PastTarget, RadarWarns; Runner.MissileFields.
- (addon ExtendedGuidance) ExtendedGuidance's missile state (its own selected-missile text for every missile) in labels, no cone onto the target while it has no live track (its search cone instead), its loss cause (notch, clutter, jamming ...) on end markers (2026-11-03) — **[Display] ExtendedGuidanceStatus** — EgStatus.cs.
- (addon ExtendedGuidance) ExtendedGuidance's seeker search sweep (to-do 66): the narrow seeker beam where a searching radar / IR seeker looks now, moving inside its dimmer search cone (EG's raster round the cue; radar width from its profile, AESA widened off-boresight, IR from the seeker FOV) (2026-11-05) — **[Display] ExtendedGuidanceSweep** — EgStatus.SeekerLook, Scene.SweepBeam.
- (addon Satellite) SATCOM mid-course (Euromod AC Pack, MidCourseCorrection=4) named "SATCOM" in missile labels (2026-11-03) — Runner.IsSatcom, GuidanceText.
- (addon ExtendedGuidance) Notching: an orange dashed ring round a target in a missile seeker's Doppler notch, "Notching" in its label (2026-11-03) — EgStatus.Notched / NotchingNow, Scene.NotchRing, label field notching.
- Game check (2026-11-03): at the first mission start, one LogOutput.log line that every game / mod part read by name is there, or a warning block of which features are off and why (also failed patches) — Reflect.CheckOnce.
- "?" previews in the options menu (2026-11-03: sea-skimmer search cone, surface search fan ceiling): a live 3D picture drawn with the view's own shapes and the live settings, orbit / zoom, the setting's rows and preview-only controls — MenuItem.HelpTopic, OptionsMenu.PreviewPage, Scene.RenderPreview (ScenePreview.cs).
- World relocation (2026-11-11, to-do 112): when the game moves the world back to the origin, stored trails, end markers and explosions move with it — Relocation.cs.
- Terrain shadows are soft and read from the blended height grid; stepped bands colour each grid square as one (2026-11-11, to-do 115) — TerrainLook.Shadow, Terrain.BuildCore.
- (Removed 2026-12-22) Grid on land ([Display] TerrainGrid): contour lines show the land's shape, and it cost 10 ms a frame, 27 with the map open.
- Map addon, 2026-12-23 evening: lines from weapons to their targets, blue centre dot and ring under the sea, height only with Ctrl + drag, slider for the detail of the game's ground — Marks.Targets / Pivot, Skin.Drag, Cover.Paint.
- A submarine or torpedo of another side is drawn at the depth sonar worked out once it is held within half a nautical mile (Fair, view and map) — Views.KnownDepth.
- Ship wakes: **[Menu] Wakes** Off / Hunted (ships a wake-homing torpedo runs at) / Every (recorded from when it is chosen, others' with a fix only) — Runner.CollectRegistryWakes, _wakeLog.
- Search slice of missiles at ships: **[Menu] SurfaceSearch** Slice (standard) / FullCone / Fan / SeaSkimmer; wall height by **SurfaceSearchFanDeg** — SearchSlice.cs, Scene.Slice, map Marks.Cone.
- Map terrain colours Topographic: 19 looks of R.A.T.S. 1.6.2 (MIT, credited), our Cold, a look file; relief, strength, contour step, chart safety depth — src/Topo/*.cs, TopoPaint.cs, map TopoFile.cs, Land.cs.
- View in the world, Terrain on Topographic: the same looks (Topographic look, colour strength, chart safety depth, look as a file) — TopoShade.cs, SensorViewTopo.
- Map, attack being aimed: the way up to where the seeker comes on, then only the seeker's area.
