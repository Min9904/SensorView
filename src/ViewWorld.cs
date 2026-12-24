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
    private sealed class Parts { internal Renderer[] All; internal float Until; internal bool Seen, Here; }

    private static readonly Dictionary<ObjectBase, Parts> _parts = new Dictionary<ObjectBase, Parts>();
    private static readonly List<ObjectBase> _gone = new List<ObjectBase>();
    private static readonly List<(GameObject go, int layer)> _moved = new List<(GameObject, int)>();
    private static readonly List<Renderer> _held = new List<Renderer>();
    private static Material _lift, _gain, _dim, _sea, _cover;
    private static bool _ready, _dark;
    
    /// <summary>The picture is seen from below.</summary>
    internal static bool Up { get; private set; }

    /// <summary>The game's picture is under the one being drawn.</summary>
    internal static bool On => Views.Now != null && Views.Now.World && _ready;

    /// <summary>In the picture being drawn this object is the game's own model.</summary>
    internal static bool Draws(ObjectBase o) => On && Views.Now.WorldUnits && o != null && _parts.TryGetValue(o, out Parts p) && p.Seen && p.Here && Ours(o) && (_ground || !(o is LandUnit)) && (Up || !(o is Submarine || o is Torpedo) || o.transform.position.y > -0.1f);   // (under the water the sea hides it)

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
        // (far out the game's water is streaks, rings and blocks: an even sea instead)
        _flat = !Up && (water < 0 || cam.orthographic && cam.orthographicSize * 2f > WavesNm * Runner.UnitsPerNm);
        Terrain.PrepareGame(main);
        _ground = !Up && (v.Layers & SensorViewLayers.Terrain) != 0 && Filled(v, cam);
        int mask = 0;
        bool units = v.WorldUnits && Look(cam);
        if (units && Plugin.AllUnits)
        {
            mask |= Runner.GameMask(main);
            if (clouds >= 0) mask &= ~(1 << clouds);
            if (flares >= 0) mask &= ~(1 << flares);
            HoldSky();
        }
        else if (units)
        {
            int free = Models.LitLayer(Runner.GameMask(main));
            if (free >= 0) { mask |= 1 << free; Move(free); }
        }
        if (water >= 0) mask = _flat || Up ? mask & ~(1 << water) : mask | 1 << water;
        mask = _ground ? mask | 1 << GameNumbers.GroundLayer : mask & ~(1 << GameNumbers.GroundLayer);
        if (_ground && !Plugin.AllUnits) HoldOthers();
        Light();
        if (!_flat && !Up) Sea(cam);
        if (_ground) SeaFirst(cam);
        cam.cullingMask = mask;
        cam.enabled = !_flat && !Up;   // (the game's sea leaves out cameras that are off; back off right after the picture)
        _ready = true;
    }

    private static CommandBuffer _first;

    /// <summary>The sea's depth before the game's ground is drawn: the sea bed costs as much as land to colour and none of it is seen (71 ms a frame became 40 on a slow graphics card, 2026-12-24).
    /// A little under the sea, below the troughs of the waves.</summary>
    private static void SeaFirst(Camera cam)
    {
        if (_first == null)
        {
            if (_cover == null) _cover = Make(BlendMode.Zero, BlendMode.One, true);
            if (_cover == null) return;
            const float far = 100000f, under = -0.15f;
            var sheet = new Mesh { name = "sea depth", hideFlags = HideFlags.HideAndDontSave };
            sheet.vertices = new[] { new Vector3(-far, under, -far), new Vector3(-far, under, far), new Vector3(far, under, far), new Vector3(far, under, -far) };
            sheet.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _first = new CommandBuffer { name = "Sensor View: sea depth" };
            _first.DrawMesh(sheet, Matrix4x4.identity, _cover, 0, 0);
        }
        cam.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, _first);
    }

    /// <summary>A picture higher than this (nautical miles) has the even sea: the game's waves are a tile of 50 yards, meant to be seen from close by. Foam up to the second.</summary>
    private const float WavesNm = 1.2f, FoamNm = 0.25f;
    /// <summary>The sea in the finished picture, seen from above.</summary>
    private static readonly Color FlatSea = new Color(0.055f, 0.115f, 0.175f);
    /// <summary>So much lighter is the sea in a picture that leans (as the game's is).</summary>
    private static float Slant(Camera cam) { float from = 1f + Mathf.Clamp(cam.transform.forward.y, -1f, 0f); return 1f + 0.3f * from * from; }
    private static bool _flat;

    /// <summary>The game's ground is in this picture.</summary>
    private static bool _ground;
    private static readonly List<Rect> _rects = new List<Rect>();
    /// <summary>For tests: the painted land also where the game's ground would fill the picture (to compare the two).</summary>
    internal static bool PaintedOnly;

    /// <summary>The game's ground fills the whole picture. Else the view's own ground is all of the land: single pieces of the game's stood in it like bright patches (user 2026-12-24).</summary>
    private static bool Filled(SensorViewCameraView v, Camera cam)
    {
        Vector3 f = cam.transform.forward;
        if (v.Ground == null) return true;
        if (PaintedOnly || f.y > -0.03f || v.Span > 200f * Runner.UnitsPerNm) return false;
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
        if (v.Camera != null)
        {
            v.Camera.enabled = false;
            v.Camera.cullingMask = 0;
            if (_first != null) v.Camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, _first);
        }
        Unlight();
        foreach (var (go, layer) in _moved) if (go != null) go.layer = layer;
        _moved.Clear();
        foreach (Renderer r in _held) if (r != null) r.forceRenderingOff = false;
        _held.Clear();
        Terrain.LeaveGame();
        if (_dark && Ceto.Ocean.Instance != null)
        {
            Shader.SetGlobalColor("Ceto_DefaultSkyColor", Ceto.Ocean.Instance.defaultSkyColor);
            Shader.SetGlobalColor("Ceto_DefaultOceanColor", Ceto.Ocean.Instance.defaultOceanColor);
            Shader.SetGlobalColor("Ceto_FoamTint", Ceto.Ocean.Instance.foamTint * Ceto.Ocean.Instance.foamIntensity);
        }
        _dark = false;
        _ready = false;
    }

    /// <summary>The parts of the units in this picture (looked for again now and then), and whether the game draws them at all: far from its camera it may not. False: none is large enough to
    /// make out (then nothing of the game's units need be drawn).</summary>
    private static bool Look(Camera cam)
    {
        if (!Singleton<ObjectsManager>.InstanceExists()) return false;
        float now = Time.unscaledTime, wpp = cam.orthographicSize * 2f / Mathf.Max(1, cam.pixelHeight);
        bool any = false;
        foreach (Parts p in _parts.Values) p.Here = false;
        foreach (ObjectBase o in Singleton<ObjectsManager>.Instance._listOfAllObjects)
        {
            if (o == null || o.IsDestroyed) continue;
            float half = Models.RadiusOf(o);
            if (cam.orthographic && half * 2f < LeastPixels * wpp) continue;
            Vector3 at = cam.WorldToViewportPoint(o.transform.position);
            float edge = cam.orthographic ? half / (cam.orthographicSize * 2f) : 0.3f;
            if (at.x < -edge || at.x > 1f + edge || at.y < -edge || at.y > 1f + edge) continue;
            if (!_parts.TryGetValue(o, out Parts p)) _parts[o] = p = new Parts();
            p.Here = any = true;
            if (p.All != null && now < p.Until) continue;
            p.All = o.GetComponentsInChildren<Renderer>(true);
            p.Until = now + 1.5f + 0.1f * (_parts.Count % 10);
            p.Seen = false;
            foreach (Renderer r in p.All)
                if (r is MeshRenderer or SkinnedMeshRenderer && r.enabled && r.gameObject.activeInHierarchy) { p.Seen = true; break; }
        }
        _gone.Clear();
        foreach (var kv in _parts) if (kv.Key == null || kv.Key.IsDestroyed || !kv.Value.Here && now > kv.Value.Until + 5f) _gone.Add(kv.Key);
        foreach (ObjectBase o in _gone) _parts.Remove(o);
        return any;
    }

    /// <summary>A unit shorter than this in the picture (pixels) is left to its symbol.</summary>
    private const float LeastPixels = 4f;

    private static void Move(int free)
    {
        foreach (var kv in _parts)
        {
            if (!kv.Value.Here || !kv.Value.Seen || !Ours(kv.Key)) continue;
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

    private static void FindSky()
    {
        if (_sky != null) return;
        GameObject world = GameObject.Find("Environment");
        _sky = world != null ? world.transform.Find("Skybox") : null;
        _skyParts = _sky != null ? _sky.GetComponentsInChildren<Renderer>(true) : null;
        _lights = _sky != null ? _sky.GetComponentsInChildren<Light>(true) : null;
        if (_sky == null) Plugin.LogOnce("view-world-sky", new InvalidOperationException("the game's sky (Environment/Skybox) was not found: it shows in the map"));
    }

    /// <summary>The sky's dome and its high clouds are models on the units' own layer (seen as a "forcefield" over a ship, user 2026-12-24).</summary>
    private static void HoldSky()
    {
        FindSky();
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
        foreach (ObjectBase o in Singleton<ObjectsManager>.Instance._listOfAllObjects)
        {
            if (!(o is LandUnit) || o.IsDestroyed || Ours(o)) continue;
            if (!_sites.TryGetValue(o, out Renderer[] all)) _sites[o] = all = o.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in all)
            {
                if (r == null || r.forceRenderingOff) continue;
                r.forceRenderingOff = true;
                _held.Add(r);
            }
        }
        if (_sites.Count > 500) _sites.Clear();
    }

    private static readonly Dictionary<ObjectBase, Renderer[]> _sites = new Dictionary<ObjectBase, Renderer[]>();

    /// <summary>The sea for this camera: no mirror pictures (the world drawn once more for each); wakes on it only where every unit may be seen, they are everybody's.</summary>
    private static void Sea(Camera cam)
    {
        var s = cam.GetComponent<Ceto.OceanCameraSettings>();
        if (s == null) s = cam.gameObject.AddComponent<Ceto.OceanCameraSettings>();
        s.disableReflections = true;
        s.disableAllOverlays = !Plugin.AllUnits;
        // (no looking into the water: the sea bed the game has loaded round a ship stood in it as a dark rectangle, also round one only an estimate is known of)
        s.disableUnderwater = true;
        // (there is no sky in this picture: the water mirrors a dark one. The game's pale one made it white at low angles, user 2026-12-24)
        if (Ceto.Ocean.Instance == null) return;
        // So that the finished sea has FlatSea's colour, a little lighter toward level (Slant): its own colour is lit by the hour, the mirrored sky is not. The factors are measured in the game
        // (2026-12-24: from above 0.9 of the first and 0.15 of the second are seen, at 8 degrees 0.31 and 0.74)
        Color c = FlatSea;
        Shader.SetGlobalColor("Ceto_DefaultSkyColor", new Color(c.r * 1.32f, c.g * 1.32f, c.b * 1.32f, 1f));
        Shader.SetGlobalColor("Ceto_DefaultOceanColor", new Color(c.r * 0.89f / _light.r, c.g * 0.89f / _light.g, c.b * 0.89f / _light.b, 1f));
        // (the foam repeats every 50 yards: only close in, where one does not see it again and again)
        float foam = cam.orthographic ? Mathf.InverseLerp(FoamNm, FoamNm * 0.4f, cam.orthographicSize * 2f / Runner.UnitsPerNm) : 1f;
        Shader.SetGlobalColor("Ceto_FoamTint", Ceto.Ocean.Instance.foamTint * (Ceto.Ocean.Instance.foamIntensity * foam));
        _dark = true;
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

    private const float WantedLight = 1.2f;
    private static Color _light = Color.white;
    private static Light[] _lights;
    private static (AmbientMode mode, Color sky, Color side, Color ground) _was;
    private static bool _lit;

    /// <summary>For the length of the picture the light from all round makes up for the hour (and for the game's camera being under water): noon and night look alike. A little stronger from above, so
    /// that a ship has a shape at night. (Lightening the finished picture instead showed every dark colour's rounding: a teal sea and background with the camera under water, 2026-12-24.)</summary>
    private static void Light()
    {
        Color all = RenderSettings.ambientLight, direct = Color.black;
        FindSky();
        if (_lights != null)
            foreach (Light s in _lights)
                if (s != null && s.isActiveAndEnabled && s.type == LightType.Directional) direct += s.color * (s.intensity * Mathf.Max(0f, -s.transform.forward.y));
        float more = Mathf.Max(0.25f - all.grayscale, WantedLight - all.grayscale - direct.grayscale);
        _was = (RenderSettings.ambientMode, RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);
        _lit = true;
        var sky = new Color(Mathf.Max(0.05f, all.r + more), Mathf.Max(0.05f, all.g + more), Mathf.Max(0.05f, all.b + more), 1f);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = sky;
        RenderSettings.ambientEquatorColor = sky * 0.8f;
        RenderSettings.ambientGroundColor = sky * 0.6f;
        _light = new Color(sky.r + direct.r, sky.g + direct.g, sky.b + direct.b, 1f);
    }

    private static void Unlight()
    {
        if (!_lit) return;
        _lit = false;
        RenderSettings.ambientSkyColor = _was.sky;
        RenderSettings.ambientEquatorColor = _was.side;
        RenderSettings.ambientGroundColor = _was.ground;
        RenderSettings.ambientMode = _was.mode;
    }

    /// <summary>The user's step on top, over all of the world in the picture: 0 darker, 1 as it is, 2 to 4 brighter.</summary>
    internal static void Step(int step)
    {
        if (step == 1) return;
        if (step > 1) { Lift(0.5f * (step - 1)); return; }
        if (_dim == null) _dim = Make(BlendMode.Zero, BlendMode.SrcColor, false);
        Sheet(_dim, new Color(0.6f, 0.6f, 0.6f, 1f), 1);
    }

    /// <summary>Whole stops by 2x - x x (dark parts twice as bright, bright ones hardly, nothing cut off), the rest by a plain factor before them.</summary>
    private static void Lift(float stops)
    {
        if (!(stops > 0.02f)) return;
        int whole = Mathf.FloorToInt(stops);
        float rest = Mathf.Pow(2f, stops - whole) - 1f;
        if (_lift == null) _lift = Make(BlendMode.DstColor, BlendMode.OneMinusDstColor, false);
        if (_gain == null) _gain = Make(BlendMode.DstColor, BlendMode.One, false);
        if (rest > 0.02f) Sheet(_gain, new Color(rest, rest, rest, 0f), 1);
        if (whole > 0) Sheet(_lift, Color.white, whole);
    }

    private static void Sheet(Material m, Color c, int times)
    {
        if (m == null) return;
        GL.PushMatrix();
        GL.LoadOrtho();
        m.SetPass(0);
        GL.Begin(GL.QUADS);
        GL.Color(c);
        for (int i = 0; i < times; i++) { GL.Vertex3(0f, 0f, 0f); GL.Vertex3(0f, 1f, 0f); GL.Vertex3(1f, 1f, 0f); GL.Vertex3(1f, 0f, 0f); }
        GL.End();
        GL.PopMatrix();
    }

    /// <summary>Far out: an even sea at its level, with depth (what the game has drawn above it stays).</summary>
    internal static void DrawSea(SensorViewCameraView v, Camera cam)
    {
        if (!_flat) return;
        if (_sea == null) _sea = Make(BlendMode.One, BlendMode.Zero, true);
        if (_sea == null) return;
        _sea.SetPass(0);
        GL.Begin(GL.QUADS);
        float slant = Slant(cam);
        GL.Color(new Color(FlatSea.r * slant, FlatSea.g * slant, FlatSea.b * slant, 1f));
        Quad(new Rect(v.Centre.x - v.Span * 4f, v.Centre.z - v.Span * 4f, v.Span * 8f, v.Span * 8f), Vector3.zero);
        GL.End();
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
