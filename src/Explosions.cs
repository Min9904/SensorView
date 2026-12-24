using System;
using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Blasts as a translucent red sphere that expands to the real blast radius (the game's own impact size: it finds everything inside that
/// sphere) and fades. A warhead the game flags as malfunctioning is drawn small and gray.
/// </summary>
internal static class Explosions
{
    private struct Blast
    {
        internal Vector3 Pos;
        internal float Radius;
        internal float Start;
        internal bool Dud;
        internal bool Splash;   // burst on the sea surface without hitting anything: drawn as a splash, not a fireball
        internal float MinPx;
        internal float Seconds, Opacity;   // its weapon section's "Explosion lasts" / "Explosion opacity" (LookSettings); 0 = the old single values
        internal bool Smoke;    // a gun / CIWS round's burst puff (the game's smoke effect): grey, lingers   // > 0: the on-screen size floor for this burst (CIWS / gun hits on air targets and weapons)
    }

    private static readonly List<Blast> _blasts = new List<Blast>();
    internal static int Count => _blasts.Count;

    /// <summary>The game moved the world by delta (Relocation): the blasts and the recorded end positions move with it.</summary>
    internal static void Shift(Vector3 delta)
    {
        for (int i = 0; i < _blasts.Count; i++) { Blast b = _blasts[i]; b.Pos += delta; _blasts[i] = b; }
        var keys = new List<ObjectBase>(EndPos.Keys);
        foreach (ObjectBase k in keys) EndPos[k] += delta;
    }
    private static Mesh _sphere;
    private static Material _material;
    private static bool _materialTried;

    /// <summary>Where each weapon was at the moment the game destroyed it (WeaponBase.Destruction, else the IsDestroyed flag), for the end marker.</summary>
    internal static readonly Dictionary<ObjectBase, Vector3> EndPos = new Dictionary<ObjectBase, Vector3>();

    internal static void RecordEnd(ObjectBase weapon, Vector3 pos)
    {
        if (!Plugin.EndMarkersBy.On(Cats.Of(weapon)) || float.IsNaN(pos.x) || float.IsNaN(pos.y) || float.IsNaN(pos.z) || EndPos.ContainsKey(weapon)) return;
        if (EndPos.Count >= 2000) EndPos.Clear();   // before adding: the entry just added was cleared too (bug list 2026-11-12 #14)
        EndPos[weapon] = pos;
    }

    /// <summary>Things the game lets fall into the sea that are not munitions: drop tanks, parachuting aircrew, sonobuoys.</summary>
    internal static bool NotAMunition(WeaponBase w)
    {
        return w is Bomb b && b._ap != null && (b._ap._subType == Ammunition.Type.Fueltank || b._ap._subType == Ammunition.Type.Paratrooper
                                                 || b._ap._subType == Ammunition.Type.Sonobuoy);
    }

    /// <summary>Called by the patch on Blastzone.CreateExplosion.</summary>
    internal static void Add(Vector3 pos, float radius, WeaponBase weapon, Projectile shell, ObjectBase hit, bool airburst = false,
                             ObjectBase platform = null)
    {
        // the slot (options menu): the weapon's, else the shell's, else (a CIWS round on a ship, a magazine) the firing unit's guns
        Cat cat = weapon != null ? Cats.Of(weapon) : shell != null ? Cats.Of(shell)
                : platform != null ? Cats.Mount(platform, Role.Gun) : new Cat(Kind.Other, Role.Ssm);
        if (!Runner.Drawing || !Plugin.ExplosionsBy.On(cat) || radius <= 0f || NotAMunition(weapon)) return;
        // fair play: the weapon is yours or tracked, or (shells) the gun that fired it is yours or tracked
        if (Plugin.Fair)
        {
            Taskforce us = Globals._playerTaskforce;
            bool seen = weapon != null
                ? Runner.Visible(weapon) || Runner.Visible(weapon._launchPlatform)
                : shell != null ? shell._taskforce == us || Runner.Visible(shell._launchPlatform)
                : platform != null && (platform._taskforce == us || Runner.Visible(platform));   // CIWS hits: the mount's ship
            if (!seen && !Runner.NearCamera(pos)) return;   // (close to the camera: the game's 3D view shows it too)
        }
        if (Runner.OutOfView(pos)) return;
        _blasts.Add(new Blast
        {
            Pos = pos,
            Radius = radius,
            Start = Time.unscaledTime,
            Dud = weapon != null && weapon._warheadMalfunction,
            Seconds = LookSettings.ExplosionSeconds.Of(cat), Opacity = LookSettings.ExplosionOpacity.Of(cat),
            Splash = !airburst && Plugin.SplashesBy.On(cat) && IsWaterBurst(pos, radius, shell, hit),
        });
        if (_blasts.Count > 200) _blasts.RemoveAt(0);
    }

    // ---- hits on air targets and weapons: the game makes no blast when a CIWS or gun round hits an aircraft or a missile (CIWS.cs
    // ignores air / weapon colliders; WeaponSystemCIWS settles the burst statistically and adds to the target's _ciwsHitsTaken;
    // Projectile.ProcessCollision does the same for shells), so a hit is seen as that counter going up, and a CIWS kill
    // (InterceptAirTarget, CiwsKillPatch) as a bigger burst at the target. Drawing only.
    internal static float HitFlash = 2f / GameNumbers.MetresPerUnit, KillBurst = 6f / GameNumbers.MetresPerUnit;
    private static readonly Dictionary<ObjectBase, int> _hitsSeen = new Dictionary<ObjectBase, int>();
    private static int _pollFrame = -1;

    internal static void PollAirHits()
    {
        if (_pollFrame == Time.frameCount || !Plugin.ExplosionsBy.AnyRole(Role.Gun) || !Singleton<ObjectsManager>.InstanceExists()) return;
        // not polled for a while (view off, explosions off, another mode): hits taken meanwhile are old news - take the counts as they
        // are now, no flash for them (to-do 124 C7: view on gave one flash per unit for every hit while it was off)
        bool resync = _pollFrame < 0 || Time.frameCount - _pollFrame > 5;
        _pollFrame = Time.frameCount;
        List<ObjectBase> all = Singleton<ObjectsManager>.Instance._listOfAllObjects;
        for (int i = 0; i < all.Count; i++)
        {
            ObjectBase o = all[i];
            if (o == null || !(o is WeaponBase || o.IsAirUnit)) continue;
            int hits = o._ciwsHitsTaken;
            if (!_hitsSeen.TryGetValue(o, out int seen))
            {
                _hitsSeen[o] = hits;   // first look (view just switched on, new object): no flash for old hits
                continue;
            }
            if (hits == seen) continue;
            _hitsSeen[o] = hits;
            if (resync) continue;
            if (hits > seen && !o.IsDestroyed) AddHit(o.transform.position, HitFlash * Mathf.Min(3f, Mathf.Sqrt(hits - seen)), o, 7f);
        }
        if (_hitsSeen.Count > 2000 || Time.frameCount % 900 == 0)
        {
            var gone = new List<ObjectBase>();
            foreach (var kv in _hitsSeen) if (kv.Key == null || kv.Key.IsDestroyed) gone.Add(kv.Key);
            foreach (var k in gone) _hitsSeen.Remove(k);
        }
    }

    internal static float PuffRadius = 5f / GameNumbers.MetresPerUnit, RoundSplash = 1.5f / GameNumbers.MetresPerUnit;

    /// <summary>Where the game ends a CIWS / gun round with its own effect: a grey puff in the air, a small splash on the sea.</summary>
    internal static void AddRoundEnd(Vector3 pos, bool sea, ObjectBase platform)
    {
        if (!Runner.Drawing || platform == null || !Plugin.ExplosionsBy.On(Cats.Mount(platform, Role.Gun))) return;   // CIWS rounds: guns
        if (Plugin.Fair && platform._taskforce != Globals._playerTaskforce && !Runner.Visible(platform) && !Runner.NearCamera(pos)) return;
        if (Runner.OutOfView(pos)) return;
        if (sea && !Plugin.SplashesBy.On(Cats.Mount(platform, Role.Gun))) return;
        _blasts.Add(new Blast { Pos = sea ? new Vector3(pos.x, 0f, pos.z) : pos, Radius = sea ? RoundSplash : PuffRadius, Start = Time.unscaledTime,
                                Splash = sea, Smoke = !sea, MinPx = sea ? 5f : 6f,
                                Seconds = LookSettings.ExplosionSeconds.Of(Cats.Mount(platform, Role.Gun)), Opacity = LookSettings.ExplosionOpacity.Of(Cats.Mount(platform, Role.Gun)) });
        if (_blasts.Count > 300) _blasts.RemoveAt(0);
    }

    /// <summary>A CIWS shooting down an air target or a weapon: a bigger burst where it was.</summary>
    internal static void AddKill(ObjectBase target)
    {
        if (target == null || !Runner.Drawing || !Plugin.ExplosionsBy.AnyRole(Role.Gun)) return;   // a CIWS kill: guns (shooter not known here)
        AddHit(target.transform.position, KillBurst, target, 12f);
    }

    private static void AddHit(Vector3 pos, float radius, ObjectBase target, float minPx)
    {
        if (!Runner.Drawing) return;
        if (Plugin.Fair && target._taskforce != Globals._playerTaskforce && !Runner.Visible(target) && !Runner.NearCamera(pos)) return;
        if (Runner.OutOfView(pos)) return;
        _blasts.Add(new Blast { Pos = pos, Radius = radius, Start = Time.unscaledTime, MinPx = minPx });
        if (_blasts.Count > 200) _blasts.RemoveAt(0);
    }

    /// <summary>
    /// Whether a burst is a splash. A gun shell tells the game's own story: it ends on the sea when it was flagged as having hit the
    /// surface (_hitShip) without a vessel's displacement (_hitShipDisplacement is only set by a hit on a vessel or submarine), and it
    /// is cleared when the shell is fired. Reading the position instead (the old way) missed whenever a long time step let the shell
    /// end well below the surface, and called every miss near a ship a hit. Other weapons keep the position test.
    /// </summary>
    private static bool IsWaterBurst(Vector3 pos, float radius, Projectile shell, ObjectBase hit)
    {
        if (shell != null) return hit == null && shell._hitShip && shell._hitShipDisplacement <= 0f;
        return hit == null && pos.y < 0.1f && pos.y > -0.06f && !NearUnit(pos, radius);
    }

    /// <summary>A surface burst within its own blast radius of a ship is a hit on it, not a splash.</summary>
    private static bool NearUnit(Vector3 pos, float radius)
    {
        if (!Singleton<ObjectsManager>.InstanceExists()) return false;
        float reach = Mathf.Max(radius, 0.15f);
        foreach (ObjectBase u in Singleton<ObjectsManager>.Instance._listOfAllUnits)
        {
            if (u == null || u.IsAirUnit) continue;
            Vector3 d = u.transform.position - pos;
            d.y = 0f;
            float size = 0.5f;
            try { if (u.Compartments != null) size = u.Compartments.getBounds().extents.magnitude; } catch (Exception e) { Plugin.NoteOnce("blast-size", e); }
            float r = reach + size;
            if (d.sqrMagnitude < r * r) return true;
        }
        return false;
    }

    internal static void Forget()
    {
        _blasts.Clear();
        _hitsSeen.Clear();
        EndPos.Clear();
        Ends.Forget();
    }

    private static float Progress(Blast b, float duration)
    {
        return Mathf.Clamp01((Time.unscaledTime - b.Start) / duration);
    }

    private static float Eased(float t) => Looks.BlastEase(t);

    /// <summary>
    /// Radius on the screen is never smaller than a few pixels, so a small blast far away is still a visible flash. The floor shrinks with
    /// the blast: a 20 mm round's half-metre impact is a 3 px spark, not the 10 px ball a shell burst gets (a CIWS fires dozens a second).
    /// </summary>
    private static float DrawRadius(Camera cam, Blast b, float eased)
    {
        float depth = Mathf.Max(0.001f, Vector3.Dot(b.Pos - cam.transform.position, cam.transform.forward));
        float perPixel = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight) * depth;
        return Mathf.Max(b.Radius, Scene.Sz(MinPixels(b), perPixel)) * eased;
    }

    internal static float SmokeSeconds = 2.5f, SmokeOpacity = 0.35f;   // real seconds a round's smoke puff lingers
    internal static Color SmokeColor = new Color(0.62f, 0.62f, 0.60f, 1f);

    private const float TinyBlast = 0.004f, ShellBlast = 0.04f;   // world units: a 0.5 m impact (radius), a 5 m one

    private static float MinPixels(Blast b)
    {
        if (b.MinPx > 0f) return b.MinPx;
        return Mathf.Lerp(3f, 10f, Mathf.InverseLerp(TinyBlast, ShellBlast, b.Radius));
    }

    /// <summary>Tiny impacts (CIWS and small guns) flash for a fraction of the time, so a burst reads as sparks instead of a cloud.</summary>
    /// <summary>How long this blast lasts: its section's value, else (CIWS kills, shooter unknown) the old single value.</summary>
    private static float Dur(Blast b) => Mathf.Max(0.2f, b.Seconds > 0f ? b.Seconds : Plugin.ExplosionSeconds.Value);

    private static float LifeOf(Blast b, float duration)
    {
        return duration * Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(TinyBlast, ShellBlast, b.Radius));
    }

    /// <summary>The filled spheres, before the line drawing.</summary>
    internal static void DrawSolids(Camera cam)
    {
        if (!Features.Ours(Feature.Explosions)) return;   // (blasts are still recorded, for a module taking over)
        PollAirHits();
        if (Plugin.GameEffectsOverlay.Value) return;   // the game's own effects shown instead (to-do 35)
        if (_blasts.Count == 0) return;
        if (_material == null)
        {
            if (_materialTried) return;
            _materialTried = true;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null)
            {
                Plugin.Log.LogError("No shader for explosion spheres found.");
                return;
            }
            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _sphere = BuildSphere(20, 14);
        }
        _blasts.RemoveAll(b => Time.unscaledTime - b.Start > (b.Splash ? Dur(b) * 1.5f : b.Smoke ? SmokeSeconds : LifeOf(b, Dur(b))));
        foreach (Blast b in _blasts)
        {
            if (b.Splash) continue;
            float t = Progress(b, b.Smoke ? SmokeSeconds : LifeOf(b, Dur(b)));
            float r = DrawRadius(cam, b, b.Smoke ? Mathf.Min(1f, t * 6f) : Eased(t));
            if (r <= 0f) continue;
            Color c = b.Smoke ? SmokeColor : b.Dud ? Style.Dud : Style.Explosion;
            float alpha = Looks.BlastAlpha(t, b.Smoke ? SmokeOpacity : b.Seconds > 0f ? b.Opacity : Plugin.ExplosionOpacity.Value);
            _material.color = new Color(c.r, c.g, c.b, alpha);
            _material.SetPass(0);
            Graphics.DrawMeshNow(_sphere, Matrix4x4.TRS(b.Pos, Quaternion.identity, Vector3.one * r));
        }
    }

    /// <summary>Splashes: a ring spreading on the sea and a water column falling back. Called inside GL.Begin(GL.LINES).</summary>
    internal static void DrawSplashes(Camera cam)
    {
        if (_blasts.Count == 0 || !Features.Ours(Feature.Explosions) || Plugin.GameEffectsOverlay.Value) return;
        foreach (Blast b in _blasts)
        {
            if (!b.Splash) continue;
            float t = Mathf.Clamp01((Time.unscaledTime - b.Start) / (Dur(b) * 1.5f));
            if (t >= 1f) continue;
            float r = DrawRadius(cam, b, Eased(t)) * 1.4f;
            Looks.Splash(Scene.Gl, new Vector3(b.Pos.x, 0f, b.Pos.z), r, DrawRadius(cam, b, 1f), t, Style.Splash);
        }
    }

    private static Mesh BuildSphere(int segments, int rings)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        Looks.SphereMesh(segments, rings, vertices, triangles);
        var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        return mesh;
    }
}

