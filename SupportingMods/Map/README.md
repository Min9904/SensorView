# Sensor View - Map (local.sensorview.map, 0.2, 2026-12-22)

A Sensor View addon: the tactical map in Sensor View's look, on its camera views (API 9). Its choices are rows in Sensor View's options menu (Mods
tab, "Map": Entry.cs MapModule); where the window is and what it shows is in BepInEx/config/local.sensorview.map.cfg. Two versions:

- **3D map** (MapWindow.cs, Marks.cs, Land.cs): Ctrl + ] or the 3D button on the map's tool bar. One of the game's own windows (WindowHost +
  FreeContent). Left click select, left drag move, middle drag (or Alt + left drag) turn and tilt, wheel zoom, right click = the game's order.
- **In place of the game's map** (TacMap.cs): the SV button on the tactical display's tool bar swaps the chart for this map, in the same window. The
  game's map control (MapControl.MapBase) stays and stays in charge: drag, zoom, orders, waypoint handles, rulers and drawings, formations, the
  layers and features of its menu, its keys. Swapped is only the look: its globe picture (RenderedLayer) for ours under it, its unit symbols and
  labels made invisible (still clickable; Sensor View draws both), its lines in the game's own night colours. Middle or Alt + left drag turns it
  (the control's Heading) and tilts it (in the control's own position maths: TiltPatch, TiltViewportPatch, TiltAnglePatch - texts stay upright);
  Shift + middle drag moves it. The dot in the middle (Marks.Pivot) is what it turns about. What hangs on a unit's symbol, waypoint handles and the attack's texts are lifted to their height (Raise).
- **Picker.cs**: what a click means (nearest symbol, label, the next one on a second click).
- **Orders.cs**: waypoints at the height they send the unit to, and the attack being aimed (the game's AttackingState, read by reflection; missiles are flown
  by Flight.cs), worked out eight times a second. Drawn by Marks.cs for both.
- **Flight.cs**: a missile flown before it is fired: stages from Missile.CreateWaypointConfigs, steering point from Waypoint.UpdateAndGetActiveWaypoint, loft height, thrust,
  drag and turn limits from MissileSimulator / WeaponBase; ours are only drop, boost, turning the nose and when a stage begins. Ends at hit, miss, ground or range.
  Check it after a game update: test command `everyshot on` flies every missile anyone fires again and logs `shot n ... apart mean / worst`, with both ways in
  BepInEx/config/local.sensorview.map.flown.*.txt; `keep` / `flown` compare one preview with the missile fired after it.
- ModSettings.cs: the Settings button in the game's Mods screen and its window; the same file is in Faster Loading. Rows are declared once (Entry.cs MapModule).
- Picture.cs: the camera, ground and textures both use.

In the 3D window orders are never ours either: every press goes to the game's current interaction state (Game.Mouse -> IInteractionState.MouseAction), with the
game's own map entry (MapUnitViewModel) of what was hit.

## The look
The old top view's (user 2026-12-22): Sensor View's terrain colours and contours, symbols, full labels, straight down unless tilted. The ground is
Sensor View's own drawing (SensorViewGround, Look.Fine: its colour steps without squares) from the game's height map (Land.cs, on another thread), for the whole window and never from the loaded
3D terrain, which would show where undetected units are. Models are true to scale (or "Model size" times that) and take
their symbol's place from 12 px on.

## The rule for heights
The 3D map never knows more than the flat one. In Fair / Strict (SensorViewCameraView.FlatContacts) another side's contact stands at the
altitude the flat map prints for it - Vehicle.Altitude, there once a sensor of yours has measured it. Never measured (passive contacts): it lies
on the sea, and its live error ellipse rises as a column to a height that is the same for every aircraft (50,000 ft; submarines down to
1,500 ft). From straight above both are the flat map's ellipse. A contact with a fix moves every frame, its measured height too (SteadyContacts).
An attack preview at a contact of unknown height ends at the weapon's usual target height, and a torpedo's depth never follows a submarine's. Models are level (no pitch or bank) and only for identified contacts; beams end
at the contact as drawn; what is no contact is left out. Own units keep their height, with a line to the sea.

Build: `cd src && ~/.local/share/dotnet/dotnet build` (needs SensorView/build/SensorView.dll) -> build/. Install: StreamingAssets/SensorViewMap.
Unattended checks: TestCommands.cs (only with BepInEx/config/local.sensorview.map.test).
