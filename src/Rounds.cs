using System;
using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Gun shells (the game's ProjectileManager list; since 2026-11-02 the game's own tracer mesh, read and drawn as the CIWS game tracers
/// are, GameShell) and CIWS rounds (each CIWS keeps a list of simulated tracer rounds, one per burst slice) drawn as bright streaks with a
/// hot head; CIWS rounds of one mount are also joined by a faint line so the stream reads.
/// </summary>
internal static class Rounds
{
    private static AccessTools.FieldRef<Projectile, Vector3> _currentPos, _lastPos;
    private static AccessTools.FieldRef<CIWS, List<CIWS.Tracer>> _tracers;
    private static bool _bound, _broken;

    private static bool Bind()
    {
        if (_bound) return !_broken;
        _bound = true;
        try
        {
            _currentPos = AccessTools.FieldRefAccess<Projectile, Vector3>("_currentPos");
            _lastPos = AccessTools.FieldRefAccess<Projectile, Vector3>("_lastPos");
            _tracers = AccessTools.FieldRefAccess<CIWS, List<CIWS.Tracer>>("_tracerPositions");
            _streamPS = AccessTools.FieldRefAccess<CIWS, ParticleSystem>("_tracersStreamPS");
        }
        catch (Exception e)
        {
            _broken = true;
            Plugin.Log.LogError("Rounds: game fields not found, shells and CIWS rounds are not drawn: " + e.Message);
        }
        return !_broken;
    }

    /// <summary>Called between GL.Begin(GL.LINES) and GL.End with the line material set.</summary>
    internal static void Draw(Camera cam)
    {
        ShellCount = 0;
        if (!Plugin.RoundsBy.Any || !Features.Ours(Feature.Rounds) || !Bind()) return;
        bool everything = Plugin.AllUnits;
        Taskforce us = Globals._playerTaskforce;
        Vector3 camPos = cam.transform.position, fwd = cam.transform.forward, right = cam.transform.right;
        float wppScale = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight);

        if (Singleton<ProjectileManager>.InstanceExists())
        {
            _aimed.Clear();
            _lasers.Clear();
            List<Projectile> shells = Singleton<ProjectileManager>.Instance._activeProjectiles;
            for (int i = 0; i < shells.Count; i++)
            {
                Projectile p = shells[i];
                if (p == null || p.getState() != Projectile.State.Traveling) continue;
                Cat pc = Cats.Of(p);   // the guns group of the firing unit kind (options menu)
                if (!Plugin.RoundsBy.On(pc)) continue;
                bool insider = everything || p._taskforce == us;
                Vector3 cur = _currentPos(p);
                // (fair modes: another side's rounds close to the camera too - the game's 3D view shows them there)
                if (!insider && !Runner.Visible(p._launchPlatform) && !Runner.NearCamera(cur)) continue;
                if (Runner.HideOurs && Runner.OursOrAlly(p._launchPlatform)) continue;   // strict, spectating an outsider
                if (Truth.LaserRounds(p._pp)) { LaserShot(p, camPos, fwd, right, wppScale); continue; }
                float size = SizeOf(p);
                Color col = IsGuided(p) ? Style.GuidedShell : Style.Shell;
                GameShell(p, cur, cur - _lastPos(p), IsGuided(p), camPos, fwd, right, wppScale);
                // where the gun laid this round (one cross per gun): against the splashes this shows the spread; none for a
                // fast-firing gun (anti-air autocannons, [Display] FastGunRpm and up): its stream shows where it fires
                bool fast = p._vwp != null && p._vwp._fireRatePerMinute >= LookSettings.FastGunRpm.Of(pc);
                if ((p._taskforce == us || ViewRules.Systems) && !fast && M.GunCross.Value && p._ws != null && _aimed.Add(p._ws))
                {
                    GeoPosition g = p._projectileAimGeoPosition;
                    if (!double.IsNaN(g._latitude) && !(g._latitude == 0.0 && g._longitude == 0.0))
                        AimCross(g.ToUnity(), col, camPos, fwd, right, wppScale);
                }
            }
        }

        if (!Singleton<ObjectsManager>.InstanceExists() || !Plugin.RoundsBy.AnyRole(Role.Gun)) return;   // CIWS rounds: guns
        bool game = Plugin.CiwsGameTracers.Value;
        List<ObjectBase> units = Singleton<ObjectsManager>.Instance._listOfAllUnits;
        for (int u = 0; u < units.Count; u++)
        {
            ObjectBase unit = units[u];
            if (unit == null || unit._obp == null || unit._obp._ciwsWeapons.Count == 0) continue;
            if (!everything && !Runner.Visible(unit) && !Runner.NearCamera(unit.transform.position)) continue;
            if (Runner.HideOurs && Runner.OursOrAlly(unit)) continue;   // strict, spectating an outsider
            if (!Plugin.RoundsBy.On(Cats.Mount(unit, Role.Gun))) continue;   // this unit kind's gun rounds (options menu)
            foreach (WeaponSystemCIWS ws in unit._obp._ciwsWeapons)
            {
                CIWS ciws = ws?._ciws;
                if (ciws == null) continue;
                // (the CIWS aim point is no longer drawn, user 2026-10-29: the rounds show where it fires)
                if (game)
                {
                    GameParticles(ciws, camPos, fwd, right, wppScale);
                    continue;
                }
                // a knocked-out mount (or a sub diving) is no longer updated by the game (WeaponSystemCIWS.OnFixedUpdate returns before
                // _vwp._mount.update), so its rounds would hang frozen in the air: none from it; and none older than the game's own round
                // life (_projectileLifeTime), in case a list stops being updated some other way
                if (ws.Inoperable.Value) continue;
                List<CIWS.Tracer> tracers = _tracers(ciws);
                if (tracers == null || tracers.Count == 0) continue;
                double now = GameTime.missionElapsedTime;
                for (int t = 0; t < tracers.Count; t++)
                {
                    CIWS.Tracer tr = tracers[t];
                    if (now - tr._birthTime > ws._projectileLifeTime) continue;
                    Tracer(tr._pos, tr._vel * 0.09f, Style.Ciws, camPos, fwd, right, wppScale);
                }
            }
        }
    }

    // ---- CIWS / aircraft-gun tracers: the game's own particles ---------------------------------------------------------------------
    // The game draws a mount's tracers with the "Tracers" ParticleSystem of its effect (CIWS._tracersStreamPS; speed, gravity,
    // emission rate, lifetime, inherited speed set in CIWS.setMuzzleVelocity / startFire; colour, size, spread and streak length come
    // from the effect asset, not the code). The sensor view's camera draws nothing of the scene, so the live particles are read
    // (ParticleSystem.GetParticles) and drawn as lines: their own position, velocity, colour and size, and for a stretched-billboard
    // renderer the game's own streak length (lengthScale x size + velocityScale x speed). Drawing only; nothing of the system is changed.

    private static AccessTools.FieldRef<CIWS, ParticleSystem> _streamPS;
    private static ParticleSystem.Particle[] _particles = new ParticleSystem.Particle[256];

    internal static void Forget()
    {
        _shellLooks.Clear();
        _aimed.Clear();
        _glows.Clear();
    }

    private static void GameParticles(CIWS ciws, Vector3 camPos, Vector3 fwd, Vector3 right, float wppScale)
    {
        ParticleSystem ps = _streamPS?.Invoke(ciws);
        if (ps == null) return;
        DrawSystem(ps, camPos, fwd, right, wppScale);
        // to-do 92: rounds that bounce off the sea - the stream's collision sub-emitters named "...ricochet..." (the game turns them on in
        // CIWS.startFire ~line 415) - drawn the same way
        try
        {
            ParticleSystem.SubEmittersModule subs = ps.subEmitters;
            if (!subs.enabled) return;
            for (int i = 0; i < subs.subEmittersCount; i++)
            {
                if (subs.GetSubEmitterType(i) != ParticleSystemSubEmitterType.Collision) continue;
                ParticleSystem rs = subs.GetSubEmitterSystem(i);
                if (rs == null || rs.name.IndexOf("ricochet", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                DrawSystem(rs, camPos, fwd, right, wppScale);
            }
        }
        catch (System.Exception e) { Plugin.LogOnce("ciws-ricochet", e); }
    }

    private static void DrawSystem(ParticleSystem ps, Vector3 camPos, Vector3 fwd, Vector3 right, float wppScale)
    {
        // no camera sees the scene in the sensor view, and Unity may pause a system nobody sees: keep it simulating (it only changes
        // what the system does off-screen; the normal view sees the same particles)
        if (!Plugin.HybridView.Value) Runner.KeepSimulating(ps);
        if (ps.particleCount == 0) return;
        if (_particles.Length < ps.particleCount) _particles = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(ps.particleCount)];
        int n = ps.GetParticles(_particles);
        ParticleSystem.MainModule main = ps.main;
        Transform space = main.simulationSpace == ParticleSystemSimulationSpace.Local ? ps.transform
                        : main.simulationSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null;
        var rend = ps.GetComponent<ParticleSystemRenderer>();
        bool stretch = rend != null && rend.renderMode == ParticleSystemRenderMode.Stretch;
        float lengthScale = stretch ? rend.lengthScale : 0f, velocityScale = stretch ? rend.velocityScale : 0f;
        for (int i = 0; i < n; i++)
        {
            ParticleSystem.Particle p = _particles[i];
            Vector3 pos = space != null ? space.TransformPoint(p.position) : p.position;
            Vector3 vel = space != null ? space.TransformVector(p.totalVelocity) : p.totalVelocity;
            float size = p.GetCurrentSize(ps);
            float speed = vel.magnitude;
            float len = stretch ? lengthScale * size + velocityScale * speed : size;
            QueueGameTracer(pos, speed > 1e-6f ? vel / speed : -right, len, size, p.GetCurrentColor(ps), camPos, fwd, right, wppScale);
        }
    }

    internal static void QueueGameTracer(Vector3 pos, Vector3 dir, float len, float size, Color col,
                                        Vector3 camPos, Vector3 fwd, Vector3 right, float wppScale)
    {
        if (col.a <= 0.01f) return;
        // Brighter than the game's: toward white and more opaque by CiwsTracerBrightness.
        float bright = Mathf.Max(0f, Plugin.CiwsTracerBrightness.Value);
        if (bright != 1f)
        {
            float a = Mathf.Clamp01(col.a * bright);
            col = Color.Lerp(col, Color.white, Mathf.Clamp01(0.25f * (bright - 1f)));
            col.a = a;
        }
        float k = Mathf.Max(0.1f, Plugin.CiwsTracerScale.Value);
        GameParticle(pos, dir, len, size * k, k, col, camPos, fwd, right, wppScale);
    }

    /// <summary>
    /// One game tracer particle as the game draws it: a stretched soft glow (a round glow texture stretched along the velocity,
    /// trailing behind the particle: compared in game 2026-10-29), so an ellipse with rounded, fading ends; across it a near-white core, the tracer's colour, then
    /// transparent at the edge. Width = its size x CiwsTracerScale (at least 1.5 px x scale); length = the game's own streak length.
    /// Queued here (the line pass is open) and filled as triangles by DrawTracers.
    /// </summary>
    private static void GameParticle(Vector3 head, Vector3 dir, float len, float width, float k, Color col, Vector3 camPos, Vector3 fwd, Vector3 right, float wppScale)
    {
        float depth = Vector3.Dot(head - camPos, fwd);
        if (depth <= 0.001f) return;
        if (Runner.OutOfView(head)) return;
        float px = wppScale * depth;
        Vector3 side = Vector3.Cross(fwd, dir);
        side = side.sqrMagnitude > 1e-8f ? side.normalized : right;
        _glows.Add(new Glow { Pos = head, Dir = dir, Side = side, Len = Mathf.Max(len, 4f * px), Half = 0.5f * Mathf.Max(width, 1.5f * k * px), Col = col });
    }

    // ---- gun shells: the game's own tracer mesh ---------------------------------------------------------------------------------------
    // The game draws a shell as one small mesh (ammunition ini [Models]: ResourcesRoot shells_tracer_new, ResourcesMesh shell_tiny /
    // small / medium / large, ResourcesMaterial shell_mat_red / dark_red / yellow / green ...; ResourceLoader.loadProjectileResource),
    // never scaled or stretched in flight. Like the CIWS tracers, the live mesh is read - its material's colour, its size along and
    // across its length (mesh bounds x the object's scale) - and drawn as the same soft glow, centred where the mesh is, along the
    // shell's flight; CiwsTracerScale / CiwsTracerBrightness apply the same. A guided shell keeps the view's guided-shell colour.

    private sealed class ShellLook
    {
        internal Renderer Rend;
        internal Color Col;
        internal float Len, Width;
        internal bool Ok;
    }

    internal static int ShellCount;   // shells drawn last frame (performance line)

    private static readonly Dictionary<GameObject, ShellLook> _shellLooks = new Dictionary<GameObject, ShellLook>();
    private static readonly HashSet<string> _shellLogged = new HashSet<string>();
    private static readonly Color PlainShell = new Color(1f, 0.85f, 0.3f, 1f);   // a shell whose colour the game does not tell
    private static readonly string[] _colourProps = { "_TintColor", "_EmissionColor", "_EmissiveColor", "_BaseColor", "_Color", "_MainColor" };

    private static ShellLook LookOf(Projectile p)
    {
        GameObject go = p._projectileInstance?._mainMesh;
        if (go == null) return null;
        if (_shellLooks.TryGetValue(go, out ShellLook look) && look.Rend != null) return look;
        if (_shellLooks.Count > 4000) _shellLooks.Clear();
        look = new ShellLook();
        _shellLooks[go] = look;
        look.Rend = go.GetComponent<Renderer>();
        MeshFilter mf = go.GetComponent<MeshFilter>();
        Material mat = look.Rend != null ? look.Rend.sharedMaterial : null;
        if (look.Rend == null || mf == null || mf.sharedMesh == null || mat == null) return look;
        Vector3 size = Vector3.Scale(mf.sharedMesh.bounds.size, go.transform.lossyScale);
        size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
        look.Len = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
        look.Width = size.x + size.y + size.z - look.Len - Mathf.Min(size.x, Mathf.Min(size.y, size.z));   // the middle one
        string prop = null;
        foreach (string name in _colourProps)
            if (mat.HasProperty(name)) { prop = name; break; }
        // the game's shell shader (Nils/Effects/MeshLights) uses none of those names: take the shader's own first colour property
        var colours = new List<string>();
        Shader sh = mat.shader;
        if (sh != null)
            for (int i = 0; i < sh.GetPropertyCount(); i++)
                if (sh.GetPropertyType(i) == UnityEngine.Rendering.ShaderPropertyType.Color) colours.Add(sh.GetPropertyName(i));
        if (prop == null && colours.Count > 0) prop = colours[0];
        Color c = prop != null ? mat.GetColor(prop) : ColourFromName(mat.name, out prop);
        // an HDR emission colour: brought back into 0..1 keeping its hue
        float peak = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
        if (peak > 1f) { c.r /= peak; c.g /= peak; c.b /= peak; }
        if (c.a <= 0.01f || prop == "_EmissionColor" || prop == "_EmissiveColor") c.a = 1f;
        look.Col = c;
        look.Ok = look.Len > 0f;
        string key = p._pp?._ammunitionFileName ?? go.name;
        if (_shellLogged.Add(key))
            Plugin.Log.LogInfo($"Shell look {key}: mesh {mf.sharedMesh.name}, material {mat.name} ({mat.shader?.name}), colour {prop ?? "none"} = {c} (colour properties: {(colours.Count == 0 ? "none" : string.Join(", ", colours))}), " +
                $"length {look.Len * Runner.MetersPerUnit:F2} m, width {look.Width * Runner.MetersPerUnit:F2} m");
        return look;
    }

    /// <summary>
    /// The game's shell shader (Nils/Effects/MeshLights) has no colour property - the colour is baked into the material, whose name
    /// says it (shell_mat_red / dark_red / yellow / green, shell_tracer_yellow ...): taken from the name, else the view's shell colour.
    /// </summary>
    private static Color ColourFromName(string name, out string how)
    {
        string n = (name ?? "").ToLowerInvariant();
        how = "name";
        if (n.Contains("dark_red")) return new Color(0.75f, 0.18f, 0.12f, 1f);
        if (n.Contains("red")) return new Color(1f, 0.32f, 0.2f, 1f);
        if (n.Contains("yellow")) return new Color(1f, 0.85f, 0.3f, 1f);
        if (n.Contains("green")) return new Color(0.45f, 1f, 0.45f, 1f);
        if (n.Contains("white")) return new Color(1f, 1f, 0.95f, 1f);
        if (n.Contains("blue")) return new Color(0.45f, 0.7f, 1f, 1f);
        if (n.Contains("orange")) return new Color(1f, 0.6f, 0.2f, 1f);
        how = null;
        return PlainShell;
    }

    private static readonly HashSet<object> _lasers = new HashSet<object>();
    private static readonly List<(Vector3 from, Vector3 to, Vector3 sideFrom, Vector3 sideTo)> _beams = new List<(Vector3, Vector3, Vector3, Vector3)>();

    /// <summary>A laser weapon is a gun with very fast rounds to the game (Euromod's HELIOS): one beam from the gun to where it aims, while any of its rounds is on the way.</summary>
    private static void LaserShot(Projectile p, Vector3 camPos, Vector3 fwd, Vector3 right, float wppScale)
    {
        if (p._ws == null || !_lasers.Add(p._ws)) return;
        List<GunBarrel> barrels = (p._ws as WeaponSystemGun)?._barrels;
        GameObject gun = barrels != null && barrels.Count > 0 ? barrels[0]._gunObject : null;
        Vector3 from = gun != null ? gun.transform.position : p._launchPlatform != null ? p._launchPlatform.transform.position : _currentPos(p);
        Vector3 to = p._targetObject != null && !p._targetObject.IsDestroyed ? p._targetObject.transform.position : p._projectileAimGeoPosition.ToUnity(), way = to - from;
        float len = way.magnitude;
        if (len < 1e-3f || float.IsNaN(len)) return;
        DebugState.Drawn("laser.weapon");
        // equally bright from end to end (a tracer's streak fades towards its tail): what is behind the camera is cut off, each end as wide as it has to be there
        float a = Vector3.Dot(from - camPos, fwd), b = Vector3.Dot(to - camPos, fwd);
        const float near = 0.02f;
        if (a < near && b < near) return;
        if (a < near) { from = Vector3.Lerp(from, to, (near - a) / (b - a)); a = near; }
        if (b < near) { to = Vector3.Lerp(to, from, (near - b) / (a - b)); b = near; }
        Vector3 side = Vector3.Cross(way, (from + to) * 0.5f - camPos);
        side = side.sqrMagnitude > 1e-12f ? side.normalized : right;
        float radius = Plugin.LaserRadiusM.Value / GameNumbers.MetresPerUnit, least = Mathf.Max(2f, Plugin.LaserMinWidthPx.Value) * wppScale;
        _beams.Add((from, to, side * Mathf.Max(radius, least * a), side * Mathf.Max(radius, least * b)));
    }

    private static void GameShell(Projectile p, Vector3 cur, Vector3 step, bool guided, Vector3 camPos, Vector3 fwd, Vector3 right, float wppScale)
    {
        ShellCount++;
        ShellLook look = LookOf(p);
        float stepLen = step.magnitude;
        Vector3 dir = stepLen > 1e-6f ? step / stepLen : (look?.Rend != null ? look.Rend.transform.forward : -right);
        float k = Mathf.Max(0.1f, Plugin.CiwsTracerScale.Value);
        if (look == null || !look.Ok)
        {
            // no mesh to read (a shell with no [Models] is a plain sphere): a round glow at the shell
            float px = wppScale * Mathf.Max(0.001f, Vector3.Dot(cur - camPos, fwd));
            GameParticle(cur, dir, 3f * px * k, 3f * px * k, k, PlainShell, camPos, fwd, right, wppScale);
            return;
        }
        // the game's own colour, guided or not (user 2026-12-24: "back to vanilla"; until then Sensor View's yellow and red, which the aim crosses keep)
        Color col = look.Col;
        float bright = Mathf.Max(0f, Plugin.CiwsTracerBrightness.Value);
        if (bright != 1f)
        {
            float a = Mathf.Clamp01(col.a * bright);
            col = Color.Lerp(col, Color.white, Mathf.Clamp01(0.25f * (bright - 1f)));
            col.a = a;
        }
        // 15 % smaller than the game's mesh (user 2026-11-02: "the shells needs to be scaled bit smaller, like 15%")
        const float shrink = 0.85f;
        Vector3 centre = look.Rend.bounds.center;
        float len = look.Len * k * shrink;
        GameParticle(centre + dir * (0.5f * len), dir, len, look.Width * k * shrink, k * shrink, col, camPos, fwd, right, wppScale);
    }

    private struct Glow
    {
        internal Vector3 Pos, Dir, Side;
        internal float Len, Half;
        internal Color Col;
    }

    private static readonly List<Glow> _glows = new List<Glow>();
    private const int GlowSteps = 10;   // segments along a tracer

    /// <summary>Fills the tracers queued this frame (call outside GL.Begin with the line material set).</summary>
    internal static void DrawTracers()
    {
        List<Glow> glows = _glows;
        if (glows.Count == 0 && _beams.Count == 0) return;
        GL.Begin(GL.TRIANGLES);
        try
        {
            foreach (Glow g in glows) Looks.Tracer(GlTriangles, g.Pos, g.Dir, g.Side, g.Len, g.Half, g.Col, GlowSteps);
            Color hot = Color.Lerp(Style.Laser, Color.white, 0.7f), rim = Style.Laser, none = Style.Laser;
            rim.a = 0.75f; none.a = 0f;
            foreach (var (from, to, w0, w1) in _beams)
                for (int s = -1; s <= 1; s += 2)
                {
                    // a bright core, the laser's colour round it, fading outwards
                    Strip(from, to, default, default, w0 * (0.35f * s), w1 * (0.35f * s), hot, hot);
                    Strip(from, to, w0 * (0.35f * s), w1 * (0.35f * s), w0 * s, w1 * s, rim, rim);
                    Strip(from, to, w0 * s, w1 * s, w0 * (3f * s), w1 * (3f * s), new Color(rim.r, rim.g, rim.b, 0.35f), none);
                }
        }
        finally { GL.End(); glows.Clear(); _beams.Clear(); }
    }

    /// <summary>A band along from - to, between two distances from its middle line.</summary>
    private static void Strip(Vector3 from, Vector3 to, Vector3 in0, Vector3 in1, Vector3 out0, Vector3 out1, Color inner, Color outer)
    {
        GlTriangles.TriV(from + in0, inner, from + out0, outer, to + out1, outer);
        GlTriangles.TriV(from + in0, inner, to + out1, outer, to + in1, inner);
    }

    /// <summary>Triangles straight into an open GL.TRIANGLES pass (lines are not drawn there).</summary>
    private sealed class GlTris : ILookFill
    {
        public void Line(Vector3 a, Vector3 b, Color ca, Color cb) { }
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col) => TriV(a, col, b, col, c, col);
        public void TriV(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc)
        {
            GL.Color(ca); GL.Vertex(a); GL.Color(cb); GL.Vertex(b); GL.Color(cc); GL.Vertex(c);
        }
    }

    private static readonly ILookFill GlTriangles = new GlTris();

    /// <summary>
    /// How big a shell is drawn, by its calibre: the game gives shells no calibre, but their mass (ammunition ini [General] Mass) grows
    /// with its cube, so calibre ~ mass^(1/3); the size follows the square root of the calibre (mass^(1/6)) so a 406 mm shell does not
    /// dwarf the view. 1 = a 76 mm shell (12 kg); 20 mm ~0.55, 40 mm ~0.75, 127 mm ~1.2, 406 mm ~2. No mass: 1. All of it x 0.8
    /// (every shell 20 % smaller, user 2026-10-30).
    /// </summary>
    private static float SizeOf(Projectile p)
    {
        const float overall = 0.8f;
        float kg = p._pp != null ? p._pp._massInKg : 0f;
        if (!(kg > 0f)) return overall;
        return overall * Mathf.Clamp(Mathf.Pow(kg / 12f, 1f / 6f), 0.5f, 2.5f);
    }

    /// <summary>
    /// A guided shell: laser-guided (the game's Projectile._isLaserGuided, set when it is fired with a designator on the target) or
    /// radio-command from the Guided Shells mod (its public GuidedShells.Api.IsGuided, found by name: nothing needed without it).
    /// </summary>
    private static bool IsGuided(Projectile p)
    {
        if (p._isLaserGuided) return true;
        if (p._pp != null && p._pp._guidanceType != AmmunitionParameters.GuidanceType.None) return true;   // any guided shell type
        if (!Plugin.CompatGuidedShells.Value) return false;
        if (_rcGuided == null && Time.frameCount >= _rcLookupFrame)
        {
            _rcLookupFrame = Time.frameCount + 600;   // not there (yet): look again in ~10 s
            try
            {
                var m = AccessTools.TypeByName("GuidedShells.Api")?.GetMethod("IsGuided", new[] { typeof(Projectile) });
                if (m != null) _rcGuided = (Func<Projectile, bool>)Delegate.CreateDelegate(typeof(Func<Projectile, bool>), m);
            }
            catch (Exception e) { Plugin.LogOnce("guided-shells-api", e); }
        }
        if (_rcGuided == null) return false;
        try { return _rcGuided(p); }
        catch (Exception e) { Plugin.LogOnce("guided-shells-call", e); _rcGuided = null; _rcLookupFrame = int.MaxValue; return false; }
    }

    private static Func<Projectile, bool> _rcGuided;
    private static int _rcLookupFrame;

    /// <summary>
    /// A CIWS round: a thin tracer line, fading in from its tail, at least 15 px long, with a small hot head; a second line one pixel
    /// to the side at half strength makes it read about 1.5 px thick (1.5x the old 1 px x 10 px dash, 2026-10-26). (Each game "tracer"
    /// is a burst slice, so the head is kept small: a stream of them must read as dashes, not blobs.)
    /// </summary>
    internal static void Tracer(Vector3 head, Vector3 back, Color col, Vector3 camPos, Vector3 fwd, Vector3 right, float wppScale)
    {
        float depth = Vector3.Dot(head - camPos, fwd);
        if (depth <= 0.001f) return;
        if (Runner.OutOfView(head)) return;
        float px = wppScale * depth;
        float len = back.magnitude;
        Vector3 dir = len > 1e-6f ? back / len : -right;
        Vector3 tail = head - dir * Mathf.Max(len, 15f * px);
        Color tailCol = col;
        tailCol.a = 0f;
        Color headCol = Color.Lerp(col, Color.white, 0.5f);
        headCol.a = 1f;
        Seg(tail, head, tailCol, headCol);
        // the half-strength second line, one pixel across the streak as seen on the screen
        Vector3 side = Vector3.Cross(fwd, dir);
        side = side.sqrMagnitude > 1e-8f ? side.normalized * px : right * px;
        Color headHalf = headCol;
        headHalf.a = 0.5f;
        Seg(tail + side, head + side, tailCol, headHalf);
    }

    private static readonly HashSet<WeaponSystem> _aimed = new HashSet<WeaponSystem>();

    /// <summary>A small open crosshair (four ticks around a gap) at an aim point.</summary>
    internal static void AimCross(Vector3 p, Color col, Vector3 camPos, Vector3 fwd, Vector3 right, float wppScale)
    {
        float depth = Vector3.Dot(p - camPos, fwd);
        if (depth <= 0.001f) return;
        float px = Scene.Sz(1f, wppScale * depth);   // to-do 107: the cross keeps a real size with FixedSizes
        Vector3 up = Vector3.Cross(fwd, right).normalized;
        Color c = col;
        c.a = 0.85f;
        Vector3 r = right * px, u = up * px;
        Seg(p + r * 3f, p + r * 8f, c, c);
        Seg(p - r * 3f, p - r * 8f, c, c);
        Seg(p + u * 3f, p + u * 8f, c, c);
        Seg(p - u * 3f, p - u * 8f, c, c);
    }

    private static void Seg(Vector3 a, Vector3 b, Color ca, Color cb)
    {
        GL.Color(ca);
        GL.Vertex(a);
        GL.Color(cb);
        GL.Vertex(b);
    }
}

