using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorView;

// Sensor View's own optional features built as modules (to-do 74 stage 5, "lego"): they use only the public extension API (the
// canvas, SensorViewInfo) plus the game's own objects, so the API is proven to carry a real feature, and adding a feature means
// adding a module. Registered by Plugin.Init with Extensions.RegisterCore: listed, switched and timed in the Mods tab like any
// module, but not behind the "Mod extensions" master switch; their settings stay Sensor View's own rows (Etc tab). Until
// 2026-11-04 these were SceneSonar.cs (DrawPings) and SceneFire.cs (DrawFires) inside Scene.Draw.

/// <summary>Things the core modules leave out: countermeasures, sea mines, survivors (rafts, ejected crew).</summary>
internal static class CoreFilters
{
    internal static bool Countermeasure(ObjectBase o) =>
        o._type == ObjectBase.ObjectType.Chaff || o._type == ObjectBase.ObjectType.Noisemaker || o._type == ObjectBase.ObjectType.Decoy;

    internal static bool MineOrSurvivor(ObjectBase o)
    {
        var roles = o._obp?._unitRoles;
        if (roles != null && (roles.Contains(ObjectBaseParameters.UnitRoles.SeaMine) || roles.Contains(ObjectBaseParameters.UnitRoles.LifeRaft))) return true;
        return o is Bomb b && b._ap != null && b._ap._subType == Ammunition.Type.Paratrooper;
    }
}

/// <summary>
/// Active sonar pings. The game has no discrete pings (active detection is worked out continuously, Sonar.cs), so the rings are a
/// picture of it: a sphere (cut at the sea surface) leaves the sonar at the speed of sound in water (1500 m/s) and runs to the
/// sonar's active range, once per round trip; while a target the sonar holds (SensorSystem._detectedObjects) is passed, an echo arc
/// comes back from it (only for units whose inside state may be shown). A sonar pings when the game counts it as emitting
/// (Sonar.ActivePingNoiseSL): the unit's active sonars on and the sonar set active; towed / VDS sonars that can transmit; active
/// sonobuoys. Setting: [Display] SonarPings (Etc / Off by default); feature "pings" (a mod may take it over).
/// </summary>
internal sealed class SonarPingsModule : SensorViewModule
{
    private const float SoundUnitsPerSecond = 1500f / GameNumbers.MetresPerUnit;
    private readonly List<SensorSystemSonar> _pingers = new List<SensorSystemSonar>();

    public override string Name => "Sensor View: sonar pings";
    public override string Description => "Sensor View's own sonar pings, built on the extension API (setting: Etc / Sonar pings).";

    public override void Draw(SensorViewCanvas canvas)
    {
        if (!Plugin.ShowPings.Value || !Features.Ours(Feature.Pings)) return;
        Color col = Style.Sonar;
        for (int i = 0; i < canvas.Count; i++)
        {
            ObjectBase obj = canvas.ObjectAt(i);
            if (obj == null || canvas.DeadAt(i) || CoreFilters.Countermeasure(obj) || CoreFilters.MineOrSurvivor(obj)) continue;
            _pingers.Clear();
            CollectPingers(obj, _pingers);
            foreach (SensorSystemSonar s in _pingers) Ping(canvas, s, canvas.InsiderAt(i), col);
        }
    }

    private static void CollectPingers(ObjectBase obj, List<SensorSystemSonar> into)
    {
        if (obj.isUnit())
        {
            if (obj._obp == null || !obj.IsActiveSonarsOn.Value) return;
            foreach (SensorSystemSonar s in obj._obp._activeSonarSystems)
                if (s != null && s._sonar != null && s._sonar.IsActive.Value && s.CanProduceContacts) into.Add(s);
            foreach (SensorSystemSonar s in obj._obp._towedSonarSystems)
                if (s != null && s._sonar != null && s.IsActiveSensor && s._sonar.IsActive.Value && s.CanProduceContacts) into.Add(s);
        }
        else if (obj is Bomb b && b._ap != null && b._ap._subType == Ammunition.Type.Sonobuoy && b._sensors != null)
        {
            foreach (SensorSystem s in b._sensors)
                if (s is SensorSystemSonar sonar && sonar.IsActiveSensor && sonar._sonar != null && sonar._sonar.IsActive.Value) into.Add(sonar);
        }
    }

