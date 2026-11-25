using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The options menu's "?" previews (user 2026-11-03: "like that demo you show me, shown when clicking '?'"; prototype: the
/// sea-skimmer search cone). A small scene built with the view's own shapes - FovFrustum with the live settings, so it is exactly
/// what the game draws - rendered into the menu's RenderTexture from Runner's post-render hook (not from the GUI pass), with its own
/// orbit camera and a height exaggeration so a strip a few metres high and many miles long can be seen.
/// </summary>
internal static partial class Scene
{
    /// <summary>What the preview shows and from where (the options menu sets it).</summary>
    internal sealed class PreviewSetup
    {
        internal string Topic;                       // null = no preview open
        internal Cat Section; internal bool HasSection;   // the weapon section whose look copies the picture uses (the row's)
        internal RenderTexture Target;
        internal float Yaw = 35f, Pitch = 20f, Distance = 1f;     // camera: degrees, degrees, x the distance that fits the whole scene
        internal float Exaggerate;                   // heights x this while the strip is shown; 0 = auto (the strip's top at ~1/5 of the range)
        internal float ShownK = 1f;                  // the height factor of the last picture (the hint)
        internal float AltitudeM = 10f, RangeNm = 10f, HalfFovDeg = 20f;
        internal float TorpedoDepthFt = 200f, TorpedoRunNm = 8f;  // the torpedo route's own values (true size, game units)
        internal AmmunitionParameters.SearchMode TorpedoSearch;   // its search pattern
        internal AmmunitionParameters.SearchMode[] TorpedoModes = { AmmunitionParameters.SearchMode.None };
        internal bool Ghost = true;                  // the uncut cone, faint, for comparison
        internal int Preset;                         // index into Presets; the last one is the sandbox (free values)
        internal bool StripShown;                    // the last picture had the cut strip (heights stretched) - else true size
        internal AmmunitionParameters Ammo;          // the preset missile's own data (null in the sandbox)
        internal readonly List<(Mesh mesh, Matrix4x4 local)> Model = new List<(Mesh, Matrix4x4)>();
        internal Bounds ModelBounds;
        internal readonly List<(Vector2 at, Vector2 px, string text)> Labels = new List<(Vector2, Vector2, string)>();   // 0..1 across / down, pixel offset

        internal bool Sandbox => Presets[Mathf.Clamp(Preset, 0, Presets.Length - 1)].sandbox;

        /// <summary>The seeker angle shown is the wide one (fired at a position); false = the narrow one (fired at a target). To-do 75.</summary>
        internal bool WideFov;

        /// <summary>The preset missile has two seeker angles (SeekerFOV=wide,narrow), so the card offers the choice.</summary>
        internal bool TwoFovs => Ammo != null && !Sandbox && Topic != "torpedoroute"
                                 && Mathf.Abs(Ammo._narrowSeekerFOV - Ammo._wideSeekerFOV) > 0.01f;

        internal void ResetView()
        {
            Yaw = 35f; Pitch = 20f; Distance = 1f; Exaggerate = 0f; Ghost = true;
        }
    }

    /// <summary>The preview's missiles (user 2026-11-03: "models should be preset section, like tomahawk and sandbox"): ammunition file, or null = sandbox.</summary>
    /// (user 2026-11-03: "I mean the sandbox missile ssn12" - the sandbox is the SS-N-12, its group leader at 2000 ft)
    internal static readonly (string file, TextKey name, bool sandbox)[] MissilePresets =
    {
        ("usn_rgm-109b", S.PreviewTomahawk, false), ("usn_rgm-84a", S.PreviewHarpoon, false), ("wp_ss-n-12", S.PreviewSandbox, true),
    };

    /// <summary>The torpedo-route preview's submarines' torpedoes (Mk 48 and two Soviet ones; SET-65 and USET-80 offer snake / circle / none).</summary>
    internal static readonly (string file, TextKey name, bool sandbox)[] TorpedoPresets =
    {
        ("usn_mk48", S.PreviewMk48, false), ("wp_set-65", S.PreviewSet65, false), ("wp_uset-80", S.PreviewUset80, false),
    };

    internal static (string file, TextKey name, bool sandbox)[] PresetsFor(string topic) =>
        topic == "torpedoroute" ? TorpedoPresets : MissilePresets;

    /// <summary>The presets of the open topic (the menu's buttons and SetPreset use these).</summary>
    internal static (string file, TextKey name, bool sandbox)[] Presets => PresetsFor(Preview.Topic);

