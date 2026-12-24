using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorView;

/// <summary>
/// API 17, a camera view's World (user 2026-12-24: "convert to normal world view, without cloud and atmosphere, those are still sv black look"): the game's own sea, ground and units drawn by
/// the view's camera, on Sensor View's background; clouds, sky, haze and lens flares are left out. Sensor View's symbols, labels, beams ... lie on top as ever.
/// The fair modes: only your own units come from the game. They are put on a free layer for the length of the picture, so nothing else can slip in (another side's units, their flames, smoke and
/// wakes, land sites on the ground's layer); a contact keeps Sensor View's model at the spot the map has for it. Ground loaded round units nobody has found is held back (Terrain.PrepareGame).
/// </summary>
internal static class ViewWorld
{
    private sealed class Parts { internal Renderer[] All; internal float Until; internal bool Seen; }

    private static readonly Dictionary<ObjectBase, Parts> _parts = new Dictionary<ObjectBase, Parts>();
    private static readonly List<ObjectBase> _gone = new List<ObjectBase>();
    private static readonly List<(GameObject go, int layer)> _moved = new List<(GameObject, int)>();
    private static readonly List<Renderer> _held = new List<Renderer>();
    private static Material _lift, _cover;
    private static bool _ready, _dark;
    private static readonly Color DarkSky = new Color(0.03f, 0.06f, 0.1f);

    /// <summary>The picture is seen from below.</summary>
    internal static bool Up { get; private set; }

    /// <summary>The game's picture is under the one being drawn.</summary>
    internal static bool On => Views.Now != null && Views.Now.World && _ready;

    /// <summary>In the picture being drawn this object is the game's own model.</summary>
    internal static bool Draws(ObjectBase o) => On && Views.Now.WorldUnits && o != null && _parts.TryGetValue(o, out Parts p) && p.Seen && Ours(o) && (_ground || !(o is LandUnit)) && (Up || !(o is Submarine || o is Torpedo) || o.transform.position.y > -0.1f);   // (under the water the sea hides it)

    private static bool Ours(ObjectBase o) => Plugin.AllUnits || o._taskforce != null && o._taskforce == Globals._playerTaskforce;

    /// <summary>Before the view's camera draws.</summary>
    internal static void Begin(SensorViewCameraView v)
    {
        _ready = false;
        Camera cam = v.Camera, main = CameraManager.Main;
        if (main == null) return;
        int water = LayerMask.NameToLayer("Water"), clouds = LayerMask.NameToLayer("Clouds only"), flares = LayerMask.NameToLayer("Flares");
        // (looking up from under the sea: no water and no ground, they would hide everything)
        Up = cam.transform.forward.y > 0f;
        Terrain.PrepareGame(main);
        _ground = !Up && (v.Layers & SensorViewLayers.Terrain) != 0 && Filled(v, cam);
        bool ground = _ground;
        int mask = 0, sea = water >= 0 && !Up ? 1 << water : 0;
        if (v.WorldUnits)
        {
            Look();
            if (Plugin.AllUnits)
            {
                mask |= Runner.GameMask(main);
                if (clouds >= 0) mask &= ~(1 << clouds);
                if (flares >= 0) mask &= ~(1 << flares);
            }
            else
            {
                int free = Models.LitLayer(Runner.GameMask(main));
                if (free >= 0) { mask |= 1 << free; Move(free); }
            }
        }
        if (water >= 0) mask &= ~(1 << water);
        mask &= ~(1 << GameNumbers.GroundLayer);
        mask |= sea | (ground ? 1 << GameNumbers.GroundLayer : 0);
        if (Plugin.AllUnits) HoldSky(); else HoldOthers();
        Sea(cam);
        cam.cullingMask = mask;
        cam.enabled = true;   // (the game's sea leaves out cameras that are off; back off right after the picture)
        _ready = true;
    }

    /// <summary>The game's ground is in this picture.</summary>
    private static bool _ground;
    private static readonly List<Rect> _rects = new List<Rect>();

