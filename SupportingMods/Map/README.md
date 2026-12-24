# Sensor View - Map (local.sensorview.map, 0.3, 2026-12-23)

A Sensor View addon: the tactical map in Sensor View's look, on its camera views (API 10). One kind of map, in any number of the game's own tactical displays:

- **Skin.cs**: the look on one map. The game's map control (MapControl.MapBase) stays and stays in charge: drag, zoom, orders, waypoint handles, rulers and drawings, formations, the layers and features of its
  menu, its keys. Swapped is only the look: its globe picture (RenderedLayer) for ours under it; its unit symbols invisible (still clickable); its texts on units and waypoints left out
  (MapLabelRegistry.ContentFilter), zone names stay; its flat weapon and jamming lines left out of this map (MapSourceSet.Filter); the rest of its lines in the game's own night colours. Middle or
  Alt + left drag turns it (the control's Heading) and tilts it (in the control's own position maths, Patches.cs: texts stay upright); Shift + middle drag moves it.
  Tilt goes from 90 (straight down) through level to -5 (Skin.Lowest); under the sea the centre dot and its ring are blue (Picture.Under); Ctrl + left (or middle) drag takes the pivot off the sea, -36,000 to 100,000 ft: for the control a shift down the
  window (Skin.ShiftFor, applied in TiltPatch). Without Ctrl a drag never changes the height (Skin.Drag, DragPatch). What hangs on a unit's symbol,
  waypoint handles and the attack's texts are lifted to their height (Raise).
- **Windows.cs**: which maps there are. The game's own (while "Sensor View map in the tactical display" is on) and any number of ours: another `SceneMapViewModel` in `WindowHost.Windows`, which the game's page
  turns into frame, tool bar and menu, as for its second screen. We update, close and dispose of them (MainGameViewModel.OnLateUpdate / OnStart / OnDestroy) and keep one selection for all.
- **WindowMenu.cs**: the entries in the menu (three lines) of every map window, and the buttons diamond (Sensor View's sign), 3D and follow on its tool bar.
- **Rows.cs**: all settings, declared once, shown in three places: Sensor View's options menu (Mods, Map), the window menus, the page behind "Settings" in the game's Mods screen (ModSettings.cs).
- **Chart.cs**: the flat map's texts for our labels (names, track number and type, crew's progress, bearing and range) and the layers of its menu that leave units out.
- **Cover.cs**: the land's colours as in the game ("Terrain colours"), from its ground textures, shader thresholds and ground cover maps.
- **Picture.cs**: the camera, what the view shows, how large; **Land.cs**: the ground's heights, on another thread.
- **Marks.cs**: radar warning and jamming as solids (the game's flat signs are hidden), raised ellipses, height lines, courses, the attack, hover brackets, the centre dot.
- **Patches.cs**: what is hooked into the game's map code; each asks which map it is for. Also: the game's windows share one animation for full screen, only the right one may stretch.
- **Picker.cs**: what a click means (nearest symbol, label, the next one on a second click).
- **HighGround.cs**: the terrain warning: hatching over land too high for the selected aircraft, or sea bed too high for the selected submarine; strips worked out on another thread from Land.Source, drawn by SensorViewGround.Over.
- **Unseen.cs**: Cheat only: attack orders on units your side has not found (a map entry made for the moment, then EngageTask._ignoreIfUndetected and AI.IsProcessed), and orders without regard to sensor range (postfixes on
  the game's range checks, for ordered pairs of shooter and target only), in flight too (Missile.CheckRadioConnection).
- **Orders.cs**: waypoints at the height they send the unit to, the course the game has worked out (UserRootNode.SimulatedRoute) with heights, and the attack being aimed (the game's AttackingState, read by reflection; missiles are flown
  by Flight.cs), worked out eight times a second. Drawn by Marks.cs.
- **Flight.cs**: a missile flown before it is fired: stages from Missile.CreateWaypointConfigs, steering point from Waypoint.UpdateAndGetActiveWaypoint, loft height, thrust,
  drag and turn limits from MissileSimulator / WeaponBase; ours are only drop, boost, turning the nose and when a stage begins. Ends at hit, miss, ground or range.
  Check it after a game update: test command `everyshot on` flies every missile anyone fires again and logs `shot n ... apart mean / worst`, with both ways in
  BepInEx/config/local.sensorview.map.flown.*.txt; `keep` / `flown` compare one preview with the missile fired after it.
- ModSettings.cs: the Settings button in the game's Mods screen and its window; nearly the same file is in Faster Loading (this one also has choices).

Orders are never ours: every press goes to the game's current interaction state (Game.Mouse -> IInteractionState.MouseAction), with the
game's own map entry (MapUnitViewModel) of what was hit.

## The look
Sensor View's terrain colours, painted about a point a pixel (SensorViewGround.Paint) from the game's height map (half a mile a point; beyond it the world's coarse heights), for the whole
window and never from the loaded 3D terrain, which would show where undetected units are. Land darker than in the world (55 %) so signs stand out. Symbols as large as the game map's, one-line labels in the new
symbol style, the whole label for the selected unit and the one under the mouse. Models are true to scale (or "Model size" times that) from 12 px on. The map's layers are its own: the switches for the
view in the world do not reach it.
Overlapping symbols of one formation (yours and allies') are one with their number, as on the game's map with Auto Label Placement (Chart.FormationOf, SensorViewCameraView.GroupOf); labels stand at the right.

## The rule for heights
The 3D map never knows more than the flat one. In Fair / Strict (SensorViewCameraView.FlatContacts) another side's contact stands at the
altitude the flat map prints for it - Vehicle.Altitude, there once a sensor of yours has measured it. Never measured (passive contacts): it lies
on the sea, and its live error ellipse rises as a column to a height that is the same for every aircraft (50,000 ft; submarines down to
1,500 ft). From straight above both are the flat map's ellipse. A contact with a fix moves every frame, its measured height too (SteadyContacts).
An attack preview at a contact of unknown height ends at the weapon's usual target height, and a torpedo's depth never follows a submarine's. Models are level (no pitch or bank) and only for identified contacts; beams end
at the contact as drawn; what is no contact is left out. Own units keep their height, with a line to the sea.

Build: `cd src && ~/.local/share/dotnet/dotnet build` (needs SensorView/build/SensorView.dll) -> build/. Install: StreamingAssets/SensorViewMap.
Unattended checks: TestCommands.cs (only with BepInEx/config/local.sensorview.map.test).
