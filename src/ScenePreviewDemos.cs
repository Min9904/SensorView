using System;
using System.Collections.Generic;
using System.Globalization;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// "?" pictures for ordinary settings (user 2026-11-10: the "?" opens a 3D picture, like the sea-skimmer one). Redone 2026-11-11
/// (plan: SensorView/PLAN-help-pictures.md):
///  - the subjects are the game's own models, assembled as the game assembles a unit (ModelPreview.cs) and drawn in the live model
///    look (Models.DrawLoose: depth, then the shaded or flat front surface, edge lines), in their side's colour;
///  - what the setting changes is drawn by the live code with the setting's real value;
///  - the camera is close on the subject (the zoom p.Distance scales it). A close picture is at true size; where a munition and its
///    range must share a picture, distances are compressed and the munition is drawn bigger than life (said in each scene);
///  - several cases take turns where the setting has them (the three preset missiles, the fixes of fair mode);
///  - no text in the picture: the help text beside it says what to look for.
/// Symbols are drawn only where the setting is about symbols (fair mode tracks, symbol sizes, sonobuoys). Labels keep their text help.
/// Topic names are "demo:&lt;id&gt;". OptionsMenu sets DemoRows to the rows shown beside the picture; values are read from them.
/// </summary>
internal static partial class Scene
{
    private sealed class Demo
    {
        internal string Title;
        internal string[] Labels;
        internal Action<PreviewSetup, Material> Draw;
    }

    private static Dictionary<string, Demo> _demos;
    private static Dictionary<string, string> _demoByLabel;

    /// <summary>The rows shown beside the open demo (set by OptionsMenu.PreviewRows); the scene reads its values from them.</summary>
    internal static List<MenuItem> DemoRows = new List<MenuItem>();

    // the game's units the pictures use (base game files)
    private const string VesselFolder = "/vessels", AircraftFolder = "/aircraft", MunitionFolder = "/ammunition";
    private const string ShipTico = "usn_cg_ticonderoga", ShipKirov = "wp_rkr_kirov", ShipUdaloy = "wp_bpk_udaloy";
    private const string SubLosAngeles = "usn_ssn_los_angeles", JetF14 = "iriaf_f-14a", JammerEa6 = "usn_ea-6b";
    private const string MissileHarpoon = "usn_rgm-84a", TorpedoMk48 = "usn_mk48";

    private static void BuildDemos()
    {
        if (_demos != null) return;
        _demos = new Dictionary<string, Demo>();
        _demoByLabel = new Dictionary<string, string>();
        void D(string id, string title, Action<PreviewSetup, Material> draw, params string[] labels)
        {
            _demos[id] = new Demo { Title = title, Labels = labels, Draw = draw };
            foreach (string l in labels) _demoByLabel[l] = id;
        }
        D("fair", "Fair mode: where tracks are drawn", DemoFair, "Mode", "Horizon limit", "Hide unidentified in 3D (game option)",
          "Map contacts (dashed symbols)", "Lost track fades over (s)", "Precise below (nm)", "Freeze position above (nm)", "Bearing-only fans",
          "Models for identified tracks", "Error ellipses (fair mode)");
        D("drawdist", "Draw distance", DemoDrawDistance, "Draw distance (nm, 0 = no limit)");
        D("sound", "Sound when zoomed out", DemoSound, "Keep sound when zoomed out", "Listener stays within (ft)");
        D("terrain", "Terrain look", DemoTerrain, "Terrain", "Terrain look", "Hill shading", "Relief (height exaggeration)", "Terrain shadows",
          "Sun direction (deg)", "Sun height (deg)", "Stepped terrain bands", "Contour lines", "Contour spacing (ft)", "Grid on land");
        D("layer", "Sonar layer", DemoLayer, "Sonar layer (thermocline)");
        D("shock", "Vapour cone at Mach 1", DemoShock, "Vapour cone at Mach 1 (game effect)");
        D("clipsea", "Beams cut at the sea surface", DemoClipSea, "Cut beams and cones at the sea surface");
        D("jamming", "Jamming", DemoJamming, "Jamming");
        D("chaff", "Countermeasures", DemoChaff, "Countermeasures", "Chaff: every puff", "Line from a decoyed weapon to the decoy",
          "Towed decoy wash (bubble cone)", "Labels on countermeasures");
        D("sizes", "Symbol sizes", DemoSizes, "Fixed real-world sizes", "Symbol size (ft)", "Smallest on screen (px)", "Symbol size (px)",
          "Symbol outline opacity");
        D("seeker", "Seeker cones", DemoSeeker, "Seeker cone opacity", "Cone end width", "Seeker start along the model", "Seeker start from the nose shape",
          "Oblique seeker cone cut", "Rounded cone ends", "Close-in field of view fill", "Semi-active receive cone opacity");
        D("beams", "Radar and laser beams", DemoBeams, "Radar beams, guidance lines and cones", "Glow round beams and cones", "Beam glow width (x beam)",
          "Beam glow strength", "Illuminator beams start at the dish", "Illuminator dish aim tolerance (deg)", "CIWS radar beams", "Laser designators",
          "Laser beam radius (ft)", "Laser beam minimum width (px)");
        D("rings", "Range and radar rings", DemoRings, "Range rings (selected unit)", "Radar rings", "Radar rings for", "Surface search rings",
          "Air search rings", "Air ring target altitude (ft)");
        D("pings", "Sonar pings", DemoPings, "Sonar pings");
        D("wakes", "Wakes", DemoWakes, "Wakes");
        D("drop-lines", "Drop lines", DemoDropLines, "Drop lines", "Drop line to the surface");
        D("seabed", "Sea bed columns", DemoSeabed, "Sea bed column under the followed sub", "Sea bed columns under every sub",
          "Sea bed column under the followed torpedo", "Sea bed columns under every torpedo");
        D("cavitation", "Cavitation", DemoCavitation, "Cavitation of every unit");
        D("ciws", "CIWS tracers", DemoCiws, "CIWS as the game's tracers", "CIWS tracer brightness", "CIWS tracer width");
        D("trails", "Trails", DemoTrails, "Trails", "Unit trail length (game s)", "Trail length (game s)");
        D("front-surface", "Front surface only", DemoFrontSurface, "Front surface only");
        D("fires", "Fires", DemoFires, "Fires");
        D("buoys", "Sonobuoys", DemoBuoys, "Sonobuoys");
        // (Routes rows: the submarine torpedo tab has its own picture, "torpedoroute"; the others keep their text - no picture drew a route)
        D("weapons", "End markers, gun aim", DemoWeapons, "End markers", "No gun aim cross at or above (rpm)");
        D("destroyed", "Destroyed units", DemoDestroyed, "Destroyed units", "Destroyed units stay for (s)", "Destroyed units stay until the game removes them");
    }

    internal static bool IsDemo(string topic) => topic != null && topic.StartsWith("demo:", StringComparison.Ordinal);

    /// <summary>The demo topic of a row ("demo:id"), or null when it has none (the row keeps its text help).</summary>
    internal static string DemoTopic(MenuItem it)
    {
        if (it == null || it.Colour) return null;
        BuildDemos();
        string label = (it.Label ?? "").Trim();
        if (label == "Strip reaches the sea at (% of seeker range)" || label == "End height (ft)") return "seaskimmer";   // the sea-skimmer picture
        return _demoByLabel.TryGetValue(label, out string id) ? "demo:" + id : null;
    }

    internal static string DemoTitle(string topic) { BuildDemos(); return _demos.TryGetValue(topic.Substring(5), out Demo d) ? d.Title : topic; }

    // rows that share one picture (any of them opens it with all of them beside it)
    private static readonly string[][] _families =
    {
        new[] { "Laser designators", "Laser beam radius (ft)", "Laser beam minimum width (px)" },
        new[] { "Glow round beams and cones", "Beam glow width (x beam)", "Beam glow strength" },
        new[] { "Illuminator beams start at the dish", "Illuminator dish aim tolerance (deg)" },
        new[] { "Seeker start along the model", "Seeker start from the nose shape" },
        new[] { "Air search rings", "Air ring target altitude (ft)" },
        new[] { "Precise below (nm)", "Freeze position above (nm)", "Error ellipses (fair mode)", "Map contacts (dashed symbols)" },
        new[] { "Sea bed column under the followed sub", "Sea bed columns under every sub" },
        new[] { "Sea bed column under the followed torpedo", "Sea bed columns under every torpedo" },
        new[] { "CIWS as the game's tracers", "CIWS tracer brightness", "CIWS tracer width" },
    };

    // a row's master switch: shown above it beside the picture
    private static readonly Dictionary<string, string> _masters = new Dictionary<string, string>
    {
        ["Chaff: every puff"] = "Countermeasures", ["Line from a decoyed weapon to the decoy"] = "Countermeasures",
        ["Towed decoy wash (bubble cone)"] = "Countermeasures", ["Labels on countermeasures"] = "Countermeasures",
        ["Glow round beams and cones"] = "Radar beams, guidance lines and cones", ["Beam glow width (x beam)"] = "Radar beams, guidance lines and cones",
        ["Beam glow strength"] = "Radar beams, guidance lines and cones", ["Illuminator beams start at the dish"] = "Radar beams, guidance lines and cones",
        ["Illuminator dish aim tolerance (deg)"] = "Radar beams, guidance lines and cones", ["CIWS radar beams"] = "Radar beams, guidance lines and cones",
        ["Radar rings for"] = "Radar rings", ["Surface search rings"] = "Radar rings", ["Air search rings"] = "Radar rings",
        ["Air ring target altitude (ft)"] = "Radar rings", ["Lost track fades over (s)"] = "Map contacts (dashed symbols)",
        ["Semi-active receive cone opacity"] = "Seeker cone opacity",
        ["CIWS as the game's tracers"] = "Gun rounds (and CIWS)", ["CIWS tracer brightness"] = "Gun rounds (and CIWS)",
        ["CIWS tracer width"] = "Gun rounds (and CIWS)",
    };

