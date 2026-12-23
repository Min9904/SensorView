using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using SensorView;
using UnityEngine;

// Sensor View offline renderer: draws the mod's own looks (src/Looks.cs, compiled in unchanged) into PNG files without the game.
// Usage: dotnet run [-- scene ...]   (no scene = all).  Live 3D window: dotnet run -- --view [scene]. Output: tools/OfflineRender/out/<scene>.png, one strip of frames per scene.
// Only Sensor View's own drawing: the game's particles, models and lighting are not here (ships are simple wire stand-ins).

/// <summary>What a scene draws into: the PNG raster or the live 3D viewer.</summary>
internal interface IView : ILookSink
{
    /// <summary>The scene's suggested camera (the raster uses it per frame; the viewer only when a scene is first shown).</summary>
    void Camera(int frame, Vector3 pos, Vector3 target, float fovDeg);
    Vector3 Right { get; }
    Vector3 Up { get; }
    Vector3 CamPos { get; }
    /// <summary>World size of 'pixels' at point p (icon px x world-per-pixel x depth, as Sensor View sizes symbols).</summary>
    float Px(Vector3 p, float pixels);
    Vector3 CamFwd { get; }
    /// <summary>World units of a pixel at depth 1.</summary>
    float PxPerDepth { get; }
}

/// <summary>A view that also takes triangles with a colour per corner (raster and 3D viewer).</summary>
internal interface IFillView : IView, ILookFill { }

internal sealed class Raster : IFillView
{
    public readonly int W, H;
    private readonly float[] _px;
    private Vector3 _cam, _r, _u, _f;
    private float _focal;
    private int _ox;   // x offset of the frame being drawn (frames side by side)
    public int FrameW;

    public Raster(int frameW, int h, int frames)
    {
        FrameW = frameW; W = frameW * frames; H = h;
        _px = new float[W * H * 3];
        Color bg = new Color(0.039f, 0.059f, 0.078f);
        for (int i = 0; i < W * H; i++) { _px[i * 3] = bg.r; _px[i * 3 + 1] = bg.g; _px[i * 3 + 2] = bg.b; }
    }

    public void Camera(int frame, Vector3 pos, Vector3 target, float fovDeg)
    {
        _ox = frame * FrameW;
        _cam = pos;
        _f = (target - pos).normalized;
        _r = Vector3.Cross(Vector3.up, _f).normalized;
        _u = Vector3.Cross(_f, _r);
        _focal = H * 0.5f / Mathf.Tan(fovDeg * 0.5f * Mathf.Deg2Rad);
    }

    public Vector3 Right => _r;
    public Vector3 Up => _u;
    public Vector3 CamPos => _cam;
    public Vector3 CamFwd => _f;
    public float PxPerDepth => 1f / _focal;

    /// <summary>World size of 'pixels' at point p (as Sensor View sizes symbols: icon px x world-per-pixel x depth).</summary>
    public float Px(Vector3 p, float pixels) => pixels * Mathf.Max(0.01f, Vector3.Dot(p - _cam, _f)) / _focal;

    private bool Project(Vector3 p, out float x, out float y, out float z)
    {
        Vector3 d = p - _cam;
        z = Vector3.Dot(d, _f);
        x = y = 0f;
        if (z < 0.01f) return false;
        x = _ox + FrameW * 0.5f + Vector3.Dot(d, _r) / z * _focal;
        y = H * 0.5f - Vector3.Dot(d, _u) / z * _focal;
        return true;
    }

    private void Blend(int x, int y, Color c, float cover)
    {
        if (x < _ox || x >= _ox + FrameW || y < 0 || y >= H) return;
        float a = Mathf.Clamp01(c.a * cover);
        if (a <= 0f) return;
        int i = (y * W + x) * 3;
        _px[i] += (c.r - _px[i]) * a; _px[i + 1] += (c.g - _px[i + 1]) * a; _px[i + 2] += (c.b - _px[i + 2]) * a;
    }

    public void Line(Vector3 a, Vector3 b, Color ca, Color cb)
    {
        if (!Project(a, out float x0, out float y0, out _) || !Project(b, out float x1, out float y1, out _)) return;
        float len = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
        int n = Mathf.Clamp(Mathf.CeilToInt(len * 1.5f), 1, 20000);
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n, x = Mathf.Lerp(x0, x1, t), y = Mathf.Lerp(y0, y1, t);
            Color c = Color.Lerp(ca, cb, t);
            c.a /= 1.5f;   // samples overlap 1.5x along the line
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            Blend(ix, iy, c, (1 - fx) * (1 - fy)); Blend(ix + 1, iy, c, fx * (1 - fy));
            Blend(ix, iy + 1, c, (1 - fx) * fy); Blend(ix + 1, iy + 1, c, fx * fy);
        }
    }

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col)
    {
        if (!Project(a, out float ax, out float ay, out _) || !Project(b, out float bx, out float by, out _) || !Project(c, out float cx, out float cy, out _)) return;
        int x0 = Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx))), x1 = Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx)));
        int y0 = Mathf.FloorToInt(Mathf.Min(ay, Mathf.Min(by, cy))), y1 = Mathf.CeilToInt(Mathf.Max(ay, Mathf.Max(by, cy)));
        float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
        if (Mathf.Abs(area) < 1e-6f) return;
        for (int y = Math.Max(y0, 0); y <= Math.Min(y1, H - 1); y++)
            for (int x = Math.Max(x0, _ox); x <= Math.Min(x1, _ox + FrameW - 1); x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float w0 = ((bx - px) * (cy - py) - (by - py) * (cx - px)) / area;
                float w1 = ((cx - px) * (ay - py) - (cy - py) * (ax - px)) / area;
                float w2 = 1f - w0 - w1;
                if (w0 >= 0 && w1 >= 0 && w2 >= 0) Blend(x, y, col, 1f);
            }
    }

    /// <summary>A triangle with a colour per corner (the glow shells fade per corner).</summary>
    public void TriV(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc)
    {
        if (!Project(a, out float ax, out float ay, out _) || !Project(b, out float bx, out float by, out _) || !Project(c, out float cx, out float cy, out _)) return;
        int x0 = Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx))), x1 = Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx)));
        int y0 = Mathf.FloorToInt(Mathf.Min(ay, Mathf.Min(by, cy))), y1 = Mathf.CeilToInt(Mathf.Max(ay, Mathf.Max(by, cy)));
        float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
        if (Mathf.Abs(area) < 1e-6f) return;
        for (int y = Math.Max(y0, 0); y <= Math.Min(y1, H - 1); y++)
            for (int x = Math.Max(x0, _ox); x <= Math.Min(x1, _ox + FrameW - 1); x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float w0 = ((bx - px) * (cy - py) - (by - py) * (cx - px)) / area;
                float w1 = ((cx - px) * (ay - py) - (cy - py) * (ax - px)) / area;
                float w2 = 1f - w0 - w1;
                if (w0 >= 0 && w1 >= 0 && w2 >= 0) Blend(x, y, ca * w0 + cb * w1 + cc * w2, 1f);
            }
    }

    public void Text(int frame, string s) { /* frame captions are written into the file name list instead */ }

    public void Save(string path)
    {
        var raw = new byte[H * (W * 3 + 1)];
        for (int y = 0; y < H; y++)
        {
            raw[y * (W * 3 + 1)] = 0;
            for (int x = 0; x < W * 3; x++) raw[y * (W * 3 + 1) + 1 + x] = (byte)Mathf.Clamp(Mathf.RoundToInt(_px[y * W * 3 + x] * 255f), 0, 255);
        }
        using var fs = File.Create(path);
        fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        BE(ihdr, 0, W); BE(ihdr, 4, H); ihdr[8] = 8; ihdr[9] = 2;
        Chunk(fs, "IHDR", ihdr);
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(raw);
            Chunk(fs, "IDAT", ms.ToArray());
        }
        Chunk(fs, "IEND", Array.Empty<byte>());
    }

    private static void BE(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; BE(len, 0, data.Length); s.Write(len);
        var td = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++) td[i] = (byte)type[i];
        Buffer.BlockCopy(data, 0, td, 4, data.Length);
        s.Write(td);
        var crc = new byte[4]; BE(crc, 0, (int)Crc(td)); s.Write(crc);
    }

    private static uint[] _crcTable;
    private static uint Crc(byte[] d)
    {
        if (_crcTable == null) { _crcTable = new uint[256]; for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; _crcTable[n] = c; } }
        uint r = 0xFFFFFFFFu;
        foreach (byte b in d) r = _crcTable[(r ^ b) & 0xFF] ^ (r >> 8);
        return r ^ 0xFFFFFFFFu;
    }
}

