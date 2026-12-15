using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Where a wire-guided weapon left its launcher: its position the first time the view saw it (inside the tube at launch), kept in
/// the launcher's own axes so it moves with the boat. A weapon first seen away from its launcher uses the launcher's mount.
/// </summary>
internal static class WireBays
{
    private static readonly Dictionary<WeaponBase, Vector3> _bayLocal = new Dictionary<WeaponBase, Vector3>();

    /// <summary>Called for every weapon the view collects, each frame.</summary>
    internal static void Note(WeaponBase w)
    {
        if (w == null || !w._onWire || w._launchPlatform == null || _bayLocal.ContainsKey(w)) return;
        Transform launcher = w._launchPlatform.transform;
        Vector3 pos = w.transform.position;
        if ((pos - launcher.position).magnitude > 1.5f)
        {
            GameObject mount = w._weaponSystem?._vwp?._mountObject;
            pos = mount != null ? mount.transform.position : launcher.position;
        }
        _bayLocal[w] = launcher.InverseTransformPoint(pos);
        if (_bayLocal.Count > 200) Prune();
    }

    internal static Vector3 BayOf(WeaponBase w)
    {
        Transform launcher = w._launchPlatform.transform;
        // kept inside the launcher's hull: a weapon first seen already out of the tube (or launched from a point the game puts
        // ahead of the bow) would start the wire in the open sea
        return _bayLocal.TryGetValue(w, out Vector3 local) ? launcher.TransformPoint(Models.InsideHull(w._launchPlatform, local)) : launcher.position;
    }

    private static void Prune()
    {
        var gone = new List<WeaponBase>();
        foreach (var kv in _bayLocal)
            if (kv.Key == null || kv.Key.IsDestroyed || !kv.Key._onWire) gone.Add(kv.Key);
        foreach (WeaponBase w in gone) _bayLocal.Remove(w);
    }

    internal static void Forget() => _bayLocal.Clear();
}

internal static partial class Scene
{
    private static Vector3[] _cablePoints = new Vector3[256];

    /// <summary>Labels at the towed end of deployed cables, drawn with the other labels.</summary>
    internal static readonly List<(Vector3 pos, string text, Color col, string text2)> TowLabels = new List<(Vector3, string, Color, string)>();

    /// <summary>The guidance wire: dashed, from the weapon bay it left to the weapon's tail. Inside GL.LINES.</summary>
    private static void Wire(WeaponBase wb, Vector3 tail, Camera cam, float wppScale, Color col, float alpha)
    {
        if (!wb._onWire || wb._launchPlatform == null) return;
        Dashed(WireBays.BayOf(wb), tail, col, alpha, cam, wppScale);
    }

    internal enum TowKind { Array, Vds, Dipping, Mad, Decoy }

    /// <summary>The take-over feature of a towed kind ("cables.towed" ... - to-do 86).</summary>
    private static Feature TowFeature(TowKind k)
    {
        switch (k)
        {
            case TowKind.Vds: return Feature.CablesVds;
            case TowKind.Dipping: return Feature.CablesDipping;
            case TowKind.Mad: return Feature.CablesMad;
            case TowKind.Decoy: return Feature.CablesDecoys;
            default: return Feature.CablesTowed;
        }
    }

    private static readonly AccessTools.FieldRef<TowedSystem, SensorSystem> _towedSensorRef = Reflect.Field<TowedSystem, SensorSystem>("_towedSensor");

    /// <summary>The sensor on the end of a tow (null when the game has no such field).</summary>
    private static SensorSystem TowedSensorOf(TowedSystem ts) => _towedSensorRef != null && ts != null ? _towedSensorRef(ts) : null;

    /// <summary>A ship's gear switch is on (the scene pass runs for it even with every Beams switch off).</summary>
    internal static bool ShipGearAny => Plugin.TowedBy[new Cat(Kind.Ship, Role.Unit)]?.Value == true || Plugin.ShipMad.Value || Plugin.ShipVds.Value
                                        || Plugin.ShipTowedDecoys.Value;

