using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>GL drawing of the sensor view: sea grid, range rings, track symbols, drop lines, velocity vectors.</summary>
internal static partial class Scene
{
    private static readonly float[] GridNm = { 0.25f, 0.5f, 1f, 2f, 5f, 10f, 20f, 50f, 100f, 200f, 500f };

    // Last grid choice, shared with the ring labels.
    private static float _spacing;
    private static Vector3 _center;
    private static Vector3 _camPos;
    private static float _horizonUnits = float.MaxValue;

    /// <summary>Drawn this frame, for the QA log.</summary>
    internal static int ConeCount, RouteCount, TriCount;

    /// <summary>Range rings are for the main view only: an addon's camera (a map) never has them (user 2026-12-22).</summary>
    private static bool RangeRingsOn => Plugin.ShowRangeRings.Value && Views.Now == null;

    internal static void Draw(Camera cam, List<Contact> contacts, Vector3 ringCenter, bool haveRing, SalvoGroups salvos)
    {
        ConeCount = 0;
        TriCount = 0;
        RouteCount = 0;
        DrawLog.Untag();
        EllipseCount = EllipseSeen = 0;
        RingLabels.Clear();
        TurnLabels.Clear();
        FanLabels.Clear();
        Notes.Clear();
        TowLabels.Clear();
        Illuminated.Clear();
        _notchRings.Clear();
        ClearOutline();
        _rows.Clear();
        _ringKeys.Clear();
        Vector3 camPos = cam.transform.position;
        _camPos = camPos;
        _drawCam = cam;
        // under the sea the camera is the sonar's world: no eye horizon there
        _horizonUnits = Plugin.Horizon && !Views.Map && camPos.y >= 0f ? Runner.HorizonMeters(camPos.y * Runner.MetersPerUnit, 0f, 3.57f) / Runner.MetersPerUnit : float.MaxValue;
        // (the sea grid and the grid on the land were drawn before, in DrawGridPass, tested against the terrain)
        LayerLabel = null;
        SensorViewCameraView view = Views.Now;   // an addon's camera: its switches leave things out
        bool effects = view == null || view.Effects;
        ObjectBase spec = Runner.Spectated;
        if (view == null && Plugin.ShowLayer.Value && Features.Ours(Feature.Layer) && spec != null && (spec._type == ObjectBase.ObjectType.Vessel || spec._type == ObjectBase.ObjectType.Submarine))
            DrawLayer(spec.transform.position);
        if (effects && Plugin.ShowWakeBubbles.Value && Features.Ours(Feature.Wakes)) DrawWakes(contacts, cam);
        ForgetPuffs(false);
        try { if (view == null || view.Trails) Trails.Draw(contacts, cam); }
        catch (System.Exception e) { Plugin.LogOnce("trails", e); }
        if (Runner.Fans.Count > 0 && Features.Ours(Feature.Fans) && (view == null || view.BearingFans)) DrawFans();

        float wppScale = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight);
        Vector3 right = cam.transform.right, up = cam.transform.up, fwd = cam.transform.forward;
        salvos.Build(cam, contacts);
        if (view == null || view.Symbols) DrawContacts(contacts, camPos, right, up, fwd, wppScale, Runner.Markers, salvos);
        if (effects) DrawGameFx(cam, contacts);   // the game's own jets / chaff / flares / bubbles, tinted (GameFx.cs)
        Runner.LinePass();           // GameFx set the particle material's pass

        // (fires and sonar pings are modules since 2026-11-04: CoreModules.cs, drawn in the extensions pass)
        if (effects)
        {
            DrawCavitation(cam, contacts, wppScale);
            if (Layers.On(SensorViewLayers.WeaponEffects)) DrawShockCones(cam, contacts);
        }
        Runner.LinePass();           // the cones set their own material's pass

        // a weapon's seeker on a countermeasure: dashed line to it, "decoyed" (to-do 65 D) - not tied to the beams switches
        if (Layers.On(SensorViewLayers.Decoys) && (LookSettings.DecoyCaptureLines.By.Any || Plugin.DecoyCaptureLines.Value))   // per countermeasure section, checked per line
        {
            GL.Begin(GL.LINES);
            try { CaptureLines(contacts, cam, wppScale); }
            catch (System.Exception e) { Plugin.LogOnce("capture-lines", e); }
            GL.End();
        }

        // (each piece in there has its own layer: Features.Ours)
        const SensorViewLayers inBeams = SensorViewLayers.Beams | SensorViewLayers.SeekerCones | SensorViewLayers.GuidanceLines | SensorViewLayers.Underwater;
        if ((view == null || view.Beams) && Layers.On(inBeams) && (Plugin.BeamsBy.Any || ShipGearAny))
        {
            int cap = Mathf.Clamp(Mathf.RoundToInt(Plugin.FillLayerCap.Value), 0, StencilBits);
            _shareOverlappingGlow = cap > 0;
            bool everything = Plugin.Visibility.Value == Plugin.VisibilityMode.Everything;
            GL.Begin(GL.LINES);
            _ringRanges.Clear();
            for (int i = 0; i < contacts.Count; i++)
            {
                Contact c = contacts[i];
                if (c.Obj == null || c.IsCountermeasure || c.Dead || c.IsBuoy || c.IsMine || c.IsSurvivor || c.LabelOnly) continue;
                // fair mode: your units, the weapons your side sees (detected, or going for your aircraft) and what you spectate;
                // of other units only a pinging VDS your sonar gives away
                if (!(everything || c.Own || c.IsWeapon || c.Obj == Runner.Spectated))
                {
                    if (!Features.Ours(Feature.CablesVds)) continue;
                    try { DetectedVds(c, cam, wppScale); }
                    catch (System.Exception e) { Plugin.LogOnce("vds", e); }
                    continue;
                }
                // a track drawn from the estimate or held still: its beams and routes would start at its true position
                if (!everything && !c.Own && c.Place != 0) continue;
                if (DrawLog.On) DrawLog.Tag(DrawLog.Name(c.Obj), "Sensor beams");
                try { Beams(c, cam, wppScale); }
                catch (System.Exception e) { Plugin.LogOnce("beams", e); }
            }
            foreach (Noisemaker decoy in Features.Ours(Feature.CablesDecoys) ? Runner.DetectedTowedDecoys : _noDecoys)
            {
                try { DetectedDecoyCable(decoy, cam, wppScale); }
                catch (System.Exception e) { Plugin.LogOnce("decoy-cable", e); }
            }
            // beams that dropped out for a frame or two (no flashes)
            try { HeldBeams(); }
            catch (System.Exception e) { Plugin.LogOnce("held-beams", e); }
            GL.End();
            FlushFills(cap);
        }

        // weapon routes: in Full mode every weapon's (fair mode: every own weapon's); else only the spectated weapon and weapons heading
        // for the spectated unit
        if ((view == null || view.Routes) && Plugin.RoutesBy.Any && Features.Ours(Feature.Routes))
        {
            bool everything = Plugin.AllUnits;
            GL.Begin(GL.LINES);
            for (int i = 0; i < contacts.Count; i++)
            {
                Contact c = contacts[i];
                if (!(c.Obj is WeaponBase wb) || c.IsCountermeasure || c.IsBuoy || c.Dead) continue;
                if (c.IsSurvivor || c.LabelOnly) continue;
                Cat wc = Cats.Of(wb);
                if (!Plugin.RoutesBy.On(wc)) continue;
                bool full = Plugin.AllRoutesBy.On(wc);   // (was Full mode) every weapon's route of this kind
                // surface-to-air and air-to-air missiles: only the one you follow (their plans cluttered every air fight)
                bool airMissile = wb is Missile am && IsAirShot(am);   // a dual-mode SAM fired at a ship counts as an anti-ship missile
                // anti-ship / land-attack missiles: the one you follow, or those heading for the unit you follow or have selected
                bool surfaceMissile = wb is Missile && !airMissile;
                bool show = (full && (everything || c.Own)) || IsDumb(wb) && (everything || c.Own || !(wb is Torpedo)) || (airMissile ? wb == Runner.Spectated
                                                   : surfaceMissile ? wb == Runner.Spectated || AtSelected(wb)
                                                   : (everything || c.Own) && IsFocus(wb));   // (a torpedo's plan is its owner's knowledge: aim point, seeker enable, search pattern)
                if (!show) continue;
                try { WeaponPlan(c, wb, cam, wppScale); }
                catch (System.Exception e) { Plugin.LogOnce("plans", e); }
            }
            GL.End();
            FlushFills(0);   // (search areas: not squeezed out by the beams' layers)
        }