internal static class Program
{
    // Sensor View's default colours (SensorViewColors.cfg defaults; change here if the user's differ)
    static readonly Color Countermeasure = new Color(0.91f, 0.77f, 0.28f, 1f);
    static readonly Color Sonar = new Color(0.43f, 0.78f, 0.92f, 1f);
    static readonly Color Fire = new Color(1f, 0.45f, 0.1f, 1f);
    static readonly Color Own = new Color(0.47f, 0.78f, 1f, 1f);
    static readonly Color Grid = new Color(0.35f, 0.5f, 0.6f, 0.18f);
    static Color Hex(string h) => new Color(System.Convert.ToInt32(h.Substring(0, 2), 16) / 255f, System.Convert.ToInt32(h.Substring(2, 2), 16) / 255f, System.Convert.ToInt32(h.Substring(4, 2), 16) / 255f, 1f);
    // SensorViewColors.cfg defaults (Runner.cs Style.Bind)
    static readonly Color COwn = Hex("59CCFF"), CFriendly = Hex("73FF99"), CHostile = Hex("FF4738"), CNeutral = Hex("D9D9D9"), CUnknown = Hex("FFD933");
    static readonly Color CRing = Hex("2EB38C"), CRadar = Hex("59FF8C"), CSonar = Hex("4DA6FF"), CDatalink = Hex("BFE6FF"), CWake = Hex("8FD0FF");
    static readonly Color CMine = Hex("FFB0B0"), CBuoy = Hex("7FE0D0"), CSpoofed = Hex("FF8C1A");
    static readonly Color CExplosion = Hex("FF2A1F"), CDud = Hex("8C8C8C"), CSplash = Hex("D6F2FF"), CShell = Hex("FFD84D"), CCiws = Hex("FF8C33"), CAlert = Hex("FF9A1F"), CCm = Hex("FFF000");
    const float Icon = 11f;   // [Display] IconPixels default
    const float SymbolLineOpacity = 0.85f;
    const float MPU = 67.200066f;   // metres per world unit
    const int FW = 480, FH = 300;

    static readonly Dictionary<string, Action<IView, int, float>> Scenes = new Dictionary<string, Action<IView, int, float>>
    {
        ["ship-chaff"] = ShipChaff,
        ["air-bundle"] = AirBundle,
        ["noisemaker"] = Noisemaker,
        ["towed-decoy"] = TowedDecoy,
        ["fire"] = FireScene,
        ["search-areas"] = SearchAreas,
        ["soft-beam"] = SoftBeam,
        ["terrain"] = (v, f, t) => TerrainScene(v, f, t, true),
        ["terrain-shaded"] = (v, f, t) => TerrainScene(v, f, t, false),
        ["symbols"] = Symbols,
        ["contacts"] = Contacts,
        ["rings"] = Rings,
        ["wake"] = WakeScene,
        ["wake-real"] = WakeReal,
        ["dashed"] = DashedScene,
        ["trails"] = TrailsScene,
        ["blasts"] = Blasts,
        ["cavitation"] = Cavitation,
        ["tracers"] = Tracers,
        ["tows"] = Tows,
        ["strict-symbols"] = StrictSymbols,
    };

    static readonly float[] Times = { 0.4f, 1.5f, 3f, 6f };

