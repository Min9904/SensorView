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
    internal static bool GameParticles(ParticleSystem ps, Camera cam, Vector3 shift, Color tint)
    {
        if (ps == null || cam == null) return false;
        var rend = ps.GetComponent<ParticleSystemRenderer>();
        Material src = rend != null ? rend.sharedMaterial : null;
        if (src == null) return false;
        if (ps.particleCount == 0) return true;
        if (_fxMesh == null) _fxMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        rend.BakeMesh(_fxMesh, cam, ParticleSystemBakeMeshOptions.BakeRotationAndScale | ParticleSystemBakeMeshOptions.BakePosition);
        if (_fxMesh.vertexCount == 0) return true;
        Material m = Tinted(src, tint);
        m.SetPass(0);
        Graphics.DrawMeshNow(_fxMesh, Matrix4x4.Translate(shift));
        return true;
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
    private static ParticleSystem[] SystemsUnder(Object key, GameObject root)
    {
        if (root == null) return null;
        int now = Time.frameCount;
        if (_fxSystems.TryGetValue(key, out var e) && now - e.frame < 30) return e.systems;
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
    private static void DrawGameFx(Camera cam, List<Contact> contacts)
    {
        if (!GameLook || cam == null) return;
        // per section (LookSettings): the countermeasure's / missile's own section decides
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            if (c.Obj == null || c.Dead || Runner.HiddenUnit(c.Obj)) continue;
            Vector3 shift = c.Pos - c.Obj.transform.position;
            try
            {
                if (c.IsCountermeasure)
                {
                    if (!LookSettings.GameLookCountermeasures.Of(Cats.Of(c.Obj))) continue;
                    foreach (ParticleSystem s in CountermeasureSystems(c.Obj))
                        if (s != null && s.particleCount > 0) GameParticles(s, cam, shift, Style.Countermeasure);
                }
                else if (c.Obj is Missile && LookSettings.GameLookJets.Of(Cats.Of(c.Obj)))
                {
                    var sys = SystemsUnder(c.Obj, c.Obj.gameObject);
                    if (sys == null) continue;
                    foreach (ParticleSystem s in sys)
                        if (s != null && s.particleCount > 0 && IsFlame(s)) GameParticles(s, cam, shift, c.Color);
                }
            }
            catch (System.Exception e) { Plugin.LogOnce("game-fx", e); }
        }
    }
}