/// <summary>
/// The game's own CIWS / aircraft-gun round effects: while CIWS.update runs, every EffectsManager.spawnEffect it makes is a round's
/// end - _hitDefaultExplosionEffect where a round reaches its max range in the air (the dark smoke puffs) or hits land, and
/// _hitWaterSplashEffect where it meets the sea (CIWS.update / ProcessCollision). Those spots are drawn as grey puffs and splashes.
/// Neither patched method has a try/foreach (HarmonyX leave bug does not apply).
/// </summary>
[HarmonyPatch(typeof(CIWS), nameof(CIWS.update))]
internal static class CiwsUpdatePatch
{
    private static CIWS _current;
    private static int _frame = -1;
    // stamped with the frame: if CIWS.update throws, the Postfix does not run and Current would stay set for every later effect
    // (bug list 2026-11-12 #27). A Finalizer would put a try round CIWS.update (HarmonyX leave bug), so the frame stamp instead.
    internal static CIWS Current => _frame == Time.frameCount ? _current : null;
    private static void Prefix(CIWS __instance) { _current = __instance; _frame = Time.frameCount; }
    private static void Postfix() { _current = null; _frame = -1; }
}

[HarmonyPatch(typeof(EffectsManager), nameof(EffectsManager.spawnEffect))]
internal static class CiwsEffectPatch
{
    private static AccessTools.FieldRef<CIWS, WeaponSystemCIWS> _system;
    private static bool _bound;

    private static void Prefix(EffectParameters ep)
    {
        CIWS ciws = CiwsUpdatePatch.Current;
        if (ciws == null || ep == null || ep._effect == null) return;
        try
        {
            if (!_bound)
            {
                _bound = true;
                _system = AccessTools.FieldRefAccess<CIWS, WeaponSystemCIWS>("_baseSystem");
            }
            WeaponSystemCIWS ws = _system?.Invoke(ciws);
            AmmunitionParameters ap = ws?._ammoForEngage?._ap;
            if (ap == null) return;
            if (ep._effect == ap._hitWaterSplashEffect) Explosions.AddRoundEnd(ep._position, true, ws._baseObject);
            else if (ep._effect == ap._hitDefaultExplosionEffect) Explosions.AddRoundEnd(ep._position, false, ws._baseObject);
        }
        catch (Exception e) { Plugin.LogOnce("ciws-effect", e); }
    }
}