    /// <summary>The game's ground fills the whole picture. Else the view's own ground is all of the land: single pieces of the game's stood in it like bright patches (user 2026-12-24).</summary>
    private static bool Filled(SensorViewCameraView v, Camera cam)
    {
        Vector3 f = cam.transform.forward;
        if (v.Ground == null) return true;
        if (f.y > -0.03f || v.Span > 200f * Runner.UnitsPerNm) return false;
        _rects.Clear();
        _rects.AddRange(Terrain.GameRects());
        if (_rects.Count == 0) return false;
        const int n = 8;
        for (int i = 0; i <= n; i++)
            for (int k = 0; k <= n; k++)
            {
                Vector3 p = cam.ViewportToWorldPoint(new Vector3(i / (float)n, k / (float)n, cam.nearClipPlane));
                p += f * (-p.y / f.y);
                bool on = false;
                foreach (Rect r in _rects) if (r.Contains(new Vector2(p.x, p.z))) { on = true; break; }
                if (!on) return false;
            }
        return true;
    }

    /// <summary>The game has everything back as it was.</summary>
    internal static void End(SensorViewCameraView v)
    {
        if (v.Camera != null) { v.Camera.enabled = false; v.Camera.cullingMask = 0; }
        foreach (var (go, layer) in _moved) if (go != null) go.layer = layer;
        _moved.Clear();
        foreach (Renderer r in _held) if (r != null) r.forceRenderingOff = false;
        _held.Clear();
        Terrain.LeaveGame();
        if (_dark && Ceto.Ocean.Instance != null) Shader.SetGlobalColor("Ceto_DefaultSkyColor", Ceto.Ocean.Instance.defaultSkyColor);
        _dark = false;
        _ready = false;
    }

    /// <summary>The parts of every unit (looked for again now and then), and whether the game draws it at all: far from its camera it may not.</summary>
    private static void Look()
    {
        if (!Singleton<ObjectsManager>.InstanceExists()) return;
        float now = Time.unscaledTime;
        foreach (ObjectBase o in Singleton<ObjectsManager>.Instance._listOfAllObjects)
        {
            if (o == null || o.IsDestroyed) continue;
            if (!_parts.TryGetValue(o, out Parts p)) _parts[o] = p = new Parts();
            if (p.All != null && now < p.Until) continue;
            p.All = o.GetComponentsInChildren<Renderer>(true);
            p.Until = now + 1.5f + 0.1f * (_parts.Count % 10);
            p.Seen = false;
            foreach (Renderer r in p.All)
                if (r is MeshRenderer or SkinnedMeshRenderer && r.enabled && r.gameObject.activeInHierarchy) { p.Seen = true; break; }
        }
        _gone.Clear();
        foreach (ObjectBase o in _parts.Keys) if (o == null || o.IsDestroyed) _gone.Add(o);
        foreach (ObjectBase o in _gone) _parts.Remove(o);
    }

    private static void Move(int free)
    {
        foreach (var kv in _parts)
        {
            if (!kv.Value.Seen || !Ours(kv.Key)) continue;
            foreach (Renderer r in kv.Value.All)
            {
                if (r == null || !r.enabled) continue;
                GameObject go = r.gameObject;
                if (go.layer == free || !go.activeInHierarchy) continue;
                _moved.Add((go, go.layer));
                go.layer = free;
            }
        }
    }

    private static Transform _sky;
    private static Renderer[] _skyParts;

    /// <summary>The sky's dome and its high clouds are models on the units' own layer (seen as a "forcefield" over a ship, user 2026-12-24).</summary>
    private static void HoldSky()
    {
        if (_sky == null)
        {
            GameObject world = GameObject.Find("Environment");
            _sky = world != null ? world.transform.Find("Skybox") : null;
            _skyParts = _sky != null ? _sky.GetComponentsInChildren<Renderer>(true) : null;
            if (_sky == null) Plugin.LogOnce("view-world-sky", new InvalidOperationException("the game's sky (Environment/Skybox) was not found: it shows in the map"));
        }
        if (_skyParts == null) return;
        foreach (Renderer r in _skyParts)
        {
            if (r == null || r.forceRenderingOff) continue;
            r.forceRenderingOff = true;
            _held.Add(r);
        }
    }

    /// <summary>The fair modes: land sites of others stand on the ground's own layer.</summary>
    private static void HoldOthers()
    {
        if (!Singleton<ObjectsManager>.InstanceExists()) return;
        Look();
        foreach (var kv in _parts)
        {
            if (Ours(kv.Key)) continue;
            foreach (Renderer r in kv.Value.All)
            {
                if (r == null || r.forceRenderingOff || r.gameObject.layer != GameNumbers.GroundLayer) continue;
                r.forceRenderingOff = true;
                _held.Add(r);
            }
        }
    }

