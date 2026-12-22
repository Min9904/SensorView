using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The countermeasure look (to-do 65, user 2026-11-05 "do B to E"). Kinds drawn apart (C): chaff (a cloud), powered air decoys
/// (a diamond with a motion line), noisemakers / sea decoys (sound rings, drop line to the surface, depth in the label). Chaff:
/// every puff the game laid, held where it was laid (B, [Weapons] ChaffPuffs); its strength and spread over its life (E) from
/// ExtendedGuidance's own chaff model when EG runs, else Sensor View's estimate from the game's data (bloom 1.5 s, full strength,
/// fade over the last 30 % of DefensiveEffectTime, size from the puffs). Capture lines (D, [Weapons] DecoyCaptureLines): a dashed
/// line from a weapon's seeker to the countermeasure it is locked on, "decoyed".
/// </summary>
internal static partial class Scene
{
    internal enum CmKind { Chaff, PoweredDecoy, Noisemaker, SeaDecoy }

    /// <summary>Chaff and flares are left to the game's own effect, with no mark or label of Sensor View's (to-do 123). The old looks
    /// (cumulus, dipole dots, flare track) stay in the code for the menu's "?" pictures.</summary>
    internal static readonly bool ChaffAsIs = true;

    internal static CmKind KindOfCm(ObjectBase o)
    {
        if (o._type == ObjectBase.ObjectType.Noisemaker) return CmKind.Noisemaker;
        if (o._type == ObjectBase.ObjectType.Decoy) return CmKind.SeaDecoy;
        // A countermeasure can use a missile payload. Chaff ammunition stays chaff through launch and bloom.
        return o is WeaponBase w && w._ap?._type == Ammunition.Type.Missile ? CmKind.PoweredDecoy : CmKind.Chaff;
    }

    // ---- chaff life (E) ----