    /// <summary>
    /// The rows shown beside a demo picture. One picture per setting (user 2026-11-11): the row whose "?" was clicked (DemoFocus),
    /// the rows that share its picture and its master switch - not the whole category. The pictures every row of which changes the
    /// same thing (terrain, symbol sizes, sound, destroyed units, wakes) keep all their rows.
    /// </summary>
    internal static string[] DemoLabels(string topic)
    {
        BuildDemos();
        if (!_demos.TryGetValue(topic.Substring(5), out Demo d)) return new string[0];
        string id = topic.Substring(5);
        if (id == "trails")
        {
            if (Foc("Unit trail length (game s)")) return new[] { DemoFocus };
            return new[] { "Trails", Preview.HasSection ? "Trail length (game s)" : "Unit trail length (game s)" };
        }
        if (id == "terrain" || id == "sizes" || id == "sound" || id == "destroyed" || id == "wakes" || Array.IndexOf(d.Labels, DemoFocus) < 0) return d.Labels;
        var rows = new List<string>();
        if (_masters.TryGetValue(DemoFocus, out string master)) rows.Add(master);
        string[] family = null;
        foreach (string[] f in _families) if (Array.IndexOf(f, DemoFocus) >= 0) { family = f; break; }
        if (family == null) rows.Add(DemoFocus);
        else foreach (string l in family) if (!rows.Contains(l)) rows.Add(l);
        return rows.ToArray();
    }

    // ---- drawing a demo ----------------------------------------------------------------------------------------------------------

    /// <summary>True while a "?" picture draws: Frustum's glow and the module canvas use the picture's camera (PvWpp) instead of a Camera.</summary>
    internal static bool _pvActive;

    private static bool _pvFast;        // models as meshes on the graphics card (Models.LooseReady); else triangle by triangle
    private static bool _pvModels;      // a model was drawn since the last EndModels
    private static Material _pvMat;     // the picture's line material: made current again after the models' own passes

    private static void DemoScene(PreviewSetup p, Material mat)
    {
        BuildDemos();
        if (!_demos.TryGetValue(p.Topic.Substring(5), out Demo d)) return;
        p.StripShown = false;
        p.ShownK = 1f;
        // (the first call tries Graphics.DrawMeshNow in a small target of its own: this picture's target and viewport are set again)
        _pvFast = Models.LooseReady();
        RenderTexture.active = p.Target;
        GL.Viewport(new Rect(0f, 0f, p.Target.width, p.Target.height));
        _pvMat = mat;
        _pvModels = false;
        // the live view's per-frame state the shared code reads: kept, then put back (the live frame is already drawn)
        Camera keepExt = _extCam, keepDraw = _drawCam;
        Vector3 keepCamPos = _camPos;
        float keepHorizon = _horizonUnits;
        var keepLayer = LayerLabel;
        int fanLabels = FanLabels.Count, notes = Notes.Count;
        _extCam = null;
        _drawCam = null;
        _horizonUnits = float.MaxValue;
        _pvActive = true;
        _previewCanvas.Camera = null;
        _previewCanvas.Contacts = _noContacts;
        try { d.Draw(p, mat); EndModels(); }
        finally
        {
            _pvActive = false;
            _extCam = keepExt;
            _drawCam = keepDraw;
            _camPos = keepCamPos;
            _horizonUnits = keepHorizon;
            LayerLabel = keepLayer;
            if (FanLabels.Count > fanLabels) FanLabels.RemoveRange(fanLabels, FanLabels.Count - fanLabels);
            if (Notes.Count > notes) Notes.RemoveRange(notes, Notes.Count - notes);
        }
        FlushTriangles();
    }

    // ---- values of the rows beside the picture --------------------------------------------------------------------------------------

    /// <summary>The row whose "?" opened the picture (its label, trimmed; "" when none): each scene frames and draws only what
    /// that row changes (user 2026-11-11: one picture per setting that has a "?", not one per category). Set by OptionsMenu.</summary>
    internal static string DemoFocus = "";

    /// <summary>True when the picture was opened from one of these rows.</summary>
    private static bool Foc(params string[] labels)
    {
        foreach (string l in labels) if (l == DemoFocus) return true;
        return false;
    }

    private static MenuItem DemoRow(string label)
    {
        foreach (MenuItem it in DemoRows) if ((it.Label ?? "").Trim() == label) return it;
        return null;
    }

    private static bool DmB(string label, bool def)
    {
        MenuItem it = DemoRow(label);
        if (it == null) return def;
        if (it.Entry == null) return it.Get != null ? it.Get() : def;
        return it.Entry.BoxedValue is bool b ? b : def;
    }

    private static float DmF(string label, float def)
    {
        MenuItem it = DemoRow(label);
        return it?.Entry?.BoxedValue is float f ? f : def;
    }

    // ---- the picture's camera ------------------------------------------------------------------------------------------------------

    private static Vector3 _dR = Vector3.right, _dU = Vector3.up, _dCam, _dFwd = Vector3.forward;
    private static float _dWppScale = 0.002f;

    private static float DmNm(float nm) => nm * Runner.UnitsPerNm;
    private static float DmMt(float m) => m / Runner.MetersPerUnit;
    private static float DmT => Time.unscaledTime;

    /// <summary>The camera on target, far enough to show a sphere of radius; sets the axes and the per-pixel scale the live code uses.</summary>
    private static void DemoCam(PreviewSetup p, Material mat, Vector3 target, float radius, float k = 1f)
    {
        float dist = radius / Mathf.Tan(20f * Mathf.Deg2Rad) * 0.85f * Mathf.Max(0.05f, p.Distance);
        PreviewCamera(p, target, dist, k, mat);
        Quaternion rot = Quaternion.Euler(p.Pitch, p.Yaw, 0f);
        _dR = rot * Vector3.right;
        _dU = rot * Vector3.up;
        _dFwd = rot * Vector3.forward;
        _dCam = target - _dFwd * dist;
        _camPos = _dCam;
        // the live view's wppScale (Draw): 2 tan(fov / 2) / pixel height, fov 40 as PreviewCamera
        _dWppScale = 2f * Mathf.Tan(20f * Mathf.Deg2Rad) / Mathf.Max(64f, p.Target.height);
    }

    /// <summary>World units per screen pixel at a point (the module canvas's PixelSize in a picture).</summary>
    internal static float PvWpp(Vector3 at) => _dWppScale * Mathf.Max(0.01f, Vector3.Dot(at - _dCam, _dFwd));

    /// <summary>A track symbol's half size at a point (the live rule: Sz on IconPixels).</summary>
    private static float SymH(Vector3 at) => Sz(Plugin.IconPixels.Value, PvWpp(at));

    /// <summary>The sea grid lines the live grid draws (Style.Grid), plain: the live DrawGrid needs the game's camera.</summary>
    private static void DemoGrid(float half, int cells, float alpha = 0.55f, float y = 0f)
    {
        GL.Begin(GL.LINES);
        float step = half * 2f / cells;
        for (int i = 0; i <= cells; i++)
        {
            float x = -half + i * step;
            Line(new Vector3(x, y, -half), new Vector3(x, y, half), Style.Grid, alpha, alpha);
            Line(new Vector3(-half, y, x), new Vector3(half, y, x), Style.Grid, alpha, alpha);
        }
        GL.End();
    }

    /// <summary>The live dashed line (Scene.DashedCore) on this picture's camera. flow +1: the dashes run from a to b.</summary>
    private static void DmDashed(PreviewSetup p, Vector3 a, Vector3 b, Color col, float alpha, float density = 1f, int flow = 0)
    {
        GL.Begin(GL.LINES);
        DashedCore(a, b, col, alpha, _dCam, _dFwd, _dR, _dU, 0.05f, p.Target.width, p.Target.height, _dWppScale, density, flow);
        GL.End();
    }

    // ---- the pictures' models ---------------------------------------------------------------------------------------------------------

    /// <summary>A unit's or munition's assembled game model (the far level of detail when models go triangle by triangle).</summary>
    private static PvModels.Set Unit(string folder, string file, bool damaged = false) => PvModels.Get(folder, file, !_pvFast, damaged);

    /// <summary>The scale that shows a model frac of the picture's radius long, never smaller than life.</summary>
    private static float Fit(PvModels.Set s, float radius, float frac) => s.Ok ? Mathf.Max(1f, radius * frac / s.Length) : 1f;