    /// <summary>
    /// Is this kind of towed gear of this unit drawn? A ship: its own switch per kind (Towed arrays = TowedBy; MAD, VDS, Towed decoys:
    /// [Ship] switches - menu layout editor v4). Other units: their towed gear switch and their Beams switch, as before.
    /// </summary>
    internal static bool TowShown(ObjectBase owner, TowKind kind)
    {
        if (owner == null) return false;
        if (Cats.KindOf(owner) != Kind.Ship) return Plugin.TowedOn(owner) && Plugin.BeamsBy.On(Cats.Of(owner));
        switch (kind)
        {
            case TowKind.Mad: return Plugin.ShipMad.Value;
            case TowKind.Vds: return Plugin.ShipVds.Value;
            case TowKind.Decoy: return Plugin.ShipTowedDecoys.Value;
            default: return Plugin.TowedOn(owner);
        }
    }

    private static TowKind KindOf(TowedSystem ts)
    {
        if (ts._isDecoySystem) return TowKind.Decoy;
        SensorSystem sensor = TowedSensorOf(ts);
        if (sensor is SensorSystemMAD) return TowKind.Mad;
        if (sensor is SensorSystemSonar sonar && sonar._sonar?._sp != null)
        {
            switch (sonar._sonar._sp._type)
            {
                case SonarParameters.SonarType.VariableDepthSonar: return TowKind.Vds;
                case SonarParameters.SonarType.DippingSonar: return TowKind.Dipping;
            }
        }
        return TowKind.Array;
    }

    private static string TowName(TowKind k)
    {
        switch (k)
        {
            case TowKind.Decoy: return S.NoteTowedDecoy.T;
            case TowKind.Vds: return S.NoteVds.T;
            case TowKind.Dipping: return S.NoteDippingSonar.T;
            case TowKind.Mad: return S.NoteMad.T;
            default: return S.NoteTowedArray.T;
        }
    }

    /// <summary>
    /// Deployed tow cables along the cable points the game simulates, with the towed end marked by its kind and labelled (sonars with
    /// the side of the layer they are on). Inside GL.LINES.
    /// </summary>
    private static void TowedCables(ObjectBaseParameters obp, Camera cam, float wppScale)
    {
        if (obp?._towedSystems == null) return;   // each kind: TowShown (DrawTow)
        foreach (TowedSystem ts in obp._towedSystems)
            if (ts != null) DrawTow(obp._baseObject, ts, cam, wppScale);
    }

    /// <summary>Fair mode: an enemy towed decoy your side has detected, with its cable.</summary>
    private static void DetectedDecoyCable(Noisemaker decoy, Camera cam, float wppScale)
    {
        ObjectBase ship = decoy._launchPlatform;
        if (ship?._obp?._towedSystems == null) return;
        foreach (TowedSystem ts in ship._obp._towedSystems)
            if (ts != null && ts._isDecoySystem && ts._towedDecoy != null && ts._towedDecoy._decoyObject == decoy) DrawTow(ship, ts, cam, wppScale);
    }

    /// <summary>
    /// Fair mode: the VDS of a unit your side holds on sonar (passive sonar or intercepted pings) while the VDS is pinging - its pings
    /// give it away - with its cable and the orange Active Sonar line.
    /// </summary>
    private static void DetectedVds(Contact c, Camera cam, float wppScale)
    {
        ObjectBase ship = c.Obj;
        if (ship?._obp?._towedSystems == null || !TowShown(ship, TowKind.Vds)) return;
        if ((c.Heard & (SensorSystem.SensorTypeSet.PassiveSonar | SensorSystem.SensorTypeSet.ActiveIntercept | SensorSystem.SensorTypeSet.ActiveSonar)) == 0) return;
        foreach (TowedSystem ts in ship._obp._towedSystems)
        {
            if (ts == null || ts._isDecoySystem || KindOf(ts) != TowKind.Vds) continue;
            if (!(TowedSensorOf(ts) is SensorSystemSonar sonar) || !Runner.TowedPinging(sonar, ship)) continue;
            DrawTow(ship, ts, cam, wppScale);
        }
    }

