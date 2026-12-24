using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The game's own particle effects drawn in the sensor view as the game draws them, tinted toward Sensor View's colours (user
/// 2026-11-10: "rendering them like ingame but with touch of sensor view style is better than reinvent"): missile motor jets (the
/// flame, not the smoke), chaff clouds and flares, noisemaker / towed decoy bubbles, and the Mach vapour cone. Each particle system
/// is baked into a mesh by Unity for this camera (ParticleSystemRenderer.BakeMesh, world space) and drawn with a copy of the
/// game's own material whose tint colour is pulled toward ours ([Display] GameLookTint). Off with [Display] GameLookEffects, and
/// not drawn while the game's own effects are shown anyway (GameEffectsOverlay) or in the hybrid view; the old looks stay as the
/// fallback where an object has no effect of the game's.
/// </summary>
internal static partial class Scene
{
    private static Mesh _fxMesh;
    private static readonly Dictionary<Material, Material> _fxTinted = new Dictionary<Material, Material>();
    private static readonly Dictionary<Object, (ParticleSystem[] systems, int frame)> _fxSystems = new Dictionary<Object, (ParticleSystem[], int)>();
    private static readonly List<ParticleSystem> _fxList = new List<ParticleSystem>();
    private static readonly int TintId = Shader.PropertyToID("_TintColor"), ColorId = Shader.PropertyToID("_Color");

    /// <summary>The game's effects replace ours now (setting on, and the game is not showing its own anyway).</summary>
    internal static bool GameLook => Plugin.GameLookEffects.Value && !Plugin.GameEffectsOverlay.Value && !Plugin.HybridView.Value;

    /// <summary>
    /// One game particle system as the game renders it, shifted (fair mode: drawn where the track is), tinted toward tint by
    /// GameLookTint. False when it cannot be drawn (no renderer / material): the caller keeps its own look.
    /// </summary>
    internal static bool GameParticles(ParticleSystem ps, Camera cam, Vector3 shift, Color tint, bool asIs = false)
    {
        if (ps == null || cam == null) return false;
        var rend = ps.GetComponent<ParticleSystemRenderer>();
        Material src = rend != null ? rend.sharedMaterial : null;
        if (src == null) return false;
        // (a layer the game keeps out of sight: the ship fires' "fireemitter" runs with its renderer off, and stood here as tall red flames, user 2026-12-23)
        if (!rend.enabled || rend.renderMode == ParticleSystemRenderMode.None) return true;
        if (ps.particleCount == 0) return true;
        if (_fxMesh == null) _fxMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        rend.BakeMesh(_fxMesh, cam, ParticleSystemBakeMeshOptions.BakeRotationAndScale | ParticleSystemBakeMeshOptions.BakePosition);
        if (_fxMesh.vertexCount == 0) return true;
        // asIs: the game's own material, untouched (to-do 123: chaff, flares and fires "render as is")
        Material m = asIs ? src : Tinted(src, tint);
        m.SetPass(0);
        Graphics.DrawMeshNow(_fxMesh, Matrix4x4.Translate(shift));
        return true;
    }

    /// <summary>
    /// A game particle system drawn with its own texture and colours on a plain alpha-blended shader (UI/Default, always in a build): for
    /// effects whose own shader only works under the water (the cavitation's ParticlesAtlased_BelowOnly, with the underwater camera's
    /// fog), so they also show from above it (to-do 101). False when it cannot be drawn: the caller keeps its own look.
    /// </summary>
    internal static bool GameParticlesAnyMedium(ParticleSystem ps, Camera cam, Vector3 shift)
    {
        if (ps == null || cam == null) return false;
        var rend = ps.GetComponent<ParticleSystemRenderer>();
        Material src = rend != null ? rend.sharedMaterial : null;
        if (src == null) return false;
        Material m = Plain(src);
        if (m == null) return false;
        if (ps.particleCount == 0) return true;
        if (_fxMesh == null) _fxMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        rend.BakeMesh(_fxMesh, cam, ParticleSystemBakeMeshOptions.BakeRotationAndScale | ParticleSystemBakeMeshOptions.BakePosition);
        if (_fxMesh.vertexCount == 0) return true;
        if (!m.SetPass(0)) return false;
        Graphics.DrawMeshNow(_fxMesh, Matrix4x4.Translate(shift));
        return true;
    }

    private static readonly Dictionary<Material, Material> _fxPlain = new Dictionary<Material, Material>();
    private static Shader _plainShader;
    private static bool _plainTried;

    private static Material Plain(Material src)
    {
        if (_fxPlain.TryGetValue(src, out Material m) && m != null) return m;
        if (_plainShader == null)
        {
            if (_plainTried) return null;
            _plainTried = true;
            // (not Sprites/Default: it takes _Flip / _RendererColor per renderer, zero in a direct mesh draw)
            _plainShader = Shader.Find("UI/Default");
            if (_plainShader == null) { Plugin.Log.LogWarning("Shader UI/Default not found: cavitation keeps Sensor View's look."); return null; }
        }
        m = new Material(_plainShader) { hideFlags = HideFlags.HideAndDontSave };
        if (src.HasProperty("_MainTex"))
        {
            m.mainTexture = src.mainTexture;
            m.mainTextureScale = src.mainTextureScale;
            m.mainTextureOffset = src.mainTextureOffset;
        }
        // legacy particle shaders double their tint colour; others use _Color as it is
        Color tint = src.HasProperty(TintId) ? src.GetColor(TintId) * 2f : src.HasProperty(ColorId) ? src.GetColor(ColorId) : Color.white;
        // (its own shader does not look at this alpha: the cavitation's is 0, and it was drawn, all of it, invisible; user 2026-12-23)
        tint.a = tint.a < 0.02f ? 1f : Mathf.Clamp01(tint.a);
        m.color = tint;
        // values the UI system normally sets as globals: no texture add, no depth test (as every other fill of the view)
        m.SetVector("_TextureSampleAdd", Vector4.zero);
        m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        if (_fxPlain.Count > 100) _fxPlain.Clear();
        _fxPlain[src] = m;
        return m;
    }

    private static Material Tinted(Material src, Color tint)
    {
        if (!_fxTinted.TryGetValue(src, out Material m) || m == null)
        {
            m = new Material(src) { hideFlags = HideFlags.HideAndDontSave };
            if (_fxTinted.Count > 200) _fxTinted.Clear();
            _fxTinted[src] = m;
        }
        float k = Mathf.Clamp01(Plugin.GameLookTint.Value);
        if (src.HasProperty(TintId)) m.SetColor(TintId, Blend(src.GetColor(TintId), tint, k));
        else if (src.HasProperty(ColorId)) m.SetColor(ColorId, Blend(src.GetColor(ColorId), tint, k));
        return m;
    }

    /// <summary>The game's colour pulled toward ours by k, keeping its brightness and alpha (so a dim smoke stays dim).</summary>
    private static Color Blend(Color game, Color ours, float k)
    {
        float lum = Mathf.Max(0.05f, game.r * 0.3f + game.g * 0.59f + game.b * 0.11f);
        float ol = Mathf.Max(0.05f, ours.r * 0.3f + ours.g * 0.59f + ours.b * 0.11f);
        Color target = ours * (lum / ol);
        Color c = Color.Lerp(game, target, k);
        c.a = game.a;
        return c;
    }

    /// <summary>The particle systems under an object (cached, looked at again every 30 frames: effects are spawned and pooled).</summary>
    private static ParticleSystem[] SystemsUnder(Object key, GameObject root, int refreshFrames = 30)
    {
        if (root == null) return null;
        int now = Time.frameCount;
        if (_fxSystems.TryGetValue(key, out var e) && now - e.frame < refreshFrames) return e.systems;
        var systems = root.GetComponentsInChildren<ParticleSystem>(false);
        foreach (ParticleSystem s in systems) Runner.KeepSimulating(s);
        if (_fxSystems.Count > 600) _fxSystems.Clear();
        _fxSystems[key] = (systems, now);
        return systems;
    }

    /// <summary>A missile's motor flame: short-lived particles (smoke and trails live long and are left out).</summary>
    private static bool IsFlame(ParticleSystem s)
    {
        var mm = s.main;
        if (mm.startLifetime.constantMax > 0.8f) return false;
        string n = s.name.ToLowerInvariant();
        return !(n.Contains("smoke") || n.Contains("trail") || n.Contains("contrail"));
    }

    /// <summary>The game's effects of a countermeasure: a chaff cloud's puffs (its _clouds), else the particle systems under it.</summary>
    private static List<ParticleSystem> CountermeasureSystems(ObjectBase o)
    {
        _fxList.Clear();
        if (o == null) return _fxList;
        if (o is ChaffCloud cc && _cloudsRef != null)
        {
            List<GameObject> clouds = _cloudsRef(cc);
            if (clouds != null)
                foreach (GameObject g in clouds)
                {
                    if (g == null || !g.activeInHierarchy) continue;
                    var sys = SystemsUnder(g, g);
                    if (sys != null) _fxList.AddRange(sys);
                }
        }
        else
        {
            var sys = SystemsUnder(o, o.gameObject);
            if (sys != null) _fxList.AddRange(sys);
        }
        return _fxList;
    }

    /// <summary>A countermeasure the game draws something for right now (then our cloud / bubbles / dots are left out).</summary>
    internal static bool HasGameEffect(ObjectBase o)
    {
        if (!GameLook || !LookSettings.GameLookCountermeasures.Of(Cats.Of(o))) return false;
        foreach (ParticleSystem s in CountermeasureSystems(o))
            if (s != null && s.particleCount > 0 && s.GetComponent<ParticleSystemRenderer>()?.sharedMaterial != null) return true;
        return false;
    }

    /// <summary>The game's effects of the shown contacts (after DrawContacts, outside any GL.Begin).</summary>
    /// <summary>Units whose fire the game's own effect showed this frame (FiresModule then draws no heat cells for them).</summary>
    internal static readonly HashSet<ObjectBase> GameFiresDrawn = new HashSet<ObjectBase>();
    private static readonly HashSet<ParticleSystem> _fxDone = new HashSet<ParticleSystem>();

    /// <summary>The game draws its own effects here anyway (raw effects overlay, hybrid view): nothing to add.</summary>
    private static bool GameDrawsItself => Plugin.GameEffectsOverlay.Value || Plugin.HybridView.Value;

    private static void DrawGameFx(Camera cam, List<Contact> contacts)
    {
        GameFiresDrawn.Clear();
        if (cam == null || GameDrawsItself) return;
        bool look = GameLook;
        bool fires = Plugin.ShowFires.Value && Features.Ours(Feature.Fires), flames = Layers.On(SensorViewLayers.WeaponEffects);
        // per section (LookSettings): the countermeasure's / missile's own section decides
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            if (c.Obj == null || Runner.HiddenUnit(c.Obj)) continue;
            // (a unit's fires stand on its model, wherever that is)
            Vector3 shift = c.Obj.isUnit() && Views.Now == null ? DrawnOff(c.Obj) : c.Pos - c.Obj.transform.position;
            try
            {
                if (c.IsCountermeasure)
                {
                    // chaff and flares (aircraft and ships): the game's own effect as it is, nothing of Sensor View's (to-do 123,
                    // user 2026-12-15: "flares and chaff on both air and surface render normally without indicators")
                    if (KindOfCm(c.Obj) == CmKind.Chaff)
                    {
                        foreach (ParticleSystem s in CountermeasureSystems(c.Obj))
                            if (s != null && s.particleCount > 0) GameParticles(s, cam, shift, default, asIs: true);
                        continue;
                    }
                    if (!look || c.Dead || !LookSettings.GameLookCountermeasures.Of(Cats.Of(c.Obj))) continue;
                    foreach (ParticleSystem s in CountermeasureSystems(c.Obj))
                        if (s != null && s.particleCount > 0) GameParticles(s, cam, shift, Style.Countermeasure);
                }
                else if (c.Obj is Missile m)
                {
                    if (flames && look && !c.Dead && LookSettings.GameLookJets.Of(Cats.Of(c.Obj))) MissileFlames(m, cam, shift, c.Color);
                }
                // fires on board (ships, submarines, land units): the game's own fire and smoke as they are (to-do 123)
                else if (fires && !(c.Obj is WeaponBase) && !c.Obj.IsAirUnit && GameFires(c.Obj, cam, shift)) GameFiresDrawn.Add(c.Obj);
            }
            catch (System.Exception e) { Plugin.LogOnce("game-fx", e); }
        }
    }

    /// <summary>
    /// A missile's motor flame. The game spawns the booster and in-flight effects a moment after launch (Missile.ScheduleFlightEffects,
    /// WeaponBase._boosterEffect / _inFlightEffect): read on their own and looked at again every few frames while the missile is young,
    /// so the burn shows as it leaves the rail (to-do 123: "missile leaving rail does not have burn" - the 30-frame cache of the
    /// missile's children missed the booster for up to a second or two at a low frame rate).
    /// </summary>
    private static void MissileFlames(WeaponBase w, Camera cam, Vector3 shift, Color col)
    {
        bool young = GameTime.missionElapsedTime - w._launchTime < 6.0;
        int every = young ? 3 : 30;
        _fxDone.Clear();
        Flames(SystemsUnder(w, w.gameObject, every), cam, shift, col);
        if (w._boosterEffect != null) Flames(SystemsUnder(w._boosterEffect, w._boosterEffect, every), cam, shift, col);
        if (w._inFlightEffect != null) Flames(SystemsUnder(w._inFlightEffect, w._inFlightEffect, every), cam, shift, col);
    }

    private static void Flames(ParticleSystem[] systems, Camera cam, Vector3 shift, Color col)
    {
        if (systems == null) return;
        foreach (ParticleSystem s in systems)
            if (s != null && s.particleCount > 0 && IsFlame(s) && _fxDone.Add(s)) GameParticles(s, cam, shift, col);
    }

    // ---- fires: the game's own effects (Compartments.FireEffect, LandUnit.Fire) -----------------------------------------------------

    private static bool _fireBound;
    private static System.Reflection.FieldInfo[] _fireArrays;
    private static System.Reflection.FieldInfo _firePs, _landFires, _landFireGos;
    private static System.Reflection.PropertyInfo _firePlaying;

    private static void BindFires()
    {
        if (_fireBound) return;
        _fireBound = true;
        try
        {
            var arrays = new List<System.Reflection.FieldInfo>();
            foreach (string n in new[] { "_smallFireEffects", "_moderateFireEffects", "_severeFireEffects" })
            {
                var f = HarmonyLib.AccessTools.Field(typeof(Compartments), n);
                if (f != null) arrays.Add(f);
            }
            System.Type fe = HarmonyLib.AccessTools.Inner(typeof(Compartments), "FireEffect");
            _firePs = fe != null ? HarmonyLib.AccessTools.Field(fe, "_fireEffectPS") : null;
            _firePlaying = fe != null ? HarmonyLib.AccessTools.Property(fe, "IsPlaying") : null;
            _fireArrays = arrays.Count > 0 && _firePs != null ? arrays.ToArray() : null;
            _landFires = HarmonyLib.AccessTools.Field(typeof(LandUnit), "_fires");
            System.Type lf = _landFires != null && _landFires.FieldType.IsGenericType ? _landFires.FieldType.GetGenericArguments()[0] : null;
            _landFireGos = lf != null ? HarmonyLib.AccessTools.Field(lf, "FireEffectGOs") : null;
            if (_fireArrays == null) Plugin.Log.LogWarning("Game fire effects not found on Compartments: ships keep Sensor View's heat cells.");
        }
        catch (System.Exception e) { Plugin.LogOnce("fire-bind", e); }
    }

    /// <summary>The unit's fires as the game draws them (its fire and smoke, every particle system of the effect). True when the game
    /// has a fire burning on it now (then no heat cells of ours).</summary>
    private static bool GameFires(ObjectBase o, Camera cam, Vector3 shift)
    {
        BindFires();
        bool burning = false;
        if (o is LandUnit lu)
        {
            if (_landFires == null || _landFireGos == null || !(_landFires.GetValue(lu) is System.Collections.IList list)) return false;
            foreach (object fire in list)
            {
                if (fire == null || !(_landFireGos.GetValue(fire) is List<GameObject> gos)) continue;
                foreach (GameObject go in gos)
                {
                    if (go == null || !go.activeInHierarchy) continue;
                    burning = true;
                    DrawAsIs(SystemsUnder(go, go), cam, shift);
                }
            }
            return burning;
        }
        if (_fireArrays == null) return false;
        Compartments comp;
        try { comp = o.Compartments; } catch (System.Exception e) { Plugin.NoteOnce("fires-compartments", e); return false; }
        if (comp == null) return false;
        foreach (var f in _fireArrays)
        {
            if (!(f.GetValue(comp) is System.Array arr)) continue;
            foreach (object fe in arr)
            {
                if (fe == null || !(_firePs.GetValue(fe) is ParticleSystem ps) || ps == null) continue;
                if (_firePlaying == null || (_firePlaying.GetValue(fe) is bool on && on)) burning = true;
                DrawAsIs(SystemsUnder(ps.gameObject, ps.gameObject), cam, shift);   // (a fire just put out still fades)
            }
        }
        return burning;
    }

    private static void DrawAsIs(ParticleSystem[] systems, Camera cam, Vector3 shift)
    {
        if (systems == null) return;
        foreach (ParticleSystem s in systems)
            if (s != null && s.particleCount > 0) GameParticles(s, cam, shift, default, asIs: true);
    }
}