    /// <summary>
    /// A model with its origin at 'at' (a ship's waterline amidships, an aircraft's or munition's middle), its bow / nose along fwd,
    /// scale x life size, in its side's colour. Returns its matrix (model space to the picture), also when the unit has no model.
    /// </summary>
    private static Matrix4x4 Put(PvModels.Set s, Vector3 at, Vector3 fwd, float scale, Color col)
    {
        Vector3 f = fwd.sqrMagnitude > 1e-12f ? fwd.normalized : Vector3.forward;
        Matrix4x4 m = Matrix4x4.TRS(at, Quaternion.LookRotation(f, Mathf.Abs(f.y) > 0.99f ? Vector3.forward : Vector3.up), Vector3.one * scale);
        if (s == null || !s.Ok) return m;
        if (_pvFast) Models.DrawLoose(s.Parts, m, col, 1f, 1f, _dCam, _dFwd, _dR, _dU);
        else DrawParts(s.Parts, m, 1f, col, 1f);
        _pvModels = true;
        return m;
    }

    /// <summary>After a picture's last model, before its lines and cones: the models' depth is cleared (as the live view does, so
    /// lines are not hidden behind a hull) and the line material is current again.</summary>
    private static void EndModels()
    {
        if (!_pvModels) return;
        _pvModels = false;
        if (_pvFast) { GL.Clear(true, false, Color.black); _pvMat.SetPass(0); }
        else FlushTriangles();
    }

    private static readonly Dictionary<string, AmmunitionParameters> _caseAmmo = new Dictionary<string, AmmunitionParameters>();

    /// <summary>A munition's game data for a picture (AmmunitionParameters.Create, read once); null when the file has none.</summary>
    private static AmmunitionParameters CaseAmmo(string file)
    {
        if (_caseAmmo.TryGetValue(file, out AmmunitionParameters ap)) return ap;
        try { ap = AmmunitionParameters.Create(file, 0, null); }
        catch (Exception e) { Plugin.LogOnce("demo-ammo-" + file, e); ap = null; }
        _caseAmmo[file] = ap;
        return ap;
    }

    /// <summary>Which case a picture shows now: the cases one after another, each for 'seconds'.</summary>
    private static int CaseIndex(int count, float seconds) => (int)(Mathf.Repeat(DmT, seconds * count) / seconds);

    // ---- symbols: only where the setting is about symbols (fair mode tracks, symbol sizes, sonobuoys) ---------------------------------

    /// <summary>A made-up contact for the live contact code. side: 0 own, 1 hostile, 2 unknown.</summary>
    private static Contact Ct(Vector3 pos, int side, int domain = 0)
    {
        return new Contact
        {
            Pos = pos,
            Domain = domain,
            Live = true,
            Own = side == 0,
            Identified = side != 2,
            Rel = side == 0 ? RelationsState.Friendly : side == 1 ? RelationsState.Hostile : RelationsState.Unknown,
            Color = side == 0 ? Style.Own : side == 1 ? Style.Hostile : Style.Unknown,
            MapLetter = ' ',
        };
    }

    private static readonly List<Contact> _dc = new List<Contact>();
    private static readonly List<Runner.Marker> _dm = new List<Runner.Marker>();

    /// <summary>Contacts and end markers through the live contact code (Scene.DrawContacts).</summary>
    private static void DrawDemoContacts(List<Contact> list, List<Runner.Marker> markers = null)
    {
        EndModels();
        _dm.Clear();
        DrawContacts(list, _dCam, _dR, _dU, _dFwd, _dWppScale, markers ?? _dm);
    }

    // ---- the pictures ----------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Fair mode. Our ship and one enemy ship (its model stands where it really is); the track our side holds on it is drawn by the
    /// live rules, one fix after another (5 s each): identified and precise (on the ship), a small error, a 2 nm error, an 8 nm
    /// error (Runner.PlaceState with Precise below / Freeze above; map contacts: dashed at the estimate), a lost track fading
    /// (Runner.LostDim), a bearing-only fan (DrawFans). The picture grows with the error so the ships stay large.
    /// </summary>
    private static void DemoFair(PreviewSetup p, Material mat)
    {
        bool map = DmB("Map contacts (dashed symbols)", true), fans = DmB("Bearing-only fans", true), ell = DmB("Error ellipses (fair mode)", false);
        (float semi, bool ident)[] fixes = { (0.05f, true), (0.3f, false), (2f, false), (8f, false) };
        // 0-3 the fixes, 4 lost, 5 bearing only; a row shows only the cases it changes
        int[] cases = Foc("Lost track fades over (s)") ? new[] { 4 }
            : Foc("Bearing-only fans") ? new[] { 5 }
            : Foc("Models for identified tracks") ? new[] { 0 }
            : Foc("Precise below (nm)") ? new[] { 0, 1 }
            : Foc("Freeze position above (nm)") ? new[] { 2, 3 }
            : Foc("Map contacts (dashed symbols)") ? new[] { 1, 2, 3 }
            : Foc("Error ellipses (fair mode)") ? new[] { 1, 2 }
            : new[] { 0, 1, 2, 3, 4, 5 };
        int c = cases[CaseIndex(cases.Length, 5f)];
        float semi = c < 4 ? fixes[c].semi : c == 4 ? 2f : 0f;
        bool ident = c < 4 && fixes[c].ident;
        float r = DmNm(Mathf.Max(3f, semi * 1.7f + 2f));
        Vector3 ours = new Vector3(0f, 0f, -r * 0.5f), truth = new Vector3(0f, 0f, r * 0.2f);
        Vector3 est = truth + new Vector3(DmNm(semi * 0.75f), 0f, DmNm(semi * 0.3f));
        DemoCam(p, mat, new Vector3(DmNm(semi * 0.3f), 0f, 0f), r);
        DemoGrid(r * 1.2f, 12, 0.3f);
        PvModels.Set own = Unit(VesselFolder, ShipTico), foe = Unit(VesselFolder, ShipKirov);
        Put(own, ours, Vector3.forward, Fit(own, r, 0.2f), Style.Own);
        Put(foe, truth, Vector3.right, Fit(foe, r, 0.22f), Style.Hostile);
        EndModels();
        _dc.Clear();
        _dc.Add(Ct(ours, 0));
        if (c < 5)
        {
            Contact t = Ct(truth, ident ? 1 : 2);
            if (c == 4)
            {
                // a lost track (map contacts): where it was last held, fading over LostFadeSeconds (sped up to this case's 5 s)
                t.Pos = est;
                if (map) { t.Place = 3; t.Dim = Runner.LostDim(Mathf.Repeat(DmT, 5f) / 5f * Mathf.Max(1f, Plugin.LostFadeSeconds.Value)); }
            }
            else if (map && !ell)
            {
                // MapPlace: identified (or a precise fix) at the true position, else the map's estimate, dashed (Place 3)
                if (!ident) { t.Pos = est; t.Place = 3; }
            }
            else if (ell)
            {
                const float hullNm = 0.08f;
                int st = Runner.PlaceState(0, semi, hullNm, ident);
                st = Runner.PlaceState(st, semi, hullNm, ident);
                t.Place = st;
                if (st >= 1) t.Pos = est;
                if (st == 1) { t.EllA = DmNm(semi); t.EllB = t.EllA * 0.45f; t.EllHeading = 0.6f; }
            }
            _dc.Add(t);
        }
        DrawDemoContacts(_dc);
        if (c == 5 && fans)
        {
            // bearing only: no position at all, a fan along the bearing from our ship (toward where the ship really is)
            Vector3 to = truth - ours;
            var keep = new List<Runner.Fan>(Runner.Fans);
            Runner.Fans.Clear();
            Runner.Fans.Add(new Runner.Fan { Origin = ours, HeadingDeg = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg + 4f, WidthDeg = 8f, Range = r * 1.3f, Color = Style.Unknown, Label = "" });
            try { DrawFans(); }
            finally { Runner.Fans.Clear(); Runner.Fans.AddRange(keep); }
        }
    }

    /// <summary>
    /// Draw distance: ships at growing range, each drawn only when the live test (Runner.BeyondDrawDistance) passes it from this
    /// picture's camera - zoom out and the far ones go. Ships drawn bigger than life (the ranges are tens of miles).
    /// </summary>
    private static void DemoDrawDistance(PreviewSetup p, Material mat)
    {
        float lim = DmF("Draw distance (nm, 0 = no limit)", 0f);
        float area = DmNm(lim > 0f ? lim * 1.2f : 30f);
        DemoCam(p, mat, Vector3.zero, area);
        DemoGrid(area, 12, 0.4f);
        PvModels.Set ship = Unit(VesselFolder, ShipTico);
        float scale = Fit(ship, area, 0.16f);
        int n = _pvFast ? 9 : 4;
        for (int i = 0; i < n; i++)
        {
            float ang = i * 2.4f, rr = area * (0.1f + 0.85f * i / (n - 1f));
            Vector3 q = new Vector3(Mathf.Cos(ang) * rr, 0f, Mathf.Sin(ang) * rr);
            if (!Runner.BeyondDrawDistance(q, _dCam)) Put(ship, q, new Vector3(-Mathf.Sin(ang), 0f, Mathf.Cos(ang)), scale, i % 3 == 0 ? Style.Own : Style.Hostile);
        }
        EndModels();
    }