    internal static IReadOnlyDictionary<string, Action<IView, int, float>> All => Scenes;

    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--view") { Viewer.Run(args.Length > 1 ? args[1] : null); return; }
        string outDir = Path.Combine(AppContext.BaseDirectory, "../../../out");
        Directory.CreateDirectory(outDir);
        var names = args.Length > 0 ? args : new List<string>(Scenes.Keys).ToArray();
        foreach (string name in names)
        {
            if (!Scenes.TryGetValue(name, out var scene)) { Console.WriteLine("unknown scene " + name + " (have: " + string.Join(", ", Scenes.Keys) + ")"); continue; }
            bool big = name.StartsWith("terrain");   // (terrain needs the room: two frames a row would be better, but frames go side by side)
            var r = new Raster(big ? 760 : FW, big ? 520 : FH, Times.Length);
            for (int f = 0; f < Times.Length; f++) scene(r, f, Times[f]);
            string path = Path.GetFullPath(Path.Combine(outDir, name + ".png"));
            r.Save(path);
            Console.WriteLine(path);
        }
    }

    // ---- scene helpers -------------------------------------------------------------------------------------------------

    static void SeaGrid(IView r, Vector3 centre, float half, float step)
    {
        for (float x = -half; x <= half + 1e-4f; x += step)
        {
            r.Line(centre + new Vector3(x, 0, -half), centre + new Vector3(x, 0, half), Grid, Grid);
            r.Line(centre + new Vector3(-half, 0, x), centre + new Vector3(half, 0, x), Grid, Grid);
        }
    }

    /// <summary>A wire stand-in for a ship: hull outline and a superstructure box, length in metres, heading +x.</summary>
    static void Ship(IView r, Vector3 at, float lengthM, Color c)
    {
        float L = lengthM / MPU / 2f, B = L * 0.13f, D = L * 0.08f;
        Vector3[] deck = { at + new Vector3(L, D, 0), at + new Vector3(L * 0.5f, D, B), at + new Vector3(-L, D, B), at + new Vector3(-L, D, -B), at + new Vector3(L * 0.5f, D, -B) };
        for (int i = 0; i < deck.Length; i++) { r.Line(deck[i], deck[(i + 1) % deck.Length], c, c); r.Line(deck[i], deck[i] - new Vector3(0, D * 1.6f, 0), Looks.A(c, 0.5f), Looks.A(c, 0.5f)); }
        Vector3 s0 = at + new Vector3(-L * 0.2f, D, 0);
        float sx = L * 0.22f, sz = B * 0.6f, sh = D * 2.2f;
        for (int k = 0; k < 4; k++)
        {
            Vector3 p = s0 + new Vector3((k & 1) == 0 ? -sx : sx, 0, k < 2 ? -sz : sz);
            r.Line(p, p + new Vector3(0, sh, 0), c, c);
        }
        r.Line(s0 + new Vector3(-sx, sh, -sz), s0 + new Vector3(sx, sh, -sz), c, c); r.Line(s0 + new Vector3(sx, sh, -sz), s0 + new Vector3(sx, sh, sz), c, c);
        r.Line(s0 + new Vector3(sx, sh, sz), s0 + new Vector3(-sx, sh, sz), c, c); r.Line(s0 + new Vector3(-sx, sh, sz), s0 + new Vector3(-sx, sh, -sz), c, c);
    }

    static Vector3 U(float xM, float yM, float zM) => new Vector3(xM / MPU, yM / MPU, zM / MPU);

    // ---- scenes (frame f at time t seconds) ------------------------------------------------------------------------------

    /// <summary>Ship chaff: 6 puffs laid ~250 m off the beam at 60-90 m, the cloud blooming (t 0.4) to full and fading (t 6 of a 7 s life).</summary>
    static void ShipChaff(IView r, int f, float t)
    {
        Vector3 ship = Vector3.zero, cloud = U(0, 70, 260);
        if (f == 2) r.Camera(f, cloud + U(-60, 30, -160), cloud + U(0, 20, 0), 45f);              // close up
        else if (f == 3) r.Camera(f, cloud + U(-40, 700, -60), cloud, 40f);                    // from above
        else r.Camera(f, U(-520, 110, -40), Vector3.Lerp(ship, cloud, 0.75f), 40f);
        SeaGrid(r, Vector3.zero, 15f, 1f);
        Ship(r, ship, 130f, Own);
        var puffs = new List<Vector3>();
        for (int i = 0; i < 6; i++) { float a = i * 1.047f + 0.3f; puffs.Add(cloud + U(Mathf.Cos(a) * 60f, (i % 3) * 12f, Mathf.Sin(a) * 60f)); }
        float life = 7f, bloom = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / 1.5f)), fade = 1f - Mathf.SmoothStep(0, 1, Mathf.Clamp01((t / life - 0.7f) / 0.3f));
        float strength = bloom * fade, spreadM = Mathf.Max(25f, 60f) * 0.5f;
        float h = r.Px(cloud, 18f);
        float S = Mathf.Max(h * 0.6f, spreadM / MPU);
        Looks.Cumulus(r, puffs, cloud, S, 1234, r.Right, r.Up, r.CamPos, Looks.A(Countermeasure, Mathf.Lerp(0.25f, 0.95f, strength)));
    }

    /// <summary>A jet at 3000 m dropping bundles every 0.75 s; frames at four moments of the run.</summary>
    static void AirBundle(IView r, int f, float t)
    {
        float v = 250f, alt = 3000f;
        Vector3 jet = U(v * t, alt, 0);
        r.Camera(f, jet + U(-300, 60, -420), jet + U(-250, -40, 0), 40f);
        for (int i = 0; i < 8; i++)
        {
            float t0 = 0.3f + i * 0.75f;
            if (t < t0) break;
            float age = t - t0;
            Vector3 Pos(float a) => U(v * t0 + v * 0.35f * (1 - Mathf.Exp(-a * 1.6f)) / 1.6f, alt - 0.5f * 9.8f * a * a * 0.6f, 0);
            var track = new List<Vector3>();
            for (float a = 0; a <= age; a += 0.1f) track.Add(Pos(a));
            Vector3 p = Pos(age);
            Vector3 vel = (Pos(age + 0.05f) - p) / 0.05f;
            float life = 4.5f, strength = Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / 0.5f)) * (1f - Mathf.SmoothStep(0, 1, Mathf.Clamp01((age / life - 0.7f) / 0.3f)));
            float h = r.Px(p, 18f);
            Looks.AirBundle(r, p, vel, track, r.Right, r.Up, h, 1f, Countermeasure, strength, Mathf.Max(h * 0.8f, 25f / MPU * 1.5f), 77 + i, t);
        }
        Vector3 fwd = new Vector3(1, 0, 0), side = new Vector3(0, 0, 1);
        float s = 18f / MPU;
        r.Line(jet + fwd * s, jet - fwd * s, new Color(1f, 0.47f, 0.43f), new Color(1f, 0.47f, 0.43f));
        r.Line(jet + side * s * 0.8f, jet - side * s * 0.8f, new Color(1f, 0.47f, 0.43f), new Color(1f, 0.47f, 0.43f));
    }

    /// <summary>A noisemaker at 150 ft, seen from just above the surface.</summary>
    static void Noisemaker(IView r, int f, float t)
    {
        Vector3 at = U(0, -45, 0);
        r.Camera(f, U(-260, 40, -180), at, 40f);
        SeaGrid(r, Vector3.zero, 6f, 0.5f);
        float h = r.Px(at, 18f);
        Color col = Countermeasure;
        Looks.Circle(r, at, r.Right, r.Up, h * 0.2f, col, 16);
        Looks.Bubbles(r, at, 4242, r.Right, r.Up, h, col, t);
        Vector3 foot = new Vector3(at.x, 0, at.z);
        r.Line(at, foot, Looks.A(col, 0.5f), Looks.A(col, 0.15f));
    }

    /// <summary>A ship towing a Nixie-type decoy ~400 m astern at 30 ft.</summary>
    static void TowedDecoy(IView r, int f, float t)
    {
        Vector3 ship = U(0, 0, 0), decoy = U(-400, -9, 0);
        r.Camera(f, U(-300, 120, -420), Vector3.Lerp(ship, decoy, 0.6f), 45f);
        SeaGrid(r, Vector3.zero, 12f, 1f);
        Ship(r, ship, 130f, Own);
        Color col = Countermeasure;
        r.Line(ship + U(-65, 0, 0), decoy, Looks.A(col, 0.55f), Looks.A(col, 0.55f));
    }

    /// <summary>
    /// The soft beam glow (Scene.GlowHalo's shells with the numbers in Looks.cs) round a radar beam, from four sides: side on,
    /// at an angle, nearly along the beam, and straight along it (head on). The beam and shells are plain cut cones with flat
    /// ends here (the live ones have rounded ends and the sea cut). Raster only.
    /// </summary>
    static void SoftBeam(IView view, int f, float t)
    {
        if (!(view is IFillView r)) return;
        Vector3 a = new Vector3(-1f, 0.5f, 0f), b = new Vector3(1f, 0.5f, 0f), mid = (a + b) * 0.5f;
        Vector3[] cams = { mid + new Vector3(0.2f, 0.15f, -2.3f), mid + new Vector3(1.9f, 0.35f, -1.3f), b + new Vector3(1.5f, 0.1f, -0.25f), b + new Vector3(1.6f, 0f, 0f) };
        r.Camera(f, cams[f % cams.Length], f < 2 ? mid : b, 40f);
        SeaGrid(r, Vector3.zero, 4f, 0.5f);
        Color radar = new Color(0.35f, 0.95f, 0.55f, 1f);
        const float ra = 0.05f, rb = 0.16f, alpha = 0.12f, glowWidth = 2f, strength = 0.5f;   // the settings' defaults
        float each = Looks.GlowAlpha(alpha, strength);
        for (int k = 1; k <= Looks.GlowShells; k++)
        {
            float m = Looks.GlowScale(k, glowWidth);
            Cone(r, a, ra * m, b, rb * m, radar, each, each, true);
        }
        Cone(r, a, ra, b, rb, radar, alpha, alpha * 0.55f, false);
    }

    static void Cone(IFillView r, Vector3 a, float ra, Vector3 b, float rb, Color col, float nearA, float farA, bool shell)
    {
        const int steps = 28;
        Vector3 axis = (b - a).normalized;
        float len = (b - a).magnitude;
        Vector3 u = Vector3.Cross(axis, Vector3.up).normalized, v = Vector3.Cross(axis, u);
        Color C(Vector3 p, float al) => Looks.A(col, al * (shell ? Looks.ShellFade(p, a, axis, len, r.CamPos) : 1f));
        for (int i = 1; i <= steps; i++)
        {
            float t0 = (i - 1) * Mathf.PI * 2f / steps, t1 = i * Mathf.PI * 2f / steps;
            Vector3 d0 = u * Mathf.Cos(t0) + v * Mathf.Sin(t0), d1 = u * Mathf.Cos(t1) + v * Mathf.Sin(t1);
            Vector3 pa = a + d0 * ra, na = a + d1 * ra, pb = b + d0 * rb, nb = b + d1 * rb;
            r.TriV(pa, C(pa, nearA), pb, C(pb, farA), nb, C(nb, farA));
            r.TriV(pa, C(pa, nearA), nb, C(nb, farA), na, C(na, nearA));
            r.TriV(a, C(a, nearA), pa, C(pa, nearA), na, C(na, nearA));
            r.TriV(b, C(b, farA), pb, C(pb, farA), nb, C(nb, farA));
        }
    }

    // ---- terrain ------------------------------------------------------------------------------------------------------------------

    static float Hash2(int x, int z) { unchecked { uint h = (uint)(x * 374761393 + z * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF; } }

    static float Noise(float x, float z)
    {
        int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
        float fx = x - ix, fz = z - iz;
        fx = fx * fx * (3f - 2f * fx); fz = fz * fz * (3f - 2f * fz);
        return Mathf.Lerp(Mathf.Lerp(Hash2(ix, iz), Hash2(ix + 1, iz), fx), Mathf.Lerp(Hash2(ix, iz + 1), Hash2(ix + 1, iz + 1), fx), fz);
    }

    /// <summary>A made-up coast in metres: sea in the west, a gently rolling plain, a mountain ridge and foothills.</summary>
    static float GroundM(float x, float z)
    {
        float n = 0f, amp = 1f, f = 1f / 9000f;
        for (int o = 0; o < 5; o++) { n += amp * (Noise(x * f + 17f * o, z * f + 5f * o) - 0.5f); amp *= 0.5f; f *= 2.1f; }
        float coast = Mathf.Clamp01((x + 9000f + 2500f * Mathf.Sin(z / 5000f)) / 6000f);          // 0 in the sea .. 1 inland
        float ridge = Mathf.Exp(-Mathf.Pow((x - 4000f - 2000f * Mathf.Sin(z / 7000f)) / 4500f, 2f));
        return -350f + coast * 420f + n * (60f + 900f * ridge) * coast + ridge * 1100f * coast;
    }

    /// <summary>
    /// Terrain through the mod's own terrain maths (src/TerrainMath.cs: colours, hill shading, shadow grid) on a made-up coast, the
    /// default settings (Topographic - or Shaded, the menu's second look, as scene "terrain-shaded" - hill shading 0.8, relief 3, sun 315 / 35, shadows on). Frames: 1 = stepped as it was until
    /// 2026-11-10 (every triangle on its own, yes / no shadow), 2 = stepped now, 3 = smooth (stepped bands off) now, 4 = stepped now,
    /// close on the plain. The mesh is a square grid like the game's chunks; the shadow grid is filled as Terrain.BuildShadowGrid
    /// does (highest vertex per cell, holes filled by TerrainMath.FillHoles). Raster only. (Frame 1 has the new hole filling too: with
    /// the old one - see FillHoles - every frame showed a lattice of dark squares, which is how that bug was found.)
    /// </summary>
    static void TerrainScene(IView view, int f, float t, bool topographic)
    {
        if (!(view is IFillView r)) return;
        const int n = 150;
        const float halfM = 15000f;
        float half = halfM / MPU, step = 2f * half / n;
        var v = new Vector3[(n + 1) * (n + 1)];
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float x = -half + i * step, z = -half + j * step;
                v[j * (n + 1) + i] = new Vector3(x, GroundM(x * MPU, z * MPU) / MPU, z);
            }
        // the shadow grid: 1.6 cells per mesh step (the live grid is finer than the chunks' meshes too)
        float cell = step / 1.6f;
        int gw = Mathf.CeilToInt(2f * half / cell) + 1, gh = gw;
        var g = new float[gw * gh];
        for (int i = 0; i < g.Length; i++) g[i] = float.NegativeInfinity;
        foreach (Vector3 p in v)
        {
            int cx = (int)((p.x + half) / cell), cz = (int)((p.z + half) / cell);
            if (cx < 0 || cz < 0 || cx >= gw || cz >= gh) continue;
            if (p.y > g[cz * gw + cx]) g[cz * gw + cx] = p.y;
        }
        TerrainMath.FillHoles(g, gw, gh);
        float az = 315f * Mathf.Deg2Rad, el = 35f * Mathf.Deg2Rad;
        Vector3 sun = new Vector3(Mathf.Cos(el) * Mathf.Sin(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az));
        if (f == 3) r.Camera(f, new Vector3(-0.3f * half, 0.16f * half, -0.55f * half), new Vector3(-0.15f * half, 0f, -0.1f * half), 40f);
        else r.Camera(f, new Vector3(-0.25f * half, 0.75f * half, -1.45f * half), new Vector3(0f, 0f, -0.1f * half), 40f);
        // the mesh and its colours only change with the frame: built once per frame and kept (the 3D viewer redraws it 60 times a second)
        int key = f + (topographic ? 0 : 100);
        if (!TerrainCache.TryGetValue(key, out var tris))
        {
            tris = BuildTerrain(r, f, v, n, g, gw, gh, half, cell, sun, topographic);
            TerrainCache[key] = tris;
        }
        foreach (var (line, pa, qa, pb, qb, pc, qc) in tris)
            if (line) r.Line(pa, pb, qa, qa); else r.TriV(pa, qa, pb, qb, pc, qc);
    }

    static readonly Dictionary<int, List<(bool, Vector3, Color, Vector3, Color, Vector3, Color)>> TerrainCache = new Dictionary<int, List<(bool, Vector3, Color, Vector3, Color, Vector3, Color)>>();

    static List<(bool, Vector3, Color, Vector3, Color, Vector3, Color)> BuildTerrain(IFillView r, int f, Vector3[] v, int n, float[] g, int gw, int gh, float half, float cell, Vector3 sun, bool topographic)
    {
        var tris = new List<(bool, Vector3, Color, Vector3, Color, Vector3, Color)>();
        void Put(Vector3 p0, Color c0, Vector3 p1, Color c1, Vector3 p2, Color c2) => tris.Add((false, p0, c0, p1, c1, p2, c2));
        // contour lines (TerrainContours on, TerrainContourFeet 300: the defaults) through the mod's TerrainMath.ContourTri, each
        // square's lines right after its triangles so nearer hills still cover them (no depth buffer in the raster)
        const float contourM = 300f * 0.3048f;
        System.Action<Vector3, Vector3, Color> seg = (p0, p1, col) => tris.Add((true, p0, col, p1, col, p0, col));
        const float hill = 0.8f, relief = 3f;
        Color bg = new Color(0.039f, 0.059f, 0.078f);
        bool old = f == 0, stepped = f != 2;
        Color Col(Vector3 w, Vector3 nrm)
        {
            float sh = old ? (TerrainMath.OldInShadow(g, gw, gh, -half, -half, cell, w, sun, relief, MPU) ? 1f : 0f)
                           : TerrainMath.Shadow(g, gw, gh, -half, -half, cell, w, sun, relief, MPU);
            return TerrainMath.Colour(w, nrm, stepped, topographic, hill, relief, sun, sh, bg, MPU);
        }
        Vector3 Nrm(Vector3 a, Vector3 b, Vector3 c) { Vector3 m = Vector3.Cross(b - a, c - a); return m.y < 0f ? -m : m; }
        // smooth: a normal per vertex from its neighbours
        Vector3[] vn = null;
        if (!stepped)
        {
            vn = new Vector3[v.Length];
            for (int j = 0; j <= n; j++)
                for (int i = 0; i <= n; i++)
                {
                    Vector3 l = v[j * (n + 1) + Math.Max(i - 1, 0)], rr = v[j * (n + 1) + Math.Min(i + 1, n)];
                    Vector3 d = v[Math.Max(j - 1, 0) * (n + 1) + i], u = v[Math.Min(j + 1, n) * (n + 1) + i];
                    Vector3 m = Vector3.Cross(u - d, rr - l);
                    vn[j * (n + 1) + i] = (m.y < 0f ? -m : m).normalized;
                }
        }
        // far squares first (no depth buffer here)
        var order = new List<(float d, int i, int j)>();
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                order.Add(((v[j * (n + 1) + i] - r.CamPos).sqrMagnitude, i, j));
        order.Sort((p, q) => q.d.CompareTo(p.d));
        foreach (var (_, i, j) in order)
        {
            int ia = j * (n + 1) + i, ib = ia + 1, ic = ia + n + 1, id = ic + 1;
            Vector3 a = v[ia], b = v[ib], c = v[ic], d = v[id];
            if (!stepped)
            {
                Color ca = Col(a, vn[ia]), cb = Col(b, vn[ib]), cc = Col(c, vn[ic]), cd = Col(d, vn[id]);
                Put(a, ca, c, cc, b, cb);
                Put(b, cb, c, cc, d, cd);
            }
            else if (old)
            {
                // as Terrain.BuildCore did: each triangle its own face normal, centroid and band
                Color c1 = Col((a + c + b) / 3f, Nrm(a, c, b).normalized), c2 = Col((b + c + d) / 3f, Nrm(b, c, d).normalized);
                Put(a, c1, c, c1, b, c1);
                Put(b, c2, c, c2, d, c2);
            }
            else
            {
                // as Terrain.BuildCore does now: the square's two triangles as one
                Color col = Col(((a + c + b) / 3f + (b + c + d) / 3f) / 2f, (Nrm(a, c, b) + Nrm(b, c, d)).normalized);
                Put(a, col, c, col, b, col);
                Put(b, col, c, col, d, col);
            }
            TerrainMath.ContourTri(a, c, b, a.y, c.y, b.y, contourM, topographic, MPU, seg);
            TerrainMath.ContourTri(b, c, d, b.y, c.y, d.y, contourM, topographic, MPU, seg);
        }
        return tris;
    }

    /// <summary>A ship with three fires (levels 3 / 5 / 8 cells wide) at deck height.</summary>
    static void FireScene(IView r, int f, float t)
    {
        Vector3 ship = Vector3.zero;
        r.Camera(f, U(-45, 28, -105), U(0, 12, 0), 40f);
        SeaGrid(r, Vector3.zero, 6f, 0.5f);
        Ship(r, ship, 130f, Own);
        int[] boxes = { 3, 5, 8 };
        for (int i = 0; i < 3; i++)
        {
            Vector3 at = U(-40 + i * 40, 5, 0);
            float h = r.Px(at, 18f);
            float cell = Mathf.Max(h * 0.12f, 0.02f + 0.006f * boxes[i]), rise = Mathf.Max(h * 1.3f, 0.18f + 0.03f * boxes[i]);
            Looks.FireCells(r, at, boxes[i], i * 1.7f, r.Right, r.Up, cell, rise, Fire, t);
        }
    }

    /// <summary>Torpedo search areas from above: a snake band, a circle-search capsule, a re-attack ring and a wake homer's ring.</summary>
    static void SearchAreas(IView r, int f, float t)
    {
        r.Camera(f, U(-500, 5000, -4500), U(1500, 0, 0), 45f);
        SeaGrid(r, U(1500, 0, 0), 60f, 5f);
        Color sc = Color.Lerp(Own, Sonar, 0.5f);
        Looks.Band(r, U(-1500, -60, -900), U(1500, -60, -900), new Vector3(0, 0, 1), 900f / MPU, sc);
        Looks.Capsule(r, U(3000, -60, -900), U(4500, -60, -900), 1100f / MPU, sc);
        Looks.Capsule(r, U(1000, -60, 1800), U(1000, -60, 1800), 1300f / MPU, sc);
        Looks.DashedRing(r, U(3800, -30, 2000), 6.889874f * 0.6f, Sonar, 0.35f);
    }

    // ---- main view marks (Looks.cs since 2026-11-12) -------------------------------------------------------------------------------

    /// <summary>Forward of the raster camera (right x up), and world per pixel at depth 1, as Scene's wppScale.</summary>
    static Vector3 Fwd(IView r) => Vector3.Cross(r.Right, r.Up);
    static float Wpp(IView r) => r.Px(r.CamPos + Fwd(r), 1f);

    /// <summary>
    /// Every NTDS symbol the game has, through Looks.NtdsSymbol with the Ntds paths (both compiled in unchanged): rows Allied (own
    /// colour), Enemy, Neutral, Unknown; columns Surface, Submarine, Air, Helicopter, Missile (M), Torpedo (T), then land kinds.
    /// Frames: 1 plain, 2 dashed (assumed position, Place 3), 3 selected with heading needles, 4 small (symbol 6 px) for thin-line
    /// readability. The symbol opacity is SymbolLineOpacity (assumed 0.85; check the cfg default).
    /// </summary>
    static void Symbols(IView r, int f, float t)
    {
        r.Camera(f, new Vector3(0, 0, -10), Vector3.zero, 40f);
        string[] postures = { "Allied", "Enemy", "Neutral", "Unknown" };
        Color[] cols = { COwn, CHostile, CNeutral, CUnknown };
        string[] types = { "Surface", "Submarine", "Air", "Helicopter", "Missile", "Torpedo", "SAM", "Radar", "AAA", "MobileUnit", "Airbase", "Port" };
        float px = f == 3 ? 6f : Icon;
        for (int row = 0; row < 4; row++)
            for (int col = 0; col < types.Length; col++)
            {
                Vector3 p = new Vector3(-6.2f + col * 1.13f, 2.4f - row * 1.6f, 0);
                float h = r.Px(p, px * 1.2f);
                char letter = types[col] == "Missile" ? 'M' : types[col] == "Torpedo" ? 'T' : 'o';
                var lines = Ntds.Get(postures[row] + "." + types[col]) ?? Ntds.Get("Allied." + types[col]);
                Color c = Looks.A(cols[row], SymbolLineOpacity);
                Vector3 needle = f == 2 ? new Vector3(Mathf.Cos(col), Mathf.Sin(col * 0.7f), 0) : Vector3.zero;
                Looks.NtdsSymbol(r, p, r.Right, r.Up, h, c, cols[row], lines, letter, f == 1, needle, f == 2 && (col + row) % 3 == 0);
            }
    }

    /// <summary>
    /// Strict fair symbols (user 2026-12-17): frame 1 a sheet - rows Enemy fixed, Enemy estimated (dashed + ring), Unknown fixed, Unknown
    /// estimated; columns Surface, Submarine, Air, Helicopter, Missile, Torpedo. Frame 2 the same at 8 px. Frames 3-4 a sea scene from
    /// the side and from above: estimated tracks at the map spot, ships / subs on the sea, air at a fixed 2,000 ft; fixed tracks where
    /// they really are (sub 300 ft down, jet 12,000 ft) without a ring. No labels (the renderer has no text).
    /// </summary>
    static void StrictSymbols(IView r, int f, float t)
    {
        if (f < 2)
        {
            r.Camera(f, new Vector3(0, 0, -10), Vector3.zero, 40f);
            string[] types = { "Surface", "Submarine", "Air", "Helicopter", "Missile", "Torpedo" };
            string[] postures = { "Enemy", "Enemy", "Unknown", "Unknown" };
            Color[] cols = { CHostile, CHostile, CUnknown, CUnknown };
            float px = f == 1 ? 8f : Icon;
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < types.Length; col++)
                {
                    Vector3 p = new Vector3(-3.9f + col * 1.56f, 2.6f - row * 1.75f, 0);
                    float h = r.Px(p, px * 1.2f);
                    char letter = types[col] == "Missile" ? 'M' : types[col] == "Torpedo" ? 'T' : 'o';
                    bool est = row % 2 == 1;
                    Looks.NtdsSymbol(r, p, r.Right, r.Up, h, Looks.A(cols[row], SymbolLineOpacity), cols[row],
                                     Ntds.Get(postures[row] + "." + types[col]), letter, est, Vector3.zero, false);
                    if (est) Looks.UncertainRing(r, p, r.Right, r.Up, h, Looks.UncertainRingColor);
                }
            return;
        }
        Vector3[] cams = { U(-4200, 1500, -5200), U(0, 15000, -300) };
        r.Camera(f, cams[f - 2], U(0, 300, 0), 45f);
        SeaGrid(r, Vector3.zero, 60f, 6f);
        Vector3 R = r.Right, Up = r.Up;
        float H(Vector3 p) => r.Px(p, Icon * 1.2f);
        void Sym(Vector3 p, string key, char letter, Color c, bool est)
        {
            Looks.NtdsSymbol(r, p, R, Up, H(p), Looks.A(c, SymbolLineOpacity), c, Ntds.Get(key), letter, est, Vector3.zero, false);
            if (est) Looks.UncertainRing(r, p, R, Up, H(p), Looks.UncertainRingColor);
        }
        float airFt = 2000f;
        Vector3 Air(float x, float z) => U(x, airFt * 0.3048f, z);
        Ship(r, U(0, 0, 0), 130f, COwn);
        Sym(U(0, 0, 0), "Allied.Surface", 'o', COwn, false);
        Sym(U(2600, 0, 1800), "Enemy.Surface", 'o', CHostile, true);         // ESM only: map spot, on the sea
        Sym(U(3200, 0, 2300), "Unknown.Surface", 'o', CUnknown, true);       // contact ellipse
        Sym(U(-1800, 0, 2600), "Enemy.Submarine", 'o', CHostile, true);      // passive sonar estimate: on the sea, not at depth
        Sym(U(-2600, -91, 900), "Enemy.Submarine", 'o', CHostile, false);    // fixed (active sonar): real depth 300 ft
        Sym(Air(1500, 3200), "Enemy.Air", 'o', CHostile, true);              // ESM only: fixed 2,000 ft
        Sym(Air(-500, 3600), "Unknown.Helicopter", 'o', CUnknown, true);
        Sym(U(-3000, 3658, 3000), "Enemy.Air", 'o', CHostile, false);        // radar fix: real 12,000 ft
        Sym(U(2000, 15, -1400), "Enemy.Missile", 'M', CHostile, false);      // radar fix, sea skimmer
    }

    /// <summary>
    /// Contacts in a small sea scene: a ship, a submarine with drop line and its sea-bed column, a sonobuoy with its hydrophone line,
    /// a mine, end markers (X) fading, a fair-mode error ellipse round a hostile track, a missile with velocity line. Frames from
    /// four sides.
    /// </summary>
    static void Contacts(IView r, int f, float t)
    {
        Vector3 centre = U(0, 0, 0);
        Vector3[] cams = { U(-2200, 900, -2600), U(2600, 400, -1200), U(0, 4200, -400), U(-900, 60, -1800) };
        r.Camera(f, cams[f], centre, 45f);
        SeaGrid(r, Vector3.zero, 40f, 4f);
        Vector3 R = r.Right, Up = r.Up;
        float H(Vector3 p) => r.Px(p, Icon);
        void Sym(Vector3 p, string key, char letter, Color c, Vector3 vel, bool sel, bool dashed)
            => Looks.NtdsSymbol(r, p, R, Up, H(p), Looks.A(c, SymbolLineOpacity), c, Ntds.Get(key), letter, dashed, vel, sel);
        Vector3 ship = U(0, 0, 0), sub = U(800, -120, 600), bed = U(800, -200, 600), buoy = U(-600, 0, 900), hyd = U(-600, -90, 900);
        Vector3 mine = U(-900, -10, -300), hostile = U(1400, 0, -900), missile = U(400, 60, -700);
        Ship(r, ship, 130f, COwn);
        Sym(ship, "Allied.Surface", 'o', COwn, new Vector3(1, 0, 0), true, false);
        Sym(sub, "Enemy.Submarine", 'o', CHostile, new Vector3(0, 0, 1), false, false);
        Looks.DropLine(r, sub, new Vector3(sub.x, 0, sub.z), R, H(sub), CHostile, 0.45f, 0.15f, 0.3f);
        Looks.DropLine(r, sub, bed, R, H(sub), CHostile, 0.5f, 0.5f, 0.7f);
        Looks.Buoy(r, buoy, R, Up, H(buoy), CBuoy, 1f, true, hyd);
        Looks.Mine(r, mine, R, Up, H(mine), CMine);
        Sym(hostile, "Enemy.Surface", 'o', CHostile, Vector3.zero, false, true);
        Looks.Ellipse(r, hostile, 40f * Mathf.Deg2Rad, 600f / MPU, 250f / MPU, Looks.A(CHostile, 0.6f));
        Vector3 mv = U(-250, -10, 120);
        Sym(missile, "Enemy.Missile", 'M', CHostile, mv, false, false);
        r.Line(missile, missile + mv * 1.5f, Looks.A(CHostile, 1f), Looks.A(CHostile, 0.2f));
        for (int i = 0; i < 3; i++)
        {
            Vector3 p = U(-300 + i * 200, 5, -1200);
            Looks.EndX(r, p, R, Up, H(p), Looks.A(i == 1 ? CSpoofed : CHostile, Mathf.Max(0.2f, 1f - i * 0.4f)));
        }
    }

    /// <summary>Range rings (5 nm spacing-ish, 10 rings) and two radar rings (one dashed) round a ship, the layer grid under it, three bearing fans. Frames: horizon off at two angles, horizon fade on (camera 30 m up), top down.</summary>
    static void Rings(IView r, int f, float t)
    {
        Vector3 rc = Vector3.zero;
        float spacing = 1852f / MPU;
        Vector3[] cams = { U(-12000, 7000, -16000), U(16000, 3000, -6000), U(-3000, 30, -2500), U(0, 30000, -100) };
        r.Camera(f, cams[f], U(0, 0, 0), 45f);
        float horizon = f == 2 ? 3.57f * Mathf.Sqrt(30f) * 1000f / MPU : float.MaxValue;   // Runner.HorizonMeters(h, 0, 3.57) for 30 m
        Looks.RangeRings(r, rc, spacing, 10, CRing, r.CamPos, horizon);
        Looks.SensorRing(r, rc, 12000f / MPU, false, CRadar, r.CamPos, horizon);
        Looks.SensorRing(r, rc, 18000f / MPU, true, CRadar, r.CamPos, horizon);
        Looks.LayerGrid(r, rc, -76f / MPU, 70f / MPU * 20f, CSonar);
        Looks.BearingFan(r, rc, 45f, 8f, 15000f / MPU, CHostile);
        Looks.BearingFan(r, rc, 200f, 20f, 9000f / MPU, CUnknown);
        Looks.BearingFan(r, U(3000, 0, 0), 300f, 3f, 12000f / MPU, CNeutral);
        Ship(r, Vector3.zero, 130f, COwn);
    }

    /// <summary>A ship's wake through 30 bubbles along a gentle turn, ageing; a wake-homing torpedo's swing lines on it (frames 3, 4). Frames: behind, beside, above, low.</summary>
    /// <summary>True to the game for a frigate at 30 kts: a bubble every 309 m, 813 s of them (6.8 nm), as strong as 1160 s of life leave them.</summary>
    static void Way(List<Vector3> pos, List<float> life)
    {
        Vector3 p = Vector3.zero; float yaw = 180f;
        pos.Add(p); life.Add(1f);
        for (int i = 1; i <= 40; i++)
        {
            yaw += i > 6 && i < 17 ? 7f : i > 24 && i < 32 ? -6f : 0f;
            p += new Vector3(Mathf.Cos(yaw * Mathf.Deg2Rad), 0f, Mathf.Sin(yaw * Mathf.Deg2Rad)) * (309f / MPU);
            pos.Add(p); life.Add(1f - i * 20f / 1160f);
        }
    }

    static void WakeReal(IView r, int f, float t)
    {
        var pos = new List<Vector3>(); var life = new List<float>();
        Way(pos, life);
        Vector3[] cams = { U(700, 260, -500), U(1500, 1300, -2600), U(-1500, 9000, -1500), U(-9000, 5200, -9500) };
        Vector3[] looks = { U(-300, 0, 0), U(-1300, 0, 0), U(-4500, 0, -1600), U(-4500, 0, -1600) };
        r.Camera(f, cams[f], looks[f], 45f);
        SeaGrid(r, U(-4500, 0, -1600), 200f, 1852f / MPU / 2f);
        Ship(r, U(65, 0, 0), 130f, COwn);
        Looks.Wake(r, pos, COwn, r.CamPos, Fwd(r), r.Right, r.Up, Wpp(r), 1f, float.MaxValue);
    }

    static void WakeScene(IView r, int f, float t)
    {
        var pos = new List<Vector3>(); var life = new List<float>();
        pos.Add(Vector3.zero); life.Add(1f);
        for (int i = 1; i <= 30; i++)
        {
            float d = i * 40f;
            pos.Add(U(-d, 0, 0.0009f * d * d));
            life.Add(1f - i / 31f);
        }
        Vector3 mid = pos[15];
        Vector3[] cams = { U(-1600, 300, -200), U(-600, 260, -900), U(-600, 2200, -50), U(200, 40, -300) };
        r.Camera(f, cams[f], mid, 45f);
        SeaGrid(r, mid, 20f, 2f);
        Ship(r, Vector3.zero + U(65, 0, 0), 130f, COwn);
        Looks.Wake(r, pos, COwn, r.CamPos, Fwd(r), r.Right, r.Up, Wpp(r), 1f, float.MaxValue);
    }

    /// <summary>
    /// Dashed datalinks (Looks.ScreenDashed: dashes the same size on screen, flowing): a ship to a missile far off, one from the
    /// camera's side to beyond (near-plane cut), density 2, plus a seeker disk with spokes. Frames are four moments, so the flow
    /// shows as the dashes moving.
    /// </summary>
    static void DashedScene(IView r, int f, float t)
    {
        r.Camera(f, U(-1500, 500, -1500), U(2000, 100, 0), 45f);
        SeaGrid(r, U(2000, 0, 0), 60f, 6f);
        Ship(r, Vector3.zero, 130f, COwn);
        Vector3 fwd = Fwd(r);
        float wpp = Wpp(r);
        int w = 480, h = 300;
        Vector3 m1 = U(6000, 400, 1500), m2 = U(3000, 150, -2500);
        Looks.ScreenDashed(r, U(0, 20, 0), m1, CDatalink, 0.8f, r.CamPos, fwd, r.Right, r.Up, 0.05f, w, h, wpp, 1f, 1, t, 12f);
        Looks.ScreenDashed(r, U(0, 20, 0), m2, CDatalink, 0.8f, r.CamPos, fwd, r.Right, r.Up, 0.05f, w, h, wpp, 2f, -1, t, 12f);
        Looks.ScreenDashed(r, U(-1700, 400, -1700), U(4000, 0, 1000), CRadar, 0.6f, r.CamPos, fwd, r.Right, r.Up, 0.05f, w, h, wpp, 1f, 0, t, 12f);
        Vector3 axis = (U(9000, 0, 1500) - m1).normalized;
        Looks.Disk(r, m1, axis, 1500f / MPU, 500f / MPU, CRadar, 0.5f, 4);
        Looks.FlatRing(r, U(2000, 0, 0), 800f / MPU, CSonar, 0.5f);
    }

    /// <summary>Trails (Looks.Trail, defaults TrailSeconds / WeaponTrailSeconds assumed 120 / 30): a ship turning, an aircraft circling, a missile diving; frames = t 10, 40, 80, 120 s.</summary>
    static void TrailsScene(IView r, int f, float t)
    {
        float now = new[] { 10f, 40f, 80f, 120f }[f];
        r.Camera(f, U(-5000, 6000, -9000), U(0, 500, 0), 45f);
        SeaGrid(r, Vector3.zero, 160f, 16f);
        void Run(System.Func<float, Vector3> path, float keep, float step, Color col, bool live)
        {
            var pos = new List<Vector3>(); var time = new List<double>();
            for (float s = Mathf.Max(0f, now - keep); s < now; s += step) { pos.Add(path(s)); time.Add(s); }
            Vector3 cur = path(now);
            Looks.Trail(r, pos, time, cur, now, keep, col, live ? 0.5f : 0.3f);
            float h = r.Px(cur, Icon);
            Looks.NtdsSymbol(r, cur, r.Right, r.Up, h, Looks.A(col, SymbolLineOpacity), col, Ntds.Get("Allied.Surface"), 'o', false, Vector3.zero, false);
        }
        Run(s => U(-3000 + s * 10f, 0, 1500 * Mathf.Sin(s / 40f)), 120f, 1f, COwn, true);
        Run(s => U(2000 + 3000 * Mathf.Cos(s / 15f), 3000, 3000 * Mathf.Sin(s / 15f)), 120f, 1f, CHostile, true);
        Run(s => U(-4000 + s * 300f % 9000f, Mathf.Max(5f, 1500f - s * 12f), -2000), 30f, 0.25f, CHostile, false);
    }

    /// <summary>Blasts (Looks.SphereMesh / BlastEase / BlastAlpha, opacity assumed 0.5): a missile hit, a dud, a shell, a smoke puff; splashes (Looks.Splash). Frames: t 0.1, 0.3, 0.6, 0.9 of a life.</summary>
    static void Blasts(IView view, int f, float t)
    {
        IView r = view;
        float life = new[] { 0.1f, 0.3f, 0.6f, 0.9f }[f];
        r.Camera(f, U(-300, 120, -420), U(0, 20, 0), 45f);
        SeaGrid(r, Vector3.zero, 8f, 0.5f);
        var verts = new List<Vector3>(); var tris = new List<int>();
        Looks.SphereMesh(20, 14, verts, tris);
        void Ball(Vector3 at, float radiusM, Color c, float opacity, bool smoke)
        {
            float rr = radiusM / MPU * (smoke ? Mathf.Min(1f, life * 6f) : Looks.BlastEase(life));
            Color col = Looks.A(c, Looks.BlastAlpha(life, opacity));
            for (int i = 0; i < tris.Count; i += 3) r.Tri(at + verts[tris[i]] * rr, at + verts[tris[i + 1]] * rr, at + verts[tris[i + 2]] * rr, col);
        }
        Ball(U(0, 10, 0), 30f, CExplosion, 0.5f, false);
        Ball(U(120, 30, 60), 8f, CDud, 0.5f, false);
        Ball(U(-100, 40, 40), 5f, CExplosion, 0.5f, false);
        Ball(U(-60, 80, -40), 6f, new Color(0.62f, 0.62f, 0.60f, 1f), 0.35f, true);
        for (int i = 0; i < 3; i++)
        {
            Vector3 c = U(-150 + i * 60, 0, -80 + i * 30);
            float full = (6f + i * 4f) / MPU;
            Looks.Splash(r, c, full * Looks.BlastEase(life) * 1.4f, full, life, CSplash);
        }
    }

    /// <summary>Cavitation stand-in (Looks.CavitationPlume) behind two propellers; a MOSS decoy's symbol; frames = four moments.</summary>
    static void Cavitation(IView r, int f, float t)
    {
        r.Camera(f, U(-90, 25, -60), U(-60, -5, 0), 45f);
        SeaGrid(r, Vector3.zero, 3f, 0.25f);
        Ship(r, Vector3.zero, 130f, COwn);
        Vector3 aft = new Vector3(-1, 0, 0), side = Vector3.Cross(Vector3.up, aft).normalized, lift = Vector3.Cross(aft, side).normalized;
        if (lift.y < 0f) lift = -lift;
        Color bc = Color.Lerp(CAlert, Color.white, 0.45f);
        float pr = 2.5f / MPU;
        Looks.CavitationPlume(r, U(-62, -5, 4), pr, aft, side, lift, 1234, r.Right, r.Up, bc, t);
        Looks.CavitationPlume(r, U(-62, -5, -4), pr, aft, side, lift, 1234 + 7919, r.Right, r.Up, bc, t);
        Vector3 moss = U(-40, -30, 40);
        float h = r.Px(moss, Icon);
        Looks.NtdsSymbol(r, moss, r.Right, r.Up, h, Looks.A(COwn, SymbolLineOpacity), COwn, Ntds.Get("Allied.Torpedo"), 'T', false, Vector3.zero, false);
    }

    /// <summary>Tracers (Looks.Tracer): gun shells and a CIWS stream crossing the view, at four moments.</summary>
    static void Tracers(IView r, int f, float t)
    {
        r.Camera(f, U(-400, 80, -500), U(0, 60, 0), 45f);
        SeaGrid(r, Vector3.zero, 10f, 1f);
        Ship(r, Vector3.zero, 130f, COwn);
        Vector3 R = r.Right;
        for (int i = 0; i < 6; i++)
        {
            float d = (t * 800f + i * 300f) % 1800f;
            Vector3 dir = U(1, 0.25f, 0.4f).normalized, p = U(20, 10, 0) + dir * (d / MPU);
            Vector3 side = Vector3.Cross(dir, (p - r.CamPos)).normalized;
            Looks.Tracer(r, p, dir, side, r.Px(p, 26f), r.Px(p, 4f), Looks.A(CShell, 0.9f), 10);
        }
        for (int i = 0; i < 20; i++)
        {
            float d = (t * 1100f + i * 45f) % 900f;
            Vector3 dir = U(-0.3f, 0.2f, 1f).normalized, p = U(-30, 15, 5) + dir * (d / MPU);
            Vector3 side = Vector3.Cross(dir, (p - r.CamPos)).normalized;
            Looks.Tracer(r, p, dir, side, r.Px(p, 14f), r.Px(p, 2.5f), Looks.A(CCiws, 0.8f), 10);
        }
    }

    /// <summary>Tow wires (the models at their ends are the game's) and Looks.MadMark: a ship with a towed array and a VDS, a helicopter's dipping sonar, a P-3's MAD bird. Frames from four sides.</summary>
    static void Tows(IView r, int f, float t)
    {
        Vector3[] cams = { U(-500, 150, -500), U(300, 100, -500), U(-200, 600, -50), U(-700, -20, 100) };
        r.Camera(f, cams[f], U(-250, -20, 0), 45f);
        SeaGrid(r, U(-250, 0, 0), 12f, 1f);
        Ship(r, Vector3.zero, 130f, COwn);
        Vector3 fwd = Fwd(r);
        void Cable(Vector3 from, Vector3 end, Color col, System.Action<Vector3, Vector3, Vector3, float> mark)
        {
            for (int i = 0; i < 12; i++)
            {
                Vector3 a = Vector3.Lerp(from, end, i / 12f), b = Vector3.Lerp(from, end, (i + 1) / 12f);
                a.y -= Mathf.Sin(i / 12f * Mathf.PI) * 0.1f; b.y -= Mathf.Sin((i + 1) / 12f * Mathf.PI) * 0.1f;
                r.Line(a, b, Looks.A(col, 0.85f), Looks.A(col, 0.85f));
            }
            Vector3 trail = (end - Vector3.Lerp(from, end, 11f / 12f)).normalized;
            Vector3 tt = trail - fwd * Vector3.Dot(trail, fwd);
            if (tt.sqrMagnitude < 1e-8f) tt = r.Right;
            tt.Normalize();
            Vector3 nrm = Vector3.Cross(fwd, tt).normalized;
            mark(end, tt, nrm, Mathf.Max(r.Px(end, Icon), 0.1f));
        }
        Cable(U(-65, 0, 3), U(-500, -60, 40), CSonar, (e, tt, n, h) => { });
        Cable(U(-65, 0, -3), U(-300, -40, -30), CSonar, (e, tt, n, h) => { });
        Cable(U(-150, 60, 200), U(-150, -50, 200), CSonar, (e, tt, n, h) => { });
        Color mad = Hex("FF9F1A");
        Cable(U(-100, 150, -200), U(-160, 140, -200), mad, (e, tt, n, h) => Looks.MadMark(r, e, tt, n, Mathf.Max(r.Px(e, Icon), 0.075f), mad));
    }
}