/// <summary>
/// A gun shell that ends in the air never makes a Blastzone: a timed or proximity fuse that reaches its time with nothing hit just plays
/// the burst effect, and a shell that bursts near (or hits) an aircraft or weapon is settled by ProcessCollision, which sets
/// _createBlastzone = false (the damage is applied there). So any shell that goes ToBeDestroyed without _createBlastzone and without
/// reaching the sea (_hitShip) is an air burst; it is drawn as a sphere of its burst's reach (else the impact size) at its end point.
/// </summary>
[HarmonyPatch(typeof(Projectile), nameof(Projectile.MoveProjectile))]
internal static class AirburstPatch
{
    private static void Prefix(Projectile __instance, out Projectile.State __state)
    {
        __state = __instance.getState();
    }

    private static void Postfix(Projectile __instance, Projectile.State __state, bool ____createBlastzone, Vector3 ____currentPos, Vector3 ____newPos)
    {
        try
        {
            if (__state == Projectile.State.ToBeDestroyed || __instance.getState() != Projectile.State.ToBeDestroyed) return;
            if (____createBlastzone || __instance._hitShip) return;
            AmmunitionParameters pp = __instance._pp;
            if (pp == null) return;
            float radius = pp._fuzeProximityDistance > 0f ? BurstRadius(pp) : pp._impactSizeUnity;
            Explosions.Add(____newPos, radius, null, __instance, null, airburst: true);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("airburst", e);
        }
    }