    /// <summary>
    /// Sound when zoomed out. The followed ship, the game camera (diamond) moving out and back along a dashed line, and where the
    /// sound is heard (small ring) by the live rule (SoundListener.ListenerPoint): it follows the camera until the camera is
    /// further out than the setting (the big circles: that distance on the sea and seen from here), then stays at that distance.
    /// </summary>
    private static void DemoSound(PreviewSetup p, Material mat)
    {
        bool keep = DmB("Keep sound when zoomed out", true);
        float lim = Mathf.Max(1f, Plugin.SoundListenerDistanceM.Value) / Runner.MetersPerUnit;
        PvModels.Set ship = Unit(VesselFolder, ShipTico);
        float r = Mathf.Max(lim * 1.9f, ship.Length * 0.8f);
        Vector3 unit = Vector3.zero, dir = new Vector3(0.45f, 0.5f, -0.74f).normalized;
        Vector3 cam = unit + dir * (lim * (0.3f + 1.4f * (0.5f + 0.5f * Mathf.Sin(DmT * 0.7f))));
        Vector3 ear = cam;
        if (keep) SoundListener.ListenerPoint(unit, cam, out ear);
        DemoCam(p, mat, new Vector3(0f, lim * 0.3f, 0f), r);
        DemoGrid(r * 1.2f, 10, 0.35f);
        Put(ship, unit, Vector3.forward, Fit(ship, r, 0.3f), Style.Own);
        EndModels();
        DmDashed(p, unit, unit + dir * (lim * 1.75f), Style.Grid, 0.6f);
        GL.Begin(GL.LINES);
        if (keep)
        {
            Ring(unit, lim, Style.Sonar, 0.5f);
            Looks.Circle(Gl, unit, _dR, _dU, lim, Alpha(Style.Sonar, 0.35f), 96);
        }
        Looks.Diamond(Gl, cam, _dR, _dU, SymH(cam) * 1.2f, Style.Alert);
        Looks.Circle(Gl, ear, _dR, _dU, SymH(ear) * 0.7f, Style.Sonar, 16);
        GL.End();
    }

    // terrain: a made-up island mesh run through the live terrain code (Terrain.DrawPreview -> BuildCore, TerrainColor, InShadow, contours)
    private static float IslandM(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float h = 1100f * Mathf.Exp(-r * r / (2f * 2300f * 2300f)) - 320f;
        h += 260f * (Mathf.PerlinNoise(x * 0.00045f + 3.1f, z * 0.00045f + 7.7f) - 0.5f);
        h += 120f * (Mathf.PerlinNoise(x * 0.0013f + 1.3f, z * 0.0013f + 2.9f) - 0.5f);
        h += 500f * Mathf.Exp(-((x - 1500f) * (x - 1500f) + (z + 900f) * (z + 900f)) / (2f * 700f * 700f));
        return h;
    }

    private static Mesh _island;