    private static void Ping(SensorViewCanvas canvas, SensorSystemSonar s, bool echoes, Color col)
    {
        float range = s._sonar._sp._activeRangeInKm * 1000f * GameNumbers.UnitsPerMetre;
        if (range <= 0.05f) return;
        float cycle = 2f * range / SoundUnitsPerSecond + 2f;
        float seed = (s.GetHashCode() & 1023) / 1024f * cycle;
        float t = Mathf.Repeat((float)GameTime.missionElapsedTime + seed, cycle);
        Vector3 at = s.SensorPosition;

        float r = t * SoundUnitsPerSecond;
        if (r < range) Shell(canvas, at, r, col, 0.15f + 0.6f * (1f - r / range));
        if (!echoes || s._detectedObjects == null) return;
        Color echo = Color.Lerp(col, Color.white, 0.45f);
        foreach (ObjectBase o in s._detectedObjects)
        {
            if (o == null || o.IsDestroyed) continue;
            Vector3 op = o.transform.position;
            float d = (op - at).magnitude;
            if (d > range || d < 0.05f) continue;
            float back = t - d / SoundUnitsPerSecond;
            float er = back * SoundUnitsPerSecond;
            if (back <= 0f || er >= d) continue;
            // an arc spreading from the target, facing the sonar, until it gets back there
            Vector3 dir = at - op;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-8f) continue;
            float mid = Mathf.Atan2(dir.z, dir.x);
            float a = 0.25f + 0.65f * (1f - er / d);
            const int steps = 12;
            float span = 30f * Mathf.Deg2Rad;
            Vector3 prev = op + new Vector3(Mathf.Cos(mid - span), 0f, Mathf.Sin(mid - span)) * er;
            for (int k = 1; k <= steps; k++)
            {
                float ang = mid - span + 2f * span * k / steps;
                Vector3 next = op + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * er;
                canvas.Line(prev, next, echo, a);
                prev = next;
            }
        }
    }

    /// <summary>The ping front: a sphere round the sonar cut at the sea surface - rings of latitude, the surface line, meridians below.</summary>
    internal static void Shell(SensorViewCanvas canvas, Vector3 c, float r, Color col, float alpha)
    {
        for (int k = -4; k <= 4; k++)
        {
            float phi = k * 18f * Mathf.Deg2Rad;
            float y = c.y + r * Mathf.Sin(phi);
            if (y > 0f) continue;
            float rr = r * Mathf.Cos(phi);
            if (rr < 1e-4f) continue;
            Ring(canvas, new Vector3(c.x, y, c.z), rr, col, alpha * (k == 0 ? 1f : 0.55f));
        }
        if (c.y < 0f && c.y + r > 0f) Ring(canvas, new Vector3(c.x, 0f, c.z), Mathf.Sqrt(r * r - c.y * c.y), col, alpha);
        const int meridians = 8, segs = 20;
        for (int m = 0; m < meridians; m++)
        {
            float th = m * Mathf.PI * 2f / meridians;
            Vector3 dir = new Vector3(Mathf.Cos(th), 0f, Mathf.Sin(th));
            Vector3 prev = c + Vector3.down * r;
            for (int i = 1; i <= segs; i++)
            {
                float phi = -Mathf.PI * 0.5f + Mathf.PI * i / segs;
                Vector3 next = c + dir * (r * Mathf.Cos(phi)) + Vector3.up * (r * Mathf.Sin(phi));
                if (prev.y <= 0f && next.y <= 0f) canvas.Line(prev, next, col, alpha * 0.4f * canvas.HorizonFade(next));
                else if (prev.y <= 0f)
                {
                    Vector3 cut = Vector3.Lerp(prev, next, prev.y / (prev.y - next.y));
                    canvas.Line(prev, cut, col, alpha * 0.4f * canvas.HorizonFade(cut));
                }
                prev = next;
            }
        }
    }

    /// <summary>A level ring that fades towards the horizon (the canvas's own Ring does not fade).</summary>
    private static void Ring(SensorViewCanvas canvas, Vector3 centre, float radius, Color col, float alpha)
    {
        const int steps = 72;
        Vector3 prev = centre + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float ang = i * Mathf.PI * 2f / steps;
            Vector3 next = centre + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
            canvas.Line(prev, next, col, alpha * canvas.HorizonFade(next));
            prev = next;
        }
    }
}

/// <summary>
/// Fires on board as a column of small squares rising from each burning spot, where the game puts its fire effect: yellow at the
/// base turning red as they rise, shrink and fade; three boxes for a small fire, five for a moderate one, eight for a severe one.
///  - Ships and submarines: each burning compartment (Compartments._currentFires at ObjectBaseParameters._compartmentEffectPositions).
///  - Land units: the game sets fire to each system as it is destroyed (LandUnit._fires, private: one Fire per destroyed system, its
///    effects at the system's fire positions, sized by the system's _currentFire - moderate when it has none) and puts them out 300 s
///    after the whole unit is destroyed. A column at each of those effects.
/// Setting: [Display] Fires (Surface / Ground, Around the ship); feature "fires".
/// </summary>
internal sealed class FiresModule : SensorViewModule
{
    private FieldInfo _landFires, _fireEffects, _fireSystem, _fireCease;
    private bool _landFiresBound;

    public override string Name => "Sensor View: fires";
    public override string Description => "Sensor View's own fires on board, built on the extension API (setting: Fires).";