    /// <summary>How far the burst reaches: game 0.9.3 has its own number for it (AirburstRadiusUnity, twice the fuse distance unless the weapon's file says another); before, it was the fuse distance.</summary>
    private static float BurstRadius(AmmunitionParameters pp)
    {
        try { float r = BurstRadiusNow(pp); if (r > 0f) return r; }
        catch (Exception e) { Plugin.LogOnce("airburst-radius", e); }
        return pp._fuzeProximityDistance;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static float BurstRadiusNow(AmmunitionParameters pp) => pp.AirburstRadiusUnity;
}

/// <summary>
/// Reports every blast the game creates (impact size is the radius of the sphere it searches for victims). While it runs, the blast
/// is the killer of any weapon it destroys (Ends.Push; the kill itself is seen by KillPatch).
/// </summary>
[HarmonyPatch(typeof(Blastzone), nameof(Blastzone.CreateExplosion))]
internal static class BlastPatch
{
    private static void Prefix(WeaponBase ____weapon, Projectile ____projectile, AmmunitionParameters ____ap, out int __state)
    {
        __state = -1;
        try
        {
            if (____weapon != null) __state = Ends.Push(____weapon.ClassNameShort, ____weapon);
            else if (____projectile != null) __state = Ends.Push(null, null, ____projectile._pp);
            else __state = Ends.Push(____ap?._displayedName, null);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("blast-pre", e);
        }
    }