    private static Mesh Island()
    {
        if (_island != null) return _island;
        const int n = 96;
        const float halfM = 6000f;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float x = -halfM + i * halfM * 2f / n, z = -halfM + j * halfM * 2f / n;
                verts.Add(new Vector3(DmMt(x), DmMt(IslandM(x, z)), DmMt(z)));
            }
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        _island = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        _island.SetVertices(verts);
        _island.SetTriangles(tris, 0);
        _island.RecalculateNormals();
        _island.RecalculateBounds();
        return _island;
    }

    /// <summary>The terrain settings on a made-up island, through the live terrain code.</summary>
    private static void DemoTerrain(PreviewSetup p, Material mat)
    {
        DemoCam(p, mat, Vector3.zero, DmMt(6300f), 1.6f);
        if (DmB("Terrain", true)) Terrain.DrawPreview(Island(), 1);
        PreviewCamera(p, Vector3.zero, DmMt(6300f) / Mathf.Tan(20f * Mathf.Deg2Rad) * 0.85f * Mathf.Max(0.05f, p.Distance), 1.6f, mat);   // (mat pass again after the terrain's)
        DemoGrid(DmMt(6000f), 12, 0.35f);
    }

    /// <summary>The sonar layer: the live layer grid (DrawLayerCore) between a ship on the surface and a submarine below it. True size.</summary>
    private static void DemoLayer(PreviewSetup p, Material mat)
    {
        float r = DmMt(300f);
        DemoCam(p, mat, new Vector3(0f, DmMt(-70f), 0f), r);
        DemoGrid(DmMt(360f), 10);
        Put(Unit(VesselFolder, ShipTico), Vector3.zero, Vector3.forward, 1f, Style.Own);
        Put(Unit(VesselFolder, SubLosAngeles), new Vector3(DmMt(-70f), DmMt(-150f), DmMt(30f)), Vector3.forward, 1f, Style.Hostile);
        EndModels();
        if (DmB("Sonar layer (thermocline)", true)) DrawLayerCore(Vector3.zero, DmMt(-76f), DmMt(70f));
    }

    /// <summary>
    /// The vapour cone. An F-14A going from Mach 0.93 to 1.03 and back; from Mach 0.99 the cone shows. The cone itself is the game's
    /// own particle effect, which only exists on a flying aircraft: the white rings here stand in for it.
    /// </summary>
    private static void DemoShock(PreviewSetup p, Material mat)
    {
        PvModels.Set jet = Unit(AircraftFolder, JetF14);
        float len = jet.Ok ? jet.Length : DmMt(19f);
        DemoCam(p, mat, Vector3.zero, len * 1.05f);
        bool on = DmB("Vapour cone at Mach 1 (game effect)", true);
        float mach = 0.93f + 0.1f * (0.5f + 0.5f * Mathf.Sin(DmT * 0.8f));
        Put(jet, Vector3.zero, Vector3.forward, 1f, Style.Own);
        EndModels();
        if (!on || mach < 0.99f) return;
        GL.Begin(GL.LINES);
        for (int k = 0; k < 6; k++)
        {
            float u = k / 5f;
            Looks.Circle(Gl, Vector3.forward * (len * (0.08f - 0.34f * u)), Vector3.right, Vector3.up, len * (0.2f + 0.3f * u), new Color(0.9f, 0.95f, 1f, 0.55f * (1f - u * 0.6f)), 32);
        }
        GL.End();
    }

    /// <summary>
    /// Cut at the sea: an aircraft's radar cone going down into the sea and a submarine's sonar cone coming up to it, both through
    /// the live FovFrustum (the setting is read inside it). Distances compressed; the aircraft and the submarine drawn bigger than life.
    /// </summary>
    private static void DemoClipSea(PreviewSetup p, Material mat)
    {
        float r = DmMt(700f);
        DemoCam(p, mat, new Vector3(0f, 0f, DmMt(430f)), r);
        DemoGrid(DmMt(900f), 12);
        Vector3 air = new Vector3(DmMt(-150f), DmMt(300f), 0f), sub = new Vector3(DmMt(150f), DmMt(-85f), 0f);
        Vector3 airLook = new Vector3(0f, -0.45f, 1f), subLook = new Vector3(0f, 0.2f, 1f);
        PvModels.Set jet = Unit(AircraftFolder, JetF14), boat = Unit(VesselFolder, SubLosAngeles);
        Put(jet, air, Vector3.forward, Fit(jet, r, 0.14f), Style.Own);
        Put(boat, sub, Vector3.forward, Fit(boat, r, 0.2f), Style.Own);
        EndModels();
        _tris.Clear();
        FovFrustum(air, DmMt(1f), airLook, 9f, DmMt(1300f), RadarColor, LookSettings.ConeOpacity.Now);
        FovFrustum(sub, DmMt(1f), subLook, 12f, DmMt(1300f), Style.Sonar, LookSettings.ConeOpacity.Now);
        FlushTriangles();
    }

    /// <summary>Jamming: the live jamming wedge (JamWedge) from an EA-6B toward a ship. Distances compressed (a mile apart, not tens); both drawn bigger than life.</summary>
    private static void DemoJamming(PreviewSetup p, Material mat)
    {
        float r = DmMt(1250f);
        DemoCam(p, mat, new Vector3(0f, DmMt(120f), DmMt(80f)), r);
        DemoGrid(DmMt(1500f), 12, 0.4f);
        Vector3 air = new Vector3(0f, DmMt(420f), DmMt(-800f)), ship = new Vector3(DmMt(90f), 0f, DmMt(850f));
        PvModels.Set jammer = Unit(AircraftFolder, JammerEa6), target = Unit(VesselFolder, ShipTico);
        Put(jammer, air, ship - air, Fit(jammer, r, 0.14f), Style.Hostile);
        Put(target, ship, Vector3.left, Fit(target, r, 0.2f), Style.Own);
        EndModels();
        if (!DmB("Jamming", true)) return;
        GL.Begin(GL.LINES);
        JamWedge(air, ship, 14f, DmMt(2000f));
        GL.End();
        FlushTriangles();
    }

    private static readonly List<Vector3> _demoPuffs = new List<Vector3>(), _demoTrack = new List<Vector3>();

    /// <summary>
    /// Countermeasures through the live looks: a ship's chaff cloud (CumulusLook), an aircraft's flares along its track
    /// (AirBundleLook), a towed decoy and a noisemaker (NoisemakerLook), and a Harpoon locked on the cloud with the live capture
    /// line (DashedCore). The ship is true size; the Harpoon and the aircraft are drawn bigger than life.
    /// </summary>
    private static void DemoChaff(PreviewSetup p, Material mat)
    {
        bool on = DmB("Countermeasures", true), puffs = DmB("Chaff: every puff", false), capture = DmB("Line from a decoyed weapon to the decoy", true);
        PvModels.Set ship = Unit(VesselFolder, ShipTico), harpoon = Unit(MunitionFolder, MissileHarpoon), f14 = Unit(AircraftFolder, JetF14);
        Vector3 cloud = new Vector3(DmMt(240f), DmMt(70f), DmMt(150f));
        Vector3 stern = new Vector3(0f, 0f, -ship.Length * 0.5f), decoy = new Vector3(0f, DmMt(-6f), stern.z - DmMt(170f));
        // one picture per row: the chaff cloud alone, the decoyed missile and the cloud, the towed decoy behind the stern; else all
        bool onPuffs = Foc("Chaff: every puff"), onLine = Foc("Line from a decoyed weapon to the decoy"), onTow = Foc("Towed decoy wash (bubble cone)");
        bool all = !onPuffs && !onLine && !onTow;
        float u = Mathf.Repeat(DmT, 8f) / 8f;
        Vector3 from = onLine ? cloud + new Vector3(DmMt(230f), DmMt(-40f), DmMt(170f)) : new Vector3(DmMt(900f), DmMt(25f), DmMt(700f));
        Vector3 msl = Vector3.Lerp(from, cloud, u);
        Vector3 jet = new Vector3(DmMt(-300f + 120f * u), DmMt(260f), DmMt(220f));
        float r = onPuffs ? DmMt(95f) : onLine ? DmMt(175f) : onTow ? DmMt(120f) : DmMt(480f);
        Vector3 look = onPuffs ? cloud : onLine ? Vector3.Lerp(from, cloud, 0.5f) : onTow ? Vector3.Lerp(stern, decoy, 0.55f) : new Vector3(DmMt(90f), DmMt(40f), 0f);
        DemoCam(p, mat, look, r);
        DemoGrid(DmMt(550f), 10);
        Put(ship, Vector3.zero, Vector3.forward, 1f, Style.Own);
        if (all || onLine) Put(harpoon, msl, cloud - from, Fit(harpoon, r, 0.1f), Style.Hostile);
        if (all) Put(f14, jet, Vector3.right, Fit(f14, r, 0.13f), Style.Own);
        EndModels();
        if (!on) return;
        _demoPuffs.Clear();
        for (int i = 0; i < 14; i++)
            _demoPuffs.Add(cloud + new Vector3(Mathf.Sin(i * 2.1f) * DmMt(50f), Mathf.Cos(i * 1.3f) * DmMt(18f), Mathf.Sin(i * 3.7f + 1f) * DmMt(45f)));
        Color cm = Style.Countermeasure;
        GL.Begin(GL.LINES);
        if (!onTow) CumulusLook(cloud, puffs ? _demoPuffs : null, 7, _dR, _dU, _dCam, SymH(cloud), 1f, cm, 1f, 25f);
        if (all)
        {
            // the aircraft's bundle along its track
            _demoTrack.Clear();
            for (int i = 0; i < 12; i++) _demoTrack.Add(jet + new Vector3(-DmMt(12f) * i, -DmMt(4f) * i, 0f));
            AirBundleLook(_demoTrack[_demoTrack.Count - 1], Vector3.right * DmMt(5f), _demoTrack, _dR, _dU, SymH(jet), 1f, cm, 1f, 25f, 11);
        }
        if (all || onTow)
        {
            // a towed decoy on its cable behind the ship (TowEnd's decoy mark and its wash)
            Line(stern, decoy, cm, 0.6f, 0.6f);
            Looks.TowedDecoyMark(Gl, decoy, Vector3.back, SymH(decoy), cm);
            NoisemakerLook(decoy, 3, true, Vector3.back, _dR, _dU, SymH(decoy), 1f, cm);
        }
        if (all)
        {
            // a noisemaker in the water
            Vector3 nm = new Vector3(DmMt(-220f), DmMt(-25f), DmMt(-120f));
            NoisemakerLook(nm, 5, false, Vector3.zero, _dR, _dU, SymH(nm), 1f, cm);
        }
        GL.End();
        if (capture && (all || onLine)) DmDashed(p, msl, cloud, Style.Spoofed, 0.9f, 1.2f, 1);   // as SceneCountermeasures.CaptureLines
    }

    /// <summary>Symbol sizes: track symbols at growing range (1 to 22 nm) through the live contact code, so the Fixed size / Symbol size settings decide each one's size (Sz).</summary>
    private static void DemoSizes(PreviewSetup p, Material mat)
    {
        float[] nm = { 1f, 2f, 4f, 7f, 11f, 16f, 22f };
        DemoCam(p, mat, new Vector3(0f, 0f, DmNm(11f)), DmNm(12f));
        DemoGrid(DmNm(12f), 12, 0.35f);
        _dc.Clear();
        foreach (float d in nm) _dc.Add(Ct(new Vector3(DmNm(d * 0.25f - 2f), 0f, DmNm(d)), 1));
        DrawDemoContacts(_dc);
    }

    /// <summary>
    /// The seeker cone, as Scene.WeaponLinks draws it. Each preset missile in turn (Tomahawk, Harpoon, SS-N-12; 8 s each), its own
    /// game model and field of view, in two cases of 4 s: searching - the search cone (the live FovFrustum at half the cone
    /// opacity, the seeker's field of view out to its range) - then locked - the tracking cone (the live Link) from the seeker head
    /// onto the ship, widening until the whole ship is inside (CaptureRadius: the target's radius). The Semi-active receive cone
    /// row shows what a semi-active seeker draws instead: no search cone, and once locked the receive cone from the target into the
    /// seeker head. The cone starts at the point the setting picks along the model (Models.SeekerPointOf's rule) with the live end
    /// width (MunitionEndRadius' rule). The rows about the cone's start are a close-up of the missile at true size; in the other
    /// rows the missile is drawn bigger than life and its seeker range is shortened to the picture (the angle is true). A higher
    /// flier (the SS-N-12 leader) is drawn higher. Not shown: Seeker start from the nose shape (it needs the flying missile's
    /// silhouette).
    /// </summary>
    private static void DemoSeeker(PreviewSetup p, Material mat)
    {
        int c = CaseIndex(MissilePresets.Length, 8f);
        bool locked = Mathf.Repeat(DmT, 8f) >= 4f;
        bool onReceive = Foc("Semi-active receive cone opacity");
        bool onStart = Foc("Cone end width", "Seeker start along the model", "Seeker start from the nose shape", "Close-in field of view fill");
        if (Foc("Rounded cone ends", "Oblique seeker cone cut")) locked = false;     // (the search cone's far end)
        AmmunitionParameters ap = CaseAmmo(MissilePresets[c].file);
        PvModels.Set missile = Unit(MunitionFolder, MissilePresets[c].file), ship = Unit(VesselFolder, ShipTico);
        float half = ap != null ? Mathf.Clamp(ap._narrowSeekerFOV * 0.5f, 0.5f, 85f) : 7f;   // fired at a target: the narrow angle (to-do 75)
        float altM = MissilePresets[c].sandbox ? 609.6f : ap != null ? ap._seaSkimmingAltUnity * Runner.MetersPerUnit : 15f;
        float r = DmMt(420f), shownRange = DmMt(620f);
        float height = DmMt(Mathf.Lerp(40f, 200f, Mathf.InverseLerp(10f, 600f, altM)));
        Vector3 fwd = Vector3.forward, at = new Vector3(0f, height, DmMt(-260f));
        float scale = onStart ? 1f : Fit(missile, r, 0.22f);
        Bounds b = missile.Ok ? missile.Bounds : new Bounds(Vector3.zero, new Vector3(0.008f, 0.008f, 0.06f));
        if (onStart) DemoCam(p, mat, at + fwd * (b.size.z * 0.35f), Mathf.Max(DmMt(4f), b.size.z * 0.9f));
        else DemoCam(p, mat, new Vector3(0f, height * 0.4f, DmMt(40f)), r);
        DemoGrid(DmMt(500f), 10, 0.35f);
        Matrix4x4 m = Put(missile, at, fwd, scale, Style.Own);
        Vector3 shipAt = new Vector3(0f, 0f, at.z + shownRange * 0.9f);
        Put(ship, shipAt, Vector3.right, 1f, Style.Hostile);
        EndModels();
        // the cone's start: on the model's centre line, the setting's share of the way from tail to nose; its end width: the
        // setting x the model's middle size (a weapon's body or fin span), halved
        Vector3 start = m.MultiplyPoint3x4(new Vector3(b.center.x, b.center.y, Mathf.Lerp(b.min.z, b.max.z, Mathf.Clamp01(LookSettings.SeekerFramePosition.Now))));
        float r0 = MunitionEndRadius(missile.Ok ? Models.MiddleSize(b.size) : 0f, ap) * scale;
        Vector3 aim = shipAt + Vector3.up * DmMt(8f);
        float capture = Mathf.Max(ship.Ok ? ship.Length * 0.5f : DmMt(85f), 0.04f);     // CaptureRadius: the whole target
        GL.Begin(GL.LINES);
        _tris.Clear();
        if (onReceive)
        {
            // semi-active: nothing while it searches; locked: the reflection from the target into the seeker head
            if (locked) Link(aim, capture, true, start, r0, false, ReceiveColor, Plugin.ReceiveConeOpacity.Value);
        }
        else if (!locked) FovFrustum(start, r0, (aim - start).normalized, half, shownRange, RadarColor, LookSettings.ConeOpacity.Now * 0.5f);
        else Link(start, r0, false, aim, capture, true, RadarColor, LookSettings.ConeOpacity.Now);
        GL.End();
        FlushTriangles();
    }

    /// <summary>
    /// Beams, by the live calls (Soft + Link for the illuminator and the CIWS radar, Soft + Frustum with LaserBeam's widths for the
    /// laser), starting on the real model: the SPG-62 dish or its mount (Illuminator beams start at the dish), the CIWS mount.
    /// One close picture per row (DemoFocus): the laser rows show the aircraft, its laser and the spot; CIWS radar beams the CIWS
    /// mount and one missile; the dish rows a close-up of the SPG-62; the glow rows one beam close up; the radar row the ship, its
    /// illuminator beam and the missile it guides. The ship and (laser rows) the aircraft are true size; the missiles are bigger.
    /// </summary>
    private static void DemoBeams(PreviewSetup p, Material mat)
    {
        bool radar = DmB("Radar beams, guidance lines and cones", true), fromDish = Plugin.BeamFromDish.Value;
        bool ciws = Plugin.CiwsRadarBeams.Value, laser = Plugin.ShowLasers.Value;
        PvModels.Set ship = Unit(VesselFolder, ShipTico), harpoon = Unit(MunitionFolder, MissileHarpoon), f14 = Unit(AircraftFolder, JetF14);
        float capR = 0.04f;
        if (Foc("Laser designators", "Laser beam radius (ft)", "Laser beam minimum width (px)"))
        {
            // the aircraft, its laser and the spot on the sea
            Vector3 air = new Vector3(DmMt(-25f), DmMt(42f), DmMt(-45f)), spot = new Vector3(DmMt(15f), 0f, DmMt(55f));
            float r = DmMt(70f);
            DemoCam(p, mat, Vector3.Lerp(air, spot, 0.5f), r);
            DemoGrid(DmMt(160f), 8, 0.35f);
            Vector3 toSpot = spot - air;
            Put(f14, air, new Vector3(toSpot.x, 0f, toSpot.z), 1f, Style.Own);
            EndModels();
            if (!laser) return;
            float lr = Plugin.LaserRadiusM.Value / Runner.MetersPerUnit;
            float px = 0.5f * Plugin.LaserMinWidthPx.Value * _dWppScale;
            float rFrom = Mathf.Max(lr, px * Mathf.Max(0.001f, Vector3.Dot(air - _dCam, _dFwd)));
            float rSpot = Mathf.Max(lr, px * Mathf.Max(0.001f, Vector3.Dot(spot - _dCam, _dFwd)));
            GL.Begin(GL.LINES);
            _tris.Clear();
            Frustum(air, rFrom, spot, rSpot, Style.Laser, 0.85f * 0.5f, default, 0, true);
            GL.End();
            FlushTriangles();
            return;
        }
        // (the ship stands at the origin, true size, bow along +z: its model space is the picture's)
        Vector3 dish = ship.Node("SPG_62_Illuminator_1", new Vector3(-0.05f, 0.365f, 0.347f));
        Vector3 mount = ship.Node("SPG_62_Mount_1", new Vector3(-0.05f, 0.339f, 0.344f));
        Vector3 gun = ship.Node("CIWS_Gun_1", new Vector3(0.053f, 0.265f, 0.088f));
        Vector3 from = fromDish ? dish : mount;
        bool onCiws = Foc("CIWS radar beams");
        Vector3 msl = onCiws ? gun + new Vector3(DmMt(42f), DmMt(16f), DmMt(24f)) : mount + new Vector3(DmMt(60f), DmMt(55f), DmMt(120f));
        Vector3 target;
        float radius;
        if (onCiws) { target = Vector3.Lerp(gun, msl, 0.5f); radius = DmMt(36f); }
        else if (Foc("Illuminator beams start at the dish", "Illuminator dish aim tolerance (deg)")) { target = dish; radius = DmMt(13f); }
        else if (Foc("Glow round beams and cones", "Beam glow width (x beam)", "Beam glow strength")) { target = Vector3.Lerp(from, msl, 0.3f); radius = DmMt(30f); }
        else { target = Vector3.Lerp(mount, msl, 0.5f); radius = DmMt(95f); }
        DemoCam(p, mat, target, radius);
        DemoGrid(DmMt(400f), 10, 0.35f);
        Put(ship, Vector3.zero, Vector3.forward, 1f, Style.Own);
        Put(harpoon, msl, (onCiws ? gun : mount) - msl, Fit(harpoon, Mathf.Max(radius, DmMt(30f)), onCiws ? 0.2f : 0.12f), Style.Hostile);
        EndModels();
        GL.Begin(GL.LINES);
        _tris.Clear();
        if (onCiws) { if (ciws) Link(gun, DmMt(0.6f), false, msl, capR, true, RadarColor, LookSettings.ConeOpacity.Now); }
        else if (radar) Link(from, DmMt(1.2f), false, msl, capR, true, RadarColor, LookSettings.ConeOpacity.Now);
        GL.End();
        FlushTriangles();
    }

    /// <summary>
    /// Range rings (DrawRangeRings) round the selected ship and radar rings (SensorRingCore; ranges by Runner.HorizonMeters as the
    /// live view) round the ships the Radar rings for setting names: our selected ship, a second ship of ours, an enemy ship. The
    /// rings are tens of miles across, so the ships are drawn much bigger than life.
    /// </summary>
    private static void DemoRings(PreviewSetup p, Material mat)
    {
        bool range = Plugin.ShowRangeRings.Value, radarRings = Plugin.ShowRadarRings.Value, surf = Plugin.RingsSurface.Value, airR = Plugin.RingsAir.Value;
        string scope = Plugin.RingsFor.Value.ToString();
        // one picture per row: the range rings alone, the surface rings alone, the air rings alone; the Radar rings rows show both
        if (Foc("Range rings (selected unit)")) radarRings = false;
        else if (DemoFocus.Length > 0) range = false;
        if (Foc("Surface search rings")) airR = false;
        if (Foc("Air search rings", "Air ring target altitude (ft)")) surf = false;
        float sensorM = 30f, maxNm = 120f;
        float rs = Mathf.Min(DmNm(maxNm), Runner.HorizonMeters(sensorM, 10f, 4.12f) / Runner.MetersPerUnit);
        float ra = Mathf.Min(DmNm(maxNm), Runner.HorizonMeters(sensorM, Plugin.AirRingAltitudeMeters.Value, 4.12f) / Runner.MetersPerUnit);
        float area = Mathf.Max(DmNm(27f), !radarRings ? 0f : Mathf.Max(surf ? rs : 0f, airR ? ra : 0f) * 1.1f);
        DemoCam(p, mat, Vector3.zero, area);
        DemoGrid(area, 12, 0.3f);
        Vector3 sel = Vector3.zero, mate = new Vector3(area * 0.5f, 0f, area * 0.2f), foe = new Vector3(-area * 0.45f, 0f, -area * 0.35f);
        PvModels.Set a = Unit(VesselFolder, ShipTico), b = Unit(VesselFolder, ShipUdaloy);
        Put(a, sel, Vector3.forward, Fit(a, area, 0.16f), Style.Own);
        Put(a, mate, Vector3.forward, Fit(a, area, 0.13f), Style.Own);
        Put(b, foe, Vector3.right, Fit(b, area, 0.13f), Style.Hostile);
        EndModels();
        if (range) DrawRangeRings(sel, DmNm(5f), 5);
        var ringLabels = new List<RingLabel>();   // (the rings' texts are not drawn in the picture)
        GL.Begin(GL.LINES);
        if (radarRings)
        {
            (Vector3 pos, bool own, bool selected)[] ships = { (sel, true, true), (mate, true, false), (foe, false, false) };
            foreach (var s in ships)
            {
                if (!(scope == "All" || s.selected || (scope == "Own" && s.own))) continue;
                if (surf) SensorRingCore("SPS-55", "SURF", s.pos, rs, false, 0, ringLabels);
                if (airR) SensorRingCore("SPS-49", "AIR", s.pos, ra, true, 1, ringLabels);
            }
        }
        GL.End();
    }

    /// <summary>
    /// A hull sonar ping: the live shell (SonarPingsModule.Shell) spreading from the ship's bow sonar past a submarine. Slowed down
    /// (sound crosses this picture in half a second); the ship is true size, the submarine close in.
    /// </summary>
    private static void DemoPings(PreviewSetup p, Material mat)
    {
        float r = DmMt(520f);
        DemoCam(p, mat, new Vector3(DmMt(120f), DmMt(-110f), DmMt(120f)), r);
        DemoGrid(DmMt(650f), 10, 0.35f);
        PvModels.Set ship = Unit(VesselFolder, ShipTico), boat = Unit(VesselFolder, SubLosAngeles);
        Put(ship, Vector3.zero, Vector3.forward, 1f, Style.Own);
        Put(boat, new Vector3(DmMt(300f), DmMt(-230f), DmMt(260f)), Vector3.left, 1f, Style.Hostile);
        EndModels();
        if (!DmB("Sonar pings", true)) return;
        Vector3 sonar = new Vector3(0f, DmMt(-6f), ship.Length * 0.42f);   // the bow dome
        float rangeU = DmMt(800f), speed = DmMt(260f);                     // (shown slowed: 260 m/s, not 1500)
        float cycle = rangeU / speed + 1.5f, rr = Mathf.Repeat(DmT, cycle) * speed;
        GL.Begin(GL.LINES);
        if (rr < rangeU) SonarPingsModule.Shell(_previewCanvas, sonar, rr, Style.Sonar, 0.15f + 0.6f * (1f - rr / rangeU));
        GL.End();
    }

    private static readonly List<Runner.WakePoint> _wake = new List<Runner.WakePoint>();

    /// <summary>
    /// Wakes: the ship's wake band through the live DrawWake, and a Mk 48 (bigger than life) coming up the wake as a wake-homing
    /// torpedo would. The ship is true size.
    /// </summary>
    private static void DemoWakes(PreviewSetup p, Material mat)
    {
        float r = DmMt(430f);
        DemoCam(p, mat, new Vector3(0f, 0f, DmMt(-300f)), r);
        DemoGrid(DmMt(700f), 10, 0.35f);
        PvModels.Set ship = Unit(VesselFolder, ShipTico), torpedo = Unit(MunitionFolder, TorpedoMk48);
        float t = Mathf.Repeat(DmT, 9f) / 9f;
        Vector3 from = new Vector3(DmMt(-260f), DmMt(-12f), DmMt(-760f)), meet = new Vector3(0f, DmMt(-8f), DmMt(-330f));
        Vector3 torp = Vector3.Lerp(from, meet, Mathf.Clamp01(t * 1.6f));
        Vector3 head = t * 1.6f < 1f ? meet - from : Vector3.forward;
        if (t * 1.6f >= 1f) torp = meet + Vector3.forward * (DmMt(240f) * (t * 1.6f - 1f) / 0.6f);
        Put(ship, Vector3.zero, Vector3.forward, 1f, Style.Own);
        Put(torpedo, torp, head, Fit(torpedo, r, 0.12f), Style.Hostile);
        EndModels();
        if (!DmB("Wakes", true)) return;
        GL.Begin(GL.LINES);
        DrawDemoWake(Vector3.zero, ship.Length);
        GL.End();
        FlushTriangles();
    }

    private static void DrawDemoWake(Vector3 pos, float length)
    {
        _wake.Clear();
        Vector3 stern = pos - Vector3.forward * (length * 0.5f);
        _wake.Add(new Runner.WakePoint { Pos = stern, Life = 1f });
        for (int k = 1; k <= 14; k++)
            _wake.Add(new Runner.WakePoint { Pos = stern + new Vector3(DmMt(Mathf.Sin(k * 0.5f) * 8f), 0f, -DmMt(55f) * k), Life = 1f - k / 15f });
        DrawWake(_wake, Vector3.forward, DmMt(16f), false, 0f);
    }

    private static Cat DemoCategory(PreviewSetup p)
    {
        MenuItem row = DemoRow(DemoFocus);
        if (row != null && SettingsCatalog.SectionCat.TryGetValue(row.GroupKey, out Cat cat)) return cat;
        return p.HasSection ? p.Section : new Cat(Kind.Ship, Role.Unit);
    }

    private static PvModels.Set DemoSubject(Cat cat)
    {
        if (cat.R == Role.Asw) return Unit(MunitionFolder, TorpedoMk48);
        if (cat.R == Role.Bomb) return Unit(MunitionFolder, "wp_fab-250");
        if (cat.R == Role.Sam) return Unit(MunitionFolder, cat.K == Kind.Air ? "usn_aim-7e" : "usn_rim-66a");
        if (cat.R != Role.Unit) return Unit(MunitionFolder, MissileHarpoon);
        switch (cat.K)
        {
            case Kind.Air: return Unit(AircraftFolder, JetF14);
            case Kind.Sub: return Unit(VesselFolder, SubLosAngeles);
            case Kind.Other: return Unit("/land_units", "usa_mbt_m60");
            case Kind.Misc: return Unit(VesselFolder, "all_life_raft");
            default: return Unit(VesselFolder, ShipTico);
        }
    }

    private static void DemoDropLines(PreviewSetup p, Material mat)
    {
        Cat cat = DemoCategory(p);
        bool underwater = Foc("Drop line to the surface") || cat.R == Role.Asw;
        float r = DmMt(underwater ? 140f : 90f);
        Vector3 pos = Vector3.up * (r * (underwater ? -0.85f : 0.85f));
        DemoCam(p, mat, pos * 0.5f, r);
        DemoGrid(r * 1.3f, 10);
        PvModels.Set subject = DemoSubject(cat);
        Put(subject, pos, Vector3.forward, Fit(subject, r, 0.45f), Style.Own);
        EndModels();
        if (!DmB(DemoFocus, true)) return;
        GL.Begin(GL.LINES);
        DrawSurfaceDropLine(pos, _dR, SymH(pos), Style.Own, 1f);
        GL.End();
    }

    private static void DemoSeabed(PreviewSetup p, Material mat)
    {
        bool sub = Foc("Sea bed column under the followed sub", "Sea bed columns under every sub");
        string followed = sub ? "Sea bed column under the followed sub" : "Sea bed column under the followed torpedo";
        string every = sub ? "Sea bed columns under every sub" : "Sea bed columns under every torpedo";
        float r = DmMt(145f), bed = DmMt(-130f);
        Vector3 first = new Vector3(DmMt(-55f), DmMt(-75f), 0f);
        Vector3 second = new Vector3(DmMt(55f), DmMt(-95f), DmMt(20f));
        DemoCam(p, mat, Vector3.up * (bed * 0.65f), r);
        DemoGrid(r * 1.4f, 10, 0.28f, bed);
        PvModels.Set subject = sub ? Unit(VesselFolder, SubLosAngeles) : Unit(MunitionFolder, TorpedoMk48);
        float scale = Fit(subject, r, 0.35f);
        Put(subject, first, Vector3.forward, scale, Style.Own);
        Put(subject, second, Vector3.forward, scale, Style.Own);
        EndModels();
        if (!DmB(followed, true)) return;
        int noteStart = Notes.Count;
        GL.Begin(GL.LINES);
        DrawSeabedColumn(first, bed, _dR, SymH(first), Style.Own, 1f);
        if (DmB(every, false)) DrawSeabedColumn(second, bed, _dR, SymH(second), Style.Own, 1f);
        GL.End();
        for (int i = noteStart; i < Notes.Count; i++)
            PreviewLabel(p, Notes[i].pos, Notes[i].text, new Vector2(4f, 5f));
    }

    // Two sterns in close-up, with the separation compressed so both plumes fit in the picture.
    private static void DemoCavitation(PreviewSetup p, Material mat)
    {
        PvModels.Set sub = Unit(VesselFolder, SubLosAngeles);
        Vector3 first = new Vector3(DmMt(-19f), DmMt(-26f), 0f);
        Vector3 second = new Vector3(DmMt(19f), DmMt(-26f), DmMt(7f));
        DemoCam(p, mat, (first + second) * 0.5f - Vector3.forward * DmMt(5f), DmMt(32f));
        Vector3 fromStern = Vector3.forward * -sub.Bounds.min.z;
        Put(sub, first + fromStern, Vector3.forward, 1f, Style.Own);
        Put(sub, second + fromStern, Vector3.forward, 1f, Style.Own);
        EndModels();
        GL.Begin(GL.LINES);
        DrawPropellerPlume(first, DefaultPropRadius, Vector3.forward, 83, _dCam, _dR, _dU, _dFwd, _dWppScale);
        if (DmB("Cavitation of every unit", false))
            DrawPropellerPlume(second, DefaultPropRadius, Vector3.forward, 101, _dCam, _dR, _dU, _dFwd, _dWppScale);
        GL.End();
        PreviewLabel(p, first, "Followed", new Vector2(-24f, 12f));
        PreviewLabel(p, second, "Outside 10 nm", new Vector2(6f, 12f));
    }

    private static void DemoCiws(PreviewSetup p, Material mat)
    {
        float r = DmMt(110f);
        Vector3 muzzle = new Vector3(0f, DmMt(14f), 0f);
        Vector3 dir = new Vector3(0.2f, 0.23f, 1f).normalized;
        DemoCam(p, mat, muzzle + dir * (r * 0.43f), r);
        Put(Unit(VesselFolder, ShipTico), Vector3.zero, Vector3.forward, 1f, Style.Own);
        EndModels();
        if (!DmB("Gun rounds (and CIWS)", true)) return;
        bool game = DmB("CIWS as the game's tracers", true);
        if (!game) GL.Begin(GL.LINES);
        for (int i = 0; i < 8; i++)
        {
            float t = Mathf.Repeat(DmT * 0.72f + i / 8f, 1f);
            Vector3 pos = muzzle + dir * (r * 1.2f * t);
            if (game)
                Rounds.QueueGameTracer(pos, dir, r * 0.070f, DmMt(0.35f), new Color(1f, 0.65f, 0.25f, 0.4f), _dCam, _dFwd, _dR, _dWppScale);
            else
                Rounds.Tracer(pos, dir * (r * 0.070f), Style.Ciws, _dCam, _dFwd, _dR, _dWppScale);
        }
        if (game) Rounds.DrawTracers();
        else GL.End();
    }

    private static void DemoTrails(PreviewSetup p, Material mat)
    {
        Cat cat = DemoCategory(p);
        bool weapon = cat.R != Role.Unit;
        float keep = weapon ? Mathf.Max(5f, LookSettings.WeaponTrailSeconds.Of(cat)) : Mathf.Max(10f, Plugin.TrailSeconds.Value);
        float history = weapon ? 600f : 1800f;
        PvModels.Set subject = DemoSubject(cat);
        float r = Mathf.Max(subject.Length * 2f, DmMt(weapon ? 200f : 90f));
        Vector3 current = new Vector3(r * 0.55f, r * 0.05f, r * 0.2f);
        DemoCam(p, mat, Vector3.zero, r);
        DemoGrid(r * 1.5f, 12, 0.35f);
        Vector3 heading = new Vector3(1f, 0f, 0.55f);
        Put(subject, current, heading, Fit(subject, r, 0.2f), Style.Own);
        EndModels();
        if (!DmB("Trails", true)) return;
        var points = new List<Vector3>(120);
        var times = new List<double>(120);
        for (int i = 120; i > 0; i--)
        {
            float u = i / 120f;
            points.Add(current - new Vector3(r * 1.4f * u, 0f, r * 0.26f * Mathf.Sin(u * Mathf.PI)));
            times.Add(history * (1f - u));
        }
        GL.Begin(GL.LINES);
        Looks.Trail(Gl, points, times, current, history, keep, Style.Own, 0.5f);
        GL.End();
    }

    private static void DemoFrontSurface(PreviewSetup p, Material mat)
    {
        Cat cat = DemoCategory(p);
        if (DemoRow(DemoFocus)?.Entry == Plugin.FrontOnlyBy[new Cat(Kind.Misc, Role.Unit)])
            cat = new Cat(Kind.Misc, Role.Unit);
        PvModels.Set subject = DemoSubject(cat);
        if (!subject.Ok) return;
        DemoCam(p, mat, subject.Bounds.center, subject.Bounds.size.magnitude * 0.65f);
        Models.DrawSurfacePreview(subject.Parts, Matrix4x4.identity, DmB("Front surface only", true), Style.Own,
                                  Plugin.ModelOpacityBy.Get(cat), Plugin.ModelGlowBy.Get(cat));
    }

    /// <summary>
    /// Fires: the live fire cells (FiresModule.FireAt, the module canvas sized by this picture) on the ship's foredeck
    /// (a big fire: more cells) and its flight deck (a small one). True size. With the game's own effects shown, Sensor View draws no
    /// fire of its own, and neither does the picture.
    /// </summary>
    private static void DemoFires(PreviewSetup p, Material mat)
    {
        PvModels.Set ship = Unit(VesselFolder, ShipTico);
        float r = Mathf.Max(DmMt(60f), ship.Length * 0.55f);
        DemoCam(p, mat, new Vector3(0f, DmMt(14f), 0f), r);
        DemoGrid(r * 1.4f, 8, 0.3f);
        Matrix4x4 sm = Put(ship, Vector3.zero, Vector3.forward, 1f, Style.Own);
        EndModels();
        if (!DmB("Fires", true) || Plugin.GameEffectsOverlay.Value) return;
        GL.Begin(GL.LINES);
        // on the decks (model units: main deck y about 0.14; foredeck z 0.55, flight deck z -0.59), a big fire and a small one
        FiresModule.FireAt(_previewCanvas, sm.MultiplyPoint3x4(new Vector3(0f, 0.14f, 0.55f)), 6, 3f, _dR, _dU);
        FiresModule.FireAt(_previewCanvas, sm.MultiplyPoint3x4(new Vector3(0f, 0.14f, -0.59f)), 3, 11f, _dR, _dU);
        GL.End();
    }

    /// <summary>Sonobuoys through the live contact code: the buoy on the surface and its line down to the hydrophone, a deep one and a shallow one.</summary>
    private static void DemoBuoys(PreviewSetup p, Material mat)
    {
        DemoCam(p, mat, new Vector3(0f, DmMt(-60f), 0f), DmMt(260f));
        DemoGrid(DmMt(320f), 10, 0.35f);
        if (!DmB("Sonobuoys", true)) return;
        Vector3 b1 = new Vector3(DmMt(-110f), 0f, DmMt(40f)), b2 = new Vector3(DmMt(120f), 0f, DmMt(-50f));
        _dc.Clear();
        Contact c1 = Ct(b1, 0); c1.IsBuoy = true; c1.HasAux = true; c1.Aux = b1 + Vector3.down * DmMt(120f); c1.Color = Style.Buoy;
        Contact c2 = Ct(b2, 0); c2.IsBuoy = true; c2.HasAux = true; c2.Aux = b2 + Vector3.down * DmMt(30f); c2.Color = Style.Buoy;
        _dc.Add(c1);
        _dc.Add(c2);
        DrawDemoContacts(_dc);
    }

    /// <summary>
    /// End markers and gun aim. A Harpoon (bigger than life) flies into the enemy ship; where it ends the live end marker shows
    /// (the marker code in DrawContacts) and stays for the End markers time. An enemy F-14A with gun aim crosses ahead of it
    /// (Rounds.AimCross): one for a slow gun (80 rounds a minute), one for a fast gun (240), each only below the setting's rate.
    /// No missile route: the live code draws none for missiles.
    /// </summary>
    private static void DemoWeapons(PreviewSetup p, Material mat)
    {
        bool ends = DmB("End markers", true);
        float rpm = LookSettings.FastGunRpm.Now;
        PvModels.Set ship = Unit(VesselFolder, ShipKirov), harpoon = Unit(MunitionFolder, MissileHarpoon), f14 = Unit(AircraftFolder, JetF14);
        Vector3 hit = new Vector3(DmMt(-10f), DmMt(9f), DmMt(20f)), from = new Vector3(DmMt(-300f), DmMt(14f), DmMt(-110f));
        Vector3 jet = new Vector3(DmMt(130f), DmMt(150f), DmMt(90f));
        // one picture per row: the missile and its end marker on the ship; the aircraft and its aim crosses, close
        bool onEnds = Foc("End markers"), onAim = Foc("No gun aim cross at or above (rpm)");
        float r = onAim ? DmMt(75f) : onEnds ? DmMt(230f) : DmMt(360f);
        DemoCam(p, mat, onAim ? jet + new Vector3(DmMt(-45f), 0f, 0f) : onEnds ? new Vector3(DmMt(-90f), DmMt(20f), DmMt(-20f)) : new Vector3(DmMt(-40f), DmMt(55f), 0f), r);
        DemoGrid(DmMt(450f), 10, 0.35f);
        float t = Mathf.Repeat(DmT, 6f);            // 0-3 s flying in, then 3 s with the marker
        Put(ship, Vector3.zero, Vector3.forward, 1f, Style.Hostile);
        if (!onAim && t < 3f) Put(harpoon, Vector3.Lerp(from, hit, t / 3f), hit - from, Fit(harpoon, r, 0.11f), Style.Own);
        if (!onEnds) Put(f14, jet, Vector3.left, onAim ? 1f : Fit(f14, r, 0.15f), Style.Hostile);
        EndModels();
        var markers = new List<Runner.Marker>();
        if (ends && !onAim && t >= 3f) markers.Add(new Runner.Marker { Pos = hit, Color = Style.Dud, Until = Time.unscaledTime + (1f - (t - 3f) / 3f) * LookSettings.DeathMarkerSeconds.Now });
        _dc.Clear();
        DrawDemoContacts(_dc, markers);
        if (onEnds) return;
        GL.Begin(GL.LINES);
        if (80f < rpm) Rounds.AimCross(jet + new Vector3(DmMt(-60f), 0f, DmMt(-8f)), Style.Shell, _dCam, _dFwd, _dR, _dWppScale);
        if (240f < rpm) Rounds.AimCross(jet + new Vector3(DmMt(-95f), DmMt(10f), DmMt(12f)), Style.Shell, _dCam, _dFwd, _dR, _dWppScale);
        GL.End();
    }

    /// <summary>
    /// Destroyed units, on a 9 s loop: the ship afloat (2 s), then destroyed - its damaged model from the game, in the destroyed
    /// colour - for as long as the settings keep it (the stay time sped up to 6 s), then gone.
    /// </summary>
    private static void DemoDestroyed(PreviewSetup p, Material mat)
    {
        PvModels.Set ship = Unit(VesselFolder, ShipTico);
        float r = Mathf.Max(DmMt(60f), ship.Length * 0.6f);
        DemoCam(p, mat, new Vector3(0f, DmMt(12f), 0f), r);
        DemoGrid(r * 1.4f, 8, 0.35f);
        bool on = Plugin.ShowDestroyed.Value, forever = Plugin.KeepDestroyed.Value;
        float stay = Plugin.DestroyedHideSeconds.Value;
        float u = Mathf.Repeat(DmT, 9f);
        if (u < 2f) Put(ship, Vector3.zero, Vector3.forward, 1f, Style.Hostile);
        else if (on && (forever || stay <= 0f || u < 8f)) Put(Unit(VesselFolder, ShipTico, damaged: true), Vector3.zero, Vector3.forward, 1f, Style.Destroyed);
        EndModels();
    }
}
