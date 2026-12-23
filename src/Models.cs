using System;
using System.Collections.Generic;
using HarmonyLib;
using SeaPower;
using UnityEngine;
using UnityEngine.Rendering;

namespace SensorView;

/// <summary>
/// Draws the units' real meshes (the game's own currently active level of detail, so animated parts and damage come along) as flat,
/// translucent, brightly tinted solids in the contact's colour. Overlapping surfaces add up, which gives the glow; with the game's bloom
/// left on (GlowBloom) the bright parts bleed. Nothing is changed on the game's own renderers or materials.
/// </summary>
internal static class Models
{
    private sealed class Cache
    {
        internal readonly List<MeshFilter> Filters = new List<MeshFilter>();
        internal readonly List<MeshFilter> Pilots = new List<MeshFilter>();  // aircraft crew ([Crew] / *pilot*): drawn black (to-do 110)
        internal readonly List<MeshFilter> Glass = new List<MeshFilter>();   // canopy glass, windshields, windows: drawn see-through after the body
        internal readonly List<MeshFilter> Ground = new List<MeshFilter>(), Fences = new List<MeshFilter>(), Lattice = new List<MeshFilter>();   // a fixed land site's
        internal bool Site;
        // munitions still on the pylons / rails / launchers (unlaunched WeaponBase objects the game parents to the station): drawn with
        // the unit, not part of its size or shape (nose, radome rules) - user 2026-11-03: "aircraft ... look like they carry nothing"
        internal readonly List<MeshFilter> Carried = new List<MeshFilter>();
        internal readonly List<Cat> CarriedCats = new List<Cat>();   // each one's weapon group (its Munition models switch)
        internal float Radius;
        internal int Frame = -1000;
        internal bool HasNose;
        internal Vector3 NoseLocal;
        internal Vector3 CentreLocal;
        internal float HalfWidth;
        internal float Length;
        internal Vector3 SternLocal;
        internal Vector3 LocalMin, LocalMax;   // the model's box in the unit's own axes
    }

    private static readonly Dictionary<ObjectBase, Cache> _caches = new Dictionary<ObjectBase, Cache>();
    /// <summary>Units whose model was drawn this frame (their symbol is left out).</summary>
    internal static readonly HashSet<ObjectBase> Drawn = new HashSet<ObjectBase>();
    /// <summary>The followed contact whose model stood at its real place this frame, not at the map's (fair modes); what ends on it ends there (Scene.DrawnOff).</summary>
    internal static ObjectBase AtRealPlace;
    private static readonly List<MeshFilter> _scratch = new List<MeshFilter>();
    private static Material _material;
    private static bool _materialTried;
    private static Material _depthMat, _frontMat;   // front surface only: depth pass, then colour where nearest
    private static Material _edgeMat;                // edge lines (ModelEdges), drawn a little in front
    private static bool _frontTried, _wroteDepth;
    private static Camera _cam;
    private static readonly List<MeshFilter> _flatLater = new List<MeshFilter>();   // parts whose shaded copy is not ready yet

    /// <summary>Called from Camera.onPostRender, before the line drawing.</summary>
    internal static void Draw(Camera cam, List<Contact> contacts)
    {
        if (!_preCull) Drawn.Clear();
        if (!_preCull) _bodiesDrawn.Clear();   // (models off: the towed gear keeps its end marks)
        else { _lit.Clear(); _litFrame = Time.frameCount; }
        _wroteDepth = false;
        _cam = cam;
        if (!Views.Map && !Plugin.ModelsBy.Any || !Features.Ours(Feature.Models)) return;   // (a camera view has its own Models switch)
        if (_material == null)
        {
            if (_materialTried) return;
            _materialTried = true;
            _material = MakeMaterial();
            if (_material == null) return;
        }
        bool everything = Plugin.Visibility.Value == Plugin.VisibilityMode.Everything;
        Vector3 camPos = cam.transform.position, fwd = cam.transform.forward;
        float wppScale = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight);
        if (!_preCull) LitDepth();

        for (int i = 0; i < contacts.Count; i++)
        {
            Contact c = contacts[i];
            // With fair play on, only own units are drawn where they really are; a track's symbol sits at the estimated position, a model could not.
            // fair play: identified tracks are drawn at the position the sensors estimate (the model's heading is still the real one)
            if (c.Obj == null || c.LabelOnly) continue;   // strict fair: no model, the game's own 3D view decides
            if (c.IsCountermeasure)
            {
                // noisemakers and sea decoys: their own model, yellow, see-through and glowing (to-do 123, user 2026-12-15); chaff has
                // none (the game's own effect only). Too small on the screen: the canister mark instead (SceneCountermeasures).
                Scene.CmKind k = Scene.KindOfCm(c.Obj);
                if (k != Scene.CmKind.Noisemaker && k != Scene.CmKind.SeaDecoy) continue;
                float nf = (c.Live ? 1f : 0.5f) * (1f - c.Dim);
                if (DrawOne(c.Obj, c.Pos, Style.Countermeasure, GlowOpacity * nf, camPos, fwd, wppScale, GlowMinPixels, GlowGain(), Cats.Of(c.Obj), nf, seeThrough: true))
                    Drawn.Add(c.Obj);
                continue;
            }
            // fair mode: an identified track has its hull; an unidentified one only while the game's own option "Hide Unidentified
            // In 3D" is off (the game hides those models then too). Drawn where the track is drawn (estimate or held position).
            bool fairHull = Plugin.ContactEllipses.Value || Plugin.MapContacts.Value ? (c.Identified || !HideUnidentified()) : c.Identified;
            // an unidentified submarine never gets a hull in fair mode, whatever the Hide unidentified option (user 2026-10-29)
            if (!c.Identified && c.Domain == 2) fairHull = false;
            // a map: its flat original shows an unidentified contact's symbol, its shape would name it
            if (Views.Flat) fairHull = c.Identified;
            if (!(everything || c.Own || (Plugin.FairModels.Value && fairHull))) continue;
            // the type's own model settings (options menu: Ship / Air / Anti-surface / Anti-air / Etc)
            Cat cat = Cats.Of(c.Obj);
            if (!Views.Map && !Plugin.ModelsBy.On(cat)) continue;   // (a camera view has its own Models switch)
            float fade = (c.Live ? 1f : 0.5f) * (c.Place == 2 ? 0.5f : 1f) * (1f - c.Dim);   // lost track / place / dimmed
            float a = Mathf.Clamp01(Plugin.ModelOpacityBy.Get(cat)) * fade;
            // fair modes: an identified track you spectate has its model where it really is - at the map's spot it jumps with every
            // plot update (user 2026-12-17: "looks choppy"); its symbol and label stay at the map's spot. Strict: outsiders have no
            // model, so only an ally or neutral is snapped
            bool real = !Views.Map && !everything && !c.Own && c.Identified && c.Obj == Runner.Spectated;
            Vector3 at = real ? c.Obj.transform.position : c.Pos;
            // a ship keeps its own height (only moved sideways to the map's spot): pinned to sea level, a sinking ship was pushed
            // back up every frame (user 2026-12-17: "like superman trying to push ship down"); a ship's height gives nothing away
            // (ground units too: their symbol sits at sea level, the model stays on its own ground rather than inside a hill)
            if (c.Domain == 0) at.y = c.Obj.transform.position.y;
            _level = Views.Flat && !c.Own;
            if (DrawOne(c.Obj, at, c.Color, a, camPos, fwd, wppScale, Views.Map && Views.Now.ModelMinPixels > 0f ? Views.Now.ModelMinPixels : Plugin.ModelMinPixelsBy.Get(cat), Mathf.Max(0.1f, Plugin.ModelGlowBy.Get(cat) * M.StyleGain), cat, fade))
            {
                Drawn.Add(c.Obj);
                if (real && !_preCull) AtRealPlace = c.Obj;
            }
            _level = false;
        }
        // fair mode: anti-ship / land-attack missiles nobody tracks, close to the camera - the model alone (Runner.ModelOnly)
        if (!everything && !Views.Flat)
            foreach (var (obj, col) in Runner.ModelOnly)
                if (obj != null && !obj.IsDestroyed)
                {
                    Cat cat = Cats.Of(obj);
                    if (Plugin.ModelsBy.On(cat))
                        DrawOne(obj, obj.transform.position, col, Mathf.Clamp01(Plugin.ModelOpacityBy.Get(cat)), camPos, fwd, wppScale,
                                Plugin.ModelMinPixelsBy.Get(cat), Mathf.Max(0.1f, Plugin.ModelGlowBy.Get(cat) * M.StyleGain), cat);
                }

        DrawBodies(camPos, fwd, wppScale);

