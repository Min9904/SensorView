# Sensor View — changelog

Newest first. Dates are the day the change was built and installed; "round" numbers are the QA rounds in
`ANCHORCHAIN_MODDING_NOTES.txt` (sections 86–97), where each change has its reasons and game-code references.
What the mod does today is in `FEATURES.md`. **Add an entry here with every change** (see the end of this file).

The mod has no version number; `_info.ini` only carries the game compatibility tag (0.9.1 since 2026-11-12).

---

## 2026-12-24 (map: normal world view, fix and own section)

- **Fixed**: normal world view, bright patches of ground beside land sites. In Fair and Strict they showed where a detected site really is, while the map has only an estimate. The game's own ground is now used only where it fills the whole picture (Fair, Strict: only what is loaded round your camera); else all land is painted.
- **Fixed**: a map lost the unit it follows when it was turned with Alt and the left button, or after a click whose release it had not heard of. It now also stays on the unit while you turn it: a fast missile no longer leaves the picture before the button is let go. When the followed unit is gone (a missile that hit), the map stays there until you select another one.
- Normal world view: far out an even sea in place of the game's water (streaks, rings and dark blocks), the same colour as close in. The map gives the world a steady light of its own while it draws, so day, night and the camera under water look alike; World brightness is now Darker, Normal, Brighter, Brightest on top of that. Ground no longer turns white. The game's ground and units are drawn only where they can be made out. Painted land has the brightness of the game's ground.
- The sea no longer shows the same wave and the same foam again and again: foam only close in, the game's waves up to a picture of about a mile. One colour at every zoom and hour.
- Terrain colours Game (and the normal world view): desert is the game's pale sand, not brown soil, and mountains are no longer white down to the sea: snow lies on the tops, as in the game. In the normal world view slopes are shaded more softly, and painted land has ragged edges and patches down to the picture's own points in place of a blur.
- Faster: the sea bed under the water is no longer coloured (on a slow graphics card 71 to 40 ms a frame with a map over the whole screen), and the 3D view behind a Sensor View map that fills the screen is not drawn, as the game does with its own map.
- Sensor View Map: Normal world view and World brightness are a section of their own at the top of the map's settings, in Sensor View's options menu, the game's Mods screen and the menu of the map window. Before: in Terrain and grid.

## 2026-12-24 (map: normal world view)

Sensor View Map, Terrain and grid. Needs this Sensor View (API 17).

- **Normal world view** (off): the game's own sea, land and units in the map, on Sensor View's dark background, without clouds, haze and sky. Symbols, labels, beams and lines lie on top as before. In Fair and Strict only your own units are the game's models; contacts keep Sensor View's at the map's spot, and land sites, flames and wakes of others are left out. Land the game has not loaded is painted in the game's colours.
- **World brightness** (behind its gear): Plain, Brighter, Bright, Night. The water mirrors a dark sky (the game's pale one made it white at low angles).
- Seen from below: units only, no water or ground in front of them.
- **Invert tilt** (off): the middle drag tilts the map the other way.
- API 17: a camera view's `World`, `WorldUnits`, `WorldBrightness`.

## 2026-12-24 (fix: the game's own picture got darker)

- **Fixed**: every time Sensor View was switched on and off, the game's normal picture came back darker, and stayed so until the mission was loaded again. The game's soft shadows (ambient occlusion) were applied once more with each switch. Runner.OnPreCull: effects are switched off before their drawing commands are taken.
- Map, terrain warning: close in, hatching no longer hangs over the sea (it is cut where the painted ground ends).

## 2026-12-24 (map: terrain warning, Cheat orders)

Sensor View Map (to-dos 171, 167). Needs this Sensor View (API 16).

- **Terrain warning** (on): with your own aircraft or helicopter selected, land as high as it flies or higher is hatched red; with a submarine, water shallower than it is deep. Follows height and depth; the ground is not painted again. Colour, thickness, spacing and opacity: `[Values] TerrainWarning...` in local.sensorview.map.cfg.
- **Attack undetected units** (on, Cheat only): an attack order on the map takes units your side has not found. The target stays unknown to your side.
- **Ignore sensor range** (off, Cheat only): units fire on your order without a sensor that reaches the target; the weapon's own range still counts. Missiles that need guiding are guided all the way (user: yes); chaff still works on them.
- API 16: `SensorViewGround.Over`, drawing on a map's ground.

## 2026-12-24 (new settings menu)

The layout the user made in the menu editor, built into the game (user: "okay, implement ingame"). An old settings file is taken over once; a copy stays as `*.before-menu-2026-12-24`.

- **Menu**: tab "World view" in place of Tactical view, choices with long lists as drop-downs, every mod a section that folds, in two columns.
- **Standard looks**: CPU style "Night edge", Plastic style "Glassy" (see-through from the front surface only, aircraft too; "Aircraft solid" is a switch).
- **Labels**: Compact is gone (now Full), the classic look is the switch "Classic labels" in Developer cut; new "Overlapping labels" for when Group units is off.
- **Surface search**: Slice or Full cone. Fan and Sea skimmer are gone.
- **Ship wakes** on / off: always for own and allied ships, for others while tracked. **Cavitation** and wakes are two switches.
- **Colours**: shells, CIWS rounds and fires have the game's own; gun aim crosses and dipping sonar have a colour to choose.
- **Sound**: "Keep the minimum volume when zooming out" in place of Fixed volume.
- Removed: the velocity line in front of units (the short needle in the symbol stays).
- **Sensor View Map 0.3** (was "Sensor View - Map"): 25 settings follow Sensor View or go their own way (button "SV" / "Map"), difficulty always follows. The map windows' own menu has "Follow Sensor View".
- API 15 for add-ons (EXTENSIONS.md). Older add-ons still load.

## 2026-12-24 (Euromod: decoys, laser, Trident, launches)

With the Satellite / Euromod addon 1.1 ticked (user: "fix all, besides spider"). The core only asks, the addon answers (API 14).

- **Flying decoys** (Nulka, 3DDS) are powered decoys: diamond, "POWERED DECOY", trail, and their model from close up. Before they were taken for a chaff cloud and not drawn at all.
- **Laser guns** (HELIOS) draw an even beam: white core, laser colour, soft rim. Before: gun shells with smoke puffs.
- **Trident bus**: "Warheads away" once its warheads are out, and no end mark for the empty bus. Each warhead has its own.
- **Map, planned attack**: the first part of the line follows the missile's own launch control (straight up, tip over, hand-over). In the first 600 m at most 1-20 m off, without it 2-158 m (nine upright launches; ESSM and CAMM were as good or a few metres better without).
- Map: the turn rates and the ship size of the planned path that the game has only in its own code are read from that code at the start (user: "no hard coding"), no longer copied. If one cannot be read, the old number is used and the log says so. GameCode.cs.
- Map: the planned path no longer stops after 1,500 steps or 1,800 s; the longest flight time in the missile's own file counts. A Trident's line ended in mid-air 22 nm short of its target, and a Tomahawk's would have ended after about 600 s of flight. Built, not yet seen in the game.
- Open: a Trident's first 600 m on the planned line are 95-251 m off with the launch control read from the pack (2-32 m without it).
- New mission: Sensor View Euromod / Euromod in Sensor View (user missions; copy in missions-euromod).
- Left as it is (user): the SeaSpider anti-torpedo torpedo.

## 2026-12-24 (cleaning up)

- **Developer cut, new**: Extras with "A label for every contact" and "Shock cones", and "Compass letters" under Range rings (user: "anything that can be put in dev cut?"). The first two were settings without a row.
- General > Keybinds: Next preset.
- Removed, no longer used (to-do 5): some 15 functions (old label icon, target cone, tracer streak ...), 21 menu texts, the colours LostLink, WakeBubble and Terrain. Test files of the last weeks are out of the installed folder.

## 2026-12-24 (Custom, your own difficulty)

- **A fourth mode, Custom** (user: "make a custom difficulty for player to free pick"): Tactical view > Contacts > Visibility. It begins as Fair; each rule has its row: undetected units and weapons, others' sensors and
  guidance, true positions, heights and depths (fixed / as measured / true), undetected incoming weapons, weapon details, enemies as names only. [Custom] in the settings file; presets keep them.
- **Cheat, Fair and Strict are fixed**: no setting changes what they give away any more (to-do 134). Removed: [Visibility] MapContacts, ContactEllipses, PrecisionMarginNm, FreezeAboveNm and their code; with them Strict could
  be made to show true positions by editing the file. Nothing else changes: the old and the new build ran side by side in one game, 159,000 values in the three modes, no difference.
- One place decides what may be shown: ViewRules.cs.

## 2026-12-24 (values in a file, nine new settings)

- **The numbers and colours that are a matter of taste are read from a file** (user, to-do 151): `BepInEx/config/local.sensorview.values.cfg`, about 55 values, each with what it does, its default and its range. Read at the
  start and again two seconds after you save it, also in a mission. Mod and game updates leave it alone; a value you never changed goes along when a later version has another default. An unreadable one is named in the log
  and its default is used. With the file as it comes nothing looks different. Values.cs. The map's own: `[Values]` in `local.sensorview.map.cfg`.
- **Presets and Colour presets are at the bottom of the menu, on every tab** (user), in no category: pick with the arrows, Load, Save, Delete. Yours are kept in `BepInEx/config/SensorViewPresets`, which updates leave
  alone. A preset has every setting of the menu but colours, keys and other mods' settings (so not the map's either). The block under Appearance is gone. MenuPresets.cs.
- **Reset the values file**: a button in the menu (Mods, Files); Reset everything does it too. The map has its own under Look.
- **New rows in the menu**: Text size of labels (their symbols grow along, drawn sharp at every size), Aircraft of unknown height at, trails: Shorten from and Stay after the end, wakes: Dot size, gun rounds: Smoke puffs (how long, colour). Map: Text size,
  Group munitions closer than, Mouse speed for turning and tilting.
- **Map: as many windows as you like** (user), no longer four at most. Each is one more picture to draw.
- How long a contact stays exact and how near untracked missiles show can only be lowered in the file: more would show what your side does not know.
- For modders, API 14: SensorViewCameraView.TextSize, GroupWeaponsWithinPixels.

## 2026-12-24 (made to last through game updates)

- **A game update that renames or removes something costs one detail, not the whole view** (user): the code that gathers the contacts is split into small guarded parts. With six game members taken away as a test, the
  old build showed nothing at all, this one all units and weapons (chaff, decoys and guidance beams were missing). Without an update nothing changes: both builds ran side by side in one game, 765,000 values compared, no difference.
- **Map: an error of ours can no longer stop the game's own map screen**; what the map lacks after an update stands in the Problems card.
- **Patches go in one by one, and only when they fit the game**; before, one that failed kept up to six others out.
- **More detailed error log** (user): what failed, what the game has instead of a missing part, mission time, followed unit, the versions of game and mod; every different error once in full, then counted.
- **Air bursts are drawn as large as the game (0.9.3) makes them**: twice the fuse's distance, unless the weapon's file says another. It was half of that.
- **Removed: Iowa surprise and the Iowa's guns** (user). Sensor View changes nothing in the gameplay any more. Also removed: the old top view window ([TopView], the map addon took its place) and the unused code of the "?" pictures; about 3,100 lines.
- SATCOM is known by its name, no longer by its number 4, which a later game version may use itself.
- For modders: API 14, SensorViewApi.LogError and MembersLike. `SensorViewSettings.Preview` does nothing any more.
- Own tool: tools/update-check.sh tells after a game update what no longer fits, without starting the game.

## 2026-12-23 (search slice, topographic map)

- **The search area of a missile at ships is a slice** (user, to-do 165): four flat sides running together at the seeker, cut there as its face is, and at the end of its range one curved wall standing on the sea, all in
  one colour. The wall is as high for every height, so a high flier's slice slants down and a sea-skimmer's lies flat. The new standard of Surface search (who had the old standard is moved once); the other shapes stay
  as choices. The same on the map for a planned attack. SearchSlice.cs, SensorViewApi.SearchSliceOf (API 13).
- **Map: terrain colours "Topographic"**, with the looks and settings of the R.A.T.S. Topographic Map by Lukas Struckl (Ratte), version 1.6.2 (MIT), whose author gave permission on 2026-12-23: 19 looks and our own
  "Cold", hill shading, colour strength, contour steps, a chart's safety depth, and look files (same format and folder as theirs: BepInEx/config/SeaPowerTopo/themes). The standard stays Sensor View's. src/Topo, TopoPaint.cs, map TopoFile.cs.
- Choices with more than eight values are stepped through with < and > in both menus.
- **The topographic looks in the view in the world too** (user): Appearance > Land and sea > Terrain on Topographic has "Topographic look" (the 20 looks and Own file), with colour strength, a chart's safety depth and Look as a
  file. "Standard, night" is what it was and stays the standard. Light, shadows and contour spacing are Sensor View's. TopoShade.cs; the list and the own file are one for view and map (SensorViewTopo, API 13).
- **Map, attack being aimed: the line ends where the seeker comes on**, from there its area is drawn (user); on from launch: no line. A weapon without a seeker area keeps its whole line.
- **Fixed: the planned seeker looked out level instead of down at the target** when the target was nearer than 2 % of its range (user's picture: 2 nm from a ship, from 17,800 ft).
- Fixed: drop lines went on below the ground; the line to a target stayed after the target was gone. Topographic looks on the map have a grain and are sharper. Colour presets are back (Appearance).
- Looked at the Topographic Map's newest version (1.8.1): its looks are the same to the byte as 1.6.2's, so 1.6.2 (MIT) stays.

## 2026-12-23 (evening playtest, to-do 164)

- **Map: a line from each missile and torpedo to its target** (user: "there is no green line"), as on the game's map; under Guidance lines. Marks.Targets.
- **Map: an enemy's trail is at its height** where the game's map prints one, no longer on the sea under it (Trails, Views.KnownHeight).
- **Bombs that only fall and unguided rockets of others are their model only in Fair** (user): the game's map never shows them (Runner.NoSign). Grouping also counts bombs and rockets.
- **End X marks are never merged**: each weapon has its own X and text.
- **Map: no second copy of a course on the sea** below the one at its height, nor of an attack's line.
- **Map: the centre dot and its ring are blue, and stay on, while the view or the dot is under the sea** (user), and the map leans at most 5 degrees past level (95 from straight down to either side, 190 in all).
- **Cheat mode: no error ellipses on the map.**
- **Side colours as in the game**: green is neutral; allies have your own colour, the "Friendly" row is gone. A neutral colour that was still the old gray changes by itself.
- **Buoy labels in the label styles** (range heard, range pinged, time left, side of the layer), and **Sonobuoys: Off / Symbol only / With labels**, for the view and for the map each. Another side's buoy has no cable any more (to-do 141).
- **A submarine your sonar holds closely (within half a mile) is drawn at its depth**, with the depth on its label, no longer as a column (user: "at some point sonar should be pinpoint"). The depth is the game's own estimate. Fair only.
- **Fix: cavitation was invisible** (to-do 101): the game's bubble material has a tint with alpha 0, which was taken over; and just above the water it was left to the game, which shows it only from below.
- **Map: detail of the game's ground**, a slider (1 to 8) for the terrain "As in the game": the game knows what grows only every half mile. Cover.Paint.
- **Check mark: the time before it is the game's own number**, with its tenths and below zero (Reaction).
- **Map: the black letters of buoy drop points are white.**
- **Map: the line from a weapon to its target goes when the target is lost** (user); it never showed more than your side's own track.
- Topographic looks: a fine grain in the relief between the game's heights (half a mile apart), as Sensor View's own look has; close up they looked blurred.
- **Fix: the line down from a unit ends on the ground** over land, no longer at sea level below it; a tank or site has none (user). View and map, waypoints too.
- **Colour presets are back** (user), under the colours in Appearance: the standard colours, palettes of addons (colour-blind), your own saved ones.
- **Ship wakes: Off / Hunted ships / Every ship** (user). Every ship: recorded from the moment it is chosen; another side's only while your side has a fix on the ship. For the view and the map. Runner._wakeLog.
- API 13: SensorViewCameraView.Buoys / BuoyLabels, SensorViewGround.Source.Finer.

## 2026-12-23 (every symbol, group labels, one rule each)

- **Grouping merges labels only** (user: "symbol should still draw even with compression, only label is compressed"): every unit and missile of a group keeps its symbol, in the view in the world and on the map, and can be clicked.
  The label says how many: "Test Formation (4)", "Ticonderoga +3", "8x SS-N-19". The small number beside the symbol is gone.
- **The label of a group is in its middle** (user, of one at the first of eight): on the map at the missile nearest to the middle, in the view in the world at the right of the group, level with its middle.
- **Fix: a small black arrow on the map** (user): the game's mark for the free camera, which shows on our dark ground only over a beam. Hidden while our map is shown.
- **Height on the map is Ctrl + mouse** (user): hold Ctrl and drag, left or middle button, to move the centre up or down. A drag without Ctrl moves over the sea only; near level it used to change the height too.
- **Smoother map when zoomed in** (user): the game rounds places to steps of up to about half a metre, several pixels close up; the map now works them out exactly (Game.ToWorld / ToGeo). The wheel glides to its zoom
  and loses no notch of a fast turn (Skin.ZoomBy); a followed unit is kept to a twentieth of a pixel, not half of one.
- **Fix: bites flickering out of the planned seeker cone on the map** (user: "random pulsing eating in radar cut"): the cone of a low missile is now cut as one solid by the sea and by its ceiling, no longer ray by ray
  (Marks.Cone); for a ship the cut is the sea, not the ship's own height.
- **The map no longer has rules of its own where Sensor View has them** (user): who belongs to a formation (SensorViewApi.FormationOf), and the look of the seeker cone while an attack is planned: colour, strength, on / off and
  the low fan of missiles at ships are the user's cone settings now, as for the missile in flight (SensorViewApi.PlannedSeeker). API 12.
- New test mission "SV 25: Checks 127 to 158" (SensorViewTests), loaded and tried in the game.

## 2026-12-23 (volume, window record)

- **Minimum volume and Fixed volume** (user), in General, Measurements and sound; they replace "Keep sound when zoomed out" and "Listener distance". For the unit the camera follows, in percent of its loudest. Minimum (20 % as
  standard, about the old 300 m): never quieter, however far you zoom out; 0 = as in the game. Fixed (off as standard): always this loud, near or far. Old settings carry over. SoundListener.DistanceFor. Measured in the game.
- **Map addon: a record of windows that do not appear** (user, of the Flight Deck: "attach debugger"). A window that is off the screen, has no size, is hidden or lies wholly under another, or whose button is clicked over and
  over, is written with everything about it to `BepInEx/SensorViewMap-windows.txt`, which stays after a restart. Off the screen, without a size or not made at all: it is also opened anew. Windows.Record.

## 2026-12-23 (Plastic, other mods' sky)

- **Plastic is the standard model style** (user), no longer Holographic. A style already saved in the settings file stays.
- **Fix: with the Euromod Anchorchain Expansion Pack the game's sky and clouds showed in the view.** The pack turns the main camera back to the sky before every frame and draws with passes of its own. The view sets its camera up
  after every other mod now and leaves such passes out while it draws (any mod's); hybrid view keeps them. Runner.StayLast, TakePasses, GivePasses. Seen in the game on a hidden display, with and without the pack.
- Checked with a real Euromod missile: an RBS15 Mk3 is labelled SATCOM.
- Pictures for the add-on pages and the map tilted at 60 and 45 degrees: `screenshots-2026-12-23-addon-pages/`.

## 2026-12-23 (diamond)

- **Sensor View's sign is a hollow diamond** (user). On the tool bar of the tactical display it stands in place of the letters "SV", in the colour of the other signs there. WindowMenu.Diamond.

## 2026-12-23 (button under water)

- **Fix: the Sensor View button was nearly invisible with the camera under water.** The game's second camera lays its haze over the finished picture there, the button with it. While that camera is on, the button is drawn after it by
  a camera of its own, still under the game's windows. Runner.PlaceLate, DrawControlsLate. Checked in the game on a hidden display: deep, at the surface and above it, view on and off. Pictures: `screenshots-2026-12-23-button-tilt/`.

## 2026-12-23 (wakes as dots)

- **A ship's wake is a row of dots, as on the game's own map** (user, with a picture of it: "maybe just do dots for wakes, matching ingame"): one solid round dot for each wake bubble, 3 pixels wide at any distance, in the
  ship's colour, without fading. In the view in the world and on the map. The band, its ticks and the torpedo's swing lines beside it are gone, and so is the colour "WakeBubble". Still only for a ship that a wake-homing
  torpedo is running at. Looks.Wake, Scene.DrawWakes.
- Test command `wreck <type>`: a ship burns and sinks at once (QA.Wreck).

## 2026-12-23 (heights in Fair)

Installed 2026-12-23, checked in the game on a hidden display (drawn against real places in the state dumps, pictures beside the game's own view), not seen by the user yet.

- **Fair: enemy aircraft and missiles are drawn at the height your sensors have measured** (the one the game's map prints), no longer all at a made-up 5,000 ft (user, with a picture of SS-N-12s: "seems like fake
  position is an issue"). Never measured: that of another missile of the salvo, else 5,000 ft as before. The label says the altitude when it is measured. Strict stays as it was. Runner.DrawnHeight.
- The contact you follow has its symbol, label and trail where its model is.
- **A destroyed ship is a full track** (user: "dead is full track"): hull, label, symbol and fires at its real place. The game loses the track of a wreck; label and fires stayed where that happened while the hull drifted on.
- **Fair: a munition your side has not detected is its model only** (user), at its real place: no symbol, label, speed, trail or drop line; those come with the first detection. Before, missiles at your aircraft, every anti-air
  missile and the undetected rest of a salvo had all of it. Seeker cones stay. A torpedo nobody has heard is not shown at all, as before.
- **Fix: tall red flames on burning ships that the game does not show.** The game's fire effect has a flame layer whose renderer is off ("fireemitter"); Sensor View drew it all the same. Scene.GameParticles.
- **Fix: lines to a missile of a salvo that your side does not track at the moment ended at its real place**, in the empty sea under its symbol.
- **Fix: an enemy's chaff clouds were drawn on the sea in Fair** when your side's map held them (a surface track to the game); they hang where the game has them now, several hundred ft up.

## 2026-12-23 (map, from a playtest)

Installed 2026-12-23, checked in the game on a hidden display (drawn against real places in the state dumps, pictures beside the game's own view), not seen by the user yet.

- **Fix: contacts marked neutral, or that had said who they are, vanished from the map**: the view in the world's side and kind switches (Neutral, Air, Surface ...) emptied the map as well. The map keeps every contact now.
- **Munitions are grouped by chain** (user: "x nm away from cluster counts as being in cluster so literally it can count straight line as one cluster"): each only has to be close to the next one, not to the first, so a
  long line of missiles has one label ("28x AGM-84C"). Map setting "Group munitions within", 2 nm as standard; never less than 60 pixels nor more than 200, so zoomed in they part. LabelField.Chains, checked offline with
  tools/LabelTest (salvo-line).
- **Formation lines on the map**: a thin line from each unit to the leader of its formation, yours and your allies'. The game's own went away with its labels. Setting "Formation lines" (Look).
- A label always stands at the right of its symbol, level with it; no longer above or below it.
- The waypoint times of a unit go when it is no longer selected on the map, as its course does.

## 2026-12-23 (terrain without data)

- **Fix: a pale slab with a jagged edge at the surface, far from the mission's map centre** (seen by the user in a picture of "Strawberries Can Kill", whose ships start 11,500 nm from it). The game has heights
  only round the map centre; the terrain it loads beyond that lies at 0 ft everywhere, and was drawn as a sea bed right under the surface. Such terrain is left out now (Terrain.NoData).

## 2026-12-23 (grouping switches)

Installed 2026-12-23, checked in the game on a hidden display, not seen by the user yet. Pictures: `screenshots-2026-12-23-grouping/`.

- **Group units and Group munitions, each with a switch of its own for the view in the world and for the map** (user: "separate switch for each").
  - View in the world, card Labels: *Group units* is new (off as standard, [Display] GroupUnits): your own and allied units of one formation whose symbols overlap are one symbol with their number, as on the
    map; not those that show as their model. *Group munitions* is the old "Group missile salvos".
  - Map, Look: *Group units* is the old "Merge overlapping symbols"; *Group munitions* is new (on as standard, as it was): missiles and torpedoes of one kind close together share a label, or each has its own.
- API 11: `SensorViewCameraView.GroupWeaponLabels`.

## 2026-12-23 (ship wakes, satellite symbol)

Installed 2026-12-23, checked in the game on a hidden display, not seen by the user yet. Pictures: `screenshots-2026-12-23-wake-satcom/`.

- Ship wakes had a new look for an hour (soft foam with arrows); taken back the same day (user: "revert the wake look"): the band with thin borders and ticks as before.
- **Fix: the wake of a narrow ship, or in a rough sea, fades out to its end** instead of breaking off at about a third of its brightness: its bubbles live shorter than the standard time. Runner.CollectWake.
- **Satellite link: a receiver's dish as its symbol** (user's pick) in the label styles Symbols and Symbols only, in place of "SATCOM" / "satellite link"; the missile's seeker follows it when it is on. It is in the Euromod
  support addon, not in Sensor View itself.
- **Extension API 11**: `SensorViewModule.GuidanceSymbol` - an addon gives its own label symbol for a guidance state (EXTENSIONS.md).

## 2026-12-23 (README.txt)

- A README.txt in the mod's folder says the mod is open source and links to this repository, so nobody (people or AI agents) has to decompile the dll.

## 2026-12-23 (map: radar warnings in 3D, free pivot)

Installed 2026-12-23, checked in the game on a hidden display, not seen by the user yet.

- **Radar warning and jamming signs on the map are solid now** (user: "RWR is still in 2d so it can be invisible when turning sideways"): a cone and a horn along the bearing instead of the game's flat signs,
  which became a line when the map was tilted. Straight from above they look as before, the cone a little wider. Marks.Warnings.
- **The map tilts all the way** (user: "give me more pivot freedom, going down terrain even"): from straight down through level to straight up from below; it stopped at 10 degrees. From below the sea bed hides
  nothing.
- **The point the map turns about can leave the sea**: Ctrl + middle drag (or Ctrl + Alt + left) takes it up to 100,000 ft or down to 36,000 ft under the sea; while it moves its height and a line to the sea
  are shown. The compass button puts it back on the sea, north up, straight down.
- Dragging the map when it is nearly level moves it up and down with the mouse instead of racing over the sea. The near half of a wide, flat view is no longer cut off, and the sea grid no longer fades out in it.

## 2026-12-23 (CPU model style) — Matte, like War Thunder's sensor view

Installed 2026-12-23 05:56, checked in the game on a hidden display; the look approved by the user from pictures (`screenshots-2026-12-23-cpu-style/`, the last state in `4k/`).

- **The CPU style is matte now** (user, with five pictures: "right now it is just slightly better plastic look"): a light that stands still in the world like a sun instead of going round with the camera; each
  surface its own tone, near the full side colour toward the light and about a third of it away from it, with a faint light from below so the shaded side keeps its shape. No rim light, no
  surface glow. Solid: at the 30 % opacity all styles shared it was mostly the dark behind it, so it has an opacity of its own (100 %). ModelShade.Shade.
- **A thin bright line round the silhouette** ("Outline"). The surface itself is plain: panel lines and markings from the model's paint were in it for an hour (05:47) and taken out again (user: "I
  think the surface detail should be removed").
- **Fix: dark smudges on noses, wing tips and corners in the CPU style.** Which way a surface faces was worked out from the triangles; those lying inside a nose or a corner pulled it off. Now the model's own
  values are read, also from locked models (MeshReader.Data.Normals), and only a sheet clearly seen from behind is turned round.
- **All of it can be set** (user: "with settings rather than one look, that one look is default"): new rows under Style, CPU: Outline and its thickness, Light stands still, Light from below, and the
  style's own Opacity, beside light angle and height, softness, shadow brightness, glow, highlights, sheen, rim, contrast and saturation. [Models] ShadeOutline, ShadeOutlineWidth,
  ShadeLightFixed, ShadeBounce, ShadeOpacity.
- Values in a settings file that still have the old defaults go to the new ones once, changed ones stay (MenuSettings.NewCpuLook). The model style chosen stays.
- With the light standing still a model is shaded again only when it turns, not whenever the camera does. Near a ship 8.4 ms a frame, Holographic 5.1.

## 2026-12-23 (to-dos 147, 148, 150) — Towed gear is its wire and its model, crowded trails fade sooner, cones without glow

Installed 2026-12-23 05:13, checked in the game on a hidden display, not seen by the user yet. Pictures: `screenshots-2026-12-23-gear-trails/`.

- **Towed gear** (user: "draw the model, but it glows, same color as setting"; "no more pulsing"; "drop the pyramid, the circles, the whatever towed had besides the wire"): a towed decoy, MAD bird,
  variable-depth or dipping sonar is its wire and, at its end, the game's own model of it glowing in its colour from the settings, with its label. True to size, but never shorter than 26 pixels: a Nixie
  is 6 ft long, so before one saw the stand-in marks nearly always. Gone: the pyramid, the array's circle, the triangle, the capsules, the wash bubbles with their setting ("Show wash",
  [Weapons] TowedDecoyWash) and the pulsing rings, also those of decoy torpedoes. The magnetic detector in an aircraft's tail has no wire or model and keeps its mark.
- **Crowded trails fade out sooner** (user: "maybe it goes out faster the denser there is"): up to four trails side by side on the screen keep their whole length; with n of them each keeps 4 / n of what
  it has flown, a little fainter, and those that end together are gone sooner too. A pod of Zunis is a row of short dashes now, not a solid band. Per picture, so a map has its own. "Shorten crowded trails" (Trails' gear) switches it off. Trails.MakeRoom.
- **Seeker cones without a halo**: "Soft glow" under Seeker cones, Shape. The beams' own switch and its width and strength stay as they were. [Menu] ConeGlow.

## 2026-12-23 (to-dos 153 to 156) — Noise only by sound, the crew's tick, the game's own terrain, label style in reach

Installed 2026-12-23 04:43, checked in the game on a hidden display, not seen by the user yet. Pictures 19 to 23 in `screenshots-2026-12-23-map/`. View in the world and map alike:

- **Fix: a contact's noise shows only while sonar holds it** (user: "aircraft that detected ship is not supposed to know its noise"). Once heard, a ship kept its last noise level as long as
  anything held it, radar included. Now it goes half a minute after the last sonar track. "Cavitating" too needs passive sonar; an intercepted ping only tells of the ping. Runner.AddOne.
- **The command structure delay of the game's chart, the (✓)**: behind a contact's name, for the selected unit - a tick once its crew may engage it, an hourglass with the seconds left, an hourglass alone
  while others come first. In every label style and on the map's one-line labels. "Crew reaction" (Labels) switches it off. The map's whole labels no longer say it in words. Reaction.cs.
- **Terrain as in the game**. Map: "Terrain colours" (Look): grass, forest, fields, towns, rock, lakes and snow where the game has them, in its colours for the region and season; "Brightness of the
  land" at 100 % is as bright as there. View in the world: a fifth choice for Terrain (Appearance): the game's own ground without its haze, over a dark sea. Both keep the old look as standard.
- **Label style** stands first in the Labels card whatever the labels are set to, and has a key: "Next label style" (General, Keybinds; none set).

## 2026-12-23 (map windows) — The map is a real tactical display, sharp ground, and layers for a plain 3D map

Installed 2026-12-23 04:27, checked in the game on a hidden display (two missions, all four label styles, the three modes, up to three maps at once, real mouse input), not seen by the user yet.
Pictures before and after: `screenshots-2026-12-23-map/`.

**Map (addon 0.3)**
- **New map windows are the game's own tactical display** (user: "copy exactly how it looks, the frame I mean"): the same frame, tool bar, menu, maximise and close, with every tool, layer and order of
  the original. Up to four, each with its own place, zoom, turn and tilt; what is selected is the same in all. Ctrl + ] opens and closes one. The old window with its own buttons is gone.
- **Sensor View in the menu of every map window** (the three lines): the map on or off, "Open new Sensor View map", "Follow the selected unit" and "Sensor View map settings" - the same headings and rows as
  the Map card in the options menu (Mods). Changed in one place, it shows in the other; both count for all maps.
- **The ground is sharp** (to-do 152): painted as a picture with about a point a pixel instead of one colour every 3 to 8 pixels, from heights that are no longer rounded off. Coasts and contour lines
  are smooth lines. It is there in 0.1 to 0.5 s after a big zoom, before in up to 2.3 s. "Brightness of the land" (55 % as standard) and "Contour lines" (land, sea bed or none) keep it behind the signs.
- **Symbols as large as the signs of the game's map** at every zoom, with stronger lines over a dark edge ("Symbol size"). They shrank with the zoom before.
- **What the flat map tells is there**: ships by name; on whole labels the track number and type, how far your crew has got with a contact, true bearing and range from the selected unit; brackets round the
  unit under the mouse; courses as the game has worked them out, turns and all, at their height; names of zones. The layers "Wingmen", "Sonobuoys" and the texts of the map's own menu count.
- **The map writes in the new label styles** ("Label style", Symbols as standard) whatever the view in the world has.
- **Symbols that overlap are merged as on the game's map** (user: "go look at how game deal with overlapping symbol and do the same"; the game does it with Map Features, Auto Label Placement): units of one
  formation whose symbols touch are one symbol, the leader's or the selected one's, with their number at its lower right and the formation's name on the label. They part when you zoom in (a stack without its leader has its own first unit's name). Yours and
  your allies' only: another side's would give away who belongs together. "Merge overlapping symbols" (Look) switches it off. SymbolStacks.cs.
- **Labels are always at the right of their symbol** (user): level with it, else just above or below; where there is no room, where they cover least. Also in the view in the world with every label on.
- On its tool bar: SV (this map in place of the chart), 3D (straight down or tilted), and a ring that keeps the map on the selected unit until it is dragged away.
- Its 12 **layers** are its own: what is switched off for the view in the world stays on the map, and the other way round.
- Fix: the game's windows share one animation for growing to full screen, so with two maps open the other one was stretched too.

**Sensor View**
- **Layers** (options menu, first block of Tactical view): one switch each for terrain, sea grid, 3D models, symbols, labels, trails, beams, seeker cones, guidance lines, weapon effects, decoys and
  underwater gear. For a plain 3D map in the world - terrain, models and grid, no clouds in the way - switch the rest off (user: "people who just want a 3d map ... should have the in world view though").
  Those with finer settings are the same settings as on their own rows; Symbols, Weapon effects and Underwater gear are new, and rows they cover say "(layer off)".
- Beams off also takes jamming with it. (Jamming keeps its own switch.)
- For addons: API 10 (EXTENSIONS.md) - layers of a picture, painted ground, a camera view's own symbol size, label style, names and rows, buttons in the menu.

## 2026-12-23 (sensor places) — The A-6E's laser came out of its nose

Installed 2026-12-23 02:31, checked in the game on a hidden display (old and new build: the lasers of the A-6E and F-111C, 60 aircraft types with a radar first seen from 10-20 nm, 9 kinds of
ship radar from 30 nm), not seen by the user yet. Pictures: `qa-notes/evidence-2026-12-23-sensor-places/`.

- **Fix: the A-6E's laser beam came out of the tip of its nose** (user) instead of the turret under it. Where a sensor sits is worked out once per aircraft type and mission, from the model, and
  two things went wrong. The game shows simpler models with distance (aircraft from about 0.5 nm), and the A-6E's simpler one has no turret; and one part the game keeps locked was enough
  to give the search for named parts up, even close by. Now the most detailed model is looked at, whatever the game shows, and locked parts are copied back from the graphics card (a few
  frames). Models.DetailedOf, DetailedUnder; Radome.Read.
- Same bug, found by the check of everything that looks at a model once and keeps the answer:
  - **The F-111C's laser** starts at its Pave Tack pod; it started 26 ft ahead of it, under the nose. (The third aircraft with a laser, the Su-24M, has no sensor on its model: unchanged.)
  - **Radar beams of 17 aircraft types** start 2 ft or more from where they did when the type was first seen from afar: Tu-22M2 16 ft, Tu-142M 10, B-52D 9, F-5E 5, F-4E (Iran) 5,
    MiG-28 and SH-2F 4, F-111C and F-4E Kurnass 3 ... Now always as when first seen close by. Types with one model for every distance are where they were.
  - **H-6D**: its radar beam starts at the radome under the nose (all parts of its model are locked).
  - Ship radars and array faces were right already (compared in the game): every dish is an object of its own. Of the ground vehicles only the M51 gun could be touched by it (from the
    files, not seen). They all use the detailed model now too.
- **Fix: the first look at a ship froze the picture** (found while timing the above). The outline lines of each part are worked out once, when it is first shown, and that was done with a key that
  puts nearly all edges of neighbouring points into the same few slots. Eight ships of one test mission, near and at 1.6 nm, in the game: 7.1 s in all before (27 parts
  held a frame up, by up to 0.86 s each), 0.6 s now (worst 0.07 s); the Slava alone 2.4 s before, 0.12 s now. The lines are the same (33 hulls compared). ModelEdges.Build; the same key in ShapeCore.Prepare (B-52 99 ms, now 3).
- With it: a fuselage that is open for a weapons bay (Ko-45) was measured 0.29 m high, so a 3 cm step under the nose passed for a radar bulge. ShapeCore.Profile.

## 2026-12-23 (land sites) — The last two of the evening's list: Plastic hid the launchers, the SA-5 was a slab

Installed 2026-12-23 00:45, checked in the game on a hidden display (the same pictures with the old and the new build), not seen by the user yet. Numbers 2 and 3 of
`qa-notes/CODE-READ-2026-12-22-evening.md`; pictures in `qa-notes/evidence-2026-12-22-evening/after-the-fixes/` (02 and 03).

- **Fix: in the Plastic style a land site's ground covered its launchers, trucks and roofs** (2), and anything else in front of it: hangars, fuel tanks, aircraft on the base. The camera draws
  Plastic models before the terrain, and their depth was wiped together with the terrain's. It is laid down again before the ground is drawn, canopies included, only when a site is in the
  picture. Models.LitDepth.
- With it: **Draw edges "Always" in Plastic** no longer draws the outlines of the far side through the model.
- **Fix: the SA-5 site was a solid slab in the side colour, 4,850 ft wide** (3), in the 3D view and on the map, with Detailed land sites on or off. Its ground is a flat square, but one stray
  triangle floats 62 ft above it, so by its box it was too tall for ground. What is ground is judged by the surface itself now: a broad part, nearly all of it level, without walls, at the
  site's height. Models.IsGround (was IsGroundPlate), still by shape only: no names, and not the game's ground shader either, because ports draw gravel heaps with it.
- With it: **the NATO early warning station** was a slab too (1,860 x 1,450 ft; its ground lies over a low hill). And **blast walls** (two Soviet air bases, Pebble Island), **barrels
  and lamps** (Pebble Island, Goose Green) counted as ground: painted flat, or missing with Detailed land sites off. They are models again.
- New `tools/survey_land_sites.py`: puts all 160 fixed sites of the base game together from its files and lists what the rule takes as ground (84 of 2,301 parts, no wrong one).

## 2026-12-23 — Label styles: short labels, in words or symbols

Worked out with the user in `tools/LabelViewer` (every weapon and unit of the game with its label in each stage). Installed 2026-12-23, checked in the game on a hidden display, not seen
by the user in the game yet. The old label stays the default.

- **[Menu] LabelStyle**: Classic (as before), Labels, Symbols, SymbolsOnly. **LabelRows**: 2, 3, 4. **LabelSpeed**: Speed, Relative, Both. Menu: Labels card, "Label style" and under it
  "Label rows", "Speed shown". Only full labels; survivors, buoys, mines and decoys keep theirs, and so does everything a SensorViewLayout.ini lays out.
- A label is: name (V/R/S/E), numbers, then State | Status. The state is a word. Status is a stack: DL, RC or Wire (IOG only without a link), the seeker by kind (SARH, Laser, ARH, IR, TV,
  ARM, HOJ, ASH, PSH, WH), TRK once a missile's seeker has something, then Jammed, Spoofed, Target Lost, Link Lost, Wire Out, damage in red. Kinds that find the target the same way
  share a symbol. ASH / PSH of a torpedo with both is what it does now (SeekerBase.ActiveMode).
- Pinging puts the active sonar symbol in the place of the noise symbol; emission stands beside the noise. A lost track is "name ()". Failed, wrecked and destroyed: X name and the reason.
  Unguided weapons: the name. A torpedo with no seeker says Cruise to the end. A stage or seeker this version does not know shows the game's own name for it.
- Classic: unguided rockets, bombs and shells had a second row with the relative speed ("RTS: 22kts" under every Zuni of a salvo); now the name only, as in the new styles
  (Layout.cs, [Layout:unguided]). A SensorViewLayout.ini can still add {relspeed}.
- "Sea-skim" only for missiles whose sea-skim leg is at 100 m (328 ft) or lower; SS-N-3 / 3B, AS-2 / 2B, HY-3 and Ikara fly theirs at 985 to 13,200 ft and say "Cruise", in every style
  (Scene.HighSkimLeg, Runner.PhaseText).
- New: LabelStyle.cs, LabelSymbols.cs, LabelSymbolsData.cs (written by `tools/LabelViewer/export_symbols.js` from the viewer's page). TextGL draws and measures the symbols as letters.

## 2026-12-22 (bug pass) — Sliders that let go, beams that gave heights away, and the rest of the evening's list

Installed 2026-12-22 20:43, checked in the game on a hidden display except where it says "built only", not seen by the user yet. The list with causes and pictures: `qa-notes/CODE-READ-2026-12-22-evening.md` (its 2 and 3, land sites in Plastic and the SA-5 slab: fixed the night after, entry above).

- **Fix: menu sliders and number boxes let go at the default value** (dragging stopped after one step, typing 85 gave 8). The reset arrow came and went before the slider and
  took its place in Unity's control numbers; it is always asked for now. OptionsMenu.RowBody.
- **Fix: the Menu size slider threw the menu between 50 % and 200 %.** The menu takes its new size when the mouse or the box is let go, and never grows wider than the screen; Enter
  ends typing in any box. The menu's search shows "Search" / "Tracking" over the seeker switches it finds.
- **Fix: flight distance on weapon labels** ("T45s D0.0nm") is the game's own count since the launch, no longer added up from the first frame the view drew the weapon. Guided bombs, which
  the game does not count: straight from the release (seen 2026-12-23: a Walleye and a GBU-24, right to 0.1 nm).
- **Fix: a colour of its own for the sonar seeker made torpedo cones vanish.** The cut at the sea goes by the kind of seeker, not by its colour. Scene.SeaSide.
- **Fair: beams, cones, jammer and salvo lines start and end where a contact is drawn** (user: "fix all"). They ended at the real height, up to 28,000 ft above a symbol at the map's
  5,000 ft, and gave it away. A followed contact's model stands at its real place: they end on the model; in
  hybrid view at the real place, where the game shows its own model. Scene.LinkEnd, DrawnOff.
- **Fix, Strict: your own missile's cone vanished on the way in** (at 5.5 nm for a target at 33,000 ft). Scene.InSeekerView.
- **Fix, Fair: an enemy torpedo at the ship you follow showed its plan** (seeker-enable point, search pattern), and an enemy decoy torpedo pulsed as a decoy before it was identified
  (that part built only: no enemy fired one in the test).
- **Guidance lines "Selected"** is the selected or followed launcher's only. The rule of 2026-10-27 (every anti-air missile's while the game's Hide unidentified in 3D is off) is gone;
  "All" shows them.
- **Seeker cones "Search"** shows a wake homer's ring while it has no wake, "Tracking" once it is on one.
- **Radar antennas on land sites** in the side colour (they stood nearly black). Cut-out parts up to 60 m wide are equipment, wider ones fences. Models, Cache.Lattice.
- **Trails**: other sides' start over whenever the view mode changes (from Fair to Everything each aircraft kept a tall line from the map's 5,000 ft up to its real height). Runner.DropLooserMode.
- **Bearing fans** name an identified weapon or unit as its label does, not by its file name (built only: no test mission has such a fan).
- **Removed: Extend grid onto land** (user), with its opacity and colour: 10 ms a frame, 27 with the map open. [Display] TerrainGrid, [Menu] LandGridOpacity.
- **Map**: the 3D models switch of the Sensor View menu no longer takes the map's models away; a tilted map that is closed and opened again has its waypoint handles in place at once; no
  second line beside other sides' aircraft on the tilted map, and their trails end under them; no "5 nm" texts without range rings; Shift + middle drag moves the map in its own
  window too.
- PW-Mk1 Kola Strike mission (its own mod): three guns stood on the floor of the fjord, five of the twelve moored ships and all three submarines on land beside it (Oscar 168 ft up).
  The generator read the ground 1 km too far east; it reads the game's own place now (`PWMk1/tools/game_dem.py` blend), 18 units moved.

## 2026-12-22 (installations) — Land sites with their roads and runways; the cone over a whole base again

Installed 2026-12-22 ~16:58, checked in the game on a hidden display (PW-Mk1 Kola Strike: SA-3, SA-2, air base, port), not seen by the user yet. Pictures and
the measured widths: `qa-notes/installations-2026-12-22/`.

- **Detailed land sites** — **[Models] LandSiteDetail** (default on; menu: Detailed land sites). Fixed land sites show their ground (roads, pads, aprons, runway
  markings), fences, lattice radars and building textures from the game's own textures; buildings stay in the side colour. General rules, no unit or part names:
  ground = a broad sheet, flat for its size, at the site's base height (Models.IsGroundPlate, was a check for "decal" in the material name); its picture = the
  material's colour texture (Models.PictureOf). Off: as before. SkipLandGroundPlates only counts while it is off.
- **Fix (regression): a cone over the whole installation.** An airbase's runway is one hit box as long as the base and several target points belong to it; the cone
  ended as wide as that box (large PVO air base: 1,344 m radius, now 34 m). A hit box bigger than a part (60 m) now counts by its narrow side. Scene.HitBoxRadius.
- Same bug, other ways in (from the code, not each seen in game): a weapon with an empty target point (bombs, short-range weapons) took the whole site; an anti-radiation
  missile could take 5 % of the base as the radar's size (ground radar rule of 12-16); radar, CIWS and home-on-jam beams on a site always held the whole site. They now end on
  the point aimed at, a radar beam without one on the target point nearest the radar. Scene.LandPoint / BeamEnd.
- Draw log on: LogOutput.log lists each site's parts ("Site part") and the cone width at each target point ("Land aim").

## 2026-12-22 (simple menu) — The options menu is the simple menu from the menu editor

Installed 2026-12-22, checked in the game on a hidden display (every tab photographed, switches counted on and off), not seen by the user yet. Notes 267.

- **New options menu**, as laid out in the menu editor (layout version 201): tabs Tactical view, Weapons & gear, Appearance, General, Mods, Developer cut. One row
  for all unit / weapon types instead of a copy per type; finer settings behind a gear; the slider on the row's own line. The "?" pictures are gone.
- **One switch, many old settings**: a combined row is a new entry in **[Menu]** (MenuSettings.cs) and is written into all the per-type settings it stands for, at
  the start and on every change. The first start keeps a copy of the settings file (`local.sensorview.cfg.before-simple-menu`), then puts settings without a row back to
  their defaults. Combined rows start from the menu's defaults; rows that are one old setting keep the player's value.
- **New in the view**: label detail Off / Names only / Compact / Full, for units and weapons apart; **Guidance lines Off / Selected / All** and **Beams** each on their own (they
  hung on one switch); seeker cones Off / Search / Tracking / Both with a switch, colour and opacity per seeker type ([Seekers]; empty / -1 follows the shared value); surface
  search as the full cone, a fan or the sea-skimmer strip; gun aim crosses no longer need routes; towed arrays, VDS, dipping sonar, MAD, decoys and cables one switch
  each for every unit; model styles Holographic / Flat / Plastic / CPU (the custom graphics-card shader is no longer used); a key for hybrid view.
- **Hybrid view**: rows it rules out stay in place under a black tint and cannot be clicked. Beam glow is always off in it.
- **Ship wakes** is on / off: only ships a wake-homing torpedo is running at (to-do 145).
- New players start in Fair (was Cheat); a saved mode stays.
- Removed from the menu: menu syncs, presets and colour presets (the preset key still works if set in the file), terrain sun, fair-mode internals, weapon owner filter,
  effects source and tint, Mach vapour cone switch, All on / All off.

## 2026-12-22 (true flights) — The attack preview flies as the missile will

Installed 2026-12-22 14:45, not seen by the user yet. Checked in the game on a hidden display: every missile fired in two missions was flown again by the preview's code and compared (table below).

- **The way a missile takes** is now worked out with the game's own guidance: the stages of its flight, the point it steers for, best loft height, thrust, drag and
  turn limits are the game's functions, only what lies between them is ours (Flight.cs). So a top attack is a dive from its cruise height (user: "some
  weapons ain't right (this one was top attack)" - before, it flew over the target and fell straight down), and weapons of other mods fly as their files say.
- **It ends at the miss**: a target inside the missile's turning circle no longer gets a big loop (user: "extreme case"); the line stops where it passes, red.
- **Cone**: no more straight cut or bright sliver at its far end (user: "why is there a random cut here"). The far end is one surface now, each ray to its
  range or to the ground.
- Worked out eight times a second instead of every picture (about 4-6 ms each time in a busy mission).
- Real against shown, average gap over the whole flight: SS-N-22 0.003 nm over 18 nm, SA-N-6 0.01-0.05 over 19 (its loft within 60 ft), AS-11 0.01 over 26, Harpoon
  0.02-0.03 over 17, SA-N-7 0.02-0.03, PW-Mk1 swarm 0.04 over 18, SM-2 at sea skimmers mostly 0.01-0.05. The Phoenix climbs to the same
  64,800 ft as the real one. Not foreseeable: a target that dodges, a lost lock, decoys.
- Known: the PW-Mk1's Cordium starts in a ring round its target (that mod puts it there itself), so its line from the aircraft is not its real way.

## 2026-12-22 (map, clicks and clean preview)

Built 2026-12-22, installed 13:45, seen by the user.

- **Clicking** (user: "I also have some trouble clicking installations and bases"): a click takes the nearest symbol, else the unit whose label is under the
  mouse; clicking the same place again goes on to the next one there. Also units the game's own map has no symbol for (not found by your side, shown in
  the show-everything mode). Orders and attacks go to the nearest unit the game knows, not to the one whose symbol lies on top.
- **Attack preview** (flight replaced the same day, see above): one line, the way the missile flies: out along the aircraft or launcher first, then round no faster than it can turn, its height and speed
  by the game's estimate (it was a straight line). The seeker's cone is solid, without lines; no fence, no second line on the sea.
- **The game's flat lines of weapons in flight** - the seeker's sector, the line to the target - are gone from the Sensor View map (user: "SV already draws
  them", "the line is also intermittent").
- **Missiles close together keep their own symbols and vectors on the map; only their label is shared** (user: "symbols and vector should not collapse
  into one though, only label do"). Main view: salvo symbols as before.
- No soft glow round beams on maps.
- The wheel zooms about the middle of the map, not about the mouse, in both maps (user: "make everything center dependant"): turning, tilting and zooming all
  hold the same point.
- The dot in the middle shows only while the map is moved, turned or zoomed (user), and fades out after.

## 2026-12-22 (every label) — On the map every contact keeps its symbol and a label

Built 2026-12-22, checked outside the game only (tools/LabelTest: up to 374 contacts, and the user's Kola map with 159 units in three small bases; none without a label).

- **Maps: all symbols and labels, always** (user: "all symbol and labels should be always appearing, and work out which labels to keep due to that
  rule"). Until now a label that would cover another was left out, and a model took its symbol's place. What gives way now is what a label says:
  - the whole label for the selected unit and the one under the mouse;
  - one line for everyone else: the name and the figure that counts - height, a submarine's depth, a missile's time to impact;
  - the name alone where it is crowded; only missiles and torpedoes of one name share a label there ("3x SA-N-6"; user: "only missile / torpedo should be
    grouped"), every unit has its own;
  - a label stands right at its symbol, on the side that is free; where none is, to the right of it over what is there, as all labels of the game's own
    map do, fainter and under the readable ones: zooming in parts them (user, of a first version with lines to labels further off: "not great, maybe
    base it on the actual map"). Nothing jumps: a label stays put while its place is free.
  A type's own Labels switch still turns its labels off.
- Map setting "Whole labels where there is room" (off) instead of "Full labels". Main view: "Show every label, shorter where crowded" ([Display]
  EveryLabel, off) does the same there.
- Editable like all labels: [Layout:short] and [Layout:shortweapon] in SensorViewLayout.ini.
- Everywhere: no "SPD: 0kts   RTS" on land sites that stand still.
- For addons (API 9): SensorViewCameraView.EveryLabel, WholeLabels.

## 2026-12-22 (map in 3D) — Heights for waypoints and attacks, 3D models at every zoom, smooth land, live contacts

Installed 2026-12-22 (tested on the hidden display; not seen by the user yet). Map = the SV button's map and the window of its own (Ctrl + ]).

- **Waypoints of aircraft and submarines** (user: "waypoint for aircraft and subs"): the course runs at the height or depth each waypoint sends the
  unit to, with a line down (or up) to the sea; the waypoint's handle stands there too and is dragged there. The game's note beside each waypoint
  (arrival time, change of height, speed, radar) is back: it had gone with the labels the map replaces.
- **Attack preview** (user: "weapon attacking preview on map"): while a target is being picked, the way the weapon will take, at its height, with a
  fence down to the sea - missiles by the game's own flight simulation (loft, cruise, skim), torpedoes at their running depth, shells and rocket
  torpedoes as an arc, bombs falling. A missile's seeker is a cone from where it comes on to the target, as long as it sees, ending on the ground in the
  patch it looks at (user, of a first version with the flat area raised: "the sensor range estimation is still in 2d mode"); a torpedo's area lies at
  its running depth. Distance and time stand at the target. Green: in range;
  red: not. The window of its own shows all of it now, with the weapon's ranges; before, nothing.
- **Contacts move every frame** (user: "treat everything as constant rather than per tick of map's, except for non fixed location (esm, and stuff)
  units"): in Fair and Strict a contact with a fix (radar, visual) is drawn where it is, on the map with its measured height too; what the game hangs
  on its symbols follows. ESM and sonar-bearing contacts keep the game map's steps. In the main view as well. Setting: "Contacts with a fix move
  every frame" ([Visibility] SteadyContacts).
- **3D models at true scale** (user: first "3d models the render always on", then "make models 3x true scale", then "no make it true scale"): a model
  from 12 px long on (before: 28), its symbol when smaller. Setting in the Map group: Model size (times true size), 1 to 30. The selected unit's
  brackets fit the model.
- **Turn, tilt, pan** (user: "I want to rotate and pan more"): middle drag or Alt + left drag turns and tilts, faster, down to 10 degrees; Shift + middle
  drag moves the map, also from on top of a unit. A dot in the middle marks the point it turns about, with a ring on the sea while turning (user: "a
  center dot indicating the pivot"; "Centre dot" in the Map group). Texts and marks stay upright; units stand at their height instead of lying squashed on the sea.
- **Land no longer pixelated:** smooth heights between the game's half-mile points, and out to 2,400 nm across. In Sensor View's colour steps (user, of
  a first version with colours running into each other: "it's too blurry, I want it to look the same as in the sensor view"), worked out on a grid up
  to four times finer than the 3D terrain's, at its corners: clean edges, no squares. "Stepped terrain bands" off: flowing colours, as in the main view.
- **Settings in the game's own Mods screen** (user: "in mod section, your mod, add menu"): a Settings button in the row "Sensor View - Map" opens a window
  with all of the map's settings and its two keys, without Sensor View's menu (where they stay as well). Same values in both.
- For addons (API 9): SensorViewCameraView.MiniatureOf (model size per object), LengthOf, PixelAt; SensorViewGround.Under, Look.Fine().

## 2026-12-22 (old map off)

- The old top view window is disabled (user: "disable the old map"): it does not open and Alt + the toggle key no longer calls it. Its code stays;
  [TopView] Enabled = true in local.sensorview.cfg brings it back.

## 2026-12-22 (map swap) — The Sensor View map in place of the game's own

- **SV button on the tactical display** (user: "replace the tacmap with that sv map on click"): the chart in the game's own map window becomes the
  Sensor View map, and back. The game's map control stays in charge: dragging, zoom, orders and menus, waypoint handles, rulers and drawings,
  formations, layers and features, full screen, its keys. Sensor View draws the ground, symbols, labels, beams and close-up models; the game's lines
  get its own night colours. Middle drag turns and tilts it; the N button puts it back. Until now the button drew beams on the chart.
- Setting: options menu, Mods tab, Map, "Sensor View map in the tactical display".

## 2026-12-22 (map look) — The map in Sensor View's look, as an addon; the game's selection brackets

- **The map is a Sensor View addon** (user: "just make it a SV mod"): SupportingMods/Map, its settings in the options menu's Mods tab ("Map").
  It still installs as StreamingAssets/SensorViewMap.
- **It looks like the old top view** (user: "I want to look to be on the right, symbols, model only render on extreme zoom"): Sensor View's own
  terrain look (land and depth colours, shading, contours, by the Terrain settings) over the whole window instead of a dark chart; symbols; labels
  as in the main view; a model only once it is 28 px long. On the game's own map (SV button) too: no oversized models over its symbols.
- **Selected unit:** the brackets have the shape of the game's map (22.5 units across, arms a third of the side; they were half as large again
  with arms of 45 %), in the main view and on the map. In the unit's colour: the game's own is black.
- **For addons (API 9):** SensorViewGround - ground of your own in the terrain look, built on any thread; SensorViewCameraView.Ground,
  ModelMinPixels.

## 2026-12-22 (old map, start-up) — The old top view back for comparison, faster game start

Installed 2026-12-22, not seen in game yet.

- **The old top view window and its minimap are back** beside the mod Sensor View Map (user: "gonna need it back for comparison, I don't like the
  view"): **Alt + the toggle key**. Same window, mouse and look as before, titled "(old)", with your old [TopView] settings; without its range
  rings (user: "no more range rings") and without the options menu rows. TopView.cs is a camera view with Plain = true (Views.Map is false for it).
- Sensor View wrote its whole settings file again for each of its 850+ settings at every game start (Keel: "started in 6889 ms", 6.5 s of it
  there). The settings file and the colours file are written once now. Outside the game: 2.7 s before, 0.08 s after, the same file.

## 2026-12-22 (map) — The map is a mod of its own; cameras for addons (API 9, notes 264)

- **Moved out: the top view window and its minimap** ([TopView] settings, Ctrl + the toggle key). They are the mod **Sensor View Map** now
  (SensorViewMap/): a 3D map in one of the game's windows, and Sensor View's beams, cones and models on the game's own map.
- **For addons (API 9):** Sensor View's picture in a camera of the addon's (SensorViewApi.AddCameraView, SensorViewCameraView): which parts are
  drawn, names-only labels, models drawn bigger than life, picking, and a fair rule for tiltable maps (FlatContacts).
- **Terrain islands** (user: "undetected unit should not trigger those renders"): terrain the game loaded away from the camera is drawn only with
  one of your units or a detected contact on or beside it. Before, only pieces touching the main area were drawn - which hid your own units' and,
  over open sea, could take an undetected unit's piece for the main one. The grid on the land leaves hidden pieces out too.
- Never range rings in such a view (user). Explosions are noted while only an addon's camera draws.
- The red "!" for the model shader shows only when it does not load or the game's Unity line changed, not for a patch of the same line.

## 2026-12-22 (later) — Guidance lines start at the sensor, fair-mode leaks, "Wakes of every ship" removed (notes 263)

Not seen in game yet.

- **Datalink and radio-command lines (#127)** start at the middle of the guidance sensor: the dish or director (Cross Sword, Top Dome), the
  array face toward the missile (SPY-1, also when an SPG-62 lights the target), the pod, an aircraft's antenna. A radar with no part on the
  model (the Kiev's Front Door) keeps the middle of the ship. Worked out from the unit's data, no list of ships.
- **Fair:** another side's missile on a precise fix has its seeker cones at its symbol, not at its real nose; without a precise fix it has none.
- **Stricter Balance mode picked:** end X and other sides' trails from the old mode go at once.
- **Weapon data in labels off** now hides the weapon's speed too.
- **Label layouts:** an escaped brace no longer swallows the separators after it.
- **Removed: Wakes of every ship** ([Ship] WakesForAll). Only the wake a wake-homing torpedo goes for is drawn.

## 2026-12-22 — Glow on stacked cones, land-site plates, tank beams, salvo symbols, minimap (notes 262)

Written mostly by Codex workers, reviewed and merged by Claude; builds, PatchCheck OK. None seen in game yet.

- **Glow on many stacked beams / cones (#142):** with 30 or more cones nearly on top of each other their soft halos added up to a solid,
  hard-edged shape, so the glow looked gone. Nearly identical cones now share one halo (with the overlap cap on; FillLayerCap 0 = the
  old way). Also: a target beam no longer switches the glow setting of the shapes drawn after it to another section's.
- **Cone width at the missile (#122):** a weapon whose model gives no width gets one from its frontal area, else its volume, else its mass
  (0.05 to 3 m); the menu's picture uses the same formula.
- **Land sites (#143):** the big flat ground plate of a fixed land site (SA-3 ...) is left out, so the terrain shows - **[Models]
  SkipLandGroundPlates** (default on; menu: Leave out land-site ground plates). The bright blob was most likely the plate's shine; not proven.
- **Tanks with radar beams (#144):** T-72A / T-55M machine-gun mounts were taken for a CIWS with its own radar. A land gun gets a beam only
  from a real radar director.
- **Active-radar missiles (#56, this part only):** after its own seeker is on (RIM-66P, Aster 30) the ship's radar beam on the target is no
  longer drawn for that warning. Linked radio-command missiles (YJ-17 / 20, Tianmu) keep theirs.
- **Chaff (#124 C6):** fast ship chaff is chaff, not a powered decoy (by the ammunition's type, not its speed).
- **Salvo symbols (#130):** missiles of one type and side on the same course, close together on the screen, are one symbol "8× RGM-84D"; zoom in and
  they split. Selected and followed missiles stay on their own - **[Display] GroupSalvos** (on), **SalvoRadiusPixels** (28).
- **Minimap (#121):** the top view window can be a small docked map (Mini / Expand buttons) - **[TopView] Minimap** (off), **MinimapCorner**.
- **"?" pictures (#70):** drop lines, sea bed columns, cavitation, CIWS tracers, trails, front surface only.

## 2026-12-21 (evening) — Top view window (to-do 116; notes 261)

- **Now a tactical map** (user: "it should be like the tactical display map + panning"): flat (no perspective), north up, range rings
  round the followed unit with their distances, a cross on it, N at the top. Drag the picture to pan, **Centre** to follow the unit
  again; the wheel zooms toward the mouse; a short click on a symbol selects it, as on the game's map. <> / >< for the size.
  (The first version below was a perspective view from above.)

- **Top view window** (user: "make the 3d top view too", "a window in the game, separate render window"): Sensor View seen from
  straight above, north up, over the unit the camera follows, in its own window on top of the game. Its own camera renders the same
  contacts, beams, cones, models, terrain and labels as the view (fair rules included), with the main view on or off. Drag it by
  the title; mouse wheel or - / + zooms (how many nm across); Smaller / Larger; Close. **Ctrl + the toggle key** (`]`) or the
  menu (General, after Draw distance) - **[TopView] Window, RangeNm 20, Size 420, X, Y**. Models drawn with game lighting do not
  show in it. Drawn every 2nd frame (**[TopView] EveryFrames**). Fair / Strict: it centres on your own units only (another side's
  track would give its true spot away); clicks and the wheel over it never reach the 3D world or pick a symbol. Not seen in game.
- **Glow on every missile of a salvo (#132, user: "AA-7 got no glow for the 2nd missile and after"):** the later missiles of a
  semi-active salvo have no intended target of their own, so their radar return is drawn by the general seeker branch, which had
  no glow; it has now (also a laser seeker's reflection tube). Installed 20:40.
- **Glow on every beam and cone (user: "the glow was supposed to exist on all"):** seeker tracking, search, home-on-jam and
  receive cones and addon cones glow too, by each section's glow switch (menu row now "Glow round beams and cones"). Glow layers
  are not counted by the overlap cap. A big missile swarm costs more now (thin cones get 3 glow layers, wide ones up to 10).
- **Fix to the menu-while-paused fix (#87):** the game's interface hook was looking for the wrong class name (NoesisView has no
  namespace) and was not installed in the 20:11 build; now it is.

## 2026-12-21 (later) — Bug pass, cavitation as in game, beam overlap cap, faster beam drawing (notes 260)

Each change argued over by a second reviewer (Codex, gpt-6.2-sol) before install. None seen in game yet.

- **TVM missiles (#129):** a Top Dome (TrackViaMissile) missile gets the green dashed radio-command line from its radar, one per
  channel missile, instead of a solid radar beam on it. Fair: own missiles only, like every guidance line.
- **Glow (#132):** a semi-active missile's radar return and a searching seeker's sweep beam glow like the other beams.
- **Order clicks (#124 C1):** a left click while the game waits for an order (attack, identify, waypoint, patrol zone, map tool -
  the game's interaction state) no longer selects the nearest symbol.
- **Shock cones (#124 C3):** no longer frozen or empty after the view is switched off and on.
- **Hit flashes (#124 C7):** switching the view back on no longer flashes once for every gun / CIWS hit taken while it was off.
- **Circle search (#108):** the straight run between loops (and every loop after it) is held still instead of shaking; held loop
  centres, snake tracks and run ends move with the game's world shifts.
- **Bearing-only tracks (#128):** with a map estimate, the track is drawn there with its own label (dashed, yellow ring) and moves
  with the estimate; the fan loses its fixed label. Always the map's estimate, whatever ContactEllipses / MapContacts say. A
  bearing with no estimate, and a weapon on a bearing, stay a labelled fan.
- **Menu while paused (#87):** the menu takes its own clicks before the game's interface (GUI.depth, and the game's interface gets
  no mouse event while the pointer is on the menu: NoesisView.ProcessEvent prefix).
- **Cavitation (#101):** the game's own cavitation, as it looks in game, above and below the water, only while a ship or submarine
  is selected or followed (CavitationForAll only lifts the 10 nm limit); not drawn twice where the game's particle camera shows it.
- **Overlap cap (#131):** where beams and cones overlap, a spot takes at most **[Display] FillLayerCap** filled layers (default 4,
  0 = off; menu: Etc, after Jamming). One cone looks as before; piles of beams no longer go solid. Needs the camera's stencil buffer
  (without one: no cap, nothing else changes).
- **Lag with many beams (user):** the beams' fills are drawn as one mesh a frame instead of two GL calls per corner (a glowing
  beam is ~4,000 triangles); beams off screen build nothing; thin beams get fewer glow shells.

## 2026-12-21 — Map contacts and trail smearing (installed, notes 259)

- Fair and Strict keep precise contacts on course when the game shifts the world origin. An unchanged geographic fix keeps its glide, while a new fix still updates the symbol. Lost contacts move with the map. Continuous updates no longer stall moving symbols (#135–137).
- Lost buoys, mines and parachutists fade with other contacts. Foreign buoy cables hang from the plotted symbol in Fair (#138, #141).
- Precision and range holds expire independently after ten game seconds. Sensor read failures no longer grant a fresh fix or inherit another contact’s range (#139–140).

## 2026-12-17 (evening) - Map positions only, in Fair and Strict; Strict's estimated tracks in a yellow ring (installed 2026-12-17, not seen in game)

User 2026-12-17 (looks checked first in tools/OfflineRender scene `strict-symbols`).
- **Fair and Strict fair: every other side's track is drawn at the map's position only** (Vehicle.KnownUnityPosition), never the
  true one - identified or not. A precise fix (radar / visual range and bearing) is drawn solid, anything else dashed
  (Runner.MapPlace). The map gives no height: ships, land units, submarines, sonobuoys on the sea; anything in the air at a fixed
  **5,000 ft** (Runner.MapAirFeet); no altitude / depth line on those labels (it would be made up).
- **Strict fair, an estimated track** (bearing / ESM only, or with a contact ellipse): dashed symbol in a thin pale-yellow ring of a
  fixed screen size (Looks.UncertainRing, Contact.Ring). A bearing-only track is drawn at the map's estimate when it has one (no fan);
  a lost track (the map's memory) is not drawn.
- **Spectating** (user 2026-12-17): Fair / Strict, the identified track the camera follows has its model at its true position (at
  the map's spot it jumped with every plot update, "choppy"); symbol and label stay at the map's spot (Models.Draw). Strict fair with
  the camera on an outsider (enemy / unidentified): your own and allied units, their wakes, gun rounds and the range rings are not
  drawn meanwhile - the camera sits on the outsider's true spot and they would give it away (Runner.HideOurs, OursOrAlly); your
  weapons stay; neutrals are not hidden.
- **Smooth map spots** (Fair and Strict, user 2026-12-17): between the game's track updates a contact is carried on along its
  track's own course and speed (up to 30 game seconds), and a new map spot is glided to over 1 real second instead of jumped to
  (Runner.SmoothMap) - symbols, labels, rings, models and anything ending on them move smoothly. Map data only.
- **Strict fair only:** allies are their models only - no label, symbol, vector, drop line, trail or end X (Contact.Bare); no
  illuminator beam on a target a semi-active missile homes on, its receive cone stays (Scene.SarhTargets in TargetBeam).
- Fix (found by the user in mission 24, same day): a sinking ship's model was held at sea level ("like superman trying to push ship
  down") - the model is moved from the ship's real spot to the drawn one, height included. Ship models now keep their own height and
  only move sideways to the map's spot (Models.Draw); symbols and labels stay at sea level. Built, NOT installed (game running).
- Later (built, NOT installed - game running): the yellow ring in **Fair too** (any other side's estimated track, Contact.Ring
  drawn after the symbol); **estimated tracks no longer glide** - they jump to each new estimate the game makes, so the estimate's
  own noise shows as jitter (user: "the one with contact ellipse to be jittering rather than smooth"); precise fixes keep gliding.
- **Aircrew** (game lighting): drawn with their own game materials in the camera pass with the body - full texture, lit, hidden by
  the solid body, seen only through the canopy glass (Models.SubmitPilots; user 2026-12-17). Other shading modes keep the
  near-black figures.
- **Mode row** (user 2026-12-17, temp dev row): General > View "Mode" with three buttons Cheat / Fair / Strict fair replaces the
  "Show all units, enemy" and "Strict fair" ticks (OptionsMenu.EnumText names the VisibilityMode values; "?" picture follows it).
- Installed 2026-12-17 after the game was closed: everything above marked "built, NOT installed" (sinking copy, rings in Fair,
  jittering estimates, textured aircrew) and the Mode row.
- Canopy glass under game lighting now goes into the camera pass with the body (Models.SubmitGlass, the Standard fade material with
  the old tint): depth-tested, no longer seen through the body (user: "i still can see glass thru stuff"). Built, NOT installed (game running).
- Ground units in Fair / Strict: symbol, label and ring at sea level too (were on the terrain at the drawn spot; user "put it at
  zero"); their model keeps its own height like ships (Runner.AddOne, Models.Draw).
- No trail for an estimated track (yellow ring): the jumping estimates drew long straight lines; its trail is dropped, a later fix
  starts a new one (Trails.Draw; user screenshot GWS-21).
- Visual tracks count as precise (no range in the track, but seen): solid, no ring, glide (FreshSensors; user "V should be precise").
- Untracked weapons drawn in Fair (at your aircraft, anti-air, missile groups) get the map heights too (5,000 ft in the air, sea
  level below), no altitude line - a missile whose track came and went flipped between 5,000 ft and its real height, its trail
  zigzagging (user screenshots GWS-21). The bare missile at the spectated unit keeps its real place.
- Strict fair only: another side's gun rounds, CIWS rounds, round puffs and blasts are drawn within 5 nm of the camera even untracked -
  the game's own 3D view shows them there too (Runner.NearCamera; Rounds, Explosions; user 2026-12-17).
- Installed 2026-12-17 14:03 (md5 086660a9, game restarted by request): everything above marked built-not-installed.
- Lost tracks (user 2026-12-17): Strict now keeps them like Fair (dashed at the last map spot, fading over LostFadeSeconds); in both
  modes a lost track is held still where it was lost (Runner._lostAt) - the map's extrapolation used to carry it on.
- Decoyed (capture) line of another side's weapon starts at its drawn symbol in the fair modes, not its real nose (user screenshot:
  GWS-21 at 5,000 ft, line from the sea). Visual-only fixes get no trail (their map spot hops; Contact.NoTrail).
- Twitching tracks (user: "E and V makes the target twitch", same with radar + ESM): a fix now counts for 10 game seconds after
  it (Runner._preciseUntil / _rangedUntil), and a fixed track is drawn at the game's last detected position (Vehicle.DetectedPosition)
  carried on by SmoothMap, not the map's current estimate - which fell back to the extrapolated estimate between sweeps / looks.
- New test mission **24 Map positions - fair and strict** (SensorViewTests; everything Red on Hold, never attacks).
- Notes section 258.

## 2026-12-17 (later) - Strict fair no longer forced by the game's Hide Unidentified In 3D (installed 2026-12-17, not seen in game)

User: "not a strict enforcement when hide 3d is on but switches on hide 3d if that mode is selected and returns to either off or on
by memory". Now: choosing Strict (menu, preset, cfg) turns the game's Hide Unidentified In 3D on and keeps whether it was on in
**[Visibility] StrictReturn** (on / off); leaving Strict puts the option back. Turning the game option on or off no longer changes Sensor
View's mode, and it can be changed by hand while in Strict (Runner.FollowHideOption, now edge-triggered on the mode). Notes section 257.
- Strict-fair outsiders get the map's symbol back (user: "I mean symbol"): the track symbol at the map's spot, dashed while only
  estimated, plus the name label; still no model, vector, drop line, trail or anything else (Scene.DrawContacts).

## 2026-12-17 - Strict fair mode, the third balance tier (to-do 120; installed 2026-12-17 10:07, Release, not seen in game)

User 2026-12-17: "make fair modes". Strict fair = no more than the game's own map and 3D view show (less or equal); own units keep
everything, every enemy is "just there as a label" and the player relies on the game for the rest.
- **[Visibility] Mode = Strict** (new value next to Everything / PlayerTracks). Menu: new row "Strict fair" under "Show all units,
  enemy". The game's Hide Unidentified In 3D turned on (or found on at mission start) switches to Strict and remembers the old mode in
  **[Visibility] StrictReturn**; turned off goes back (Fair when none). Only on a change, so another mode can still be picked meanwhile.
- Who: own units = everything; identified allies and neutrals (the game's real side, never the manual mark) = the fair-mode rules;
  everything else (enemy, anything unidentified) = label only (Runner.StrictOutsider, Contact.LabelOnly, Runner.LabelOnly).
- Label only: its name (identified class, else the track number) at the map's position, nothing else - no model, symbol, needle,
  velocity vector, drop line, trail, beams, cones, routes, capture lines, module shapes (pings, fires), end X; a submarine's label sits
  on the surface (the map gives no depth). Its countermeasures, wakes, gun rounds, blasts and bearing fans are not drawn.
- Not drawn in Strict at all: weapons your side does not track (the "crew sees them" weapons at own aircraft, every anti-air missile,
  whole missile groups from one member, the bare missile at the spectated unit, nearby untracked anti-ship models).
- Your own things: beams, seeker cones, laser beams, jammer wedges and search cones aimed at an outsider end where its label is,
  nothing for an untracked one (Scene.LinkEnd now covers it); no capture line to another side's decoy; no wake-homer lock ring on
  another side's wake. Labels lose time to impact, decoyed, jammed, target lost, CIWS wreck, notching and the ExtendedGuidance state
  (LabelFields.StrictHidden). End marks keep only your weapon's own failures (launch / seeker failed, guidance lost) and "hit <name as
  the map knows it>"; no "decoyed / missed / jammed / shot down by <enemy>".
- Fix found on the way: LabelLines.RemoveRange left the line kinds out of step (the bare-missile path used it).
- Notes section 256.

## 2026-12-16 (afternoon) - To-do 125: sensor points from the model's shape (installed 2026-12-16 13:27, Release, branch shape-125, not seen in game)

Rules built offline in the private shape125 repo (cloud session + this one) and checked against the harvested game models; the C# of
`ShapeCore.cs` is compiled there too and gives the same answers as the Python prototypes.
- Missile and torpedo seekers start where the nose cone ends (first section at 90 % of the body radius), torpedoes too (they had a
  fixed 80 % point); wake-homing torpedoes keep the fixed point. Unclear shapes take a family average, never a guess (Radome).
- Aircraft weapons radars: named radar part, big belly bulge, helicopter belly bulge, else the nose; built-in laser designators /
  IR trackers (A-6E TRAM, F-111C Pave Tack, F-35 EOTS, MiG-23MLD / MiG-28 IRST, Su-25 nose window) - laser beams start there.
- Tail radars (Fan Tail, MD-9, AN/ALQ-153, Red Steer) beam from the tail turret, not the nose (Radome.IsTailRadar / TailPoint).
- Ground units: a tracking radar on an empty mount at the unit's origin or outside the model starts on the guided weapon's mount
  (Rapier Blindfire, SA-3 launcher Pop Group), else the model top (SceneUnits.GroundRadar / TurretRadar).
- Twin-dish radars (new today): Head Light (Kiev, Moskva, Kara, Kresta II) beams from between its big tracking pair instead of the
  middle of the whole antenna cluster; Hawk HPI from its transmit dish (the plainer one). Checked on all 990 harvested ship / land
  radars with their own part: no other radar is taken for a twin (SceneUnits.TwinShape, ShapeCore AntennaCore).
- Ground radars after the user's review + agy's web review (installed 2026-12-16 17:05; shape125 results/ground-review-v2.png):
  twin dishes may differ by 15 % (was 10 %), sit 1.0 face apart (was 1.1), dishes up to 40 % deep (was 35 %): Skyguard MK-95 starts
  between its two dishes, Fan Song between its two top dishes (no other radar of 990 changes). Land units only (on ships it picked
  worse points): a tracking radar with no twin / main dish starts at the forward-facing dish of its mount, else the dome forming the
  mount's front edge (AntennaCore.Front): SA-11 Fire Dome (all three versions), SA-13 Snap Shot, Low Blow, Nike MTR. GroundRadar:
  the forward dish of the guided weapon's mount (Rapier: the front command dish, not the tiny dome on top), else that mount's
  middle; no radar modelled -> the model's middle (Redut: was the missile canister's top); a game point inside the model -> the
  forward dish near it (SA-8 Land Roll on the turret front). C# = Python on all 25 ground cases and all 990 twin cases.
- Ground units and ship directors (to-do 125): a tracking radar whose game object is only a mount with a model, with no dish / pair /
  dome found, and whose game position is the FOOT of that mount (bottom 30 % of its height) starts from the middle of the mount's model:
  SA-11 Front Dome and Nike TTR no longer beam from the ground; Bass Tilt from its radome, not its base; Pat Hand, Low Blow, Type 278,
  MK37 / MK38 directors ... (66 of 77 such radars, 18 types checked by picture: shape125 results/mount-foot-sheet.png). Every ground
  tracking radar with today's point: shape125 results/ground-beam-now.png. Left as is: SA-8 (game point inside the turret), Redut
  (model top), Rapier Blindfire (not modelled: launcher top).
- To-do 126 (user: "add the dashed line"): radio command draws a dashed line from the guiding unit's model centre to its missile in a
  new colour **[Sensors] RadioCommand** (default 59FF8C green, slot 41), from ships and land units too (before: only from aircraft,
  in the datalink blue). Datalink stays light blue. A ship's radar beam onto its missile stays where the game makes the radar track
  the missile. Rules colour name `radiocommand` / `radio`. Scene.cs link block, Runner Style.
  Same day (user): add-ons get their own shape kind `SensorViewShapeKind.RadioCommand` (added after Wire); a ship's radar beam onto its
  radio-command missile is no longer drawn - the dashed line only (code switch Scene.RadioCommandBeam = false, no setting).
- Aircraft: the shape placement (belly bulge, chin, named part) is used only when the aircraft has a tracking radar (Track or
  Search+Track, Scene.RoleOf); search-only radars (Il-38, Ka-27, Tu-16 maritime ...) keep the nose rule - they draw no lock beams
  (user: "only tracking sensor is supposed to have 'em"). Radome.WeaponsRadar.
- Tracking radars whose game object is only a mount part (no dish part) start from their one main dish when the model has a clear
  one: Cross Sword's front dish, MK37 / MK68 / MK63 director dishes, SPG-60, Hawk Screech, Skyguard's tracking dish, Big Bird's face,
  Plinth Net's reflector (40 of 198 such radars; the rest unchanged). AntennaCore.Find, SceneUnits.TwinShape(mainDish).
- QA 2026-12-16 (qa-requests/ssn14-command-link.txt, 5/5 passed): radio command from Soviet ships (SS-N-14 Krivak II, SA-N-1
  Kashin) = solid radar beam onto the missile in the Radar colour; the only dashed line is the datalink (SM-2).
- The dashed datalink / radio-command line to a missile now leaves from the middle of the guiding unit's model (user: simpler);
  before: the array face that looks at the missile (SPY-1) or the guiding radar's beam start. Guidance pods keep their own point
  (Scene.cs, UplinkStart no longer called). Installed 2026-12-16 with the rest.
- Radar roles from game data (new today, SceneUnits.RoleOf): Track (sensors.ini Type=Targeting), Search+Track (a search radar a
  weapon lists as its guidance sensor: SPY-1A, SPQ-9, Big Bird, Blindfire, fighter radars) and Search. The ground / turret rules
  now leave search-only radars alone; before, TargetChannels / WeaponChannels > 0 counted as tracking, but =1 is in nearly
  every sensors.ini entry. Radome's aircraft rule still uses the old test (open question to the user).

## 2026-12-16 - Keel as the mod loader (installed 2026-12-16 ~06:20, Release build)

- Keel (Workshop 3835527459), the mod loader that replaces Anchor Chain, counts as the loader again: the Problems list no longer says
  "Anchor Chain not found" when only Keel is there; the warning names Keel (Anchor Chain still works). Sensor View stays an Anchor
  Chain mod (`IAnchorChainMod`); Keel starts those as they are.
- Builds (Sensor View and its addons): with no Anchor Chain subscribed, the projects compile against the Anchor Chain library Keel
  ships (`3835527459/lib/AnchorChain.keel.bin`); a subscribed Anchor Chain is still used first.

## 2026-12-15 (evening) - Code read, second pass: add-on API and rule fixes (installed 2026-12-15 ~20:10, not seen in game)

Found reading the files not read before (qa-notes/CODE-READ-2026-12-15.md, D1-D7); each tested first (offline harness against
the dll, or in game).
- [Rule:] / [Guidance:] `When` on a value that does not exist (no target, a mod not loaded) no longer counts as true for `>`, `>=`,
  `!=`: the rule does not apply, as documented; only `PATH == null` holds then (Rules.Holds; it was compared as the text "null").
- Label layout fields that read the game (`{self.x}`, `{target.x}`, a static path) show only on insider labels (own side, or Show
  all units): a layout could show an enemy's inner state in fair mode, which a [Rule:] only does with FairMode = true (LabelFields.TryGet).
- A colour text that is not a colour is no longer cached: each caller gets its own fallback (Hex.Cached gave every later caller the
  first caller's).
- Modules that register or unregister one during a call no longer break that frame's loop ("Collection was modified" stopped every
  module's labels / drawing for the frame): the calls loop over a copy of the list, refreshed when it changes (Extensions.Snap).
- Start-up game check also lists Compartments.FireEffect._fireEffectPS / IsPlaying (the game's own fires, GameFx).
- Not changed: terrain shadows after the game moves the world (D1) - tested on Trollfjorden, two world moves, shadows identical to
  a full rebuild; the radar-point finder keeping the old rule after 3 empty silhouettes (D6) is intended (user).

## 2026-12-15 (later) - To-do 123: the game's own effects as they are, after-trails, glowing gear models (installed 2026-12-15, not seen in game)

- Chaff and flares (aircraft and ships): only the game's own effect, drawn as it is (its own material, no tint); no Sensor View
  cloud, dipole dots, flare track or label (`Scene.ChaffAsIs`; the contact stays for capture lines). User: "flares and chaff on both
  air and surface render normally without indicators".
- Fires on board (ships, submarines, land units): the game's own fire and smoke effects, as they are (`Compartments` small /
  moderate / severe `FireEffect._fireEffectPS`, `LandUnit._fires` FireEffectGOs; GameFx.GameFires). The heat cells only where the
  game has no effect (`Scene.GameFiresDrawn`, FiresModule).
- Missile motor burn as it leaves the rail: the booster / in-flight effects the game spawns a moment after launch
  (`WeaponBase._boosterEffect` / `_inFlightEffect`) are read on their own and re-read every 3 frames for the first 6 s
  (GameFx.MissileFlames); the old 30-frame cache of the missile's children missed them.
- Trails stay 5 real seconds after their unit or weapon is destroyed or gone, fading out (Trails, after-trail). Noisemakers and
  sea decoys get trails too.
- Noisemakers / sea decoys: their own model, yellow, see-through and glowing (no canister ring while the model shows; bubbles and
  label stay). Towed decoys (yellow), towed MAD birds (orange) and dipping sonars (sonar blue): the towed body's model
  (`TowedSystem._attachedObject`) glowing in that colour instead of the end mark; labels stay; a MAD built into the aircraft keeps
  its mark (Models.QueueBody / DrawBodies, SceneCables.DrawTow). Too small on the screen: the old marks.

## 2026-12-15 - Bug fixes from the attended test + code read: wakes on game 0.9.1, towed decoy wash, laser receive cone (installed 2026-12-15 ~19:35, not seen in game)

- Wakes were never drawn on game 0.9.1: the game keeps wake bubbles in its new `WakeBubbleRegistry` and no longer adds them to
  `ObjectsManager._listOfAllObjects`, where the view looked for them (state line `wakes 0` with ships at 11-17 kts). Both modes now
  read the registry (`Runner.CollectRegistryWakes`; fair mode keeps the own-or-tracked rule).
- Towed decoy wash: the bubble cone streamed toward the towing ship; it now streams away from it (`SceneCables.TowEnd`: `trail`
  already points away from the ship, it was passed negated). User confirmed the old look was wrong.
- Laser-homing receive cone: it opened to the whole target (the semi-active radar rule); now a tube as wide as the munition's
  seeker, from the seeker to the lit spot (`Scene.WeaponLinks`; user: "it should be tube sized to munition's sensors").
- Found but not fixed (need a live check, to-do 124): click-select during orders (C1), vapour cone after view off/on (C3), chaff
  as a powered decoy at first (C6), hit flashes after view on (C7). Parked: countermeasures read the launcher's SSM settings (C8,
  GUI settings still WIP). Details: `qa-notes/ATTENDED-2026-12-15.md`, `qa-notes/CODE-READ-2026-12-15.md`.
- The build also contains the 2026-12-07 bare-missile change (written then, built now for the first time).

## 2026-12-07 - QA: chained requests in one game, triggers, camera modes (QA part installed 2026-12-07, Debug build); bare missiles in fair mode (written, not built)

- Fair mode (WRITTEN, NOT BUILT): a missile your side does not track, drawn because it is aimed (commanded or locked) at the unit
  you follow, shows only its model and its seeker guidance (cones, the guiding radar's beam on the target): no label, symbol, heading
  needle, velocity vector, drop line, trail, end X, datalink line or radio-command beam to the missile - all back once your side
  detects it (`Contact.Bare`, `LastSeen.Bare`, `Runner.Bare`; Runner Collect / AtSpectated / Reap, Scene contact loop, WeaponLinks,
  Beam, Trails.HasTrail).
- QA (testing only): a request with `quit = false` keeps the game open; a new `qa-request.txt` then leaves the mission (exit through
  the debrief) and runs in the same game, from the main menu or the mission list. For the first 90 s of a run, game message boxes
  and the mission description popup (Modal) are closed, other game windows logged once. Runner: `tools/shoot-chain.sh`
  (hidden display; one folder per test in `qa-shots/<date>/<label>/`).
- QA triggers: `wait <check> [for <seconds>]` holds the rest of a step until the drawn picture meets the check (expect syntax;
  WAIT MET / WAIT TIMED OUT in qa.log, not counted). New metrics `drawn.<kind>` (DebugState.Drawn: tow, tow.<kind>, towend.<kind>,
  buoy, mine, countermeasure, chaff, airbundle, noisemaker, towed-decoy, layer, wake, trail, symbol, dropline, ellipse, fan, grid,
  grid.rings; counted only while recording) and `terrain`. Step times now start after the terrain's first load (no loading screen
  in early shots). `hud off|on` hides the game's HUD for clean pictures (back on at the end of the run).
- QA `cammode follow|flyby|free|behind`: the game's F1-F4 camera modes (flyby: the followed unit flies past a waiting camera).

- The Hybrid preset (presets/Hybrid.ini, installed copy too) now also turns the sonar layer OFF (`General|Display|SonarLayer = false`):
  no layer grid over the game's sea in hybrid. The "Sensor view" preset does not turn it back on (set it in the menu). Text file only, no build.

## 2026-11-25 - Menu layout v4: per-section look settings, sub-headings, ships' gear split, menu syncs (installed 2026-11-25, not seen in game)

From the menu layout editor (artifact "Sensor View Menu Editor", change list version 47), on branch `weapon-classes`:
- Tabs **Surface | Subsurface | Air | Ground** (ground units have their own tab). Missiles are split by their DESIGNED target
  (ammunition AAW = SAM / AAM, else SSM / ASM), so a round keeps one section for its whole flight; new sections Ships SSM,
  Submarines SAM, Aircraft ASM, Ground SSM. Cfg sections `[*.SAM]` / `[*.SSM]`, aircraft `[Air.AAM]` / `[Air.ASM]`.
- The 28 Etc settings that only draw weapons or countermeasures now have **one copy per weapon / countermeasure section**
  (`src/LookSettings.cs`): trail length, end markers stay, explosion lasts / opacity, missile jets game look, munitions solid,
  munitions still on the unit, the whole "Cones and beams look" section (now a heading in each weapon section), cut at the sea,
  surface search fan and sea-skimmer strip (SSM / ASM only), no gun aim cross (guns only), chaff puffs, decoy lines, towed decoy wash,
  countermeasure labels and game look. Layout 6 (`Plugin.MigrateMenuLayout4`, cfg copied to `*.before-menu-layout-4` first) seeds
  every copy from the old single value and drops the old `[*.Missiles]` / `[*.AntiAir]` / `[*.AntiSurface]` entries. The old single
  entries stay as the fallback for drawings with no section (other mods' cones, previews opened from Etc).
- "?" pictures (sea-skimmer, surface fan) show and edit the copy of the section they were opened from.
- Ships' guns Effects order: Explosions, Splashes, Gun rounds, CIWS rows. Ships SAM: new heading "Missile" with the sub-heading
  "SARH/TVM exclusive" (semi-active receive cone opacity). **Sub-headings** inside a heading card are new (`MenuItem.SubSub`).
- **Ships' gear split**: Jammers / MAD / Towed arrays / VDS / Towed decoys / Cables, each its own switch (`[Ship] Mad, Vds,
  TowedDecoys, TowCables`; Jammers = Ship BeamsBy, Towed arrays = Ship TowedGear). New colours **TowedArray**, **Vds**,
  **TowedCable** (default the Sonar blue, so nothing changes until set); towed decoys keep the Countermeasure colour. Other unit
  kinds keep their combined switches. Towed decoys have their own colour **TowedDecoy** (default the Countermeasure yellow;
  user 2026-11-25: "separate them"): end mark, pulse, label and a detected towed decoy's symbol.
- Ships' Model heading moved to **Etc > Render** ("Ships' models").
- **Menu syncs** (`src/OptionsMenuSync.cs`): every heading card in a unit tab has "Sync settings with": a folder per unit tab (its tick
  = every section there with the same heading) and a tick per section ("partial: N of M" when that section has only some of the
  settings). A unit tab has "Sync this tab with" (one folder per other tab, section pairs of the same kind inside: SAM <-> AAM ...).
  Ticking asks first (a dialog in the menu's look naming what will follow), then the other sections take this one's values; from
  then on a change in any linked place is made in the others. SYNCED labels on headings, sections and the tab bar (hover: "Synced
  with ..."); a synced heading lists the shared settings first under "Synced", the rest under "Only in <section>". Saved in
  **[General] MenuSyncs**.
- Files: Cats.cs, Plugin.cs, LookSettings.cs (new), SettingsCatalog.cs, OptionsMenu.cs, OptionsMenuSync.cs (new), Texts.cs,
  Features.cs, Scene.cs, SceneUnits.cs, SceneCables.cs, SceneCountermeasures.cs, ScenePreview.cs, ScenePreviewDemos.cs, Trails.cs,
  Models.cs, Runner.cs, Explosions.cs, GameFx.cs, Rounds.cs, Radome.cs, ExtensionApi.cs.

## 2026-11-24 - Weapon sections by weapon class, not by target (built, not installed, not seen in game)

- The options menu's weapon sections are now grouped by the weapon's hardware (user, from the layout editor v4): Ships missiles
  (SAM, SSM) / guns and CIWS / torpedoes and ASW; Ground units missiles / guns; Submarines missiles / torpedoes; Aircraft missiles
  (AAM, ASM) / guns and cannons (new) / bombs and rockets / torpedoes and ASW. Tabs, Etc settings and every other row are unchanged.
- `Cats.RoleOf(w, kind)` replaces the target test: Torpedo, ASROC, RBU, depth charges (air `AirDepthCharge`, any Bomb from a ship or
  sub) and sonobuoys = ASW; Bomb / UnguidedRocket = bombs and rockets (aircraft; ships' and ground units' rockets go with their
  missiles); any other weapon = missiles; gun shells (guided shells too) and CIWS rounds = guns. A weapon no longer changes section in
  flight. A class the unit kind has no section for goes to its missiles (`Cat.Has`).
- Radar beams on targets (`Cats.OnTarget`): guns when only the unit's guns / CIWS list that radar (`_vwp._associatedSensors`), ASW
  when on a submarine, else missiles (illuminators, guidance radars). CIWS beams, rounds, hits and kills: the unit's guns section.
- Rows that belong to one class sit only there: illuminator dish and semi-active rows in Ships missiles, CIWS rows and "Gun rounds
  (and CIWS)" in Ships guns, Gun rounds only in guns sections, laser designators (one setting) in Aircraft bombs and rockets.
- Settings: cfg sections `[*.Missiles]`, `[*.Guns]`, `[Air.Bombs]` are new; `[*.ASW]` keeps its values. Dev phase (user: "override"):
  no values carried over, layout 5 drops the old `[*.AntiAir]` / `[*.AntiSurface]` entries after copying the cfg to
  `local.sensorview.cfg.before-weapon-classes`. Presets with old section keys just skip those lines.
- Files: Cats.cs, Plugin.cs (BindPerType, layout 5), SettingsCatalog.cs, Scene.cs, Explosions.cs, Rounds.cs, ScenePreview.cs.

## 2026-11-13 (18:15) - Iowa guns inside Sensor View, under Iowa surprise (installed, not seen in game)

User: "put the fire rate mod and guidance mod inside sensor view just for the iowa, easily removable after, that part code is
disabled when iowa surprise setting is disabled". New `src/IowaGuns.cs` (one self-contained file, marked IOWA-GUNS; how to remove is
at its top: the file + one line in Plugin.cs + one line in Rounds.IsGuided). With **[Debug] IowaSurprise** on:
- the stock Iowa's six 5"/38 mounts (record MK28 on usn_bb_iowa*) fire 133-round bursts (0.01 s apart, then 3 s) - set in code when
  the gun is created, no data files;
- guns on any Iowa (usn_bb_iowa*, sv_bb_iowa*) are not held to one round per frame (Rapid Guns' fire patch, Iowa only);
- 5 inch shells from an Iowa (records named *MK28*, so the test super Iowas too) are radio-command guided while a radar of the mount
  holds the target (2000 m / 1000 m/s / 0.05 s, Guided Shells' step); Rounds draws them as guided shells.
With the setting off the three Harmony patches (WeaponSystemGun.init / fire, Projectile.MoveProjectile; harmony id `.iowaguns`) are
not installed, and they are removed when it is switched off in game. Stands down per part when Rapid Guns / Guided Shells do the same
job. The stand-alone mods (StreamingAssets/RapidGuns, the Iowa files in GuidedShells) are left as they were.
This install also carries the 11-12 23:30 Looks.cs move and the 11-13 terrain contour move, which were built but not installed
before (previous dll kept: SensorView/build/SensorView-installed-2026-11-12-2251.dll).

## 2026-11-12 (23:30) - main view marks moved into Looks.cs for the offline renderer (built only, NOT installed)

User: "add everything custom rendered to the render engine". Drawing code moved out of Scene* into `Looks.cs` (engine-free, same
maths; the live code now calls it through sinks): NTDS symbol (dashed outline, letters, heading needle, selection brackets), mine,
sonobuoy, end X, drop / sea-bed line, error ellipse, range rings, radar rings, layer grid, bearing fan, wake band, screen-size dashed
line, disk, flat ring, trails, blast sphere mesh / ease / alpha, splash, decoy pulse, cavitation stand-in, tracer glow, tow-end marks.
New sinks: `Scene.GlTris` (lines to GL, triangles to the deferred batch), `Rounds.GlTriangles` (inside GL.TRIANGLES); new
`ILookFill` (per-corner colours). tools/OfflineRender: Ntds.cs linked; scenes symbols, contacts, rings, wake, dashed, trails, blasts,
cavitation, tracers, tows. Not moved (game objects / sea-cut pipeline): see qa-notes/AUTO-QA-2026-11-12.md.

## 2026-11-12 (night) - supporting mods for the Workshop

- Addons grouped in StreamingAssets/SensorViewSupportingMods/ for one Workshop upload. Satellite addon renamed "Sensor View - Euromod
  support" (folder SensorView-Euromod; ids unchanged). The colour-blind palette example ships there as a real addon
  (SensorView-ColourBlind, ids local.sensorview.colourblind / addon.colourblind, no longer "example"). Upload thumbnail: the 11-09
  Granit-salvo screenshot.

## 2026-11-12 (late) - settings files moved to BepInEx/config (installed, NOT seen in game)

User: "put it in beepinex, all of our mods" (Potato Mode / No3D skipped on request). The cfgs lived beside the dll: for a Workshop
player that is Steam's item folder (an update can rewrite it) and an upload from the mod folder would ship the uploader's settings.
- `SensorView.cfg` -> `BepInEx/config/local.sensorview.cfg`, `SensorViewColors.cfg` -> `local.sensorview.colors.cfg`,
  `SensorViewExtensions.cfg` -> `local.sensorview.extensions.cfg` (`Plugin.SettingsFile`: an old file beside the dll is moved over
  once). The user's own files were moved by hand at install. `_info.ini` text updated. Backup `backups/SensorView.dll.2026-11-12-2`.

## 2026-11-12 - game 0.9.1, bug pass (installed 2026-11-12 evening + upload folder refreshed, NOT seen in game)

Game updated to 0.9.1 build 261112. Our dlls pass PatchCheck and compile clean against it; `_info.ini` now says
`ApproximateVersion=0.9.1` (all our mods). Anchor Chain does not load on 0.9.1 (SteamManager is created later, so its preloader
sees no Workshop folders): no code mod runs until Anchor Chain is updated - waiting for its creator, no workaround from us.

Bug pass from `BUGS-VERIFIED-2026-11-12.md` (verified by read-only agents, top items re-checked by hand). Source edited and
compile-checked, then installed (backup `backups/SensorView.dll.2026-11-12-1`) once Anchor Chain 1.2.0 worked. Addons now live in StreamingAssets/SensorViewSupportingMods/.
- **#1 world move**: the Relocation code was never registered, so trails, end markers and explosions stayed behind when the game
  moved the world. Now a listener on the game's own `RelocationHandler.addToEventsList` (no Harmony patch: relocate has the
  foreach shape the HarmonyX leave bug breaks). **#2 / #26 / #37** with it: flight logs, place memory, chaff puffs, flare tracks,
  search-loop starts move too, and the terrain shadow grid is built again.
- **#16**: lines drawn after the game's particle meshes and the shock cones used those materials; the line material is set again.
- **#23**: hybrid view + Use game lighting drew no model bodies (and hid their symbols); hybrid now uses the other shading.
- **#30**: a [Guidance] rule with a When that was false at first was never applied later in flight (the miss was cached).
- **#4**: one object throwing in Collect dropped every contact after it, every frame; now only that object.
- **#6**: flight distance restarted from 0 after a weapon was out of sight for 200 frames; kept while the weapon lives.
- **#9 / #28**: a ship's towed decoy was dropped with Ship beams off + Sub beams on; now the owner's own Beams switch.
- **#10**: NO LINK labels blinked when the grace list filled; gone weapons are removed first.
- **#14**: the 2001st end marker was lost (cleared right after adding).
- **#17**: game particle systems were left on AlwaysSimulate after the view was switched off; their own culling mode comes back.
- **#18 / #39**: cut flags, the glow-shell flag and the GL matrix stack (Radome picture, text) are reset in finally.
- **#22**: the beam log set no longer grows. **#25**: lost-track fade applies to solid munitions / aircraft too.
- **#27**: after one CIWS exception, every later game effect could be taken as that mount's round end; frame-stamped now.
- **#32**: master switch off now also stops the sound listener move and the perf line. **#33**: [Debug] PerfLog default off.
  **#34**: debug-command.txt only with the new [Debug] DebugCommands (default off).
- **#35**: dragging the main button / the fold arrow while the menu is open is saved. **#36**: Presets card no longer turns
  GUI.enabled on for the cards after it.
- Not done: #20 (sea side by colour: needs a flag through 18 sonar call sites), #29 / #38 (perf, profile first), and the 10
  items that need a game test (list in BUGS-VERIFIED-2026-11-12.md).

## 2026-11-11 (midday) - ready for the new map (LCC / globe, due in today's game release)

User: "today's the day that they release spherical map, do the fix from description or find past beta decompile". The installed
game is still 0.8.7 build 261021 (Steam had not updated), so the fixes are written against the beta 261026 decompile and work
on both games (new members by name, with the old behaviour when they are missing). Installed (backup
`backups/SensorView.dll.2026-11-11-12`), upload folder refreshed. NOT run on the new game: after the update, decompile it again
and re-check (notes 171 and 247).

- **Bearing fans and error ellipses**: on the new map their headings are TRUE headings while Unity +z is grid north, so they
  were drawn rotated by the grid convergence away from the map centre (several degrees far east / west at high latitude).
  `Runner.GridYaw` converts with the game's own `Utils.TrueHeadingToUnityYaw` (found by name; absent on 0.8.7 = no change). The
  fan's label still shows the true bearing.
- **QA harness**: `FileManager.GetFile` (second parameter changed) and `Globals.currentMissionFilePath` (now set through
  `Globals.OpenMission`) are called by name (`QaGetFile`, `QaSetMission`), so the dll no longer has members missing on the new
  game.
- Checked against the beta decompile: every Harmony patch target and every name in `Reflect.Checks` exists there; the terrain
  and position calls keep their signatures. PatchCheck against the installed 0.8.7: all patches OK.

## 2026-11-11 (later still) - laser beam wrongly red; start-up check covers three more names

Installed (backup `backups/SensorView.dll.2026-11-11-11`), upload folder refreshed, not seen in game.

- **Laser drawn red although lit.** `Scene.LaserBeam` asks the game's own test (`TryDesignateTargetWithLaser`) whether the
  designator can lase the target. It always asked with `initiating = false`; for a target the designator points at but does
  not hold in a channel yet (`_targetObject` not in `_associatedTargets`) the game then answers "no" before checking anything,
  so that beam was always faint red with "laser off". Now such a target is asked with `initiating = true`, which runs the real
  checks (range, field of view, daylight, horizon, line of sight).
- `Reflect.Checks`: QA's `ObjectBase._ammunitionToWeaponSystemsDictionary` and `CameraBase._pivotPitchAngle`, and the Metric
  Units mod's `MetricUnits.Units.Speed` (only when that mod is loaded) are now in the start-up check.

## 2026-11-11 (later) - to-do 32 pass: copies of game rules replaced by the game's own values

User after the 32 report: "forget range rings, it is kinda abandoned ... just fix". Installed (backup
`backups/SensorView.dll.2026-11-11-10`), upload folder refreshed, not seen in game. Full list of what was found:
`doneFeatures/32-imitated-vs-read-from-game.md`.

- **Terrain "no height".** The game answers -10000 where it has no height (terrain off, outside the map, no chunk loaded).
  `Terrain.NoHeight`: the sea-bed line under submarines / torpedoes and the terrain notch points now skip it instead of drawing
  a 10 km deep sea.
- **Seeker view** (`Scene.InSeekerView`, decides tracking / receive / home-on-jam cones): follows `SeekerBase.isInSensorFOV` -
  a wake seeker sees all round, a missile popping up or popped up is tested flat, and so is a weapon whose data ignores the
  height difference. Still uses the wider of seeker and gimbal angle (unchanged).
- **Wake-homer reach**: read from the game at run time (`Constants.MAX_WAKEGOMING_SENSOR_RANGE`, `Scene.WakeReachMax`), 6.889874
  only as the fallback.
- **Spiral search circle**: the turn rate is the game's own (`SpiralSearchDown / Up._spiralTurnRate`, `Scene.SpiralRate`), the
  formula only as the fallback (and in the "?" picture, which has no live torpedo).
- **Weapon failures option**: with the game's Weapon failures off, a malfunction flag no longer hides NO LINK or adds the
  fail text (as the game's own missile panel, `ObjectMissileControlViewModel.GetState`).
- The three new names are in the start-up check (`Reflect.Checks`), so a rename shows in the Problems list.
- Looked at and left: free-fall arc (ours follows the bomb's real gravity; the game's 0.1458332 is the same at 9.8), "on the
  rail" test (`_launchTime` is 0 for every carried weapon; `_isLaunched` is protected), range left (RangeOnMap not verified for
  missiles), range rings (user: abandoned), domain / map-symbol tables, pinging, radiating (behaviour changes, not asked).

## 2026-11-11 (10:55) - torpedo-route "?" picture finished (72), narrow / wide seeker angle (75), example addon (97)

Installed 10:55 (backup `backups/SensorView.dll.2026-11-11-9`), upload folder refreshed, not seen in game.

- **72 torpedo-route picture.** Spiral: was only a scan disc on the enable point. Now as the live view draws it: the circle the
  torpedo flies, to its right of the enable point, the ring its seeker scans round that circle, and the depth column between
  the shallow spiral depth (`_spiralSearchParams.y`) and the search depth, with the "search depth a-b ft" label. No pattern
  (and ladder): was a disc at the enable point; now a dashed straight run to the end of the run with a cross and "end of run",
  as a live torpedo with no search (`StraightRun`). The camera fit follows both. Preset buttons and pattern buttons now go
  through `Defer` (a preset changes the card's rows; doing that inside one GUI event could break the layout for a frame).
- **75 narrow / wide seeker angle.** `SeekerFOV=wide,narrow`: the game uses the narrow angle for a shot at a target and the wide
  one for a shot at a position. The sea-skimmer and surface-fan pictures took the wide one. They now start with the narrow one,
  and a preset with two angles gets a row "Fired at: A target (N deg) / A position (N deg)" (`PreviewSetup.WideFov`, `TwoFovs`,
  `Scene.SetPreviewFov`). The seeker "?" picture (ScenePreviewDemos, a missile on a ship) uses the narrow angle too. The game
  view itself was always right (it reads the live value).
- **97 example addon** `examples/CosmeticSearch` (builds, not installed): restyles seeker search cones only (colour, strength,
  round / diamond / box shape, hide other sides' cones) with `FilterShape` + `CrossSection`, without taking the feature over.
- **108 question answered:** no torpedo uses ladder search (`SearchMode=4`): none in the base game's ammunition files, none in
  the 32 Workshop mods on this machine. Nothing to draw.

## 2026-11-11 - grid on land off by default

User: "no need to terrain grid, except for the newly implemented terrain height rings" (read as: no sea grid over the land, the
contour lines stay). `[Display] TerrainGrid` default true -> false, and set to false in the installed SensorView.cfg. The menu row
"Grid on land" (Scene) still turns it on. Contour lines unchanged (on).

## 2026-11-11 - terrain checked in the offline renderer; the shadow grid's hole filling fixed (to-do 115)

- New `src/TerrainMath.cs`: the terrain look's arithmetic with no game types (Topographic / Shaded colours, hill shading,
  `Shadow`, `GridAt`, `FillHoles`, band edges), moved out of `TerrainLook.cs` / `Terrain.cs`, which now call it. Same results.
- `tools/OfflineRender` scene `terrain` (picture `tools/OfflineRender/out/terrain.png`): a made-up coast through that code at
  the default settings - stepped the old way, stepped now, smooth, stepped close up.
- **Found there: the real cause of the blocks and stray dark triangles.** The shadow height grid is finer than the terrain mesh,
  so many cells get no vertex. They were filled in place with the highest neighbour, two sweeps: a filled cell fed the next
  one in the same sweep, dragging one high vertex along a whole row of empty cells, and the grid ended up with false ridges
  100 m and more above the ground that cast shadows on flat land and sea. `TerrainMath.FillHoles` now takes the mean of the
  known neighbours, each pass reading the grid as it was before the pass, until no cell is empty. (The first version of
  today's shadow fix still had the old filling: the render showed a lattice of dark squares.)
- Installed, not seen in game.

## 2026-11-11 - soft beams v6 (to-do 106)

User: "2d approach didn't work, right now 3d there is too much separation and also it disappears when head on / right behind".
Installed (backup `backups/SensorView.dll.2026-11-11-7`), not seen in game.

- Cause of both: v5 faded every glow shell to nothing where its surface is edge-on to the camera. That emptied the glow right
  next to the beam (the gap) and, looking along the beam, all of it (every side wall is edge-on).
- `SceneUnits.GlowHalo` / `ShellFade`: 10 shells (was 6), radius growing with the square of the step (packed close to the beam,
  thinning outward), each the same faint alpha (`alpha x strength x 1.6 / 10`), so the glow is strongest at the beam and falls
  off smoothly; the edge-on fade stops at `ShellFloor` 0.4 instead of 0. Settings unchanged (Beam glow width / strength).
- Checked in the offline renderer: new scene `soft-beam` in `tools/OfflineRender` (side on, at an angle, nearly along the beam,
  head on; picture `tools/OfflineRender/out/soft-beam.png`). The glow's numbers (`GlowShells`, `ShellFloor`, `GlowScale`,
  `GlowAlpha`, `ShellFade`) moved to `Looks.cs` so the renderer and the game use the same ones; the scene's cones have flat ends
  and no sea cut (the live ones are `Scene.Frustum`). After the first render the per-shell alpha went from x1.2 to x1.6.
- Cost: about 1.7x the glow triangles of v5 per soft beam. If that shows in the frame time, drop GlowShells.

## 2026-11-11 (morning, later) - bug pass from unimplementedFeatures: 115 terrain, 112 trails at the game's border

Installed about 08:00 (backup `backups/SensorView.dll.2026-11-11-6`), not seen in game.

- **115 terrain looks bad.** Shadows (`TerrainLook.Shadow`, was `InShadow`): the yes / no test compared a point's true height with
  the highest vertex of the nearest shadow-grid cell (3 m bias), so on gentle ground single triangles went dark at random
  (saw-teeth, blocks on flat land) and shadow edges were staircases. Now the ray starts from the grid's own height at the
  point, reads the grid blended between cells (`GridAt`), and returns 0-1 with a soft edge. Stepped bands (`Terrain.BuildCore`):
  the two triangles of a grid square are coloured as one (`SharesEdge`), no more light / dark flip along every slope.
- **112 trails jump at the game's border.** The game moves the whole world when the followed unit is far from the origin
  (`RelocationHandler.relocate(delta)`); Sensor View had no hook. New `Relocation.cs` (Harmony postfix) moves stored positions
  by the same delta: trails, end markers, weapons' last seen places, explosions and recorded end positions. Logs one line per move.
- Not touched: 106 soft beams (needs a new design, to-do says fix later), 87 (waiting for the user's answer), 94 / 95 / 113
  (Extended Guidance), 56 (parked).

## 2026-11-11 (morning) - "?" pictures: one per setting, taller box, live lock cone, new fire look

After the user looked at the 03:45 build (feedback in `NEXT-help-pictures.md`). Installed 07:45, not seen in game.

- **One picture per setting** (not one per category): `Scene.DemoFocus` = the label of the row whose "?" was clicked (set in
  OptionsMenu where the preview opens); `Foc(...)` in the scenes picks camera, radius and what is drawn. Done for: beams (laser
  rows = aircraft + laser + spot; CIWS radar beams = the mount and one missile; dish rows = close-up of the SPG-62; glow rows =
  one beam close; radar row = ship, beam, missile), countermeasures (chaff cloud / decoyed missile + line / towed decoy), fair
  mode (only the cases the row changes), rings (range / surface / air alone), end markers vs gun aim, seeker (below).
- Rows beside the picture: only the clicked row, the rows sharing its picture (`_families`) and its master switch (`_masters`) -
  `Scene.DemoLabels`. Terrain, symbol sizes, sound, destroyed, wakes keep all their rows.
- **Taller picture, scrolling page** (`OptionsMenu.PreviewPage`): the picture is at least 340 high (up to 720, was 140-400 and
  usually a 175 strip); when the cards do not fit below, the page scrolls (`_previewScroll`). Wheel over the picture still zooms.
- **Seeker picture from the live rules** (`Scene.WeaponLinks`): 4 s searching (search cone, `FovFrustum` at half cone opacity),
  4 s locked (tracking cone, `Link` from the seeker head onto the ship, widening to hold the whole ship). The receive cone is
  shown only from the Semi-active receive cone row (nothing while searching, receive `Link` when locked), as live. Rows about the
  cone's start are a close-up of the missile at true size.
- **Fire look changed (live look, `Looks.FireCells`)**: flame-shaped - tongues of finer cells, tallest in the middle, licking and
  swaying, white-yellow base to dark red tips; sparks that turn into growing gray smoke. Was a flat 3-row block of squares.
  Checked in `tools/OfflineRender` (scene `fire`, camera moved closer). The picture's fires now stand on the foredeck and the
  flight deck (they were above the superstructure, so the cells rose over the masts).
- `Models.LooseReady`: a control quad through GL is drawn and read back after the DrawMeshNow test and logged (`control quad
  through GL reads ...`): both 0.00 means the test's read-back is at fault, not DrawMeshNow. Behaviour unchanged.
- The picture's title is the clicked row's name (it was the category's), build 07:5x.
- Not done: the wake ("not supposed to be smooth": not yet clear what is meant); the pictures not named above are unchanged.

## 2026-11-11 (night) - "?" pictures redone properly

The first pass that day (models from a quick loader) was wrong and is replaced: it drew a ship as its bare hull sunk to the middle
of its bounding box, and sent every triangle through GL one by one each frame (slow with several ships).

- `src/ModelPreview.cs` (`PvModels`) now assembles a unit as the game does (ObjectBaseLoader.BuildModelHierarchy): the main mesh
  plus every submodel of `[Submodels]` / `SubModelN` at its `Parent` / `Position` / `Rotation` / `Scale`, from the prefab's named
  children. Left out: crew, afterburner flames, IsVisible false, DisplayWhenTransport, a submarine's surfaced-only parts, aircraft
  landing gear, and anything under a left-out part. Model space = the unit's own space in game units (ship origin on the waterline).
  Checked offline against the game files (`tools/prefab/assemble_check.py`): Ticonderoga 169.7 x 19.1 m, F-14A 19.0 x 19.0 m,
  Los Angeles 107.8 m, parts in place. Logs each model once (parts, triangles, size).
- `Models.DrawLoose`: such a model in the live look - depth, then the model shader (`GpuShade`, new `Begin` on plain camera axes)
  or the flat front colour, then edge lines - with `Graphics.DrawMeshNow`. `Models.LooseReady` tries once whether DrawMeshNow
  follows the picture's GL matrices (logged: `"?" picture models: ...`); if not, models go triangle by triangle at the far level
  of detail (`Scene.DrawParts`, now with a colour).
- All pictures rewritten (`ScenePreviewDemos.cs`): side colours, close camera, true size where the picture is close, compressed
  distances with the munition drawn bigger than life where a munition and its range share a picture. Beams start on the real
  SPG-62 dish / CIWS mount (`Set.Node`). Fair mode shows the enemy ship where it is and the live track drawing per fix (cases
  5 s each). Seeker: three preset missiles in turn. Destroyed: the game's damaged meshes. No text in the pictures.
- Symbols only where the setting is about symbols: fair mode tracks, Symbol sizes, Sonobuoys (both pictures back, without text).
  Labels rows: text help only. Routes rows: text help only (submarine torpedoes keep the torpedo route picture).
- Stand-ins left, named in the code: vapour cone rings (the game's particle effect), gear doors' pose on aircraft, "Seeker start
  from the nose shape" not shown.
- Installed 2026-11-11 03:45 (backup of the build before: backups/SensorView.dll.2026-11-11-4; old demo source:
  backups/ScenePreviewDemos.cs.2026-11-10-before-revamp.txt). Not seen in game.

## 2026-11-11 - "?" settings pictures: decoy line uses the live dash code

- `Scene.Dashed` split: the body is now `Scene.DashedCore` (camera position, axes, near plane, pixel size as plain values);
  `Dashed` (the live callers) only passes the camera in. Same behaviour.
- The "?" picture for "Line from a decoyed weapon to the decoy" (ScenePreviewDemos, DemoChaff) draws its line with `DashedCore`
  instead of its own dash function. Built, not installed, not tested in game.
- The "?" picture for Routes no longer draws a predicted missile route (missiles have no route in the live code; the picture
  had a made-up dash). It keeps end markers and gun aim crosses.
- Still stand-ins in the "?" pictures: label text, vapour cone (the game's own particle effect), the towed-decoy line.

## 2026-11-10 (late) - the game's effects in Sensor View colours

- New `GameFx.cs`: the game's own particle effects drawn as the game draws them, tinted toward our colours (user: "rendering them
  like ingame but with touch of sensor view style is better than reinvent"). Each particle system is baked for the camera
  (`ParticleSystemRenderer.BakeMesh`, world space) and drawn with a copy of the game's material, `_TintColor` (else `_Color`) pulled
  toward ours by GameLookTint, keeping its brightness and alpha. Shifted to the track's position in fair mode.
  - Missile motor jets: short-lived particle systems under the missile (lifetime <= 0.8 s, not named smoke / trail), side colour.
  - Countermeasures: chaff / flare puffs (ChaffCloud `_clouds`), noisemaker and towed decoy bubbles (systems under the object),
    countermeasure colour. Where the game shows one, our cumulus outline / flare dots / bubble rings are left out
    (`HasGameEffect`); the noisemaker keeps its canister ring and drop line.
  - Mach vapour cone: through the same path, the old flat-colour drawing (`ConeSystem`) only as the fallback.
- Settings ([Display]): GameLookEffects (on), GameLookJets, GameLookCountermeasures, GameLookTint (0.5). Not used while
  GameEffectsOverlay or the hybrid view is on. Hooked in `Scene.Draw` after `DrawContacts` (`DrawGameFx`).
- Missile flames as meshes (WeaponSubModel AFTERBURNER) stay hidden (to-do 100).

## 2026-11-10 (late) - fixed sizes capped at the screen size

- To-do 107 made everything huge close in (user: "it is now massive, everything is"): `Scene.Sz` now never returns more than the
  normal screen size (pixels x world-per-pixel). Close in every mark keeps its usual size on the screen; further out it shrinks
  with its real size (SymbolFeet), down to FixedMinPixels. Label offsets follow (SymbolPixelsAt uses Sz).

## 2026-11-10 (late) - "?" pictures drawn by the live code

- The "?" pictures now run the live view's own drawing on made-up contacts instead of lookalike shapes. Split out of the live
  code for this (the live view calls the same pieces, behaviour unchanged): `Scene.DrawContacts` (the contact + end-marker loop
  of Scene.Draw), `DrawLayerCore`, `DrawWake`, `SensorRingCore`, `DrawRangeRings`, `CumulusLook` / `AirBundleLook` /
  `NoisemakerLook`, `Runner.PlaceState` / `LostDim` (fair-mode rules), `Runner.BeyondDrawDistance`, `SoundListener.ListenerPoint`,
  `Terrain.BuildCore` (+ `EnsureMaterial`, `EnsureContourMaterial`). Made internal: `SonarPingsModule.Shell`, `FiresModule.FireAt`,
  `Rounds.AimCross`. The beam glow takes the camera from `_camPos` (was `_drawCam.transform`), so it works in pictures.
  `Contact.MapTypeHint` / `MapLetter`: the NTDS type of a contact with no game object.
- Terrain picture: a made-up island mesh coloured, shaded, shadowed and contoured by the live terrain code
  (`Terrain.DrawPreview`, its own shadow grid; the live grid is put back) and drawn with the live terrain materials.
- Still stand-ins: the label text (the live text is built from game objects), the vapour cone (game particles), route lines and
  the decoy capture line (the live dashes need the game's camera).

## 2026-11-10 (late) - quick preset pickers, no ExtendedGuidance warning

- Presets: the big cards on top of every tab are gone again (back on General only, with save / delete). Instead the side list
  has two compact pickers above "Reset ... tab" on every tab: Presets and Colour presets (built-in, offered, saved), each
  `<` name `>` Load (click twice). `OptionsMenu.QuickPresets` / `Picker` / `SetPick`.
- ExtendedGuidance addon (SensorViewAddons/ExtendedGuidance): no more "ExtendedGuidance installed but not running" /
  "not installed" entries in Problems; only the log line. "ExtendedGuidance changed" reports stay.
- To-do 115 (bug): terrain looks bad in game (saw-tooth light / dark triangles, jagged shadows), screenshot kept.

## 2026-11-10 (late) - presets on every tab, "?" only for pictures

- The Presets and Colour presets cards sit at the top of every tab (not searching), not only on General (`OptionsMenu.Page`).
- The text-only "?" is gone (the text box under a row removed: `_openHelp` / `HelpBoxH`); a "?" shows only where it opens a 3D
  picture (`HelpTopic` or a demo, and not a self-explanatory row). The hover line still shows every row's help.

## 2026-11-10 (late) - "?" opens 3D pictures

- The "?" on a setting now opens a live 3D picture (like the sea-skimmer one) for 66 rows, in 20 made-up scenes drawn with the
  view's own helpers and the live values: fair mode, draw distance, sound listener, terrain (an island in the live terrain look,
  with its shadows and contours), sonar layer, Mach vapour cone, beams cut at the sea, jamming, countermeasures (cumulus chaff,
  puffs, decoy line, towed decoy wash, labels), labels, symbol sizes, seeker cones, radar / CIWS / laser beams, range and radar
  rings, sonar pings, wakes, fires, sonobuoys, routes / end markers / gun aim crosses, destroyed units. The rows beside the
  picture are the scene's settings from the same section; changing one changes the picture. Sea-skimmer strip rows open the
  sea-skimmer picture. Rows with no picture (model shading, debug, mods, keys, hybrid) keep the text box under the row.
  Code: `ScenePreviewDemos.cs` (`BuildDemos`, `DemoTopic`, `DemoScene`, `Demo*` scenes, `Terrain.PreviewLook` / `PreviewColor` /
  `PreviewContour`); `OptionsMenu` `_demoFrom`, `PlainPreview`, demo branch in `PreviewRows`; `ScenePreview.RenderPreview` dispatch.

## 2026-11-10 (late) - "?" help in the settings menu

- Rows that are not self-explanatory get a "?" button; clicking it opens the full help text under the row (click again to close).
  The hover line at the bottom still shows help for every row. Plain rows (76 of them, e.g. Friendly, Opacity, Sheen) and colour
  rows get no "?": the list is `SettingsCatalog.Obvious` (by label). Rows with a 3D preview keep their preview "?".
  Code: `MenuItem.NeedsHelp`, `OptionsMenu.ShowHelp` / `_openHelp` / `HelpBoxH`, help box drawn in `RowBody`.

## 2026-11-10 (evening) - features

Feature batch (user: features first, bug fixes after). Notes 238. Built, not installed, not seen in game.

- **Torpedo search areas: dashed borders, no fill (to-do 108).** Snake band, circle-search capsule, re-attack / spiral rings and
  the ASROC splash area are drawn as dashes like the wake homer's ring (dash = the ring's 72-step spacing for the shape's radius);
  the faint fill is gone. `SceneScan.Band / Capsule / DashedLoop`.
- **Preset key (to-do 73).** [General] PresetKey (default none, menu General / View "Next preset key") loads the next preset each
  press; [General] PresetCycle (cfg only) = which presets and in what order (empty = all, name order). A note "Preset: <name>" shows
  under the main button for 3 s. Works with the menu closed (cfg written once). `OptionsMenu.CyclePreset`, `Runner.Flash`.
- **Hybrid view as a preset (to-do 104).** HybridView stays (menu: "Keep the game's 3D picture (hybrid)") and three new settings
  add Sensor View's own world layers on top of the game's picture: [General] HybridTerrain, HybridGrid (sea grid, rings, ring
  labels), HybridModels - all off = the old hybrid. New presets presets/Hybrid.ini and presets/"Sensor view.ini" (only these lines;
  with the preset key they flip between the two). Game-lighting model shading (mode 3) does not run in hybrid.
- **Afterburner / motor flames not drawn (to-do 100).** User: "take it out, includes munition too, such as Shipwreck". Aircraft
  afterburner parts and every weapon's AFTERBURNER sub-model (WeaponInstance._subModels; also munitions still on the launcher) are
  left out of the model; FlameLevel / FlameReport removed. `Models.AddWeaponFlames / UnderFlame`.
- **Cavitation from the game's own effect (to-do 101).** User: "cavitation in game is already rendered, make it render above
  water too". The game's cavitation ParticleSystem (VesselParameters / SubmarineParameters._cavitation, layer 18 = underwater only)
  is read each frame and its live particles drawn as camera-facing bubbles (own size and colour, a bit brighter); kept simulating
  off-screen. The old propeller plume only for a unit without such an effect. `SceneUnits.GameCavitation / GameBubbles`.
- **Terrain looks, hill shading, shadows, contours (to-do 17).** User: copy the R.A.T.S. Topographic Map mod + War Thunder's shaded
  terrain, both combined. [Display] TerrainLook Topographic (default; that mod's night "Standard" colours and hill-shade rule, MIT -
  THIRD-PARTY-NOTICES.md) / Shaded (gray, sun-lit) / Classic (old); TerrainHillshade 0.8, TerrainRelief 3, TerrainShadows on (height
  grid of up to 768 x 768 cells over the connected chunks, built when that set changes; 64 steps toward the sun per vertex / face),
  TerrainSunAzimuth 315, TerrainSunHeight 35, TerrainContours on, TerrainContourFeet 300 (every fifth + coast bold; sea-bed contours
  50 ... 20000 ft). Chunks re-shade one per frame after a shadow-grid change; a settings change rebuilds them all at once.
  New file `TerrainLook.cs` (Terrain is partial now).
- To-do list: 1 (aircraft radar arc) removed (user); 109 added (revamp fire and countermeasures, folds in 93).
- **Pilots black (to-do 110).** Aircraft crew parts (the [Crew] renderers, or a part named *pilot*) are their own list
  (`Cache.Pilots`) drawn near-black after the body, depth-tested, as the game shows the figure in the cockpit.
- **The game's Mach vapour cone (to-do 111).** User: "render game's mach". About 50 aircraft inis have [Particles] ShockCone; the game
  plays it only between Mach 0.99 and 1.01. Its live particles (and child systems, e.g. the MiG-25 wing vortices) are drawn in the
  full sensor view (mesh particles as their own mesh, others as soft discs) - [Display] ShockCones (menu Scene "Vapour cone at Mach 1").
  `SceneUnits.DrawShockCones / ConeSystem`.
- To-do cleanup (user): 102, 10, 26 dropped; 58 solved; 103 already done.
- **Game's own effects switch (to-do 35).** [Display] GameEffectsOverlay moved from Etc / Debug ("raw, testing") to Scene: "Game's
  own effects instead of ours". On: the game's effect layers show (as before) and Sensor View's own imitations stop - explosions /
  splashes / round puffs (`Explosions.DrawSolids / DrawSplashes`) and the fire boxes (`FiresModule.Draw`). Effects read from the game
  (CIWS tracers, cavitation, vapour cones) stay. Also skips our imitations in the hybrid view.
- **Countermeasure and fire looks (to-do 109 + 93).** From the user's picks in the demo (artifact "Countermeasure Looks" v4,
  SensorView/demos/countermeasure-looks.html):
  - ship chaff: a 3D cumulus cloud - 4 lumps per game puff piled upwards plus a crown lump, cut flat at the lowest puff, ONE outline
    (each lump's camera-facing circle where no other lump covers it + the base footprint's outer edge), fading with the chaff's
    strength (`CumulusChaff`). Replaces the mark + 1/2-sigma rings + puff arcs.
  - aircraft bundle (the game has one ChaffCloud for chaff and flare, e.g. "single chaff/flare bundle"): a smear of 28 twinkling
    dipole dots along its drift + a flare diamond (IR orange) on a dashed track of where it has been (`AirBundle`, `_flareTracks`).
  - noisemakers / sea decoys: 22 bubble outlines streaming out in every direction, no pulse (`Bubbles`); drop line kept.
  - towed decoys: bubbles in a cone behind the decoy, away from the ship, like a propeller's wash (`WashCone`, also on the cable-end
    pyramid in SceneCables.TowEnd) - [Weapons] TowedDecoyWash (on).
  - fires: heat cells - a block of glowing squares (hot middle / bottom, flickering), cells rising and cooling to gray
    (`FiresModule.FireAt` / `Square`); 3 / 5 / 8 by fire level sets width and rising cells.
  - countermeasure text labels off by default: [Weapons] CountermeasureLabels (to-do 93).
- **Offline renderer (user: "render without opening the game").** New `src/Looks.cs`: the pure geometry of the looks (dashed search
  areas, wake ring, cumulus chaff, air bundle, bubbles, wash cone, fire cells) behind an `ILookSink`; the mod draws it through
  `Scene.Gl` (GL lines) and `CoreModules.CanvasSink`, and `tools/OfflineRender` (net8 console, compiles Looks.cs unchanged against
  the game's UnityEngine.CoreModule.dll) draws the same code into PNG strips (4 moments each): `cd SensorView/tools/OfflineRender &&
  ~/.local/share/dotnet/dotnet run [-- scene ...]` -> out/<scene>.png. Scenes: ship-chaff, air-bundle, noisemaker, towed-decoy, fire,
  search-areas. First renders fixed: the cumulus base drew as loose loops inside the cloud (now one straight base line); noisemaker
  bubbles reach further (2.4 x symbol size). Live 3D window (raylib, Raylib-cs 6.1.1): `SensorView/tools/view.sh [scene]` - drag orbit,
  wheel zoom, right-drag pan, 1-6 scene, space pause, arrows step, R reset (Viewer.cs).
- **Cumulus fixed from the 3D viewer (user: "just one cloud", broken outline close up).** Lumps no longer sit on each puff: 7 lumps
  ring the puffs' middle (leaning toward where the puffs are) + 4 crown lumps, sized from the cloud's width so they always merge;
  each lump's TRUE perspective outline (tangent circle seen from the camera) with the covered test along real sight lines
  (Looks.Cumulus takes the camera position; mod passes Scene._drawCam); base line joins the outermost outline/base crossings and
  fades out when seen from above. Towed decoy pyramid moved into Looks.TowedDecoyMark (SceneCables uses it). Viewer: orbit
  direction flipped, Noto Sans text.
- **Cumulus = one 3D cloud, outer outline only (user: "make it a 3d cloud and just outline it").** Looks.Cumulus now builds one
  closed mesh (icosphere, 642 points: a squat rounded body + a soft bulge toward each lump, wider than tall, bottom pressed flat at
  the lowest puff) and traces its outline in the view: the mesh is filled into a 120x120 grid in screen terms, softened (3x3 x2),
  and the 0.5 contour traced by marching squares, then put back in the world on a plane through the cloud facing the camera. No
  inner lines, one outline from any angle (checked in tools/OfflineRender: side, close up, from above).
- **Fixed real-world sizes (to-do 107, user: "implement 107 ... for each").** New `Scene.Sz(pixels, worldPerPixel)`: with [Display]
  FixedSizes (on) a mark's size is pixels / IconPixels x SymbolFeet (600 ft = a symbol's half width), never under FixedMinPixels (6) on
  the screen; off = the old screen size. Applied to: contact symbols and everything sized from them (countermeasure looks, chaff /
  bundle minimums, decoy pulses, drop-line / seabed feet), end-marker X, notch ring, wake-homer turn X, towed / MAD glyphs, fuze ticks,
  aim / impact crosses (SceneWeapons.Cross, ASROC), seeker stage ring, depth-column notches, jammer zigzag amplitude, gun aim cross,
  blast / splash minimum radius (Explosions.DrawRadius), fire cells. Label offsets follow the symbol's real size on the screen
  (`Scene.SymbolPixelsAt`). Left screen-sized on purpose: line widths (grid, laser floor, tracer width), dash spacing, text, draw
  culls (model / edge / plume minimum pixels), tracer glow minimum length. Menu: Display "Fixed real-world sizes", "Symbol size (ft)",
  "Smallest on screen (px)".
- **Shape rules hardened for modded models (to-do 46).** [Display] ShapeRules (on; menu "Place beams and seekers from the model's
  shape"): off = no shape reading anywhere (Radome.Get, Arrays.FaceToward, SceneUnits.DishShape return false -> the old rules).
  Override keys for mod authors' own exceptions files: [Radar:<name>] BeamStart = x,y,z (metres, unit axes) / BeamRadius, or per ship
  [Unit:<ini>] <radar>.BeamStart / .BeamRadius (SceneUnits.BeamOverride; also skips array faces in Scene.BeamStart / UplinkStart).
  New sanity check: a ship's beam start that the shape rules put outside the ship's model box (+25 %) falls back to the sensor's own
  position, logged once per ship / radar (Models.InBox, SceneUnits.ShapeReport). Existing per-rule limits kept (dish 0.5-12 m, array
  panel 5-30 m2, nose cone 3-20 %, module 12 m).

## 2026-11-10

Bug-fix pass (user: "go fix them bugs you see in code"). Notes 236. Built; see the install note at the end of the list.

- **Clicks on the menu / buttons no longer reach the game (to-do 90).** Three leaks closed: (1) a press that began on the options
  menu and was dragged off its edge (a slider, the window) let the camera turn - the press now stays Sensor View's until every
  mouse button is up (`Runner._pressOurs`); (2) the game only honoured our "mouse is over a window" flag while its own HUD was
  shown and one frame late - new `MouseStatePatch` (postfix on `MouseControlState.OnUpdate`) sets the game's mouse state to
  "interface" and stops camera mouse input whenever `Runner.MouseOurs()`; (3) a press on the main button / gear is held the same way.
- **Camera state handed back stale (to-do 88, likely cause of the missing tracers after hybrid on / off).** The view saved the
  camera's culling mask and effect switches once, when it came on, and put those back later. The game rewrites the mask when the
  camera goes fully under water or comes out (0x37531 <-> 0x37631, layers 8 / 9), so switching to hybrid or off after such a move
  left one layer undrawn until the next dive. `OnPreCull` now notices what the game wrote (`_ourMask`) and keeps that as the mask
  to restore; an effect the game switched on meanwhile is restored on.
- **Click a symbol to select it (to-do 105: an illuminated target could not be clicked).** The game selects by a ray against the
  unit's collider - tiny for a far aircraft or missile, while the view draws a much larger symbol. When a short left click selects
  nothing new in the game, the nearest drawn symbol within 18 px is selected (`Runner.ClickPick`, from LateUpdate). Only contacts
  drawn at their true position (show-everything mode, own units, precise tracks). No setting.
- **End X in the wrong place (to-do 50).** A marker used the last drawn position whenever the track was an estimate - a frozen or
  estimated plot can sit miles from the missile. It now takes the game's own end spot also when the weapon was shot down (a kill
  is seen where it happens) or when the last drawn position is stale (not collected on the last frame before the end).
- **Found by a code review (DeepSeek flash agents, each finding checked by hand before fixing):**
  - `Runner.DrawWorld` and `SceneUnits.DrawCavitation`: an error part-way left the GL matrix pushed / a `GL.Begin` open for
    everything drawn after it, every frame (the error is logged once only) - now try / finally.
  - Lost tracks: with more than 500 remembered, the whole fade table was cleared, so every faded track popped back at full
    strength - now only tracks of destroyed units are dropped (`_lostSince`).
  - Wake-homing torpedoes: the remembered target was thrown away as soon as the torpedo's track was lost in fair mode, so its
    wake lines vanished when it came back - kept while the torpedo is alive.
  - `Models.Forget` left the game-lighting caches (`_details`, `_partMats`) holding the last mission's materials.
  - Fair mode: an enemy torpedo's label could show its run stage (homing, reattack), the owner's knowledge - removed for
    weapons that are not yours.
  - Reported but left alone: killer stack not popped when a patched game method throws (needs a Harmony finalizer - avoided
    because of the HarmonyX leave bug); the 10 s shared-illuminator cache; an own countermeasure contact not flagged `Own`.
- **Second pass, Claude's own read (user: "read the code and find bugs yourself"; notes 237).** Read in full: ModelShade, GpuShade,
  ModelEdges, IowaSurprise, Unknown, Models, SceneIlluminators, Guidance, Truth, Scene, SceneCountermeasures, Cats, Arrays, MeshReader,
  SceneAsroc, Layout, Terrain, CoreModules. Not read this pass: OptionsMenu, Plugin, Extensions, ExtensionApi, ScenePreview, the text /
  settings / QA / debug files.
  - CPU model shading: the rim term took a power of a slightly negative number when a surface faced the camera exactly (rounding) -
    NaN, a black vertex that flickers; also with rim 0. Clamped. (The GPU shader already clamps.)
  - Sonar layer and range rings depended on the sea grid: with [Display] grid off (or taken over by a module) the grid spacing was
    never worked out, so the thermocline plane and the range rings were not drawn, and ring labels used the last spacing. The spacing
    is now worked out whenever the grid, the rings or the layer is on (`Scene.DrawGridPass`); in hybrid view it is worked out without
    drawing (the layer plane was sized by a stale spacing there), and ring labels are not drawn in hybrid (their rings never were).
  - Terrain: every chunk's 1200-frame refresh came due in the same frame (a hitch about every 20 s with terrain on); now one chunk
    per frame.
  - Fires: the animation phase added the clock to instance id x 0.37 (a huge number) - the flames moved in steps on units with a
    large id; the seed is wrapped first.
- **CPU model shading on worker threads (user: "would be nice if cpu render is on another thread that is not sea power").**
  `ModelShade` now hands each part that needs new colours to the .NET thread pool (`Queue`: camera, matrix and settings are read on
  the game's thread, the per-vertex arithmetic runs off it into a spare colour array, swapped in and uploaded on the game's thread
  when done; at most 48 parts in flight). The per-frame vertex budget is gone; a new part is drawn flat until its first colours
  arrive. Only [Models] ShadeFallback = CpuShading / no shader bundle uses this path. No setting.
- **Torpedo snake search steady, box ends with the track (user: "snake search is shaky ... box should draw to the end of the path
  rather than the max sensor range, so it looks like a zipper").** The track was worked out afresh every frame and hung on the
  torpedo's position, with sample points that moved with the clock, so every small difference between the game's run and ours shook
  the whole track. Now laid once per search and held in the world (`Scene._snakes`: start time, origin, base heading, end), in fixed
  time steps (`SnakePath`); laid again only when the torpedo is more than 60 m off it or a new search starts. The scan box ends where
  the track ends (was one seeker range further). Its width is unchanged (swing + the seeker's sideways reach). Also applies to the
  ASROC splash preview and the menu preview (box length). Built, not installed (game running).
- **Not fixed: 87 (menu dead while paused)** - nothing in the code explains it; question to the user in the to-do file.
- Second pass: BUILT 12:47, NOT INSTALLED (the game was running). Install `build/SensorView.dll` with the game closed.
- Installed 2026-11-10 (game closed; dll backup `backups/SensorView.dll.2026-11-10-1`); includes the two 2026-11-09 items that were
  waiting (laser spot ring removed, Iowa surprise sides). Not seen in game yet. Source backup `backups/src-2026-11-10-before-bugfixes`.

---

## 2026-11-09

- **Iowa surprise: the player's swapped Iowa keeps the SS-N-19 (user).** Player side -> sv_bb_iowa_fast, enemy side -> sv_bb_iowa_super (Harpoons). Built, not installed (game running).
- **Laser spot ring removed (user).** Scene.LaserBeam no longer draws the circle at the lit spot. Built, not installed (game running).
- **Iowa surprise ([Debug] IowaSurprise, off; last row of Etc / Debug).** The only gameplay feature: when a mission loads, each
  player- or enemy-side usn_bb_iowa (player side added the same day at the user's request) has a 10 % chance to become sv_bb_iowa_super (SensorViewTests: the supercharged SV17 test Iowa with normal
  Harpoons, shown as "Iowa"). IowaSurprise.cs: Harmony prefix on SceneCreator.loadVessels rewrites the mission ini's Type; skips save
  files ([File] SaveFile) and does nothing unless the unit file is in a ticked data folder; keeps the mission's variant. User asked for
  it inside Sensor View, any mission.
- **Glow borders softened (user: "I can see the glow borders").** 6 shells instead of 3 (smaller steps), ShellFade squared so the
  vertices next to each shell's outline are already near zero. Installed.
- **Soft beams v5: 3D glow (user: "make the glow particle not 2d").** The flat camera-facing strip is gone; the halo is 3 nested
  frustum shells at 1/3, 2/3, 3/3 of BeamGlowWidth, each fainter, drawn with the beam's own shape (rounded end, sea cut), every
  vertex's alpha faded by how much it faces the camera (Scene.Tri while _shell: ShellFade) so their outlines melt away; then the
  solid beam as before. SceneUnits.GlowHalo; SoftBeam / SoftDisc removed. Installed.
- **Soft beams v4: glow halo on the normal beam (user on v3: dotted blobs - "can't you like layer glow on existing already
  implemented frustum").** The v3 volume shader drew a row of separate blobs and is removed (C# path, bundle entry; shader kept as
  SensorView/removed-SoftBeam.shader.txt). Now SoftBeams draws the v2 camera-facing glow strip as a halo at [Display] BeamGlowWidth
  (2x the beam radius) and BeamGlowStrength (0.5), then the beam's solid frustum exactly as before (rounded end, caps). Bundle
  rebuilt (ModelShade only). Installed.
- **Soft beams v3: real glow volumes (to-do 106; user on v2: "not great", "fix the frustum").** New shader SensorView/SoftBeam in
  sensorview_shaders.bundle: Sensor View draws a box round each soft beam (Scene.QueueVolume / FlushVolumes, after each triangle
  flush; Runner wraps Scene.Draw in VolumesBegin / VolumesEnd), the shader marches the view ray through the frustum (32 steps) and sums
  a soft density (bright on the axis, nothing at the edge, rounded end as a soft dome, dimmer towards the far end) - same look from
  every angle, no flat sheet; a soft fade where the sea cuts it instead of a hard line. ZTest Always (as every overlay: depth is
  cleared after models). Fallback = v2 strips (old bundle, unsupported API, menu previews). Bundle rebuilt + installed with the dll;
  laser real size (LaserRadiusM 0.5, LaserMinWidthPx 3) installed too, user cfg 1.5 -> 0.5. Not seen in game.
- **Laser tube real size (user: "make lazer tube realistic thickness").** [Weapons] LaserRadiusM default 0.5 m (a real
  designator: a few cm at the pod, 0.1-0.3 mrad spread, ~1 m spot at a few nm), new [Weapons] LaserMinWidthPx 3: each end at least
  that wide on screen, so the tube only widens on screen where the real size would vanish. Scene.LaserBeam. Built, not installed
  (game running); user cfg LaserRadiusM to set 1.5 -> 0.5 at install.
- **Soft beams v2 (user in game: glow works but "faints per camera angle", laser line "supposed to be gone", thickness "maybe
  half", "the circle dome at the end ... is not there anymore").** Soft beams are now a glow strip facing the camera (Scene.SoftBeam:
  5-point profile 0 / .55 / 1 / .55 / 0 across, one layer x1.6), same brightness from every angle; rounded ends back as soft half
  discs (SoftDisc, follows RoundedConeEnds); seen along the beam a round glow fills in. Per-angle Facing fade removed. Laser: no
  thin line through the tube (radius 0 = old line), default LaserRadiusM 1.5 m (user's cfg changed 3 -> 1.5).
- **Soft radar and laser beams, laser tube, red laser reflection ([Display] SoftBeams, [Weapons] LaserRadiusM 3 m).** Radar target,
  CIWS and command beams and laser designator beams glow like a flashlight (War Thunder-like, user's screenshots): each corner's
  alpha by how much it faces the camera (smoothstep), no caps - Scene.Soft() before the Link, Frustum's soft path (_ringN, Facing).
  Laser designator: a fixed-radius tube (user: "frustum but both bases same radius", radius a fixed number in settings - Air /
  anti-surface "Laser beam radius (ft)") around the old thin line, which stays as its core. A laser seeker's receive cone (the
  reflection into the seeker) is now in the laser colour, shape unchanged. Seeker / receive cones otherwise unchanged.
- **Game lighting: less plastic ([Models] ShadeGameShadows, ShadeGameDetail, ShadeGameMetallic 0.3).** Shadows: the lit models
  cast and receive the game's sun shadows (only solid models receive; transparent ones don't in Unity's forward path). Surface
  detail: each part borrows the normal map and occlusion map of its own game material (names tried: _BumpMap/_NormalMap/... and
  _OcclusionMap/_AO/...; tiling from the albedo map), still drawn in the side colour; the log lists each game shader's texture slots
  once ("Game lighting: shader ..."). Metallic slider beside smoothness (smoothness stays 0-1: above 1 breaks the shader). Two
  Standard materials per mode (with / without _NORMALMAP); Models.DetailOf / PartMaterials / SubmitList. Built, not installed yet.
  User 2026-11-09 on game lighting: "isn't too shabby, worth the tradeoff". Its open questions above are answered in notes 233.
- **Game lighting for models ([Models] ShadeGameLighting, + ShadeGameSmoothness 0.2).** Models drawn with the game's own Standard
  shader in the side colour inside the camera's own render pass (Graphics.DrawMesh from OnPreCull on a free layer added to the
  camera mask; Models.Submit / SubmitLit / LitLayer), lit only by the game's sun and sky - no added lights (user: "follow ingame but
  don't do fakes"). Set ON in the user's SensorView.cfg (backup backups/SensorView.cfg.before-gamelit-2026-11-09). Built, NOT
  installed, not seen in game. Open questions (paid DeepSeek checking -> scratchpad game-lighting.md): sun culling mask, forward vs
  deferred, fog, free layer.
- **"Model shader needs rebuilding" warning.** The shader build script writes sensorview_shaders.version (the Unity version that built
  it); Sensor View puts a red line in its Problems box when the game runs another Unity version, or the package will not load, holds
  no shader, or has no code for the graphics API - shading falls back meanwhile (GpuShade.Rebuild). Not installed.
- **Edge lines back, as an option.** The model outline lines from 2026-11-02 (ModelEdges.cs: hard and open edges, worked out once per
  mesh; taken out that day for the "cactus" on faceted domes) return under **[Models] EdgeLines** = Off / FlatOnly (default: only
  while models are drawn flat - shading off, or no shader and ShadeFallback Flat) / Always, with EdgeAngle, EdgeUseShading,
  EdgeMinFeature, EdgeOpacity, EdgeGlow, EdgeMinPixels (menu Etc / Model shading). Not installed.
- **Model shading on the graphics card, with fallback (to-do 102, stage 1).** Sensor View now loads its own shader
  "SensorView/ModelShade" from sensorview_shaders.bundle beside the dll (GpuShade.cs) and, when it loads and is supported, shades the
  models per pixel with it (same formula and [Models] Shade* settings, the game's own meshes and normals, no CPU work). Missing / not
  loading / unsupported: **[Models] ShadeFallback** decides - CpuShading (default, ModelShade.cs) or Flat (the old look).
  **[Models] ShadeOnGpu** (on) switches the graphics-card path off. Shader source + Unity build script in SensorView/shaders/ (needs
  the Unity editor the game uses, 6000.0.84f1, to build the bundle - not built yet, so the CPU fallback runs). Not installed.
- **Model shading fixes after the first in-game look** (user: "guardrails and also that zfighting and why is aircraft so
  transparent", "aircraft shouldn't be transparent beside canopy"). Railings / nets / hull numbers - parts the game draws with
  cut-out textures (shader name "Cutout" or the AlphaTest queue) - are left out (**[Models] SkipCutoutParts**, on); aircraft and
  helicopters are drawn solid (**[Models] AircraftSolid**, on), their glass (parts named glass / windshield / window, or a glass
  shader) drawn after the body as a dark see-through tint; the front-surface depth pass now draws the same shaded mesh copies as the
  colour pass (the flicker came from two different meshes); shading budget 100k vertices a frame (was 300k). Not installed.
- **Model shading (to-do 58, option 2).** Models are no longer one flat colour: each model point is lighter or darker by its angle to a
  light that follows the camera, with a soft wrap-around falloff, a dark side that never goes black, a surface glow in the side colour
  running toward white, and a rim light on the outline - the War Thunder-like look picked in SensorView/demos/model-shading.html.
  **[Models] Shading** (on) and ShadeLightAngle -140, ShadeLightHeight 55, ShadeSoftness 0.45, ShadeDark 0.25, ShadeGlow 0.3,
  ShadeGlowWhite 0.55, ShadeSheen 0, ShadeSheenSize 0, ShadeRim 1, ShadeRimWidth 0.8, ShadeContrast 1.15, ShadeSaturation 1.2 (the
  user's values); menu Etc / Model shading. Worked out on the CPU per vertex (ModelShade.cs: a shared copy of each mesh with vertex
  colours, normals from the triangles), again only when the part or camera turns ~1 deg / moves 3 % or a setting changes, 300k
  vertices a frame at most; a part still being copied back from the graphics card is drawn flat until ready. The model glow gain
  (ModelGlow) is not applied to shaded models. Not yet: canopy glass / afterburner as in game (58, 100). Built, not installed.
- **Mod support moved out into separate addon mods (API 8).** Everything in Sensor View that addressed one other mod now lives in
  its own mod under SensorViewAddons/: **Sensor View - ExtendedGuidance support** (guidance states, colours, tracking, end-marker loss
  causes, notching, seeker sweep, EG's dish, datalink-only radars, EG's radar-warning rule, chaff model, its two switches, its
  Problems lines, vouching for EG's HandleEngageTasks patch), **Sensor View - Satellite guidance support** (SATCOM label, satellite
  stand-ins: label, no beam, datalink line) and **Sensor View - Aegis Time Share support** (dish beams follow the turns). Without
  them Sensor View draws everything its own way (SATCOM = "not recognised"). Guided Shells and Metric Units support stay built in.
  API 8: SensorViewModule.GuidanceColour / Notching / SeekerLook / LossCause / ChaffState; SensorViewApi.ReportProblem /
  ClearProblems / TrustEngagePatch; capabilities notching, seekerlook, losscause, chaffstate, problems; SensorViewInfo
  .HasExtendedGuidance deprecated (goes in API 10). Removed: EgStatus.cs, [Display] ExtendedGuidanceStatus / ExtendedGuidanceSweep
  and [Compat] ExtendedGuidance / SatelliteGuidance / AegisTimeShare (now the addons' own rows in the Mods tab). Notes 231.
- **Aegis Time Share mod: stands down for ExtendedGuidance.** While the Euromod Anchorchain Expansion Pack's ExtendedGuidance is
  loaded it switches itself off (EG does its own Aegis) and refuses to be switched on; once EG is gone it switches back on - only if it
  was the one that switched off ([Internal] OffForExtendedGuidance), not if you had.
- **Dish beams follow Aegis Time Share.** With our new AegisTimeShare mod loaded (AegisTimeShare/, notes 230), an illuminator dish
  draws its beam only to the target it is on now (its _targetObject, which the mod turns every slice) - at once, without waiting for
  the dish to come round - and none to the other targets it holds; a held beam ends when the dish turns away. **[Compat]
  AegisTimeShare** (Mods tab, default on). SceneIlluminators.TimeShareActive / TimeShareDish; Scene.Light; HeldBeams.
- **Fix (to-do 91, regression): CIWS beam from a mount that cannot bear.** A mount on the far side of the ship lit the target. The beam
  now needs the target inside the mount's own firing arc (the game's WeaponSystemCIWS.targetIsInFiringArc), also while held between
  bursts. Scene.CiwsBeams / InCiwsArc.
- **Fix (regression of notes 130): ARM cone over the whole ship / installation.** The game clears RadiationSeeker._targetSensorSystem at
  every scan and while the radar is silent, and the cone then fell back to the whole unit. It now keeps the last radar the seeker homed
  on (while it stays on that unit); with none heard yet it draws no cone at all (user: "if not heard, nothing is drawn"). Scene.ArmEmitter.
- **CIWS ricochets drawn (to-do 92).** Rounds bouncing off the sea - the tracer stream's "ricochet" collision sub-emitters the game
  turns on - are read and drawn like the tracers (game tracers on). Rounds.GameParticles / DrawSystem.
- **Unknown guidance: own label line.** The text now sits on its own line under the munition status ({unknownguidance}, after
  {guidance} in the missile layout); the guidance line keeps what Sensor View knows (e.g. Datalink).
- **Colour-blind palette moved to an example addon (to-do 98).** API 7: SensorViewApi.OfferColourPreset(module, name, colours) - a
  palette shows in General / Colour presets as "<name> (from <module>)" with Load; capability "colourpresets". The built-in
  colour-blind palette is gone; examples/ColourBlindPalette offers the same colours (not installed).
- Guided Shells switch text: laser-guided shells (e.g. the Alaska-class cruiser's 203 mm CLGP) are the game's own and always show.
- **Built-in mod support can be switched off.** Mods tab, new section "Built-in support for other mods" (**[Compat]**, all on by
  default): ExtendedGuidance (gates Scene.EgActive, so labels, sweep, notching, illuminators, datalink-only radars and chaff strength
  all fall back to Sensor View's own; its status / sweep rows now show under it), Satellite guidance (Euromod SATCOM + satellite
  stand-ins; off = unknown guidance), Guided Shells, Metric Units (Units = Auto). The Problems box no longer says ExtendedGuidance is
  "recommended" / "not installed" (user: moving away from the Anchorchain Expansion Pack); "installed but not running" stays while
  its support is on. Notes 228.
- **Unknown guidance types (to-do 76).** A seeker type or mid-course correction another mod adds gets nothing drawn for it (no seeker
  cone); what Sensor View knows still draws (datalink lines, the weapon). Its label says "Sensor View does not recognise this
  guidance type"; logged once per type and listed in the Problems box as a hint. Unknown.cs. Built, not installed.
- **Extension debug view + Debug status card (to-do 80).** New switch Etc / Debug "Extension debug view" (**[Debug] ExtensionDebug**,
  default off). While on: everything an extension draws (world canvas and screen) is drawn in that extension's own colour, its name
  and average ms a frame sit at the first thing it drew, label lines it added or changed take its colour, and a top-left panel lists
  every registered extension (Sensor View's own core modules marked *) with colour, average / worst ms, shapes, label lines, or why
  it is off. A "Debug status" card next to the Debug section gathers the rest: Sensor View draw ms, extension total / running / off /
  slowest, the game check (features off after an update, failed patches), the Problems count with a "Show problems" button (scrolls
  to the Problems box), where the log files are, and "Reset worst times". Notes section 227. ExtDebug.cs; Extensions / ExtensionApi
  colour hooks; OptionsMenu DebugCard. Built, not installed.
- Closed without building: 71 (surface search fan - user: shape is fine as is), 67 (EG contributor lines - user: pass, not
  depending further on the Euromod / Anchor Chain side), 57 (bigger options dialog - built 2026-11-02, leftover to-do file). 76 later.

## 2026-11-05

- **Fix: QA "expect" checks never ran.** QA.RunActions strips the word "expect" before handing the line to DebugState.Expect, whose
  parser demanded it - every check failed as "bad expect: view == 1" and each mission ended "0 passed, 0 failed" (found on the first
  full suite run, 13:09). ParseExpect now takes the line with or without the verb. Installed 13:30.
  Second run (13:24) then failed every check "view not drawing": the first frame after "view on" took 14.8 s (models / terrain
  loading) against a 5 s limit, and a check with the view off was only ever answered on a sensor-view frame, so "expect view == 0"
  could never pass. Now: with the view off, checks are answered at once (DebugState.CheckTimeouts); with it on, 30 s to wait for a frame.
  Third run: "view == 1 (got 0)" - QA's steps run on real time, so after the ~15 s first frame the next step ("view off") ran before
  the view-on checks were looked at. QA now holds its next step while checks wait for a frame (later steps move back by the wait,
  DebugState.PendingChecks), and starts its clock only after Sensor View's own mission start (Runner.MissionStarted). A01: 4 / 4.
- **Problems: ExtendedGuidance no longer reported as patching the engagement loop** (it does, and works - it is the recommended
  companion; the warning showed on every mission start).

- **Fix: huge search cones on semi-active missiles** (user 2026-11-05, mission 18 from behind the MiG-31: "massive cones" -> "don't
  draw if not acquired / lost lock", SARH only). A semi-active seeker that has not acquired its target or has lost it now draws no
  cone at all: the 11-03 rule drew its whole search sector instead (ExtendedGuidance "not tracking" in mid-course - an AA-6C: 37 nm
  long, 30 nm across, an AIM-7P 11 x 8 nm), over the scene while the illuminator still guided it. Also no search basket for a semi-active
  seeker without EG and in an anti-ship search phase. Locked: the receive cone as before. Other seekers unchanged. Scene.WeaponLinks.
  Test C12.

- **Units setting** (to-do 69, user 2026-11-05: "have etc tab to change the units"). [Display] Units = Auto / Imperial / Metric and
  [Display] MetricSpeed = km/h / m/s (Etc / Labels and symbols). Auto = metric while the Metric Units mod (3806714186) is loaded,
  with its own speed unit (MetricUnits.Units.Speed, read by reflection), else the game's nm / ft / kts. New Units.cs: every text the
  view draws goes through Units.Convert in TextGL.Add and TextGL.Measure - "12kts", "3.5 nm", "100-300ft", "1.2/3.0 nm" become
  metric with the same decimals (cached per string), so labels, custom layouts, notes, ring labels, end markers and extension panels
  all follow; menu number rows with a unit (draw distance, precise / freeze, sea-skimmer end height, listener distance, air ring
  altitude) and the "?" preview sliders rescale (1/2/5 steps) and relabel "(nm)" -> "(km)". The listener distance and air ring altitude
  rows now show feet in imperial (were metres). Inside, everything stays in game units.
- **Problems: mods that patch the engagement loop.** Problems.EngageLoop asks Harmony every 30 s who patches
  ObjectBase.HandleEngageTasks and lists each (named by the patch method's assembly) as a red "!" item: patching it can trip the
  HarmonyX leave bug (ships stop engaging). Seen in Alternative Weapons Control and Seapower Multiplayer.
- **QA result.json lists the mods of the run**: "mods_ticked" (Mods menu), "mods_code" (every mod dll loaded - Anchor Chain loads
  them ticked or not) and "data_overrides" (per ticked mod, how many base-game systems / unit / weapon files it replaces, e.g. SEAD
  Power: systems 3, aircraft 76 ...). DebugState.ModsJson.

- **Better countermeasure look** (to-do 65, user 2026-11-05: "do B to E, E fallbacks if no extended guidance"). New
  SceneCountermeasures.cs replaces the one ring + pulse: (B) chaff draws every puff the game laid (ChaffCloud._clouds, read by name,
  in Reflect.Checks), held where first seen because the game parents puffs to the launcher, [Weapons] ChaffPuffs; (C) kinds apart -
  chaff cloud, powered decoy (chaff-type faster than 25 m/s: diamond + motion line, "POWERED DECOY"), noisemaker / sea decoy (ring +
  pulse, drop line and depth under water); (D) capture lines: dashed Spoofed line seeker -> countermeasure (getLockedOnCountermeasure /
  _lockedOnTarget / CurrentIntendedTargetObject), note "decoyed (IR / radar / sonar)", own pass after cavitation, [Weapons]
  DecoyCaptureLines; (E) chaff strength + spread: ExtendedGuidance.ChaffModel.Strength / Spread by reflection when EG runs
  (normalised by 0.5 + SpoofChance), else 1.5 s bloom, fade over the last 30 % of DefensiveEffectTime, size from the puffs (min
  25 m); rings at 1 and 2 sigma, alpha by strength; chaff label "CHAFF  34 s". Puff positions dropped 2 s after a cloud stops
  being drawn and at mission end. Built; not installed.

- **Colour presets apart from setting presets, with a colour-blind palette** (to-do 79, user 2026-11-03). Setting presets no longer
  save colours (old files with `Colours|` lines still load them). A new **Colour presets** card in the General tab saves / loads /
  deletes presets/colours/<name>.ini (only colour lines are applied) and has two built-in palettes that cannot be deleted: Sensor View
  default colours, and Colour-blind safe (red-green) - Paul Tol's "vibrant" scheme on Own / Friendly / Hostile / Neutral / Unknown,
  Radar / Sonar / InfraredSeeker, Jamming, Laser, Explosion, Alert, Surfaced; the rest at default. Module colours are not touched
  (like setting presets). OptionsMenu ColourPresetsCard / SaveColourPreset / LoadColourPreset / LoadBuiltInColours / BuiltInColours.
  Built; not installed.

- **Towed gear taken over one kind at a time** (to-do 86, API 6). The take-over feature `cables` is split into `cables.towed` (towed
  sonar arrays), `cables.vds`, `cables.dipping`, `cables.mad` (towed bird + fixed boom) and `cables.decoys`; a module can replace
  just one (e.g. only the MAD mark) and Sensor View keeps drawing the rest. `Replaces "cables"` still claims all five, and the
  user's Mods-tab owner choice for "cables" applies to each kind without its own. Checks moved to the draw sites
  (SceneCables.DrawTow by `TowFeature(KindOf)`, Scene FixedMad / DetectedVds / detected decoys); `Features.Expand`;
  `SensorViewApi.ApiVersion` 6, capability "cablekinds". Example module `MadDiamonds` (examples/ThreatPanel). Built; not installed.

- **Problems list, gear "!" and required-mod check** (to-do 68 + 78, user 2026-11-03). New `Problems.cs` gathers everything that
  is off in one list (rebuilt at most once a second): Anchor Chain not found; ExtendedGuidance installed-but-off or missing (a hint,
  not an error: what Sensor View does without it and how to fix it); features off because a game / mod part is missing after an
  update (`Reflect.MissingFeatures`); failed patches (`Reflect.FailedPatches`); extensions switched off after an error or refused
  (API too old); addons calling deprecated API (`Problems.Deprecated`); errors logged once (`Plugin.Errors`). Shown as a "!" on the
  gear (orange = hint, red = something broken), a one-line banner at the top of every menu tab with a Show button, a **Problems**
  card at the top of the Etc tab ("No problems." when empty) and an 8 s note under the main button at mission start
  ("Sensor View: ... - Etc / Problems"). EXTENSIONS.md section 7: API deprecation rule (thin wrappers kept two versions, logged and
  listed in Problems) + API changelog. Texts `problems.*`. Built; not installed.

- **Colour wheel picker** (to-do 85, user 2026-11-05 with a picture). Clicking a colour row's swatch in the options menu opens a
  popup under it: a hue/saturation wheel (drag the ring; hue = angle, saturation = distance from the centre), a brightness slider
  (dark -> full colour, round knob) and the swatch + hex box. RRGGBBAA values keep their alpha. Every change goes through
  `SetValue` (deferred) and applies live. The wheel / ring / knob textures are built once; the slider gradient is rebuilt only when
  hue or saturation change. Closes on a click outside, Esc, a tab change or the menu closing; the page under it takes no hover or
  clicks while the mouse is on it. `OptionsMenu` ColourBox -> Swatch / HexField / OpenPicker / ClosePicker / PickGuard /
  PickerHot / DrawPicker / PickMove / PickerTextures / ToScreen. Built; not installed.

- **Raw game-effects overlay** (to-do 35, user 2026-10-29: "try overlaying the game's own effects"). A testing switch lets the
  game's own tracers, smoke, splashes, explosions, fires and missile exhaust draw in the sensor view by OR-ing their render
  layers into the camera's culling mask (normally 0); Sensor View's own explosions and fires stay on. `Runner.GameEffectLayers`
  collects the layers of active `ParticleSystemRenderer` / `TrailRenderer` / `LineRenderer` objects at most every 2 real seconds,
  drops any layer that also carries an `ObjectBase` unit's `MeshRenderer`, caches the set and logs it once at Info;
  `GameEffectsChanged` reapplies the mask at once and the mission-end reset drops the cache. [Display] GameEffectsOverlay (default
  false, menu General / Debug "Game's own effects (raw, testing)"). Built; not installed.

- **ExtendedGuidance's seeker search sweep** (to-do 66, user 2026-11-03). A searching EG radar / IR seeker now draws its narrow
  beam where it looks right now, moving inside the dimmer search cone: EgStatus.SeekerLook reads EG's `Runtime.States` ->
  `State.Track` (`LookDirection` for infra-red, `Antenna.Direction` once initialised for radar) and `State.Config.Profile`
  (`Beam`, `Antenna`; an AESA widened by the off-boresight cosine; IR uses the missile's `_seekerFOV`), only with `Mode` 0 and
  cached once a frame per missile; Scene.SweepBeam draws it only when narrower than the cone. [Display] ExtendedGuidanceSweep
  (Mods tab). Built; not installed.

## 2026-11-04

- **Final test suite** (user: manual with mods, manual without mods, automated; one simple case per mission, intel on what to
  test / expect / possible faults; together every code path). 64 cases in 8 areas (SensorViewTests/TEST-PLAN.md), generated by
  SensorViewTests/tools/make_suite.py: 62 missions with mods, 52 base-game-only missions (user missions folder, load with no
  mod), 36 QA requests with expect checks; every unit on Hold; logging preset presets/Testing.ini. Not run yet.

- **Debugging for automated tests** - new `[Debug] DebugRecord` keeps every filtered shape per frame (kind, from, weapon, target,
  radar, colour, opacity) and writes it with the contacts (drawn / true positions, label lines), markers, notes, extensions, feature
  owners, counts, perf and `Plugin.LogOnce` errors to `debug/state-<time>-<name>.json` (also `state-latest.json`), on a timer
  (`DebugDumpSeconds`) or on request (`dump <name>`, `debug-command.txt`). `QA.RunCommand` runs QA actions without a request;
  `Runner.Update` polls `debug-command.txt` every real second and logs each command and result to `debug/commands.log`. New `expect`
  action (metric / label / contact checks against the next drawn frame's snapshot, PASS / FAIL in the QA log, `qa/<label>/result.json`
  with the pass / fail counts at the end of a run). Built; not installed.
- **Hybrid view** (to-do 82; user: "renders 3d and sensor view stuff but doesn't modify the 3d world and 3d models") - the game's
  normal 3D picture with Sensor View's overlay on top: OnPreCull leaves the camera, effects and world alone and DrawWorld skips the
  terrain / grid / models passes, adding only the overlay passes. [General] HybridView (menu General / View), button says HYBRID;
  ForceVisible and the CIWS particle culling change do not run in hybrid. Built; not installed.
- **Terrain edges chamfered** (to-do 60, user: "connect them so there are triangles filling the square gaps") - each inside corner of the loaded terrain's square edge is filled with a strip of triangles following the land (Terrain.HeightAt along both edges), coloured like the terrain, one cached mesh rebuilt with the connected-chunk set. Built; not installed.
- **Terrain: no floating islands** (to-do 60; user: units far away get their own terrain chunks loaded, which floated as islands).
  Terrain.Draw now keeps only the chunks connected (x/z mesh bounds touching or overlapping, 2% gap allowed) to the group under
  the camera and hides the rest; the connected set is cached until the visible chunk list changes or 120 frames pass. Built; not installed.
- **Extension API 5, stages 4 and 5** (to-do 74). A module can give any beam or cone a cross-section outline (`CrossSection`; a
  rectangle from `SensorViewApi.Rectangle(halfX, halfY)` = a pyramid with flat ends; sea / strip / ceiling cuts still apply) and
  a "?" preview of its own drawing (`SensorViewSettings.Preview`, on a sea grid in the options menu). Guidance types can be
  described without code by `[Guidance:name]` sections in a SensorViewExceptions.ini (Weapon, MidCourse, Seeker, When; Label,
  Tracking, Illuminator, Link, Cone, Color; first match wins) - new Guidance.cs. Sensor View's own sonar pings and land fires are
  now modules on the API (`CoreModules.cs`, `SensorView.SonarPings` / `SensorView.Fires`, registered with `RegisterCore`, so not
  behind the "Mod extensions" switch); SceneSonar.cs and SceneFire.cs are gone; trails stay in Scene/Trails.cs for now. Canvas
  gained two-colour `Line` / `Triangle`, `HorizonFade`, `PixelSize` and `SymbolPixels`. Example TerminalSarh: flat receive cones
  and a preview. Backup: backups/2026-11-04-before-stage4, -before-stage5. Built; not installed.
- **Extension API 4, stage 3: guidance mods answer the view's questions; cosmetic filters** (to-do 74). A module can say whether
  a radar lights a target, which radar illuminates a semi-active missile, whether a seeker is tracking, a weapon's guidance state
  line, and whether a radar only carries a datalink (load order, first answer wins, cached per frame); without one the view keeps
  its own rules (the game's state, then ExtendedGuidance's - the built-in provider). A module can also hide or restyle every beam,
  cone and link just before it is drawn (cosmetic: labels and truth unchanged). The Mods tab marks modules that answer questions,
  filter shapes or replace features. New Truth.cs; changed Scene.cs, SceneIlluminators.cs, SceneCables.cs, Runner.cs,
  ExtensionApi.cs, Extensions.cs, OptionsMenu.cs, Texts.cs. Example `TerminalSarh` ("SARH lights only at terminal"). With no such
  module every path gives the old answer. Backup: backups/2026-11-04-before-stage3. Built; not installed.
- **Extension API 3, stage 2: mods can take over Sensor View's features** (to-do 74). 24 features (terrain, grid, models, symbols,
  labels, trails, wakes, fans, layer, fires, cavitation, pings, beams, CIWS beams, seeker cones, links, routes, cables, jamming,
  lasers, rounds, explosions, end markers, radar rings) each with one switch-off test where it is drawn (Features.cs). A module
  lists them in `Replaces`; while it runs and owns one, ours is not drawn and its menu rows are greyed "handled by <mod>". Several
  mods on one: a chooser card in the Mods tab ([Display] FeatureOwners; Sensor View or a mod; default the first in load order).
  Modules can put their rows into a built-in tab (`InTab`, a card "section (module)" at the end) and offer presets the user saves
  with a button (`OfferPreset`; nothing changes on its own). The Mods tab lists the order extensions change labels in.
  `ApiVersion` 3 (`features`, `tabrows`, `presets`), `FeatureIds`, `FeatureOwner`, `Owns`. Example `DotTrails` in examples/ThreatPanel.
  Built; not installed.
- **Bug fixes from the full code read** (user: "fix the bugs"): an ASROC's / parachute torpedo's search area is drawn at the
  torpedo's search depth (it was ~3 ft deep: SceneScan.SplashScan divided the depth, already in units, by 220 again); flight
  distances and model caches of destroyed objects are dropped (their prunes skipped them), and those plus the emission / noise /
  placement / lost-track / shell caches are cleared at mission end; a target's "Notching" line no longer needs its attacker's
  Beams switch (EgStatus.Notched called for every collected missile, once a frame); in SensorViewExceptions.ini ';' '#' '//'
  start a comment only at the line start or after a space, and a value in "quotes" keeps them (rule labels could not hold them).
  Backup: backups/2026-11-04-before-bugfixes. Built; not installed yet.
- **Extension API v2, stage 1: modules as lego bricks** (to-do 74; user: "do features as lego"). New `SensorViewModule` base class
  (override only what you need: Settings, Frame, Label, Draw, DrawScreen, OnEvent; MinApi / Name / Description), registered with
  `SensorViewApi.RegisterModule`. `SensorViewInfo` (`SensorViewApi.Info`): what the view shows and where, selected / followed unit,
  weapons' target, the weapons aimed at a unit, time to impact, ExtendedGuidance state, notching, which units' beams light a
  target, colours by key - read-only, fair-mode safe (insider weapons, plus the "Weapons at us" rule), cached per frame. Screen
  drawing in pixels (text, boxes, lines, rings, corner panels that stack). Events: mission start / end, contact appeared / lost,
  weapon ended (+ the end marker's reason). Module settings (switch, slider, choice, colour, heading) in their own
  SensorViewExtensions.cfg [ext.<id>] sections, shown in the Mods tab under the module's name with its description and
  "x ms a frame" (or its error / "needs API n"), outside our presets and Reset tab. `ApiVersion` = 2, `Has(capability)`; Perf line
  gains "extensions ... slowest ...". Example mod `examples/ThreatPanel` (builds, not installed). API 1 extensions and [Rule:]
  sections unchanged. New ExtensionApi.cs; changed Extensions.cs, Runner.cs (hooks; AddMarker tells modules of every end),
  OptionsMenu.cs (Mods tab), Exceptions.cs (SensorViewApi), Perf.cs, Texts.cs. Docs: EXTENSIONS.md section 3,
  DESIGN-extensions-v2.md (stages 2-5). Backup: backups/2026-11-04-before-ext-api-v2. Built; not installed yet.

## 2026-11-03

- **Third "?" preview: submarine torpedo routes** (user: "do submarine torpedo routes"; written by an opencode agent on the free
  DeepSeek model from my spec - the paid pro run ran out of balance first; user: "skip check and install", so NOT reviewed). The
  Routes row of Subsurface / Submarines' weapons: torpedoes has a "?": a true-size route (straight run, enable mark, search pattern)
  with Mk 48 / SET-65 / USET-80 presets and models, depth and run-to-enable sliders, search-pattern buttons where the data allows,
  labels in ft / nm / kts; per-topic preset lists. Changed ScenePreview.cs, OptionsMenu.cs, SettingsCatalog.cs, Texts.cs (diff
  against backups/2026-11-03-before-torpedo-preview). Built + installed, not seen in game.
- **Second "?" preview: Surface search fan ceiling** (user: "anything simple for you to make another demo"). The row in Etc / Cones
  and beams look has a "?": a surface shot's search cone as the game draws it - cut flat under the ceiling rising from the seeker at
  [Display] SurfaceSearchFanDeg (at most the half angle) and at the sea while ClipAtSea is on - with the whole uncut cone faint and
  its outline, orange marks for the ceiling's start and its height at range (label in degrees and feet). True size (no height
  factor; the Heights row only shows for the sea-skimmer preview). Same missiles, the fan and the sea-cut rows in its setting card.
  Scene.FanScene. Built + installed, not seen in game.
- **Reverted the curved height scale** (user: "just revert it, it looks so cursed curvy"). Back to the straight stretch (Auto factor),
  the camera fit and the uncut cone drawn in a band round the strip. The curved version is kept as
  backups/2026-11-03-before-review-fixes/ScenePreview.cs.curved. Built + installed.
- **"?" preview: a curved height scale, the whole uncut cone shown** (user screenshot: "most of the uncut cone is.. cut" - the band
  clip). A straight stretch cannot show a strip a few hundred feet high and a cone as tall as it is long, so heights go through
  W(y) = sign(y) G h ln(1 + |y| / h) (Scene.WarpY; knee h = the strip's top, G = Auto - the strip's top at ~1/5 of the range - or
  the 10 / 25 / 50 buttons; 1 = true size): low heights enlarged ~G times, high ones squeezed, so the whole cone fits and, with one
  scale for every shape, the strip stays inside it. Long triangles are split (longest edge, under 1/10 of the range) and lines cut
  in pieces before the scale, so the curve is followed. No band clip any more (_noCaps, BandLine, ClipY removed); the camera fit
  uses the scaled cone. Built + installed, not seen in game.
- **"?" preview: the camera fits the whole scene** (user: "still quite big, can you scale down to show everything"). The camera's
  distance is worked out from the scene's extent - the grid, the cone out to its rim at the seeker range, the strip / uncut-cone
  band at the height factor in use (or the true-size cone) - so everything is in the picture; scrolling zooms relative to that
  (Distance 1 = fit), Reset the view goes back to it. The model's drawn size follows the camera distance. Built + installed.
- **"?" preview: automatic height factor** (user screenshot: "it is giant again" - x50 with an SS-N-12 leader at 2000 ft stretched
  the band to ~90 km on a 25 nm range). Heights x now defaults to Auto: the strip's top (seeker or end height) shows at about a
  fifth of the seeker range (factor 1 to 300; ~x15 for the SS-N-12 at 2000 ft, x100+ for a 50 ft skimmer); 1 / 10 / 25 / 50 stay as
  overrides; the hint gives the factor used. The uncut cone's band is 1.5x the strip's top. Built + installed, not seen in game.
- **"?" preview: the strip inside the uncut cone** (user screenshot: "cone ain't right, it should be inside the cone, starting cut I
  mean"). The faint uncut cone was at true size while the strip was stretched x50, so the strip stuck out of it. Both are now
  stretched alike (a slice of the cone stays inside it), and the uncut cone - fill and outline - is drawn only in a band of three
  times the strip's highest point above and below the sea (top / bottom clip planes, no filled cut faces: SceneUnits._noCaps), so it
  is not a pillar. Scene.TrueAround removed. Built + installed, not seen in game.
- **"?" preview: fits, uncut cone from the missile, true size without the strip** (user screenshots: "ui overflow, the uncut cone
  is still there, the full uncut cone is still no going with the missile, almost there"). The picture's height is what is left after
  the two cards (CardHeight), so a setting with four rows no longer runs under the help line. The faint uncut cone (and its
  outline) is squeezed to true size round the missile's height (Scene.TrueAround), not round the sea, so it starts at the missile
  as drawn. Heights are stretched only while the cut strip is shown; with the cut off the whole picture is at true size (no pillar),
  the hint says which. Built + installed, not seen in game.
- **"?" preview: SS-N-12 sandbox, bigger model, end height in feet, sea cut row** (user screenshot: "sea skimmer search cone off
  still shows cut cone", "I mean the sandbox missile ssn12 why is there still no missile and labeled missile", "also meters, it is
  supposed to be ft"). The sandbox is the SS-N-12 (wp_ss-n-12: data + model, starts at its GroupLeaderAlt 2000 ft, free values,
  always cut as a sea-skimmer), labelled "SS-N-12 (sandbox)". The model was drawn (the tiny arrow at the seeker) but at 5 % of the
  range: now 12 % of the camera distance, so it reads at any zoom. End height: the menu row and the preview label in feet
  (MenuItem.Scale: stored metres, shown x3.28084; 0-1000 ft, step 10). "Cut beams and cones at the sea surface" is in the preview's
  setting card (with the sea-skimmer cut off the cone is still cut at the sea while that is on - switch both off for the whole cone).
  Built + installed, not seen in game.
- **"?" preview: uncut cone at true size, readable strip, no locked values, sandbox keeps a missile** (user screenshots: the uncut
  cone became a pillar - the height factor stretched a 100 nm x 30 deg cone - and the strip vanished; "you should not lock values";
  "I meant the sandbox missile literally"). The faint uncut cone (and its new outline: rim at the seeker range, four edges) is drawn
  at true size (its heights squeezed 1 / k); only the strip and its marks are stretched (default x50 - the approved demo used x60).
  The strip is drawn at least 22 % opaque in the preview. Presets only set the starting values and the model; every slider stays
  free. Sandbox keeps the model and values of the missile it came from (always cut as a sea-skimmer). Labels have their own offsets
  (missile above, sea mark below, end height beside). Camera opens closer on the strip. Built + installed, not seen in game.
- **"?" preview: sandbox altitude in feet, 5 to 2000 ft** (user: "sandbox is limited to 5ft rather than 2000"; was 2 to 60 m).
  Built + installed.
- **"?" preview fixes** (user screenshot: "uncut cone, faint is a wedge due to settings, no rendered missile model, and is that
  thing flat? ... also there should be labels for yellow stuff"). The models had loaded (log: Tomahawk 1 part 0.08 units long) but
  Graphics.DrawMeshNow did not follow the preview's GL matrices (a flat red sliver): the model is now the preview's own triangles
  (MeshReader verts / tris, also locked meshes; Own colour x model glow, solid with Munitions solid, lit by its true-shape normal,
  squeezed 1 / k so the height factor leaves its shape). The faint uncut cone is the whole cone (Scene._wholeShape: no sea cut,
  whatever ClipAtSea). Labels over the picture (Scene.PreviewLabel projects a point; the menu draws it): "lower edge reaches the sea
  (N %)", "end height N m", the missile's name. Models.DrawPreview removed. Built + installed, not seen in game.
- **"?" preview: missile presets with their models; "End height"** (user: "models should be preset section, like tomahawk and
  sandbox", "oh yeah and missile models", "just call it end height"). The preview's missile is a preset - Tomahawk (usn_rgm-109b),
  Harpoon (usn_rgm-84a) - with the game's own values (AmmunitionParameters.Create as the game's ResourceLoader: sea-skimming height,
  seeker range as the map draws it, field of view; cut only if Scene.SkimmerType takes it for a sea-skimmer) and its own model (the
  ammunition file's ResourcesFolder + ResourcesRoot prefab via ResourceLoader.getGameObjectResource, its ResourcesMesh part), drawn
  with the view's model material, enlarged to 5 % of the seeker range and not stretched by the height factor; or Sandbox with free
  sliders (they are greyed out for a preset). The row "Strip height at the far end (m)" is now "End height (m)" (text and help too).
  Log line "Preview missile ...: N model part(s), size" when a preset is picked. Built + installed, not seen in game.
- **Fix: the "?" preview was upside down** (user screenshot). Scene.PreviewCamera now uses GL.GetGPUProjectionMatrix(proj, false)
  (true flipped it in game, D3D11 under Proton). Built + installed.
- **"?" previews in the options menu - prototype on the sea-skimmer search cone** (user: "I want like that demo you show me, shown
  when clicking '?'", "prototype for 1 setting the ASM seeker cut"; DeepSeek flash researched the routes, scratchpad
  ingame-html-research.md: Noesis XAML and a mod-rendered RenderTexture feasible, UI Toolkit unusable, the game's own Vuplex Chromium
  runs under Proton but with the GPU off, system browser works). Route taken: Sensor View renders it itself. The row "Sea-skimmer
  search cone" has a "?" (MenuItem.HelpTopic); it replaces the page with a live picture (Scene.RenderPreview, from Runner's post-
  render hook into a RenderTexture, own orbit camera, heights exaggerated): a sea grid, a skimmer, its search cone made by the
  view's own FovFrustum with the live settings, orange marks where the strip meets the sea and at the far-end height, the uncut cone
  faint. Drag to turn, scroll to zoom. Under it: the setting's own rows (they change the game) with an explanation, and preview-only
  controls (altitude, seeker range, field of view, heights x1/10/25/50, uncut cone, reset view). Back / a tab / a search closes it.
  Built + installed, not seen in game.
- **No cone onto a target the seeker has lost** (user: "radar being able to keep track of aircraft and seeker receive cone just
  fades doesn't seem right"). While ExtendedGuidance has no live track (its status has " / ": coasting, memory, reacquiring -
  notched, clutter, jamming ...) the seeker hears nothing from the target: the semi-active receive cone and the active / passive
  tracking cone are not drawn; the seeker's search cone (radar colour, along the nose - where EG steers on its estimate) is,
  when search cones are on; the cone onto the target comes back when EG reacquires. Replaces the 35 % fade (EgFade removed). The
  launcher's beam is right as it is: EG patches SensorSystemRadar.GetRangeInternal (its SNR range, clutter and notch included), and
  TargetBeam drops a beam beyond that range - so it shows only while the launcher's own radar still sees the target (the AI beams
  the missile's path, not the launcher). Built + installed, not seen in game.
- **Game check at mission start** (DeepSeek review's "what I would do next" #1; user: "1 sounds good"). Reflect.CheckOnce, at the
  first mission start: every game / mod member Sensor View reads by name (31 game ones - torpedo search states, tow sensor, gun /
  CIWS rounds, dish mount, best track, mouse-over flags, RBU depth, laser designator, link-loss reason, cfg orphans, land fires - and
  ExtendedGuidance's / Guided Shells' when those mods are loaded) is looked up with plain reflection; all there = one info line
  "Game check: all N ... are there", else one warning block "these features are off: <feature>: <member>" plus any Harmony patch
  group that failed at start-up (Plugin's patch catch blocks now report to it). Keep Reflect.Checks in step with new name lookups.
  Also checked (review #4): Rules.ParseColor / Layout Num throw on bad input by design and their callers catch per rule / per line
  (warning, the rest of the file still read) - no change. Not done (user): EG adapter file, label cache versioning, quit save.
- **Code review fixes** (user: "make deepseek give a mod code review" - whole mod, DeepSeek v4 pro, scratchpad code-review.md;
  "just fix anything you think is definitely wrong"). (1) Game fields read by name in static initialisers (SceneScan torpedo search
  states, SceneCables tow sensor, Runner best track, QA) used AccessTools.FieldRefAccess, which throws in the class's static
  initialiser - one renamed field after a game update would have stopped all drawing (Scene / Runner). Now Reflect.Field (null +
  a warning) and each use checks it, so only that feature goes. (2) The options menu puts GUI.matrix / GUI.skin back in a finally.
  (3) Cats.Forget at mission end (its cache kept destroyed units). Not changed: BlastPatch on Blastzone.CreateExplosion (loops, the
  HarmonyX leave-bug shape) - not shown to break anything, and the Euromod pack patches the same method anyway. Backup:
  backups/2026-11-03-before-review-fixes. Built + installed.
- **Notching shown** (user: "some stuff like [notching] is not visible", "Change code, and yes notching"). ExtendedGuidance's radar
  kernel flags a notch when the intended target's echo is lost in clutter and most of that clutter has the target's Doppler (target
  crossing the seeker's line of sight); each seeker update stores it in State.StatusReason. EgStatus.Notched reads it (State.Mode 0
  = seeker on, State.Intended = the target): an orange dashed ring, a fixed size on the screen, round the target while any seeker
  has it in its notch (tracking cones of that group on), and the target's label gets "Notching" (new field {notching} in the
  default unit layout; your missiles, or Show all units on). The missile's own label already says e.g. "ARH coast / notch (4s)".
  Platform radars: EG replaces SensorSystemRadar.GetRange with its SNR-based range, which Sensor View already uses to drop a beam
  on a target the radar cannot reach - a notched fire-control target loses its beam (no per-radar notch flag is stored, so no mark
  there). Built + installed, not seen in game.
- **Euromod AC Pack audit follow-ups** (user: "euromod may mess with the mod ... have deepseek pro look into it"; DeepSeek v4 pro
  read-only audit, scratchpad euromod-audit.md: no errors in the log, Harmony overlaps all coexist). Fixed: a SATCOM missile
  (MidCourseCorrection=4, the SATCOM mod's SATCOMMCC - not a base-game value) had no guidance line: now "SATCOM"
  (Runner.IsSatcom; no link line - it has none). A miss while ExtendedGuidance blamed jamming reads "missed X (jammed)" again (EG
  zeroes the native jam deviation Ends.Missed reads). Checked and not a problem: EG writes the native seeker lock back every
  update (Runtime.Publish sets _lockedOnTarget / clears it while coasting), so tracking cones follow EG's track. Left as cosmetic:
  multi-stage daughter weapons without labels / links, MissileControlMod phases, EnhancedDecoyMod decoys drawn as chaff. Built +
  installed, not seen in game.
- **Fix: an illuminator stayed on its target after the missile missed** (user, screenshot: MiG-31 cone on the F-15 after its AA-6
  missed, "Target Lost"). The game keeps a missed missile in its radar's channel until it self-destructs, and ExtendedGuidance keeps
  its illuminator through its recovery window (Runtime.Illuminator skips the envelope check then). Scene.PastTarget (target behind
  the missile's flight path and the range opening): such a missile counts as aimed but gives no warning in RadarWarns (no beam, no
  plain-lock beam), and ExtendedGuidance's illuminator draws nothing for it. "Impact in" is not shown once the aim point is behind the
  missile. Draw log gives "the missile has flown past the target".
- **ExtendedGuidance's missile state** (user: "there is notching", then "yeah" to showing it). EgStatus calls EG's private
  Runtime.WriteMissileRow on a stand-in ObjectMissileControlViewModel (made without its constructor) and reads its text - the same as
  the game's selected-missile row: "SARH track", "ARH coast / notch (4s)", "Chaff track", "Guidance ended" ... - at most 4x a real
  second per missile. It replaces the label's guidance line (orange while not tracking, red ended, orange-red decoyed); tracking and
  semi-active receive cones are drawn at 35 % while EG has no live track; end markers add EG's last loss cause ("missed F-15 (notch),
  self-destructed", "track lost: clutter"). [Display] ExtendedGuidanceStatus (Mods tab). Built + installed, not seen in game.
- **Options menu layout redesigned: settings grouped in cards** (user: "I am not satisfied with the settings layout, redesign it, I
  want settings to be grouped"). Iterated on an HTML copy of the menu (scratchpad menu/, screenshots of the old layout and three
  rounds) before the IMGUI code. Now (window 1160 x 760):
  - side list: search box (searches every tab), the tabs, under the open tab its sections (short names, weapon sections indented
    under their unit) - a click scrolls there and unfolds it, a dot marks sections with changed settings, "Reset <tab> tab" at the
    bottom; the close cross is in the title bar (Back button gone);
  - a section with headings is a band (fold arrow, name, "n changed", line, All on / All off) with one card per heading; a run of
    sections without headings (General, most of Etc) is a grid of cards, one per section, with All on / All off in the card title;
    cards in two columns, in order (left column first, split where the columns come out most even);
  - rows: [colour square][hex] (only in cards that have a colour row), text (wraps), reset arrow while not the default, control on
    the card's right edge; numbers have their value box on the right and the slider on a line under the text; a click on a
    switch's text flips it; the row under the mouse is lit and its cfg description shows in a help line under the page (also
    status messages and "press a key");
  - General's presets and reset all are cards in the same grid; Exceptions and Mods are full-width cards;
  - Etc: Debug moved above Colours (the small sections stay in one grid).
  Every control's change is now applied at the end of the IMGUI event (OptionsMenu.Defer), so rows that appear / go with a switch
  cannot break the layout halfway through an event; the preset list is re-read only in Layout events; a typed number no longer
  snaps back to the slider step. New text keys: menu.changed, menu.help_hint, menu.press_key_short, menu.click_again_short,
  menu.from_mods, menu.nav.* (side list names), menu.help.* (every row's help line, default = its cfg description). Backup:
  backups/2026-11-03-before-menu-redesign. Built + installed, not seen in game.
- **No surface cuts on anti-air missiles at all** (user: "I don't want it to appear on dual mode SAM either"). Scene.AntiAirMissile
  (TargetType AAW: SAMs, air-to-air, dual-mode SAMs) keeps the full search cone - no surface fan ceiling, no sea-skimmer strip -
  even fired at a ship (SurfaceFan, SkimNear). Their menu group still follows what they are fired at. Built + installed, not seen
  in game.
- **Fix: an AIM-54 got a surface shot's cut search cone** (user: "aim54 got the cone cut"). The game clears Missile._isTargetAirborne
  whenever the missile has no target object (fired at a track, target lost - Missile / WeaponBase set it only from a target object),
  so Scene.IsAirShot took it for a surface shot and the surface fan ceiling cut its cone. Now a missile with only an anti-air role
  (TargetType AAW, no ASuW secondary) is always an air shot; a dual-role missile goes by what it goes for now (intended target,
  current target, seeker lock), else its target type. Also feeds Cats (its menu group). The sea-skimmer strip was not involved (log:
  only Tomahawk and Harpoon got it). Built + installed, not seen in game.
- **Sea-skimmer strip projected from the seeker, lower edge on the sea at 5 %** (user, screenshot with red lines from the missile: "I
  need it to project like this, also make it 5%"). No start wall: the shape is the cone under a plane from the seeker to
  SeaSkimmerEndHeightM (75 m) above the sea at the seeker range, above a plane from the seeker down to the sea at [Display]
  SeaSkimmerSeaPercent (5; new key - the old start percentages are not read) of the range, and above the sea; faces filled. Menu:
  "Strip reaches the sea at (% of seeker range)". Built + installed, not seen in game.
- **Sea-skimmer strip: 30 % start cut back, as high as the missile there** (user, screenshot of the from-the-missile build: "where is
  the 30% start cut though" - "start at the missile itself at this point" meant the strip's top starts at the missile's height at the
  cut, not that the cut goes). Strip = a straight cut across the heading at [Display] SeaSkimmerStartPercent (30) of the seeker
  range, the top at the missile's height there sloping to SeaSkimmerEndHeightM (75 m) above the sea at the range, the sea below,
  faces filled. Menu: "Strip starts at" back. Built + installed, not seen in game.
- **Sea-skimmer strip starts at the missile** (user: "just make it start at the missile itself at this point"). The start cut and
  [Display] SeaSkimmerStartPercent are gone; the strip is the cone under a top plane from the seeker to SeaSkimmerEndHeightM (75 m)
  above the sea at the seeker range, and above the sea, faces filled. Built + installed, not seen in game.
- **Sea-skimmer strip: starts at 30 %, carrier-tall at the far end** (user, after the true-scale shape drew as a line - "just make it
  start at 30% and have extra high at the end, as tall as a carrier"). The strip is now: a straight cut across the heading at
  [Display] SeaSkimmerStartPercent (30; replaces SeaSkimmerNearPercent) of the seeker range - nothing between the missile and it -,
  out to the range, on the sea, under a top plane from the seeker to [Display] SeaSkimmerEndHeightM (75 m, a carrier's mast) above
  the sea at the range (falls from a high missile, rises from a skimmer). Faces filled. Menu Etc / Cones and beams look: "Strip
  starts at", "Strip height at the far end (m)". Built + installed, not seen in game.
- **Fix 2: sea-skimmer by missile type** (user screenshot: the SS-N-19 salvo's leader at 2000 ft, "Final Alt, Seeker on", full cone -
  "it isn't"; the log had no "Sea-skimmer search strip" line). The game flies an SS-N-19 group leader at GroupLeaderAlt 2000 ft in
  its final-altitude stage, which the first fix left out. Now a sea-skimmer is a missile in a sea-skim stage, or whose data has a
  sea-skim leg (SeaSkimmingStartDistToTarget set) at 100 m / 330 ft or lower (Harpoon, Exocet, Tomahawk anti-ship, SS-N-2 / 12 / 19
  / 22, Penguin, YJ-8 ...; not SS-N-3 12,000 ft, AS-2 3,000 ft, HY-3 985 ft, nor anti-tank missiles), at any height, except while
  launching. Built + installed, not seen in game.
- **Fix: the sea-skimmer strip never showed** (user: "doesn't feel like it changed"; the running build was the new one - cfg had
  SeaSkimmerCut). Scene.SeaSkimming only knew a missile skimmed if its search cone was drawn during the game's sea-skim stage, but
  the seeker usually switches on later, in the terminal run. Now from the flight plan: in a sea-skim stage, or with a sea-skim leg
  (AmmunitionParameters._seaSkimmingAltUnity > 0), under 150 m, not popping up and not in a launch / loft / final-altitude stage.
  LogOutput.log: "Sea-skimmer search strip on <type> (stage, height, near edge)" once per missile type. A seeker locked on a target
  shows its tracking cone, not the strip. Built + installed, not seen in game.
- **Sea-skimmer search cone = the strip of sea its seeker looks at** (to-do 62 reworked; user, drawings + "build to demo first",
  demo https://claude.ai/artifact/KAaxVEBs7uJefwaNGipu2B approved: "seems good but ... after cut there should be something to fill",
  then "implement with an option to toggle it off"). A sea-skimming anti-ship missile's search cone (FovFrustum, both search-cone
  calls) is cut by two planes through the seeker, level across its heading: the top one reaches the sea at the full seeker range,
  the bottom one at [Display] SeaSkimmerNearPercent (50) of it; plus the sea (forced on, whatever ClipAtSea). Every cut face is
  filled (SceneUnits: _botCut / _botN / _botD, _capBot, CapPolygon clips each cap by the planes applied after its own). Sea-skimming
  (Scene.SeaSkimming): the game's MoveToSeaSkimming / MaintainSeaSkimming stages, or after them still under 150 m and not popping
  up; air shots and other missiles keep the cone (and the surface fan ceiling). [Display] SeaSkimmerCut (on); menu Etc / Cones and
  beams look. Backup: backups/2026-11-03-before-skim-cut/. Built + installed, not seen in game.
- **Menu rows now do what their place says** (user: "Check if buttons actually do what they do", then "Just fix everything"; a
  code check of every row's reads). (1) Gun rounds row gone from the torpedo / ASW sections (shells are only ever anti-air or
  anti-surface; RoundsBy has no ASW copy). (2) Wake-homing torpedoes' wake cone follows Search cones (searching) / Tracking cones
  (else), not only the beams switch. (3) Weapon data in labels also on torpedo labels (row t..s d..nm in the torpedo layout).
  (4) Life rafts and sea mines (Vessels in the game) and ejected pilots (a Bomb) are a kind of their own (Kind.Misc, cfg [Misc]):
  their labels / trails / models in Etc / Other units / Survivors and mines (seeded from the Ships values once), and [Misc]
  ShowSurvivors - "Show surface ships" no longer hides survivors. (5) All on / All off leave the special switches alone (Sensor
  view, Show all units, the game's Hide unidentified). (6) Unread copies removed from the cfg ([*.ASW] GunRounds, [*.AntiSurface]
  SeabedColumns(ForAll)). (7) Towed gear per unit kind: [Ship|Submarine|Air] TowedGear (towed arrays / VDS / decoys, a
  submarine's arrays, an aircraft's MAD / dipping sonar), seeded from [Display] TowedCables. (8) Munitions on a pylon follow their
  own weapon group's Munition models switch (Cats.Carried: the carrier's kind + the munition's group). Migration PerTypeLayout 4.
  Colours stay shared across types. Backup: backups/2026-11-03-before-row-fixes/. Built + installed, not seen in game.
- **Fix: aircraft models showed no munitions on their pylons** (user: "munitions isn't rendered in sensor view on aircraft so look
  like they're carry nothin"). The game makes each loaded missile / bomb a real WeaponBase parented to its station
  (WeaponSystemHardpoint.createAmmunitionObjectInstance); Models.Refresh left every child ObjectBase out of the unit's model (to keep
  aircraft on a deck and towed decoys apart), and an unlaunched weapon is not drawn on its own - so they vanished. Unlaunched weapons
  under a unit (not countermeasures) are now drawn with it from their own list (Cache.Carried), outside the unit's size and shape (nose,
  radome / radar-position rules, cone sizes). [Display] CarriedMunitions (on; menu Etc / Models look). Backup:
  backups/2026-11-03-before-carried/. Built + installed, not seen in game.
- **Options menu: weapons under each unit, foldable sections, colour boxes on rows** (to-do 63; user: "forget ASM, AAM and
  torpedo, each ship gets its own weapons section", then "Long page", "Countermeasures section", "Share tab", "just do the rest
  yourself", rows "[Color preview square if applies][color hex input if applies][text][checkmark]"). (1) Tabs: Surface / Ground,
  Subsurface, Air, General, Etc, Exceptions, Mods. Each unit tab is one long page: the unit (Show / Around the ship / Sensors and
  gear / Model), then its weapons (Ships': anti-air (SAM, CIWS, guns), anti-surface (SSM, guns), torpedoes and ASW; Ground units':
  anti-air, anti-surface; Submarines': anti-surface (SSM), torpedoes; Aircraft's: air-to-air, air-to-surface (+ laser designators),
  torpedoes and ASW (+ sonobuoys)), each with headings On the launcher / In flight / Effects / Munition models / For every unit,
  then its countermeasures. Ground units share the Surface tab. (2) Sections fold (weapon, countermeasure and colour sections start
  folded; [General] MenuFolds remembers) and have All on / All off. (3) Rows: colour preview + hex box (where the setting draws in
  a colour: cones radar / sonar, wakes, fires, explosions, splashes, gun / CIWS rounds, lasers, sonobuoys, mines, side colours ...;
  shared colours - changing one changes it everywhere it is used), text, control, Reset. Window 980 wide. (4) Countermeasures per
  launcher kind: Role.Countermeasure (Cats: chaff / decoys / noisemakers by their _launchPlatform), [Ship|Submarine|Air
  .Countermeasures] Countermeasures + Labels, seeded once from the old [Display] Countermeasures (PerTypeLayout 3). Backup:
  backups/2026-11-03-before-unit-sections/. Built + installed, not seen in game.
- **Every label laid out by an editable layout; every text editable** (user: "make every text editable, modular or something,
  maybe if someone even wanted to add another line", then "what if someone don't like the text and they decide to change it's
  layout, that is the problem I want it to be solved", "yes sound good"). (1) Layouts (new Layout.cs): Runner now fills named
  fields per label (LabelFields: name, lost, detected, speed, relspeed, noise, emission, visible, depth, altitude, impact, phase,
  guidance, fuel, wire ... with _kmh / _m variants) and a layout renders them: Row = segments split by | (Separator, own colour),
  parts split by + (Join), {field} / {field?} / {self.path}; Color.<field>, OffsetX / OffsetY, LineSpacing. Our layouts (unit,
  missile, torpedo, failed, compact, unguided, survivors, sonobuoy, mine, countermeasure, paratrooper, marker, towed) are
  Layouts.Defaults in the same ini format; a SensorViewLayout.ini in our folder or any ticked mod replaces a layout by name, or adds
  one for a single unit / weapon file ([Layout:wp_rkr_slava], wildcards). Labels look as before (spacing between name and
  "(R/E)" now one space; missile stage "cruise  seeker on"). End markers and towed-gear labels also go through layouts, and end
  markers now through extensions (SensorViewLabel.IsMarker). (2) Text table (Text.cs, Texts.cs): ~230 keys - label words, guidance,
  flight stages, guidance-lost reasons, end-marker reasons (as {0} formats), 3D notes, the button, the menu's own words, and every
  menu tab / group / row (menu.tab.* / menu.group.* / menu.row.<section>.<key>). SensorViewText.ini [Text] key = text, [Replace]
  find = replace (every drawn label / note / marker, game names too), [Options] TitleCase. (3) API: SetText, GetText,
  AddTextReplace, SetTitleCase, SetLayout, RegisterField. (4) Mods tab: per-file mod lists for all three files, "Write the
  templates" (SensorViewText.template.ini, SensorViewLayout.template.ini), "Read the files again" (also on the Exceptions tab).
  Files load at plugin start (text) and every mission start. Tested offline: a harness rendered every default layout from the
  built dll (matching today's labels) and a custom one-line layout with escapes, separator, colour, spacing and offset. Docs:
  EXTENSIONS.md. Not seen in game.
- **Mods can change labels, not only add lines** (user: "I want mods to be able to change up labels"). (1) Every line the view
  builds now has a kind (name, speed, relspeed, noise, emission, visible, depth, altitude, damage, activesonar, cavitating, impact,
  stage, guidance, warning, fuel, wire, status, failure, destroyed; plain labels name / line2-4): Runner.Lines is a LabelLines (list
  + parallel Kinds). (2) Code API, SensorViewLabel: Count, Text / Kind / ColorOf / IsInline / Find; Set, SetColor, Remove (a
  same-row line after a removed row start moves up to start its row), Insert (never splits a row), Add, AddInline; Rename, Replace,
  Hide, SetColor(kind), ColorAll; Failed; BuiltInKinds. (3) Rules: Rename, Hide, Replace.<kind>, Color.<kind>, LabelColor, Position
  (top / bottom / after <kind>) - a rule may now have only label changes. (4) Extensions now run on labels with "One stat per line"
  off, on failed weapons (before the red X), and on plain labels (decoys, buoys, mines, survivors). Docs: EXTENSIONS.md,
  SensorViewExceptions.ini header (installed copy updated). Built + installed, not seen in game.
- **Options menu: ten tabs, no pictures, solid; simple gear and a fold arrow on the small button** (user: "the gear icon look too
  complicated, make it simple looking"; "Forget the drawings, make menu not transparent anymore and a button to collapse the mini
  menu"; tabs "Surface/Ground-Subsurface-Air-ASM/SSM-AAM/SAM-Torpedo-General-Etc-Exceptions-Mods"). (1) Tabs: Surface / Ground
  (ships + ground units themselves), Subsurface, Air, ASM / SSM (anti-surface / ground weapons), AAM / SAM (anti-air weapons, CIWS,
  illuminators), Torpedo (torpedoes and other ASW weapons), each weapon tab grouped "Fired by ships / submarines / aircraft / ground
  units"; then General, Etc, Exceptions (the SensorViewExceptions.ini files read, every entry, read only, "Read the files again"
  button) and Mods (the ModExtensions switch plus a switch per registered extension, [Display] ModExtensionsOff; mods with their own
  exceptions file). cfg sections unchanged. (2) Every torpedo now counts as the ASW slot (Cats.RoleOf), so a submarine's anti-ship
  torpedo reads [Submarine.ASW], not [Submarine.AntiSurface]; torpedo sea bed rows only in Torpedo. (3) The per-row pictures
  (MenuIcons.cs) removed. (4) The window is always solid; PanelOpacity ("Button background opacity") is the small button's only.
  (5) Small button: the gear is a thick ring with six square teeth; a fold arrow at its right end folds it down to the arrow
  ([General] ButtonCollapsed; drag the arrow to move it). [General] MenuTab (number) -> MenuTabName. Window 900 wide, tab text 14 px.
  Backup: backups/2026-11-03-before-menu-tabs/. Built + installed, not seen in game.

## 2026-11-02

- **Shells back in the view's own colours** (user: "I had no issue with sensor view yellow and red for guided shells"): yellow
  (Style.Shell), guided shells red (Style.GuidedShell); only the shape and size (x 0.85) come from the game's mesh. The colour read
  from the material is still logged ("Shell look"), not used. Built + installed, not seen in game.
- **Shells 15 % smaller, coloured from the game's material name** (user: "the shells needs to be scaled bit smaller, like 15%"). Log:
  the game's shell shader Nils/Effects/MeshLights has no colour property at all ("colour properties: none"), so shells were in the
  view's own shell colour; the colour now comes from the material's name (shell_mat_red / dark_red / yellow / green ...). Length and
  width x 0.85. Rounds.GameShell / ColourFromName. Perf line now also gives the number of draws and the running average (the paused
  run read 0.00 ms; at TC 1 it reads 4.5-7.3 ms a frame against 43-52 ms frames). Built + installed, not seen in game.
- **Radar-bounce (receive) cones rounded too** (user, screenshot: "could see tracking beam rounded, not radar bounce"). A semi-active
  receive cone runs from the target to the missile with the missile end as the cut seeker end (cutEnd 2), and rounding was skipped
  for that case. Frustum now rounds whichever end is not the cut one (a when b is cut), same rules (range-true dome on wide cones,
  half-radius nose on narrow ones); helpers CapPoint / Dome. Built + installed, not seen in game.
- **Rounded ends visible on narrow cones, a switch for them, a performance log line** (user: "I don't see rounded end at all"; "just
  log the performance"). (1) The range-true dome bulges by len x (1 - cos half-angle) - under 1 % of the length on tracking cones and
  beams, so it did not show. Now, where that bulge is under half the end's radius, the flat rim stays and the end bulges out by half
  its radius (a half-ellipse nose); wide search cones keep the range-true dome. SceneUnits.Frustum / RoundCapPoint (_capNose).
  (2) [Display] RoundedConeEnds (menu Etc / Cones and beams look, on): off = flat ends. (3) [Debug] PerfLog (on; menu Etc / Debug):
  every 10 real s in a mission LogOutput.log gets "Perf (...): fps, frame avg / worst, Sensor View draw avg / worst, collect avg /
  worst; last frame contacts, cones, triangles, shells, models, text; rounded ends, draw distance". New Perf.cs; Scene.TriCount,
  Rounds.ShellCount. (4) Shell colour: the game's shell shader is Nils/Effects/MeshLights, which has none of the guessed colour names
  ("Shell look ... colour none" - shells fell back to the view's shell colour); now the shader's own first colour property is used
  and the line lists them. Built + installed, not seen in game.
- **Fix: opening the options menu froze the game** (user). The menu font asked the system for "Roboto" first, which is not installed:
  Unity then failed on every glyph request and logged two lines each time (13,000+ in Player.log within seconds), stalling the game.
  OptionsMenu.GameFont now takes only a family listed by Font.GetOSInstalledFontNames (Roboto, Segoe UI, Arial, Liberation Sans,
  DejaVu Sans in that order), else Unity's default. Built + installed, not seen in game.
- **Options menu in the game's own look** (user: "except for the small overlay, I want the setting page to match the game's native
  ui"). The game's NoesisGUI theme was read from its assets (DeepSeek Flash research; extracted XAML kept in
  SensorView/SensorView-ui-research/: ggm.txt = globalgamemanagers.assets theme, sa1.txt = OptionsMenuView.xaml, sa0.txt = the
  in-mission Window). OptionsMenu now: the in-mission window frame (20 px #1E1F22 title strip, "SENSOR VIEW OPTIONS" 12 px grey, body
  #2B2D31, no border), the options screen's tabs (16 px grey text on a #242629 band; the selected tab light on the page colour with a
  2 px #C04A3C bar on top), section headers 14 px #D7D7D7 with a 35 % rule, labels 12 px #949AA1, the game's check box (20 x 20
  #393D40, red #C04A3C with a dark tick when on; no more On / Off text), slider (2 px track, red up to a round red thumb, white under the
  mouse; value in a #393D40 box), flat #393D40 buttons turning red on hover, dark #242629 text boxes, a 17 px grey scrollbar, and a
  footer with full-width Back / Reset <tab> buttons (Close moved there; the Reset button now works on General too). Font: Roboto if
  a Unity font of it loads, else Roboto / Segoe UI / Arial from the system (LogOutput.log "Options menu font: ..."); the game ships
  Roboto only as a Noesis font. The overlay button and its panel are unchanged. Backup: backups/2026-11-02-before-native-ui/.
  Built + installed, not seen in game.
- **Seeker search cones use the map's range** (user: "worried that one shown in ui is different from what is drawn"). The cone was
  the seeker's own _maxRange (BearingLaunchPrediction.SeekerRange: active range for active radar); the game's map sector
  (SeekerViewModel) uses EffectiveSeekerRange = max(active, passive). Same for 182 of 187 stock guided weapons; differed for the
  Tomahawk anti-ship (20 vs 100 nm) and 3 wake-homing torpedoes (drawn by WakeHomer, unaffected). Scene.MapSeekerRange.
- **Gun shells drawn as the game draws them** (user: "I want the shells to be rendered like ciws, matching how shell render ingame",
  then "you're supposed to make it the same as game's, like the ciws implementation"). The game shows a shell as one small mesh
  (ammunition [Models]: shells_tracer_new / shell_tiny .. large, material shell_mat_red / dark_red / yellow / green), never scaled in
  flight. Rounds.GameShell reads the live mesh like the CIWS particles are read: the material's colour (first of _TintColor /
  _EmissionColor / _EmissiveColor / _BaseColor / _Color / _MainColor, HDR brought to 0..1), the mesh's length and width x its scale, its
  place; drawn with the CIWS glow (GameParticle) along the flight, x CiwsTracerScale, CiwsTracerBrightness. Guided shells keep the
  guided-shell colour; a shell with no mesh gets a small round glow. LogOutput.log "Shell look <ammo>: mesh, material (shader), colour,
  length, width" once per type, to check. Aim crosses unchanged. Built + installed, not seen in game.
- **Rounded cone ends, seeker start moved back, pilots in aircraft** (user, screenshot of the game's map sector: "our cone is flat vs
  ingame rounded", then "round off, for everything, even the tracking cone"; "the seeker base on munition ... too close to nose";
  "aircraft don't have pilot inside"). (1) SceneUnits.Frustum (every cone: seeker search cones, tracking / receive / home-on-jam cones,
  radar and dish beams, extension and rule cones) ends in a dome instead of a flat disc: every rim point |b - a| from the start along its
  own line, the dome's middle on the far end (the seeker's range, or the far side of a tracked target); 6 rings (RoundCapPoint). Left
  flat only when the far end is the obliquely cut one. (2) Radome.NoseCore: the seeker / antenna point is 15 % of the nose cone's length
  behind the radome's base (was 10 % ahead of it); the box fallback [Display] SeekerFramePosition 0.85 -> 0.8 (default and the
  installed cfg). (3) Models.Refresh skipped every [Crew] part (meant for ships' deck crew); on aircraft and helicopters that part is
  the pilot - now kept for air units. Backup: backups/2026-11-02-before-shells-cone/. Built, not seen in game.
- **Draw distance and sound when zoomed out (to-dos 22b, 28)** (user: "do 28 and 22b", "both are options"). (1) [Visibility]
  DrawDistanceNm (menu General / View, 0-300 nm, 0 = no limit): contacts, weapons, rounds, explosions and end markers beyond that
  distance from the camera are not drawn, both modes; the selected unit always is. One check, Runner.OutOfView, now used wherever the
  horizon limit was. (2) [Sound] KeepSoundZoomedOut (on) + SoundListenerDistanceM (300 m), menu General / Sound: the game's
  AudioListener is a child of the main camera, so a far zoom left every sound out of range; with the follow camera further than 300 m
  from its pivot, the listener now sits on the pivot-camera line 300 m from the pivot (still the camera's child and rotation). Works
  with the sensor view off too. New SoundListener.cs (called from Runner.LateUpdate). Backup: backups/2026-11-02-before-sound-drawdist/.
  Built + installed, not seen in game.
- **REVERTED: terminal-only beam for datalink SARH missiles** (user: "actually do it now, no more beam hiding"; to-do 59). From an
  aircraft's radar, a semi-active missile with a mid-course link (R-27ER, mods' R-33 / AIM-7P) again shows its radar's beam on the
  target all flight, whenever the game warns the target - no more waiting for the seeker to come on. The datalink line stays.
  Removed Scene.TerminalHomingMidCourse and its uses in RadarWarns and BeamWhyNot (backup:
  backups/Scene.cs.before-terminal-sarh-revert-2026-11-02). Built + installed, not seen in game.
- **Heading needle is a 3D line** (user: "fails when target is moving directly to or away from target, since pointer is fixed ...
  make it represent direction"). Scene.HeadingNeedle drew the motion's screen direction at a fixed length, so a contact moving
  along the line of sight got a full-length needle pointing nowhere useful (or none at all). Now it is a world-space line from the
  contact along its velocity (bow when barely moving), 1.5 x the symbol radius long (user: "too short, maybe 50% more"): it shortens on screen as the motion turns towards or
  away from the camera. No toward/away mark (user: "nothing extra"). Built + installed, not seen in game.
- **Options menu: a picture per setting** (user: "visual explanation of what the setting is currently doing, for example
  illuminator beam shows radar dish and beam, when off, there is no beam"). MenuIcons: a 56 x 28 picture left of each row, drawn
  once per look into a texture (anti-aliased segments, rings, discs, polygons; 2 px per unit) in the view's colours - the launcher
  and target come from the row's section (a ship's anti-air beams: ship, dish, beam to an aircraft; ASW: to a submarine ...); what
  the setting adds is only drawn while it is on, the rest dims when off; number rows show their value (opacity, glow, symbol size,
  dish tolerance, fan ceiling). ~90 keys mapped; cache cleared on colour changes and preset loads. Window 850 wide. Not run in game.
- **Options menu regrouped by unit and weapon group** (user: "No I want to group it by unit's weapons and the weapon itself which
  are anti air missiles and anti surface/ground missiles and asw weapons", picked "Unit tabs, weapon groups", "also submarine tab").
  Tabs General / Ship / Submarine / Air / Etc; each unit tab: the unit itself, then Anti-air, Anti-surface / ground and ASW weapons
  (Submarine: anti-surface + ASW; Etc: ground units' anti-air + anti-surface), each group holding the mounted systems' beams and gun
  rounds and the munitions' labels, trails, cones, routes, end markers, explosions, models. Slots = unit kind (launcher) x role
  (Cats.cs Kind / Role / Cat; weapon role: air target = anti-air, submarine / torpedo target or ASW ammo = ASW, else anti-surface);
  cfg sections [Ship] [Ship.AntiAir] [Ship.AntiSurface] [Ship.ASW] [Submarine] ... [Etc.AntiSurface]. Migration ([General]
  PerTypeLayout 2): unit sections kept, [Submarine] from [Ship], weapon sections from the first build's [AntiAir] / [AntiSurface]
  (orphans, removed) or the old shared keys. CIWS / illuminator settings under Ship's anti-air group, laser designators under Air's
  anti-surface group, sonar layer / fan ceiling / gun aim rpm under Etc. Built, not run in game.
- **Options menu replaces the panel; switches split per type; Full mode gone; own weapon trails** (TODO 57; user: "plan for the big
  menu", answers: everything, grouped Ship / Air / Anti-surface / Anti-air / Etc with Etc holding off-by-default features, split per
  type, view / mode / search in their own tab, panel replaced, button + gear, search + reset + presets, colours as hex boxes "with a
  preview box"; then "the menu also means no more full mode" and "for the trail, ingame trail sucks, build your own"). (1) OptionsMenu
  (IMGUI window, on top of the game's windows) + SettingsCatalog (every row); search, reset per row / tab / all, presets in
  presets/<name>.ini, key capture, colour hex + preview box (Style.Entries / Apply / Save), InputHandler.typingActive while typing,
  saves when a change is done. (2) Runner: the switch panel (tabs, rows, fold) removed; main button + gear (GearGL); Shift+ToggleKey
  = menu; PanelOpen / PanelTab retired, MenuTab / MenuScale / MenuX / MenuY added. (3) Per-type copies (Cats.cs: Cat, Cats.Of,
  PerCat; Plugin.BindPerType) for Labels, Models (+ opacity, glow, min size, front surface only, hide symbol), Trails, Beams, Drop
  lines, Sea bed columns, cones, Routes, End markers, Weapon data / state, Gun rounds, Explosions, Splashes; ~40 read sites in Runner,
  Scene, SceneWeapons, Models, Trails, Rounds, Explosions; old shared keys seed them once and are marked "NO LONGER READ". (4) Full
  mode -> RoutesForAll, LinksForAll, SeabedColumnsForAll (per type), WakesForAll, CavitationForAll, KeepDestroyedUnits. (5) Trails
  for weapons too (Sensor View's own drawn positions, every 0.25 s, [Display] WeaponTrailSeconds 60). Built, not run in game.
- **Illuminator beam: no waiting for the dish, no flashes** (user, ExtendedGuidance on: "we're waiting for dish while the missile
  says it is already illuminated, don't do that, also I saw some flashes while illuminating target"; then "for the 1.5s rule what if
  missile hit and target switches"). (1) With ExtendedGuidance, the dish EG has given a semi-active missile (its private
  Runtime.States[missile].Illuminator / IlluminationTarget, by reflection; set when EG reserves the dish for the terminal phase) draws
  its beam on the target at once - TargetBeam(force) skips the dish-aim wait (DishOffTarget). (2) Every target beam drawn is held 1.5
  real s (Scene.HoldBeam / HeldBeams): the game's per-frame radar warning (IsGivingRWRWarning) blinks off for single frames. The hold
  ends at once when the target is destroyed, leaves the radar's channels (_associatedTargets / _targetObject), the radar goes off, or
  a single-target dish starts lighting another target. Not run in game. SceneIlluminators.EgIlluminator / HoldBeam / HeldBeams;
  Scene.TargetBeam / WeaponLinks.
- **REVERTED: edge lines, ship part filtering, SPY-1 outlines** (user: "yeah it is not great, revert, and maybe front surface only +
  transparency?"). Back to the morning's code (backup 2026-11-02-before-edges-frontonly) plus `[Models] FrontSurfaceOnly` (kept,
  re-added: Models.DrawParts / FrontMaterials, GL.Clear of the model depth after the models) and the gun-hit explosion fix (kept).
  ModelEdges.cs removed; Arrays.ShapeFaces, Models.ShipParts / DetailKind / ArrayOutlines and the EdgeLines / EdgeAngle /
  EdgeOpacity / EdgeGlow / EdgeMinPixels / EdgeMinFeature / EdgeUseShading / ShipHullAndModules settings gone (old cfg lines are
  ignored). The reverted code is kept in `SensorView/backups/2026-11-02-edges-and-ship-filter-reverted/` (edge detection with the
  smooth-shading rule, the clutter / mixed-detail name lists from all base + Workshop SubModel names). The entries below are history.
- **Edge lines follow the model's shading; mixed detail filled without lines** (user screenshots: "floaties", "radardome cactus",
  "iowa radar beam and also cactus", "a lot of floaters"). (1) `[Models] EdgeUseShading` (true): an edge whose two faces share the
  same mesh vertices (smooth-shaded by the modeller) is never an edge line - round domes, dishes and cylinders are facets 20-40 deg
  apart and drew spiky sunbursts; hard edges have split vertices (ModelEdges.AddEdge / EdgeInfo.Orig). (2) Ship parts in three
  kinds (Models.DetailKind): clutter left out (crew, officers, pilots, boats, rafts, life rings, davits, flags, emblems, hull numbers,
  lights, glass / windows, canvas, cargo, deck equipment and vehicles, chocks, tow bars, markings, interiors, nets, anchor chains,
  ammo boxes); mixed detail (Parts, Trans / "_Trans", railings, fences, ladders, wires, cranes, fittings, accessories, details)
  filled but without edge lines (Cache.FillOnly) - dropping it left antennas and the Iowa's SPS-49 floating without their brackets.
- **SPY-1 / fixed array faces outlined; mod clutter words** (user: "is spy1 on tico dummy, some mod models have unneeded stuff like
  fences", then on the screenshot of the Tico's plain superstructure: "that sucks"). SPY-1A is Mount=Dummy on the Ticonderoga /
  Bunker Hill (no model; the four octagon faces sit flush in the superstructure wall, so edge lines miss them). With edge lines on, a
  ship whose array faces Arrays found from the model's shape (rule 1) gets an octagon on each face (same area, flat sides level, 5 cm
  off the wall, depth-tested): Models.ArrayOutlines, Arrays.ShapeFaces. Detail words from DeepSeek's scan of every Workshop ship's
  SubModel names: railing, handrail, fence, ladder, wire(s/wiring), lifering, anchorchain, davit, chock, towbar, deck vehicles
  (forklift, truck, vehicle, tug, generator), crane, deck markings, windows / windshield / glazing, interior, officer, pilot,
  ammo_box, fitting, accessories, details, helideck nets; exact "net". Avoided (radar / launcher names or inside other words): rail,
  net, antenna, box, container, rig, rope, palm.
- **Ships: detail parts left out instead of hull + modules only; edge lines skip small pieces** (user: "the hangar door is also
  missing, though I do want non working weapons to be rendered, though I still think the lines render are still clutter-y, perhaps
  due to high detail part on hull"). (1) The ship filter is now the other way round: every part is drawn except detail submodels
  (Models.IsDetail, from DeepSeek's count of all SubModel names in 255 base ships: crew / gunner / operator, boat / raft, flag /
  signal, emblem / crest / logo, hull number / modex, lights (not "flight"), glass / canopies, canvas, equipment, cargo, tiedowns,
  paravans, buoys, nichrome, fish; whole names Parts, Trans, Nets, Netting, Boxes; "_Trans" endings except Peel_Group) and what is
  under them - even on a gun mount. Hull and damageable-system mounts are never detail. Panel row renamed "Ships: no detail parts"
  (same key, ShipHullAndModules). (2) `[Models] EdgeMinFeature` (0.03): edge lines that join into a piece smaller than 3 % of the
  part's size (portholes, vents, small fittings on a detailed hull mesh) are dropped (ModelEdges.DropSmallPieces, union-find).
- **Ships: hull + damageable modules only** (user: "only ship should get drawn, even then only modules (damagable) and hull should
  be drawn"; picked "Ships: hull + modules only" - other units keep their whole model). `[Models] ShipHullAndModules` (true), Draw tab
  row "Ships: hull + modules only". On a Vessel: the root model + Deck / Undersides submodels (meshes belong to their nearest
  submodel), and every part under the mount / sensor object / container base of a system with hit boxes (_colliderNames / _colliders);
  each submodel name looked up at every LOD ("<name>_lod<i>"). Wrecks (damage model on), other units, or nothing matched: all parts.
  Size / shapes still from all parts (Cache.Filters); drawing and edges use Cache.Shown. DrawLog: "Ship parts <type>: N of M meshes
  drawn". Models.ShipParts / AddLods / AddSystem / AddModule. Written here (DeepSeek only searched).
- **Gun-hit explosion no longer sized by the ship hit** (user: "explosion draw, on gun at least, is scaled by ship being hit"): the
  game resizes a shell's blast on a ship hit (Blastzone.Init: target under 500 t -> 0.06, else x0.5 - also the game's real damage
  radius); BlastPatch now draws the shell's own AmmunitionParameters._impactSizeUnity when Projectile._hitShip. Explosions.cs.
- **Models: edge lines and front surface only** (user: "improve visibility of 3d models in sensor view, right now it is just a blob";
  picked "Edge lines" + "Front surface only" of four options). (1) `[Models] FrontSurfaceOnly` (true): each model writes depth first,
  then its colour only where it is the nearest surface - still see-through, but decks and inner parts no longer stack into a blob; the
  model depth is cleared after the models, so explosions and lines draw as before. (2) `[Models] EdgeLines` (true): thin lines along
  hard edges (faces meeting at more than `EdgeAngle` 30 deg; winding-independent), open and non-manifold edges, worked out once per
  mesh from welded vertices (MeshReader, so locked models too; one new mesh per frame; meshes over 300k triangles skipped) and drawn
  as a line mesh at `EdgeOpacity` 0.8 x `EdgeGlow` 1.3, hidden behind the front surface when (1) is on; none below `EdgeMinPixels` 40.
  Draw tab rows "Model edges", "Front surface only". DrawLog logs "Edges <mesh>: N triangles -> M lines, t ms". Coded by DeepSeek
  from a spec, reviewed and built here; not run in game yet. Models.DrawOne / DrawParts / MakeMats; ModelEdges (new). Backup
  `SensorView/backups/2026-11-02-before-edges-frontonly/`.
- **Munitions see-through again** (user: "I want missiles to be semi transparent again"): installed cfg `[Display] MunitionsOpaque`
  set to false (config only; the default in code stays true).

## 2026-11-01

- **ExtendedGuidance is the required companion; illuminator fix** (user: "just do the fix, and a fallback if no extended guidance which
  is just whatever we had ... note down required mod is extended guidance"). Required: Euromod - Anchorchain Expansion Pack
  (3784474738) with its ExtendedGuidance sub-mod on (AC Pack settings). Detected by its Harmony patches (euromod.extended-guidance);
  one LogOutput line says which mode. With it: (1) a radar ExtendedGuidance treats as a datalink carrier (its Runtime.DatalinkCarrier,
  by reflection: SPY-1A, eu_AEGIS_BL*, SYR-1, eu_2T_Datalink ...) draws no target beam on any ship, only its datalink line; (2) a
  radar's target beam only when the warning comes through it (radio command linked - checked first, so YJ-17/20 / Tianmu keep theirs -
  or a semi-active missile guided); an active-radar missile's own pitbull warning (RIM-66P, Aster 30) no longer draws a ship beam.
  Without it: exactly as before. Also: a locked dish model still being read back no longer draws a beam ~1.4x too wide for a moment
  (0.7 x box meanwhile, re-read in 15 frames). Not run in game. SceneIlluminators EgActive / EgLink / HideTargetBeam / WarnsThroughRadar;
  Scene.RadarWarns / TargetBeam / BeamWhyNot; SceneUnits.SensorBeam. Required mod also in _info.ini.
- **Afterburner flame only while the game lights it, fading out** (to-do 31; user: "afterburner is drawn but it is always drawn ...
  there should be afterburner ramp down instead of just popping away"). The flame is a model part the game never switches off
  ([FlightControls] AfterBurnerSubModel); it fades it through its material's _Intensity (AircraftAnimation.updateAfterburner: 0 up to
  MaxAfterBurnerIntensity above full military thrust, out over AfterBurnerFadeTime). Sensor View drew every part at full strength.
  Now the flame parts are drawn on their own at that intensity, and when it drops they fade over 0.8 real s; they are no longer part
  of the model's size / nose / stern shapes. Models.DrawOne / FlameLevel / Refresh. In game the user saw no afterburner at all - and
  none in the game's own 3D view either, so the game's intensity really is 0 there (a thrust-based version was built and dropped
  the same day). DrawLog now logs per aircraft type ("Afterburner <type>: ...", again once its thrust goes above 100 %) the flame
  material, its _Intensity and the thrust, to see whether those aircraft never use afterburner or the game does not light it.
- **Beams and cones cut at the sea surface** (to-do 54): radar, seeker, laser and jamming shapes keep the part above the water, sonar-
  coloured ones (sonar- and wake-homing torpedo seekers) the part below; [Display] ClipAtSea, Draw tab "Cut at sea surface". Every cone
  and beam (tracking, search, receive, home-on-jam, radar / illuminator / CIWS / jammer beams) is clipped triangle by triangle.
  SceneUnits.SeaTri / ClipPoly; Frustum, Scene.Cone.
- **Anti-ship search cone as a thick fan** (user: "the excess that goes to the sky is just clutter ... one cut by the sea and one cut to
  not go up to the sky", height "based on range"): a missile fired at a ship or land (not an air shot) has its round search cone cut on
  top by a ceiling that starts at the seeker and rises ahead at [Display] SurfaceSearchFanDeg (3 deg - about 1 nm up at 20 nm) and by the
  sea below. Drawing only. Scene.SurfaceFan; SceneUnits.FovFrustum.
- **The cuts are filled** (user: "the cut is working but there is nothing to fill the gap"): where a beam or cone is cut by the sea or
  the ceiling, a cap now closes it - the points where its triangles crossed the plane outline a convex polygon (the shapes are convex),
  drawn as a fan; the sea cap is cut by the ceiling too. SceneUnits.FinishCuts / CapPolygon.
- **Malfunctions: the same text everywhere, with the game's cause** (to-do 55; user: "some do show and some do not show"). A failed
  munition still flying took a short label path - a red "X name" without saying what failed; only the full missile / torpedo labels
  (reached once destroyed) and the weapon flags said LAUNCH FAIL / SEEKER FAIL, and the end X never said "launch failed". The game keeps
  no cause but a random roll against the reliability in the munition's data ([Guidance] LaunchReliability - only missiles dropped from
  aircraft, at release; SeekerReliability - when the seeker first switches on; WarheadReliability - at the blast; weapon failures option
  on). Now every label and the end X use one text: LAUNCH FAIL / SEEKER FAIL, "launch failed" / "seeker failed" / "dud (warhead
  failed)". (Built first with "failed its NN% reliability roll" - taken out the same day, user: "shouldn't have explanation for
  probability".) Runner.FailText / EndReason.
- **Anti-ship missiles in their search phase keep the search cone when their passive back-up locks an emitter** (user: "in the search
  phase it proceeds to home on emitter rather [than] search, odd"). SS-N-12 / SS-N-19 data: SecondaryPassiveRadarGuidanceType=Full ("detect
  emitting targets and home on them prior getting active target lock"): while its radar finds nothing, the game's seeker locks the
  strongest emitter in view (SeekerBase.searchPassiveRadioEmissionTarget). The home-on-jam cone was drawn before the existing rule
  "a surface shot before its terminal run shows its search basket"; now that rule applies to it too. Scene.WeaponLinks.
- **Dish beams follow the game's own dish; drawn time-share removed** (user, verifying mission 22: "two beam illuminator"; then "read
  games states instead of forcing down a state", "read the dish's rotation", "hide the spy1", "no need to wait for the dish to fully
  rotate"). The two beams from one dish were the game's real dish lock (draw log "radar SPG-62 beam on #6BB4") next to Sensor View's
  time-shared copy. Neither the base game nor Euromod ExtendedGuidance time-shares (notes 199). Now a single-target dish (Targeting, one
  target channel, a mount the game turns) draws its beam once the game's mount faces the target within [Display] DishAimTolerance
  (10 deg); the array of an Aegis-type ship (SPY-1 / eu_AEGIS) draws no beam on targets, only its datalink line. Removed: the
  time-share scheduler and [Display] IlluminatorTimeShare (taken out of the installed cfg), the drawn dish turning (Models.DrawOne), the
  mid-course "no beam until the seeker is on" rule for ships (aircraft keep it). Backup:
  backups/2026-11-01-before-game-dish-aim/. Not run in the game yet. SceneIlluminators.cs (rewritten: DishOffTarget, HiddenArray);
  Scene.TargetBeam / TerminalHomingMidCourse / BeamWhyNot; Plugin.
- **Fix: datalink dashes long and jittering near the camera** (user: "datalink lines are jittery", screenshot of Bunker Hill). Dashed
  stepped along the 3D line with a step size from a three-point guess of the line's length in pixels; with the camera near the ship
  that guess was huge, so steps (and dashes) were tens of pixels and changed every frame. Now the dashes are laid out on screen: cut at
  exact 4 px distances along the line's projection, mapped back onto the 3D line (perspective-correct), only over the part on screen;
  the datalink's pattern is fixed at the ship end (was the moving missile). Scene.Dashed; Scene.WeaponLinks.

## 2026-10-31

- **Fix: shared-illuminator beam in step with the yellow receive cone** (user: "the code fix for tico illumination isn't good, it isn't in
  sync with the yellow beam receiver on the missile, sometimes loses illumination mid way yet still guides just fine" - the drawing,
  not the game). The cone showed whenever the semi-active seeker was on, but the dish beam also needed the game's radar-warning rule,
  `_isGuiding` and the radar's range check, which drop mid-flight (draw log: "missile gives the target no radar warning", "radar not
  guiding"), and a single missed frame released the dish. Now WeaponLinks queues the target for the shared dishes under the same
  condition as the cone (seeker on, not lost / failed / home-on-jam), and a queued target is kept 0.3 real s after the last check, so a
  one-frame miss no longer drops the beam. Not run in the game. SceneIlluminators.QueueSeekerIllumination; Scene.WeaponLinks.
- **Shared illuminators, as real Aegis** (user: "must be like irl, so then make the 4 illuminator time share instead, right now over 5
  the spy1 takes radar beam which is wrong"): ships with a guiding array + single-target illuminator dishes (base Ticonderoga /
  Bunker Hill / Alaska, SYR-1 NTU ships; Euromod's eu_AEGIS_BL* Burkes / Bunker Hill / F127 - one rule from what the ship carries, no
  list). The array never draws an illumination beam; a semi-active SM-2's target gets no beam in mid-course (datalink line only) and is
  lit in its terminal phase by a dish that can see it; more targets than dishes = time-share ([Display] IlluminatorTimeShare 0.5 game s,
  0.4 real s minimum). Sensor View's drawn dish turns with its beam (option a, user); the game's real dish is not touched (Missile.cs
  uses the mount's facing for its arc check). Fallback noted: with the game's own 3D models shown, the real dish keeps the game's
  facing. Drawing only. Mission 22 run (8 SM-2s from Bunker Hill): up to 7 targets shared its 4 dishes, 8 targets lit in turn. New
  SceneIlluminators.cs; Scene.TerminalHomingMidCourse / TargetBeam; Models.DrawOne.
- **Datalink from the array face looking at the missile** (to-do 40; user: "the datalink goes out from there as well"): faces found from
  the model (flat, leaning 5-35 deg, 2.5-6 m, octagon-like, 3+ of one size facing apart - checked offline on the Ticonderoga, Bunker
  Hill and Alaska: four 3.3 x 3.6 m octagons each; in game Bunker Hill 4 faces, Euromod Burke 4 at +-45 / +-135 deg), else 3+ hit boxes
  (Euromod Burke coll_spy1_1..4), else the module point. A beam from an array (a mod's command array) starts on the face, flat on it.
  New Arrays.cs; Scene.BeamStart / UplinkStart.
- **Locked meshes read back from the graphics card**: the shape rules could not read ~45 % of base-game meshes (all of Bunker Hill,
  the Japanese / Chinese ships, ...: imported without Read/Write). MeshReader copies vertices and triangles back once per mesh
  (Mesh.GetVertexBuffer / GetIndexBuffer + AsyncGPUReadback); works in game (Bunker Hill's SPY-1 faces). Mods' OBJ models are readable.
  New MeshReader.cs.
- **Ship radar dish size from its shape** (to-do 19): the dish part's principal axes - true radius = half its face, start = face middle
  (SPG-62: 2.5 m across, beam radius 1.0 m; was the box half-diagonal, 3.1 m radius); no dish part: the mount's own size instead of
  the parents' chain up to 12 m, a round, not flat mount = a radome (start inside it). "Beam start" log lines say which.
  SceneUnits.DishShape / PrincipalAxes.
- **Datalink line overhaul** (user: "it is dashed line and stretches"): dashes are sized by the depth at each step, so they keep the same
  size on screen all along a long line (they were sized by the line's middle, stretching the near ones); the datalink's dashes flow
  from the ship out to its missile. Fix the same day: a line running past the camera froze the game (steps too small to move) - a
  minimum step and a hard cap. Scene.Dashed.
- **Draw log**: "End marker" lines for to-do 50 (blast / game end spot / last drawn spot and how far apart; mission 22: all within
  0.02 nm at 1x), "Illuminators" lines (targets, dishes, each dish's turn and arrival).
- **Fix: locked aircraft silently on the old radar point** (found in the mission 20 runs): an off-screen silhouette sometimes comes back
  empty (MiG-21bis, while the AA-2C drawn right after it was fine) and the failure was kept for the type all session. An empty
  picture is now drawn again ~2 s later, up to 3 times (mission 20: MiG-21bis empty once, then nose cone 1.7 m, antenna 2.4 m
  behind the tip - as on 2026-10-30). A silhouette whose unit died first is asked again instead of cached; every silent give-up of the
  silhouette / nose measurement now writes a log line. Radome.Service / Silhouette / NoseCore.
- **QA: the loading screen's message boxes are closed** (mission 02: a mod's "SpawnPool Effects: wp_ss-n-12_booster(Clone) not found"
  box held the loading screen up - the mission ran underneath, every screenshot showed the loading screen): once a second each box is
  closed and its text logged, with Cancel / Ignore when it has one (the incompatible-mod warning's OK would DISABLE the mods), else OK.
- **QA**: `attack attacker , ammo , target[/n] , shots` action; 900 s waits for menu / mission (41 mods ticked: > 5 min to the menu);
  tools/run-batch.sh. Missions 21b (HMA.8 only - the Sea Lynx mod stays unticked, its incompatible-mod warning blocks unattended
  starts) and 22 (Aegis: Bunker Hill + Ticonderoga + Euromod Burke, 12 Tu-95RT on Hold).

## 2026-10-30

- **RadarPosition = Intake** (user: MiG-21 beam start "slightly too big"): nose-intake fighters - the nose rule measures the intake
  ring, the radar sits in the smaller centre cone: start radius x 0.45. Our file: wp_mig-21, pla_j-7c; the test-mission mod's own
  file: sv_mig-21_r3r. Tu-16K left as is (user): its guiding radar is the Rubin-1A, which the game gives ~10.8 nm against the Krivak,
  so no beam at 67 nm - faithful to the game's range. Draw log: "Model empty <type>" lists what a model with nothing drawable is
  made of (user: the AIM-7M model was gone in flight).
- **Locked models get a shape too** (to-do 47; user: "implement fix that fixes the locked stuff"): models the game will not let us
  read (MiG-21bis 0/30 parts, Su-24M 0/41, R-3R) are drawn once per type into two small off-screen pictures (side and top), between
  frames (Runner.LateUpdate -> Radome.Service), and the outline read back gives the same nose slices; a corner mark catches pictures
  read back upside down. That type uses the old rule for the frame or so until its picture is read. Chin / Belly / Top on a locked
  model use the whole outline (wings and pods included). Log: "... silhouette (locked model ...)".
- **Draw log: why a missile's radar draws no target beam** (user: Tu-16K's AS-2 showed the command line, no beam): one LogOutput.log
  line per missile and reason ("No target beam: ... radar off / not guiding / does not hold the target / beyond range ...").
- **Seeker / radar point height = the radome's own axis** (user: the Sandbox's booster makes the model taller, so the old point sat
  below its radar dome; the AS-2's ventral engine likewise): the height is now the mean centre of the nose-cone slices, so a booster,
  engine or intake under the body cannot pull it down even where it reaches the radome's base.
- **Missile seeker cones start from the missile's own nose shape** (user, to-do 45: the fixed 85 % point is wrong on some missiles,
  e.g. the SS-N-12 Sandbox): the aircraft radar-point nose rule (Radome.cs) now also places missiles' seeker-cone start - just ahead
  of where the nose cone levels off, on the nose's own centre line - once per ammunition type, measured only after the launch stage
  (stand-in launch models). Torpedoes and bombs, unreadable shapes, or `[Display] SeekerFromShape = false`: the old
  SeekerFramePosition share. LogOutput.log: "Seeker point <ammo>" lines and the nose profile.
- **Seeker cone / radar beam start inside the model** (user, 2026-10-30, to-do 51): the SS-N-12 cone and the Sea Lynx beam started
  wider than the nose and showed outside the model. Now defined by the shape, no factors: the start width is the largest circle around
  the antenna / seeker point that fits inside the model's section there (the nearest of its top, bottom and two sides). Readable
  meshes: the section is cut from the triangles at that exact position (a low-poly missile leaves the vertex slices empty); locked
  models: the silhouette slice. Missiles used the whole weapon's width before, aircraft 0.8 x the slice's size. LogOutput.log: "start
  radius from the real section at the antenna: X m (was Y m from the slice)". Installed; not seen in game yet (check mission 02
  SS-N-12 / AS-2 / SS-N-19 and mission 21 Lynx, and that mission 20's aircraft beams did not get odd).
- **Mission 21: Sea Lynx / Sea Skua (needs mods)** (user): the Sea Lynx mod's rn_sea_lynx (nose radar) and Euromod - Modern
  British Navy's rn_sea_lynx_mk8 (HMA.8, chin radar in reality) fire Sea Skua (semi-active, no mid-course link) at an Osa II on Hold.
  Tick Sea Lynx 3455931957 and Modern British Navy 3599752717. The HMA.8's chin is that mod's to set (our exceptions are base game
  only), so here it shows from the nose. Mission 20 also got a Su-24M (flat, wide nose) for its log line.
  Fix (2026-10-30, first run): both Lynx were written as planes ([Taskforce1Aircraft]), so they spawned at NaN positions and the
  mission errored out. Now helicopters ([Taskforce1Helicopter1/2], NumberOfTaskforce1Helicopters=2, no Stores/Telegraph), as in
  mission 20. Log: SensorView/test-logs/2026-10-30-m21-fail/.
- **Radar point: rotor blades left out, chin / belly / top radomes** (user, to-do 43): rotor, blade and prop parts are left out of the
  shape (by name; on helicopters also any very long, very flat part). New exceptions key `[Unit:<aircraft ini>] RadarPosition =
  Nose | Chin | Belly | Top`: Chin / Belly / Top find the biggest bulge of the body's outline along the centre line (under the front
  40 % / 70 %, on top of the middle) and start the beam inside it. Our file: base game only - `[Unit:wp_tu-16k] RadarPosition =
  Chin` (YeN radar guiding the AS-2). With DrawLog on every radar aircraft in view logs its radar point, guiding or not.
- **Mission 20: Radar positions** - Tu-16K (AS-2 at a Krivak on Hold), MiG-21 (AA-2C, intake-cone radar) and F-15C (AIM-7M) at a
  Tu-95RT on Hold; an SH-2F, a Ka-27 and an E-2C in view for the log.
- **Radar point fix** (user screenshot: F-15C beam floating above the nose): the F-15C was rejected (cone measured 23 % - the
  intakes made the forward-fuselage size too big) and fell back to the old rule, whose height is the whole model's centre (pulled up
  by the tail fins). Base now = where the nose stops growing fast (< 8 % growth over the next 4 % of length); a readable model never
  uses the old rule any more (odd shape: 8 % behind the cone start, on the nose's own centre line). LogOutput.log also gets each
  type's nose profile (size / centre every 1 %) to check picks against.
- **Aircraft radar beams start behind the radome, found from the model's shape** (user, to-do 13 / 42: no model marks its radar,
  one universal rule): once per aircraft type the front 35 % of the model is sliced (size per slice = smaller of half-width and
  half-height, so canopy and intakes do not count); the radome base is where the body, walking aft from the nose cone's start
  (a pitot boom is skipped), reaches 85 % of the forward fuselage's size; the beam starts just ahead of it on the nose's own centre
  line, 80 % as wide. Needs readable meshes; otherwise, or for a cone outside 3-20 % of the length, the old rule (90 % tail-to-nose,
  10 % height below). One LogOutput.log line per type ("Radar point ..."). Radars not in the nose (E-2C rotodome, belly radomes)
  still get the nose. `Radome.cs`, `SceneUnits.SensorBeamAtUnit`.
- **Mission 18: F-15C multi-target too, targets grouped** (user): the F-15C (AIM-7P test) gets SV_APG-63_Multi (AN/APG-63 with 4
  targets / 4 missiles) and a +-50 deg launch arc (was +-15); the six targets now fly in one group ~25 nm east (24-27 nm, within
  3 nm, 24000-27000 ft) so shots stay inside the launch arc and the game's 10 deg pitch limit.
- **Mission 18 works: four R-40s guided at once from the test MiG-31** (user). The earlier waits were the game's vertical launch
  limit (10 deg in pitch, hard-coded) while the nose is held on the guided target. Temporary EngageProbe removed
  (removed-EngageProbe.cs.txt).
- **Mission 18, AIM-7P (test) fixed** (user: no datalink line): with a mid-course link the game switches a semi-active seeker on once
  the target is inside its SeekerPassiveRange, not the terminal distance - the AIM-7M's 70 nm put it on at launch, so the missile
  guided itself (no datalink line, beam from launch). SeekerPassiveRange now 10 nm.
- **Temporary EngageProbe** (mission 18: the MiG-31 guides two at once, not four): with DrawLog on, every 2 s LogOutput.log gets
  each player aircraft's hardpoint engage state, steering tasks and radar channels. To be removed once the cause is found.
- **Mission 18: MiG-31 launch arc +-50 deg** (user: still one target at a time): the event log showed each R-40 launched only when
  the previous one had ended. While a guided missile flies, the game keeps an aircraft's nose on that missile's target, and a launch
  needs the new target inside the hardpoint's FiringArcs - the MiG-25PD's are +-5 deg. The test MiG-31's are now +-50 (inside its
  radar's +-56).
- **Mission 18 fix: the MiG-31 was missing** (user): the game skips any unit file whose name ends in "test.ini"
  (UnitMetadataProvider.GetIniNames), so sv_mig-31_test never loaded ("Unable to find unit file"). Renamed sv_mig-31_zaslon.
  The F-15C's AIM-7Ps guide one target at a time: its APG-63 holds 1 target (2 missiles) - as the game's data has it.
- **Mission 19: SM-2 vs SM-1, when is the target lit** (user): a check of whether the SM-2's SPG-62 beam shows from launch
  (code reading) or only at seeker-on (what the user saw); targets high up so the radar horizon plays no part. Read drawlog.txt after.
- **Aircraft: terminal-homing semi-active missiles light their target only at the end** (user): from an aircraft's radar, a
  semi-active missile with a mid-course link (datalink / radio command: R-27ER, mods' R-33 / AIM-7P) draws no beam on its target
  until its seeker is on (its link line shows meanwhile); semi-active missiles without a mid-course link (full-course homing:
  AIM-7E/M, R-40, R-24 ...) keep the beam all flight. Ships unchanged (correction, same day: the game does NOT light SM-2 targets
  late - the SPG-62 holds the target from launch; it only looks late against sea-skimmers below its horizon). Classified
  from the game's own data, no exception key. A drawing rule: the game warns the target the whole flight. `Scene.RadarWarns /
  TerminalHomingMidCourse`.
- **Mission 18: F-15C with AIM-7P (test)** (user): sv_f-15c_aim7p 6 nm south of the MiG-31, AirToAir Sparrows = sv_aim-7p_test
  (base AIM-7M + MidCourseCorrection 3 + TerminalApproachDist 10 nm), to compare terminal homing with the MiG's full-course R-40s.
- **Mission 18: MiG-31 (Zaslon stand-in), four semi-active R-40s at once** (user, from to-do 21): sv_mig-31_test = wp_mig-25pd
  with radar SV_Zaslon (Saphir-25 at TargetChannels 4, WeaponChannels 4, MaxRange 200 km) and AirToAirIntercept = 4 x R-40RD;
  six targets on Hold 40-45 nm east (3 P-3C, 2 S-3A, E-2C, no jammers). Checks whether the game keeps four SARH missiles guided
  from one fighter and whether Sensor View draws a beam per held target. Generator `write_mig31`.
- **Guided shells red, all shells 20 % smaller** (user): every guided shell type - laser-guided (`_isLaserGuided` or any ammo
  GuidanceType other than None) and radio-command from the Guided Shells mod (`GuidedShells.Api.IsGuided`, found by name, nothing
  needed without it) - draws its streak, head and aim cross in the new colour `[Sensors] GuidedShell` (FF3030) in
  SensorViewColors.cfg, linked or not. Gun shell size x 0.8 on top of the calibre scaling (`Rounds.SizeOf`). CIWS tracers unchanged.
- **Mission 17: radio-command Perry** (user): sv_ffg_perry_rc 3 nm south, Mk 75 on SV_MK75_Burst (BurstCount 3, BurstDelay 8,
  FireRate 19 = shots ~0.74 s apart; a gun's fire rate is per weapon system, not per shell), magazine 1000 x sv_cal_76mm_rc (the
  stock 76 mm, AAW + 6 m proximity fuse, plus [Guidance] CustomGuidance=RadioCommand). The guidance is the new separate mod
  Guided Shells (`GuidedShells/`, Mod23), not Sensor View. Sensor View draws nothing extra for it yet.
- **Mission 17: 1200 rpm Alaska and Iowa, 100 kt target boat** (user): sv_cgn_alaska_fast (MK71 on SV_MK71_Fast; magazine 3000 each
  of sv_cal_203mm_aa = plain 203 mm with SecondaryTargetType=AAW, usn_cal_203mm_rap, usn_cal_203mm_clgp), sv_bb_iowa_fast (MK7 on
  SV_MK7_Fast, FireSequential so 1200 per turret; 406 mm magazines x10), sv_fv_target_100kt (fishing boat, MaxForwardVelocity 100,
  telegraph 5, circling 6.5-11.5 nm north). Fast guns: FireRate 1200, RoundsLoaded 1200, ReloadTime 2, RecoilTime 0.04. The
  laser-guided shell can not be aimed at aircraft (game rule in ObjectBase.MatchesTargetCategory), hence the boat. Generator
  `write_fast_guns`. On Hold like the rest.
  Follow-up: the game names the rocket-assisted shell plain "203mm"; the fast Alaska carries an exact copy, sv_cal_203mm_rap,
  named "203mm RAP (test)".
- **Gun shells sized by calibre** (user): the shell streak's minimum length, thickness and head scale with the shell's size. The game
  has no calibre field; size = (Mass / 12 kg)^(1/6) (calibre ~ mass^(1/3), then square-rooted so big guns do not swamp the view),
  clamped 0.5-2.5: 76 mm (12 kg) = the old size, 20 mm ~0.55, 40 mm ~0.75, 127 mm ~1.2, 406 mm ~2. `Rounds.SizeOf`, `Streak`.
- **No aim cross for fast-firing guns** (user): guns at `[Display] FastGunRpm` (110) rounds a minute or more - the anti-air
  autocannons (Bofors / Breda 40 mm 240, AK-725 200, 37 mm 180, 57 mm Type 66 / ZIF-31 115; the fastest main gun is the 100 mm
  CM5 at 100) - draw no aim cross; slower guns keep it. `Rounds.Draw`.
- **Tracking cones switch** (to-do 36): Draw tab "Tracking cones" / `[Display] SeekerTrackingCones` (true). Off hides every cone
  from a seeker onto what it is on - the lock / echo cone, semi-active radar and laser receive cones, the home-on-jam cone; search
  cones (own switch), radar beams and datalink lines stay. Panel height 14 -> 15 rows (the Draw tab now has 15). `Scene.WeaponLinks`.
- **No seeker cones from a CIWS-wrecked munition** (to-do 34): `_isCiwsWreck` (label WRECKED) counts as failed, like a seeker or
  launch malfunction since 2026-10-28. `Scene.WeaponLinks`.
- **Mission 17: fast-firing guns that are not CIWS** (to-do 30 follow-up): gun-only test ships 3-4 nm north - Battle (ten 40 mm
  Bofors L60, no director), Saar 2 (Breda 40 mm L70 on its fire-control radar), Turya (twin 57 mm AK-725); generator `GUN_ONLY`
  (same treatment as `CIWS_ONLY`, kept by SystemName): sv_dd_battle_aa, sv_ptg_saar2_aa, sv_pt_turya_aa. On Hold like the rest.
- **No gun radar beam for aircraft** (user screenshot: an F-5E gunning a MiG-23 drew a green radar cone from its nose): aircraft
  and helicopter guns are CIWS-type systems with no associated sensors, the target gets no radar warning, and 11 of the 49
  gun-armed aircraft have no radar at all (AV-8A, MiG-17, MiG-27, AH-1J/T, Ka-29, Lim-6, J-5, Q-5/Q-5A, PLA F-5). `Scene.CiwsBeams`
  now skips air units. Ship / shore CIWS beams unchanged; aircraft radar beams for missiles and tracking unchanged
  (`SensorBeamAtUnit`). The aircraft branch in `CiwsDome` (nose start), unused after this, was removed. Notes 174.

## 2026-10-29

- **Mission 17: CIWS-only Kirov added** 3 nm east of the Iowa - eight AK-630 on four separate Bass Tilt directors
  (SensorSystem17-20, two mounts each), to check each pair's beam comes from its own director.
- **CIWS beam hold follows the gun's own pauses** (user: AK-630 bursts outlast the hold): hold = max(2 s, RangingBurstInterval +
  0.5 s, VolleyCooldown + 1 s) game seconds (AK-630 6 s, MK15 4 s), or 1 real second, whichever is longer. `Scene.HoldFor`.
- **CIWS beam hold fixed** (user: grace period not working): the game clears `_currentClosestTarget` in the pauses between
  bursts, so the beam was dropped before the hold was checked; the hold now keeps the last fired-at target, for 2 game seconds or
  1 real second, whichever is longer (at high time compression 2 game seconds was a blink).
- **CIWS radar beam only while firing** (user: non-firing Phalanx mounts still pointed a beam): every mount keeps a closest target,
  also out of arc or idle, so the beam now needs the mount to be firing (`_isFiring`), held 2 game seconds after its last round
  so it does not blink between bursts.
- **CIWS radar beams** (to-do 33). A beam onto the target a CIWS (or aircraft gun) is engaging (`_currentClosestTarget`, from
  tracking to the end of the engagement). Where from follows the game's own fire-control lookup: a working associated radar
  (`FireControl.ResolveBestDirector`, e.g. Bass Tilt for AK-630, Drum Tilt for AK-230; the game slews its dish onto the target)
  -> from that dish; associated radars but none working -> none (local control); no associated radar (Phalanx: radar in the mount)
  -> from the top of the mount (aircraft: the nose radar point). Also on its own side's weapons (friendly-fire tests). The game
  gives the target no radar warning for this. `[Display] CiwsRadarBeams` (true). `Scene.CiwsBeams / CiwsDome`.
- **Mission 17 reworked**: the Spruance replaced by a CIWS-only Iowa (4 x MK15 Block 1), plus a CIWS-only Tarantul (2 x AK-630 on
  Bass Tilt) and Osa I (2 x AK-230 on Drum Tilt); generator `write_ciws_only()` (sv_bb_iowa_ciws, sv_ptg_tarantul_ciws,
  sv_ptg_osa1_ciws). The old sv_dd_spruance_ciws files stay in the mod folder, unused.
- **Tracer position fixed** (user screenshots: ours sat half a streak ahead of the game's): the game's streak trails behind the
  particle (leading end = particle), not centred on it. Brightness falloff steeper ((1-u^2)^1.5) so the visible length matches.
- **Tracers as filled soft glows** (user: "close but not yet" - the game's is a soft stretched glow with rounded fading ends, ours
  had a hard square head and visible stripes). `Rounds.DrawTracers` (called by Runner after the line pass) fills each particle as
  triangles: an ellipse centred on the particle (Unity stretched-billboard pivot), length = the game's streak length, width =
  size x CiwsTracerScale; brightness fading to both ends; across it a near-white core, the tracer colour, transparent edges.
- **Tracer shape like the game's** (user screenshots: the game's tracer is a spike, white-hot and widest at the head, tapering to a
  faint point at the tail; ours was an even, striped ribbon ~2x too long). `Rounds.GameParticle`: lines 0.6 px apart across the
  width, each shorter and dimmer the farther from the centre line, near-white core, tracer colour at the edges, fading to the tail.
  Length back to the game's own; `CiwsTracerScale` (3) now scales the width only.
- **CIWS / aircraft-gun tracers brighter**: `[Display] CiwsTracerBrightness` (2): alpha x2 and 25 % toward white per step above 1.
  To-do 34 added: wrecked munitions should draw no seeker cone.
- **CIWS / aircraft-gun tracers 3x bigger** (user: "good but too small to see"): length and width x `[Display] CiwsTracerScale` (3;
  1 = the game's size), width drawn as parallel 1 px lines. To-do 33 added: CIWS radar beam (the Phalanx's tracking is inside the
  weapon, no separate radar).
- **CIWS / aircraft-gun tracers = the game's own particles** (user: spray everywhere, wrong colour, no inherited speed). The
  imitation is gone (CiwsTracerDensity / CiwsTracerLength removed): Rounds.GameParticles reads each mount's live "Tracers"
  ParticleSystem (CIWS._tracersStreamPS, GetParticles) and draws every particle at its own position, velocity (inherited speed
  included), colour and size, with the renderer's own streak length for stretched billboards (lengthScale x size + velocityScale x
  speed); colour, size and spread live in the effect asset, which is why the code alone could not match them. The systems are set
  to cullingMode AlwaysSimulate (no camera sees them in the sensor view; Unity could pause them). Grey puffs / splashes from the
  game's effect calls stay. `[Display] CiwsGameTracers` false = old dashes.
- **CIWS / aircraft-gun stream closer to the game** (user screenshots: in game white tracer dots + dark smoke puffs along the stream;
  ours tiny orange dots, no puffs). The puffs are the game's own `_hitDefaultExplosionEffect`, spawned where each simulated round
  reaches its max range in the air (CIWS.update), and `_hitWaterSplashEffect` where one meets the sea. New patches CiwsUpdatePatch
  (CIWS.update: which mount is updating) + CiwsEffectPatch (EffectsManager.spawnEffect prefix) catch those calls and draw a grey
  puff (5 m, at least 6 px, growing fast, fading over 2.5 s) or a small splash at the game's exact spot. The imitated stream's own
  end sparks are gone. Tracers are white-hot (80 % white) instead of orange. Aircraft guns are CIWS-type systems, so dogfights get
  the same look. PatchCheck all OK.
- **CIWS / gun hits on missiles and aircraft now show a burst** (user: "explosion when CIWS hits a munition ... no spheres when it
  hits aircraft"). The game makes no blast for those (CIWS.cs ignores air / weapon colliders; WeaponSystemCIWS settles bursts
  statistically; shells the same in Projectile.ProcessCollision) - it only adds to the target's `_ciwsHitsTaken`. Sensor View
  watches that counter on every weapon and aircraft and draws a small burst (2 m, at least 7 px) per new hit, and a bigger one
  (6 m, at least 12 px) where a CIWS shoots a target down (CiwsKillPatch now takes the target). Fair mode: yours or tracked.
  `Explosions.PollAirHits / AddKill / AddHit`. Drawing only.
- **Reverted the 2x CIWS burst size** (CiwsBurstScale removed, user: not what was meant). Kept: fair mode shows blasts without a
  weapon or shell (CIWS hits on ships) when their platform is yours or tracked.
- **Damage label:** a missile's / weapon's CIWS damage reads `Damage n%` (was `CIWS n%` / `CIWS dmg n%`), and aircraft now show
  `Damage n%` too (the game's GunDamageFraction) under the altitude, for your own aircraft or with Show all units on.
- Installed while the game was running (mistake) - takes effect on the next game start. PatchCheck all OK.
- **CIWS fire drawn like the game's own tracer effect** (to-do 23; user: the old dashes were "too little"). Sensor View now runs
  its own copy of the game's "Tracers" particle stream (CIWS.setMuzzleVelocity / startFire): one tracer per 5 rounds
  (FireRate / 300 per second), from the gun barrel along its aim with the mount's dispersion (_lastSigmaTotalMrad / Bias, as
  CtrateTraces), at the muzzle velocity (+ the ship's speed when the mount leads in its own frame), falling with the round's
  gravity (0.145982 x TracerGravityScaleFor), living roundMaxDistance / muzzle velocity, a spark where it self-destructs in the
  air and a splash where it meets the sea. Drawn as long bright streaks (0.03 s of flight, at least 22 px, ~2.5 px thick, white-hot
  head). `[Display] CiwsGameTracers` (true; false = the old dashes), `CiwsTracerDensity` (1), `CiwsTracerLength` (0.03).
  UnityEngine.Random only, never the game's random stream. `Rounds.Simulate / GameTracer / DrawPops`.
- **Test mission 17 "CIWS tracers - friendly fire range"**: every unit on your side, no weapons free. Modded
  `sv_dd_spruance_ciws` (the Spruance with only its two MK15 Phalanx), a Nanuchka with SS-N-9 25 nm west, a dhow 0.6 nm north,
  a Beech V35 light plane circling at 1.5 nm / 1000 ft. `SensorViewTests/tools/make_missions.py` (write_ciws_spruance).
- **No 3D model for an unidentified submarine in fair mode** (to-do 18, user rule): another side's sub that is not identified never
  gets its hull drawn while Show all units is off, whatever "Hide unidentified in 3D" says (surface and air tracks still follow
  that option). Its symbol and label stay. `Models.Draw`.
- **CIWS aim point no longer drawn** (to-do 24). The cross where a firing CIWS mount lays its stream is gone; gun shells keep
  theirs. `Rounds.Draw`.
- **Bigger CIWS bursts** (to-do 20; REVERTED later the same day, see above). A CIWS round's hit on a unit (the game's blast from CIWS.ProcessCollision: no weapon or shell,
  the ammunition of one of the platform's CIWS mounts) is drawn 2x bigger - `[Explosions] CiwsBurstScale`. These blasts were also
  dropped in fair mode before (no weapon or shell to check); now they show when the mount's ship is yours or tracked.
  `BlastPatch.IsCiwsAmmo`, `Explosions.Add`. (CIWS kills on missiles make no blast in the game, so nothing changes there.)
- **Panel: "Destroyed units" switch** (to-do 22a) on the Show tab, for the existing `[Display] DestroyedUnits`.
- **Panel: see-through, draggable, folds fully** (to-do 27). Backgrounds at `[General] PanelOpacity` (0.6; text shadowed below 0.9);
  drag the title bar (grip on its left) or the main button to move it (saved to ButtonOffsetX/Y on release; a press without moving
  is still a click); folding also shrinks the main button to a small "SV" square.
- **Clean-up** (to-do 5, part): removed the debug log lines (Shell step / end / fired, Air burst sphere, Seeker probe) and the
  ShellFiredProbe patch; removed unused Contact.IsWake and radialText; rewrote stale setting descriptions (SensorBeams,
  RadialSpeed, Countermeasures, Sonobuoys, WeaponPlans) and the `_info.ini` description. Beam start log kept for to-do 19.
- PatchCheck all OK (ShellFiredProbe gone). Built against the beta. (Notes 173)

## 2026-10-28

- **Failed munitions: name and speed only.** A munition whose seeker or launch failed (owner's knowledge: your own, or all in
  Full mode) is labelled with just its name (red, with the X) and the speed / RTS row - no altitude, stage, impact time or flags.
  Before, only a seeker failure turned the label red and every line stayed. Failed torpedoes no longer draw their attack path or
  search pattern. `Runner.Add`, `SceneWeapons.WeaponPlan`. (Notes 172)
- **Towed arrays and decoys left out of the ship's model and size.** Every part under a towed system's towed body
  (TowedSystem._attachedObject: the array or decoy, stowed or streamed out) is skipped, so cones and beams on a ship are not
  stretched to take in its tow; the tow keeps its own contact and cable. Likewise other units attached to it (aircraft and
  helicopters on deck, in the hangar or on an elevator until launch): drawn as themselves only, not in the ship's model or size.
  `Models.Refresh`, `UnderTow`. (Notes 172)
- **Launch transients no longer drawn.** The game's short-lived marker for a heard / seen launch showed as a contact labelled
  "[id=47] SS-N-22 Launch Transient" (the game's own internal name). Hidden at the user's request. Objects with no class name now
  fall back to their object name without the game's leading "[id=N]" tag. `Runner.Add`, `Runner.FallbackName`. (Notes 172)
- **Fix: giant cones and beams on a unit.** Since the whole-unit model change (10-27), a part lying far from the unit still counted
  in its size: the Spruance in test 16 measured ~160 nm across, so the Kara's Head Lights beam on it was drawn 171 nm long and
  6,000 nm wide and SS-N-22 / SS-N-14 cones on it up to 2,400 nm wide (the Search cones switch does not cover these: they are
  tracking cones and radar beams). Parts outside the game's model root now count only within 500 m of the unit, any part within
  10 km; a part left out is named once in LogOutput.log ("Model parts: <unit> left out far part ..."). `Models.Refresh`. (Notes 172)
- **Draw log (debug).** New setting **[Debug] DrawLog** (default off; switched on in the local install) writes `drawlog.txt` beside the
  dll: every cone, beam, jam wedge and bearing fan the view draws, tagged with the unit and system that drew it (radar beam on X,
  weapon seeker search / track cone, jammer, bearing-only track, extension / rule), its length and width in nm, and the setting
  that hides it. A line when a shape first appears or grows by a quarter, and the 10 biggest every 10 s. Built to trace a giant cone
  in test 16 that the Search cones switch did not hide (that switch covers only weapon seekers). `DrawLog.cs`. (Notes 172)

## 2026-10-27

- **Resolute drawn whole (confirmed in game).** The 3D models now take every visible part under the unit, not only those under the
  game's model root: the Resolute keeps its hull plating, deck, flight-control tower and handrails beside the root
  (rsl_hull__67_plating, rsl_hull__67_deck, rsl_flight_control48 ...), so the walls were missing. The "Largest parts" diagnostic
  is removed again; the short "Model parts" line stays (only for unit types with skipped or outside parts). `Models.Refresh`. (Notes 168)
- **Anti-air missiles show all their guidance links while Hide unidentified in 3D is off.** Outside Full mode, a radar's beam on
  the missile it tracks (radio command, TrackViaMissile) and the datalink line were shown only for the selected / followed unit's
  munitions; now every missile fired at an aircraft or missile shows them while the game's Hide unidentified in 3D is off (a SAM
  fired in anti-surface mode keeps the old rule; fair mode still shows datalink lines only for your own). `Scene.FromLinkUnit`. (Notes 167)
- **Models with several materials per part drawn whole.** The Resolute showed only its small parts: hull plating and superstructure
  walls were missing. Each part is now drawn with every material slot (sub-mesh), not just the first. A one-time line per unit type
  in LogOutput.log ("Model parts ...") lists parts drawn and skipped (renderer off, shadow only, crew, outside the model root,
  animated), only for types where something was skipped or split. `Models.cs`. (Notes 166)
- **"Show all units" is now "Show all units, enemy"; Horizon limit belongs to it.** The Horizon limit switch is listed whenever Show
  all units, enemy is on (Full mode no longer matters) and goes back on whenever Show all units, enemy is turned off. (Notes 166)
- **Extensions: other mods can add new logic** (Draw tab switch **Mod extensions**, [Display] ModExtensions). Two ways, both
  in `SensorView/EXTENSIONS.md`:
  - **Rules without code:** `[Rule:name]` sections in any mod's SensorViewExceptions.ini: `Weapon` / `Unit` (wildcards), `When`
    (a condition on any game or mod field path - a mod's per-missile table on the way is looked up for that missile, e.g.
    Resolute's `ResoluteUpgrade.Combat.PikeAfterburner71.States.Powered`), `Label` (text with `{path}` values), `Draw` (ring /
    cone / line / dashed), `Color`, `Opacity`, `FairMode`. A path that no longer resolves just stops the rule; a rule that errors
    is switched off with a log line. Format at the top of our SensorViewExceptions.ini, with a commented-out SS-N-12 example.
  - **Code:** `SensorViewApi.RegisterExtension(id, ISensorViewExtension)` - Label(label) adds lines to any unit / weapon label,
    Draw(canvas) draws lines, dashed lines, rings, cones and notes each frame. An extension that throws is switched off.
  `Extensions.cs`, `Rules.cs`, `Exceptions.Sections`. (Notes 165)
- **Full label for missiles with no seeker and no link.** Missiles that fly their profile on inertial guidance alone - base game:
  Tomahawk land attack (RGM/UGM-109C), AGM-86C, Scud (SS-1C), AS-2B, AS-4B; mods: Trident I / II, ATACMS, MILAS, CJ-10 / CJ-20, JL-1
  ... - were labelled like unguided rockets (name only). They now get the missile label: speed, altitude, impact time, stage (loft,
  cruise, terminal ...) and `inertial`. Their route stays always shown, as before. `Scene.IsInertialMissile`. (Notes 164)
- **Satellite guidance draws as a datalink.** A radio-command missile guided by a system more than 50 nm up (e.g. the Euromod Type
  45's eu_GPS_Receiver) now shows a dashed datalink line from that point to the missile, with no beam on the missile and none on the
  target. The Type 23's eu_GPS_Receiver is mounted on the ship (the mod's placement), so its NSMs still draw and read as radar command.
  `Scene.WeaponLinks / TargetBeam`. (Notes 163)
- **Test mission 16: Trident II from a VLS Ticonderoga** (SensorViewTests; needs Euromod - Main Pack). A test unit "Ticonderoga
  VLS (Trident test)" (sv_cg_ticonderoga_trident, made from the base game's Bunker Hill, the VLS Tico) with all 122 Mk41 cells
  (61 + 61) and the Harpoon canisters loaded with Euromod's Trident II and no launcher cooldown (SharedLaunchInterval 0; Mk41 groups
  on SV_MK41_Fast = the game's MK41 with ReloadTime 0, FireRate 600). Targets on Hold ~320 nm east (the missile's minimum range is
  300 nm) with your Spruance beside them for tracks; the enemy never attacks you. (Notes 162)
- **"satellite link" label.** A datalink / radio-command missile whose guiding system the game places more than 50 nm above the
  sea (higher than any aircraft or mast; e.g. the Euromod Type 45's eu_GPS_Receiver, 3,500 units = ~127 nm up) reads `satellite
  link` instead of `radar command` / `datalink`. `Runner.IsSatellite / GuidanceText`. (Notes 161)
- **Search cones off no longer shows a tracking cone instead.** With the Search cones switch off, an anti-ship missile searching
  before its terminal run drew a tracking cone onto its target as if locked; now it draws nothing until it really homes. `Scene.WeaponLinks`. (Notes 161)
- **CIWS rounds no longer hang in the air when the mount is hit.** A knocked-out CIWS (or one on a diving sub) is no longer updated by
  the game, so its last rounds stayed frozen in its list and were drawn forever. None are drawn from a mount out of action, and none
  older than the game's own round life. `Rounds.cs`. (Notes 160)
- **Horizon limit switch back, in Full mode only.** With Show all units the limit is on; with Full mode on as well, the Mode tab lists
  "Horizon limit" to switch it off ([Visibility] HorizonLimit, default on). Fair mode never applies it. (Notes 160)
- **"Search cones" switch** in the Draw tab ([Display] SeekerSearchCones: the cone of a seeker that is on with nothing locked). (Notes 160)
- **Panel and button lower:** ButtonOffsetY default 40 -> 69 (1.2x the main button's height further down, below the game's
  time-compression buttons); your saved value was changed to 69 too. (Notes 160)
- **Mission 15 had no British ships:** the two Euromod mods were not in the game's load order (usersettings.ini), so the game skipped
  the Type 23 / Type 45 ("Unable to find unit file"). Added both, ticked (Mod15 Main Pack, Mod16 Modern British Navy). (Notes 160)
- **Test mission 15: radio-command guides** (SensorViewTests, Missions > Sensor View tests; needs Euromod - Main Pack and Euromod -
  Modern British Navy ticked). Type 23 / Type 45 NSM (the mod's eu_GPS_Receiver as a radio-command "radar" - does it beam onto the
  target?), Slava SS-N-12 (Front Door), Kara SA-N-3 at aircraft (Head Lights), Su-24M Kh-59 and A-7E Walleye II (pods: no target
  beam now). Weapons range: nothing weapons free, targets on Hold, and the enemy never attacks you ([Debug]
  AllowEnemyUnitsAttackPlayer=False; they still shoot down missiles aimed at them). (Notes 159)
- **No beam on the target from an aircraft's guidance pod or command link.** The AS-13 (Kh-59) from the Su-24M drew a beam from its
  APK-9 pod onto the target, like an illuminator: the game's data calls the pod a radar and its radio-command link sounds the target's
  radar warning, but a pod lights nothing up. Now any radio-command-mode system on an **aircraft** draws no beam on the target: the
  APK-9 / AN/AWW-9 pods, the AN/ARW-77 built into the A-4G / F-5A, mods' GPS / Link-16 receivers and datalinks. Fighter radars guiding
  AMRAAMs / Sparrows are not in radio-command mode and keep their beams; semi-active illumination is unchanged. **Ships are not
  changed** (Front Door and the rest draw as before). The dashed link to the missile stays. `[Radar:<name>] CommandLink = true / false`
  in any SensorViewExceptions.ini overrides it (true marks e.g. a ship's GPS receiver, false gives an aircraft's real command radar its
  beam back). Built first as a name check, then an antenna-module check, both dropped. `Scene.IsCommandLink / TargetBeam`. (Notes 158)
- **NO LINK waits 2 s** (game time) before it shows, so a link the game drops for a moment no longer flashes the label red; the end-X
  reason still uses the raw state. `Runner.NoLinkShown`. Torpedo labels also give the reason. (Notes 158)
- **No guidance word in the launch / first turn** (was `no link yet`, earlier `datalink`): nothing until the game guides the missile.
  (Notes 158)
- **End X: "guidance lost: below radar horizon"** - the reason text now has one source (`Ends.LinkLossReason`, horizon vs range split
  moved there) for labels and end markers. (Notes 158)
- **NO LINK says why.** While the game has cut a missile's datalink / radar-command link, the label's NO LINK gives the reason the
  game keeps for its own event log: `NO LINK: below radar horizon`, `beyond radar range`, `outside radar arc`, `no free channel`,
  `radar off`, `target masked`, `radar lost target` ... (horizon vs range told apart with the missile's _currentRadarHorizon). The
  dashed line stays hidden while the link is cut (a faint line was built, then dropped at the user's word). `Runner.LinkLossText`.
  (Notes 157)
- **Guidance label no longer says "datalink" before the link starts.** In the launch and first turn (about 10 s for an SM-2) the game
  does not guide the missile yet; the label first read `no link yet` (now: nothing, see above), then `datalink` / `radar command`.
  A missile out of a split group, or taking no outside guidance, reads `inertial`. `Runner.GuidanceText`. (Notes 157)
- **Horizon limit always on with Show all units** (user). The Horizon limit switch is gone from the Mode tab and [Visibility]
  HorizonLimit from SensorView.cfg; with Show all units on the view always stops at the camera's horizon, in fair mode never.
  `Plugin.Horizon`. (Notes 156)
- **Late SM-2 datalink line explained - the game's behaviour, no drawing change.** A temporary probe (built and removed the same day)
  showed the Ticonderoga's RIM-66C line hidden by the game's own link-lost flag in mid-course; the game's event log gives the reason:
  the target, a sea-skimming SS-N-22, is beyond the guiding SPG-62's radar horizon ("beyond the launcher's FCR detection range,
  18.65 nmi > 17.39 nmi"), so the game stops guiding the missile until the target comes inside it, then the line shows. (Notes 156)

## 2026-10-26

- **Guidance combinations: beams follow the game, not the missile type.** What a missile draws is now a checklist of separate checks,
  so any seeker + mid-course combination (21 in your installed data: IR + radio command, TV + radio command, anti-radiation + datalink,
  active radar with no link / radio command / datalink ...) gets everything that applies, when it applies:
  - **a radar's beam on a target shows exactly while the game would sound that target's radar warning** - the radar is guiding, holds
    the target, and has no missile at it yet or one that gives the warning (semi-active or radio command while linked, an active radar
    seeker once on). Any radar type, phased arrays included. So semi-active missiles (SM-2, SA-N-6, AIM-7) show the beam from launch
    (before: only once the seeker was on, or from launch on a fire-control dish); radio-command ones (HHQ-9B, Tianmu, SS-N-12, AA-12,
    Walleye II) show it on the target too; active-radar datalink ones (Resolute, PL-15, Phoenix, Canghai) show none until their own
    seeker is on; a radar locked on before any launch, and a gun's fire control when not firing, show none. Replaces the old special
    rules (aircraft radar + Phoenix, home-on-jam, the aircraft radio-command exception);
  - the beam on the missile for radio command, the TrackViaMissile exception, the dashed link, the wire, seeker cones: unchanged, each
    its own check. `Scene.RadarWarns / TargetBeam / WeaponLinks / Lists`. (Notes 154)
- **The datalink line starts at the datalink module.** A missile guided through a pod - the Walleye II's AN/AWW-9 - has its dashed line
  (and its beam on the target) start at the pod on its pylon, not the middle of the aircraft; without a module, as before. `Modules.cs`.
  (Notes 154)
- **Denser datalink dashes:** twice as many, half as long. (Notes 154)
- **Test missions 13 and 14: guidance combinations** (SensorViewTests, Missions > Sensor View tests). 13 uses the base game, 14 the PLAN
  Pack, China future fleet 2045, Resolute and PLAAF mods (tick them first). Weapons ranges: no unit is weapons free - you order every shot,
  the targets are on Hold. Each description lists shooter, weapon, combination and what should be drawn. The generator no longer gives
  any unit WeaponStatus=Free unless asked; missions 01-12 / W1-W6 were not regenerated and stay weapons free. (Notes 154)
- **No radar-to-target line for datalink missiles from ships either.** The faint line from a ship's guiding radar to the target of a
  datalink missile (SM-2, SA-N-6, Resolute, YJ-18C ...) is gone, as it went for aircraft on 2026-10-24: it read as the target being
  lit up, while in the game an active-radar datalink missile gives the target no warning. The dashed datalink line between the missile
  and its radar stays. `Scene.WeaponLinks`. (Notes 153)
- **Exceptions: a general hook for us and other mods** (to-do item 7). A file `SensorViewExceptions.ini` with per-radar / weapon / unit
  switches (`[Kind:Name]` sections, `key = value`), read at every mission start from Sensor View's folder and from every ticked mod's
  folder in the game's load order (a mod wins over our file; the first listed mod wins), plus `SensorView.SensorViewApi.SetException(kind,
  name, key, value)` for code mods (wins over files). First key: **Radar `TrackViaMissile`** - the radar also gets a beam to each missile
  holding one of its weapon channels while it flies, as the real Top Dome (3R41 Volna) tracks its own missiles; set for `Top_Dome` in our
  file - every Top Dome in the game: Slava, Kirov (front and rear) and the Mercury decoy ship. Drawn with the missile (like its illuminator
  beam), so in fair mode it shows for any missile your side sees, enemy ones included. Drawing only: the game does not make the radar track
  a datalink / semi-active missile. `Exceptions.cs`, `Scene.WeaponLinks`. (Notes 152)
- **New panel replaces the row of twelve buttons** (to-do item 2; War Thunder's "Marker filters" layout). On the right edge while the
  view is on: tab icons down its right side (`>` / `<` folds it, Show, Draw, Mode), a title bar, and one row per switch with a
  track-and-knob switch and Yes / No (click anywhere on the row). The "Sensor view: ON / OFF" button sits under the panel (top right
  when the view is off). Every switch is saved to SensorView.cfg as soon as it changes; the fold state and the open tab are kept too
  ([General] PanelOpen, PanelTab). ButtonOffsetX now moves it in from the right edge. (Notes 151)
  - **Show:** Own units, Friendly, Neutral, Hostile, Unknown (new side filters, [Filters] Friendly / Neutral / Hostile / Unknown),
    Surface ships, **Ground units** (new, [Filters] Ground - land units used to fall under Surface), Air, Subsurface, and the old
    Weapons switch split in three: **Own weapons, Other weapons, Weapons aimed at us** ([Filters] OwnWeapons / OtherWeapons /
    WeaponsAimedAtUs; "aimed at us" = commanded or locked at one of your units or weapons). [Filters] Weapons is gone.
  - **Draw:** Models, Beams, Labels, **Hide overlapping labels** (new switch, [Display] HideOverlappingLabels; off = every label drawn),
    **Trails** (new), Routes, Wakes, Gun rounds, Explosions, End markers, Grid, Terrain.
  - **Mode:** **Show all units** (replaces the Fair button: on = everything, off = fair mode), **Horizon limit** (listed only with Show
    all units on; in fair mode it is no longer applied, so your side's tracks are drawn wherever they are), **Full mode**, Hide
    unidentified in 3D (the game's option, as before).
- **Full mode is its own switch and now means nothing is held back to declutter** ([Display] FullMode, replaces [Weapons] FullView;
  your old FullView = true was carried over). On: routes of every weapon (fair mode: every own weapon), every unit's datalink /
  guidance lines (fair: still only your own munitions), cavitation at any range (was 10 nm of the selected unit), seabed columns under
  every submarine and torpedo, every ship's wake (fair: own ships and ships drawn where they really are), destroyed units stay until the
  game removes them (was 600 s). Off: focused on the unit you follow / select, as before. Not the same as Show all units: in fair mode
  the fair rule still decides what can be seen. (Notes 151)
- **Unit trails.** A fading line behind each ship, submarine, aircraft and land unit through where it was drawn over the last 5 game
  minutes (fair mode: the track's drawn positions, so nothing is given away) — [Display] Trails (on), TrailSeconds (300). (Notes 151)
- **CIWS rounds 50 % bigger.** Each CIWS tracer is now at least 15 px long (was 10 px) and 1.5x as long at speed, and about 1.5 px thick
  (a second line at half strength beside the 1 px one). `Rounds.Tracer`. (Notes 150)
- **End X tells the game's own reason (to-do item 3).** The note under a weapon's end X now comes from what the game records, not from a
  guess at the last frame. What changed for you:
  - an anti-ship missile, torpedo or bomb that hits a ship now reads `hit <ship>` (before it often read `burst, no hit`: the game hands that blast
    no target, the ship is found by its penetration line);
  - a SAM / AAM / anti-torpedo weapon that destroys a weapon reads `shot down <missile>` / `destroyed <torpedo>` (`+N` when it got more than one,
    splash kills included); before: `burst, no hit`;
  - the weapon destroyed reads `shot down by <weapon>`, `shot down by 76mm gun`, `shot down by <system> CIWS` (torpedo: `destroyed by ...`) -
    also when a blast's splash or a gun shell did it (before: `guidance lost` / `ended, no burst`), and no longer `killed by CIWS` for any missile
    that left debris;
  - anti-air missiles that lose the game's hit roll (about 0.75 nm out) read `missed <target>, self-destructed` (`(jammed)` when jamming caused it);
    before: `guidance lost`;
  - other ends say how it ended - `hit the sea`, `hit land`, `out of fuel` / `end of run`, `max flight time`, `self-destructed`,
    `self-destructed by order`, `too deep` - after what happened first: `decoyed` (any time in its flight), `jammed`, `seeker failed`,
    `guidance lost: <why>` (the game's own reason: radar off, radar lost the target, beyond control range, no guidance channel, ...),
    `wrecked by CIWS`; e.g. `decoyed, self-destructed`;
  - fair mode: a weapon of another side whose track your side lost before it ended leaves no X (you did not see it end), unless it hit one of
    your units.
  New Harmony patches (Ends.cs): kills (ObjectBase.notifyOfExternalDestruction, with the blast / Projectile.ProcessCollision /
  WeaponSystemCIWS.InterceptAirTarget running at that moment as the killer), the game's weapon report (RecordWeaponHitUnit, RecordWeaponChaffed,
  RecordWeaponJammed) and its event log's destruction lines (DM.Log). Setting description of [Display] WeaponEndMarkers updated. (Notes 149)

## 2026-10-24

- **Towed decoy pulse at the pyramid's base.** The rings are now centred on the open base of the pyramid mark (behind the decoy) instead of its
  tip at the cable end. `SceneCables.DrawTow`. (Notes 148)
- **Hide 3D button saves like the game's menu.** It now reloads usersettings.ini, writes the option, sets the live value and saves the file -
  the same steps as the options menu's Apply - so the menu's checkbox, the saved setting and the button always agree (before, opening the menu
  showed the old value and the change was lost on restart). (Notes 147)
- **Fair mode follows the game's "Hide Unidentified In 3D" option, with a "Hide 3D" button.** The new button (end of the row, twelve buttons)
  switches the game's own Gameplay option - the normal 3D view and the sensor view both follow it; the value goes into the game's options
  as its menu does. While it is on, for a unit of another side your side has not identified ("hidden"): its model stays hidden (as before);
  beams and illuminators from its radars are not drawn; beams, illuminators and seeker / receive / home-on-jam / ARM cones ending on it end on
  its stand-in (where its track is drawn), or are not drawn when your side has no contact for it; no cavitation bubbles at its propellers.
  Untracked anti-air missiles and the bare models of nearby anti-ship missiles are not drawn (only what your side tracks). Unchanged: labels,
  symbols, fires, tow cables, needles, destroyed units, explosions, end X, wakes; missile groups still show whole when one member is held.
  Everything mode is not affected. (Notes 146)
- **Unidentified contacts are named by their track number** (the game's track id, e.g. `7003`) instead of `SURFACE ?` / `AIR ?` / `SUB ?`;
  also on bearing fans. (Notes 146)
- **Fair mode: beams start from a unit's stand-in.** A unit drawn at an estimated spot (dashed symbol / its model there) has its radar and
  illuminator beams start from that stand-in, not from where it really is. (Notes 145)
- **Fair mode: a whole missile group shows when one member is tracked.** SS-N-12 / SS-N-19 salvos (any missile group): if your side holds one
  missile of the group, every missile of it is drawn (named if that one is identified), with its links. (Notes 145)
- **Fair mode: nearby anti-ship missiles as a bare model.** An anti-ship / land-attack missile your side does not track, within 5 nm of the
  camera, has its model drawn and nothing else - no symbol, label, cones, links or end X (models still need 8 px on screen). (Notes 145)
- **Fair mode: every anti-air missile shown, enemy guidance beams shown, datalinks own-only.** Air-to-air missiles and surface-to-air missiles
  fired at aircraft or missiles are drawn (symbol, label, links, blasts) whether your side tracks them or not; a dual-mode SAM fired at a ship
  or land still needs a track. Guiding-radar beams (illuminators, radio command) are drawn also from enemy ships / aircraft your side holds no
  track on. Datalink and guidance-wire lines are drawn only for your own munitions in fair mode (they cannot be seen from outside).
  `Runner.AntiAir`, `Runner.Visible`, `Scene.LinkShown` (replaces `Scene.Seen`). (Notes 144)
- **Fair mode: radar beams reach untracked targets too.** A fire-control radar's beam to a target in one of its channels is drawn even when your
  side holds no track on that target (the game can fire semi-active missiles without a hard lock); the target stays hidden. With round 142,
  every beam, illuminator, receive / seeker cone and link now ends on the target's real position. Still hidden: beams and links that start at
  an enemy radar or launcher your side cannot see (they would give that unit away). (Notes 143)
- **Fair mode: seeker cones follow the target's real position.** Seeker tracking frustums, semi-active / laser receive cones, ARM cones and
  home-on-jam cones of a munition now end on its target's real position even when your side holds no track on it (they were hidden); the
  target itself stays hidden (no symbol, no label). Radar beams and datalink lines still need a track. (Notes 142)
- **Land units on the ground.** Other sides' land units (SAM sites, radars, installations) were put at sea level like ships, so a hill-top site's
  symbol, label and model sat under the hill. They keep their own height where drawn at their real spot, else the ground height at the
  estimated spot. (Notes 142)
- **No radar-to-target line from aircraft for datalink missiles.** The thin line from an aircraft's radar to the target of a datalink missile
  (Phoenix mid-course) is gone - it read as illumination; the dashed datalink line to the missile stays. Ships keep the line. (Notes 140)
- **Semi-active missiles home on jam the game's way.** A semi-active missile with a back-up type (SM-1/2, HAWK, SA-5/6/11, SA-N-6/7/12, Sea
  Sparrow) whose target carries a noise jammer counts as homing on jam while that rule is what keeps it guided: its link holds, and without the
  home-on-jam options the jammed control range (the game's `GetMaxRangeForFCR`, as the in-flight check uses it) would fall short of the target.
  Then, once its seeker is on, it is drawn like the active-radar case: purple tracking cone to the target, `Home On Jam` on the label, no
  illuminator, no receive cone, and no radar beam to that target from its guiding radar. Inside burn-through it stays a normal illuminated shot.
  `HomeOnJam.SemiActive`, `Scene.CollectRadarUse` / `Lists`. (Notes 137)
- **Home-on-jam debug log removed** (`removed-DebugHoj.cs.txt`; the test log is in `test-logs/hoj-log-2026-10-24.txt`).
- **Far contacts keep their symbol.** Symbols, models and lines are 3D geometry drawn through the game camera, so anything past the camera's
  far clip plane was cut off while its label (placed on the screen) still showed - far contacts were labels without symbols. While the view is
  on, the camera's far plane is pushed just past the farthest contact / end marker when one lies beyond it (else left as the game set it), and
  restored when the view is switched off. The game's far plane is now in the "Camera swapped" log line. `Runner.FarPlaneFor`. (Notes 136)
- **Aircraft radars no longer "illuminate" for active-radar missiles.** An aircraft's targeting radar draws no beam to a target it only tracks
  for active-radar missiles it guides there (Phoenix on its mid-course datalink); a plain lock, or a semi-active missile it lights up (Sparrow),
  keeps the beam. The thin radar-to-target datalink line stays. `Scene.CollectRadarUse`, `Scene.Lists`. (Notes 135)
- **Temporary home-on-jam debug log** (`DebugHoj.cs`): every home-on-jam-capable missile, one line per change, appended to
  `hoj-log.txt` next to the dll with a header per mission - launch (launcher, target, seeker, back-up type, the launcher's in-flight control
  range to the target with and without jamming, whether the home-on-jam rules apply, the target's noise jammer), link lost / back with the
  game's own reason, seeker on / off, lock changes, home on jam on / off, stage changes, a status line every 5 game s, and how it ended.
  Runs in every mission, view on or off. To be removed once answered. (Notes 134)
- **Home-on-jam cone is a tracking frustum now**, like other seekers': from the seeker head to the jammer, just wide enough to hold
  it, narrowing close in by the seeker's field of view, hidden once the jammer is outside the seeker's view (was a full field-of-view
  cone out to the jammer, far too big). Jamming colour, normal cone opacity. (Notes 134)
- **ARM cone end half again as wide.** The end of an anti-radiation missile's cone on the radar it homes on is 1.5 x that radar's dish / module
  (ARMs only). (Notes 132)
- **Munitions at land installations aim at their target point.** Every munition's seeker / receive cone on a land unit (airbase, installation, SAM
  site) now ends at the point the game aims it at (`WeaponBase._currentTargetPoint`: control tower, hangar ...) and is as wide as the part there
  (its hit boxes, else its model, else ~10 m), not the whole base. Land units without target points keep the whole-unit end. (Notes 132)
- **Radio command from an aircraft (Walleye II):** the dashed link line ends in the middle of the aircraft's model instead of at its radar. (Notes 132)
- **Terrain button** in the filter row (after Grid), switching `[Display] Terrain`; the row is now eleven buttons, still centred. (Notes 132)
- **Home on jam shown.** A radar-seeker missile with a passive back-up (Harpoon, Tomahawk, SM-1 / SM-2, AIM-54A, SA-N-6 ...) whose own lock is gone
  and that homes on a jammer (or, with `Full`, an emitter) now draws a purple (Jamming colour) search cone out to it, and no illuminator beam or
  receive cone; its label says `home on jam` / `home on emitter`. New Harmony postfix `JamEchoPatch` on `SeekerBase.createSensorEchoForAntiRadiationSeeker`
  (no loop / try in the target). (Notes 132)
- **Fires on installations.** Land units burn per destroyed system in the game (`LandUnit._fires`); the fire boxes now rise at each of those fires
  too (they were only read from ship compartments). (Notes 132)
- **Anti-radiation seeker cone ends on the radar it homes on.** The tracking cone of an ARM (AGM-88, Kh-58 ...) used to end at the radar's
  position but open wide enough to hold the whole unit - on an airbase or large installation that was the whole base. It now ends where the game
  steers the missile (the emitter's `AimPointPosition`: its first hit box, else its mount) and is as wide as that radar's dish or module
  (aircraft emitters at least ~2 m). `Scene.WeaponLinks`, `Scene.EmitterRadius`. (Notes 130)
- **Towed decoys pulse.** A streamed towed decoy (Nixie and the like) drawn at its cable end now gets the same two expanding rings as chaff and
  noisemakers, but only while the game is running it (switched on and streamed: its noisemaker has control, `Noisemaker._hasControl`). A decoy
  being streamed out, reeled in or switched off shows the pyramid only. `SceneCables.DrawTow`. (Notes 129)

## 2026-10-23

- **End-of-munition X at the exact spot.** The X used to sit at the last position the view had collected the weapon at, which is one frame
  behind the real end (hundreds of metres for a fast missile at high time compression). Now the game's own destroy call
  (`WeaponBase.Destruction`, plus the `IsDestroyed` flag for ends that skip it: bombs / torpedoes reaching the sea, running out) records where the weapon
  was at that moment and the X is drawn there. A weapon that made a blast keeps the blast position; a track drawn from an estimate in fair mode
  keeps the position it was shown at. Two new Harmony patches (`DestructionPatch`, `DestroyedFlagPatch`, no try/foreach in either target).
  Backup of the sources/dll before: scratchpad `*.before-endpos`. (Notes 102)
- **Sonobuoy labels.** Capitalized, one stat per line: name; `Below Layer` / `Above Layer` for the hydrophone (`Falling` while it falls, nothing
  when there is no layer; the old `passive|active <depth>ft` line is gone); `Passive: 5.4 nm    Active: 4.3 nm` (only the kinds the buoy has);
  and just the timer `HH:MM` for the time left (the full life while falling). Range and timer on your own buoys, or every buoy in Everything mode. (Notes 103)
- **Circle search: the loops now end where the torpedo really runs out.** The run left was worked out from the torpedo's max-range figure,
  but the 28 torpedoes with speed settings burn fuel against their range at the speed they run (Mk 46 mod 5: 8 nm at 30 kn, only 5 nm at its
  45 kn search speed), so the plan drew loops the torpedo never reached and the last circle vanished when it ran dry. Now uses the game's own
  range left at the present speed (`RangeOnMap`). The straight leg between loops now counts against the fuel too. The torpedo label's `Fuel: x nm`
  uses the same figure, so it is corrected as well. (Notes 104)
- **Seabed line only near the bottom.** The `n ft to seabed` column under subs and torpedoes shows only within 300 ft of the sea bed. (Notes 104)
- **Radar-command beam back on the leader; target beams always range-checked.** The previous fix (beam only to the radar's `_targetObject`) put the
  beam on the wrong missile: every missile of a salvo sets that at launch, so it ends on the last one fired, a wingman. The beam goes again to the missile
  the game steers from the launcher (the group leader, also a promoted one). Fire-control beams to targets now always need the target in the radar's own
  range - the exception for "the target it is aimed at" is gone, which is the likely way a beam reached the target ship after a leader was promoted. (Notes 120)
- **Laser beams show when the bombs cannot see the spot.** The game keeps a designator "highlighting" a target while it holds it in a channel,
  but a laser seeker only sees the spot while the designator can lase it right now (range, field of view, night, horizon, first unit its ray meets).
  A beam that fails that test is drawn faint red with a note: `laser out of range 10.1/10.0 nm` or `laser not on target`. Cause found with the
  listener: the AI's A-6E holds its AN/AVQ-26 at about its 10 nm maximum and drifts just past it, so the bombs go blind and drop the designator. (Notes 128)
- **Laser debug listener removed** (kept as `removed-DebugLaser.cs.txt`). (Notes 128)
- **Debug listener for laser-guided link loss (temporary).** When a laser-guided weapon's link flag turns on, or its seeker drops its designator, one
  "Laser link LOST" line goes to LogOutput.log with the designator (on, range, field of view, what its laser ray hits first), the seeker (lock, echo,
  time since it last saw the lit target) and every contact in the seeker's view with what the laser hits for it; "Laser link back" when it recovers.
  Up to 300 lines. `NO LINK` on the label is unchanged. New file `DebugLaser.cs`. (Notes 127)
- **Guided bombs and rockets get the new label** (same as missiles: speed row, altitude, impact time to their target, stage, guidance, red problems
  line). An air-launched radio-command weapon (Walleye II) reads `Datalink`, matching its datalink line. (Notes 126)
- **Aircraft radar frustums cut square to the aircraft's heading** at their start disc, like munition seeker cones (`[Display] ObliqueSeekerCones`). (Notes 125)
- **No fake illumination from aircraft commanding a weapon.** An aircraft radar in the game's radio-command mode (or aimed at its own weapon) no longer
  beams the weapon's target; the dashed datalink line to the weapon is the only link. (Notes 124)
- **Aircraft radar point 10 % of the aircraft's height lower, frustum start 5 % of its width** (was 2 %). (Notes 124)
- **Air-launched radio command shown as a datalink.** A radio-command weapon guided from an aircraft (AGM-62 Walleye II) gets the dashed datalink line
  from the aircraft's radar point instead of the radar beam on the weapon (the real one used a datalink pod). Ship-launched radio command keeps the beam.
- **Aircraft radar frustum start 2 % of the aircraft's width** (was 10 %, same day). (Notes 123)
- **Aircraft radar beams are frustums.** They start 90 % of the way to the nose (as before) as a disc 10 % of the aircraft's width across, instead of a point. (Notes 122)
- **No search cone for a seeker that has a target fair mode hides.** In fair mode a missile homing on a ship your side holds no track on (e.g. your
  SS-N-19 in its terminal run) fell through to the full-field-of-view search cone. A seeker with a target now never draws the search cone; when the
  target is hidden it draws no cone. (Notes 121)
- **Anti-ship search cone by flight stage (second try).** The first try keyed on the game's pop-up flag, which the SS-N-12 and SS-N-19 never set (no
  `TerminalPopUp` in their data). Now, for missiles fired at ships: seeker on before the terminal approach = searching (the game's
  `SearchForTargetsTime`, the group leader from 60 % of seeker range) = full search cone; in the terminal approach = a normal cone onto what it homes on
  (lock, strongest echo, current or commanded target), never the search cone. SAM / AAM cones unchanged. A temporary probe writes each anti-ship
  missile's stage and seeker state to LogOutput.log ("Seeker probe", up to 400 lines) to check it. (Notes 120)
- **`Wingman` on the missile label.** A wingman of a missile group shows `Wingman` as its guidance instead of its mid-course link (`Radar Command`
  …): it flies off the group leader. Once the group splits, its own seeker shows as before. (Notes 119)
- **Radar-command beam only to the missile the radar tracks.** A promoted group leader (the first leader shot down) still got a beam: the game
  hands it the guiding radar but never re-aims the radar at it. The beam now goes only to the missile the radar is aimed at (`_targetObject`). (Notes 119)
- **No radar beam to a target the radar cannot reach.** Since the multi-channel change a fire-control radar beamed every target it holds a channel on;
  for radio-command anti-ship missiles (SS-N-12, SS-N-19) the game also files the missile's target under the radar, so a beam ran to a ship over the
  horizon. Extra channel targets now need to be within the game's own range for that radar (`GetRange`: horizon, detection range, jamming); the target
  it is aimed at always gets its beam. (Notes 118)
- **Search cones to the seeker's full range.** A seeker that is on with nothing locked (e.g. an SS-N-12 / SS-N-19 searching in its pop-up) drew its
  search basket only out to about 2 nm; it now reaches the seeker's whole range (25 nm / 35 nm for those two). (Notes 118)
- **Command / datalink lines only to missiles the launcher really guides.** A radar-command beam (e.g. SS-N-12: active radar seeker, radio-command
  mid-course) or a datalink line is drawn only while the game guides that missile from its launcher: not a wingman of a missile group (wingmen fly
  off the leader), not after the group splits up (each homes on its own seeker), not during launch or the first turn. A salvo showed a beam to
  every missile before. (Notes 117)
- **Aircraft radar beams start at the nose.** An aircraft's radar beams and links start 90 % of the way from its tail to its nose instead of at the
  sensor position. (Notes 117)
- **Test mission `11 Everything`** (SensorViewTests, generated by `tools/make_missions.py`): Ticonderoga, Spruance (towed array), Perry (towed decoy),
  Los Angeles, 2 F-14A, EA-6B, S-3A, SH-3H against Slava (Top Dome), Sovremenny, Victor III, 2 Tu-22M2 (AS-4), Tu-16P jammer and a Su-24M with Kh-58;
  deep water, sea state 4. Not run yet. (Notes 116)
- **Damaged modules on the models: built, then removed the same day** at the user's request (yellow damaged / black destroyed modules). (Notes 115)
- **Radar labels removed.** The fire-control radar names at their beam start (`SPG-62 (dish)` …) are gone, with their setting `[Display] RadarLabels`
  (also taken out of the installed cfg). The "Beam start" lines in LogOutput.log stay. (Notes 115)
- **No lines to targets; passive seekers get scaled frustums.** The dashed line from passive-seeker munitions (IR, TV, anti-radiation, passive sonar)
  to what they go for and the anti-radiation line to its emitter ("homing on …") are gone. Their seeker cone is now the same frustum as the active
  seekers': from the seeker head to the target, wide enough to hold it, narrowing close in by the field of view (it was the whole field of view out
  past the target). (Notes 114)
- **Missile stage marks removed.** Missiles draw no plan at all now (no route, no stage rings: seeker on, sea-skim, terminal, torpedo drop …). The
  anti-radiation line to the emitter stays; the torpedo's seeker-enable ring stays. (Notes 113)
- **New missile label**, one stat per line like ships, subs and torpedoes: name (with detected-by letters), `SPD / RTS` row, `Alt: n ft`; for your own
  missiles (or Everything) `Impact in` (to the point the game measures its stages to; `-` while the estimate is rising, as on torpedoes), the flight
  stage with `seeker on`, and the guidance in use: once the seeker is on, by seeker (`illuminated` for semi-active, so the SA-N-6 reads illuminated,
  `active radar`, `infra-red`, `anti-radiation`, `laser`, `TV`), before that the mid-course link (`datalink`, `radar command`, `on wire`, `inertial`);
  red `NO LINK` / `WIRE OUT`; problems in red on their own line (`DESTROYED`, `SPOOFED`; owner only `LAUNCH FAIL`, `SEEKER FAIL`, `JAMMED`, `WRECKED`,
  `CIWS n%`, `target lost`). Dropped: `t n s d n nm` and the run left. No fuel or target lines (by choice). Unguided munitions keep just the name. (Notes 112)
- **Radio command: no datalink line.** A radio-command missile keeps the guiding radar's beam on it; the dashed line to the radar is gone (redundant). (Notes 111)
- **Multi-channel fire-control radars: a beam to each target.** A targeting radar now beams every target it holds a channel on (`_associatedTargets`,
  e.g. 3 on Top Dome), not only `_targetObject`, the last target set, which hopped between targets on one antenna. Its own guided missiles are left to
  the weapon links. (Notes 111)
- **No route lines for guided munitions; predicted paths removed.** Missiles and torpedo run-outs draw no route or path line at all (guided bombs
  none either). Only the stage marks remain, as hollow rings facing the camera with their note (seeker on, sea-skim, final alt, pop-up, dive,
  terminal, torpedo drop; a torpedo's seeker enable). Code kept in `removed-ScenePredict.cs.txt`. Ballistic arcs (bombs, rockets, RBU, ASROC) and
  torpedo search patterns are unchanged. (Notes 110)
- **Stage marks where the game switches.** They were placed by distance to the aim point; the game measures to its intercept position (flat), or
  for a semi-active missile at an air target to the target itself in 3D. Marks now sit on the straight run to that point at the game's distance;
  sea-skim and final-alt marks are drawn at the height they set. (Notes 110)
- **Predicted paths, third pass.**
  - Loft drawn: climbs at the waypoint's climb angle (`MaxLoftAngle`) to the loft height, holds it, comes down at its descent angle; an "immediate"
    step with a loft height (cruise missiles like the AS-4) climbs at its climb angle instead of jumping. SAMs / AAMs fly their loft by the profile too,
    then steer in 3D at the target.
  - Rough in the calculation, smooth on screen: about 120 coarse steps with a step length kept from frame to frame, resampled to 48 points, eased toward
    last frame's line (restarts on a big jump), drawn as a Catmull-Rom curve. Replaces the fine steps / input smoothing of the second pass (shakier).
  - Dual-mode SAMs fired at a ship act like anti-ship missiles (profile, ticks, shown only toward the followed / selected unit): goes by what the
    missile was fired at (`_isTargetAirborne`), not its ammunition type.
  - Datalinks (datalink / radio-command line to the guiding radar, radar-to-target datalink line, radio-command beam, wire) only for munitions of one
    unit: the unit whose munition you follow (then all its munitions' links show), else the unit you follow, else the selected unit.
  (Notes 109)
- **Predicted paths, second pass.**
  - Steady: fixed game-time steps (doubling bands) and smoothed target velocity / own speed, instead of a step length that changed every frame.
  - Smoother: every step drawn (up to 1500), finer steps.
  - Anti-ship / land-attack missiles: steered sideways at the target and only through real route waypoints; the height follows the game's own profile
    (distance-to-target and height-only waypoints with their pitch modes: linear, arcs, loft / pop-up), so a high diver like the AS-4 cruises and dives
    as in the game instead of the old shaky straight legs.
  - Shown only for the missile you follow, or missiles heading for the unit you follow or have selected.
  - No path at all when it is going to miss: not closing (after the first 3 s), passes the target in the prediction, decoyed, no link or seeker failed.
  (Notes 108)
- **Predicted flight paths for guided munitions.** Missiles, guided bombs / rockets and torpedo run-outs no longer draw straight lines between
  waypoints: the munition is flown forward by the game's steering rules (remaining waypoints, then the lead intercept point or straight at the target,
  turns capped by its turn rate and g limit, target holding course and speed, speed held, half way to top speed while boosting). Drawn: the curved path,
  a cross with `intercept Ns` (torpedo run-out: `aim point Ns`; `end of run` if it runs out first), a dashed line where the target will have gone, and the
  state ticks on the curve. An estimate: it moves as the target manoeuvres. New file `ScenePredict.cs`. (Notes 107)
- **SAM / AAM plans only on the followed missile.** Surface-to-air and air-to-air missiles (ammunition `TargetType=AAW`) draw their route and state ticks
  only when they are the munition you follow, also with `FullView`; other weapons unchanged. (Notes 106)
- **Relative speed from the followed munition.** When you follow a munition, every label's `RTS` is relative to it (closing positive), and the selected
  unit gets an RTS too; otherwise it stays relative to the selected unit. (Notes 106)
- **No crew figures on ship models.** The sailors on deck are separate model parts (named `Crew` / `*_crew`; 229 stock ships have a `[Crew]` part);
  the view now leaves them out of the drawn models. No setting. (Notes 105)
- **Convergence zones and sub depth ruler: built, then removed the same day.** Built unasked from an audit request ("check what we missed" meant a
  list only); the user had them removed. Code kept in `removed-SceneZones.cs.txt` (settings `ConvergenceZones`, `DepthRuler` are gone). The audit list is in notes 102.
- Build note: the shipped dll has always been the default (Debug) build; keep building without `-c Release` so sizes compare.

## 2026-10-22

Checked against game 0.8.7 (build 261021) first: no mod change needed (notes section 94).

- **Oblique seeker cones.** A munition's seeker cone is cut flat at the seeker end by a plane square to the weapon's
  heading (an ellipse when the cone points away from it) and starts 90 % of the way from the tail to the nose instead of at the tip.
  New settings `[Display] SeekerFramePosition` (0.9) and `ObliqueSeekerCones` (true). (Notes 95)
- **Seeker shrink to full size.** `SeekerFovFill` default 0.5 → 1: the close-in narrowing starts only when the target fills the whole
  field of view (low-FOV cones were too thin). Installed cfg set to 1.
- **CIWS look.** Rounds are single thin tracer dashes; the faint line joining each round to the previous one is gone. (Notes 96)
- **Tiny impacts.** Small-calibre hits (20 mm CIWS) draw as 3 px sparks that fade in about a third of the time, instead of the 10 px
  minimum ball every blast got. (Notes 96; the cause is the best explanation from code, not confirmed in game.)
- **Air-burst shells.** A gun shell that bursts in the air with nothing hit now draws an explosion sphere (it never makes a blast in
  the game, only a visual effect). New patch on `Projectile.MoveProjectile`. (Notes 96)
- **Gun splash vs explosion.** A shell is a splash when the game flagged it as ending on the water, an explosion when it hit a ship,
  land or the ground. Was a position test that missed at high time compression and counted near misses as hits. (Notes 97)
- **Air bursts, second attempt (same day).** The first patch only caught a shell whose fuse ran out with nothing hit, which was not the
  case seen in game. Now any gun shell that ends without a blast and without reaching the sea draws the sphere, which includes
  proximity bursts near an aircraft or weapon (the damage is applied in ProcessCollision, which cancels the blast). The first 10
  bursts are written to `LogOutput.log` ("Air burst sphere: ..."), so a still-missing sphere can be traced. (Notes 99)
- **Seeker point 80 %.** `SeekerFramePosition` default 0.9 → 0.8 (installed cfg set too). (Notes 99)
- **Illuminator / radar beam (first version, replaced the same day).** 20 % narrower, plus a raise that never fired because the dish
  was measured together with its child objects. (Notes 99)
- **Illuminator / radar beam starts at the dish.** Where the unit file names a separate dish object with its own mesh (`Radar=`,
  189 of 421 targeting radars: SPG-55, SPG-51, SPG-60, MK-95 ...) the beam starts at the middle of that dish and is as wide as the dish;
  other radars (mount only, dummy mount, dish with no mesh) start at the sensor and are as wide as the whole module. All 20 % narrower.
  New setting `[Display] BeamFromDish` (true; false = module width everywhere). Before-state backup in
  `SensorView/backups/2026-10-22-before-dish-beam/`. (Notes 100)
- **Radar labels and numbers.** Every fire-control / illuminator radar is named where its beam starts, with what the start is measured
  from, e.g. `SPG-62 (dish)`, `SPG-60 (mount only)`, `... (no model)`, `... (dish has no model)`. New setting `[Display] RadarLabels` (true).
  For your own side's radars `LogOutput.log` also gets one "Beam start ..." line per radar with the module size, dish size, beam
  radius and how far the start is from the sensor position (in metres). (Notes 100)
- **Test mission** `09 Radar dish beams` (SensorViewTests) with long-range SAM ships of each radar type: Ticonderoga (separate dishes), Virginia (mount only + dummy mount), Kirov (mount only + separate dishes), Kashin (dish with no model). First version used Leahy / Belknap / Forrestal (Sea Sparrow, short range, Belknap looked like a second Leahy) and was replaced.
- **Test-mission loader** left a `qa-request.txt` in the mod folder to open that mission and switch the view on.
- **Air bursts now work.** The air-burst patch was written twice but never registered in `Plugin.cs` (this mod registers each patch class
  by name), so it never ran. Registered now; a test run (mission 05) added a sphere for each proximity burst of the 5 in and 3 in
  guns (radius 0.06 / 0.089 = 4 / 6 m). The first 25 shell ends, 10 air bursts and 5 shells fired are logged ("Shell end", "Air burst sphere",
  "Shell fired") as a probe. (Notes 101)
- **Splash vs explosion confirmed by data.** Gun-duel run: shells that hit the sea ended 0.1 – 0.34 below the surface, outside the old
  position band, which is why they drew explosions; the game-flag rule from earlier today handles them. (Notes 101)
- **Seeker cap width 30 %.** `[Display] MunitionConeEndWidth` default 0.5 → 0.3 of the missile's width (installed cfg set). Config text said
  "of the weapon's length" while the code used the width; text corrected.
- **Seeker point 85 %.** `SeekerFramePosition` default 0.9 → 0.8 → 0.85 (installed cfg set).
- **Munitions solid.** Missiles, torpedoes, bombs etc. are drawn opaque instead of with the model opacity. `[Display] MunitionsOpaque`
  (true; false = as before). Backup `SensorView/backups/2026-10-22-before-opaque-munitions/`.
- **Fixed:** NullReference in the weapon links when the guiding ship of a munition was already destroyed (99 errors in one air strike run).
- **Test loader:** a `qa-request.txt` without a `compression` line no longer sets or holds the time compression (attended tests).
- **Test mission** `10 Gun air burst` added (Gearing + Spruance against 4 low aircraft); in the one run the aircraft never engaged, mission 05 was used instead.
- Not changed, open: a green full cone seen briefly on a RIM-66C (probably the illuminator beam; no diagnostic added yet).

## 2026-10-20 — rounds 34–40

- **Round 34:** NO LINK rule, red X on a seeker failure, noise lines like ESM in fair mode, detected-by letters in brackets (S/E)
  instead of "(est)", stepped terrain.
- **Round 35:** abstract sensor rings for the spectated unit tried through five tweaks, then **removed** (looked bad;
  source kept in `removed-SceneSensorRings.cs.txt`).
- **Round 36:** text drawn by the mod; failed munitions draw no seeker frustum.
- **Round 37:** 3D heading needle with the symbol, masts "Visible", snorkel noise orange. Launch transients tried and **removed**
  (the stock inis never set the value the game reads).
- **Round 38:** fair-mode contact ellipse states, then switched off by default (`[Visibility] ContactEllipses = false`).
- **Round 39:** fair-mode map contacts with dashed symbols; label overlap culling restored.
- **Round 40:** the Tico SM-2 stall traced to a HarmonyX 2.9 bug triggered by the Workshop mod UnguidedBombSalvo, not to Sensor View;
  freeze fix in MapContacts. Details: `removed-EngageLoopFix.cs.txt`, notes round 40.

## 2026-10-19 — rounds 1–33 (underwater batch and follow-ups)

- **Install:** local copy replaces the Workshop one (Workshop item unticked).
- **Labels:** one stat per line — name, DESTROYED, speed, dB, depth / altitude, and orange lines for Emission, Active Sonar and
  Cavitating; speed row with relative-speed icon and sign (closing positive); emission strength as the game shows it, only when
  an ESM hears it (rounds 26–29).
- **Underwater:** cavitation bubble plumes at each propeller (rounds 3–5), surfaced-submarine rule, seabed columns for the
  spectated unit (rounds 25–26), underwater camera no longer hides far surface ships, MAD stadium and wire start inside the hull
  (round 30).
- **Torpedoes:** run-out label "Cruising", "searching" vs "homing", circle and spiral search drawn geometrically, decoy torpedoes
  (MOSS) shown with pulses and no false re-attack circle, a torpedo above the sea is air (fixes the parachute bug), enable ring
  removed (rounds 7–14); wake-homer whole-course prediction removed (round 31).
- **Terrain:** sea grid and range rings drawn right after the terrain, terrain tinted by height (rounds 15–16).
- **Seeker cones:** close-in narrowing from the seeker's own field of view with `SeekerFovFill` (rounds 17–19).
- **Contacts:** ellipse contacts tried and **removed** (rounds 20–22); the game's own NTDS map symbols (rounds 23–24);
  heading needle on the symbol (round 26).
- **Round 33:** ASW research only, nothing built.

## 2026-10-18

- Diagnosed why the Workshop copy "does nothing" (notes 92). No code change.

## 2026-10-17 — first build

- Sensor View, the fourth mod: a button (key `]`) that switches the 3D view to a War Thunder style sensor view — dark sea grid, glowing
  unit models, sensor beams and seeker cones, datalinks, wakes, weapon plans (missile flight stages, torpedo run-out and search,
  bomb and rocket impact points, depth-charge fuze depths, gun and CIWS aim points, shell splashes, lasers, jamming, end-of-flight
  reasons), fair mode that shows only what your side tracks. (Notes 86–88)
- Overlay under the game's UI, passive (infra-red, TV, anti-radiation, passive sonar) cones, focused view (notes 88, 90).
- Fifth mod "Sensor View test missions" (mission-only) and the first unattended QA rounds (notes 89, 91).

---

## Rule for every session

Every change to Sensor View gets a line in this file **in the same session, before the final answer**: date, what the user sees,
the setting name if there is one, the notes section. Also update `FEATURES.md` and append to the notes file. If something was
removed or tried and dropped, say so.

2026-11-13 - tools/OfflineRender viewer: up/down, PageUp/PageDown and Tab/Shift+Tab step through all scenes (keys 1-9 only reached 9 of 18); side list shows every scene. Tool only, mod unchanged.
2026-11-13 - tools/OfflineRender viewer: terrain, soft-beam and blasts now draw in the 3D window too (they were PNG only: the window had no per-corner-colour triangles). Viewer draws TriV through rlgl, both sides; terrain mesh cached per frame; F key cycles the PNG's frames 1-4 (opens on 2 = the current terrain look). Tool only.
2026-11-13 - tools/OfflineRender: scene "terrain-shaded" (the TerrainLook menu's second look, Shaded) next to "terrain" (Topographic); both through TerrainMath.Colour. Classic not covered (Terrain.BandColor is not game-free). Tool only.
2026-11-13 - Terrain contour arithmetic moved from TerrainLook (ContourTri / Level / LandLine / SeaLine / SeaContoursFt) into TerrainMath.ContourTri (game-free, same numbers; TerrainLook.ContourTri now calls it with a segment callback). tools/OfflineRender terrain scenes draw the contour lines through it (defaults: on, 300 ft). Mod built only, NOT installed.