    private static void Postfix(Blastzone __instance, ObjectBase hitObject, Vector3 ____blastPosition, WeaponBase ____weapon, Projectile ____projectile,
                                ObjectBase ____launchPlatform, int __state)
    {
        Ends.Pop(__state);
        try
        {
            Ends.Blast(____weapon, hitObject, ____blastPosition);
            // a blast with no weapon or shell (a CIWS round hitting a ship, a magazine going up): fair mode judges it by its platform
            // a shell on a ship: the game resizes the blast by the ship (Blastzone.Init: under 500 t a fixed 0.06, else half), so the
            // drawn sphere grew and shrank with the target - draw the shell's own impact size instead (user 2026-11-02)
            float size = __instance._impactSizeUnity;
            if (____projectile != null && ____projectile._hitShip && ____projectile._pp != null && ____projectile._pp._impactSizeUnity > 0f)
                size = ____projectile._pp._impactSizeUnity;
            Explosions.Add(____blastPosition, size, ____weapon, ____projectile, hitObject, platform: ____launchPlatform);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("blast", e);
        }
    }
}

/// <summary>
/// Remembers where a weapon was the moment the game destroyed it, so the end marker is drawn there and not at the last frame the view
/// collected it (a frame is hundreds of metres for a fast missile at high time compression). Destruction carries the exact point;
/// the IsDestroyed flag catches the ends that skip it (a bomb or torpedo reaching the sea, running out). Neither method has a
/// try/foreach, so the HarmonyX leave bug does not apply.
/// </summary>
[HarmonyPatch(typeof(WeaponBase), nameof(WeaponBase.Destruction))]
internal static class DestructionPatch
{
    private static void Prefix(WeaponBase __instance, Vector3 position)
    {
        try { if (!__instance.IsDestroyed) Explosions.RecordEnd(__instance, position); }
        catch (Exception e) { Plugin.LogOnce("endpos", e); }
    }
}

[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.IsDestroyed), MethodType.Setter)]
internal static class DestroyedFlagPatch
{
    private static void Prefix(ObjectBase __instance, bool value)
    {
        try { if (value && __instance is WeaponBase) Explosions.RecordEnd(__instance, __instance.transform.position); }
        catch (Exception e) { Plugin.LogOnce("endpos2", e); }
    }
}