        // other mods' extensions and [Rule:...] shapes, last (Extensions.cs)
        DrawLog.Tag("another mod's extension or a [Rule] in SensorViewExceptions.ini", "the extension / rule");
        LookSettings.Clear();   // extension shapes belong to no weapon section: the old single look values
        try { DrawExtensions(cam, contacts, wppScale); }
        catch (System.Exception e) { Plugin.LogOnce("extensions", e); }
        DrawLog.EndFrame();
    }

    /// <summary>
    /// The contacts (symbols, fair-mode ellipses and dimming, mines, buoys, countermeasures, drop lines, sea bed columns, velocity
    /// vectors) and the end markers - the body of Draw, split out 2026-11-10 so the options menu's "?" pictures draw made-up contacts
    /// with this same code (ScenePreviewDemos.cs). Inside GL.LINES itself.
    /// </summary>
    internal static void DrawContacts(List<Contact> contacts, Vector3 camPos, Vector3 right, Vector3 up, Vector3 fwd, float wppScale,
                                      List<Runner.Marker> markerList, SalvoGroups salvos = null)
    {
        float icon = Plugin.IconPixels.Value;
        bool layer = Layers.On(SensorViewLayers.Symbols);
        bool symbols = Features.Ours(Feature.Symbols) && (Views.Now == null || Views.Now.Symbols), markers = Features.Ours(Feature.EndMarkers);
        // a map's symbols have lines of its own thickness (SceneStrokes.cs), drawn over the thin ones
        ILookSink sink = StrokesBegin();

        GL.Begin(GL.LINES);
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            if (!layer && !c.IsCountermeasure) continue;
            StrokesNext();
            float depth = Vector3.Dot(c.Pos - camPos, fwd);
            if (depth <= 0.001f) continue;
            float h = Sz(icon, wppScale * depth);
            float a = c.Live ? 1f : 0.5f;
            if (c.Place == 2) a *= 0.5f;   // frozen: held still where it was last drawn
            a *= 1f - c.Dim;               // a lost track fading out
            Color col = c.Color;
            if (c.Place == 1) { EllipseSeen++; if (c.EllA > 0f) { EllipseOutline(c, col, a); EllipseCount++; } }

            if (c.IsMine)
            {
                // a contact mine: a ring with six horns
                col.a = a;
                Looks.Mine(sink, c.Pos, right, up, h, col);
                DebugState.Drawn("mine");
                continue;
            }
            if (c.IsBuoy)
            {
                // small diamond, and the line down to the hydrophone
                col.a = a;
                Looks.Buoy(sink, c.Pos, right, up, h, col, a, c.HasAux, c.Aux);
                DebugState.Drawn("buoy");
                continue;
            }
            if (c.IsCountermeasure)
            {
                // chaff cloud / powered decoy / noisemaker each with its own look (to-do 65, SceneCountermeasures)
                try { DrawCountermeasure(c, right, up, h, 1f, col); }
                catch (System.Exception e) { Plugin.LogOnce("countermeasure", e); }
                continue;
            }
            // strict fair: the map's symbol (dashed while only estimated) and its name label, nothing else - no pulse, drop line,
            // vector or sea bed column (Contact.LabelOnly; user 2026-12-17)
            if (c.LabelOnly)
            {
                if (symbols) Symbol(sink, c, right, up, h, a);
                // an estimated position (bearing / ESM only, or a contact ellipse): a thin yellow ring round the symbol
                if (c.Ring && !Views.Map) Looks.UncertainRing(Gl, c.Pos, right, up, h, Looks.A(Looks.UncertainRingColor, Looks.UncertainRingColor.a * a));
                continue;
            }

            // fair mode, a weapon your side does not track: model and guidance only - no drop line, vector or symbol (Contact.Bare)
            if (c.Bare) continue;

            // drop line to the sea surface
            if (c.Domain != 0 && (Views.Now == null || Views.Now.DropLines) && Plugin.DropLinesBy.On(Cats.Of(c.Obj)) && Mathf.Abs(c.Pos.y) > 0.02f)
            {
                DrawSurfaceDropLine(c.Pos, right, h, col, a);
                DebugState.Drawn("dropline");
            }

            // the spectated submarine or torpedo, and the torpedoes the spectated unit launched: a column down to the sea bed,
            // notched there, labelled with the water left under them
            if (c.Domain == 2 && !c.Dead && c.Pos.y < -0.02f && c.Obj != null && Plugin.SeabedBy.On(Cats.Of(c.Obj))
                && (Plugin.AllSeabedBy.On(Cats.Of(c.Obj)) || (Runner.Spectated != null
                    && (c.Obj == Runner.Spectated || (c.Obj is WeaponBase sw && sw._launchPlatform == Runner.Spectated))))
                && (c.Obj is Submarine || c.Obj is Torpedo) && Singleton<TerrainManager>.InstanceExists())
            {
                float bed = 0f;
                try { bed = Terrain.HeightAt(c.Pos); } catch (System.Exception e) { Plugin.LogOnce("seabed", e); }
                DrawSeabedColumn(c.Pos, bed, right, h, col, a);
            }

            // velocity vector
            if (Plugin.ShowVelocity.Value && c.Vel.sqrMagnitude > 1e-9f)
                Line(c.Pos, c.Pos + c.Vel * Plugin.VelocitySeconds.Value, col, a, a * 0.2f);

            if (symbols)   // (also each of a group: only their labels are one, user 2026-12-23)
            {
                // on a map the selected one's brackets go round its model
                bool round = Views.Map && c.Selected && c.Obj != null && Models.Drawn.Contains(c.Obj);
                if (ContactSymbolShown(c))
                {
                    Contact s = c;
                    s.Selected &= !round;
                    Symbol(sink, s, right, up, h, a);
                }
                if (round) Looks.Brackets(sink, c.Pos, right, up, Mathf.Max(h * Looks.BracketScale, Models.RadiusOf(c.Obj) * 1.1f, Views.Miniature(c.Obj) * 0.55f * wppScale * depth), Looks.A(col, a));
            }
            // an estimated position: the thin yellow ring round it (Fair; Strict's outsiders draw theirs above)
            if (c.Ring && !Views.Map) Looks.UncertainRing(Gl, c.Pos, right, up, h, Looks.A(Looks.UncertainRingColor, Looks.UncertainRingColor.a * a));
        }

        // where weapons ended: a fading X
        float now = Time.unscaledTime;
        for (int i = 0; i < markerList.Count && markers; i++)
        {
            Runner.Marker m = markerList[i];
            float depth = Vector3.Dot(m.Pos - camPos, fwd);
            if (depth <= 0.001f) continue;
            StrokesNext();
            float h = Sz(icon, wppScale * depth);
            Color mc = m.Color;
            mc.a = Mathf.Max(0.2f, Mathf.Clamp01((m.Until - now) / Mathf.Max(1f, m.Life)));
            Looks.EndX(sink, m.Pos, right, up, h, mc);
        }
        GL.End();
        StrokesEnd(camPos, fwd, wppScale);
    }

    internal static bool ContactSymbolShown(Contact c) => Views.Now != null && Views.Now.EveryLabel ? true : Views.Map && c.Place != 3 && c.Obj != null && Models.Drawn.Contains(c.Obj) ? false : c.Place == 3 || c.Obj == null || !Models.Drawn.Contains(c.Obj) || !Plugin.HideSymbolBy.On(Cats.Of(c.Obj));

    private static void DrawSurfaceDropLine(Vector3 pos, Vector3 right, float h, Color col, float a)
    {
        // (over land it ends on the ground, not at sea level under it, user 2026-12-23)
        float foot = 0f;
        if (pos.y > 0f)
        {
            try { float ground = Terrain.HeightAt(pos); if (!Terrain.NoHeight(ground) && ground > 0f) foot = Mathf.Min(ground, pos.y); }
            catch (System.Exception e) { Plugin.LogOnce("dropline-ground", e); }
        }
        Looks.DropLine(Gl, pos, new Vector3(pos.x, foot, pos.z), right, h, col, a * 0.45f, a * 0.15f, a * 0.3f);
    }

    private static void DrawSeabedColumn(Vector3 pos, float bed, Vector3 right, float h, Color col, float a)
    {
        // Only close to the bottom: within 300 ft.
        float gapFt = (pos.y - bed) * Runner.MetersPerUnit * 3.28084f;
        if (Terrain.NoHeight(bed) || bed >= pos.y - 0.001f || gapFt > 300f) return;
        Vector3 floor = new Vector3(pos.x, bed, pos.z);
        Looks.DropLine(Gl, pos, floor, right, h, col, a * 0.5f, a * 0.5f, a * 0.7f);
        Notes.Add((floor, S.NoteSeabed.F(gapFt.ToString("F0", System.Globalization.CultureInfo.InvariantCulture)), col));
    }

    /// <summary>
    /// The game is guiding this munition from its launcher right now (Missile.OnUpdateEveryFrame's own test): it takes outside
    /// guidance, it is past its launch / first turn, and it is not a wingman of a missile group (they fly off the leader) nor out of
    /// a group that has split up (each then homes on its own seeker). A salvo of SS-N-12 is radar-commanded through its leader only.
    /// </summary>
    internal static bool GuidedFromLauncher(WeaponBase wb)
    {
        if (!wb._requiresExternalGuidance) return false;
        if (wb is Missile m)
        {
            if (m.GroupWingman.Value || m._wasInMissileGroup) return false;
            WeaponBase.FlightStage st = m._flightStage;
            if (st == WeaponBase.FlightStage.Launch || st == WeaponBase.FlightStage.DropFromAircraft || st == WeaponBase.FlightStage.ToBearing) return false;
        }
        return true;
    }

    /// <summary>
    /// Datalinks are shown for the munitions of one unit: the unit whose munition you follow (so all its other munitions' links show
    /// too), else the unit you follow, else the unit you have selected - except with Guidance lines on All (every unit's).
    /// </summary>
    private static bool FromLinkUnit(WeaponBase wb)
    {
        // (Guidance lines off: no such layer in the view in the world, not asked here; a map then has the selected unit's)
        if (Plugin.AllLinksBy.On(Cats.Of(wb))) return true;   // (was Full mode) every unit's links of this kind (fair mode: LinkShown still keeps them to your own munitions)
        // (the rule of 2026-10-27 - every anti-air missile's links while the game's "Hide unidentified in 3D" is off - went 2026-12-22: "Selected" is the
        // selected or followed launcher's, "All" is everyone's)
        ObjectBase spec = Runner.Spectated;
        ObjectBase unit = spec is WeaponBase sw ? sw._launchPlatform : spec;
        if (unit == null && Singleton<ObjectsManager>.InstanceExists()) unit = Singleton<ObjectsManager>.Instance.getActiveObject();
        return unit != null && (wb._launchPlatform == unit || (wb._guidingRadarSystem != null && wb._guidingRadarSystem._baseObject == unit));
    }

    /// <summary>
    /// A missile fired at something in the air. Goes by what it was fired at (Missile._isTargetAirborne), so a dual-mode SAM fired at
    /// a ship counts as an anti-ship missile; with no target, by its ammunition's target type.
    /// </summary>
    /// <summary>
    /// A missile fired at a ship or land (not an air shot): its search cone (the game's round field of view) is cut on top by a ceiling
    /// rising ahead of the seeker at [Display] SurfaceSearchFanDeg - so its height grows with range - and, with ClipAtSea, by the sea
    /// below: a thick fan along the sea (user 2026-11-01: "one cut by the sea and one cut to not go up to the sky"). -1 = no ceiling
    /// (air shots, torpedoes, SurfaceSearchFanDeg 0).
    /// </summary>
    private static float SurfaceFan(WeaponBase wb, float sideHalfDeg)
    {
        if (M.SurfaceSearch.Value == M.SurfaceSearchMode.FullCone) return -1f;
        float fan = LookSettings.SurfaceSearchFanDeg.Of(Cats.Of(wb));
        if (fan <= 0f || !(wb is Missile m) || IsAirShot(m) || AntiAirMissile(m)) return -1f;
        return Mathf.Min(fan, sideHalfDeg);
    }

    private static readonly List<(Vector3 at, Color c)> _slice = new List<(Vector3, Color)>();

    /// <summary>The search area of a missile at ships as a slice (SearchSlice); false: not this one, or not so set - its cone then.</summary>
    private static bool Slice(WeaponBase wb, Vector3 eye, float face, Vector3 look, float halfDeg, Color col, float alpha, Vector3 cutNormal)
    {
        if (M.SurfaceSearch.Value != M.SurfaceSearchMode.Slice || !(wb is Missile m) || IsAirShot(m) || AntiAirMissile(m)) return false;
        float reach = MapSeekerRange(wb), wall = LookSettings.SurfaceSearchFanDeg.Of(Cats.Of(wb));
        _slice.Clear();
        if (!SearchSlice.Build(_slice, eye, face, look, halfDeg, reach, wall, cutNormal, col, alpha)) return false;
        ClearOutline();
        Vector3 end = eye + new Vector3(look.x, 0f, look.z).normalized * reach;
        if (OffScreen(eye, end, reach * Mathf.Tan(Mathf.Min(75f, halfDeg) * Mathf.Deg2Rad))) return true;
        ConeCount++;
        DrawLog.Shape("cone", eye, end, reach * Mathf.Sin(halfDeg * Mathf.Deg2Rad));
        SliceTris();
        if (!Views.Map && !Plugin.HybridView.Value && M.ConeGlow.Value && Plugin.SoftBeams.Value && LookSettings.BeamGlowStrength.Now > 0f)
        {
            // (its glow: the same slice a hair larger, a few times, each faint: a soft edge. Further apart they stood beside it as bands)
            const int shells = 5;
            for (int k = 1; k <= shells; k++)
            {
                _slice.Clear();
                if (!SearchSlice.Build(_slice, eye, face, look, halfDeg, reach, wall, cutNormal, col, alpha * 0.13f * LookSettings.BeamGlowStrength.Now, 1f + 0.007f * k)) break;
                SliceTris();
            }
        }
        return true;
    }

    private static void SliceTris()
    {
        for (int i = 0; i + 2 < _slice.Count; i += 3) Tri(_slice[i].at, _slice[i].c, _slice[i + 1].at, _slice[i + 1].c, _slice[i + 2].at, _slice[i + 2].c);
    }

    /// <summary>
    /// A sea-skimming anti-ship missile's search cone as the strip of sea its seeker looks at (user 2026-11-03, [Display]
    /// SeaSkimmerCut): the share of the seeker range where that strip starts, or -1 (not a sea-skimmer now, an air shot, or off).
    /// Sea-skimming = in the game's sea-skim stages, or after them still low (under 150 m) on its terminal run without popping up.
    /// </summary>
    private static float SkimNear(WeaponBase wb)
    {
        if (!LookSettings.SeaSkimmerCut.Of(Cats.Of(wb)) || !(wb is Missile m) || IsAirShot(m) || AntiAirMissile(m)) return -1f;
        return SeaSkimming(m) ? Mathf.Clamp(LookSettings.SeaSkimmerStartPercent.Of(Cats.Of(wb)), 1f, 95f) / 100f : -1f;
    }

    /// <summary>The strip's height above the sea at the full seeker range, world units ([Display] SeaSkimmerEndHeightM).</summary>
    private static float SkimTop => Mathf.Max(0f, LookSettings.SeaSkimmerEndHeightM.Now) / Runner.MetersPerUnit;

    private static readonly HashSet<string> _skimLogged = new HashSet<string>();

    /// <summary>
    /// A sea-skimmer (user 2026-11-03: by missile type - the SS-N-19 group leader flies at 2000 ft for its group but is one): in the
    /// game's sea-skim stages, or its data has a sea-skim leg (SeaSkimmingStartDistToTarget set) at 100 m (330 ft) or lower - Harpoon,
    /// Exocet, Tomahawk anti-ship, SS-N-2 / 12 / 19 / 22, Penguin ...; not the high cruisers whose "sea-skim" leg is a cruise height
    /// (SS-N-3 12,000 ft, AS-2 3,000 ft, HY-3 985 ft) nor anti-tank missiles (no leg). Not while launching.
    /// 2026-11-03 fixes: the first build only knew it from a drawn cone during the skim stage (seekers switch on later); the second
    /// required under 150 m outside the final-altitude stage, which left out the group leader.
    /// </summary>
    internal static bool SeaSkimming(Missile m)
    {
        var st = m._flightStage;
        bool skim = st == WeaponBase.FlightStage.MoveToSeaSkimming || st == WeaponBase.FlightStage.MaintainSeaSkimming;
        if (!skim && m._ap != null && SkimmerType(m._ap)
            && st != WeaponBase.FlightStage.Launch && st != WeaponBase.FlightStage.AboveWaterLaunch && st != WeaponBase.FlightStage.UnderwaterLaunch)
            skim = true;
        if (skim)
        {
            string type = m._ap?._ammunitionFileName ?? m.name;
            if (_skimLogged.Add(type))
                Plugin.Log.LogInfo($"Sea-skimmer search strip on {type} (stage {st}, {m.transform.position.y * Runner.MetersPerUnit:F0} m, lower edge on the sea at {LookSettings.SeaSkimmerStartPercent.Of(Cats.Of(m)):F0} %, far end {LookSettings.SeaSkimmerEndHeightM.Of(Cats.Of(m)):F0} m above the sea)");
        }
        return skim;
    }

    private const float SkimmerMaxMetres = 100f;

    /// <summary>Its "sea-skim" leg is flown higher than any sea-skimmer (user 2026-12-23: SS-N-3, AS-2, HY-3, Ikara say Cruise there).</summary>
    internal static bool HighSkimLeg(AmmunitionParameters ap) => ap != null && ap._seaSkimmingAltUnity * Runner.MetersPerUnit > SkimmerMaxMetres;

    private static bool SkimmerType(AmmunitionParameters ap) =>
        ap._seaSkimmingStartDistToTargetUnity > 0f && ap._seaSkimmingAltUnity > 0f && ap._seaSkimmingAltUnity * Runner.MetersPerUnit <= SkimmerMaxMetres;

    /// <summary>
    /// A missile made first for air targets (TargetType AAW): SAMs and air-to-air missiles, dual-mode SAMs included. Its search cone is
    /// never cut like a surface shot's, even fired at a ship (user 2026-11-03: "I don't want it to appear on dual mode SAM either").
    /// </summary>
    internal static bool AntiAirMissile(Missile m) => m._ap != null && m._ap._targetType == Ammunition.Target.AAW;

    internal static bool IsAirShot(Missile m)
    {
        if (m._isTargetAirborne) return true;
        AmmunitionParameters ap = m._ap;
        // a missile with only an anti-air role is always an air shot: the game clears _isTargetAirborne whenever it has no target object
        // (fired at a track, target lost), which gave an AIM-54 a surface shot's cut cone (user 2026-11-03: "aim54 got the cone cut")
        if (ap != null && ap._targetType == Ammunition.Target.AAW && ap._secondaryTargetType != Ammunition.Target.ASuW) return true;
        // a dual-role missile: by what it goes for now
        ObjectBase t = m.CurrentIntendedTargetObject;
        if (t == null) t = m.CurrentTarget;
        if (t == null && m._seeker != null) t = m._seeker._lockedOnTarget;
        if (t != null) return t.isAirTarget();
        return ap != null && ap._targetType == Ammunition.Target.AAW;
    }

    /// <summary>A weapon going for (commanded or locked on) the unit you follow or the unit you have selected.</summary>
    private static bool AtSelected(WeaponBase wb)
    {
        ObjectBase spec = Runner.Spectated;
        ObjectBase sel = Singleton<ObjectsManager>.InstanceExists() ? Singleton<ObjectsManager>.Instance.getActiveObject() : null;
        ObjectBase tgt = wb.CurrentIntendedTargetObject, locked = wb._seeker?._lockedOnTarget;
        return (spec != null && (tgt == spec || locked == spec)) || (sel != null && (tgt == sel || locked == sel));
    }

    /// <summary>The spectated weapon itself, or a weapon whose target (commanded or locked) is the spectated unit.</summary>
    private static bool IsFocus(WeaponBase wb)
    {
        ObjectBase spec = Runner.Spectated;
        if (spec == null) return false;
        if (wb == spec || wb.CurrentIntendedTargetObject == spec) return true;
        return wb._seeker != null && wb._seeker._lockedOnTarget == spec;
    }

    // ---- sensor beams ---------------------------------------------------------------------------------------

    private static readonly List<float> _ringRanges = new List<float>();
    private static readonly List<Noisemaker> _noDecoys = new List<Noisemaker>();   // (towed gear taken over by a module)
    private static Color RadarColor => Style.Radar;
    private static Color SonarColor => Style.Sonar;
    private static Color SeekerColor => Style.Seeker;

    private static void Beams(Contact c, Camera cam, float wppScale)
    {
        ObjectBase obj = c.Obj;
        var obp = obj._obp;
        // draw log on: work out (and log) the radar point of every radar aircraft in view, not only those guiding something - so
        // helicopters, AEW and the like can be checked (Radome caches it per type)
        if (DrawLog.On && obj.IsAirUnit && obp != null && (obp._searchRadarSystems.Count > 0 || obp._targetingRadarSystems.Count > 0))
        {
            try { Radome.Get(obj, out _, out _); } catch (System.Exception e) { Plugin.LogOnce("radome-log", e); }
        }
        if (obp != null)
        {
            Lists(obp._searchRadarSystems, c, cam, wppScale, false);
            Lists(obp._targetingRadarSystems, c, cam, wppScale, true);
            if (Plugin.CiwsRadarBeams.Value && Features.Ours(Feature.CiwsBeams) && Plugin.BeamsBy.On(Cats.Mount(obj, Role.Gun)) && obp._ciwsWeapons.Count > 0)
            {
                try { CiwsBeams(obj); }
                catch (System.Exception e) { Plugin.LogOnce("ciws-beams", e); }
            }
            foreach (SensorSystemSonar sonar in obp._activeSonarSystems)
            {
                if (sonar == null || !sonar.CanProduceContacts || sonar.Sensor == null) continue;
                Vector3 sp = sonar.SensorPosition;
                float range = sonar.Sensor.MaxRangeInMeters / Runner.MetersPerUnit;
                if (!RangeRingsOn || !NewRing(range)) continue;
                Ring(new Vector3(sp.x, 0f, sp.z), range, SonarColor, 0.22f);
            }
            if (Features.Ours(Feature.Lasers)) Lasers(obp, cam, wppScale);
            // the unit's own emitters and gear: its type's Beams switch (options menu: Ship / Air / Etc)
            // a ship: Jammers, MAD, towed arrays, VDS, towed decoys and cables each have their own switch (menu layout editor v4)
            bool beams = Plugin.BeamsBy.On(Cats.Of(obj));
            if (beams && Features.Ours(Feature.Jamming)) Jammers(obp, cam, wppScale);
            if (beams || Cats.KindOf(obj) == Kind.Ship)
            {
                // each towed kind is checked in DrawTow (TowShown); the fixed boom MAD here (to-do 86)
                TowedCables(obp, cam, wppScale);
                if (Features.Ours(Feature.CablesMad)) FixedMad(obp, cam, wppScale);
            }
        }
        if (obj is WeaponBase wb)   // (Beams, Guidance lines and Seeker cones each have their own switch inside)
        {
            try { WeaponLinks(wb, cam, wppScale); }
            finally { _coneSea = 0; }
            if (Features.Ours(Feature.Links)) SwarmLinks(wb, Plugin.Visibility.Value == Plugin.VisibilityMode.Everything, cam, wppScale);
        }
    }

    private static bool NewRing(float range)
    {
        foreach (float r in _ringRanges)
            if (Mathf.Abs(r - range) < range * 0.01f) return false;
        _ringRanges.Add(range);
        return true;
    }

    private static readonly List<ObjectBase> _beamTargets = new List<ObjectBase>();

    private static readonly HashSet<ObjectBase> _sarhTargets = new HashSet<ObjectBase>();
    private static int _sarhFrame = -1;

    /// <summary>This frame's targets of semi-active radar missiles in flight (what they are aimed at or their seeker holds).</summary>
    private static HashSet<ObjectBase> SarhTargets()
    {
        if (_sarhFrame == Time.frameCount) return _sarhTargets;
        _sarhFrame = Time.frameCount;
        _sarhTargets.Clear();
        if (!Singleton<ObjectsManager>.InstanceExists()) return _sarhTargets;
        foreach (WeaponBase w in Singleton<ObjectsManager>.Instance._listOfAllWeapons)
        {
            if (!(w is Missile) || w.IsDestroyed || w._launchTime <= 0.0) continue;
            if (w._seeker == null || w._seeker._guidanceType != AmmunitionParameters.GuidanceType.SemiActiveRadarHoming) continue;
            if (w.CurrentIntendedTargetObject != null) _sarhTargets.Add(w.CurrentIntendedTargetObject);
            if (w._seeker._lockedOnTarget != null) _sarhTargets.Add(w._seeker._lockedOnTarget);
        }
        return _sarhTargets;
    }


    /// <summary>
    /// The game's own radar-warning rule (ESM.createPassiveESMContacts, its RWR branch) for one radar and one target: the radar is guiding
    /// (_isGuiding: set at a missile launch on it, or while a gun's fire control fires) and holds the target in a channel, and either none
    /// of its missiles is aimed at the target (a plain lock) or one of them gives the warning (Missile.IsGivingRWRWarning: semi-active or
    /// radio-command while linked, an active radar seeker once it is on; datalink active-radar, IR, TV, anti-radiation ... are silent).
    /// Whatever the missile's seeker and mid-course link, its radar's beam on the target shows exactly when the game warns that target.
    /// </summary>
    /// <summary>
    /// A radar's beam on a target when it lights it: a truth provider's answer first (true: drawn, whatever the dish aim - the provider
    /// knows; false: none), else the game's radar-warning rule (RadarWarns).
    /// </summary>
    private static void Light(SensorSystem radar, ObjectBase target)
    {
        bool? p = radar is SensorSystemRadar r ? Truth.Lighting(r, target) : null;
        if (p == true) TargetBeam(radar, target, force: true);
        else if (p == null && RadarWarns(radar, target)) TargetBeam(radar, target);
    }

    private static bool RadarWarns(SensorSystem radar, ObjectBase target)
    {
        if (radar == null || target == null || !radar._isGuiding || !radar._associatedTargets.Contains(target)) return false;
        bool aimed = false;
        foreach (ObjectBase o in radar._associatedWeapons)
        {
            if (!(o is Missile m) || m.CurrentIntendedTargetObject != target) continue;
            aimed = true;
            // a missile that has flown past the target counts as aimed but gives no warning: no beam for it (no plain-lock beam either)
            if (PastTarget(m, target)) continue;
            try
            {
                // (an addon may say the warning is not this radar's: Truth.Lighting false, asked first in Light)
                if (m.IsGivingRWRWarning(target) && !OwnSeekerWarning(m)) return true;
            }
            catch (System.Exception e) { Plugin.LogOnce("rwr-rule", e); }
        }
        return !aimed;
    }

    /// <summary>
    /// The warning comes from the missile's own active radar seeker, not from the guiding radar (to-do 56: RIM-66P, Aster 30 after
    /// pitbull): no ship beam for it. A mid-course link that itself gives the warning (radio command: YJ-17 / 20, Tianmu) is asked
    /// first, with the game's own test (Missile.IsGivingRWRWarning), and keeps its beam all flight.
    /// </summary>
    private static bool OwnSeekerWarning(Missile m)
    {
        var mcc = m._ap?._midCourseCorrection;
        if (mcc != null && (mcc.GivesRWRWarning || mcc.IsRadioCommand) && m._guidingRadarSystem != null && !m.ConnectionLost.Value) return false;
        return m._seeker != null && m._seeker.isActive() && m._seeker._guidanceType == AmmunitionParameters.GuidanceType.ActiveRadarHoming;
    }

    /// <summary>
    /// A seeker cone's length: the range the game's map draws for it (SeekerViewModel.Range = BearingLaunchPrediction.EffectiveSeekerRange:
    /// the larger of the seeker's active and passive range), so the cone ends where the map's sector does (user 2026-11-02). The
    /// seeker's own _maxRange differs only for a few types (Tomahawk anti-ship 20 vs 100 nm, Soviet wake-homing torpedoes).
    /// </summary>
    private static float MapSeekerRange(WeaponBase wb)
    {
        float r = BearingLaunchPrediction.EffectiveSeekerRange(wb._ap);
        return r > 0f ? r : (wb._seeker != null ? wb._seeker._maxRange : 0f);
    }

    /// <summary>
    /// Aircraft only: a radio-command system on an aircraft is a guidance pod or command link (the Su-24M's APK-9, the A-7E's
    /// AN/AWW-9, the A-4G / F-5A AN/ARW-77, mods' GPS / Link-16 receivers), not a radar on the target - its missile's target gets the
    /// game's radar warning but no beam. Fighter radars are not in radio-command mode (they keep their beams). Ships are not changed.
    /// [Radar:<name>] CommandLink = true / false in SensorViewExceptions.ini overrides it for any system.
    /// </summary>
    internal static bool IsCommandLink(SensorSystem s)
    {
        if (!(s is SensorSystemRadar r)) return false;
        string n = r._systemName;
        if (n != null && Exceptions.Get("Radar", n, "CommandLink") != null) return Exceptions.Flag("Radar", n, "CommandLink");
        return r._mode == SensorSystemRadar.Mode.RadioCommand && r._baseObject != null && r._baseObject.IsAirUnit;
    }

    /// <summary>A radar's beam on a target (RadarWarns decides whether there is one), once per radar and target a frame.</summary>
    private static readonly Dictionary<WeaponBase, string> _whyNot = new Dictionary<WeaponBase, string>();

    /// <summary>
    /// Draw log on: for a missile whose guiding radar draws no beam on its target, one LogOutput.log line per change of reason - every
    /// check of WeaponLinks / RadarWarns / TargetBeam in order (2026-10-30: the Tu-16K's AS-2 showed its command line but no beam).
    /// </summary>
    private static void BeamWhyNot(Missile m, SensorSystem radar, ObjectBase target, bool radarOn, bool lost)
    {
        string why = null;
        try
        {
            float dist = (target.transform.position - radar.SensorPosition).magnitude;
            float reach = radar is SensorSystemRadar rr ? rr.GetRange(target, default).Distance : float.MaxValue;
            if (!radarOn) why = $"radar off or hidden (IsOn={radar.IsOn.Value})";
            else if (lost) why = "link lost";
            else if (!radar._isGuiding) why = "radar not guiding (_isGuiding false)";
            else if (!radar._associatedTargets.Contains(target)) why = $"radar does not hold the target (holds {radar._associatedTargets.Count})";
            else if (PastTarget(m, target)) why = "the missile has flown past the target";
            else if (!m.IsGivingRWRWarning(target)) why = "missile gives the target no radar warning";
            else if (OwnSeekerWarning(m)) why = "the warning is the missile's own active seeker";
            else if (radar is SensorSystemRadar lr && Truth.Lighting(lr, target) == false) why = "an addon says this radar does not light it";
            else if (IsCommandLink(radar)) why = "command link (no target beam)";
            else if (Truth.DatalinkOnly(radar) ?? HideTargetBeam(radar)) why = "datalink-only radar (an addon's answer, or the Aegis-type array rule): datalink line only";
            else if (DishOffTarget(radar, target, out float off)) why = $"the game's dish is not on the target yet ({off:0} deg off)";
            else if (dist > reach) why = $"target beyond the radar's range for it ({dist * Runner.MetersPerUnit / 1852f:F1} nm > {reach * Runner.MetersPerUnit / 1852f:F1} nm)";
        }
        catch (System.Exception e) { why = "check failed: " + e.Message; }
        if (why == null) { _whyNot.Remove(m); return; }
        if (_whyNot.TryGetValue(m, out string old) && old == why) return;
        if (_whyNot.Count > 300) _whyNot.Clear();
        _whyNot[m] = why;
        Plugin.Log.LogInfo($"No target beam: {DrawLog.Name(m)} from {DrawLog.Name(radar._baseObject)} radar {radar._systemName} " +
            $"(mode {(radar as SensorSystemRadar)?._mode}, type {(radar as SensorSystemRadar)?._type}) on {DrawLog.Name(target)}: {why}");
    }

    private static void TargetBeam(SensorSystem radar, ObjectBase target, bool force = false, bool held = false)
    {
        if (target == null || target.IsDestroyed || !Features.Ours(Feature.Beams) || Views.Unseen(radar?._baseObject)) return;
        // strict fair: no illuminator beam on a target a semi-active missile homes on (its receive cone stays; user 2026-12-17)
        if (Plugin.Strict && SarhTargets().Contains(target)) return;
        // the radar's unit kind and the weapon group it serves: gun-only radars = guns, on a submarine = ASW, else missiles (Cats.OnTarget)
        Cat tcat = Cats.OnTarget(radar, target);
        if (!Plugin.BeamsBy.On(tcat)) return;
        // an aircraft's guidance pod or command link (the Su-24M's APK-9 for the AS-13, the A-7E's AN/AWW-9 for the Walleye II,
        // AN/ARW-77 for the Bullpup) is a "radar" in the game's data and its radio-command link gives the target the radar warning, but
        // it lights nothing up: no beam on the target (the dashed link to the missile stays)
        if (IsCommandLink(radar)) return;
        // a radio-command radar "aims" at its own missile: that beam is the weapon link's (WeaponLinks)
        if (target is WeaponBase guided && guided._taskforce == radar._baseObject?._taskforce) return;
        if (radar._baseObject != null && Runner.HiddenUnit(radar._baseObject)) return;
        // a target the radar cannot reach (an SS-N-12 / SS-N-19 target over the horizon: the radar commands the missile, not the target)
        // gets no beam - only targets within the game's own range for this radar (horizon, detection, jamming)
        if (radar is SensorSystemRadar r)
        {
            float reach = float.MaxValue;
            try { reach = r.GetRange(target, default).Distance; } catch (System.Exception e) { Plugin.LogOnce("fcr-range", e); }
            if ((target.transform.position - radar.SensorPosition).magnitude > reach) return;
        }
        // a datalink radar (ExtendedGuidance's own list; without it the Aegis-type array): no beam on targets, only its datalink line
        if (Truth.DatalinkOnly(radar) ?? HideTargetBeam(radar)) return;   // a truth provider's answer, else EG's / the Aegis rule
        // a single-target dish: only once the game's own dish faces the target (DishOffTarget) - not for ExtendedGuidance's own
        // illuminator or a held beam (force)
        if (!force && DishOffTarget(radar, target, out _)) return;
        if (!Illuminated.Add((radar, target))) return;
        if (!held) HoldBeam(radar, target);
        Vector3 tpos = target.transform.position;
        float endR = BeamEnd(radar, target, radar.SensorPosition, ref tpos);
        // (fair mode too: the beam ends on the target's real position even with no track on it - the target stays hidden)
        if (!LinkEnd(target, ref tpos)) return;
        var previous = LookSettings.At(tcat);
        try
        {
            float beamR = BeamStart(radar, tpos, out Vector3 beamStart, out Vector3 cut);
            // a guidance pod (the Walleye II's AN/AWW-9): from the pod on its pylon, not the dummy mount at the aircraft's centre
            if (Modules.TryPod(radar, out Vector3 podAt)) beamStart = podAt;
            if (DrawLog.On) DrawLog.Tag($"{DrawLog.Name(radar._baseObject)} radar {radar._systemName} beam on {DrawLog.Name(target)}", "Sensor beams");
            Color bc = RadarColor;
            float bo = LookSettings.ConeOpacity.Now;
            if (!Truth.Filter(SensorViewShapeKind.RadarBeam, radar._baseObject, null, target, radar, ref bc, ref bo)) return;
            Link(beamStart, beamR, false, tpos, endR, true, bc, bo, cut);
        }
        finally { LookSettings.Restore(previous); }
    }

    /// <summary>
    /// Where a radar's beam toward a point starts: a fixed array's face that looks that way (Arrays - the beam's base lies flat on the
    /// face), else SensorBeam (dish / module / aircraft radar point) with its usual cut.
    /// </summary>
    private static float BeamStart(SensorSystem radar, Vector3 toward, out Vector3 start, out Vector3 cut)
    {
        if (!BeamOverride(radar, out _, out _) && Arrays.FaceToward(radar, toward, out start, out float faceR, out Vector3 normal))
        {
            start += DrawnOff(radar._baseObject);
            cut = LookSettings.ObliqueCones.Now ? normal : Vector3.zero;
            return faceR * 0.8f;
        }
        cut = BeamCut(radar);
        return SensorBeam(radar, out start);
    }

    /// <summary>
    /// Where a datalink / command line to a missile leaves its guiding unit: the middle of the guidance sensor. From the unit's own
    /// data, no list of ships: a guidance pod (Modules.TryPod); for a datalink missile handed to a dish on a ship that also has a guiding
    /// array, the array (SPY-1 sends the datalink, the SPG-62 only lights the target: its beam is drawn from the dish as always); an
    /// array's face toward the missile; an aircraft's antenna; a dish or mount with a model of its own (Cross Sword, Top Dome, the
    /// Slava's Front Door). A radar that is only a point in the data (Kiev's Front Door, Mount=Dummy): the middle of the unit's model.
    /// </summary>
    private static Vector3 GuidanceStart(SensorSystem radar, WeaponBase wb, bool datalink)
    {
        if (Modules.TryPod(radar, out Vector3 pod)) return pod;
        ObjectBase unit = radar._baseObject;
        SensorSystem s = radar;
        if (datalink && !unit.IsAirUnit && !Arrays.IsArray(radar)) s = ArrayOf(unit) ?? radar;
        Vector3 shift = DrawnOff(unit);
        if (!BeamOverride(s, out _, out _) && Arrays.FaceToward(s, wb.transform.position, out Vector3 face, out _, out _)) return face + shift;
        if (unit.IsAirUnit || BeamOverride(s, out _, out _) || HasOwnModel(s, unit))
        {
            SensorBeam(s, out Vector3 at);   // (with the shift)
            return at;
        }
        return Models.CenterOf(unit) + shift;
    }

    private static readonly Dictionary<SensorSystem, bool> _ownModel = new Dictionary<SensorSystem, bool>();

    /// <summary>The sensor has a part of its own on the unit's model: its dish object, or a mount that is not the game's empty Dummy.</summary>
    private static bool HasOwnModel(SensorSystem s, ObjectBase unit)
    {
        if (_ownModel.TryGetValue(s, out bool own)) return own;
        GameObject dish = s._sensorObject, mount = s._mountObject;
        own = dish != null && dish.GetComponentInChildren<MeshRenderer>(true) != null
              || mount != null && mount.transform != unit.transform && mount.GetComponentInChildren<MeshRenderer>(true) != null;
        _ownModel[s] = own;
        return own;
    }

    /// <summary>
    /// CIWS radar beams (ships and shore only, not aircraft guns) on the target the mount is shooting at (WeaponSystemCIWS._currentClosestTarget while
    /// _isFiring, held 2 s across burst pauses; a mount that is not firing keeps a closest target too, so that alone is not enough). The game puts a CIWS target in no radar channel, so the normal beam
    /// rule (channels + radar warning) never shows it; the game's own fire-control lookup decides where the beam comes from
    /// (FireControl.Classify / ResolveBestDirector): a working associated radar (AK-630 + Bass Tilt, AK-230 + Drum Tilt: the game
    /// slews its dish onto the target) - from that radar's dish; associated radars but none working (local control, Manual) - no
    /// beam; no associated radar (Phalanx, Goalkeeper: radar in the mount) - from the top of the mount. Drawn even on a weapon of
    /// its own side (friendly-fire tests). The target gets no radar warning from this in the game (no CIWS link in its RWR code).
    /// </summary>
    private static void CiwsBeams(ObjectBase owner)
    {
        if (Runner.HiddenUnit(owner)) return;
        LookSettings.At(Cats.Mount(owner, Role.Gun));   // the guns section's beam look
        // no beam for aircraft / helicopter guns: the game ties no radar to them (no associated sensors, no radar warning on the
        // target), and many gun-armed aircraft have no radar at all (AV-8A, MiG-17, AH-1, Ka-29 ...)
        if (owner.IsAirUnit) return;
        foreach (WeaponSystemCIWS ws in owner._obp._ciwsWeapons)
        {
            if (ws == null || ws.Inoperable.Value || ws._vwp == null) continue;
            // only a mount that is shooting (every mount keeps a closest target, also out of arc or idle); after its last round the
            // beam stays on that target across the gun's own pauses (HoldFor: its ranging-burst interval or barrel cooldown, game
            // seconds) or CiwsBeamHoldReal real seconds, whichever is longer - the game clears _currentClosestTarget in the pauses
            ObjectBase target = ws._currentClosestTarget;
            double now = GameTime.missionElapsedTime;
            float real = Time.unscaledTime;
            bool firing = (ws._isFiring || (ws._ciws != null && ws._ciws._isFiring)) && target != null && !target.IsDestroyed;
            if (firing) _ciwsFiredAt[ws] = (now, real, target);
            else
            {
                if (!_ciwsFiredAt.TryGetValue(ws, out var last)) continue;
                bool held = now >= last.time && (now - last.time <= HoldFor(ws) || real - last.real <= CiwsBeamHoldReal);
                if (!held || last.target == null || last.target.IsDestroyed) { _ciwsFiredAt.Remove(ws); continue; }
                target = last.target;
            }
            // to-do 91 (user 2026-11-09: a mount on the other side of the ship lit the target): only a mount that can bear on the
            // target - the game's own horizontal arc check (WeaponSystemCIWS.targetIsInFiringArc, firing arcs from weapons.ini)
            if (!InCiwsArc(ws, target)) continue;
            List<SensorSystem> sensors = ws._vwp._associatedSensors;
            SensorSystem director = FireControl.ResolveBestDirector(sensors, requireContacts: true);
            Vector3 start;
            float r;
            if (director is SensorSystemRadar)   // (to-do 144: a tank's optical or laser sight is no radar)
            {
                if (!Illuminated.Add((director, target))) continue;
                r = SensorBeam(director, out start);
            }
            else if (director != null || owner is LandUnit || FireControl.HasAuthoredDirector(sensors)) continue;   // a land gun without a radar director has no radar (T-72A, T-55M); its radar is out: local control, nothing lit
            else if (!CiwsDome(ws, out start, out r)) continue;
            Vector3 tpos = target.transform.position;
            float endR = LandPoint(target, ws._currentTargetPoint, out Vector3 gunAt, out float gunR) ? gunR : CaptureRadius(target);
            if (gunR > 0f) tpos = gunAt;
            if (!LinkEnd(target, ref tpos)) continue;
            if (DrawLog.On) DrawLog.Tag($"{DrawLog.Name(owner)} CIWS {ws._sectionName} radar beam on {DrawLog.Name(target)}", "Sensor beams");
            Color cc = RadarColor;
            float co = LookSettings.ConeOpacity.Now;
            if (!Truth.Filter(SensorViewShapeKind.CiwsBeam, owner, null, target, director, ref cc, ref co)) continue;
            Link(start, r, false, tpos, endR, true, cc, co);
        }
    }

    /// <summary>
    /// How long a CIWS beam outlives its last round, in game seconds: the gun's own pauses from weapons.ini - the gap between
    /// ranging bursts (RangingBurstInterval, AK-630 2 s) and the barrel cooldown after a full volley (VolleyCooldown, AK-630 5 s,
    /// MK15 3 s) - plus a margin; at least 2 s.
    /// </summary>
    private static double HoldFor(WeaponSystemCIWS ws)
    {
        float hold = 2f;
        if (ws._rangingBurstRounds > 0) hold = Mathf.Max(hold, ws._rangingBurstInterval + 0.5f);
        if (ws._volleyCooldown > 0f) hold = Mathf.Max(hold, ws._volleyCooldown + 1f);
        return hold;
    }

    private static bool InCiwsArc(WeaponSystemCIWS ws, ObjectBase target)
    {
        try { return ws.targetIsInFiringArc(target.transform.position); }
        catch (System.Exception e) { Plugin.LogOnce("ciws-arc", e); return true; }
    }

    private const float CiwsBeamHoldReal = 1.0f;
    private static readonly Dictionary<WeaponSystemCIWS, (double time, float real, ObjectBase target)> _ciwsFiredAt =
        new Dictionary<WeaponSystemCIWS, (double, float, ObjectBase)>();

    internal static void ForgetCiws() { _ciwsFiredAt.Clear(); _armEmitter.Clear(); }

    /// <summary>The radar dome of a CIWS with its radar in the mount: the top of the mount's model (the dome sits above the gun).</summary>
    private static bool CiwsDome(WeaponSystemCIWS ws, out Vector3 start, out float r)
    {
        start = default;
        r = 0f;
        GameObject mount = ws._vwp._mountObject;
        if (mount == null) return false;
        if (RendererBounds(mount.transform, ws._baseObject, out Bounds b))
        {
            start = b.center + Vector3.up * (b.extents.y * 0.6f);
            r = Mathf.Clamp(0.35f * Mathf.Max(b.extents.x, b.extents.z), 0.4f / Runner.MetersPerUnit, 1.2f / Runner.MetersPerUnit);
        }
        else
        {
            start = mount.transform.position;
            r = 0.6f / Runner.MetersPerUnit;
        }
        return true;
    }

    private static readonly Dictionary<SensorSystem, bool> _tracksMissiles = new Dictionary<SensorSystem, bool>();
    private static int _tracksVersion = -1;

    /// <summary>The radar has the exception TrackViaMissile (by its sensors.ini name), cached until the exceptions change.</summary>
    private static bool TracksItsMissiles(SensorSystemRadar radar)
    {
        if (_tracksVersion != Exceptions.Version || _tracksMissiles.Count > 500)
        {
            _tracksMissiles.Clear();
            _tracksVersion = Exceptions.Version;
        }
        if (!_tracksMissiles.TryGetValue(radar, out bool on))
        {
            on = Exceptions.Flag("Radar", radar._systemName, "TrackViaMissile");
            _tracksMissiles[radar] = on;
        }
        return on;
    }

    private static void Lists(List<SensorSystemRadar> radars, Contact c, Camera cam, float wppScale, bool targeting)
    {
        foreach (SensorSystemRadar radar in radars)
        {
            if (radar == null || !radar.CanProduceContacts || radar.Sensor == null) continue;
            Vector3 sp = radar.SensorPosition;
            // beams on the targets the game warns about this radar - any radar type (a fire-control dish, a phased array guiding
            // missiles, a gun's fire control while it fires), every target it holds a channel on (_associatedTargets: up to
            // TargetChannels, e.g. 3 on Top Dome)
            if (radar._isGuiding)
            {
                _beamTargets.Clear();
                foreach (ObjectBase o in radar._associatedTargets) if (o != null && !_beamTargets.Contains(o)) _beamTargets.Add(o);
                foreach (ObjectBase target in _beamTargets)
                    Light(radar, target);
            }
            if (targeting) continue;
            // despite its name MaxRangeInMeters is in world units (the game stores km * 0.0148809375)
            float rangeUnits = radar.Sensor.MaxRangeInMeters;
            float sensorHeight = sp.y * Runner.MetersPerUnit;
            float surfaceRange = Mathf.Min(rangeUnits, Runner.HorizonMeters(sensorHeight, 10f, 4.12f) / Runner.MetersPerUnit);
            float airRange = Mathf.Min(rangeUnits, Runner.HorizonMeters(sensorHeight, Plugin.AirRingAltitudeMeters.Value, 4.12f) / Runner.MetersPerUnit);
            bool seesAir = radar.CanSeeAirTargets;
            bool seesSurface = radar._radar?._rp == null || radar._radar._rp._role != RadarParameters.Role.Air;
            float effective = seesAir && !seesSurface ? airRange : surfaceRange;
            Vector3 centre = new Vector3(sp.x, 0f, sp.z);
            if (Views.Now == null && Plugin.ShowRadarRings.Value && RingsWanted(c) && Features.Ours(Feature.RadarRings))
            {
                string name = string.IsNullOrEmpty(radar._systemName) ? S.NoteRadar.T : radar._systemName;
                int row = NextRow(c.Obj);
                if (seesSurface && Plugin.RingsSurface.Value) SensorRing(c.Obj, name, S.NoteSurf.T, centre, surfaceRange, false, row++);
                if (seesAir && Plugin.RingsAir.Value) SensorRing(c.Obj, name, S.NoteAir.T, centre, airRange, true, row++);
            }
            if (RangeRingsOn && NewRing(effective)) Ring(centre, effective, RadarColor, 0.18f);

        }
    }

    // ---- sonar layer --------------------------------------------------------------------------------------

    internal static (Vector3 pos, string text)? LayerLabel;

    /// <summary>
    /// The thermocline under the selected unit, as the game works it out for its sonar (Environment.getLayerHeight, the value its
    /// UI shows): a translucent grid at that depth around the unit, 8 grid cells across.
    /// </summary>
    private static void DrawLayer(Vector3 centre)
    {
        if (!Singleton<SeaPower.Environment>.InstanceExists()) return;
        DebugState.Drawn("layer");
        SeaPower.Environment env = Singleton<SeaPower.Environment>.Instance;
        if (env._layerDisabled) return;
        float y = env.getLayerHeight(Utils.worldPositionFromUnityToLongLat(centre, Globals._currentCenterTile));
        if (!(y < 0f) || _spacing <= 0f) return;
        DrawLayerCore(centre, y, _spacing);
    }

    /// <summary>The layer grid at height y round centre (split out 2026-11-10 for the menu's "?" picture).</summary>
    internal static void DrawLayerCore(Vector3 centre, float y, float _spacing)
    {
        GL.Begin(GL.LINES);
        Vector3 corner = Looks.LayerGrid(GlTris, centre, y, _spacing, SonarColor);
        GL.End();
        FlushTriangles();
        LayerLabel = (corner, S.NoteLayer.F(-y * 220.47266f));
    }

    // ---- bearing-only tracks -------------------------------------------------------------------------------

    internal static readonly List<(Vector3 pos, string text, Color col)> FanLabels = new List<(Vector3, string, Color)>();

    /// <summary>The game's bearing fan for a bearing-only track: a wedge on the sea from the sensor, along the bearing, as wide as its error.</summary>
    private static void DrawFans()
    {
        GL.Begin(GL.LINES);
        foreach (Runner.Fan f in Runner.Fans)
        {
            float half = f.WidthDeg * 0.5f * Mathf.Deg2Rad, mid = f.HeadingDeg * Mathf.Deg2Rad;
            Vector3 Dir(float a) => new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            if (DrawLog.On)
            {
                DrawLog.Tag("bearing-only track: " + f.Label, "Bearing fans");
                DrawLog.Shape("bearing fan", f.Origin, f.Origin + Dir(mid) * f.Range, f.Range * Mathf.Sin(half));
            }
            Looks.BearingFan(GlTris, f.Origin, f.HeadingDeg, f.WidthDeg, f.Range, f.Color);
            DebugState.Drawn("fan");
            if (!string.IsNullOrEmpty(f.Label)) FanLabels.Add((f.Origin + Dir(mid) * (f.Range * 0.35f), f.Label, f.Color));
        }
        GL.End();
        FlushTriangles();
    }

    // ---- wakes ----------------------------------------------------------------------------------------------

    /// <summary>The wake bubbles of each ship a wake-homing torpedo is running at, a dot each, in the ship's colour (as the game's map has them).</summary>
    private static void DrawWakes(List<Contact> contacts, Camera cam)
    {
        Transform t = cam.transform;
        float wppScale = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight), px = Mathf.Max(1f, Screen.height / 1080f);
        foreach (var kv in Runner.Wakes)
        {
            if (kv.Key == null || kv.Value.Count == 0) continue;
            Color col = kv.Key._taskforce == Globals._playerTaskforce ? Style.Own : Style.Unknown;
            foreach (Contact c in contacts) if (c.Obj == kv.Key) { col = c.Color; break; }
            DebugState.Drawn("wake");
            Looks.Wake(GlTris, kv.Value, col, t.position, t.forward, t.right, t.up, wppScale, px, _horizonUnits);
        }
        FlushTriangles();
    }

    // ---- translucent fills (flushed after the lines of the same pass) -----------------------------------------

    private struct Triangle
    {
        internal Vector3 A, B, C;
        internal Color CA, CB, CC;
        internal bool Shell;   // a glow shell (soft beams): not counted by the fill layer cap
    }

    private static readonly List<Triangle> _tris = new List<Triangle>();

    private static Color Alpha(Color c, float a)
    {
        return new Color(c.r, c.g, c.b, a);
    }

    private static void Tri(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc)
    {
        if (_shell) { ca.a *= ShellFade(a); cb.a *= ShellFade(b); cc.a *= ShellFade(c); }   // glow shells: outlines melt away
        _tris.Add(new Triangle { A = a, B = b, C = c, CA = ca, CB = cb, CC = cc, Shell = _shell });
        TriCount++;
    }

    private static void FlushTriangles()
    {
        if (_tris.Count == 0) return;
        GL.Begin(GL.TRIANGLES);
        foreach (Triangle t in _tris)
        {
            GL.Color(t.CA); GL.Vertex(t.A);
            GL.Color(t.CB); GL.Vertex(t.B);
            GL.Color(t.CC); GL.Vertex(t.C);
        }
        GL.End();
        _tris.Clear();
    }

    // ---- the beam pass's fills: one mesh, overlap capped by the stencil buffer (to-do 131, lag with many beams) ----------------

    private static Mesh _fillMesh;
    private static readonly List<Vector3> _fillV = new List<Vector3>();
    private static readonly List<Color> _fillC = new List<Color>();
    private static readonly List<int> _fillI = new List<int>();
    private static Material _capMat, _stencilClearMat;
    private static bool _capTried;
    private static int _stencilFrame = -1;
    private static Camera _stencilCam;
    private const int StencilBits = 7;   // the low three bits of the stencil buffer: up to 7 layers counted
    private static bool _shareOverlappingGlow;
    private static readonly List<(Looks.GlowFootprint footprint, Color color, int shells, int capStyle)> _visibleGlows = new();

    /// <summary>
    /// Batch the main view's fills into meshes. With the cap enabled, draw the halos in the line pass before drawing
    /// solid fills with the stencil counter. With the cap disabled, retain each cone's halo/solid submission order.
    /// </summary>
    private static void FlushFills(int cap)
    {
        _shareOverlappingGlow = false;
        try
        {
            if (_tris.Count == 0) return;
            Runner.LinePass();
            bool capped = cap > 0 && CapMaterials();
            if (!capped) { DrawFillMesh(false, true); return; }
            DrawFillMesh(true, false);   // the line pass has no stencil cap
            if (_stencilFrame != Time.frameCount || _stencilCam != _drawCam)   // (per camera: the top view window has its own target)
            {
                _stencilFrame = Time.frameCount;
                _stencilCam = _drawCam;
                GL.PushMatrix();
                GL.LoadOrtho();
                try
                {
                    if (_stencilClearMat.SetPass(0))
                    {
                        GL.Begin(GL.QUADS);
                        GL.Vertex3(0f, 0f, 0f); GL.Vertex3(0f, 1f, 0f); GL.Vertex3(1f, 1f, 0f); GL.Vertex3(1f, 0f, 0f);
                        GL.End();
                    }
                }
                finally { GL.PopMatrix(); }
            }
            _capMat.SetInt("_Stencil", cap);
            if (_capMat.SetPass(0)) DrawFillMesh(false, false);
            else { Runner.LinePass(); DrawFillMesh(false, false); }
        }
        catch (System.Exception e) { Plugin.LogOnce("fills", e); }
        finally { _tris.Clear(); _visibleGlows.Clear(); Runner.LinePass(); }
    }

    /// <summary>The triangles of one kind (shells, or the solid fills; all = both) as one mesh with the pass that is set.</summary>
    private static void DrawFillMesh(bool shells, bool all)
    {
        _fillV.Clear(); _fillC.Clear(); _fillI.Clear();
        // (the same colour floats GL.Color passes: the game's player stores them as given, and the project is Gamma space)
        foreach (Triangle t in _tris)
        {
            if (!all && t.Shell != shells) continue;
            int n = _fillV.Count;
            _fillV.Add(t.A); _fillV.Add(t.B); _fillV.Add(t.C);
            _fillC.Add(t.CA); _fillC.Add(t.CB); _fillC.Add(t.CC);
            _fillI.Add(n); _fillI.Add(n + 1); _fillI.Add(n + 2);
        }
        if (_fillV.Count == 0) return;
        if (_fillMesh == null)
        {
            _fillMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _fillMesh.MarkDynamic();
        }
        _fillMesh.Clear();
        _fillMesh.SetVertices(_fillV);
        _fillMesh.SetColors(_fillC);
        _fillMesh.SetTriangles(_fillI, 0, false);
        _fillMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e7f);
        Graphics.DrawMeshNow(_fillMesh, Matrix4x4.identity);
    }

    /// <summary>The stencil materials, on UI/Default (always in a build, and it has stencil and colour-mask properties): one that only
    /// zeroes the counting bits, one that draws while fewer than the cap are counted and counts. False when the shader is missing.</summary>
    private static bool CapMaterials()
    {
        if (_capMat != null && _stencilClearMat != null) return true;
        if (_capTried) return false;
        _capTried = true;
        Shader ui = Shader.Find("UI/Default");
        if (ui == null) { Plugin.Log.LogWarning("Shader UI/Default not found: overlapping fills are not capped (FillLayerCap)."); return false; }
        Material Make()
        {
            var m = new Material(ui) { hideFlags = HideFlags.HideAndDontSave };
            m.SetVector("_TextureSampleAdd", Vector4.zero);
            m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            m.SetInt("_StencilReadMask", StencilBits);
            m.SetInt("_StencilWriteMask", StencilBits);
            return m;
        }
        _stencilClearMat = Make();
        _stencilClearMat.SetInt("_Stencil", 0);
        _stencilClearMat.SetInt("_StencilComp", (int)UnityEngine.Rendering.CompareFunction.Always);
        _stencilClearMat.SetInt("_StencilOp", (int)UnityEngine.Rendering.StencilOp.Replace);
        _stencilClearMat.SetInt("_ColorMask", 0);
        _capMat = Make();
        // drawn where cap > counted (stencil & 7), and counted one up
        _capMat.SetInt("_StencilComp", (int)UnityEngine.Rendering.CompareFunction.Greater);
        _capMat.SetInt("_StencilOp", (int)UnityEngine.Rendering.StencilOp.IncrementSaturate);
        _capMat.SetInt("_ColorMask", 15);
        return true;
    }

    private static Color ReceiveColor => Style.Receive;
    private static Color DatalinkColor => Style.Datalink;

    /// <summary>Radio command from a ship / land unit: also the guiding radar's beam onto its missile (as before 2026-12-16). Off: only the
    /// dashed RadioCommand line (user 2026-12-16: internal switch, no menu row / config entry).</summary>
    private const bool RadioCommandBeam = false;

    /// <summary>
    /// What links a weapon to the rest of the world:
    ///  - guiding radar beam (green): on the target for semi-active homing and datalink missiles, on the missile for radio-command ones;
    ///  - SARH receive link (red, dashed): target to missile once the seeker is active;
    ///  - datalink / radio-command link (dashed) or wire (solid) from the missile tail to the guiding radar (or the launcher);
    ///  - the weapon's own seeker cone: green for radar seekers, amber for infra-red / TV / laser, blue for sonar.
    /// </summary>
    private static void WeaponLinks(WeaponBase wb, Camera cam, float wppScale)
    {
        AmmunitionParameters ap = wb._ap;
        if (ap == null) return;
        LookSettings.At(Cats.Of(wb));   // this weapon's section: its cone / beam look (LookSettings), also for its guiding radar's beam
        var mcc = ap._midCourseCorrection;
        SeekerBase seeker = wb._seeker;
        SensorSystemRadar radar = wb._guidingRadarSystem;
        ObjectBase target = wb.CurrentIntendedTargetObject;
        if (target != null && target.IsDestroyed) target = null;
        bool lost = wb.ConnectionLost.Value;
        // a munition whose seeker (or launch) failed, or that a CIWS has wrecked (label WRECKED), draws no seeker frustum: it is not
        // seeking anything
        bool failed = wb._seekerMalfunction.Value || wb._launchMalfunction.Value || wb._isCiwsWreck;
        // [Display] SeekerTrackingCones off: no cone from a seeker onto what it is on (tracking, receive and home-on-jam cones)
        // (Seeker cones, and the seeker type's own switch per phase: Seekers)
        Seekers.Type kind = Seekers.Of(seeker);
        bool tracking = Seekers.Shows(kind, true), searching = Seekers.Shows(kind, false);
        // ExtendedGuidance has no live track (coasting / memory / reacquiring - notched, in clutter, jammed ...): its seeker hears
        // nothing from the target, so no cone onto the target - its search cone shows where it is looking (user 2026-11-03: "radar
        // being able to keep track of aircraft and seeker receive cone just fades doesn't seem right")
        bool egLost = seeker != null && seeker.isActive() && Truth.NotTracking(wb);   // a truth provider's answer, else EG's state
        bool spoofed = Runner.IsSpoofed(wb);
        // features a module may have taken over (Features): the seeker cones, and the link lines / command beams
        bool cones = Features.Ours(Feature.SeekerCones), links = Features.Ours(Feature.Links);
        bool sarh = seeker != null && seeker._guidanceType == AmmunitionParameters.GuidanceType.SemiActiveRadarHoming;
        Vector3 pos = wb.transform.position;
        Vector3 nose = Models.NoseOf(wb);
        Vector3 tail = Models.CenterOf(wb);
        // where the seeker cones start (a little behind the tip) and the plane they are cut flat by (square to the weapon's heading)
        Vector3 seekerPt = Radome.SeekerStart(wb, LookSettings.SeekerFramePosition.Now, out float shapeR);
        // another side's weapon on a precise fix is drawn at the map's spot and height: its cones start there too, never at its real nose
        // (user 2026-12-22; without a precise fix it has no cones at all, Scene.Draw)
        seekerPt += DrawnOff(wb);
        // the cone starts as wide as the model's section there (inside the model); no shape: the weapon's whole width, as before
        float seekerR = shapeR > 0f && shapeR < float.PositiveInfinity ? shapeR : MunitionEndRadius(Models.WidthOf(wb), ap);
        Vector3 cutN = LookSettings.ObliqueCones.Now ? wb.transform.forward : Vector3.zero;
        // home on jam: its own radar lock gone, the seeker steers at a jammer's noise - no illuminator, no receive cone, a jamming-coloured
        // search cone instead (HomeOnJam)
        bool hoj = HomeOnJam.Active(wb, out ObjectBase jammer);
        // an anti-ship missile still in its search phase (before the terminal run) shows its search basket whatever its seeker holds -
        // also when its passive back-up (SecondaryPassiveRadarGuidanceType Full: SS-N-12 / SS-N-19 ...) has locked an emitter, which
        // used to draw a home-on-emitter cone mid-search (user 2026-11-01: "it proceeds to home on emitter rather [than] search")
        if (hoj && wb is Missile hm && !IsAirShot(hm) && wb._flightStage != WeaponBase.FlightStage.TerminalApproach) { hoj = false; jammer = null; }

        // the guiding radar's beams - fair mode too, also from a ship or aircraft your side holds no track on (radars can be seen working)
        // (while the game hides unidentified units in 3D: none from a unit your side has not identified)
        bool radarOn = radar != null && radar._baseObject != null && !radar._baseObject.IsDestroyed && radar.IsOn.Value && !Runner.HiddenUnit(radar._baseObject) && !Views.Unseen(radar._baseObject);
        if (DrawLog.On && radar != null && target != null && wb is Missile pm) BeamWhyNot(pm, radar, target, radarOn, lost);
        if (radarOn && !lost)
        {
            // Each piece below is its own check on the game's state, not a branch by guidance type, so any seeker + mid-course combination
            // draws everything that applies to it, when it applies.
            // (a) the radar's beam on the target: exactly when the game's radar warning would go off for this target (RadarWarns) - from
            // the guiding radar, or from a tracking radar of it that holds the target; drawn here too so it shows in fair mode from radars
            // of units the view does not draw (de-duplicated with Lists by Illuminated)
            if (target != null)
            {
                Light(radar, target);
                foreach (SensorSystem ts in radar._targetTrackingSystems)
                    if (ts != null && (ts.IsOn.Value || radar._wasSetOn)) Light(ts, target);
            }
            // ExtendedGuidance: the dish it has given this missile lights the target from the moment it is reserved, not only once
            // the game's dish has swung round
            if (wb is Missile egm)
            {
                SensorSystemRadar illum = Truth.Illuminator(egm, out ObjectBase lit);   // a truth provider's, else ExtendedGuidance's
                if (illum != null && illum.IsOn.Value && (lit ?? target) != null && !PastTarget(egm, lit ?? target)) TargetBeam(illum, lit ?? target, force: true);
            }
            // (b) radio command: the radar steers the missile and has to see it - a beam on the missile; only the missile the game steers
            // from the launcher (the group leader, also one promoted after the first died); not SensorSystem._targetObject - every missile
            // of a salvo sets it at launch, so it ends up on the last one fired, a wingman (from an aircraft - a Walleye II - the link is
            // drawn as a datalink line below, as the real datalink pod)
            // (user 2026-12-16: the dashed RadioCommand line shows this link; the beam only with RadioCommandBeam = true - code only, no setting)
            if (links && mcc != null && mcc.RequiresMissileTracking && (!mcc.IsRadioCommand || RadioCommandBeam) && FromLinkUnit(wb) && GuidedFromLauncher(wb) && !radar._baseObject.IsAirUnit && Truth.DatalinkOnly(radar) != true) Beam(radar, wb, RadarColor);
            // (a datalink missile draws no radar-to-target line, from ships too since 2026-10-26 - only the dashed line to the missile below)
            // exception TrackViaMissile (SensorViewExceptions.ini, e.g. every Top Dome): the guiding radar also tracks this missile while it
            // holds one of the radar's weapon channels - shown as the dashed RadioCommand line below (to-do 129, user 2026-12-20: "solid
            // beam" -> the green dashed command line); the solid beam only with RadioCommandBeam = true
            if (RadioCommandBeam && links && TracksItsMissiles(radar) && !(mcc != null && mcc.RequiresMissileTracking) && radar._associatedWeapons.Contains(wb) && FromLinkUnit(wb))
                Beam(radar, wb, RadarColor);
        }

        // (only cones from here on, besides lines: cut at the sea by the kind of seeker. The guiding radar's beam above goes by its own colour.)
        _coneSea = kind == Seekers.Type.Sonar || kind == Seekers.Type.Wake ? -1 : 1;
        // A later salvo missile can have a seeker lock without its own intended target. Use that lock for its return cone.
        if (cones && sarh && !egLost && tracking && !hoj && !lost && !failed && seeker.isActive())
        {
            ObjectBase received = target != null ? target : seeker._lockedOnTarget;
            if (received != null && !received.IsDestroyed)
            {
                Vector3 tp = received.transform.position;
                float tr = CaptureRadius(received);
                if (LandAim(wb, received, out Vector3 aimAt, out float aimR)) { tp = aimAt; tr = aimR; }
                if (DrawLog.On) DrawLog.Tag($"weapon {DrawLog.Name(wb)} semi-active receive cone from {DrawLog.Name(received)}", "Tracking cones + Sensor beams");
                if (LinkEnd(received, ref tp) && InSeekerView(wb, nose, tp))
                {
                    Color rc = Seekers.ColourOf(kind, true, ReceiveColor);
                    float ro = Seekers.OpacityOf(kind, true);
                    if (Truth.Filter(SensorViewShapeKind.ReceiveCone, wb, wb, received, null, ref rc, ref ro))
                        SeekerLink(tp, DiveCapture(wb, nose, tp, tr), seekerPt, seekerR, false, rc, ro, cutN, captureFrom: true);
                }
            }
        }

        // radio command (user 2026-12-16, to-do 126): a dashed line in the RadioCommand colour from every guiding unit - ship, land unit or
        // aircraft - to its missile, like the datalink line (a ship's radar beam on the missile, when the game makes the radar track it, stays)
        bool command = mcc != null && mcc.IsRadioCommand && radar != null && radar._baseObject != null;
        // radio command from a system an addon calls datalink-only (e.g. the Satellite addon's stand-ins far above the sea): a datalink
        // line from it, no beam
        bool satCommand = mcc != null && mcc.IsRadioCommand && radar != null && Truth.DatalinkOnly(radar) == true;
        // TrackViaMissile (to-do 129): the radar tracks this missile through one of its weapon channels and steers it - the same green
        // dashed command line, one per channel missile (not only the group leader), in place of a datalink line; none while the radar
        // is off or the link is cut (as the beam it replaces)
        bool tvm = radarOn && !lost && TracksItsMissiles(radar) && !(mcc != null && mcc.RequiresMissileTracking) && radar._associatedWeapons.Contains(wb)
                   && Truth.DatalinkOnly(radar) != true;
        bool wired = mcc != null && mcc.IsWireGuided && !tvm;
        if (links && (tvm || mcc != null && (mcc.IsDatalink || mcc.IsWireGuided || command || satCommand)))
        {
            Vector3 end;
            ObjectBase guide = radar != null ? radar._baseObject : wb._launchPlatform;
            // where the link leaves the launcher (user 2026-12-22, to-do 127): the middle of the guidance sensor; a guiding unit without
            // a modelled one, or no radar at all: the middle of the unit
            if (radar != null && radar._baseObject != null) end = GuidanceStart(radar, wb, mcc != null && mcc.IsDatalink && !tvm);
            else if (wb._launchPlatform != null) end = wb._launchPlatform.transform.position;
            else end = tail;
            if (guide == null || !LinkShown(wb) || !FromLinkUnit(wb) || (!wired && !tvm && !GuidedFromLauncher(wb))) { }
            // link cut by the game (e.g. the target below the radar's horizon): no line; the label's NO LINK says why
            else if (lost) { }
            else if (wired)
            {
                Color wc = DatalinkColor;
                float wo = 0.8f;
                if (Truth.Filter(SensorViewShapeKind.Wire, wb, wb, guide, null, ref wc, ref wo)) Wire(wb, tail, cam, wppScale, wc, wo);
            }
            // a Bare missile (fair mode, not detected yet, at the unit you follow): no datalink line until your side detects it
            else if (Runner.Bare.Contains(wb)) { }
            else
            {
                bool green = tvm || mcc.IsRadioCommand && !satCommand;
                Color dc = green ? Style.RadioCommand : DatalinkColor;
                float dl = 0.8f;
                if (Truth.Filter(green ? SensorViewShapeKind.RadioCommand : SensorViewShapeKind.Datalink, wb, wb, guide, radar, ref dc, ref dl))
                    Dashed(end, tail, dc, dl, cam, wppScale, 2f, 1);   // datalink: twice as many, shorter dashes, fixed at the ship, flowing out to the missile
            }   // datalink: twice as many, shorter dashes, fixed at the ship, flowing out to the missile
        }

        // (no whole-course prediction for wake homers: it did not match how they really run)

        if (hoj)
        {
            // home on jam: a tracking frustum like any other seeker's, in the jamming colour - from the seeker head to the jammer it
            // steers at (the game's passive echo is the jammer's own position), until the whole jammer is inside, narrowing close in by
            // the seeker's field of view (also in fair mode: the real position), none once it is out of view
            if (cones && !failed && Seekers.Shows(Seekers.Type.HomeOnJam, true))
            {
                Vector3 jp = jammer.transform.position;
                float jr = BeamEnd(null, jammer, nose, ref jp);
                if (DrawLog.On) DrawLog.Tag($"weapon {DrawLog.Name(wb)} home-on-jam cone on {DrawLog.Name(jammer)}", "Tracking cones + Sensor beams");
                if (LinkEnd(jammer, ref jp) && InSeekerView(wb, nose, jp))
                {
                    Color jc = Seekers.ColourOf(Seekers.Type.HomeOnJam, true, Style.Jamming);
                    float jo = Seekers.OpacityOf(Seekers.Type.HomeOnJam, true);
                    if (Truth.Filter(SensorViewShapeKind.TrackingCone, wb, wb, jammer, null, ref jc, ref jo))
                        SeekerLink(seekerPt, seekerR, jp, DiveCapture(wb, nose, jp, jr), true, jc, jo, cutN);
                }
            }
        }
        else if (cones && seeker != null && !sarh && !failed && seeker.isActive() && seeker._guidanceType != AmmunitionParameters.GuidanceType.None
                 && Unknown.Known(seeker._guidanceType))   // to-do 76: no cone for a seeker type Sensor View does not know
        {
            ObjectBase locked = seeker._lockedOnTarget != null ? seeker._lockedOnTarget : target;
            Color col;
            switch (seeker._guidanceType)
            {
                case AmmunitionParameters.GuidanceType.ActiveRadarHoming:
                case AmmunitionParameters.GuidanceType.AntiRadiationHoming:
                    col = RadarColor; break;
                case AmmunitionParameters.GuidanceType.ActiveSonarHoming:
                case AmmunitionParameters.GuidanceType.PassiveSonarHoming:
                case AmmunitionParameters.GuidanceType.ActivePassiveSonarHoming:
                case AmmunitionParameters.GuidanceType.WakeHoming:
                    col = SonarColor; break;
                case AmmunitionParameters.GuidanceType.LaserHoming:
                    col = Style.Laser; break;
                default:
                    col = SeekerColor; break;
            }
            // what the seeker is on: the locked object, or for an anti-radiation seeker the radar it listens to
            ObjectBase lockTarget = seeker._lockedOnTarget;
            // homing on its strongest echo without a formal lock: that echo is its target
            if (lockTarget == null && wb.CurrentStrongestTargetEcho != null) lockTarget = wb.CurrentStrongestTargetEcho._objectBase;
            // an anti-ship missile: with its seeker on before the terminal run it searches the basket (SearchForTargetsTime, the group leader
            // from 60 % of seeker range) - the full search cone; in the terminal run it homes on what it has (lock, echo, current or
            // commanded target) - never the search cone
            bool shipShot = wb is Missile shipM && !IsAirShot(shipM);
            bool terminalRun = wb._flightStage == WeaponBase.FlightStage.TerminalApproach;
            if (lockTarget == null && shipShot && terminalRun) lockTarget = wb.CurrentTarget != null ? wb.CurrentTarget : wb.CurrentIntendedTargetObject;
            bool searchPhase = shipShot && !terminalRun;
            Vector3? source = null;
            float? sourceRadius = null;   // the cone's end on what the seeker is on: a part of it, not the whole unit (ARM, land targets)
            bool hiddenTarget = false;    // on a unit the game hides in 3D that your side does not track: no cone at all
            if (seeker is RadiationSeeker rs && ArmEmitter(wb, rs) is SensorSystem emitter)
            {
                // where the game steers it (RadiationSeeker.getTargetSensorSystemPosition: the emitter's AimPointPosition - its first
                // hit box, else its mount), half again as wide as that radar's dish or module (an airbase radar, not the whole base)
                Vector3 src = emitter.AimPointPosition;
                if (LinkEnd(emitter._baseObject, ref src))
                {
                    source = src;
                    sourceRadius = 1.5f * EmitterRadius(emitter);
                }
                else hiddenTarget = true;
            }
            // an anti-radiation seeker that has heard no radar yet (or not since a new target): nothing to draw (user 2026-11-09)
            else if (seeker is RadiationSeeker) hiddenTarget = true;
            else if (lockTarget != null)
            {
                Vector3 src = lockTarget.transform.position;
                float? srcR = null;
                // a land target: the point the game aims the munition at (its target point) and the part there, not the whole installation
                if (LandAim(wb, lockTarget, out Vector3 aimAt, out float aimR)) { src = aimAt; srcR = aimR; }
                if (LinkEnd(lockTarget, ref src)) { source = src; sourceRadius = srcR; }
                else hiddenTarget = true;
            }
            // ExtendedGuidance has no live track: nothing to draw a cone onto - its search cone instead (below)
            if (egLost) source = null;
            if (DrawLog.On)
                DrawLog.Tag($"weapon {DrawLog.Name(wb)} {seeker._guidanceType} seeker " + (searchPhase || !source.HasValue ? "SEARCH cone" : $"cone on {DrawLog.Name(lockTarget)}"),
                    searchPhase || !source.HasValue ? "Search cones + Sensor beams" : "Tracking cones + Sensor beams");
            if (seeker._guidanceType == AmmunitionParameters.GuidanceType.WakeHoming)
            {
                // its search / tracking cone switches too (user 2026-11-03: it followed only the beams switch)
                // (searching while it has no wake; the straight run before its next turn belongs to the wake it is on)
                bool onWake = lockTarget != null || seeker._wakeHomingTurnDelayed;
                if (onWake ? tracking : searching) WakeHomer(wb, seeker, onWake, cam, wppScale);
            }
            else if (hiddenTarget) { }
            // searching, with search cones switched off: nothing (not a tracking cone on the target - it has no lock yet)
            else if (searchPhase && !searching) { }
            else if (searchPhase && MapSeekerRange(wb) > 0f)
            {
                Vector3 look = source.HasValue ? source.Value - nose : wb.transform.forward;
                float side = Mathf.Clamp(wb._ap._seekerFOV * 0.5f, 0.5f, 85f);
                col = Seekers.ColourOf(kind, false, col);
                float so = Seekers.OpacityOf(kind, false);
                if (Truth.Filter(SensorViewShapeKind.SearchCone, wb, wb, lockTarget, null, ref col, ref so))
                {
                    if (!Slice(wb, seekerPt, seekerR, SeekerAxis(wb, seeker, look), side, col, so, cutN))
                        FovFrustum(seekerPt, seekerR, SeekerAxis(wb, seeker, look), side, MapSeekerRange(wb), col, so, cutN, SurfaceFan(wb, side), SkimNear(wb), SkimTop);
                    SweepBeam(wb, seekerPt, seekerR, side, MapSeekerRange(wb), col, cutN);
                }
            }
            // tracking cones switched off: nothing for a seeker that is on something
            else if (source.HasValue && !tracking) { }
            // what the seeker is on lies outside its widest field of view (it has gone past, or turned away): no tracking frustum
            else if (source.HasValue && !InSeekerView(wb, nose, source.Value)) { }
            else if (source.HasValue && seeker._guidanceType == AmmunitionParameters.GuidanceType.LaserHoming)
            {
                // The laser homes on the lit spot. Draw the return as a tube as wide as the seeker.
                Color rc = Seekers.ColourOf(kind, true, Style.Laser);
                float ro = Seekers.OpacityOf(kind, true);
                if (Truth.Filter(SensorViewShapeKind.ReceiveCone, wb, wb, lockTarget, null, ref rc, ref ro))
                    SeekerLink(seekerPt, seekerR, source.Value, seekerR, false, rc, ro, cutN);
            }
            else if (source.HasValue)
            {
                // active and passive seekers alike (radar, infra-red, TV, anti-radiation, sonar): from the seeker head to the target,
                // until all of the target is inside, narrowing close in by the seeker's field of view
                float capture = sourceRadius ?? (lockTarget != null ? CaptureRadius(lockTarget) : 0.04f);
                col = Seekers.ColourOf(kind, true, col);
                float to = Seekers.OpacityOf(kind, true);
                if (Truth.Filter(SensorViewShapeKind.TrackingCone, wb, wb, lockTarget, null, ref col, ref to))
                    SeekerLink(seekerPt, seekerR, source.Value, DiveCapture(wb, nose, source.Value, capture), true, col, to, cutN);
            }
            else if (searching && MapSeekerRange(wb) > 0f)
            {
                // switched on, nothing locked: the search basket (not for a semi-active seeker, user 2026-11-05) the game checks (field of view and seeker range around the look direction)
                Vector3 toIntended = wb.transform.forward;
                if (wb.CurrentIntendedTargetObject != null)
                {
                    // (strict fair: toward where the target's track is drawn, ahead when there is none)
                    Vector3 intended = wb.CurrentIntendedTargetObject.transform.position;
                    if (LinkEnd(wb.CurrentIntendedTargetObject, ref intended)) toIntended = intended - nose;
                }
                float half = Mathf.Clamp(wb._ap._seekerFOV * 0.5f, 0.5f, 85f);
                col = Seekers.ColourOf(kind, false, col);
                float so = Seekers.OpacityOf(kind, false);
                if (Truth.Filter(SensorViewShapeKind.SearchCone, wb, wb, wb.CurrentIntendedTargetObject, null, ref col, ref so))
                {
                    if (!Slice(wb, seekerPt, seekerR, SeekerAxis(wb, seeker, toIntended), half, col, so, cutN))
                        FovFrustum(seekerPt, seekerR, SeekerAxis(wb, seeker, toIntended), half, MapSeekerRange(wb), col, so, cutN, SurfaceFan(wb, half), SkimNear(wb), SkimTop);
                    SweepBeam(wb, seekerPt, seekerR, half, MapSeekerRange(wb), col, cutN);
                }
            }
        }

        // ExtendedGuidance: the target is in this seeker's Doppler notch (beaming it) - an orange dashed ring round the target, once a
        // frame however many seekers it notches (its label says Notching)
        if (Layers.On(SensorViewLayers.SeekerCones) && Truth.Notched(wb, out ObjectBase notched) && tracking && !failed && _notchRings.Add(notched)) NotchRing(notched, cam, wppScale);
    }

    private static readonly HashSet<ObjectBase> _notchRings = new HashSet<ObjectBase>();

    /// <summary>A dashed ring a fixed size on the screen round a target in a seeker's notch, facing the camera.</summary>
    private static void NotchRing(ObjectBase target, Camera cam, float wppScale)
    {
        Vector3 p = target.transform.position;
        if (!LinkEnd(target, ref p)) return;
        Transform ct = cam.transform;
        float depth = Vector3.Dot(p - ct.position, ct.forward);
        if (depth <= 0.01f) return;
        float h = Sz(Plugin.IconPixels.Value * 1.8f, wppScale * depth);
        Vector3 r = ct.right * h, u = ct.up * h;
        const int steps = 24;
        Vector3 prev = p + r;
        for (int i = 1; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            Vector3 next = p + r * Mathf.Cos(a) + u * Mathf.Sin(a);
            if (i % 2 == 0) Line(prev, next, Style.Alert, 0.9f, 0.9f);
            prev = next;
        }
    }

    /// <summary>
    /// Half the size of an emitter an anti-radiation seeker homes on: its dish, else its radar module (the same measure the beams start
    /// from, SensorBeam, without the beams' 20 % narrowing); an aircraft's radar or jammer at least ~2 m.
    /// </summary>
    private static readonly Dictionary<WeaponBase, SensorSystem> _armEmitter = new Dictionary<WeaponBase, SensorSystem>();

    /// <summary>
    /// The radar an anti-radiation seeker homes on. The game clears RadiationSeeker._targetSensorSystem at every scan and leaves it
    /// null while the radar is silent (the missile then flies to its last known point), which made the cone fall back to the whole
    /// ship / installation (user 2026-11-09, regression of notes 130): keep the last one while the seeker stays on the same unit.
    /// </summary>
    private static SensorSystem ArmEmitter(WeaponBase wb, RadiationSeeker rs)
    {
        SensorSystem now = rs._targetSensorSystem;
        if (now != null) { _armEmitter[wb] = now; return now; }
        if (_armEmitter.TryGetValue(wb, out SensorSystem last) && last != null && rs._lockedOnTarget != null && last._baseObject == rs._lockedOnTarget)
            return last;
        if (_armEmitter.Count > 200) _armEmitter.Clear();
        return null;
    }

    private static float EmitterRadius(SensorSystem s)
    {
        float r = SensorBeam(s, out _);
        return Mathf.Clamp(r / 0.8f, 0.03f, ModuleMaxRadius);   // (never more than a radar module: a base's radar is not a share of the base)
    }

    /// <summary>
    /// A munition at a land unit steers at the target point the game picked for it (WeaponBase._currentTargetPoint, in the unit's own
    /// axes: Utils.AssignLandUnitTargetPoint, the seeker's echo offset and Missile terminal approach all use it) - a control tower, hangar
    /// or SAM site of a base. at = that point; radius = half the size of the part there: the hit boxes of its systems, else their model,
    /// else about 10 m. False for a land unit with no target points (the whole unit, as for ships).
    /// </summary>
    private static bool LandAim(WeaponBase wb, ObjectBase target, out Vector3 at, out float radius)
    {
        at = default;
        radius = 0f;
        return LandPoint(target, wb._currentTargetPoint, out at, out radius);
    }

    /// <summary>A land unit's target point and the size of the part there. No point set by the game (bombs and short-range weapons can
    /// carry an empty one): it aims at the unit's origin - the whole unit when that is no bigger than a part, else a spot there.</summary>
    private static bool LandPoint(ObjectBase target, LandUnitParameters.TargetPoint tp, out Vector3 at, out float radius)
    {
        at = default;
        radius = 0f;
        if (!(target is LandUnit)) return false;
        float whole = CaptureRadius(target);
        if (DrawLog.On) LandPointsReport((LandUnit)target, whole);
        bool none = tp._associatedSystems == null && tp._position == Vector3.zero;
        if (none && whole <= TargetPointMaxRadius) return false;
        at = target.transform.TransformPoint(tp._position);
        radius = Mathf.Min(none ? TargetPointDefaultRadius : TargetPointRadius(tp), whole);
        return true;
    }

    /// <summary>
    /// Where a radar's beam on a target ends (pos) and how wide: the whole target, but on a land unit bigger than a part of a base the
    /// point its weapon is aimed at (one the radar guides), else the target point nearest the radar - never the whole installation.
    /// </summary>
    private static float BeamEnd(SensorSystem radar, ObjectBase target, Vector3 from, ref Vector3 pos)
    {
        float whole = CaptureRadius(target);
        if (!(target is LandUnit lu) || whole <= TargetPointMaxRadius) return whole;
        if (radar?._associatedWeapons != null)
            foreach (var w in radar._associatedWeapons)
                if (w is WeaponBase gw && gw != null && gw.CurrentIntendedTargetObject == target && LandAim(gw, target, out Vector3 ga, out float gr)) { pos = ga; return gr; }
        LandUnitParameters.TargetPoint best = default;
        float near = float.MaxValue;
        var points = lu.LandUnitParams?._targetPoints;
        if (points != null)
            foreach (LandUnitParameters.TargetPoint tp in points)
            {
                float d = (target.transform.TransformPoint(tp._position) - from).sqrMagnitude;
                if (d < near) { near = d; best = tp; }
            }
        if (!LandPoint(target, best, out Vector3 at, out float r)) return whole;
        pos = at;
        return r;
    }

    private const float TargetPointDefaultRadius = 10f / 67.200066f;
    private const float TargetPointMaxRadius = 60f / 67.200066f;   // a model part bigger than this is the base itself, not the part

    private static float TargetPointRadius(LandUnitParameters.TargetPoint tp)
    {
        float r = 0f;
        if (tp._associatedSystems != null)
            foreach (BaseSystem s in tp._associatedSystems)
            {
                if (s == null) continue;
                float sr = 0f;
                if (s._colliders != null)
                    foreach (HitBox hb in s._colliders)
                    {
                        Collider col = hb?._go != null ? hb._go.GetComponent<Collider>() : null;
                        if (col != null && col.enabled) sr = Mathf.Max(sr, HitBoxRadius(col));
                    }
                if (sr <= 0f && s._mountObject != null)
                {
                    float mr = RendererRadius(s._mountObject.transform, s._baseObject);
                    if (mr <= TargetPointMaxRadius) sr = mr;
                }
                r = Mathf.Max(r, sr);
            }
        return r > 0f ? r : TargetPointDefaultRadius;
    }

    private static readonly HashSet<string> _landPointsLogged = new HashSet<string>();

    /// <summary>Draw log on: once per land unit type, how wide a cone ends on each of its target points, beside the plain hit box size and the whole unit.</summary>
    private static void LandPointsReport(LandUnit lu, float whole)
    {
        var points = lu.LandUnitParams?._targetPoints;
        if (points == null || _landPointsLogged.Count > 200 || !_landPointsLogged.Add(lu._obp?._objectIniName ?? lu.name)) return;
        const float m = Runner.MetersPerUnit;
        foreach (LandUnitParameters.TargetPoint tp in points)
        {
            float box = 0f;
            string parts = "";
            if (tp._associatedSystems != null)
                foreach (BaseSystem s in tp._associatedSystems)
                {
                    parts += (s?._systemName ?? "?") + " ";
                    if (s?._colliders != null)
                        foreach (HitBox hb in s._colliders)
                            if (hb?._go != null && hb._go.GetComponent<Collider>() is Collider c && c != null && c.enabled) box = Mathf.Max(box, c.bounds.extents.magnitude);
                }
            Plugin.Log.LogInfo($"Land aim {lu._obp?._objectIniName} {tp._name} ({parts.Trim()}): radius {Mathf.Min(TargetPointRadius(tp), whole) * m:0} m; hit box {box * m:0} m, whole unit {whole * m:0} m");
        }
    }

    /// <summary>Half the size of a hit box. One bigger than a part (a runway's covers the length of the base, and an airbase has several
    /// target points on it) counts by its narrow side: the width of the runway at the point aimed at.</summary>
    private static float HitBoxRadius(Collider col)
    {
        float r = col.bounds.extents.magnitude;
        if (r <= TargetPointMaxRadius) return r;
        Vector3 e = col.bounds.extents;
        // (in its own axes: the world box of a runway lying askew is wide both ways)
        if (col is BoxCollider bc) e = Vector3.Scale(bc.size * 0.5f, col.transform.lossyScale);
        else if (col is MeshCollider mc && mc.sharedMesh != null) e = Vector3.Scale(mc.sharedMesh.bounds.extents, col.transform.lossyScale);
        return Mathf.Clamp(Mathf.Min(Mathf.Abs(e.x), Mathf.Abs(e.z)), TargetPointDefaultRadius, TargetPointMaxRadius);
    }

    /// <summary>A searching seeker's beam where it looks now (to-do 66; an addon's SeekerLook, e.g. ExtendedGuidance's), inside the
    /// search cone; only when narrower than the cone.</summary>
    private static void SweepBeam(WeaponBase wb, Vector3 seekerPt, float seekerR, float coneHalf, float length, Color col, Vector3 cutN)
    {
        if (!Truth.SeekerLook(wb, out Vector3 dir, out float beam)) return;
        float half = Mathf.Clamp(beam * 0.5f, 0.25f, 85f);
        if (half > coneHalf * 0.8f) return;   // as wide as the cone: nothing to show
        FovFrustum(seekerPt, seekerR, dir, half, length, col, LookSettings.ConeOpacity.Of(Cats.Of(wb)), cutN);
    }

    /// <summary>
    /// Where the seeker looks. The infra-red seeker turns toward its target while that is within half its gimbal angle of the nose
    /// (IRSeeker.searchForTarget); the others test their field of view around the weapon's own direction.
    /// </summary>
    private static Vector3 SeekerAxis(WeaponBase wb, SeekerBase seeker, Vector3 toTarget)
    {
        Vector3 forward = wb.transform.forward;
        if (seeker is IRSeeker && toTarget.sqrMagnitude > 1e-8f && Vector3.Angle(forward, toTarget) <= wb._ap._seekerGimbalFOV * 0.5f)
            return toTarget;
        return forward;
    }

    /// <summary>
    /// A wake-homing torpedo, as the game runs it: it locks a wake bubble within its seeker reach (at most 6.89 units, about 460 m),
    /// steers at it, and once it is TurnDelayStartRange from that bubble it drops the lock and runs straight on for TurnDelay seconds
    /// before it looks for the next bubble - that is where it turns back across the wake. Drawn: the seeker reach (dashed circle),
    /// the locked bubble and its trigger ring, and an X where the next turn will start.
    /// </summary>
    private static void WakeHomer(WeaponBase wb, SeekerBase seeker, bool onWake, Camera cam, float wppScale)
    {
        AmmunitionParameters ap = wb._ap;
        Vector3 pos = wb.transform.position;
        Vector3 flat = new Vector3(pos.x, 0f, pos.z);
        Vector3 vel = wb.UnityVelocityVector;
        vel.y = 0f;
        float speed = vel.magnitude;
        Color col = Seekers.ColourOf(Seekers.Type.Wake, onWake, SonarColor);

        float reach = Mathf.Min(ap._seekerPassiveRange, WakeReachMax);
        if (reach > 0f) DashedRing(flat, reach, col, 0.35f, cam, wppScale);

        Vector3? turnAt = null;
        if (seeker._wakeHomingTurnDelayed)
        {
            float left = Mathf.Max(0f, ap._turnDelay - (float)(GameTime.missionElapsedTime - ((WakeSeeker)seeker)._turnDelayStartTime));
            turnAt = flat + vel * left;
        }
        else if (seeker._lockedOnTarget != null && !Runner.StrictOutsider(seeker._lockedOnTarget is WakeBubble lockedWake && lockedWake._launchPlatform != null ? lockedWake._launchPlatform : seeker._lockedOnTarget))
        {
            // (strict fair: not the wake of another side's ship - the game does not show where its wake runs)
            Vector3 bubble = seeker._lockedOnTarget.transform.position;
            bubble.y = 0f;
            Ring(bubble, Mathf.Max(ap._turnDelayStartRange, 0.02f), col, 0.8f);
            Line(flat, bubble, col, 0.6f, 0.6f);
            Vector3 dir = bubble - flat;
            if (dir.sqrMagnitude > 1e-8f)
            {
                dir.Normalize();
                turnAt = bubble - dir * ap._turnDelayStartRange + dir * (speed * ap._turnDelay);
            }
        }
        if (turnAt.HasValue)
        {
            Vector3 t = turnAt.Value;
            Dashed(flat, t, col, 0.6f, cam, wppScale);
            float depth = Mathf.Max(0.001f, Vector3.Dot(t - cam.transform.position, cam.transform.forward));
            float h = Sz(Plugin.IconPixels.Value * 0.8f, wppScale * depth);
            Vector3 r = cam.transform.right * h, u = cam.transform.up * h;
            Line(t - r - u, t + r + u, col, 1f, 1f);
            Line(t - r + u, t + r - u, col, 1f, 1f);
            TurnLabels.Add((t, S.NoteTurn.T));
        }
    }

    internal static readonly List<(Vector3 pos, string text)> TurnLabels = new List<(Vector3, string)>();

    /// <summary>
    /// Datalinks and guidance wires cannot be seen from outside: in fair mode only your own munitions' are drawn (everything else - beams,
    /// illuminators, seeker and receive cones - is drawn to and from where things really are, whether your side tracks them or not).
    /// </summary>
    /// <summary>
    /// Where a beam or cone ending on o ends: on o as it is drawn - in the fair modes its symbol stands at the map's height (5,000 ft for all that flies),
    /// so the end goes there too (user 2026-12-22: it ended at the real height, far above the symbol, and gave that height away). A followed
    /// contact whose model stands at its real place: on the model. False (nothing drawn): the game hides it in 3D (Runner.HiddenUnit) and
    /// your side has no contact drawn for it.
    /// </summary>
    private static Vector3 _endShift;   // how far LinkEnd moved the last end: InSeekerView judges without it

    private static bool LinkEnd(ObjectBase o, ref Vector3 p)
    {
        _endShift = Vector3.zero;
        if (Views.Flat && o != null)
        {
            // a map without heights: on the contact as it lies on the chart, nothing on what is no contact
            if (Views.Unseen(o)) return false;
            if (Runner.DrawnShift.TryGetValue(o, out _endShift)) p += _endShift;
            return true;
        }
        if (Runner.HiddenUnit(o) && !Runner.Collected.Contains(o)) return false;   // (strict fair: an untracked enemy, or a decoy your weapon chases)
        _endShift = DrawnOff(o);
        p += _endShift;
        return true;
    }

    /// <summary>
    /// How far from its real place an object is drawn (Runner.DrawnShift), for what starts or ends on it. As Models.Draw has it: a followed
    /// contact's model stands at its real place, a ship's or ground site's keeps its own height (its symbol lies on the sea).
    /// </summary>
    private static Vector3 DrawnOff(ObjectBase o)
    {
        if (o == null || !Runner.DrawnShift.TryGetValue(o, out Vector3 shift)) return Vector3.zero;
        if (Views.Flat) return shift;
        if (ReferenceEquals(o, Models.AtRealPlace) || Plugin.HybridView.Value && !Runner.HiddenUnit(o)) return Vector3.zero;   // (hybrid view: the game shows its own model there)
        if (Runner.DomainOf(o._type) == 0 && !Runner.LabelOnly.Contains(o)) shift.y = 0f;
        return shift;
    }

    private static bool LinkShown(WeaponBase wb)
    {
        return Plugin.Visibility.Value == Plugin.VisibilityMode.Everything || wb._taskforce == Globals._playerTaskforce;
    }

    /// <summary>
    /// A mark's size in the world (to-do 107): 'pixels' on the screen where one pixel is worldPerPixel (wppScale x depth). With
    /// [Display] FixedSizes: a real size instead - pixels / IconPixels x SymbolFeet, so every mark keeps its proportion to the symbol -
    /// never smaller on the screen than FixedMinPixels (or its own pixels, when less).
    /// </summary>
    internal static float Sz(float pixels, float worldPerPixel)
    {
        float screen = pixels * worldPerPixel;
        // a map has symbols of its own size, always the same on the screen; every other mark keeps its proportion to them
        if (Views.Now != null && Views.Now.SymbolPixels > 0f) return screen * (Views.Now.SymbolPixels / Mathf.Max(1f, Plugin.IconPixels.Value));
        if (!Plugin.FixedSizes.Value) return screen;
        float real = pixels / Mathf.Max(1f, Plugin.IconPixels.Value) * Plugin.SymbolFeet.Value * 0.3048f / Runner.MetersPerUnit;
        // never bigger than the screen size (user 2026-11-10: "it is now massive, everything is"): close in a mark keeps its normal
        // size on the screen; further out it shrinks with the real size, down to FixedMinPixels
        return Mathf.Min(screen, Mathf.Max(real, Mathf.Min(pixels, Plugin.FixedMinPixels.Value) * worldPerPixel));
    }

    /// <summary>How many screen pixels a symbol of IconPixels takes at this depth (label offsets follow the symbol).</summary>
    internal static float SymbolPixelsAt(Camera cam, float depth)
    {
        if (Views.Now != null && Views.Now.SymbolPixels > 0f) return Views.Now.SymbolPixels;
        if (!Plugin.FixedSizes.Value || cam == null || depth <= 0.001f) return Plugin.IconPixels.Value;
        float wpp = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight) * depth;
        return Mathf.Clamp(Sz(Plugin.IconPixels.Value, wpp) / wpp, 1f, 400f);
    }

    private static void DashedRing(Vector3 centre, float radius, Color col, float alpha, Camera cam, float wppScale) => Looks.DashedRing(Gl, centre, radius, col, alpha);

    /// <summary>Looks drawn straight into the open GL.LINES pass (triangles are not drawn there).</summary>
    private sealed class GlLines : ILookSink
    {
        public void Line(Vector3 a, Vector3 b, Color ca, Color cb) { GL.Color(ca); GL.Vertex(a); GL.Color(cb); GL.Vertex(b); }
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col) { }
    }

    internal static readonly ILookSink Gl = new GlLines();

    /// <summary>Lines straight into the open GL.LINES pass, triangles into the deferred batch (Tri / FlushTriangles).</summary>
    private sealed class GlFill : ILookFill
    {
        public void Line(Vector3 a, Vector3 b, Color ca, Color cb) { GL.Color(ca); GL.Vertex(a); GL.Color(cb); GL.Vertex(b); }
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col) => Scene.Tri(a, col, b, col, c, col);
        public void TriV(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc) => Scene.Tri(a, ca, b, cb, c, cc);
    }

    internal static readonly ILookSink GlTris = new GlFill();

    internal static readonly HashSet<(SensorSystem, ObjectBase)> Illuminated = new HashSet<(SensorSystem, ObjectBase)>();

    /// <summary>Dashed links from the leader of a missile group to each member.</summary>
    private static void SwarmLinks(WeaponBase wb, bool everything, Camera cam, float wppScale)
    {
        if (!(wb is Missile m) || m._missileGroup == null || m._missileGroup._leader != m) return;
        Vector3 from = Models.CenterOf(m) + DrawnOff(m);
        foreach (Missile member in m._missileGroup._members)
        {
            if (member == null || member == m || member.IsDestroyed) continue;
            if (!everything && !Runner.Visible(member)) continue;
            Dashed(from, Models.CenterOf(member) + DrawnOff(member), Style.Swarm, 0.75f, cam, wppScale);
        }
    }

    /// <summary>
    /// An aircraft radar's beam is cut at its start like a munition's seeker cone: by the plane square to the aircraft's own heading
    /// ([Display] ObliqueSeekerCones); a ship's beam is square to the beam.
    /// </summary>
    private static Vector3 BeamCut(SensorSystem s)
    {
        ObjectBase owner = s?._baseObject;
        return owner != null && owner.IsAirUnit && LookSettings.ObliqueCones.Now ? owner.transform.forward : Vector3.zero;
    }

    /// <summary>The guiding radar's beam: a frustum from the sensor (as wide as its antenna on a ship) until all of what it points at is inside.</summary>
    private static void Beam(SensorSystem from, ObjectBase to, Color col)
    {
        // a Bare missile (fair mode, not detected yet): no radio-command / tracking beam to it until your side detects it
        if (to is WeaponBase bw && Runner.Bare.Contains(bw)) return;
        Vector3 sp = from.SensorPosition, tp = to.transform.position;
        if (!LinkEnd(to, ref tp)) return;
        if ((tp - sp).sqrMagnitude < 1e-6f) return;
        // a fixed array (a mod's AEGIS / Poliment commanding its missile): from the face that looks at the missile, flat on it
        float beamR = BeamStart(from, tp, out Vector3 beamStart, out Vector3 cut);
        if (DrawLog.On) DrawLog.Tag($"{DrawLog.Name(from._baseObject)} radar {from._systemName} beam on {DrawLog.Name(to)}", "Sensor beams");
        float op = LookSettings.ConeOpacity.Now;
        if (!Truth.Filter(SensorViewShapeKind.CommandBeam, from._baseObject, to as WeaponBase, to, from, ref col, ref op)) return;
        Link(beamStart, beamR, false, tp, CaptureRadius(to), true, col, op, cut);
    }

    // ---- radar range rings -----------------------------------------------------------------------------------

    internal struct RingLabel
    {
        internal Vector3 Pos;
        internal string Text;
        internal int Row;
    }

    internal static readonly List<RingLabel> RingLabels = new List<RingLabel>();
    private static readonly Dictionary<int, int> _rows = new Dictionary<int, int>();
    private static readonly HashSet<string> _ringKeys = new HashSet<string>();

    private static bool RingsWanted(Contact c)
    {
        switch (Plugin.RingsFor.Value)
        {
            case Plugin.RingScope.Selected: return c.Selected;
            case Plugin.RingScope.Own: return c.Own || c.Selected;
            default: return true;
        }
    }

    private static int NextRow(ObjectBase host)
    {
        int id = host.GetInstanceID();
        _rows.TryGetValue(id, out int row);
        return row;
    }

    /// <summary>A ring on the sea at the sensor's effective range: solid for surface coverage, dashed for air; labelled with name, type and range.</summary>
    private static void SensorRing(ObjectBase host, string name, string kind, Vector3 centre, float radiusUnits, bool dashed, int row)
    {
        if (radiusUnits <= 0.01f) return;
        string key = host.GetInstanceID() + name + kind + Mathf.RoundToInt(radiusUnits * 10f);
        if (!_ringKeys.Add(key)) return;
        _rows[host.GetInstanceID()] = row + 1;
        SensorRingCore(name, kind, centre, radiusUnits, dashed, row, RingLabels);
    }

    /// <summary>A radar ring and its label (into labels). Split out 2026-11-10 for the "?" picture.</summary>
    internal static void SensorRingCore(string name, string kind, Vector3 centre, float radiusUnits, bool dashed, int row, List<RingLabel> labels)
    {
        Looks.SensorRing(Gl, centre, radiusUnits, dashed, RadarColor, _camPos, _horizonUnits);
        float nm = radiusUnits / Runner.UnitsPerNm;
        labels.Add(new RingLabel
        {
            Pos = centre + new Vector3(0f, 0f, radiusUnits),
            Text = S.NoteRadarRing.F(name, kind, nm),
            Row = row,
        });
    }

    internal static void DrawRadarRingLabels(Camera cam)
    {
        for (int i = 0; i < RingLabels.Count; i++)
        {
            RingLabel l = RingLabels[i];
            Vector3 sp = cam.WorldToScreenPoint(l.Pos);
            if (sp.z <= 0f) continue;
            Runner.Shadowed(new Rect(sp.x + 4f, TextGL.Height - sp.y - 8f + l.Row * 13f, 260f, 16f), l.Text,
                new Color(RadarColor.r, RadarColor.g, RadarColor.b, 0.85f));
        }
    }

    /// <summary>A solid cone from the seeker to the target that is exactly as wide as the target at the target (no cone while nothing is locked).</summary>
    private static void TargetCone(Vector3 apex, Vector3 target, float targetRadius, Color col, float opacity)
    {
        Vector3 d = target - apex;
        float range = d.magnitude;
        if (range < 1e-3f) return;
        float radius = Mathf.Max(targetRadius, 0.04f);
        Cone(apex, d, Mathf.Atan(radius / range) * Mathf.Rad2Deg, range, col, opacity);
    }

    /// <summary>A cone from apex along dir: circle at distance range with the given half angle, and spokes.</summary>
    private static void Cone(Vector3 apex, Vector3 dir, float halfAngleDeg, float range, Color col, float alpha)
    {
        if (dir.sqrMagnitude < 1e-8f) return;
        ConeCount++;
        Vector3 axis = dir.normalized;
        float radius = Mathf.Tan(halfAngleDeg * Mathf.Deg2Rad) * range;
        DrawLog.Shape("cone", apex, apex + axis * range, radius);
        Vector3 u = Vector3.Cross(axis, Vector3.up);
        if (u.sqrMagnitude < 1e-4f) u = Vector3.right;
        u.Normalize();
        Vector3 v = Vector3.Cross(axis, u);
        Vector3 centre = apex + axis * range;
        float fill = alpha;
        Color nose = Alpha(col, fill), far = Alpha(col, fill * 0.55f);
        const int steps = 28;
        Vector3 prev = centre + u * radius;
        _seaKeep = SeaSide(col);
        for (int i = 1; i <= steps; i++)
        {
            float t = i * Mathf.PI * 2f / steps;
            Vector3 next = centre + (u * Mathf.Cos(t) + v * Mathf.Sin(t)) * radius;
            SeaTri(apex, nose, prev, far, next, far);      // side
            SeaTri(centre, far, prev, far, next, far);     // end cap, so the cone reads as a solid
            prev = next;
        }
        FinishCuts();
        _seaKeep = 0;
    }

    private static void Disk(Vector3 apex, Vector3 axis, float distance, float radius, Color col, float alpha, int spokeEvery) => Looks.Disk(Gl, apex, axis, distance, radius, col, alpha, spokeEvery);

    /// <summary>
    /// A dashed line whose dashes keep the same size on screen all along it (4 pixels with 4 pixel gaps; density 2 = twice as many,
    /// each half as long). Laid out on screen: a straight line stays straight on screen, so the dashes are cut at exact pixel
    /// distances along its projection and mapped back onto the 3D line (perspective-correct), only over the part on screen. The
    /// pattern is fixed to a's point on screen - put the end that stays still first (the datalink: the ship). Before 2026-11-01 the
    /// line was walked in 3D in steps sized from a three-point guess of its length in pixels, which near the camera came out tens
    /// of pixels long and changed every frame: long, jittering dashes (user 2026-11-01). flow +1 / -1: the dashes move from a to b /
    /// from b to a, FlowPixelsPerSecond on screen.
    /// </summary>
    private static void Dashed(Vector3 a, Vector3 b, Color col, float alpha, Camera cam, float wppScale, float density = 1f, int flow = 0)
    {
        Transform ct = cam.transform;
        DashedCore(a, b, col, alpha, ct.position, ct.forward, ct.right, ct.up, Mathf.Max(0.05f, cam.nearClipPlane),
                   cam.pixelWidth, cam.pixelHeight, wppScale, density, flow);
    }

    /// <summary>
    /// The dashed line on plain values (camera position, axes, near plane, pixel size of the view), so the "?" pictures run this
    /// same code (ScenePreviewDemos) with their own camera. Split out 2026-11-11.
    /// </summary>
    internal static void DashedCore(Vector3 a, Vector3 b, Color col, float alpha, Vector3 camPos, Vector3 fwd, Vector3 right, Vector3 up,
                                    float near, float pixelWidth, float pixelHeight, float wppScale, float density = 1f, int flow = 0)
        => Looks.ScreenDashed(Gl, a, b, col, alpha, camPos, fwd, right, up, near, pixelWidth, pixelHeight, wppScale, density, flow,
                              Time.unscaledTime, FlowPixelsPerSecond);

    private const float FlowPixelsPerSecond = 12f;

    private static void Ring(Vector3 centre, float radius, Color col, float alpha) => Looks.FlatRing(Gl, centre, radius, col, alpha);

    /// <summary>
    /// The game's own map symbol for the contact (Ntds: the NTDS outline for its side and type, a centre circle on units, M on
    /// missiles, T on torpedoes), drawn facing the camera. Sonobuoys, mines and countermeasures keep their own symbols.
    /// </summary>
    private static Camera _drawCam;

    /// <summary>
    /// A symbol outline drawn dashed (military symbology: a dashed frame = an assumed / suspected position): along the path, 2.2
    /// canvas units drawn, 1.8 left out (the symbol is 22.5 canvas units across).
    /// </summary>
    private static void DashedOutline(List<Vector2> line, System.Func<float, float, Vector3> at, Color col) => Looks.DashedOutline(Gl, line, at, col);
    internal static int EllipseCount, EllipseSeen;

    /// <summary>
    /// The game's error ellipse around a fair-mode track drawn from its estimate: a thin outline in the side's colour, flat at the
    /// contact's height (major axis along its compass heading, as on the map).
    /// </summary>
    private static void EllipseOutline(Contact c, Color col, float a)
    {
        Color lc = col;
        lc.a = a * 0.6f;
        Looks.Ellipse(Gl, c.Pos, c.EllHeading, c.EllA, c.EllB, lc);
        DebugState.Drawn("ellipse");
    }

    /// <summary>
    /// The heading needle in the middle of the symbol: a 3D line from the contact along the way it moves (climbing, diving, towards
    /// or away from the camera included), 1.5 times the symbol's radius long, so it shortens on the screen as the motion turns onto the
    /// line of sight. Speed under 0.5 kt: the way its bow points (own units / Everything mode only). None while the speed
    /// relative to the spectated unit rounds to 0 kts. Drawn with the symbol, so it hides and fades with it.
    /// </summary>
    private static Vector3 NeedleDir(Contact c)
    {
        if (!c.HasRel || c.RelVel.magnitude * Runner.MetersPerUnit * 1.9438445f < 0.5f || _drawCam == null) return Vector3.zero;
        Vector3 v = c.Vel;
        if (v.magnitude * Runner.MetersPerUnit * 1.9438445f < 0.5f)
            v = c.Obj != null && (c.Own || Plugin.Visibility.Value == Plugin.VisibilityMode.Everything) ? c.Obj.transform.forward : Vector3.zero;
        return v.sqrMagnitude < 1e-12f ? Vector3.zero : v;
    }

    private static void Symbol(ILookSink sink, Contact c, Vector3 right, Vector3 up, float h, float a)
    {
        Color col = c.Color;
        // the outline and letters fainter than the rest so the 1 pixel lines read thin; the selection brackets keep full strength
        col.a = ReferenceEquals(sink, Gl) ? a * Mathf.Clamp01(Plugin.SymbolLineOpacity.Value) : a;
        Color full = c.Color;
        full.a = a;
        string type = MapType(c, out char letter);
        string posture = c.Rel == RelationsState.Friendly ? "Allied" : c.Rel == RelationsState.Hostile ? "Enemy"
                       : c.Rel == RelationsState.Neutral ? "Neutral" : "Unknown";
        var lines = Ntds.Get(posture + "." + type) ?? Ntds.Get("Allied." + type);
        Looks.NtdsSymbol(sink, c.Pos, right, up, h, col, full, lines, letter, c.Place == 3, NeedleDir(c), c.Selected);
        DebugState.Drawn("symbol");
    }

    /// <summary>
    /// The game's map type for a contact (MapUnitViewModel.GetMapType): ship Surface, submarine and whale Submarine, aircraft Air,
    /// helicopter Helicopter, missile / ASROC / guided bomb Missile, torpedo Torpedo, land units by their subtype. letter: 'o' the
    /// units' centre circle, 'M' / 'T' for missiles and torpedoes, ' ' none (unguided munitions, which the map does not show, get
    /// the outline for where they are).
    /// </summary>
    private static string MapType(Contact c, out char letter)
    {
        letter = 'o';
        ObjectBase o = c.Obj;
        if (o == null && c.MapTypeHint != null) { letter = c.MapLetter == '\0' ? ' ' : c.MapLetter; return c.MapTypeHint; }
        if (o == null || c.IsSurvivor) return c.Domain == 1 ? "Air" : "Surface";
        switch (o._type)
        {
            case ObjectBase.ObjectType.Vessel: return "Surface";
            case ObjectBase.ObjectType.Submarine:
            case ObjectBase.ObjectType.Biologic: return "Submarine";
            case ObjectBase.ObjectType.Aircraft: return "Air";
            case ObjectBase.ObjectType.Helicopter: return "Helicopter";
            case ObjectBase.ObjectType.Missile:
            case ObjectBase.ObjectType.ASROC: letter = 'M'; return "Missile";
            case ObjectBase.ObjectType.Torpedo: letter = 'T'; return "Torpedo";
            case ObjectBase.ObjectType.LandUnit:
                if (o is LandUnit lu && lu.LandUnitParams != null)
                {
                    switch (lu.LandUnitParams._landUnitSubType)
                    {
                        case LandUnitParameters.LandUnitSubType.SAM: return "SAM";
                        case LandUnitParameters.LandUnitSubType.Bridge: return "Bridge";
                        case LandUnitParameters.LandUnitSubType.MobileUnit: return "MobileUnit";
                        case LandUnitParameters.LandUnitSubType.AAA: return lu._isMobile ? "MobileAAA" : "AAA";
                        case LandUnitParameters.LandUnitSubType.Radar: return "Radar";
                        case LandUnitParameters.LandUnitSubType.Port: return "Port";
                        default:
                            return (int)lu.LandUnitParams._landUnitSubType == 0 ? "Airbase" : "Installation";
                    }
                }
                return "Installation";
            case ObjectBase.ObjectType.Bomb:
                if (o is WeaponBase wb && wb._seeker != null && (int)wb._seeker._guidanceType != 0) { letter = 'M'; return "Missile"; }
                break;
        }
        letter = ' ';
        return c.Domain == 1 ? "Missile" : c.Domain == 2 ? "Torpedo" : "Surface";
    }

    private static void Corner(Vector3 c, Vector3 n1, Vector3 n2, float k, Color col) => Looks.Corner(Gl, c, n1, n2, k, col);

    private static void Arc(Vector3 center, Vector3 right, Vector3 up, float r, float from, float to, Color col) => Looks.Arc(Gl, center, right, up, r, from, to, col);

    private static void Seg(Vector3 a, Vector3 b, Color col)
    {
        GL.Color(col);
        GL.Vertex(a);
        GL.Vertex(b);
    }

    private static void Line(Vector3 a, Vector3 b, Color col, float alphaA, float alphaB)
    {
        GL.Color(new Color(col.r, col.g, col.b, alphaA));
        GL.Vertex(a);
        GL.Color(new Color(col.r, col.g, col.b, alphaB));
        GL.Vertex(b);
    }

    // ---- grid and rings -------------------------------------------------------------------------------------

    private static bool _spacingOnly;

    /// <summary>The sea grid and range rings, drawn right after the terrain with depth testing, so land hides the grid under it.</summary>
    internal static void DrawGridPass(Camera cam, Vector3 ringCenter, bool haveRing, bool spacingOnly = false)
    {
        // (2026-11-10: the grid's spacing also sizes the sonar layer and the range rings - with the grid switched off those two
        // were never drawn, and the ring labels used a stale spacing. Only the grid lines themselves follow the grid switch now.)
        bool grid = !spacingOnly && Features.Ours(Feature.Grid);   // (its layer: [Display] ShowGrid, or the camera view's own)
        _spacingOnly = spacingOnly;   // hybrid view: the game draws the world; only the spacing is worked out (for the sonar layer)
        if (!grid && !Plugin.ShowRangeRings.Value && !Plugin.ShowLayer.Value) { _spacing = 0f; return; }
        Vector3 camPos = cam.transform.position;
        _camPos = camPos;
        _horizonUnits = Plugin.Horizon && !Views.Map && camPos.y >= 0f ? Runner.HorizonMeters(camPos.y * Runner.MetersPerUnit, 0f, 3.57f) / Runner.MetersPerUnit : float.MaxValue;
        try { DrawGrid(cam, camPos, ringCenter, haveRing, grid); }
        catch (System.Exception e) { Plugin.LogOnce("grid", e); }
    }

    private static void DrawGrid(Camera cam, Vector3 camPos, Vector3 ringCenter, bool haveRing, bool grid)
    {
        DebugState.Drawn(grid ? "grid" : "grid.rings");
        // Centre and size: locked to the spectated unit (its position, and the camera's distance from it - so looking up and down
        // does not change the grid, only zooming does); without one, where the camera looks at the sea, else straight under it.
        Vector3 fwd = cam.transform.forward;
        Vector3 center;
        ObjectBase anchor = Runner.Spectated;
        if (anchor != null && anchor.transform != null)
        {
            center = anchor.transform.position;
        }
        else if (fwd.y < -0.02f && camPos.y > 0f)
        {
            float t = -camPos.y / fwd.y;
            center = camPos + fwd * Mathf.Min(t, 4000f);
        }
        else
        {
            center = camPos;
        }
        center.y = 0f;
        float dist = anchor != null && anchor.transform != null
            ? Mathf.Max(Vector3.Distance(camPos, anchor.transform.position), 0.5f)
            : Mathf.Max(Vector3.Distance(camPos, center), Mathf.Abs(camPos.y), 0.5f);
        // an addon's camera (Views): its own middle and span (it may be far up, panned off the unit)
        if (Views.Now != null) { center = Views.Now.Centre; center.y = 0f; dist = Mathf.Max(0.5f, Views.Now.Span * 0.7f); }

        float spacing = GridNm[GridNm.Length - 1] * Runner.UnitsPerNm;
        foreach (float nm in GridNm)
        {
            float s = nm * Runner.UnitsPerNm;
            if (s >= dist / 7f) { spacing = s; break; }
        }
        _spacing = spacing;
        _center = haveRing ? ringCenter : center;

        const int half = 10;
        const int pieces = 6;
        float extent = half * spacing;
        float cx = Mathf.Round(center.x / spacing) * spacing;
        float cz = Mathf.Round(center.z / spacing) * spacing;

        GL.Begin(GL.LINES);
        for (int i = -half; i <= half && grid; i++)
        {
            for (int axis = 0; axis < 2; axis++)
            {
                for (int k = 0; k < pieces * 2; k++)
                {
                    float t0 = -extent + extent * 2f * k / (pieces * 2f);
                    float t1 = -extent + extent * 2f * (k + 1) / (pieces * 2f);
                    Vector3 p0, p1;
                    if (axis == 0)
                    {
                        p0 = new Vector3(cx + i * spacing, 0f, cz + t0);
                        p1 = new Vector3(cx + i * spacing, 0f, cz + t1);
                    }
                    else
                    {
                        p0 = new Vector3(cx + t0, 0f, cz + i * spacing);
                        p1 = new Vector3(cx + t1, 0f, cz + i * spacing);
                    }
                    Line(p0, p1, Style.Grid, Fade(p0, center, extent), Fade(p1, center, extent));
                }
            }
        }
        GL.End();

        if (haveRing && RangeRingsOn && !_spacingOnly) DrawRangeRings(ringCenter, spacing, half);
    }

    /// <summary>Range rings every spacing out to half rings, bearing ticks every 30 degrees. Split out 2026-11-10 for the "?" picture.</summary>
    internal static void DrawRangeRings(Vector3 ringCenter, float spacing, int half)
    {
        GL.Begin(GL.LINES);
        Looks.RangeRings(Gl, new Vector3(ringCenter.x, 0f, ringCenter.z), spacing, half, Style.Ring, _camPos, _horizonUnits);
        GL.End();
    }

    private static float Fade(Vector3 p, Vector3 center, float extent)
    {
        float d = Vector3.Distance(new Vector3(p.x, 0f, p.z), center);
        return Mathf.Clamp01(1f - d / (extent * 1.1f)) * 0.55f * HorizonFactor(p);
    }

    /// <summary>1 near the camera, fading to 0 at the camera's horizon.</summary>
    private static float HorizonFactor(Vector3 p)
    {
        if (_horizonUnits >= float.MaxValue) return 1f;
        float dx = p.x - _camPos.x, dz = p.z - _camPos.z;
        float d = Mathf.Sqrt(dx * dx + dz * dz);
        return Mathf.Clamp01((_horizonUnits - d) / (_horizonUnits * 0.25f));
    }

    internal static void DrawRingLabels(Camera cam, Vector3 ringCenter, GUIStyle style)
    {
        if (_spacing <= 0f) return;
        Vector3 rc = new Vector3(ringCenter.x, 0f, ringCenter.z);
        for (int ring = 1; ring <= 10 && Plugin.ShowRangeRings.Value; ring++)
        {
            Vector3 sp = cam.WorldToScreenPoint(rc + new Vector3(0f, 0f, ring * _spacing));
            if (sp.z <= 0f) continue;
            float nm = ring * _spacing / Runner.UnitsPerNm;
            string text = S.NoteRingNm.F(nm.ToString(nm >= 10f ? "F0" : "F1", System.Globalization.CultureInfo.InvariantCulture));
            Runner.Shadowed(new Rect(sp.x + 3f, TextGL.Height - sp.y - 8f, 80f, 16f), text, new Color(Style.Ring.r, Style.Ring.g, Style.Ring.b, 0.8f));
        }
        // compass letters
    }

    private static void Compass(Camera cam, Vector3 rc, string letter, float x, float y, float z)
    {
        Vector3 sp = cam.WorldToScreenPoint(rc + new Vector3(x, y, z) * (10.4f * _spacing));
        if (sp.z <= 0f) return;
        Runner.Shadowed(new Rect(sp.x - 4f, TextGL.Height - sp.y - 8f, 30f, 16f), letter, Style.Ring);
    }
}