    /// <summary>The sea for this camera: no mirror pictures (the world drawn once more for each); wakes on it only where every unit may be seen, they are everybody's.</summary>
    private static void Sea(Camera cam)
    {
        var s = cam.GetComponent<Ceto.OceanCameraSettings>();
        if (s == null) s = cam.gameObject.AddComponent<Ceto.OceanCameraSettings>();
        s.disableReflections = true;
        s.disableAllOverlays = !Plugin.AllUnits;
        s.oceanDepthsMask = 1 << GameNumbers.GroundLayer;
        // (there is no sky in this picture: the water mirrors a dark one. The game's pale one made it white at low angles, user 2026-12-24)
        if (Ceto.Ocean.Instance != null) { Shader.SetGlobalColor("Ceto_DefaultSkyColor", DarkSky); _dark = true; }
    }

    /// <summary>The view is gone for good: the sea's textures for its camera too.</summary>
    internal static void Forget(SensorViewCameraView v)
    {
        if (v?.Camera == null || Ceto.Ocean.Instance == null) return;
        try { Ceto.Ocean.Instance.RemoveCameraData(v.Camera); }
        catch (Exception e) { Plugin.LogOnce("view-world-sea", e); }
    }

    private static Material Make(BlendMode from, BlendMode to, bool depth)
    {
        Shader s = Shader.Find("Hidden/Internal-Colored");
        if (s == null) return null;
        var m = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
        m.SetInt("_SrcBlend", (int)from);
        m.SetInt("_DstBlend", (int)to);
        m.SetInt("_Cull", (int)CullMode.Off);
        m.SetInt("_ZWrite", depth ? 1 : 0);
        m.SetInt("_ZTest", (int)(depth ? CompareFunction.LessEqual : CompareFunction.Always));
        return m;
    }

    /// <summary>The game brightens its picture afterwards (exposure and colours), this camera has none of that: each time dark parts get twice as bright, bright ones hardly (2x - x x).</summary>
    internal static void Brighten(int times)
    {
        if (times <= 0) return;
        if (_lift == null) _lift = Make(BlendMode.DstColor, BlendMode.OneMinusDstColor, false);
        if (_lift == null) return;
        GL.PushMatrix();
        GL.LoadOrtho();
        _lift.SetPass(0);
        GL.Begin(GL.QUADS);
        GL.Color(Color.white);
        for (int i = 0; i < Mathf.Min(times, 4); i++) { GL.Vertex3(0f, 0f, 0f); GL.Vertex3(0f, 1f, 0f); GL.Vertex3(1f, 1f, 0f); GL.Vertex3(1f, 0f, 0f); }
        GL.End();
        GL.PopMatrix();
    }

    /// <summary>Depth only, before the view's own ground is drawn into the game's picture: the sea hides what lies under it, and where the game has its ground loaded, that stays. So the
    /// view's ground shows only as the land the game has not got.</summary>
    internal static void Cover(SensorViewCameraView v, Camera cam)
    {
        if (_cover == null) _cover = Make(BlendMode.Zero, BlendMode.One, true);
        if (_cover == null) return;
        // (toward the camera, which has no perspective: the same place in the picture, in front of any ground there)
        Vector3 near = cam.transform.forward * -((cam.farClipPlane - cam.nearClipPlane) * 0.2f);
        _cover.SetPass(0);
        GL.Begin(GL.QUADS);
        GL.Color(Color.black);
        Quad(new Rect(v.Centre.x - v.Span * 4f, v.Centre.z - v.Span * 4f, v.Span * 8f, v.Span * 8f), Vector3.zero);
        if (_ground) foreach (Rect r in _rects) Quad(r, near);
        GL.End();
    }

    private static void Quad(Rect r, Vector3 by)
    {
        GL.Vertex(new Vector3(r.xMin, 0f, r.yMin) + by); GL.Vertex(new Vector3(r.xMin, 0f, r.yMax) + by);
        GL.Vertex(new Vector3(r.xMax, 0f, r.yMax) + by); GL.Vertex(new Vector3(r.xMax, 0f, r.yMin) + by);
    }
}