        // the depth written for the front surfaces must not hide explosions or lines drawn after the models
        if (_wroteDepth) GL.Clear(true, false, Color.black);
        if (Time.frameCount % 600 == 0) Prune();
    }

    /// <summary>One unit's model, drawn at p (its real position, or the spot its track is drawn at); false when too small or no mesh.</summary>
    // ---- glowing see-through models of small gear (to-do 123): noisemakers, towed decoys, towed MAD birds, dipping sonars ----------

    private const float GlowOpacity = 0.45f, GlowMinPixels = 3f;

    /// <summary>The units' model glow (the ship setting), so the gear glows like the rest.</summary>
    private static float GlowGain() => Mathf.Max(0.1f, Plugin.ModelGlowBy.Get(new Cat(Kind.Ship, Role.Unit)) * M.StyleGain);

    private static readonly List<(GameObject go, Color col, Vector3 at, float least)> _bodiesNext = new List<(GameObject, Color, Vector3, float)>(), _bodiesNow = new List<(GameObject, Color, Vector3, float)>();
    private static readonly HashSet<GameObject> _bodiesDrawn = new HashSet<GameObject>();
    private static readonly Dictionary<GameObject, (List<MeshFilter> parts, int frame)> _bodyParts = new Dictionary<GameObject, (List<MeshFilter>, int)>();

    /// <summary>A towed body (SceneCables.DrawTow) to draw as a glowing model; queued in the scene pass, drawn with the models of the
    /// next frame (its transform is read then, so it sits where it is). at: the cable's end, least: how long it is drawn at least (world units; a Nixie is 6 ft long),
    /// growing out from there. Maps have it at true size.</summary>
    internal static void QueueBody(GameObject go, Color col, Vector3 at, float least)
    {
        if (go == null || _bodiesNext.Count >= 200) return;
        // (the top view window draws the scene too: one entry per body)
        for (int i = 0; i < _bodiesNext.Count; i++)
            if (_bodiesNext[i].go == go) { if (_bodiesNext[i].least <= 0f && !Views.Map) _bodiesNext[i] = (go, col, at, least); return; }
        _bodiesNext.Add((go, col, at, Views.Map ? 0f : least));
    }

    private static int _bodiesFrame = -1;

    private static void DrawBodies(Vector3 camPos, Vector3 fwd, float wppScale)
    {
        _minPart = 0f;
        _bodiesDrawn.Clear();
        // the queue moves on once a frame, not once a draw: with the top view window both cameras draw the same bodies
        if (_bodiesFrame != Time.frameCount)
        {
            _bodiesFrame = Time.frameCount;
            _bodiesNow.Clear();
            _bodiesNow.AddRange(_bodiesNext);
            _bodiesNext.Clear();
        }
        if (_material == null) return;
        float gain = GlowGain();
        bool fronts = FrontMaterials();
        foreach (var (go, col, at, least) in _bodiesNow)
        {
            if (go == null || !go.activeInHierarchy || _bodiesDrawn.Contains(go)) continue;
            List<MeshFilter> parts = BodyParts(go, out Bounds b);
            if (parts.Count == 0) continue;
            float depth = Vector3.Dot(b.center - camPos, fwd);
            if (depth <= 0.001f) continue;
            float size = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)), grow = least > 0f && size > 1e-6f && !Views.Map ? Mathf.Max(1f, least / size) : 1f;
            if (size * grow / (wppScale * depth) < GlowMinPixels) continue;
            Matrix4x4 move = grow > 1f ? Matrix4x4.Translate(at) * Matrix4x4.Scale(new Vector3(grow, grow, grow)) * Matrix4x4.Translate(-at) : Matrix4x4.identity;
            // its nearest surface, then its edges brighter over it: the units' holographic look, which the game's bloom makes glow
            if (fronts)
            {
                _depthMat.SetPass(0);
                DrawList(parts, grow > 1f, move);
                _frontMat.color = new Color(col.r * gain * GlowOpacity, col.g * gain * GlowOpacity, col.b * gain * GlowOpacity, GlowOpacity);
                _frontMat.SetPass(0);
                DrawList(parts, grow > 1f, move);
                _edgeMat.SetInt("_ZTest", (int)CompareFunction.LessEqual);
                float bright = gain * 1.5f;
                _edgeMat.color = new Color(col.r * bright, col.g * bright, col.b * bright, 1f);
                _edgeMat.SetPass(0);
                EdgeList(parts, grow > 1f, move);
                _wroteDepth = true;
            }
            else
            {
                _material.color = new Color(col.r * gain, col.g * gain, col.b * gain, GlowOpacity);
                _material.SetPass(0);
                DrawList(parts, grow > 1f, move);
            }
            _bodiesDrawn.Add(go);
        }
        if (_bodyParts.Count > 200) _bodyParts.Clear();
    }

    private static List<MeshFilter> BodyParts(GameObject go, out Bounds b)
    {
        if (!_bodyParts.TryGetValue(go, out var e) || Time.frameCount - e.frame > 300)
        {
            var list = new List<MeshFilter>();
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(false))
            {
                var r = mf != null ? mf.GetComponent<MeshRenderer>() : null;
                if (mf.sharedMesh != null && r != null) list.Add(mf);
            }
            e = (list, Time.frameCount);
            _bodyParts[go] = e;
        }
        b = default;
        bool any = false;
        foreach (MeshFilter mf in e.parts)
        {
            var r = mf != null ? mf.GetComponent<MeshRenderer>() : null;
            if (r == null) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any ? e.parts : _noParts;
    }

    private static readonly List<MeshFilter> _noParts = new List<MeshFilter>();

    private static bool DrawOne(ObjectBase obj, Vector3 p, Color color, float a, Vector3 camPos, Vector3 fwd, float wppScale, float minPixels, float gain, Cat cat, float fade = 1f, bool seeThrough = false)
    {
        Vector3 shift = p - obj.transform.position;
        bool shifted = shift.sqrMagnitude > 1e-10f;
        Matrix4x4 move = Matrix4x4.Translate(shift);
        float depth = Vector3.Dot(p - camPos, fwd);
        if (depth <= 0.001f) return false;
        // a unit last seen far too small to draw is looked at again only once a second or so
        float mini = Views.Miniature(obj);
        if (mini <= 0f && _caches.TryGetValue(obj, out Cache old) && old.Radius * 2f / (wppScale * depth) < minPixels * 0.5f
            && Time.frameCount - old.Frame <= 60) return false;
        Cache cache = Get(obj);
        if (cache.Filters.Count == 0) return false;
        float pixels = cache.Radius * 2f / (wppScale * depth);
        _minPart = 0f;
        if (mini > pixels && pixels > 0f)
        {
            // a camera view's miniature: scaled up round its own place; parts that would be under about 1.5 pixels are left out (a ship has
            // a hundred of them)
            float grow = mini / pixels;
            _minPart = 1.5f * wppScale * depth / grow;
            move = Matrix4x4.Translate(p) * Matrix4x4.Scale(new Vector3(grow, grow, grow)) * Level(obj) * Matrix4x4.Translate(-obj.transform.position);
            shifted = true;
            pixels = mini;
        }
        else if (_level)
        {
            move = Matrix4x4.Translate(p) * Level(obj) * Matrix4x4.Translate(-obj.transform.position);
            shifted = true;
        }
        if (mini <= 0f && pixels < minPixels) return false;
        // solid = the model opacity setting is ignored, the lost-track fade still applies (bug list 2026-11-12 #25)
        if (!seeThrough && obj is WeaponBase && LookSettings.MunitionsOpaque.Of(Cats.Of(obj))) a = fade;   // a munition is drawn solid, whatever the model opacity
        if (Views.Map) a = fade;   // (a map piece is solid)
        float shown = a;
        if (Plugin.AircraftSolid.Value && obj.IsAirUnit && !(obj is WeaponBase)) a = fade;   // aircraft solid, only their glass see-through (user 2026-11-09)
        // front surface only: lay the model's depth down first, then its colour only where it is the nearest surface - still
        // see-through, but decks and inner parts no longer stack into a bright blob (user 2026-11-02)
        int mode = ShadeMode();
        // (the CPU style has an opacity of its own, solid by default: at the 30 % of the glowing styles it was mostly the dark behind it)
        if (mode == 1) shown = a = fade * (Views.Map || obj is WeaponBase && LookSettings.MunitionsOpaque.Of(Cats.Of(obj)) ? 1f : Mathf.Clamp(Plugin.ShadeOpacity.Value, 0.05f, 1f));
        // (behind a see-through model the line's own copies would show)
        bool outlined = mode == 1 && Plugin.ShadeOutline.Value && a > 0.95f * fade && pixels >= Plugin.EdgeMinPixels.Value && FrontMaterials();
        if (outlined && _cam != null)
        {
            // its silhouette: the model a pixel off to four sides in a bright tone, before itself
            Color line = Color.Lerp(color, Color.white, 0.35f);
            _frontMat.color = new Color(line.r * a, line.g * a, line.b * a, a);
            _frontMat.SetPass(0);
            float px = Mathf.Clamp(Plugin.ShadeOutlineWidth.Value, 0.5f, 5f) * wppScale * depth;
            Vector3 r = _cam.transform.right * px, u = _cam.transform.up * px;
            for (int k = 0; k < 4; k++) DrawParts(cache, true, Matrix4x4.Translate((k < 2 ? r : -r) + (k % 2 == 0 ? u : -u)) * move);
        }
        if (cache.Ground.Count > 0 && !_preCull) SiteList(cache.Ground, shifted, move, color, fade * 0.9f, 0.15f, -fwd * Mathf.Max(0.5f * wppScale * depth, 0.3f / Runner.MetersPerUnit));
        if (mode == 3)
        {
            // game lighting: the body goes into the camera's own render pass (submitted in OnPreCull); here only the extras below
            if (_preCull) { _lit.Add((cache, shifted, move)); SubmitLit(cache, shifted, move, color, a); return true; }
        }
        else if (mode == 0)
        {
            bool front = (Views.Map || Plugin.FrontOnlyBy.On(cat)) && FrontMaterials();
            DrawFlatSurface((cache, shifted), move, DrawLiveSurface, front, color, a, gain);
            _wroteDepth |= front;
        }
        else if ((Views.Map || Plugin.FrontOnlyBy.On(cat)) && FrontMaterials())
        {
            _depthMat.SetPass(0);
            if (mode == 1) DepthShaded(cache, shifted, move);
            // (an addon's camera may stand very far off: the depth lies half a pixel behind the surface there, or rounding speckles it)
            else if (Views.Map) DrawParts(cache, true, Matrix4x4.Translate(fwd * (0.5f * wppScale * depth)) * move);
            else DrawParts(cache, shifted, move);
            var flat = new Color(color.r * gain * a, color.g * gain * a, color.b * gain * a, a);   // premultiplied, as Sprites/Default
            if (mode == 2) { GpuShade.Begin(color, a, _cam); DrawParts(cache, shifted, move); }
            else if (mode == 1) DrawShaded(cache, shifted, move, color, _frontMat, new Color(a, a, a, a), flat);
            else
            {
                _frontMat.color = flat;
                _frontMat.SetPass(0);
                DrawParts(cache, shifted, move);
            }
            _wroteDepth = true;
        }
        else
        {
            var flat = new Color(color.r * gain, color.g * gain, color.b * gain, a);
            if (mode == 2) { GpuShade.Begin(color, a, _cam); DrawParts(cache, shifted, move); }
            else if (mode == 1) DrawShaded(cache, shifted, move, color, _material, new Color(1f, 1f, 1f, a), flat);
            else
            {
                _material.color = flat;
                _material.SetPass(0);
                DrawParts(cache, shifted, move);
            }
        }
        // a fixed site: its buildings' own textures over the side colour (only over a depth pass, else hidden walls would show), then the fences
        if (cache.Site && Plugin.LandSiteDetail.Value && mode != 3 && _wroteDepth && (Views.Map || Plugin.FrontOnlyBy.On(cat)))
            SiteList(cache.Filters, shifted, move, color, fade * SiteTexture, SiteSide, Vector3.zero);
        if (cache.Fences.Count > 0) SiteList(cache.Fences, shifted, move, color, fade, SiteSide, Vector3.zero);
        // antennas and other cut-out equipment: only the holes from the texture, the colour is the body's (2026-12-22: radar antennas stood nearly black)
        if (cache.Lattice.Count > 0) SiteList(cache.Lattice, shifted, move, mode == 0 ? color : color * 0.6f, fade, 1f, Vector3.zero, holesOnly: true);
        // edge lines (the outline): with the flat look, or always ([Models] EdgeLines)
        var em = Plugin.ModelEdges.Value;
        if (em != Plugin.EdgeMode.Off && (em == Plugin.EdgeMode.Always || ShadeMode() == 0) && pixels >= Plugin.EdgeMinPixels.Value && FrontMaterials())
        {
            bool front = Plugin.FrontOnlyBy.On(cat);
            float ea = Mathf.Clamp01(Plugin.EdgeOpacity.Value) * Mathf.Clamp01(shown / Mathf.Max(0.01f, Plugin.ModelOpacityBy.Get(cat)));
            if (ea > 0.005f)
            {
                _edgeMat.SetInt("_ZTest", (int)(front ? CompareFunction.LessEqual : CompareFunction.Always));
                float eg = gain * Plugin.EdgeGlow.Value * ea;
                _edgeMat.color = new Color(color.r * eg, color.g * eg, color.b * eg, ea);
                _edgeMat.SetPass(0);
                EdgeList(cache.Filters, shifted, move);
                if (cache.Carried.Count > 0) EdgeList(cache.Carried, shifted, move);
            }
        }
        // pilots: near-black figures, depth-tested so only the part the cockpit opening shows is seen (game lighting: submitted with
        // their own textures in SubmitLit instead)
        if (cache.Pilots.Count > 0 && ShadeMode() != 3)
        {
            if (FrontMaterials())
            {
                _frontMat.color = new Color(0.035f, 0.035f, 0.04f, 1f);   // premultiplied, opaque
                _frontMat.SetPass(0);
            }
            else
            {
                _material.color = new Color(0.035f, 0.035f, 0.04f, 1f);
                _material.SetPass(0);
            }
            DrawList(cache.Pilots, shifted, move);
        }
        // glass: a dark see-through tint over the body (as in game: canopies and windshields you can see into); game lighting:
        // submitted with the body instead (SubmitGlass)
        if (cache.Glass.Count > 0 && ShadeMode() != 3)
        {
            _material.color = new Color(0.10f + color.r * 0.15f, 0.14f + color.g * 0.15f, 0.18f + color.b * 0.15f, 0.45f * Mathf.Min(1f, shown / 0.3f));
            _material.SetPass(0);
            DrawList(cache.Glass, shifted, move);
        }
        return true;
    }

    /// <summary>
    /// Model shading (ModelShade): every part from its shaded copy, the vertex colours carrying the light (material colour = white x
    /// opacity, premultiplied for the front material); parts whose copy is not ready yet are drawn flat after them.
    /// </summary>
    private static void DrawShaded(Cache cache, bool shifted, Matrix4x4 move, Color baseCol, Material mat, Color white, Color flat)
    {
        mat.color = white;
        mat.SetPass(0);
        _flatLater.Clear();
        ShadeList(cache.Filters, shifted, move, baseCol);
        if (cache.Carried.Count > 0) ShadeList(cache.Carried, shifted, move, baseCol);
        if (_flatLater.Count == 0) return;
        mat.color = flat;
        mat.SetPass(0);
        DrawList(_flatLater, shifted, move);
    }

    private static void EdgeList(List<MeshFilter> list, bool shifted, Matrix4x4 move)
    {
        for (int k = 0; k < list.Count; k++)
        {
            MeshFilter mf = list[k];
            if (mf == null || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
            Mesh e = ModelEdges.Get(mf.sharedMesh);
            if (e == null) continue;
            Matrix4x4 local = mf.transform.localToWorldMatrix;
            Graphics.DrawMeshNow(e, shifted ? move * local : local);
        }
    }

    /// <summary>
    /// How models are shaded now: 0 flat (shading off, or no shader and the fallback is flat), 1 on the CPU (ModelShade), 2 on the
    /// graphics card (GpuShade). The graphics card when [Models] ShadeOnGpu is on and its shader bundle loaded; else [Models] ShadeFallback.
    /// </summary>
    private static int ShadeMode()
    {
        // an addon's camera: shaded on the graphics card, else plain (game lighting goes to the main camera only)
        if (Views.Map) return _cam != null && GpuShade.Ready ? 2 : 0;
        if (!ModelShade.On || _cam == null) return 0;
        if (GameLit) return 3;
        if (Plugin.ShadeOnGpu.Value && GpuShade.Ready) return 2;
        return Plugin.ShadeFallback.Value == Plugin.ShadeFallbackMode.CpuShading ? 1 : 0;
    }

    // ---- game lighting ([Models] ShadeGameLighting): the game's Standard shader, lit only by the game's own sun and sky ----

    // [0] smooth, [1] with the game's normal map (Standard needs the _NORMALMAP keyword per material, not per property block)
    private static readonly Material[] _litOpaque = new Material[2], _litFade = new Material[2];
    private static bool _litTried, _preCull;
    private static MaterialPropertyBlock _litProps;
    private static int _litLayer = -2;
    private static readonly int ColorId = Shader.PropertyToID("_Color"), BumpId = Shader.PropertyToID("_BumpMap"),
        BumpScaleId = Shader.PropertyToID("_BumpScale"), OcclusionId = Shader.PropertyToID("_OcclusionMap"),
        OcclusionStrengthId = Shader.PropertyToID("_OcclusionStrength"), MainStId = Shader.PropertyToID("_MainTex_ST"),
        GlossId = Shader.PropertyToID("_Glossiness"), MetallicId = Shader.PropertyToID("_Metallic");

    /// <summary>The surface detail borrowed from one game material (null maps = none).</summary>
    private sealed class Detail
    {
        internal Texture Normal, Occlusion;
        internal float NormalScale = 1f;
        internal Vector4 St = new Vector4(1f, 1f, 0f, 0f);
    }
    private static readonly Dictionary<Material, Detail> _details = new Dictionary<Material, Detail>();
    private static readonly Dictionary<MeshFilter, Material[]> _partMats = new Dictionary<MeshFilter, Material[]>();
    private static readonly HashSet<string> _shadersLogged = new HashSet<string>();
    private static readonly string[] NormalNames = { "_BumpMap", "_NormalMap", "_Normal", "_NormalTex", "_Bump" };
    private static readonly string[] OcclusionNames = { "_OcclusionMap", "_Occlusion", "_AO", "_AOMap", "_AmbientOcclusion" };
    private static readonly string[] AlbedoNames = { "_MainTex", "_BaseMap", "_Albedo", "_AlbedoMap", "_Diffuse" };

    /// <summary>Game lighting is chosen and its Standard materials exist. Not in the hybrid view: its bodies are drawn in
    /// OnPostRender, after the camera's own pass the lit bodies would join, so they were never drawn (bug list 2026-11-12 #23);
    /// hybrid falls back to the other shading.</summary>
    internal static bool GameLit => ModelShade.On && Plugin.ShadeGameLighting.Value && !Plugin.HybridView.Value && LitMaterials() && _litLayer >= 0;

    /// <summary>
    /// A layer the game does not use (no name, not in the camera's own mask), for our models; -1 when none. Chosen once from the
    /// camera's original mask (Runner keeps it).
    /// </summary>
    internal static int LitLayer(int originalMask)
    {
        if (_litLayer != -2) return _litLayer;
        _litLayer = -1;
        for (int i = 31; i >= 8; i--)
            if (string.IsNullOrEmpty(LayerMask.LayerToName(i)) && (originalMask & (1 << i)) == 0) { _litLayer = i; break; }
        Plugin.Log.LogInfo(_litLayer >= 0 ? $"Game lighting: models on free layer {_litLayer}" : "Game lighting: no free layer - off");
        return _litLayer;
    }

    private static bool LitMaterials()
    {
        if (_litOpaque[0] != null) return true;
        if (_litTried) return false;
        _litTried = true;
        Shader sh = Shader.Find("Standard");
        if (sh == null) { Plugin.Log.LogWarning("Game lighting: the game has no Standard shader - off"); return false; }
        for (int n = 0; n < 2; n++)
        {
            _litOpaque[n] = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            // see-through: Standard's "Transparent" mode (premultiplied), writing depth so a hull hides its own inside
            Material f = _litFade[n] = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            f.SetFloat("_Mode", 3f);
            f.SetOverrideTag("RenderType", "Transparent");
            f.SetInt("_SrcBlend", (int)BlendMode.One);
            f.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            f.SetInt("_ZWrite", 1);
            f.DisableKeyword("_ALPHATEST_ON");
            f.DisableKeyword("_ALPHABLEND_ON");
            f.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            f.renderQueue = 3000;
            if (n == 1) { _litOpaque[n].EnableKeyword("_NORMALMAP"); f.EnableKeyword("_NORMALMAP"); }
        }
        _litProps = new MaterialPropertyBlock();
        return true;
    }

    /// <summary>The normal / occlusion maps of a game material, found by the usual property names (logged once per shader).</summary>
    private static Detail DetailOf(Material m)
    {
        if (m == null) return null;
        if (_details.TryGetValue(m, out Detail d)) return d;
        d = new Detail();
        try
        {
            d.Normal = FirstTexture(m, NormalNames, out string nName);
            d.Occlusion = FirstTexture(m, OcclusionNames, out _);
            if (d.Normal != null && m.HasProperty(BumpScaleId)) d.NormalScale = m.GetFloat(BumpScaleId);
            // tiling: Standard reads every map with _MainTex_ST - take the game's albedo tiling, else the normal map's own
            string st = null;
            foreach (string a in AlbedoNames) if (m.HasProperty(a)) { st = a; break; }
            if (st == null) st = nName;
            if (st != null) { Vector2 sc = m.GetTextureScale(st), of = m.GetTextureOffset(st); d.St = new Vector4(sc.x, sc.y, of.x, of.y); }
            string shader = m.shader != null ? m.shader.name : "?";
            if (_shadersLogged.Add(shader))
                Plugin.Log.LogInfo($"Game lighting: shader '{shader}' textures [{string.Join(", ", m.GetTexturePropertyNames())}] -> normal " +
                                   $"{(d.Normal != null ? nName : "none")}, occlusion {(d.Occlusion != null ? "yes" : "none")}");
        }
        catch (Exception e) { Plugin.LogOnce("litdetail", e); }
        if (d.Normal == null && d.Occlusion == null) d = null;
        _details[m] = d;
        return d;
    }

    private static Texture FirstTexture(Material m, string[] names, out string found)
    {
        foreach (string n in names)
            if (m.HasProperty(n) && m.GetTexture(n) is Texture t && t != null) { found = n; return t; }
        found = null;
        return null;
    }

    private static Material[] PartMaterials(MeshFilter mf)
    {
        if (_partMats.TryGetValue(mf, out Material[] mats)) return mats;
        var mr = mf.GetComponent<MeshRenderer>();
        mats = mr != null ? mr.sharedMaterials : new Material[0];
        _partMats[mf] = mats;
        return mats;
    }

    /// <summary>From Runner's OnPreCull (game camera, view on, not hybrid): the models of this frame go into the camera's render pass.</summary>
    internal static void Submit(Camera cam, List<Contact> contacts)
    {
        _preCull = true;
        try { Draw(cam, contacts); }
        finally { _preCull = false; }
    }

    private static readonly List<(Cache cache, bool shifted, Matrix4x4 move)> _lit = new List<(Cache, bool, Matrix4x4)>();   // the bodies this frame's camera pass drew
    private static int _litFrame = -1;

    /// <summary>
    /// Game lighting: the camera drew the bodies before the terrain, and their depth went when the terrain's was cleared. What is drawn after that is tested
    /// against it - a land site's ground, fences and antennas, edge lines - so it is laid down again first, for every body in the picture (2026-12-23: the
    /// ground was painted over the site's launchers, trucks and roofs, and over an aircraft in front of it). Only when there is such a thing: it is one more
    /// pass over all models.
    /// </summary>
    private static void LitDepth()
    {
        if (_litFrame != Time.frameCount || _lit.Count == 0 || ShadeMode() != 3) return;
        bool wanted = Plugin.ModelEdges.Value == Plugin.EdgeMode.Always && Plugin.EdgeOpacity.Value > 0.005f;
        for (int i = 0; i < _lit.Count && !wanted; i++)
        {
            Cache c = _lit[i].cache;
            wanted = c.Ground.Count > 0 || c.Fences.Count > 0 || c.Lattice.Count > 0;
        }
        if (!wanted || !FrontMaterials()) return;
        _minPart = 0f;
        _depthMat.SetPass(0);
        foreach (var (cache, shifted, move) in _lit)
        {
            DrawParts(cache, shifted, move);
            // (canopies and crew are the camera's too: a canopy stands out over its hull)
            if (cache.Glass.Count > 0) DrawList(cache.Glass, shifted, move);
            if (cache.Pilots.Count > 0) DrawList(cache.Pilots, shifted, move);
        }
        _wroteDepth = true;
    }

    private static void SubmitLit(Cache cache, bool shifted, Matrix4x4 move, Color color, float a)
    {
        float sm = Plugin.ShadeGameSmoothness.Value, me = Plugin.ShadeGameMetallic.Value;
        if (_litOpaque[0].GetFloat(GlossId) != sm || _litOpaque[0].GetFloat(MetallicId) != me)
            foreach (Material m in new[] { _litOpaque[0], _litOpaque[1], _litFade[0], _litFade[1] }) { m.SetFloat(GlossId, sm); m.SetFloat(MetallicId, me); }
        Material[] mats = a >= 0.99f ? _litOpaque : _litFade;
        var col = new Color(color.r, color.g, color.b, a);
        bool shadows = Plugin.ShadeGameShadows.Value, detail = Plugin.ShadeGameDetail.Value;
        SubmitList(cache.Filters, shifted, move, mats, col, shadows, detail);
        if (cache.Carried.Count > 0) SubmitList(cache.Carried, shifted, move, mats, col, shadows, detail);
        if (cache.Pilots.Count > 0) SubmitPilots(cache.Pilots, shifted, move, shadows);
        if (cache.Glass.Count > 0) SubmitGlass(cache.Glass, shifted, move, color, a);
    }

    /// <summary>
    /// Game lighting: canopy glass in the camera pass too, as the game's see-through Standard (fade) with the dark tint the flat pass
    /// used - depth-tested against the body there (drawn after the pass it showed through the body; user 2026-12-17).
    /// </summary>
    private static void SubmitGlass(List<MeshFilter> list, bool shifted, Matrix4x4 move, Color color, float shown)
    {
        var tint = new Color(0.10f + color.r * 0.15f, 0.14f + color.g * 0.15f, 0.18f + color.b * 0.15f, 0.45f * Mathf.Min(1f, shown / 0.3f));
        for (int k = 0; k < list.Count; k++)
        {
            MeshFilter mf = list[k];
            if (mf == null || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
            Matrix4x4 local = mf.transform.localToWorldMatrix;
            Matrix4x4 m = shifted ? move * local : local;
            Mesh mesh = mf.sharedMesh;
            for (int s = 0; s < Mathf.Max(1, mesh.subMeshCount); s++)
            {
                _litProps.Clear();
                _litProps.SetColor(ColorId, tint);
                Graphics.DrawMesh(mesh, m, _litFade[0], _litLayer, _cam, s, _litProps, ShadowCastingMode.Off, false);
            }
        }
    }

    /// <summary>
    /// Game lighting: aircrew with their own game materials (full texture, lit by the game's sun and sky), in the same camera pass as the
    /// body - so the solid body hides them and they show only through the canopy glass (user 2026-12-17; were near-black figures).
    /// </summary>
    private static void SubmitPilots(List<MeshFilter> list, bool shifted, Matrix4x4 move, bool shadows)
    {
        ShadowCastingMode cast = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        for (int k = 0; k < list.Count; k++)
        {
            MeshFilter mf = list[k];
            if (mf == null || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
            Material[] own = PartMaterials(mf);
            if (own.Length == 0) continue;
            Matrix4x4 local = mf.transform.localToWorldMatrix;
            Matrix4x4 m = shifted ? move * local : local;
            Mesh mesh = mf.sharedMesh;
            for (int s = 0; s < Mathf.Max(1, mesh.subMeshCount); s++)
            {
                Material mat = own[Mathf.Min(s, own.Length - 1)];
                if (mat != null) Graphics.DrawMesh(mesh, m, mat, _litLayer, _cam, s, null, cast, shadows);
            }
        }
    }

    private static void SubmitList(List<MeshFilter> list, bool shifted, Matrix4x4 move, Material[] mats, Color col, bool shadows, bool detail)
    {
        ShadowCastingMode cast = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        for (int k = 0; k < list.Count; k++)
        {
            MeshFilter mf = list[k];
            if (mf == null || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
            Matrix4x4 local = mf.transform.localToWorldMatrix;
            Matrix4x4 m = shifted ? move * local : local;
            Mesh mesh = mf.sharedMesh;
            Material[] game = detail ? PartMaterials(mf) : null;
            for (int s = 0; s < Mathf.Max(1, mesh.subMeshCount); s++)
            {
                // DrawMesh copies the property block, so one block is reused: reset it for each draw
                _litProps.Clear();
                _litProps.SetColor(ColorId, col);
                Detail d = game != null && game.Length > 0 ? DetailOf(game[Mathf.Min(s, game.Length - 1)]) : null;
                Material mat = mats[0];
                if (d != null)
                {
                    _litProps.SetVector(MainStId, d.St);
                    if (d.Normal != null) { mat = mats[1]; _litProps.SetTexture(BumpId, d.Normal); _litProps.SetFloat(BumpScaleId, d.NormalScale); }
                    if (d.Occlusion != null) { _litProps.SetTexture(OcclusionId, d.Occlusion); _litProps.SetFloat(OcclusionStrengthId, 1f); }
                }
                Graphics.DrawMesh(mesh, m, mat, _litLayer, _cam, s, _litProps, cast, shadows);
            }
        }
    }

    /// <summary>The depth pass from the same meshes the shaded colour pass draws (else the two flicker against each other).</summary>
    private static void DepthShaded(Cache cache, bool shifted, Matrix4x4 move)
    {
        DepthList(cache.Filters, shifted, move);
        if (cache.Carried.Count > 0) DepthList(cache.Carried, shifted, move);
    }

    private static void DepthList(List<MeshFilter> list, bool shifted, Matrix4x4 move)
    {
        for (int k = 0; k < list.Count; k++)
        {
            MeshFilter mf = list[k];
            if (mf == null || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
            Matrix4x4 local = mf.transform.localToWorldMatrix;
            Matrix4x4 m = shifted ? move * local : local;
            if (ModelShade.DrawCopy(mf, m)) continue;
            Mesh mesh = mf.sharedMesh;
            if (mesh.subMeshCount <= 1) Graphics.DrawMeshNow(mesh, m);
            else for (int s = 0; s < mesh.subMeshCount; s++) Graphics.DrawMeshNow(mesh, m, s);
        }
    }

    private static void ShadeList(List<MeshFilter> list, bool shifted, Matrix4x4 move, Color baseCol)
    {
        for (int k = 0; k < list.Count; k++)
        {
            MeshFilter mf = list[k];
            if (mf == null || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
            Matrix4x4 local = mf.transform.localToWorldMatrix;
            bool ok;
            try { ok = ModelShade.Draw(mf, shifted ? move * local : local, baseCol, _cam); }
            catch (Exception e) { Plugin.LogOnce("model-shade", e); ok = false; }
            if (!ok) _flatLater.Add(mf);
        }
    }

    /// <summary>Every active part's mesh with the current material, at its world (or shifted) place.</summary>
    private static void DrawParts(Cache cache, bool shifted, Matrix4x4 move)
    {
        DrawList(cache.Filters, shifted, move);
        if (cache.Carried.Count > 0) DrawList(cache.Carried, shifted, move);
    }

    private static void DrawLiveSurface((Cache cache, bool shifted) surface, Matrix4x4 move) =>
        DrawParts(surface.cache, surface.shifted, move);

    private static void DrawFlatSurface<T>(T parts, Matrix4x4 at, Action<T, Matrix4x4> draw, bool front, Color color, float a, float gain)
    {
        if (front)
        {
            _depthMat.SetPass(0);
            draw(parts, at);
        }
        Material mat = front ? _frontMat : _material;
        float tint = front ? gain * a : gain;
        mat.color = new Color(color.r * tint, color.g * tint, color.b * tint, a);
        mat.SetPass(0);
        draw(parts, at);
    }

    /// <summary>The live flat model passes on a preview model. Immediate GL keeps both passes in the preview's matrices.</summary>
    internal static void DrawSurfacePreview(List<(Mesh mesh, Matrix4x4 local)> parts, Matrix4x4 at, bool frontOnly,
                                            Color color, float a, float gain)
    {
        if (_material == null) return;
        DrawFlatSurface(parts, at, DrawSurfaceTriangles, frontOnly && FrontMaterials(), color, a, gain);
    }

    private static void DrawSurfaceTriangles(List<(Mesh mesh, Matrix4x4 local)> parts, Matrix4x4 at)
    {
        GL.Begin(GL.TRIANGLES);
        try
        {
            GL.Color(Color.white);
            foreach (var (mesh, local) in parts)
            {
                if (!MeshReader.Get(mesh, out MeshReader.Data data) || data.Verts == null || data.Tris == null) continue;
                Matrix4x4 m = at * local;
                foreach (int i in data.Tris) GL.Vertex(m.MultiplyPoint3x4(data.Verts[i]));
            }
        }
        finally { GL.End(); }
    }

    /// <summary>The model being drawn keeps its course only: no pitch, no bank (a map that must not tell a climb from a dive, Views.Flat).</summary>
    private static bool _level;

    private static Matrix4x4 Level(ObjectBase obj)
    {
        if (!_level) return Matrix4x4.identity;
        Quaternion q = obj.transform.rotation;
        Vector3 ahead = q * Vector3.forward;
        ahead.y = 0f;
        if (ahead.sqrMagnitude < 1e-6f) return Matrix4x4.identity;
        return Matrix4x4.Rotate(Quaternion.LookRotation(ahead, Vector3.up) * Quaternion.Inverse(q));
    }

    /// <summary>Parts with a radius under this (world units, true size) are left out of a miniature; 0 = all are drawn.</summary>
    private static float _minPart;

    private static void DrawList(List<MeshFilter> list, bool shifted, Matrix4x4 move)
    {
        for (int k = 0; k < list.Count; k++)
        {
            MeshFilter mf = list[k];
            if (mf == null || !mf.gameObject.activeInHierarchy) continue;
            Mesh mesh = mf.sharedMesh;
            if (mesh == null) continue;
            Matrix4x4 local = mf.transform.localToWorldMatrix;
            if (_minPart > 0f && local.MultiplyVector(mesh.bounds.extents).magnitude < _minPart) continue;
            Matrix4x4 m = shifted ? move * local : local;
            // every material slot: a part made of several (Resolute's hull plating: accent, deck ...) drew only its first one
            int subs = mesh.subMeshCount;
            if (subs <= 1) Graphics.DrawMeshNow(mesh, m);
            else for (int s = 0; s < subs; s++) Graphics.DrawMeshNow(mesh, m, s);
        }
    }

    // ---- loose meshes: the models of the "?" pictures (ModelPreview.cs), which are not game objects ---------------------------------

    private static int _looseTest;   // 0 not tried, 1 Graphics.DrawMeshNow follows the picture's matrices, 2 it does not
    private static readonly int CameraPosId = Shader.PropertyToID("_WorldSpaceCameraPos");

    /// <summary>
    /// Whether Graphics.DrawMeshNow follows matrices loaded with GL.LoadProjectionMatrix / GL.modelview into a render texture, as
    /// the "?" pictures set them. Tried once and logged: a quad moved right by its model matrix must light the right half of a
    /// 16 px target and leave the left half dark. False: the pictures send their models triangle by triangle (Scene.DrawParts).
    /// Changes the render target, viewport and matrices: the caller sets its own again after.
    /// </summary>
    internal static bool LooseReady()
    {
        if (_looseTest != 0) return _looseTest == 1;
        _looseTest = 2;
        if (_material == null && !_materialTried) { _materialTried = true; _material = MakeMaterial(); }
        if (_material == null) return false;
        RenderTexture prev = RenderTexture.active;
        RenderTexture rt = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGB32);
        var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        var quad = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        quad.SetVertices(new List<Vector3> { new Vector3(-0.5f, -1f, 0f), new Vector3(-0.5f, 1f, 0f), new Vector3(0.5f, 1f, 0f), new Vector3(0.5f, -1f, 0f) });
        quad.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        GL.PushMatrix();
        try
        {
            RenderTexture.active = rt;
            GL.Viewport(new Rect(0f, 0f, 16f, 16f));
            GL.Clear(true, true, Color.black);
            // a camera at z = -5 looking along +z, 2 x 2 units wide (the pictures' own way of building their view matrix)
            Matrix4x4 view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(new Vector3(0f, 0f, -5f), Quaternion.identity, Vector3.one).inverse;
            GL.LoadProjectionMatrix(GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-1f, 1f, -1f, 1f, 0.1f, 10f), false));
            GL.modelview = view;
            _material.color = Color.white;
            _material.SetPass(0);
            Graphics.DrawMeshNow(quad, Matrix4x4.Translate(new Vector3(0.5f, 0f, 0f)));
            tex.ReadPixels(new Rect(0f, 0f, 16f, 16f), 0, 0);
            Color left = tex.GetPixel(3, 8), right = tex.GetPixel(12, 8);
            if (left.r < 0.2f && right.r > 0.5f) _looseTest = 1;
            // control (2026-11-11: the first run read 0.00 on both sides, so nothing was drawn or the read-back failed): the same
            // right half through GL, which the pictures' lines use and which is known to work. Control dark too = the test itself
            // is at fault (read-back / target), not DrawMeshNow.
            GL.Clear(true, true, Color.black);
            _material.SetPass(0);
            GL.Begin(GL.QUADS);
            GL.Color(Color.white);
            GL.Vertex3(0f, -1f, 0f); GL.Vertex3(0f, 1f, 0f); GL.Vertex3(1f, 1f, 0f); GL.Vertex3(1f, -1f, 0f);
            GL.End();
            tex.ReadPixels(new Rect(0f, 0f, 16f, 16f), 0, 0);
            Plugin.Log.LogInfo($"\"?\" picture models: control quad through GL reads left {tex.GetPixel(3, 8).r:0.00}, right {tex.GetPixel(12, 8).r:0.00} (expected 0.00 / 1.00; " +
                               "both 0.00 = the test's read-back is at fault, not DrawMeshNow)");
            Plugin.Log.LogInfo($"\"?\" picture models: Graphics.DrawMeshNow {(_looseTest == 1 ? "follows" : "does NOT follow")} the picture's matrices " +
                               $"(left {left.r:0.00}, right {right.r:0.00}) - models drawn {(_looseTest == 1 ? "as meshes on the graphics card" : "triangle by triangle, far level of detail")}");
        }
        catch (Exception e) { Plugin.LogOnce("loose-test", e); }
        finally
        {
            GL.PopMatrix();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.Destroy(tex);
            UnityEngine.Object.Destroy(quad);
        }
        return _looseTest == 1;
    }

    /// <summary>
    /// One model that is not a game object (a "?" picture's ship, aircraft or munition), in the live look: its depth first, then its
    /// colour on the nearest surface only - shaded by the model shader (GpuShade, the [Models] Shade* settings, light on the picture's
    /// camera axes) when that is loaded, else the flat front-surface colour - then its edge lines unless [Models] EdgeLines is off.
    /// parts: each mesh with its matrix inside the model; at: the model's place in the picture. Needs LooseReady. The caller clears
    /// the depth after its last model (as Draw does), so the lines it draws later are not hidden.
    /// </summary>
    internal static void DrawLoose(List<(Mesh mesh, Matrix4x4 local)> parts, Matrix4x4 at, Color color, float a, float gain,
                                   Vector3 camPos, Vector3 camForward, Vector3 camRight, Vector3 camUp)
    {
        if (_material == null || parts == null || parts.Count == 0) return;
        void All()
        {
            for (int k = 0; k < parts.Count; k++)
            {
                Mesh mesh = parts[k].mesh;
                if (mesh == null) continue;
                Matrix4x4 m = at * parts[k].local;
                int subs = mesh.subMeshCount;
                if (subs <= 1) Graphics.DrawMeshNow(mesh, m);
                else for (int s = 0; s < subs; s++) Graphics.DrawMeshNow(mesh, m, s);
            }
        }
        bool front = FrontMaterials();
        if (front)
        {
            _depthMat.SetPass(0);
            All();
            if (GpuShade.Ready)
            {
                // the shader reads the camera position for its rim, sheen and two-sided normals: the picture's while this model is
                // drawn, then the game camera's again
                Vector4 gameCam = Shader.GetGlobalVector(CameraPosId);
                Shader.SetGlobalVector(CameraPosId, new Vector4(camPos.x, camPos.y, camPos.z, 1f));
                GpuShade.Begin(color, a, camForward, camRight, camUp);
                All();
                Shader.SetGlobalVector(CameraPosId, gameCam);
            }
            else
            {
                _frontMat.color = new Color(color.r * gain * a, color.g * gain * a, color.b * gain * a, a);   // premultiplied
                _frontMat.SetPass(0);
                All();
            }
        }
        else
        {
            _material.color = new Color(color.r * gain, color.g * gain, color.b * gain, a);
            _material.SetPass(0);
            All();
        }
        // edge lines as the live rule: with the flat look, or always ([Models] EdgeLines)
        var em = Plugin.ModelEdges.Value;
        if (!front || em == Plugin.EdgeMode.Off || (GpuShade.Ready && em != Plugin.EdgeMode.Always)) return;
        float ea = Mathf.Clamp01(Plugin.EdgeOpacity.Value);
        if (ea <= 0.005f) return;
        _edgeMat.SetInt("_ZTest", (int)CompareFunction.LessEqual);
        float eg = gain * Plugin.EdgeGlow.Value * ea;
        _edgeMat.color = new Color(color.r * eg, color.g * eg, color.b * eg, ea);
        _edgeMat.SetPass(0);
        for (int k = 0; k < parts.Count; k++)
        {
            Mesh e = ModelEdges.Get(parts[k].mesh);
            if (e != null) Graphics.DrawMeshNow(e, at * parts[k].local);
        }
    }

    /// <summary>The two Hidden/Internal-Colored materials for front surface only (depth only; colour tested against it); false if missing.</summary>
    private static bool FrontMaterials()
    {
        if (_depthMat != null && _frontMat != null) return true;
        if (_frontTried) return false;
        _frontTried = true;
        Shader shader = Shader.Find("Hidden/Internal-Colored");
        if (shader == null) { Plugin.Log.LogWarning("Hidden/Internal-Colored not found: front surface only is off."); return false; }
        Material Make(BlendMode src, BlendMode dst, int zWrite)
        {
            var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            m.SetInt("_SrcBlend", (int)src);
            m.SetInt("_DstBlend", (int)dst);
            m.SetInt("_Cull", (int)CullMode.Off);
            m.SetInt("_ZWrite", zWrite);
            m.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            return m;
        }
        _depthMat = Make(BlendMode.Zero, BlendMode.One, 1);              // writes depth, no colour
        _frontMat = Make(BlendMode.One, BlendMode.OneMinusSrcAlpha, 0);  // premultiplied colour, nearest surface only
        _edgeMat = Make(BlendMode.One, BlendMode.OneMinusSrcAlpha, 0);   // edge lines, pulled toward the camera so they win over their faces
        _edgeMat.SetFloat("_ZBias", -4f);
        return true;
    }

    private static readonly List<Transform> _flameRoots = new List<Transform>();

    private static void AddWeaponFlames(WeaponBase wb)
    {
        var subs = wb?._weaponInstance?._subModels;
        if (subs == null) return;
        foreach (WeaponSubModel sm in subs)
            if (sm != null && sm._type == WeaponSubModel.Type.AFTERBURNER && sm._subModel != null) _flameRoots.Add(sm._subModel);
    }

    private static bool UnderFlame(Transform t)
    {
        for (int i = 0; i < _flameRoots.Count; i++) if (t.IsChildOf(_flameRoots[i])) return true;
        return false;
    }

    private static bool HideUnidentified()
    {
        try { return Singleton<OptionsManager>.InstanceExists() && Singleton<OptionsManager>.Instance.HideUnidentifiedIn3D; }
        catch { return true; }
    }

    /// <summary>The unit's drawn parts right now (Radome reads their shape).</summary>
    internal static List<MeshFilter> FiltersOf(ObjectBase obj) => obj == null ? null : Get(obj).Filters;

    /// <summary>
    /// The unit's parts as its most detailed model has them, whatever level of detail the game shows now - for rules that look at the shape once and keep the
    /// answer (Radome). The game swaps in simpler models with distance: the A-6E's from 0.5 nm on has no laser turret, so its beam came out of the nose for the
    /// rest of the mission when it was first drawn from afar; the S-3A's lies turned, its radar came out amidships (2026-12-23). All levels stay loaded, the
    /// game only switches their holders. Empty while the unit is not shown at all. DetailedGlassOf: its glass parts (canopies,
    /// windshields, sensor windows - an F-35's EOTS is one under the nose), which FiltersOf leaves out.
    /// </summary>
    internal static List<MeshFilter> DetailedOf(ObjectBase obj) => obj == null ? null : MostDetailed(obj).Filters;
    internal static List<MeshFilter> DetailedGlassOf(ObjectBase obj) => obj == null ? null : MostDetailed(obj).Glass;

    private static (ObjectBase obj, int frame, Cache cache) _detail;

    private static Cache MostDetailed(ObjectBase obj)
    {
        Cache now = Get(obj);
        if (now.Filters.Count == 0 || !HasLevels(obj)) return now;
        if (_detail.obj == obj && _detail.frame == Time.frameCount) return _detail.cache;
        var cache = new Cache();
        Refresh(obj, cache, detailed: true);
        if (cache.Radius < 0.6f * now.Radius) cache = now;   // (a model whose detailed body is not made of plain meshes: as it is shown)
        _detail = (obj, Time.frameCount, cache);
        return cache;
    }

    /// <summary>The meshes under one part of a unit (a radar's mount, a dish, a propeller) as its most detailed model has them; the ones shown for a unit with one level.</summary>
    internal static void DetailedUnder(Transform part, ObjectBase owner, List<MeshFilter> into)
    {
        into.Clear();
        bool levels = HasLevels(owner);
        part.GetComponentsInChildren(levels, into);
        if (!levels) return;
        int n = 0;
        for (int i = 0; i < into.Count; i++) if (into[i] != null && OnInDetail(into[i].transform, owner)) into[n++] = into[i];
        into.RemoveRange(n, into.Count - n);
    }

    private static bool HasLevels(ObjectBase obj) => obj != null && obj._obp != null && obj._obp._lodLevels > 0 && obj._obp._meshesObject != null;

    /// <summary>The part would show if the game showed the most detailed level: all above it is on - the holders of the levels aside - and it is not a simpler level's.</summary>
    private static bool OnInDetail(Transform part, ObjectBase obj)
    {
        // (the game's own naming, ObjectBaseLoader: a simpler copy is called like the part + "_lod1", "_lod2" - for copies kept outside the holders)
        string n = part.name;
        int at = n.LastIndexOf("_lod", StringComparison.OrdinalIgnoreCase);
        if (at >= 0 && at + 4 < n.Length && n[at + 4] >= '1' && n[at + 4] <= '9') return false;
        for (Transform t = part; t != null && t != obj.transform; t = t.parent)
        {
            int level = LevelOf(t.gameObject, obj._obp);
            if (level > 0 || level < 0 && !t.gameObject.activeSelf) return false;
        }
        return true;
    }

    /// <summary>The level of detail (0 = the most detailed) this object holds the parts of; -1 for any other object.</summary>
    private static int LevelOf(GameObject go, ObjectBaseParameters obp)
    {
        for (int i = 0; i < obp._meshesObject.Length; i++) if (obp._meshesObject[i] == go) return i;
        if (obp._damagedMeshesObject != null)
            for (int i = 0; i < obp._damagedMeshesObject.Length; i++) if (obp._damagedMeshesObject[i] == go) return i;
        return -1;
    }

    /// <summary>A part's box in the world, also while the game hides it (a hidden renderer's own box may be an old one).</summary>
    internal static Bounds BoxOf(MeshFilter mf, MeshRenderer mr)
    {
        if (mf.gameObject.activeInHierarchy) return mr.bounds;
        Bounds b = mf.sharedMesh.bounds;
        Matrix4x4 m = mf.transform.localToWorldMatrix;
        Vector3 e = b.extents, x = m.MultiplyVector(new Vector3(e.x, 0f, 0f)), y = m.MultiplyVector(new Vector3(0f, e.y, 0f)), z = m.MultiplyVector(new Vector3(0f, 0f, e.z));
        return new Bounds(m.MultiplyPoint3x4(b.center), 2f * new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                                                                       Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)));
    }

    /// <summary>Half the size of the unit as the renderers show it right now, in world units (0 if it has no active mesh).</summary>
    internal static float RadiusOf(ObjectBase obj)
    {
        return obj == null ? 0f : Get(obj).Radius;
    }

    /// <summary>The front tip of the unit's model (its seeker head for a missile); the unit's position when no mesh is known.</summary>
    internal static Vector3 NoseOf(ObjectBase obj)
    {
        Cache cache = Get(obj);
        return cache.HasNose ? obj.transform.TransformPoint(cache.NoseLocal) : obj.transform.position;
    }

    /// <summary>A point on the model's centre line, frac of the way from the tail (0) to the nose tip (1); the unit's position when no mesh is known.</summary>
    internal static Vector3 SeekerPointOf(ObjectBase obj, float frac)
    {
        Cache cache = Get(obj);
        if (!cache.HasNose) return obj.transform.position;
        float z = Mathf.Lerp(cache.LocalMin.z, cache.LocalMax.z, Mathf.Clamp01(frac));
        return obj.transform.TransformPoint(new Vector3(cache.NoseLocal.x, cache.NoseLocal.y, z));
    }

    /// <summary>The model's largest size (a weapon's length), in world units; twice the bounds radius when no mesh is known.</summary>
    internal static float LengthOf(ObjectBase obj)
    {
        if (obj == null) return 0f;
        Cache cache = Get(obj);
        return cache.HasNose && cache.Length > 0f ? cache.Length : cache.Radius * 2f;
    }

    /// <summary>The model's height in the unit's own axes (bottom to top), in world units; the bounds radius when no mesh is known.</summary>
    internal static float HeightOf(ObjectBase obj)
    {
        if (obj == null) return 0f;
        Cache cache = Get(obj);
        return cache.HasNose ? cache.LocalMax.y - cache.LocalMin.y : cache.Radius;
    }

    internal static float MiddleSize(Vector3 size) =>
        Mathf.Max(Mathf.Min(size.x, size.y), Mathf.Min(Mathf.Max(size.x, size.y), size.z));

    /// <summary>The model's width (the middle of its three sizes: a weapon's body or fin span, not its length), in world units.</summary>
    internal static float WidthOf(ObjectBase obj)
    {
        if (obj == null) return 0f;
        Cache cache = Get(obj);
        return cache.HasNose && cache.HalfWidth > 0f ? cache.HalfWidth * 2f : cache.Radius;
    }

    /// <summary>The aft end of the model, low down (where the propellers are); the unit's position when no mesh is known.</summary>
    internal static Vector3 SternOf(ObjectBase obj)
    {
        Cache cache = Get(obj);
        return cache.HasNose ? obj.transform.TransformPoint(cache.SternLocal) : obj.transform.position;
    }

    /// <summary>
    /// A point in the unit's own axes pulled inside its hull: along the length to within 3 % of the bow and stern, across and up to
    /// the middle 60 % of the beam and height (so a bow tube point stays in the rounded bow). Unchanged when no mesh is known.
    /// </summary>
    /// <summary>True when a world point lies inside the unit's model box grown by 'margin' of its size each way (no box: true).</summary>
    internal static bool InBox(ObjectBase obj, Vector3 world, float margin)
    {
        if (obj == null) return true;
        Cache cache = Get(obj);
        if (!cache.HasNose) return true;
        Vector3 l = obj.transform.InverseTransformPoint(world), size = cache.LocalMax - cache.LocalMin, grow = size * margin;
        Vector3 lo = cache.LocalMin - grow, hi = cache.LocalMax + grow;
        return l.x >= lo.x && l.x <= hi.x && l.y >= lo.y && l.y <= hi.y && l.z >= lo.z && l.z <= hi.z;
    }

    internal static Vector3 InsideHull(ObjectBase obj, Vector3 local)
    {
        if (obj == null) return local;
        Cache cache = Get(obj);
        if (!cache.HasNose) return local;
        Vector3 min = cache.LocalMin, max = cache.LocalMax, c = (min + max) * 0.5f, half = (max - min) * 0.5f;
        float margin = (max.z - min.z) * 0.03f;
        return new Vector3(Mathf.Clamp(local.x, c.x - half.x * 0.6f, c.x + half.x * 0.6f),
                           Mathf.Clamp(local.y, c.y - half.y * 0.6f, c.y + half.y * 0.6f),
                           Mathf.Clamp(local.z, min.z + margin, max.z - margin));
    }

    /// <summary>The middle of the unit's model; the unit's position when no mesh is known.</summary>
    internal static Vector3 CenterOf(ObjectBase obj)
    {
        Cache cache = Get(obj);
        return cache.HasNose ? obj.transform.TransformPoint(cache.CentreLocal) : obj.transform.position;
    }

    /// <summary>
    /// How wide a cone ending on this unit should be: a weapon's body radius (its cross-section, not its length), otherwise the
    /// unit's overall size (a cone on a ship covers the whole ship).
    /// </summary>
    internal static float ConeRadiusOf(ObjectBase obj)
    {
        if (obj == null) return 0f;
        Cache cache = Get(obj);
        if (obj is WeaponBase && cache.HasNose && cache.HalfWidth > 0f) return cache.HalfWidth;
        return cache.Radius;
    }

    private static Cache Get(ObjectBase obj)
    {
        if (!_caches.TryGetValue(obj, out Cache cache))
        {
            cache = new Cache();
            _caches[obj] = cache;
        }
        if (Time.frameCount - cache.Frame > 3) Refresh(obj, cache);
        return cache;
    }

    /// <summary>A glass part: named so (glass / windshield / window) or with a glass shader.</summary>
    private static bool IsGlass(MeshFilter mf, MeshRenderer mr)
    {
        string n = mf.name.ToLowerInvariant();
        if (n.Contains("glass") || n.Contains("windshield") || n.Contains("window")) return true;
        Material m = mr.sharedMaterial;
        return m != null && m.shader != null && m.shader.name.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>A part the game draws with a cut-out texture (alpha test: railings, nets, hull numbers).</summary>
    private static bool IsCutout(MeshRenderer mr)
    {
        Material m = mr.sharedMaterial;
        if (m == null) return false;
        if (m.shader != null && m.shader.name.IndexOf("Cutout", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        int q = m.renderQueue;
        return q >= 2450 && q < 2500;   // AlphaTest queue
    }

    /// <summary>Collects the renderers that are active right now (the game switches level of detail and damage models by activating objects).</summary>
    private static void Refresh(ObjectBase obj, Cache cache, bool detailed = false)
    {
        cache.Frame = Time.frameCount;
        cache.Filters.Clear();
        cache.Glass.Clear();
        cache.Ground.Clear();
        cache.Fences.Clear();
        cache.Lattice.Clear();
        cache.Site = false;
        cache.Pilots.Clear();
        cache.Carried.Clear();
        cache.CarriedCats.Clear();
        // afterburner / rocket-motor flames: not drawn at all (user 2026-11-10, to-do 100: "take it out, includes munition too" - the
        // P-700 Shipwreck's flame read as a solid block). Aircraft: AircraftParameters._afterburnerObject; weapons (and munitions
        // still on the unit): their WeaponInstance sub-models of type AFTERBURNER
        _flameRoots.Clear();
        Transform acFlame = (obj as Aircraft)?.Ap?._afterburnerObject?.transform;
        if (acFlame != null) _flameRoots.Add(acFlame);
        AddWeaponFlames(obj as WeaponBase);
        Transform root = obj.transform;
        var obp = obj._obp;
        if (obp != null && obp._visibleObjectsParent != null) root = obp._visibleObjectsParent.transform;
        _scratch.Clear();
        // the whole unit, not only its model root: a mod may re-parent parts beside it (the Resolute's walls and plating sat outside
        // _visibleObjectsParent and were not drawn)
        obj.transform.GetComponentsInChildren(detailed, _scratch);
        if (detailed) _scratch.RemoveAll(mf => mf == null || !OnInDetail(mf.transform, obj));
        // towed arrays and decoys (TowedSystem._attachedObject, stowed or streamed out on the cable) are not part of the unit's model
        // or size: a cone or beam on the ship would be stretched to take in the tow (the stowed SLQ-25 sat 312 nm away)
        _towRoots.Clear();
        if (obp?._towedSystems != null)
            foreach (TowedSystem ts in obp._towedSystems)
                if (ts?._attachedObject != null) _towRoots.Add(ts._attachedObject.transform);
        // other units under this one (aircraft and helicopters on deck, in the hangar or on an elevator - FlightDeck parents them to
        // the ship until launch; a towed decoy's noisemaker) are drawn as themselves, not as part of this unit's model or size
        // - except munitions not yet launched: those are the loadout hanging on the unit (WeaponSystemHardpoint
        // .createAmmunitionObjectInstance parents each one to its station) and are drawn with it (Carried)
        _childUnits.Clear();
        _carriedRoots.Clear();
        _carriedWeapons.Clear();
        obj.transform.GetComponentsInChildren(true, _childUnits);
        foreach (ObjectBase child in _childUnits)
        {
            if (child == null || child == obj || child.transform == obj.transform) continue;
            if (child is WeaponBase cw && cw._launchTime <= 0.0 && !Runner.IsCountermeasureType(cw)) { _carriedRoots.Add(child.transform); _carriedWeapons.Add(cw); AddWeaponFlames(cw); }
            else _towRoots.Add(child.transform);
        }
        bool site = obj is LandUnit land && !land._isMobile
                                && obp is LandUnitParameters lp && lp._landUnitSubType is not (
                                    LandUnitParameters.LandUnitSubType.MobileUnit or LandUnitParameters.LandUnitSubType.Bridge
                                    or LandUnitParameters.LandUnitSubType.OilRig);
        bool any = false;
        Bounds bounds = default;
        int noMesh = 0, noRenderer = 0, off = 0, shadowOnly = 0, crew = 0, multi = 0;
        foreach (MeshFilter mf in _scratch)
        {
            if (mf == null || mf.sharedMesh == null) { noMesh++; continue; }
            if (UnderTow(mf.transform)) continue;
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            if (mr == null) { noRenderer++; continue; }
            if (!mr.enabled) { off++; continue; }
            if (mr.shadowCastingMode == ShadowCastingMode.ShadowsOnly) { shadowOnly++; continue; }
            // the crew figures on deck are their own parts (named crew / *_crew, ObjectBaseLoader): left out of the view. Not on aircraft
            // and helicopters: there the [Crew] part is the pilot in the cockpit (user 2026-11-02: "aircraft don't have pilot inside")
            bool crewPart = obp != null && obp._crewRenderers != null && obp._crewRenderers.Contains(mr);
            if (!obj.IsAirUnit && crewPart) { crew++; continue; }
            // aircraft: the pilot is drawn black, as the game shows a figure in the cockpit (user 2026-11-10, to-do 110)
            if (obj.IsAirUnit && !(obj is WeaponBase) && (crewPart || mf.name.IndexOf("pilot", System.StringComparison.OrdinalIgnoreCase) >= 0))
            { cache.Pilots.Add(mf); continue; }
            // a part far from the unit is not part of its model: parts outside the model root only within 500 m of the unit, any part
            // within 10 km (2026-10-28: something under a Spruance far away made it ~160 nm across, and every cone and beam on it with it)
            bool outside = root != obj.transform && !mf.transform.IsChildOf(root);
            float limit = outside ? NearPart : FarPart;
            Bounds pb = detailed ? BoxOf(mf, mr) : mr.bounds;
            float away = (pb.center - obj.transform.position).magnitude;
            if (away > limit || pb.extents.magnitude > limit) { FarReport(obj, mf, away); continue; }
            if (_carriedRoots.Count > 0 && CarriedBy(mf.transform) is WeaponBase cw2)
            {
                {
                    Cat cc = Cats.Carried(obj, cw2);
                    // the munition's own weapon group decides (Carried munitions + Munition models in its section), as once it is launched
                    if (LookSettings.CarriedMunitions.Of(cc) && Plugin.ModelsBy.On(cc)) { cache.Carried.Add(mf); cache.CarriedCats.Add(cc); }
                }
                continue;
            }
            if (mf.sharedMesh.subMeshCount > 1) multi++;
            if (outside && _outsideNames.Count < 12) _outsideNames.Add(mf.name);
            if (UnderFlame(mf.transform)) continue;
            // a fixed site's ground (roads, pads, runways) and its fences: drawn with the game's own textures (SiteGround / SiteFences)
            if (site && (Plugin.LandSiteDetail.Value || Plugin.ModelSkipGroundPlates.Value) && IsGround(mf, pb, obj.transform.position.y))
            { if (Plugin.LandSiteDetail.Value && HasPicture(mf)) cache.Ground.Add(mf); SiteReport(obj, mf, mr, pb, "ground"); continue; }
            if (site && Plugin.LandSiteDetail.Value && (IsCutout(mr) || IsSeeThrough(mr)) && HasPicture(mf))
            {
                // a fence runs round the site; what is no wider than a piece of equipment is one (the same 60 m as Scene.HitBoxRadius)
                bool piece = Mathf.Max(pb.size.x, pb.size.z) <= 60f / Runner.MetersPerUnit;
                (piece ? cache.Lattice : cache.Fences).Add(mf);
                SiteReport(obj, mf, mr, pb, piece ? "lattice" : "fence");
                continue;
            }
            if (site) { cache.Site = true; SiteReport(obj, mf, mr, pb, "body"); }
            // glass (canopies, windshields, windows): see-through after the body, not part of the solid model
            if (IsGlass(mf, mr)) { cache.Glass.Add(mf); continue; }
            // railings, nets, hull numbers: flat cards the game cuts out with a texture - drawn solid they are panels (user
            // 2026-11-09 "guardrails"); left out
            if (Plugin.ModelSkipCutouts.Value && IsCutout(mr)) continue;
            cache.Filters.Add(mf);
            if (!any) { bounds = pb; any = true; }
            else bounds.Encapsulate(pb);
        }
        cache.Radius = any ? bounds.extents.magnitude : 0f;
        if (!detailed) PartsReport(obj, root, cache.Filters.Count, noMesh, noRenderer, off, shadowOnly, crew, multi);
        if (!detailed && cache.Filters.Count == 0 && DrawLog.On) EmptyReport(obj, noMesh, noRenderer, off, shadowOnly, crew);
        _outsideNames.Clear();

        // the nose: front-most point of all meshes in the unit's own axes, centred across
        cache.HasNose = false;
        Transform t = obj.transform;
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
        foreach (MeshFilter mf in cache.Filters)
        {
            Bounds lb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 local = t.InverseTransformPoint(mf.transform.TransformPoint(corner));
                min = Vector3.Min(min, local);
                max = Vector3.Max(max, local);
                cache.HasNose = true;
            }
        }
        if (cache.HasNose) cache.NoseLocal = new Vector3((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f, max.z);
        if (cache.HasNose) cache.CentreLocal = (min + max) * 0.5f;
        if (cache.HasNose) { cache.LocalMin = min; cache.LocalMax = max; }
        if (cache.HasNose)
        {
            Vector3 size = max - min;
            cache.HalfWidth = MiddleSize(size) * 0.5f;
            cache.Length = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            cache.SternLocal = new Vector3((min.x + max.x) * 0.5f, Mathf.Lerp(min.y, max.y, 0.2f), min.z);
        }
        _scratch.Clear();
    }

    /// <summary>
    /// A fixed site's ground (roads, pads, runways, the picture under the whole site): a broad sheet at the height the site stands on whose surface looks up
    /// nearly everywhere. Judged by its triangles, not by its box (2026-12-23): the SA-5's flat square has one stray triangle 62 ft up, the NATO early warning
    /// station's lies over a low hill (both were solid slabs), while an air base's blast walls, barrels and lamps fill a box as low as a road's (they were
    /// painted flat, or left out). By shape only - no names, and no shader: ports draw gravel heaps up to 88 ft high with the game's ground shader. Measured on
    /// the base game's 160 fixed sites: the 84 sheets are 98.9 % level or more with 0.8 % walls at most, the next part (a boat quay) 93.7 % with 6.3 % walls.
    /// </summary>
    private static bool IsGround(MeshFilter mf, Bounds bounds, float groundY)
    {
        const float metre = 1f / Runner.MetersPerUnit, near = 3f * metre;
        float narrow = Mathf.Min(bounds.size.x, bounds.size.z);
        if (narrow < 25f * metre || bounds.size.y > 0.1f * narrow || bounds.min.y - near > groundY || bounds.max.y + near < groundY) return false;
        Mesh mesh = mf.sharedMesh;
        if (_ground.TryGetValue(mf, out var known) && known.mesh == mesh) return known.ground;
        bool ground = bounds.size.y <= Mathf.Max(metre, 0.004f * narrow) && Mathf.Abs(bounds.center.y - groundY) <= near;   // by its box, until (or if never) its triangles are read
        if (!MeshReader.Get(mesh, out MeshReader.Data d) || d.Verts == null || d.Tris == null) return ground;
        Matrix4x4 m = mf.transform.localToWorldMatrix;
        // all / level (under 25 degrees) / standing (over 60 degrees) / at the site's height
        float all = 0f, level = 0f, wall = 0f, there = 0f;
        for (int i = 0; i + 2 < d.Tris.Length; i += 3)
        {
            Vector3 a = m.MultiplyPoint3x4(d.Verts[d.Tris[i]]), b = m.MultiplyPoint3x4(d.Verts[d.Tris[i + 1]]), c = m.MultiplyPoint3x4(d.Verts[d.Tris[i + 2]]);
            Vector3 n = Vector3.Cross(b - a, c - a);
            float area = n.magnitude;
            if (area <= 0f) continue;
            float up = Mathf.Abs(n.y) / area;
            all += area;
            if (up > 0.9f) level += area;
            else if (up < 0.5f) wall += area;
            if (Mathf.Abs((a.y + b.y + c.y) / 3f - groundY) <= near) there += area;
        }
        if (all > 0f) ground = level >= 0.9f * all && wall <= 0.03f * all && there >= 0.5f * all;   // (half: the rest may be a hill)
        _ground[mf] = (mesh, ground);
        return ground;
    }

    private static readonly Dictionary<MeshFilter, (Mesh mesh, bool ground)> _ground = new Dictionary<MeshFilter, (Mesh, bool)>();   // a site's broad low parts, once read; until the mission ends

    // ---- fixed land sites with the game's own textures ([Models] LandSiteDetail) ----------------------------------------------------

    private const float SiteTexture = 0.6f;      // how much of a building's texture covers its side colour
    private const float SiteSide = 0.45f;        // how far buildings and fences lean to the side colour (the ground less: roads must stay readable)
    private static Material _siteMat;
    private static bool _siteTried;

    private static bool IsSeeThrough(MeshRenderer mr) => mr.sharedMaterial != null && mr.sharedMaterial.renderQueue >= 2450;

    private static Texture PictureOf(Material m, out string name)
    {
        name = null;
        if (m == null) return null;
        if (_pictures.TryGetValue(m, out name)) return name != null ? m.GetTexture(name) : null;
        if (FirstTexture(m, AlbedoNames, out name) == null)
            // a shader with names of its own (the game's terrain decals: _Texture0 / _Texture1 beside splat maps, masks and normals): the
            // property that is called a texture or a colour and is no helper map
            foreach (string n in m.GetTexturePropertyNames())
            {
                bool Has(string part) => n.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!(Has("texture") || Has("albedo") || Has("diffuse") || Has("color")) || Has("mask") || Has("detail") || Has("normal") || Has("_nm") || Has("bump")
                    || m.GetTexture(n) == null) continue;
                name = n;
                break;
            }
        _pictures[m] = name;
        return name != null ? m.GetTexture(name) : null;
    }

    private static readonly Dictionary<Material, string> _pictures = new Dictionary<Material, string>();   // each game material's colour texture (null = none)

    private static bool HasPicture(MeshFilter mf)
    {
        foreach (Material m in PartMaterials(mf)) if (PictureOf(m, out _) != null) return true;
        return false;
    }

    /// <summary>Parts with their game textures, tinted toward the side colour (holesOnly: in the side colour itself, the texture only cuts); parts
    /// without a texture are left out.</summary>
    private static void SiteList(List<MeshFilter> list, bool shifted, Matrix4x4 move, Color side, float a, float lean, Vector3 lift, bool holesOnly = false)
    {
        if (!_siteTried)
        {
            _siteTried = true;
            Shader sh = Shader.Find("UI/Default");   // (textured with tiling and a depth test; the fill cap uses it too)
            if (sh == null) Plugin.Log.LogWarning("Shader UI/Default not found: land sites are drawn without textures.");
            else
            {
                _siteMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                _siteMat.SetVector("_TextureSampleAdd", Vector4.zero);
                _siteMat.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
            }
        }
        if (_siteMat == null || a <= 0.005f) return;
        Color tint = Color.Lerp(Color.white, side, lean);
        tint.a = Mathf.Clamp01(a);
        _siteMat.color = tint;
        // (added to the texture before the tint: white here leaves only its holes)
        _siteMat.SetVector("_TextureSampleAdd", holesOnly ? new Vector4(1f, 1f, 1f, 0f) : Vector4.zero);
        Matrix4x4 up = Matrix4x4.Translate(lift);
        foreach (MeshFilter mf in list)
        {
            if (mf == null || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null) continue;
            Material[] own = PartMaterials(mf);
            if (own.Length == 0) continue;
            Matrix4x4 local = mf.transform.localToWorldMatrix;
            Matrix4x4 m = up * (shifted ? move * local : local);
            Mesh mesh = mf.sharedMesh;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                Material game = own[Mathf.Min(s, own.Length - 1)];
                Texture t = PictureOf(game, out string name);
                if (t == null) continue;
                _siteMat.mainTexture = t;
                _siteMat.mainTextureScale = game.GetTextureScale(name);
                _siteMat.mainTextureOffset = game.GetTextureOffset(name);
                _siteMat.SetPass(0);
                Graphics.DrawMeshNow(mesh, m, s);
            }
        }
    }

    private static readonly HashSet<string> _siteReported = new HashSet<string>();

    /// <summary>Draw log on: how each part of a fixed site is drawn, once per type and part.</summary>
    private static void SiteReport(ObjectBase obj, MeshFilter mf, MeshRenderer mr, Bounds b, string how)
    {
        if (!DrawLog.On || _siteReported.Count > 400 || !_siteReported.Add(obj.ClassNameShort + "/" + mf.name)) return;
        Material m = mr.sharedMaterial;
        Texture t = PictureOf(m, out string name);
        Vector3 s = b.size * Runner.MetersPerUnit;
        Plugin.Log.LogInfo($"Site part {obj.ClassNameShort} '{mf.name}' {how}: {s.x:0} x {s.z:0} m, {s.y:0.0} m high; {(m != null ? m.name + " / " + m.shader?.name + " / queue " + m.renderQueue : "no material")}; " +
                           $"texture {(t != null ? name + " = " + t.name : "none of [" + (m != null ? string.Join(", ", m.GetTexturePropertyNames()) : "") + "]")}");
    }

    // once per unit type (to find why a mod's model draws incomplete): parts drawn, skipped by reason, and what lies outside the model root
    private static readonly HashSet<string> _reported = new HashSet<string>();
    private static readonly List<MeshRenderer> _outside = new List<MeshRenderer>();
    private static readonly List<string> _outsideNames = new List<string>();

    private static readonly List<Transform> _towRoots = new List<Transform>();
    private static readonly List<ObjectBase> _childUnits = new List<ObjectBase>();

    private static bool UnderTow(Transform t) => Under(t, _towRoots);

    private static bool Under(Transform t, List<Transform> roots)
    {
        for (int i = 0; i < roots.Count; i++)
            if (roots[i] != null && t.IsChildOf(roots[i])) return true;
        return false;
    }

    private static readonly List<Transform> _carriedRoots = new List<Transform>();
    private static readonly List<WeaponBase> _carriedWeapons = new List<WeaponBase>();

    /// <summary>The carried munition a part belongs to, or null.</summary>
    private static WeaponBase CarriedBy(Transform t)
    {
        for (int i = 0; i < _carriedRoots.Count; i++)
            if (_carriedRoots[i] != null && t.IsChildOf(_carriedRoots[i])) return _carriedWeapons[i];
        return null;
    }

    private const float NearPart = 500f / Runner.MetersPerUnit, FarPart = 10000f / Runner.MetersPerUnit;
    private static readonly HashSet<string> _farReported = new HashSet<string>();

    /// <summary>One LogOutput.log line per unit type and part name: a part left out because it lies far from the unit.</summary>
    private static void FarReport(ObjectBase obj, MeshFilter mf, float away)
    {
        string key = obj.ClassNameShort + "/" + mf.name;
        if (_farReported.Count > 200 || !_farReported.Add(key)) return;
        string parent = mf.transform.parent != null ? mf.transform.parent.name : "-";
        Plugin.Log.LogInfo($"Model parts: {obj.ClassNameShort} left out far part '{mf.name}' (parent '{parent}') {away * Runner.MetersPerUnit / 1852f:F1} nm from the unit");
    }
    private static readonly List<SkinnedMeshRenderer> _skinned = new List<SkinnedMeshRenderer>();

    private static void PartsReport(ObjectBase obj, Transform root, int drawn, int noMesh, int noRenderer, int off, int shadowOnly, int crew, int multi)
    {
        string type = obj._obp?._objectIniName ?? obj.name;
        if (_reported.Count >= 60 || !_reported.Add(type)) return;
        try
        {
            obj.transform.GetComponentsInChildren(false, _outside);
            int outside = 0;
            foreach (MeshRenderer r in _outside) if (r != null && r.enabled && !r.transform.IsChildOf(root)) outside++;
            obj.transform.GetComponentsInChildren(false, _skinned);
            if (noRenderer + off + shadowOnly + outside + _skinned.Count + multi == 0) return;
            Plugin.Log.LogInfo($"Model parts {type}: drawn {drawn} (with several materials {multi}); skipped: no mesh {noMesh}, no renderer {noRenderer}, " +
                               $"renderer off {off}, shadow only {shadowOnly}, crew {crew}; outside the model root {outside} (now drawn too" +
                               (_outsideNames.Count > 0 ? ": " + string.Join(", ", _outsideNames) : "") + $"); animated (skinned) {_skinned.Count}");
        }
        catch (System.Exception e) { Plugin.LogOnce("parts-report", e); }
        finally { _outside.Clear(); _skinned.Clear(); }
    }

    private static readonly HashSet<string> _emptyReported = new HashSet<string>();

    /// <summary>
    /// Draw log on: a unit or weapon with nothing drawable (2026-10-30: the AIM-7M's model was gone in flight) - once per type, what
    /// its model is made of: every renderer under it by kind, on / off, active or not, mesh or none.
    /// </summary>
    private static void EmptyReport(ObjectBase obj, int noMesh, int noRenderer, int off, int shadowOnly, int crew)
    {
        string type = (obj as WeaponBase)?._ap?._ammunitionFileName ?? obj._obp?._objectIniName ?? obj.name;
        if (_emptyReported.Count >= 100 || !_emptyReported.Add(type)) return;
        try
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"Model empty {type} ({obj.GetType().Name}, active {obj.gameObject.activeInHierarchy}, " +
                $"children {obj.transform.childCount}): skipped no mesh {noMesh}, no renderer {noRenderer}, off {off}, shadow only {shadowOnly}, crew {crew}; renderers:");
            int n = 0;
            foreach (Renderer r in obj.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                if (n++ >= 20) { sb.Append(" ..."); break; }
                MeshFilter mf = r.GetComponent<MeshFilter>();
                string mesh = r is SkinnedMeshRenderer sk ? (sk.sharedMesh != null ? sk.sharedMesh.name : "no mesh")
                    : mf != null ? (mf.sharedMesh != null ? mf.sharedMesh.name : "no mesh") : "-";
                sb.Append($" [{r.GetType().Name} '{r.name}' on={r.enabled} active={r.gameObject.activeInHierarchy} mesh={mesh}]");
            }
            if (n == 0) sb.Append(" none");
            Plugin.Log.LogInfo(sb.ToString());
        }
        catch (System.Exception e) { Plugin.LogOnce("empty-report", e); }
    }

    private static void Prune()
    {
        ModelShade.Prune();
        var dead = new List<ObjectBase>();
        foreach (var kv in _caches)
            if (kv.Key == null || Time.frameCount - kv.Value.Frame > 1800) dead.Add(kv.Key);
        foreach (var k in dead) _caches.Remove(k);   // (a destroyed key compares == null: remove it anyway)
        _partMats.Clear();   // game-lighting part materials: re-read on demand (drops destroyed parts)
    }

    internal static void Forget()
    {
        AtRealPlace = null;
        _detail = default;
        _lit.Clear();
        ModelShade.Forget();
        ModelEdges.Forget();
        _caches.Clear();
        _pictures.Clear();
        _ground.Clear();
        _details.Clear();    // keyed by the mission's own materials (2026-11-10: was kept across missions)
        _partMats.Clear();
    }

    /// <summary>
    /// Sprites/Default is always in a build and tints by the material colour without lighting; it blends as premultiplied
    /// alpha (the shader multiplies colour by alpha). Fallback: Hidden/Internal-Colored (untinted).
    /// </summary>
    private static Material MakeMaterial()
    {
        Shader shader = Shader.Find("Sprites/Default");
        string name = "Sprites/Default";
        if (shader == null)
        {
            shader = Shader.Find("Hidden/Internal-Colored");
            name = "Hidden/Internal-Colored";
        }
        if (shader == null)
        {
            Plugin.Log.LogError("Neither Sprites/Default nor Hidden/Internal-Colored found: models cannot be drawn.");
            return null;
        }
        Plugin.Log.LogInfo("Models drawn with shader " + name);
        var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        return m;
    }
}

/// <summary>Units the game hides (unidentified ones, with the option "hide unidentified in 3D") get their model back while the sensor view shows everything.</summary>
[HarmonyPatch(typeof(ObjectBase), nameof(ObjectBase.SetVisible))]
internal static class ForceVisible
{
    private static void Prefix(ref bool visible)
    {
        if (!visible && Runner.On && !Plugin.HybridView.Value && Plugin.ForceModels.Value && Plugin.ModelsBy.Any
            && Plugin.Visibility.Value == Plugin.VisibilityMode.Everything)
            visible = true;
    }
}