    /// <summary>
    /// The chaff's strength (0..1) and spread (1-sigma, metres) now. EG: ChaffModel.Strength(age, life, rating) / (0.5 + rating) and
    /// ChaffModel.Spread(age). Else the estimate (puffRadius = how far the game laid the puffs; at least 25 m).
    /// </summary>
    internal static void ChaffLife(WeaponBase w, float puffRadiusM, out float strength, out float spreadM, out float leftS, out bool fromEg)
    {
        float age = (float)(GameTime.missionElapsedTime - w._launchTime);
        float life = w._ap != null ? w._ap._defensiveEffectTime : 0f;
        float rating = w._ap != null ? Mathf.Clamp01(w._ap._decoySpoofChance) : 0.5f;
        leftS = life > 0f ? Mathf.Max(0f, life - age) : -1f;
        fromEg = false;
        // an addon's chaff model (API 8 ChaffState, e.g. ExtendedGuidance's ChaffModel), else the estimate below
        if (Truth.ChaffState(w, age, out strength, out spreadM)) { fromEg = true; return; }
        float bloom = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / 1.5f));
        float fade = life > 0f ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age / life - 0.7f) / 0.3f)) : 1f;
        strength = bloom * fade;
        spreadM = Mathf.Max(25f, puffRadiusM) * 0.5f;   // as a 1-sigma: the ring at 2 sigma reaches the outer puffs
    }

    // ---- chaff puffs (B) ----

    private static readonly AccessTools.FieldRef<ChaffCloud, List<GameObject>> _cloudsRef = Reflect.Field<ChaffCloud, List<GameObject>>("_clouds");
    /// <summary>Where each puff was first seen (the game parents puffs to the launcher; the particles stay where they were laid).</summary>
    private static readonly Dictionary<GameObject, Vector3> _puffAt = new Dictionary<GameObject, Vector3>();
    private static readonly Dictionary<ChaffCloud, int> _puffSeen = new Dictionary<ChaffCloud, int>();
    private static readonly List<Vector3> _puffs = new List<Vector3>();

    /// <summary>The puffs of a chaff cloud (fixed where laid) into _puffs; returns their reach from the centre in metres.</summary>
    private static float Puffs(ChaffCloud cc, Vector3 centre)
    {
        _puffs.Clear();
        List<GameObject> list = _cloudsRef != null ? _cloudsRef(cc) : null;
        if (list == null) return 0f;
        _puffSeen[cc] = Time.frameCount;
        float reach = 0f;
        foreach (GameObject g in list)
        {
            if (g == null || !g.activeInHierarchy) continue;
            if (!_puffAt.TryGetValue(g, out Vector3 p)) _puffAt[g] = p = g.transform.position;
            _puffs.Add(p);
            reach = Mathf.Max(reach, (p - centre).magnitude);
        }
        return reach * (float)Runner.MetersPerUnit;
    }

    /// <summary>Mission end / every few seconds: drop puffs of clouds no longer drawn (the game pools and reuses puff objects).</summary>
    internal static void ForgetPuffs(bool all)
    {
        if (all) { _puffAt.Clear(); _puffSeen.Clear(); _flareTracks.Clear(); return; }
        if (Time.frameCount % 300 != 0 || _puffSeen.Count == 0) return;
        var gone = new List<ChaffCloud>();
        foreach (var kv in _puffSeen) if (kv.Key == null || Time.frameCount - kv.Value > 120) gone.Add(kv.Key);
        if (gone.Count == 0) return;
        foreach (ChaffCloud cc in gone)
        {
            _puffSeen.Remove(cc);
            List<GameObject> list = cc != null && _cloudsRef != null ? _cloudsRef(cc) : null;
            if (list != null) foreach (GameObject g in list) if (g != null) _puffAt.Remove(g);
        }
        if (_puffSeen.Count == 0) _puffAt.Clear();
    }

    // ---- drawing one countermeasure (inside GL.LINES) ----
    // to-do 109 (user 2026-11-10, demo "Countermeasure Looks" v4): ship chaff = a 3D cumulus cloud (flat base) with one outline;
    // aircraft chaff / flare bundle (the game has one object for both) = a smear of dipole dots + a flare diamond on a dashed falling
    // track; noisemakers = bubbles radiating in every direction (no pulse); towed decoys = bubbles in a cone behind (WashCone).

    private static void DrawCountermeasure(Contact c, Vector3 right, Vector3 up, float h, float a, Color col)
    {
        DebugState.Drawn("countermeasure");
        col.a = a;
        switch (KindOfCm(c.Obj))
        {
            case CmKind.PoweredDecoy:
            {
                // a diamond, and a line the way it flies (no pulse: it is a flying thing, not a cloud)
                Seg(c.Pos + up * (h * 0.45f), c.Pos + right * (h * 0.45f), col);
                Seg(c.Pos + right * (h * 0.45f), c.Pos - up * (h * 0.45f), col);
                Seg(c.Pos - up * (h * 0.45f), c.Pos - right * (h * 0.45f), col);
                Seg(c.Pos - right * (h * 0.45f), c.Pos + up * (h * 0.45f), col);
                Vector3 v = c.Obj.UnityVelocityVector;
                if (v.sqrMagnitude > 1e-10f) Line(c.Pos, c.Pos + v.normalized * (h * 1.8f), col, a, 0f);
                return;
            }
            case CmKind.Noisemaker:
            case CmKind.SeaDecoy:
            {
                bool towed = c.Obj is Noisemaker nm && nm._isTowedDecoy;
                if (towed) { col = Style.TowedDecoy; col.a = a; }   // its own colour (user 2026-11-25)
                Vector3 away = towed ? (((Noisemaker)c.Obj)._launchPlatform != null ? c.Pos - ((Noisemaker)c.Obj)._launchPlatform.transform.position : -c.Obj.transform.forward) : Vector3.zero;
                DebugState.Drawn(towed ? "towed-decoy" : "noisemaker");
                NoisemakerLook(c.Pos, c.Obj.GetInstanceID(), towed, away, right, up, h, a, col, !HasGameEffect(c.Obj), LookSettings.TowedDecoyWash.Of(Cats.Of(c.Obj)),
                               canister: !Models.Drawn.Contains(c.Obj));   // its glowing model drawn (to-do 123): no canister ring
                return;
            }
        }
        // chaff and flares: only the game's own effect, as it is (GameFx.DrawGameFx) - no cloud, dots or track of ours (to-do 123,
        // user 2026-12-15: "flares and chaff on both air and surface render normally without indicators")
        if (ChaffAsIs) return;
        if (HasGameEffect(c.Obj)) return;
        float reachM = 0f;
        bool puffs = c.Obj is ChaffCloud && LookSettings.ChaffPuffs.Of(Cats.Of(c.Obj));
        if (puffs) reachM = Puffs((ChaffCloud)c.Obj, c.Pos);
        float strength = 1f, spreadM = 25f;
        if (c.Obj is WeaponBase w) ChaffLife(w, reachM, out strength, out spreadM, out _, out _);
        bool fromAir = c.Obj is WeaponBase lw && lw._launchPlatform != null && lw._launchPlatform.IsAirUnit;
        if (fromAir) AirBundle(c, right, up, h, a, col, strength, spreadM);
        else CumulusChaff(c, puffs, right, up, h, a, col, strength, spreadM);
    }

    /// <summary>Ship chaff: the 3D cumulus (Looks.Cumulus) from the game's puffs, faded by strength.</summary>
    private static void CumulusChaff(Contact c, bool puffs, Vector3 right, Vector3 up, float h, float a, Color col, float strength, float spreadM)
    {
        DebugState.Drawn("chaff");
        Vector3 camPos = _drawCam != null ? _drawCam.transform.position : c.Pos - Vector3.Cross(right, up) * 1000f;
        CumulusLook(c.Pos, puffs ? _puffs : null, c.Obj.GetInstanceID(), right, up, camPos, h, a, col, strength, spreadM);
    }

    /// <summary>A ship's chaff cloud (split out 2026-11-10: the menu's "?" picture uses it too).</summary>
    internal static void CumulusLook(Vector3 pos, List<Vector3> puffs, int seed, Vector3 right, Vector3 up, Vector3 camPos, float h, float a, Color col, float strength, float spreadM)
    {
        float S = Mathf.Max(h * 0.6f, spreadM / (float)Runner.MetersPerUnit);   // 1 sigma, world units
        Looks.Cumulus(Gl, puffs, pos, S, seed, right, up, camPos, Looks.A(col, a * Mathf.Lerp(0.25f, 0.95f, strength)));
    }

    /// <summary>A noisemaker / sea decoy: the canister, bubbles (a towed decoy: the wash cone behind it), drop line. Split out 2026-11-10.</summary>
    internal static void NoisemakerLook(Vector3 pos, int seed, bool towed, Vector3 away, Vector3 right, Vector3 up, float h, float a, Color col, bool bubbles = true, bool? wash = null,
                                        bool canister = true)
    {
        col.a = a;
        if (canister) Arc(pos, right, up, h * 0.2f, 0f, Mathf.PI * 2f, col);   // the canister
        if (!bubbles) { }   // the game's own bubbles are drawn (GameFx)
        else if (towed)
        {
            if (wash ?? Plugin.TowedDecoyWash.Value) Looks.WashCone(Gl, pos, away, seed, right, up, h, col, Time.unscaledTime);
        }
        else Looks.Bubbles(Gl, pos, seed, right, up, h, col, Time.unscaledTime);
        if (pos.y < -0.02f)
        {
            Vector3 foot = new Vector3(pos.x, 0f, pos.z);
            Line(pos, foot, col, a * 0.5f, a * 0.15f);
            Line(foot - right * (h * 0.3f), foot + right * (h * 0.3f), col, a * 0.35f, a * 0.35f);
        }
    }

    private static readonly Dictionary<ObjectBase, (List<Vector3> pts, int frame)> _flareTracks = new Dictionary<ObjectBase, (List<Vector3>, int)>();

    /// <summary>The game moved the world by delta (Relocation): chaff puff anchors, flare tracks and search-loop starts move with it
    /// (bug list 2026-11-12 #26).</summary>
    internal static void ShiftStored(Vector3 delta)
    {
        if (_puffAt.Count > 0) foreach (GameObject g in new List<GameObject>(_puffAt.Keys)) _puffAt[g] += delta;
        foreach (var tr in _flareTracks.Values) for (int i = 0; i < tr.pts.Count; i++) tr.pts[i] += delta;
        if (_firstLoop.Count > 0) foreach (Torpedo t in new List<Torpedo>(_firstLoop.Keys)) _firstLoop[t] += delta;
        ShiftScans(delta);
    }

    /// <summary>Aircraft bundle (chaff and flare in one game object): Looks.AirBundle with the track of where it has been.</summary>
    private static void AirBundle(Contact c, Vector3 right, Vector3 up, float h, float a, Color col, float strength, float spreadM)
    {
        DebugState.Drawn("airbundle");
        if (!_flareTracks.TryGetValue(c.Obj, out var tr)) tr = (new List<Vector3>(), 0);
        List<Vector3> pts = tr.pts;
        if (pts.Count == 0 || (pts[pts.Count - 1] - c.Pos).magnitude > h * 0.25f) pts.Add(c.Pos);
        if (pts.Count > 80) pts.RemoveAt(0);
        if (_flareTracks.Count > 200) PruneFlares();
        _flareTracks[c.Obj] = (pts, Time.frameCount);
        AirBundleLook(c.Pos, c.Obj.UnityVelocityVector, pts, right, up, h, a, col, strength, spreadM, c.Obj.GetInstanceID());
    }

    /// <summary>An aircraft's chaff / flare bundle along its track (split out 2026-11-10 for the "?" picture).</summary>
    internal static void AirBundleLook(Vector3 pos, Vector3 vel, List<Vector3> track, Vector3 right, Vector3 up, float h, float a, Color col, float strength, float spreadM, int seed)
    {
        float L = Mathf.Max(h * 0.8f, spreadM / (float)Runner.MetersPerUnit * 1.5f);
        Looks.AirBundle(Gl, pos, vel, track, right, up, h, a, col, strength, L, seed, Time.unscaledTime);
    }

    private static void PruneFlares()
    {
        var gone = new List<ObjectBase>();
        foreach (var kv in _flareTracks) if (kv.Key == null || Time.frameCount - kv.Value.frame > 120) gone.Add(kv.Key);
        foreach (ObjectBase o in gone) _flareTracks.Remove(o);
    }

    // ---- capture lines (D) ----

    private static readonly HashSet<ObjectBase> _cmShown = new HashSet<ObjectBase>();

    /// <summary>The countermeasure a weapon's seeker is on (null when none).</summary>
    internal static ObjectBase CapturedBy(WeaponBase w)
    {
        SeekerBase sk = w._seeker;
        ObjectBase o = sk?.getLockedOnCountermeasure();
        if (Runner.IsCountermeasureType(o)) return o;
        o = sk?._lockedOnTarget;
        if (Runner.IsCountermeasureType(o)) return o;
        o = w.CurrentIntendedTargetObject;
        return Runner.IsCountermeasureType(o) ? o : null;
    }

    /// <summary>
    /// A dashed line from each drawn weapon's seeker to the countermeasure it is locked on, with "decoyed" (IR / radar / sonar).
    /// Fair mode: only when the countermeasure itself is drawn (or the weapon is yours). Inside GL.LINES.
    /// </summary>
    private static void CaptureLines(List<Contact> contacts, Camera cam, float wppScale)
    {
        _cmShown.Clear();
        foreach (Contact c in contacts) if (c.IsCountermeasure && c.Obj != null) _cmShown.Add(c.Obj);
        bool everything = Plugin.AllUnits;
        foreach (Contact c in contacts)
        {
            if (!(c.Obj is WeaponBase w) || w == null || c.IsCountermeasure || c.Dead || c.IsBuoy || c.IsMine || c.LabelOnly) continue;
            ObjectBase cm = CapturedBy(w);
            // (strict fair: not your weapon chasing another side's decoy either - the game does not say it was decoyed)
            if (cm == null || cm.IsDestroyed || !(everything || (c.Own && !Plugin.Strict) || _cmShown.Contains(cm))) continue;
            if (!LookSettings.DecoyCaptureLines.Of(Cats.Of(cm))) continue;   // the decoy's countermeasures section
            // another side's weapon in the fair modes: from where it is drawn (its symbol at the map's spot), not its real nose
            Vector3 from = !everything && !c.Own ? c.Pos : Models.NoseOf(w), to = cm.transform.position;
            Dashed(from, to, Style.Spoofed, 0.9f, cam, wppScale, 1.2f, 1);
            Notes.Add((Vector3.Lerp(from, to, 0.5f), DecoyedText(w), Style.Spoofed));
        }
    }

    private static string DecoyedText(WeaponBase w)
    {
        switch (w._seeker?._guidanceType)
        {
            case AmmunitionParameters.GuidanceType.IRHoming:
            case AmmunitionParameters.GuidanceType.TVHoming:
                return S.NoteDecoyedIr.T;
            case AmmunitionParameters.GuidanceType.ActiveSonarHoming:
            case AmmunitionParameters.GuidanceType.PassiveSonarHoming:
            case AmmunitionParameters.GuidanceType.ActivePassiveSonarHoming:
            case AmmunitionParameters.GuidanceType.WakeHoming:
                return S.NoteDecoyedSonar.T;
            default:
                return S.NoteDecoyedRadar.T;
        }
    }
}