    /// <summary>
    /// Picks a preset: the game's own data for that missile (AmmunitionParameters.Create, as the game's ResourceLoader does) - its
    /// sea-skimming height, seeker range (as the map and the view draw it) and field of view - and its model (the ammunition file's
    /// [Models] ResourcesFolder + ResourcesRoot prefab, its ResourcesMesh part, as WeaponSystemHardpoint loads it). Sandbox: free values.
    /// </summary>
    internal static void SetPreset(int i)
    {
        PreviewSetup p = Preview;
        p.Preset = Mathf.Clamp(i, 0, Presets.Length - 1);
        p.Ammo = null;
        p.Model.Clear();
        string file = Presets[p.Preset].file;
        try
        {
            AmmunitionParameters ap = AmmunitionParameters.Create(file, 0, null);
            if (ap == null) { Plugin.Log.LogWarning("Preview: no ammunition data for " + file); return; }
            p.Ammo = ap;
            if (p.Topic == "torpedoroute")
            {
                float ftPerUnit = Runner.MetersPerUnit * 3.28084f;
                float maxDepthFt = Mathf.Max(5f, ap._maxDepthUnity * ftPerUnit);
                p.TorpedoDepthFt = Mathf.Clamp(-ap._defaultDepth * ftPerUnit, 5f, maxDepthFt);
                float maxNm = ap._launchRangesInUnity.y / Runner.UnitsPerNm;
                // enable where the seeker first sees a target at its maximum range (the view's own enable rule)
                float seekerUnits = ScanRange(ap);
                p.TorpedoRunNm = Mathf.Max(0.5f, (maxNm > 0f ? maxNm : 10f) - seekerUnits / Runner.UnitsPerNm);
                p.TorpedoSearch = ap.SearchModeSetting.Value;
                List<AmmunitionParameters.SearchMode> modes = new List<AmmunitionParameters.SearchMode>();
                if (ap._availableSearchModes != null)
                    foreach (AmmunitionParameters.SearchMode m in ap._availableSearchModes)
                        if (!modes.Contains(m)) modes.Add(m);
                if (modes.Count == 0) modes.Add(p.TorpedoSearch);
                p.TorpedoModes = modes.ToArray();
                if (!modes.Contains(p.TorpedoSearch)) p.TorpedoSearch = modes[0];
            }
            else
            {
                p.AltitudeM = ap._seaSkimmingAltUnity * Runner.MetersPerUnit;
                p.RangeNm = BearingLaunchPrediction.EffectiveSeekerRange(ap) * Runner.MetersPerUnit / 1852f;
                // SeekerFOV=wide,narrow: the game uses the narrow one when fired at a target (WeaponBase launch), the wide one at a
                // position; a fresh AmmunitionParameters holds the wide one. The picture starts with a targeted shot (to-do 75).
                p.WideFov = false;
                p.HalfFovDeg = Mathf.Clamp(ap._narrowSeekerFOV * 0.5f, 0.5f, 85f);
                // the sandbox SS-N-12 starts where its group leader flies (GroupLeaderAlt 2000 ft in its ammunition file)
                if (Presets[p.Preset].sandbox) p.AltitudeM = 2000f / 3.28084f;
            }
            IniHandler ini = Utils.openIniFile("/ammunition", "/" + file + ".ini", logErrors: false);
            if (ini == null) return;
            string folder = ini.readValue("Models", "ResourcesFolder", ""), root = ini.readValue("Models", "ResourcesRoot", "");
            string part = ini.readValue("Models", "ResourcesMesh", "");
            GameObject prefab = Singleton<ResourceLoader>.Instance.getGameObjectResource(folder + root, true);
            if (prefab == null) return;
            Transform t = string.IsNullOrEmpty(part) ? null : prefab.transform.Find(part);
            GameObject model = t != null ? t.gameObject : prefab;
            Matrix4x4 toRoot = model.transform.worldToLocalMatrix;
            bool first = true;
            foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Matrix4x4 local = toRoot * mf.transform.localToWorldMatrix;
                p.Model.Add((mf.sharedMesh, local));
                Bounds b = mf.sharedMesh.bounds;
                foreach (Vector3 c in Corners(b))
                {
                    Vector3 w = local.MultiplyPoint3x4(c);
                    if (first) { p.ModelBounds = new Bounds(w, Vector3.zero); first = false; }
                    else p.ModelBounds.Encapsulate(w);
                }
            }
        }
        catch (System.Exception e) { Plugin.LogOnce("preview-preset-" + file, e); }
        Plugin.Log.LogInfo($"Preview {file}: {(p.Ammo != null ? "data read" : "no data")}, {p.Model.Count} model part(s), size " +
                           $"{p.ModelBounds.size} (z = its length), " +
                           (p.Topic == "torpedoroute"
                               ? $"depth {p.TorpedoDepthFt:0} ft, run {p.TorpedoRunNm:0.0} nm, {PatternName(p.TorpedoSearch).T}"
                               : $"skims at {p.AltitudeM:0} m, seeker {p.RangeNm:0} nm, half FOV {p.HalfFovDeg:0} deg"));
    }

    /// <summary>The preset missile's seeker angle as fired at a position (wide) or at a target (narrow).</summary>
    internal static void SetPreviewFov(bool wide)
    {
        PreviewSetup p = Preview;
        p.WideFov = wide;
        if (p.Ammo != null) p.HalfFovDeg = Mathf.Clamp((wide ? p.Ammo._wideSeekerFOV : p.Ammo._narrowSeekerFOV) * 0.5f, 0.5f, 85f);
    }

    /// <summary>A search mode's name for the torpedo preview's labels and pattern buttons.</summary>
    internal static TextKey PatternName(AmmunitionParameters.SearchMode m)
    {
        switch (m)
        {
            case AmmunitionParameters.SearchMode.Snake: return S.PreviewPatternSnake;
            case AmmunitionParameters.SearchMode.Circle: return S.PreviewPatternCircle;
            case AmmunitionParameters.SearchMode.Spiral: return S.PreviewPatternSpiral;
            case AmmunitionParameters.SearchMode.Ladder: return S.PreviewPatternLadder;
            default: return S.PreviewPatternNone;
        }
    }

    /// <summary>
    /// [Display] SurfaceSearchFanDeg (the second "?" preview, user 2026-11-03: "anything simple for you to make another demo"): a
    /// surface shot's search cone as the game draws it - cut flat under a ceiling rising from the seeker at that angle (Scene.SurfaceFan:
    /// at most the cone's half angle; not for air shots or anti-air missiles) and at the sea while ClipAtSea is on - with the whole
    /// uncut cone faint round it. True size: the fan is a fair part of the cone, nothing to stretch.
    /// </summary>
    private static void FanScene(PreviewSetup p, Material mat)
    {
        float mpu = Runner.MetersPerUnit, r0 = 0.4f / mpu;
        float len = Mathf.Max(0.5f, p.RangeNm) * 1852f / mpu;
        Vector3 nose = new Vector3(0f, Mathf.Max(0.5f, p.AltitudeM) / mpu, 0f), fwd = Vector3.forward;
        float half = Mathf.Clamp(p.HalfFovDeg, 0.5f, 85f);
        float rim = r0 + Mathf.Tan(half * Mathf.Deg2Rad) * len;
        float fan = LookSettings.SurfaceSearchFanDeg.Now;
        float ceiling = fan > 0f ? Mathf.Min(fan, half) : -1f;
        p.StripShown = false;
        p.ShownK = 1f;

        // fit, at true size: the grid, the whole cone to its rim, the missile
        float xExt = Mathf.Max(0.6f * len, rim), zMin = -0.2f * len, zMax = 1.2f * len, yExt = Mathf.Max(rim, nose.y);
        Vector3 target = new Vector3(0f, nose.y, (zMin + zMax) * 0.5f);
        float radius = Mathf.Sqrt(xExt * xExt + 0.25f * (zMax - zMin) * (zMax - zMin) + yExt * yExt);
        float camDist = radius / Mathf.Tan(20f * Mathf.Deg2Rad) * 0.85f * Mathf.Max(0.05f, p.Distance);
        PreviewCamera(p, target, camDist, 1f, mat);

        GL.Begin(GL.LINES);
        float step = len / 10f;
        for (int i = -6; i <= 6; i++) Line(new Vector3(i * step, 0f, -0.2f * len), new Vector3(i * step, 0f, 1.2f * len), Style.Grid, 0.55f, 0.55f);
        for (int j = -2; j <= 12; j++) Line(new Vector3(-0.6f * len, 0f, j * step), new Vector3(0.6f * len, 0f, j * step), Style.Grid, 0.55f, 0.55f);
        if (p.Model.Count == 0) Line(nose - fwd * (len * 0.04f), nose, Style.Own, 1f, 1f);
        Line(nose, Vector3.zero, Style.Own, 0.7f, 0.7f);
        if (p.Ghost)
        {
            // the whole uncut cone's outline: its rim at the seeker range and four edges from the seeker
            Vector3 end = nose + fwd * len, prevRim = end + Vector3.right * rim;
            for (int i = 1; i <= 96; i++)
            {
                float an = i * Mathf.PI * 2f / 96f;
                Vector3 q = end + (Vector3.right * Mathf.Cos(an) + Vector3.up * Mathf.Sin(an)) * rim;
                Line(prevRim, q, RadarColor, 0.45f, 0.45f);
                prevRim = q;
            }
            foreach (Vector3 d in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down })
                Line(nose, end + d * rim, RadarColor, 0.45f, 0.45f);
        }
        Vector3 top = new Vector3(0f, nose.y + (ceiling >= 0f ? Mathf.Tan(ceiling * Mathf.Deg2Rad) * len : rim), len);
        if (ceiling >= 0f)
        {
            // the ceiling: a level line at the seeker, and its height at the seeker range
            Line(nose, nose + fwd * len, Style.Alert, 0.6f, 0.6f);
            Line(new Vector3(0f, nose.y, len), top, Style.Alert, 1f, 1f);
        }
        GL.End();
        PreviewLabel(p, nose, Presets[p.Preset].name.T, new Vector2(6f, -26f));
        if (ceiling >= 0f)
            PreviewLabel(p, top, S.PreviewCeilingMark.F(ceiling.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture),
                Mathf.RoundToInt((top.y - nose.y) * mpu * 3.28084f)), new Vector2(8f, -9f));

        if (p.Model.Count > 0 && p.ModelBounds.size.z > 1e-4f)
        {
            float sz = camDist * 0.06f / p.ModelBounds.size.z;
            Vector3 c = p.ModelBounds.center;
            Matrix4x4 at = Matrix4x4.Translate(nose) * Matrix4x4.Scale(Vector3.one * sz) * Matrix4x4.Translate(new Vector3(-c.x, -c.y, -p.ModelBounds.max.z));
            PreviewModel(p, at, 1f);
            FlushTriangles();
        }

        _tris.Clear();
        if (p.Ghost)
        {
            _wholeShape = true;
            FovFrustum(nose, r0, fwd, half, len, RadarColor, Mathf.Max(0.04f, LookSettings.ConeOpacity.Now * 0.3f));
            _wholeShape = false;
            FlushTriangles();
        }
        // the cone as the game draws a surface shot's search basket (readable opacity here)
        FovFrustum(nose, r0, fwd, half, len, RadarColor, Mathf.Max(0.22f, LookSettings.ConeOpacity.Now * 0.5f), default, ceiling, -1f, 0f);
        FlushTriangles();
    }

    /// <summary>
    /// The Routes setting of submarine torpedoes: a launcher at the origin at the torpedo's depth, the sea grid at y = 0, the
    /// straight run to the enable point where the seeker switches on, and the search pattern the torpedo's data gives (the view's
    /// own snake / circle / spiral geometry, at the torpedo's search speed). True size: the sea and the route are not stretched.
    /// </summary>
    private static void TorpedoRouteScene(PreviewSetup p, Material mat)
    {
        AmmunitionParameters ap = p.Ammo;
        float mpu = Runner.MetersPerUnit, unitsNm = Runner.UnitsPerNm, ftPerUnit = mpu * 3.28084f;
        p.StripShown = false;
        p.ShownK = 1f;
        float depthFt = Mathf.Max(5f, p.TorpedoDepthFt), y = -depthFt / ftPerUnit;
        float run = Mathf.Max(0.5f, p.TorpedoRunNm) * unitsNm;
        Vector3 launch = new Vector3(0f, y, 0f), enable = new Vector3(0f, y, run), fwd = Vector3.forward;
        Color sonar = SonarColor;
        float range = ap != null ? ScanRange(ap) : 0f;
        float v = ap != null ? SearchSpeed(ap) : 0f;
        float remain = ap != null ? Mathf.Max(0f, ap._launchRangesInUnity.y - run) : 0f;
        float secs = ap != null ? SearchSeconds(remain, v) : 0f;
        float searchLen = v * secs, maxLat = range, far = run + range, spiralR = 0f;
        bool haveTrack = false, spiral = false, straight = false;
        Vector3 spiralC = enable;
        if (ap != null)
        {
            switch (p.TorpedoSearch)
            {
                case AmmunitionParameters.SearchMode.Snake:
                    SnakeTrack(enable, 0f, 0f, secs, ap, out maxLat);
                    haveTrack = _scanPath.Count > 0;
                    break;
                case AmmunitionParameters.SearchMode.Circle:
                    CircleTrack(enable, 0f, 0f, false, 0f, secs, ap);
                    haveTrack = _scanPath.Count > 0;
                    break;
                case AmmunitionParameters.SearchMode.Spiral:
                {
                    // SpiralSearchDown/Up: a circle at 0.0159 x speed / SpiralSearchRadius deg/s, at most the max turn rate
                    float rate = Mathf.Min(0.015915507f * ap._searchVelocityInKnots / Mathf.Max(ap._spiralSearchRadius, 0.01f),
                                           ap._maxTurnRateDegrees);
                    spiralR = rate > 0.01f ? v / (rate * Mathf.Deg2Rad) : Mathf.Max(0.5f, ap._spiralSearchRadius * unitsNm);
                    // it circles to its right, as the live view draws it (SceneWeapons: centre = position + right x radius)
                    spiral = true;
                    spiralC = enable + Vector3.right * spiralR;
                    maxLat = 2f * spiralR + range;
                    far = run + spiralR + range;
                    break;
                }
                default:
                    // no pattern (or ladder, which no torpedo uses): it runs straight on to the end of its run
                    straight = true;
                    far = run + Mathf.Max(remain, 0f);
                    break;
            }
            if ((p.TorpedoSearch == AmmunitionParameters.SearchMode.Circle || p.TorpedoSearch == AmmunitionParameters.SearchMode.Snake) && !haveTrack)
            {
                straight = true;
                far = run + Mathf.Max(remain, 0f);
            }
        }
        if (haveTrack)
            foreach (Vector3 q in _scanPath)
            {
                maxLat = Mathf.Max(maxLat, Mathf.Abs(q.x));
                far = Mathf.Max(far, q.z + range);
            }
        float len = Mathf.Max(run + Mathf.Max(searchLen, range) + 1f, 1f);
        float xExt = Mathf.Max(maxLat, 0.2f * len, 0.4f / mpu);
        float zMin = -0.15f * len, zMax = Mathf.Max(far, 1.05f * len);
        float yExt = Mathf.Max(Mathf.Abs(y), 0.02f * len);
        Vector3 target = new Vector3(0f, y * 0.5f, (zMin + zMax) * 0.5f);
        float fit = Mathf.Sqrt(xExt * xExt + 0.25f * (zMax - zMin) * (zMax - zMin) + yExt * yExt);
        float camDist = fit / Mathf.Tan(20f * Mathf.Deg2Rad) * 0.85f * Mathf.Max(0.05f, p.Distance);
        PreviewCamera(p, target, camDist, 1f, mat);

        GL.Begin(GL.LINES);
        // the sea at y = 0: a grid of tenths of the route
        float step = len / 10f;
        int xn = Mathf.Clamp(Mathf.CeilToInt(xExt / step) + 1, 1, 40);
        int z0 = Mathf.FloorToInt(zMin / step), z1 = Mathf.CeilToInt(zMax / step);
        for (int i = -xn; i <= xn; i++)
            Line(new Vector3(i * step, 0f, zMin), new Vector3(i * step, 0f, zMax), Style.Grid, 0.55f, 0.55f);
        for (int j = z0; j <= z1; j++)
            Line(new Vector3(-xn * step, 0f, j * step), new Vector3(xn * step, 0f, j * step), Style.Grid, 0.55f, 0.55f);
        // the launcher: a short hull line at the origin and a drop line up to the sea
        float mark = Mathf.Max(0.4f / mpu, len * 0.018f);
        Line(new Vector3(-mark, y, 0f), new Vector3(mark, y, 0f), Style.Own, 1f, 1f);
        Line(new Vector3(0f, y, -mark * 0.5f), new Vector3(0f, y, mark * 0.5f), Style.Own, 0.8f, 0.8f);
        Line(launch, Vector3.zero, Style.Own, 0.5f, 0.5f);
        if (p.Model.Count == 0) Line(launch, launch + fwd * (mark * 2f), Style.Own, 1f, 1f);
        // the run to the enable point, at the torpedo's depth
        Line(launch, enable, sonar, 0.8f, 0.8f);
        // the enable mark: the game's 0.5 nm search ring, with a mark at the sea above it
        float enableR = Mathf.Max(0.5f * unitsNm, mark);
        Ring(enable, enableR, sonar, 0.9f);
        Line(enable, new Vector3(enable.x, 0f, enable.z), sonar, 0.4f, 0.4f);
        Line(new Vector3(-mark, 0f, enable.z), new Vector3(mark, 0f, enable.z), Style.Alert, 0.8f, 0.8f);
        // the search pattern, as the view draws a live torpedo's (helpers need no camera: they take plain points)
        if (ap != null)
        {
            switch (p.TorpedoSearch)
            {
                case AmmunitionParameters.SearchMode.Snake:
                    if (haveTrack) DrawSnake(0f, maxLat, ap, y, sonar, null, 1f, null);
                    break;
                case AmmunitionParameters.SearchMode.Circle:
                    if (_centres.Count > 0) DrawLoops(_centres[0], _centres[_centres.Count - 1], ap, y, sonar, null, 1f, null);
                    break;
                case AmmunitionParameters.SearchMode.Spiral:
                {
                    // the circle it flies, the ring its seeker scans, and the depths it climbs and dives between (the live look)
                    Ring(spiralC, spiralR, sonar, 0.5f);
                    ReattackScan(spiralC, spiralR, ap, sonar, null, 1f, innerRing: false);
                    Vector3 col0 = spiralC + new Vector3(0f, 0f, spiralR);
                    float shallow = Mathf.Min(0f, ap._spiralSearchParams.y), top = Mathf.Max(shallow, y), bottom = Mathf.Min(shallow, y);
                    Line(new Vector3(col0.x, 0f, col0.z), new Vector3(col0.x, top, col0.z), sonar, 0.3f, 0.3f);
                    Line(new Vector3(col0.x, top, col0.z), new Vector3(col0.x, bottom, col0.z), sonar, 0.9f, 0.9f);
                    foreach (float ny in new[] { top, bottom })
                        Line(new Vector3(col0.x - mark * 0.5f, ny, col0.z), new Vector3(col0.x + mark * 0.5f, ny, col0.z), sonar, 0.9f, 0.9f);
                    break;
                }
            }
            if (straight)
            {
                // dashed to the end of the run, a cross there (the live view's StraightRun)
                float length = Mathf.Max(remain, mark * 2f);
                Vector3 end = enable + fwd * length;
                const int dashes = 24;
                for (int i = 0; i < dashes; i++)
                    Line(enable + fwd * (length * i / dashes), enable + fwd * (length * (i + 0.55f) / dashes), sonar, 0.55f, 0.55f);
                Line(end + new Vector3(-mark, 0f, -mark), end + new Vector3(mark, 0f, mark), sonar, 0.8f, 0.8f);
                Line(end + new Vector3(-mark, 0f, mark), end + new Vector3(mark, 0f, -mark), sonar, 0.8f, 0.8f);
            }
        }
        GL.End();
        FlushTriangles();
        Notes.Clear();   // the helpers' in-world notes are the game's; the preview labels its own marks

        Vector3 patternAt = haveTrack && _scanPath.Count > 0
            ? _scanPath[Mathf.Clamp(_scanPath.Count * 2 / 3, 0, _scanPath.Count - 1)]
            : spiral ? spiralC - new Vector3(0f, 0f, spiralR)
            : enable + fwd * Mathf.Max(remain * 0.5f, mark * 2f);
        PreviewLabel(p, launch, Presets[p.Preset].name.T, new Vector2(6f, -26f));
        PreviewLabel(p, launch + Vector3.right * (mark * 1.2f), S.TorpedoDepthMark.F(depthFt), new Vector2(6f, 8f));
        PreviewLabel(p, enable + Vector3.right * (enableR * 0.8f), S.TorpedoEnableMark.F(p.TorpedoRunNm), new Vector2(6f, 8f));
        PreviewLabel(p, patternAt, S.TorpedoSearchMark.F(PatternName(p.TorpedoSearch).T, ap != null ? ap._searchVelocityInKnots : 0f),
                     new Vector2(6f, -9f));
        if (spiral && ap != null)
        {
            float shallowFt = -Mathf.Min(0f, ap._spiralSearchParams.y) * ftPerUnit;
            PreviewLabel(p, spiralC + new Vector3(0f, y * 0.5f, spiralR), S.NoteSearchDepth.F(Mathf.Min(shallowFt, depthFt), Mathf.Max(shallowFt, depthFt)),
                         new Vector2(8f, -9f));
        }
        if (straight) PreviewLabel(p, enable + fwd * Mathf.Max(remain, mark * 2f), S.NoteEndOfRun.T, new Vector2(8f, -9f));

        // the torpedo's model at the launch point, enlarged with the camera distance (true size is a speck)
        if (p.Model.Count > 0 && p.ModelBounds.size.z > 1e-4f)
        {
            float sz = camDist * 0.06f / p.ModelBounds.size.z;
            Vector3 c = p.ModelBounds.center;
            Matrix4x4 at = Matrix4x4.Translate(launch) * Matrix4x4.Scale(Vector3.one * sz)
                           * Matrix4x4.Translate(new Vector3(-c.x, -c.y, -p.ModelBounds.max.z));
            PreviewModel(p, at, 1f);
            FlushTriangles();
        }
    }

    /// <summary>A point drawn at true size although the camera stretches heights by k.</summary>
    private static Vector3 True(Vector3 v, float k) => new Vector3(v.x, v.y / k, v.z);


    private static readonly Vector3 _previewLight = new Vector3(0.35f, 0.8f, -0.5f).normalized;

    /// <summary>
    /// The preview missile as the view's models look (a munition: the Own colour, model glow, solid with Munitions solid), drawn as
    /// triangles with the preview's own matrices (MeshReader: also locked game meshes), lit a little so its shape reads. The vertices
    /// are squeezed by 1 / k in height, so the camera's height exaggeration leaves the model its true shape.
    /// </summary>
    private static void PreviewModel(PreviewSetup p, Matrix4x4 at, float k) => DrawParts(p.Model, at, k);

    /// <summary>The same drawing for any game model's parts (PvModels.Set.Parts): the "?" pictures' ships, aircraft and munitions.</summary>
    internal static void DrawParts(IEnumerable<(Mesh mesh, Matrix4x4 local)> parts, Matrix4x4 at, float k) => DrawParts(parts, at, k, Style.Own, -1f);

    /// <summary>... in a given colour; alpha below 0 = the munition rule (solid with Munitions solid, else the model opacity).</summary>
    internal static void DrawParts(IEnumerable<(Mesh mesh, Matrix4x4 local)> parts, Matrix4x4 at, float k, Color baseCol, float alpha)
    {
        Cat cat = new Cat(Kind.Ship, Role.Ssm);
        float gain = Plugin.ModelGlowBy[cat]?.Value ?? 1.6f;
        if (alpha < 0f) alpha = LookSettings.MunitionsOpaque.Now ? 1f : (Plugin.ModelOpacityBy[cat]?.Value ?? 0.3f);
        foreach (var (mesh, local) in parts)
        {
            if (!MeshReader.Get(mesh, out MeshReader.Data d) || d.Verts == null || d.Tris == null) continue;
            Matrix4x4 m = at * local;
            Vector3[] v = d.Verts;
            int[] t = d.Tris;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = m.MultiplyPoint3x4(v[t[i]]), b = m.MultiplyPoint3x4(v[t[i + 1]]), c = m.MultiplyPoint3x4(v[t[i + 2]]);
                Vector3 ta = new Vector3(a.x, a.y * k, a.z), tb = new Vector3(b.x, b.y * k, b.z), tc = new Vector3(c.x, c.y * k, c.z);
                Vector3 n = Vector3.Cross(tb - ta, tc - ta);
                float shade = n.sqrMagnitude > 1e-20f ? 0.45f + 0.55f * Mathf.Abs(Vector3.Dot(n.normalized, _previewLight)) : 0.7f;
                Color col = new Color(Mathf.Min(1f, baseCol.r * gain * shade), Mathf.Min(1f, baseCol.g * gain * shade), Mathf.Min(1f, baseCol.b * gain * shade), alpha);
                Tri(a, col, b, col, c, col);
            }
        }
    }

    private static IEnumerable<Vector3> Corners(Bounds b)
    {
        for (int i = 0; i < 8; i++)
            yield return new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
    }

    internal static readonly PreviewSetup Preview = new PreviewSetup();

    /// <summary>The whole shape, not cut at the sea whatever ClipAtSea says (the preview's uncut cone).</summary>
    private static bool _wholeShape;

    /// <summary>Cut faces are not filled (the preview's uncut cone, only drawn in a band round the strip).</summary>
    private static bool _noCaps;

    /// <summary>The part of a segment between two heights; false when none of it is.</summary>
    private static bool ClipY(ref Vector3 a, ref Vector3 b, float yMin, float yMax)
    {
        if ((a.y < yMin && b.y < yMin) || (a.y > yMax && b.y > yMax)) return false;
        Vector3 d = b - a;
        if (Mathf.Abs(d.y) > 1e-9f)
        {
            float t0 = (yMin - a.y) / d.y, t1 = (yMax - a.y) / d.y;
            float lo = Mathf.Max(0f, Mathf.Min(t0, t1)), hi = Mathf.Min(1f, Mathf.Max(t0, t1));
            if (lo > hi) return false;
            Vector3 a0 = a;
            a = a0 + d * lo;
            b = a0 + d * hi;
        }
        return true;
    }

    private static void BandLine(Vector3 a, Vector3 b, float band, Color col, float alpha)
    {
        if (ClipY(ref a, ref b, -band, band)) Line(a, b, col, alpha, alpha);
    }

    private static Matrix4x4 _pvView, _pvProj;

    /// <summary>A text label at a world point of the preview (drawn by the menu over the picture).</summary>
    private static void PreviewLabel(PreviewSetup p, Vector3 world, string text, Vector2 px)
    {
        Vector4 c = _pvProj * (_pvView * new Vector4(world.x, world.y, world.z, 1f));
        if (c.w <= 1e-5f) return;
        float x = c.x / c.w, y = c.y / c.w;
        if (x < -1.2f || x > 1.2f || y < -1.2f || y > 1.2f) return;
        p.Labels.Add((new Vector2(x * 0.5f + 0.5f, 0.5f - y * 0.5f), px, text));
    }

    /// <summary>From Runner.OnPostRender while the options menu is open: draw the open preview into its texture.</summary>
    internal static void RenderPreview(Camera cam, Material mat)
    {
        PreviewSetup p = Preview;
        if (p.Topic == null || p.Target == null || mat == null || !p.Target.IsCreated()) return;
        RenderTexture prev = RenderTexture.active;
        var lookPrev = LookSettings.None();
        LookSettings.Restore(lookPrev);
        GL.PushMatrix();
        try
        {
            RenderTexture.active = p.Target;
            GL.Viewport(new Rect(0f, 0f, p.Target.width, p.Target.height));
            GL.Clear(true, true, Style.Background);
            p.Labels.Clear();
            lookPrev = p.HasSection ? LookSettings.At(p.Section) : LookSettings.None();
            if (p.Topic == "seaskimmer") SkimmerScene(p, mat);
            else if (p.Topic == "surfacefan") FanScene(p, mat);
            else if (p.Topic == "torpedoroute") TorpedoRouteScene(p, mat);
            else if (IsDemo(p.Topic)) DemoScene(p, mat);
            else if (ModulePreviews.Is(p.Topic)) ModuleScene(p, mat);
        }
        catch (System.Exception e) { Plugin.LogOnce("preview-" + p.Topic, e); }
        finally
        {
            LookSettings.Restore(lookPrev);
            _tris.Clear();
            _wholeShape = false;
            _noCaps = false;
            _topCut = _botCut = false;
            GL.PopMatrix();
            RenderTexture.active = prev;
            if (cam != null) GL.Viewport(cam.pixelRect);
        }
    }

    /// <summary>Sets the preview camera: orbiting a point, heights exaggerated (applied to the world before the camera).</summary>
    /// <summary>The camera orbiting target at dist (already x the user's zoom), heights stretched by k.</summary>
    private static void PreviewCamera(PreviewSetup p, Vector3 target, float dist, float k, Material mat)
    {
        float size = dist;
        Quaternion rot = Quaternion.Euler(p.Pitch, p.Yaw, 0f);
        Vector3 camPos = target - rot * Vector3.forward * dist;
        Matrix4x4 view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(camPos, rot, Vector3.one).inverse
                         * Matrix4x4.Scale(new Vector3(1f, Mathf.Max(1f, k), 1f));
        float aspect = (float)p.Target.width / Mathf.Max(1, p.Target.height);
        Matrix4x4 proj = Matrix4x4.Perspective(40f, aspect, size * 0.01f, size * 10f);
        // (renderIntoTexture false: with true the picture came out upside down in game - user 2026-11-03 screenshot)
        GL.LoadProjectionMatrix(GL.GetGPUProjectionMatrix(proj, false));
        GL.modelview = view;
        _pvView = view;
        _pvProj = proj;
        mat.SetPass(0);
    }

    /// <summary>
    /// A sea-skimmer heading north at the preview's altitude, its search cone as the game draws it now (cut to the strip of sea when
    /// [Display] SeaSkimmerCut is on, with SeaSkimmerSeaPercent and SeaSkimmerEndHeightM), the uncut cone faint round it, the sea grid.
    /// </summary>
    private static void SkimmerScene(PreviewSetup p, Material mat)
    {
        float mpu = Runner.MetersPerUnit;
        float r0Preview = 0.4f / mpu;
        float len = Mathf.Max(0.5f, p.RangeNm) * 1852f / mpu;
        // a preset missile is cut only when the game takes it for a sea-skimmer (Scene.SkimmerType), as in a mission
        bool skimmer = p.Sandbox || p.Ammo == null || SkimmerType(p.Ammo);
        float near = LookSettings.SeaSkimmerCut.Now && skimmer ? Mathf.Clamp(LookSettings.SeaSkimmerStartPercent.Now, 1f, 95f) / 100f : -1f;
        // heights are stretched only to show the thin strip; without it the picture is at true size (no pillar of a cone). Auto:
        // the strip's top (the seeker or the end height) shows at about a fifth of the seeker range - x15 for an SS-N-12 leader at
        // 2000 ft, x100 and more for a 50 ft sea-skimmer (user 2026-11-03: "it is giant again" with a fixed x50 at 2000 ft)
        float stripTop = Mathf.Max(Mathf.Max(0.5f, p.AltitudeM) / mpu, SkimTop);
        float kAuto = Mathf.Clamp(0.2f * len / Mathf.Max(1e-4f, stripTop), 1f, 300f);
        float kTrue = near > 0f ? (p.Exaggerate > 0f ? p.Exaggerate : kAuto) : 1f;
        p.StripShown = near > 0f;
        p.ShownK = kTrue;
        // the band the uncut cone is drawn in: half again the strip's top, above and below the sea
        float band = 1.5f * stripTop;
        Vector3 nose = new Vector3(0f, Mathf.Max(0.5f, p.AltitudeM) / mpu, 0f);
        Vector3 fwd = Vector3.forward;
        // fit: the camera backs off until the whole scene is in the picture - the grid, the cone out to its rim, the strip and the
        // uncut cone's band at this height factor (user 2026-11-03: "still quite big, can you scale down to show everything")
        float rimAt = r0Preview + Mathf.Tan(Mathf.Clamp(p.HalfFovDeg, 0.5f, 85f) * Mathf.Deg2Rad) * len;
        float xExt = Mathf.Max(0.6f * len, rimAt);
        float zMin = -0.2f * len, zMax = Mathf.Max(1.2f * len, len);
        float yExt = near > 0f ? Mathf.Max(band, nose.y) * kTrue : Mathf.Max(rimAt, nose.y);
        Vector3 target = new Vector3(0f, near > 0f ? 0f : yExt * 0.15f, (zMin + zMax) * 0.5f);
        float radius = Mathf.Sqrt(xExt * xExt + 0.25f * (zMax - zMin) * (zMax - zMin) + yExt * yExt);
        float fitDist = radius / Mathf.Tan(20f * Mathf.Deg2Rad) * 0.85f;
        float camDist = fitDist * Mathf.Max(0.05f, p.Distance);
        PreviewCamera(p, target, camDist, kTrue, mat);

        GL.Begin(GL.LINES);
        // the sea: a grid of tenths of the seeker range
        float step = len / 10f;
        for (int i = -6; i <= 6; i++) Line(new Vector3(i * step, 0f, -0.2f * len), new Vector3(i * step, 0f, 1.2f * len), Style.Grid, 0.55f, 0.55f);
        for (int j = -2; j <= 12; j++) Line(new Vector3(-0.6f * len, 0f, j * step), new Vector3(0.6f * len, 0f, j * step), Style.Grid, 0.55f, 0.55f);
        // the missile: its body along the heading and a drop line to the sea
        if (p.Model.Count == 0) Line(nose - fwd * (len * 0.04f), nose, Style.Own, 1f, 1f);
        Line(nose, new Vector3(0f, 0f, 0f), Style.Own, 0.7f, 0.7f);
        if (near > 0f)
        {
            // where the strip's lower edge reaches the sea, and the far end's height
            Vector3 sea = new Vector3(0f, 0f, near * len), far = new Vector3(0f, SkimTop, len);
            Line(sea + Vector3.left * (len * 0.03f), sea + Vector3.right * (len * 0.03f), Style.Alert, 1f, 1f);
            Line(new Vector3(0f, 0f, len), far, Style.Alert, 1f, 1f);
            if (p.Ghost)
            {
                // the whole uncut cone's outline: its rim at the seeker range and four edges from the seeker
                // (stretched like the strip, so the strip lies inside it - user 2026-11-03: "it should be inside the cone"; drawn
                // only in a band round the strip, else it is a pillar many times taller than long)
                float rim = r0Preview + Mathf.Tan(p.HalfFovDeg * Mathf.Deg2Rad) * len;
                Vector3 end = nose + fwd * len, prevRim = end + Vector3.right * rim;
                for (int i = 1; i <= 96; i++)
                {
                    float an = i * Mathf.PI * 2f / 96f;
                    Vector3 q = end + (Vector3.right * Mathf.Cos(an) + Vector3.up * Mathf.Sin(an)) * rim;
                    BandLine(prevRim, q, band, RadarColor, 0.45f);
                    prevRim = q;
                }
                foreach (Vector3 d in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down })
                    BandLine(nose, end + d * rim, band, RadarColor, 0.45f);
            }
            PreviewLabel(p, sea + Vector3.right * (len * 0.035f), S.PreviewSeaMark.F(Mathf.RoundToInt(near * 100f)), new Vector2(6f, 8f));
            PreviewLabel(p, far, S.PreviewEndMark.F(Mathf.RoundToInt(LookSettings.SeaSkimmerEndHeightM.Now * 3.28084f)), new Vector2(8f, -9f));
        }
        GL.End();
        PreviewLabel(p, nose, Presets[p.Preset].name.T, new Vector2(6f, -26f));

        // the missile's own model, enlarged with the camera distance (true size is a speck at this scale), its nose on the seeker
        // point, not stretched by the height exaggeration (the scale is undone in its matrix)
        if (p.Model.Count > 0 && p.ModelBounds.size.z > 1e-4f)
        {
            float k = kTrue, sz = camDist * 0.06f / p.ModelBounds.size.z;
            Vector3 c = p.ModelBounds.center;
            Matrix4x4 at = Matrix4x4.Scale(new Vector3(1f, 1f / k, 1f)) * Matrix4x4.Translate(new Vector3(nose.x, nose.y * k, nose.z))
                           * Matrix4x4.Scale(Vector3.one * sz) * Matrix4x4.Translate(new Vector3(-c.x, -c.y, -p.ModelBounds.max.z));
            PreviewModel(p, at, k);
            FlushTriangles();
        }

        // the cone, with the view's own code and settings (radar colour, search-cone opacity)
        float r0 = r0Preview;
        _tris.Clear();
        if (p.Ghost && near > 0f)
        {
            _wholeShape = true;
            _noCaps = true;
            _topCut = true; _topN = Vector3.down; _topD = band;     // keep y <= band
            _botCut = true; _botN = Vector3.up; _botD = band;       // keep y >= -band
            FovFrustum(nose, r0, fwd, p.HalfFovDeg, len, RadarColor, Mathf.Max(0.04f, LookSettings.ConeOpacity.Now * 0.3f));
            _topCut = _botCut = false;
            _noCaps = false;
            _wholeShape = false;
        }
        FlushTriangles();
        // (readable here: the game's search-cone opacity is a few per cent, which vanishes against the grid in a small picture)
        FovFrustum(nose, r0, fwd, p.HalfFovDeg, len, RadarColor, Mathf.Max(0.22f, LookSettings.ConeOpacity.Now * 0.5f), default, -1f, near, SkimTop);
        FlushTriangles();
    }
}