    private static void DrawTow(ObjectBase owner, TowedSystem ts, Camera cam, float wppScale)
    {
        if (ts.TowedSystemState == TowedSystem.SystemState.SystemRetracted) return;
        if (!Features.Ours(TowFeature(KindOf(ts)))) return;   // a module draws this kind (to-do 86)
        if (!TowShown(owner, KindOf(ts))) return;
        LineRenderer line = ts._trailRenderer != null ? ts._trailRenderer._myLine : null;
        if (line == null || !line.gameObject.activeInHierarchy) return;
        DebugState.Drawn("tow");
        DebugState.Drawn("tow." + KindOf(ts));
        int n = line.positionCount;
        if (n < 2) return;
        if (_cablePoints.Length < n) _cablePoints = new Vector3[Mathf.NextPowerOfTwo(n)];
        n = line.GetPositions(_cablePoints);
        Transform lt = line.transform;
        bool local = !line.useWorldSpace;
        TowKind kind = KindOf(ts);
        Color col = kind == TowKind.Decoy ? Style.TowedDecoy : kind == TowKind.Mad ? Style.Mad : kind == TowKind.Vds ? Style.Vds
            : kind == TowKind.Array ? Style.TowedArray : SonarColor;
        // the cable: its own colour (a MAD bird's keeps MadBird); a ship's Cables switch off leaves only the end mark
        bool cableOn = Cats.KindOf(owner) != Kind.Ship || Plugin.ShipTowCables.Value;
        // point 0 is the towed end (Cable.getFinalPointPosition), the last point the attachment on the unit
        Vector3 end = local ? lt.TransformPoint(_cablePoints[0]) : _cablePoints[0];
        Vector3 prev = end, next = end;
        Color cable = Looks.A(kind == TowKind.Mad ? col : Style.TowedCable, 0.85f);
        for (int i = 1; i < n; i++)
        {
            Vector3 p = local ? lt.TransformPoint(_cablePoints[i]) : _cablePoints[i];
            if (i == 1) next = p;
            if (cableOn) Looks.Seg(Gl, prev, p, cable);
            prev = p;
        }
        // the way the cable trails at its end (away from the unit); the body moves the opposite way
        Vector3 trail = end - next;
        if (trail.sqrMagnitude < 1e-10f) trail = kind == TowKind.Dipping ? Vector3.down : -owner.transform.forward;
        trail.Normalize();
        float depth = Mathf.Max(0.001f, Vector3.Dot(end - cam.transform.position, cam.transform.forward));
        // the end mark keeps a few pixels far away and grows with the scene close up (never smaller than about 7 m; MAD 5 m)
        float h = Mathf.Max(Sz(Plugin.IconPixels.Value, wppScale * depth), kind == TowKind.Mad ? 0.075f : 0.1f);
        // towed decoy, towed MAD bird, dipping sonar: the body's own model, glowing see-through in its colour (to-do 123, user
        // 2026-12-15: noisemaker yellow, MAD orange, dipping sonar; labels stay). Queued now, drawn with next frame's models; its end
        // mark is left out while the model shows (too small on the screen: the mark as before)
        GameObject body = kind == TowKind.Decoy || kind == TowKind.Mad || kind == TowKind.Dipping ? ts._attachedObject : null;
        if (body != null) Models.QueueBody(body, col);
        TowEnd(kind, end, trail, owner, h, col, cam, Models.BodyDrawn(body));
        // a towed decoy the game is running (switched on and streamed: its noisemaker has control) pulses like the other decoys
        if (kind == TowKind.Decoy && ts._towedDecoy?._decoyObject is Noisemaker decoy && decoy._hasControl && !decoy.IsDestroyed)
        {
            Color pc = col;
            pc.a = 1f;
            // centred on the open base of the pyramid mark (TowEnd: the base lies 0.55 h back along the trail from the tip at the cable end)
            Pulse(end + trail * (h * 0.55f), decoy, cam.transform.right, cam.transform.up, h, pc);
        }
        string label = TowName(kind);
        if (kind == TowKind.Array || kind == TowKind.Vds || kind == TowKind.Dipping) label += LayerSide(end);
        // a towed sonar that transmits: an orange "Active Sonar" line under its label, as on the unit's own label
        string second = TowedSensorOf(ts) is SensorSystemSonar sonar && Runner.TowedPinging(sonar, owner) ? S.ActiveSonar.T : null;
        TowLabels.Add((end, label, col, second));
    }

    /// <summary>" above layer" / " below layer" for a point under the sea, from the game's layer depth there; "" with no layer.</summary>
    internal static string LayerSide(Vector3 p)
    {
        if (!Singleton<SeaPower.Environment>.InstanceExists()) return "";
        SeaPower.Environment env = Singleton<SeaPower.Environment>.Instance;
        if (env._layerDisabled) return "";
        float y = env.getLayerHeight(Utils.worldPositionFromUnityToLongLat(p, Globals._currentCenterTile));
        if (!(y < 0f)) return "";
        return p.y < y ? S.NoteBelowLayer.T : S.NoteAboveLayer.T;
    }

