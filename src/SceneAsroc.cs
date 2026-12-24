using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Where an ASROC-type weapon (ASROC, SS-N-15 / 16 ...) really puts its torpedo in the water, simulated with the game's own steps:
/// the ballistic flight (ASROC.performBallisticFlight: x += v dt - g dt^2, gravity re-fitted every 0.5 s with
/// Ballistics.rangeToGravity to land on the intercept point), the release once it is diving more than 5 degrees and within
/// 1.5 x its ground speed + 4.13 units of that point or below 1.36 units (ASROCFlight), 0.2 s more flight, then the torpedo's
/// parachute fall (Torpedo.performTorpedoParachuteDropping: gravity 0.146 units/s^2, damping by ParachuteSlowDown while faster than
/// ParachuteEndVelocity + 15 kt) to the surface.
/// </summary>
internal static partial class Scene
{
    private static readonly List<Vector3> _asrocPath = new List<Vector3>();
    private const float KnotsToUnitsPerSecond = GameNumbers.KnotsToUnits;

    private static void AsrocDrop(ASROC a, Color col, Camera cam, float wppScale)
    {
        if (a._flightStage != WeaponBase.FlightStage.ASROCFlight && a._flightStage != WeaponBase.FlightStage.ASROCSeparation) return;
        float dt = Mathf.Max(0.005f, GameTime.fixedDeltaTime);
        Vector3 pos = a.transform.position;
        Vector3 v = a._velocityVecInUnity;
        if (v.sqrMagnitude < 1e-8f) v = a.transform.forward * a._velocityInUnity;
        Vector3 gravity = a._gravity;
        Vector3 aim = a._estimatedInterceptTargetPosition;
        aim.y = 0f;
        AmmunitionParameters torp = a._weaponInstance?._submunition?._ap;
        float slowDown = torp != null && torp._parachuteSlowDown > 0f ? torp._parachuteSlowDown : 0.985f;
        float endKnots = torp != null && torp._parachuteEndVelocityInKnots > 0f ? torp._parachuteEndVelocityInKnots : 100f;

        _asrocPath.Clear();
        _asrocPath.Add(pos);
        bool released = a._flightStage == WeaponBase.FlightStage.ASROCSeparation;
        float sinceRelease = 0f, sinceFit = 0f;
        Vector3? releaseAt = released ? pos : (Vector3?)null;
        int steps = 0, every = Mathf.Max(1, Mathf.RoundToInt(0.5f / dt));
        // the flight until the torpedo comes off
        while (sinceRelease < 0.2f && steps < 20000 && pos.y > 0f)
        {
            float vh = new Vector2(v.x, v.z).magnitude;
            float pitch = Mathf.Atan2(v.y, Mathf.Max(vh, 1e-5f)) * Mathf.Rad2Deg;
            Vector3 flat = new Vector3(pos.x, 0f, pos.z);
            float toAim = (aim - flat).magnitude;
            if (!released && pitch < -5f && (toAim < 1.5f * vh + 4.1339245f || pos.y < 1.360713f))
            {
                released = true;
                releaseAt = pos;
            }
            if (!released && toAim > 1f && (sinceFit += dt) >= 0.5f)
            {
                sinceFit = 0f;
                float g = Ballistics.rangeToGravity(v.magnitude, toAim, pos.y, pitch);
                if (g > 0f) gravity.y = g;
            }
            Vector3 next = pos + v * dt - gravity * dt * dt;
            v = (next - pos) / dt;
            pos = next;
            if (released) sinceRelease += dt;
            if (++steps % every == 0) _asrocPath.Add(pos);
        }
        _asrocPath.Add(pos);
        int flightPoints = _asrocPath.Count;
        // the parachute fall
        float damp = Mathf.Pow(slowDown, dt / 0.0166667f);
        float speedKnots = v.magnitude / KnotsToUnitsPerSecond;
        for (int i = 0; i < 20000 && pos.y > 0f; i++)
        {
            pos += v * dt;
            v += GameNumbers.Gravity * dt * Vector3.down;
            if (speedKnots > endKnots) v *= damp;
            speedKnots = v.magnitude / KnotsToUnitsPerSecond;
            if (Mathf.Abs(endKnots - speedKnots) < 15f) speedKnots = endKnots;
            if (i % every == 0) _asrocPath.Add(pos);
        }
        Vector3 splash = new Vector3(pos.x, 0f, pos.z);
        _asrocPath.Add(splash);

        for (int i = 1; i < _asrocPath.Count; i++)
        {
            float alpha = i < flightPoints ? 0.5f : 0.75f;
            if (i % 2 == 0 || i >= flightPoints) Line(_asrocPath[i - 1], _asrocPath[i], col, alpha, alpha);
        }
        if (releaseAt.HasValue && a._flightStage == WeaponBase.FlightStage.ASROCFlight)
        {
            Cross(releaseAt.Value, col, 0.7f, cam, wppScale, 3f);
            Notes.Add((releaseAt.Value, S.NoteRelease.T, col));
        }
        Cross(splash, col, 0.9f, cam, wppScale, 5f);
        Notes.Add((splash, string.IsNullOrEmpty(a.ClassNameShort) ? S.NoteSplash.T : S.NoteNamedSplash.F(a.ClassNameShort), col));
        // the area its torpedo will search from there, along the flight heading
        SplashScan(splash, a._velocityVecInUnity.sqrMagnitude > 1e-8f ? a._velocityVecInUnity : a.transform.forward, torp, SonarColor, cam, wppScale);
    }

    /// <summary>A torpedo already under its parachute: the rest of its fall to the surface.</summary>
    private static void ParachuteFall(Torpedo t, Color col, Camera cam, float wppScale)
    {
        if (t._ap == null || !(t._flightStage == WeaponBase.FlightStage.TorpedoParachuteDropping || t._flightStage == WeaponBase.FlightStage.TorpedoParachuteEject
                                || t._flightStage == WeaponBase.FlightStage.TorpedoDropping)) return;
        float dt = Mathf.Max(0.005f, GameTime.fixedDeltaTime);
        Vector3 pos = t.transform.position, v = t._velocityVecInUnity;
        if (pos.y <= 0f) return;
        float slowDown = t._ap._parachuteSlowDown > 0f ? t._ap._parachuteSlowDown : 0.985f;
        float endKnots = t._ap._parachuteEndVelocityInKnots > 0f ? t._ap._parachuteEndVelocityInKnots : 100f;
        float damp = Mathf.Pow(slowDown, dt / 0.0166667f);
        float speedKnots = t._velocityInKnots;
        Vector3 prev = pos;
        for (int i = 0; i < 20000 && pos.y > 0f; i++)
        {
            pos += v * dt;
            v += GameNumbers.Gravity * dt * Vector3.down;
            if (speedKnots > endKnots) v *= damp;
            speedKnots = v.magnitude / KnotsToUnitsPerSecond;
            if (Mathf.Abs(endKnots - speedKnots) < 15f) speedKnots = endKnots;
        }
        Vector3 splash = new Vector3(pos.x, 0f, pos.z);
        Line(prev, splash, col, 0.75f, 0.75f);
        Cross(splash, col, 0.9f, cam, wppScale, 5f);
        Notes.Add((splash, S.NoteSplash.T, col));
        // the area it will search from there (as shown while the ASROC flew), along its drift, else the way it points
        Vector3 drift = t._velocityVecInUnity;
        drift.y = 0f;
        if (drift.sqrMagnitude < 1e-8f) drift = t.transform.forward;
        SplashScan(splash, drift, t._ap, SonarColor, cam, wppScale);
    }
}