    public override void Draw(SensorViewCanvas canvas)
    {
        if (!Plugin.ShowFires.Value || !Features.Ours(Feature.Fires) || canvas.Camera == null) return;
        if (Plugin.GameEffectsOverlay.Value) return;   // the game's own fire and smoke shown instead (to-do 35)
        Transform ct = canvas.Camera.transform;
        Vector3 right = ct.right, up = ct.up;
        for (int i = 0; i < canvas.Count; i++)
        {
            ObjectBase obj = canvas.ObjectAt(i);
            if (obj == null || obj is WeaponBase || obj.IsAirUnit || CoreFilters.Countermeasure(obj) || CoreFilters.MineOrSurvivor(obj)) continue;
            // the game's own fire was drawn for it (GameFx, to-do 123): no heat cells on top; they stay where the game has no effect
            if (Scene.GameFiresDrawn.Contains(obj)) continue;
            if (obj is LandUnit lu) { LandFires(canvas, lu, right, up); continue; }
            Compartments comp;
            try { comp = obj.Compartments; } catch (System.Exception e) { Plugin.NoteOnce("heat-compartments", e); continue; }
            Vector3[] spots = obj._obp?._compartmentEffectPositions;
            if (comp?._currentFires == null || spots == null) continue;
            if (obj.transform.position.y < -0.3f) continue;   // the game puts fires out on a boat that has gone under
            int n = Mathf.Min(comp._currentFires.Length, spots.Length);
            for (int f = 0; f < n; f++)
            {
                int boxes = BoxesFor(comp._currentFires[f], 0);
                if (boxes > 0) FireAt(canvas, obj.transform.TransformPoint(spots[f]), boxes, obj.GetInstanceID() * 0.37f + f * 1.7f, right, up);
            }
        }
    }

    private static int BoxesFor(DamageValues.FireType type, int none)
    {
        switch (type)
        {
            case DamageValues.FireType.SelfExtinguishing: return 3;
            case DamageValues.FireType.Moderate: return 5;
            case DamageValues.FireType.Severe: return 8;
            default: return none;
        }
    }

    private void LandFires(SensorViewCanvas canvas, LandUnit lu, Vector3 right, Vector3 up)
    {
        if (!_landFiresBound)
        {
            _landFiresBound = true;
            _landFires = AccessTools.Field(typeof(LandUnit), "_fires");
            System.Type fireType = _landFires != null && _landFires.FieldType.IsGenericType ? _landFires.FieldType.GetGenericArguments()[0] : null;
            if (fireType != null)
            {
                _fireEffects = AccessTools.Field(fireType, "FireEffectGOs");
                _fireSystem = AccessTools.Field(fireType, "System");
                _fireCease = AccessTools.Field(fireType, "ShouldCease");
            }
            if (_landFires == null || _fireEffects == null) Plugin.Log.LogWarning("Land unit fire list not found: installations show no fires.");
        }
        if (_landFires == null || _fireEffects == null) return;
        if (!(_landFires.GetValue(lu) is IList fires) || fires.Count == 0) return;
        int seedBase = lu.GetInstanceID();
        for (int f = 0; f < fires.Count; f++)
        {
            object fire = fires[f];
            if (fire == null) continue;
            if (_fireCease != null && _fireCease.GetValue(fire) is bool cease && cease) continue;
            if (!(_fireEffects.GetValue(fire) is List<GameObject> effects) || effects.Count == 0) continue;
            BaseSystem system = _fireSystem?.GetValue(fire) as BaseSystem;
            int boxes = BoxesFor(system != null ? system._currentFire : DamageValues.FireType.No, 5);
            for (int k = 0; k < effects.Count; k++)
            {
                GameObject go = effects[k];
                if (go != null && go.activeInHierarchy) FireAt(canvas, go.transform.position, boxes, seedBase * 0.37f + f * 1.7f + k * 0.61f, right, up);
            }
        }
    }

    /// <summary>One fire as heat cells (to-do 109; Looks.FireCells). A few pixels far away, ship-sized close up.</summary>
    internal static void FireAt(SensorViewCanvas canvas, Vector3 at, int boxes, float seed, Vector3 right, Vector3 up)
    {
        float px = Scene.Sz(canvas.SymbolPixels, Mathf.Max(canvas.PixelSize(at), 1e-6f));
        float cell = Mathf.Max(px * 0.12f, 0.02f + 0.006f * boxes);
        float rise = Mathf.Max(px * 1.3f, 0.18f + 0.03f * boxes);
        _sink.Canvas = canvas;
        Looks.FireCells(_sink, at, boxes, seed, right, up, cell, rise, Style.Fire, Time.unscaledTime);
    }

    private sealed class CanvasSink : ILookSink
    {
        internal SensorViewCanvas Canvas;
        public void Line(Vector3 a, Vector3 b, Color ca, Color cb) => Canvas.Line(a, b, new Color(ca.r, ca.g, ca.b, 1f), ca.a);
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col) => Canvas.Triangle(a, b, c, col);
    }

    private static readonly CanvasSink _sink = new CanvasSink();
}