    /// <summary>
    /// MAD: a stadium (a long body with round ends, like the towed bird) lying along the way it runs, starting at the cable end.
    /// t is the way it runs (on the screen), nrm across it.
    /// </summary>
    private static void MadGlyph(Vector3 end, Vector3 t, Vector3 nrm, float h, Color col) => Looks.MadMark(Gl, end, t, nrm, h, col);

    /// <summary>
    /// A MAD in the aircraft itself (P-3C, S-3A, Il-38, Tu-142 tail booms - no tow cable): the same antenna mark at the sensor,
    /// pointing aft, labelled, while it is switched on. Inside GL.LINES.
    /// </summary>
    private static void FixedMad(ObjectBaseParameters obp, Camera cam, float wppScale)
    {
        if (obp?._sensorSystems == null) return;
        ObjectBase owner = obp._baseObject;
        if (owner == null || !TowShown(owner, TowKind.Mad)) return;
        foreach (SensorSystem s in obp._sensorSystems)
        {
            if (!(s is SensorSystemMAD mad) || mad._parentTowedSystem != null || !mad.CanProduceContacts) continue;
            Vector3 at = mad.SensorPosition;
            Vector3 fwd = cam.transform.forward;
            Vector3 aft = -owner.transform.forward;
            Vector3 t = aft - fwd * Vector3.Dot(aft, fwd);
            if (t.sqrMagnitude < 1e-8f) t = cam.transform.right;
            t.Normalize();
            Vector3 nrm = Vector3.Cross(fwd, t).normalized;
            float depth = Mathf.Max(0.001f, Vector3.Dot(at - cam.transform.position, fwd));
            float h = Mathf.Max(Sz(Plugin.IconPixels.Value, wppScale * depth), 0.075f);
            Color col = Style.Mad;
            col.a = 1f;
            MadGlyph(at, t, nrm, h, col);
            TowLabels.Add((at, S.NoteMad.T, Style.Mad, null));
        }
    }

    private static void TowEnd(TowKind kind, Vector3 end, Vector3 trail, ObjectBase owner, float h, Color col, Camera cam, bool modelShown = false)
    {
        DebugState.Drawn("towend." + kind);
        col.a = 1f;
        Vector3 fwd = cam.transform.forward;
        // the trail direction as seen on the screen, for the flat (camera-facing) shapes
        Vector3 t = trail - fwd * Vector3.Dot(trail, fwd);
        if (t.sqrMagnitude < 1e-8f) t = cam.transform.right;
        t.Normalize();
        Vector3 nrm = Vector3.Cross(fwd, t).normalized;
        switch (kind)
        {
            case TowKind.Decoy:
            {
                // open pyramid: four edges from the tip, spreading back along the cable; no base (an X seen from behind)
                if (!modelShown) Looks.TowedDecoyMark(Gl, end, trail, h, col);
                // its wash: bubbles in a cone streaming away from the ship (to-do 109). trail already points away from the ship here
                // (end - the cable point before it); -trail streamed it back at the ship (attended test 2026-12-15, user confirmed)
                if (LookSettings.TowedDecoyWash.Of(new Cat(Cats.KindOf(owner), Role.Countermeasure))) Looks.WashCone(Gl, end, trail, owner != null ? owner.GetInstanceID() : 0, cam.transform.right, cam.transform.up, h, col, Time.unscaledTime);
                break;
            }
            case TowKind.Array:
            {
                // a circle the cable runs into: its near edge on the cable end
                Looks.ArrayMark(Gl, end, t, nrm, h, col);
                break;
            }
            case TowKind.Mad:
                if (!modelShown) MadGlyph(end, t, nrm, h, col);
                break;
            case TowKind.Vds:
            {
                // a flat triangle lying parallel to the sea, pointing the way the body moves (towards the ship), the cable at its tip
                Vector3 back = new Vector3(trail.x, 0f, trail.z);
                if (back.sqrMagnitude < 1e-8f) back = -new Vector3(owner.transform.forward.x, 0f, owner.transform.forward.z);
                back.Normalize();
                Looks.VdsMark(Gl, end, back, h, col);
                break;
            }
            default:
            {
                // dipping sonar: a stadium hanging on the cable, the cable at its top
                if (!modelShown) Looks.DippingMark(Gl, end, t, nrm, h, col);
                break;
            }
        }
    }
}
