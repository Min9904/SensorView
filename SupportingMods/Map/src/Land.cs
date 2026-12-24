using System;
using System.IO;
using System.Threading.Tasks;
using SeaPower;
using SensorView;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// The ground under a map: land and sea bed in Sensor View's own terrain look (SensorViewGround: its colours, shading and shadows, by its Terrain settings), painted as a picture with
/// about as many points as it takes pixels on the screen (to-do 152, 2026-12-23: it was one colour a corner of a grid 3 to 8 pixels wide, over a curve that rounded every coast
/// off). Heights from the game: the mission area's height map (TerrainManager.terrainTextureArray, half a mile a point, the one the game makes its 3D terrain
/// from), else its world-wide coarse heights (terrain/data/lowres.raw, 3 minutes of arc, 7200 x 3600 shorts, north row first). Never the 3D terrain's own chunks: the game
/// loads those round every unit too, so they would give an undetected one away. Worked out on another thread, a third larger than the map shows, and kept until the map has moved
/// off it or zoomed in enough for a sharper one.
/// </summary>
internal sealed class Land
{
    private const float Tile = Game.TileUnits;   // one of the game's terrain tiles: 24 points of the height map
    private const float Point = Tile / 24f;
    private const int Most = 4800000;            // points of a picture, at most
    private const float Margin = 1.3f;

    internal readonly SensorViewGround Ground = new SensorViewGround();

    private Task<SensorViewGround.Built> _work;
    private GeoPosition _newAnchor, _anchor;
    private Vector3 _newOrigin, _origin;
    private Vector2 _newHalf, _half;             // half of the area there is, along the world's axes
    private float _newTexel, _texel, _retryAt, _askedAt;
    private (int, float, (bool, ContourArea, float), GroundLook, Cover, int, (string, float, float, float, float)) _newLook, _look;
    private bool _built;

    /// <summary>What was asked for last lies within the ground there is.</summary>
    internal bool Covers { get; private set; }
    internal string Last = "";                   // for tests
    /// <summary>The heights the ground there is was painted from (null: none), for what is drawn on it (HighGround). Nobody writes to them any more.</summary>
    internal SensorViewGround.Source Source { get; private set; }
    /// <summary>The ground there is, as an area of the world its heights were read in (x, z): they reach further.</summary>
    internal Rect Area => new Rect(_origin.x - _half.x, _origin.z - _half.y, 2f * _half.x, 2f * _half.y);
    private SensorViewGround.Source[] _read;     // (the running work puts its own here)

    /// <summary>Asks for the ground round a place: reach = half of what the map shows along the world's axes, texel = world units a pixel of the map takes. Cheap when nothing changed.</summary>
    internal void Want(GeoPosition centre, Vector2 reach, float texel, bool wide = false)
    {
        if (_work != null)
        {
            if (!_work.IsCompleted) { Place(); Covers = _built && Reaches(centre, reach); return; }
            Task<SensorViewGround.Built> done = _work;
            _work = null;
            if (done.Status == TaskStatus.RanToCompletion)
            {
                Ground.Show(done.Result);
                _anchor = _newAnchor; _origin = _newOrigin; _half = _newHalf; _texel = _newTexel; _look = _newLook;
                _built = true;
                Source = _read[0];
            }
            else { Mod.LogOnce("land", done.Exception); _retryAt = Time.unscaledTime + 5f; }
        }
        Place();
        Covers = _built && Reaches(centre, reach);
        if (Time.unscaledTime < _retryAt) return;
        SensorViewGround.Look user = SensorViewGround.CurrentLook();
        Cover cover = Rows.GroundNow == GroundLook.Game ? Cover.Now() : null;
        int detail = cover == null || wide ? 1 : Rows.World.Value ? (Covers ? 64 : 8) : Mathf.Clamp(Mathf.RoundToInt(Rows.Detail.Value), 1, 8);   // (the normal world view: as fine as the picture; quickly and rougher first where there is none yet)
        var look = (user.Stamp, Rows.LandNow, (Rows.ContoursNow, Rows.Area.Value, Rows.Spacing.Value), Rows.GroundNow, cover, detail, Rows.GroundNow == GroundLook.Topographic ? TopoFile.Now() : default);
        bool sharper = texel < _texel * 0.72f;
        if (_built && look == _look && Covers && !sharper) return;
        // (while the wheel still turns, or a slider moves: not every step of it)
        if (_built && Covers && Time.unscaledTime - _askedAt < 0.35f) return;
        _askedAt = Time.unscaledTime;

        Vector2 half = reach * (wide ? 1f : Margin);
        float t = Mathf.Max(texel, Mathf.Sqrt(4f * half.x * half.y / Most), Mathf.Max(half.x, half.y) * 2f / 4096f);
        int w = Mathf.Clamp(Mathf.CeilToInt(2f * half.x / t), 64, 4096), h = Mathf.Clamp(Mathf.CeilToInt(2f * half.y / t), 64, 4096);
        half = new Vector2(w, h) * (t * 0.5f);
        Vector3 at = Game.ToWorld(centre);
        _newHalf = half;
        _newTexel = texel;
        _newAnchor = centre;
        _newOrigin = at;
        _newLook = look;
        SensorViewGround.Look how = user.For(Mathf.Abs(Rows.LandNow) / 100f, Rows.ContoursNow, Rows.ContoursNow && Rows.Area.Value == ContourArea.LandAndSea).ContoursEvery(Rows.Spacing.Value * 0.3048f);
        if (Rows.LandNow < 0f) how = how.Softer(Cover.WorldRelief, false);
        float level = Mathf.Abs(Rows.LandNow) / 100f;
        var (topo, relief, strength, every, safety) = look.Item7;
        if (topo != null) how = how.Topographic(topo, relief, strength, every, safety, level < 0.55f ? Mathf.Lerp(0.5f, 1f, (level - 0.2f) / 0.35f) : Mathf.Lerp(1f, 1.35f, (level - 0.55f) / 0.45f));
        Heights from = Heights.Now();
        from.WantCover = cover != null;
        float bright = Rows.LandNow / 100f;
        long points = Rows.World.Value ? 3000000 : Most;
        var corner = new Vector2(at.x - half.x, at.z - half.y);
        var read0 = _read = new SensorViewGround.Source[1];
        _work = System.Threading.Tasks.Task.Factory.StartNew(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            SensorViewGround.Source source = from.Read(corner, half * 2f, t);
            if (cover != null)
            {
                // (no finer than the picture's own points, nor more of them than it could show)
                int finer = from.Each > 1 ? 1 : Mathf.Clamp(Mathf.CeilToInt(source.Step / t), 1, detail);
                while (finer > 1 && (long)source.Width * source.Height * finer * finer > points) finer--;
                source.Finer = finer;
                source.Colours = cover.Paint(source, from.Bare, from.Town, bright, from.Left, from.Bottom);
            }
            read0[0] = source;
            long read = clock.ElapsedMilliseconds;
            SensorViewGround.Built b = SensorViewGround.Paint(how, source, corner, half * 2f, w, h, wide ? 256 : 320);
            Last = $"{half.x * 2f / Game.UnitsPerNm:0.0} x {half.y * 2f / Game.UnitsPerNm:0.0} nm, {w} x {h} texels of {t * Game.MetresPerUnit:0} m, heights {read} ms ({source.Width} x {source.Height}, colours {source.Finer} x finer, off the height map {from.Outside}), painted {clock.ElapsedMilliseconds - read} ms";
            return b;
        }, System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);   // (a thread of its own: the game's terrain loader fills the shared ones)
    }

    /// <summary>How much of a stretch as wide as this it could cover (one side).</summary>
    internal float Share(Vector2 reach) => _built ? Mathf.Min(_half.x / Mathf.Max(1f, reach.x), _half.y / Mathf.Max(1f, reach.y)) : 0f;

    private bool Reaches(GeoPosition centre, Vector2 reach)
    {
        Vector3 off = Game.ToWorld(centre) - Game.ToWorld(_anchor);
        return Mathf.Abs(off.x) + reach.x <= _half.x * 1.001f && Mathf.Abs(off.z) + reach.y <= _half.y * 1.001f;
    }

    /// <summary>The game shifts its world now and then: the ground goes with it.</summary>
    private void Place() { if (_built) Ground.Offset = Game.ToWorld(_anchor) - _origin; }

    internal void Forget()
    {
        if (!_built && _work == null) return;
        _built = Covers = false;
        _work = null;   // (one that still runs ends on its own, nobody takes it)
        _retryAt = 0f;
        Source = null;
        Ground.Clear();
    }

    /// <summary>Where the heights come from, fixed at the moment they were asked for; read on another thread.</summary>
    private sealed class Heights
    {
        private TerrainManager _terrain;
        private bool _lcc;
        private int _pad, _points;
        private Vector2 _centreTile;
        private string _coarsePath;
        internal int Outside, Each, Left, Bottom;   // points of the height map in one of the picture's; the first one's number on it, counted east and north

        // (the game's own lock on its height map: held while it is copied, so the game cannot free it meanwhile)
        private static readonly System.Reflection.FieldInfo _lock = HarmonyLib.AccessTools.Field(typeof(TerrainManager), "LCCDataLock");

        internal static Heights Now()
        {
            TerrainManager tm = Singleton<TerrainManager>.InstanceExists() ? Singleton<TerrainManager>.Instance : null;
            return new Heights
            {
                _terrain = tm, _lcc = Globals.LCCTerrain.Enabled.Data, _pad = tm != null ? tm.lccRasterPad : 0, _points = Globals.LCCTerrain.TexSize.Data, _centreTile = Globals._currentCenterTile,
                _coarsePath = CoarsePath(),
            };
        }

        private static string _path;

        private static string CoarsePath()
        {
            if (_path != null) return _path;
            try { _path = Singleton<FileManager>.Instance.GetTerrainFile("lowres.raw"); }
            catch (Exception e) { Mod.LogOnce("coarse-path", e); }
            if (string.IsNullOrEmpty(_path) || !File.Exists(_path)) _path = System.IO.Path.Combine(Application.streamingAssetsPath, "original/terrain/data/lowres.raw");
            return _path;
        }

        /// <summary>
        /// The points under an area (world x and z) with a few round it, rows from south to north. Where the picture's points lie further apart than the height map's: the mean of
        /// several. What the height map does not have comes from the coarse heights.
        /// </summary>
        internal SensorViewGround.Source Read(Vector2 corner, Vector2 size, float texel)
        {
            // a world place on the height map: tiles from the world's centre tile, z runs north and the rows south (Utils.longLatToLocalLCC)
            double ox = (Mathf.FloorToInt(_centreTile.x) + 0.5) * 24.0 + _pad, oy = (Mathf.FloorToInt(_centreTile.y) + 0.5) * 24.0 + _pad;
            int k = Mathf.Max(1, Mathf.FloorToInt(texel / Point + 0.25f));
            int i0 = (int)Math.Floor(corner.x / (double)Point + ox) - 3 * k, i1 = (int)Math.Ceiling((corner.x + size.x) / (double)Point + ox) + 3 * k;
            int j0 = (int)Math.Floor(-(corner.y + size.y) / (double)Point + oy) - 3 * k, j1 = (int)Math.Ceiling(-corner.y / (double)Point + oy) + 3 * k;
            int w = (i1 - i0) / k + 1, h = (j1 - j0) / k + 1;
            var to = new float[w * h];
            Each = k; Left = i0; Bottom = -(j0 + (h - 1) * k);
            // (the middle of a block of k points; row r counts from the south)
            float mean = (k - 1) * 0.5f;
            var source = new SensorViewGround.Source
            {
                Heights = to, Width = w, Height = h, Step = Point * k,
                First = new Vector2((float)((i0 + mean - ox) * Point), (float)(-(j0 + (h - 1) * k + mean - oy) * Point)),
            };
            bool map = _lcc && _terrain != null && _lock != null && Copy(to, i0, j0, w, h, k);
            if (!map) for (int i = 0; i < to.Length; i++) to[i] = float.NegativeInfinity;
            Fill(source, map);
            return source;
        }

        /// <summary>Copies what is needed of the height map (in metres, points beside it: NegativeInfinity); false: there is none.</summary>
        private bool Copy(float[] to, int i0, int j0, int w, int h, int k)
        {
            half[] part;
            Color32[] bare = null, town = null;
            int x0, y0, pw, ph;
            lock (_lock.GetValue(_terrain))
            {
                if (!_terrain.LCCBuildingDone || !_terrain.terrainTextureArray.IsCreated) return false;
                int num = _points + 2 * _pad;
                if ((long)num * num > _terrain.terrainTextureArray.Length) return false;
                x0 = Math.Max(0, i0); y0 = Math.Max(0, j0);
                int x1 = Math.Min(num, i0 + w * k), y1 = Math.Min(num, j0 + h * k);
                pw = x1 - x0; ph = y1 - y0;
                if (pw < 2 || ph < 2) return false;
                part = new half[pw * ph];
                for (int y = 0; y < ph; y++) NativeArray<half>.Copy(_terrain.terrainTextureArray, (y0 + y) * num + x0, part, y * pw, pw);
                if (WantCover)
                {
                    bare = Part(_terrain.splatMapArray, num, x0, y0, pw, ph);
                    town = Part(_terrain.splat2MapArray, num, x0, y0, pw, ph);
                }
            }
            if (bare != null && town != null) { Bare = Spread(bare, i0, j0, w, h, k, x0, y0, pw, ph); Town = Spread(town, i0, j0, w, h, k, x0, y0, pw, ph); }
            Parallel.For(0, h, new ParallelOptions { MaxDegreeOfParallelism = Threads }, r =>
            {
                int top = j0 + (h - 1 - r) * k - y0, o = r * w;
                for (int x = 0; x < w; x++)
                {
                    int left = i0 + x * k - x0;
                    if (left < 0 || top < 0 || left + k > pw || top + k > ph) { to[o + x] = float.NegativeInfinity; continue; }
                    float sum = 0f;
                    for (int j = 0; j < k; j++) for (int i = 0; i < k; i++) sum += TerrainUtils.ScaleDEMHeight((float)part[(top + j) * pw + left + i] / Game.MetresPerUnit);
                    to[o + x] = k == 1 ? sum : sum / (k * k);
                }
            });
            return true;
        }

        /// <summary>Also read what the ground is covered with (Cover.cs), on the points of the heights: null where the game has no such maps.</summary>
        internal bool WantCover;
        internal Color32[] Bare, Town;

        private static Color32[] Part(NativeArray<Color32> map, int num, int x0, int y0, int pw, int ph)
        {
            if (!map.IsCreated || map.Length < (long)num * num) return null;
            var part = new Color32[pw * ph];
            for (int y = 0; y < ph; y++) NativeArray<Color32>.Copy(map, (y0 + y) * num + x0, part, y * pw, pw);
            return part;
        }

        /// <summary>The mean of k x k points each; beside the map: nothing grows (0).</summary>
        private static Color32[] Spread(Color32[] part, int i0, int j0, int w, int h, int k, int x0, int y0, int pw, int ph)
        {
            var to = new Color32[w * h];
            Parallel.For(0, h, new ParallelOptions { MaxDegreeOfParallelism = Threads }, r =>
            {
                int top = j0 + (h - 1 - r) * k - y0, o = r * w;
                for (int x = 0; x < w; x++)
                {
                    int left = i0 + x * k - x0, cr = 0, cg = 0, cb = 0, ca = 0;
                    if (left < 0 || top < 0 || left + k > pw || top + k > ph) continue;
                    for (int j = 0; j < k; j++)
                        for (int i = 0; i < k; i++) { Color32 c = part[(top + j) * pw + left + i]; cr += c.r; cg += c.g; cb += c.b; ca += c.a; }
                    int n = k * k;
                    to[o + x] = new Color32((byte)(cr / n), (byte)(cg / n), (byte)(cb / n), (byte)(ca / n));
                }
            });
            return to;
        }

        private static int Threads => Mathf.Clamp(System.Environment.ProcessorCount / 2, 1, 6);

        /// <summary>The points still missing from the coarse heights. Where each lies on the globe is worked out for one in 16 and put between them: the projection back is the slow part.</summary>
        private void Fill(SensorViewGround.Source s, bool some)
        {
            int w = s.Width, h = s.Height, missing = 0;
            float[] to = s.Heights;
            for (int i = 0; i < to.Length; i++) if (float.IsNegativeInfinity(to[i])) missing++;
            Outside = missing;
            if (missing == 0) return;
            const int apart = 16;
            int lw = (w - 1) / apart + 2, lh = (h - 1) / apart + 2;
            var lat = new double[lw * lh];
            var lon = new double[lw * lh];
            Parallel.For(0, lh, new ParallelOptions { MaxDegreeOfParallelism = Threads }, y =>
            {
                for (int x = 0; x < lw; x++)
                {
                    GeoPosition g = Utils.worldPositionFromUnityToLongLat(new Vector3(s.First.x + x * apart * s.Step, 0f, s.First.y + y * apart * s.Step), _centreTile);
                    lat[y * lw + x] = g._latitude; lon[y * lw + x] = g._longitude;
                }
            });
            // (one run of longitudes, not a jump from 180 to -180)
            double first = lon[0], north = -90.0, south = 90.0;
            for (int i = 0; i < lon.Length; i++)
            {
                if (lon[i] - first > 180.0) lon[i] -= 360.0; else if (lon[i] - first < -180.0) lon[i] += 360.0;
                if (lat[i] > north) north = lat[i];
                if (lat[i] < south) south = lat[i];
            }
            LoadCoarse(south, north);
            Parallel.For(0, h, new ParallelOptions { MaxDegreeOfParallelism = Threads }, y =>
            {
                int ly = y / apart, o = y * w;
                double fy = (y - ly * apart) / (double)apart;
                for (int x = 0; x < w; x++)
                {
                    if (!float.IsNegativeInfinity(to[o + x])) continue;
                    int lx = x / apart, a = ly * lw + lx, b = a + lw;
                    double fx = (x - lx * apart) / (double)apart;
                    double la = (lat[a] + (lat[a + 1] - lat[a]) * fx) * (1.0 - fy) + (lat[b] + (lat[b + 1] - lat[b]) * fx) * fy, lo = (lon[a] + (lon[a + 1] - lon[a]) * fx) * (1.0 - fy) + (lon[b] + (lon[b + 1] - lon[b]) * fx) * fy;
                    to[o + x] = Coarse(la, lo);
                }
            });
        }

        // ---- the coarse heights of the whole world ----

        private const int CW = 7200, CH = 3600;
        private short[] _coarse;
        private int _row0, _rows;

        /// <summary>The rows between two latitudes.</summary>
        private void LoadCoarse(double south, double north)
        {
            int r0 = Mathf.Clamp((int)((90.0 - north) * 20.0) - 2, 0, CH - 1), r1 = Mathf.Clamp((int)((90.0 - south) * 20.0) + 3, 0, CH - 1);
            int rows = r1 - r0 + 1;
            var bytes = new byte[rows * CW * 2];
            using (FileStream f = File.OpenRead(_coarsePath))
            {
                f.Seek((long)r0 * CW * 2, SeekOrigin.Begin);
                int got = 0, n;
                while (got < bytes.Length && (n = f.Read(bytes, got, bytes.Length - got)) > 0) got += n;
            }
            _coarse = new short[rows * CW];
            Buffer.BlockCopy(bytes, 0, _coarse, 0, bytes.Length);
            _row0 = r0;
            _rows = rows;
        }

        private float Coarse(double latitude, double longitude)
        {
            if (double.IsNaN(latitude) || double.IsNaN(longitude)) return float.NegativeInfinity;
            double y = (90.0 - latitude) * 20.0 - _row0, x = (longitude + 180.0) * 20.0;
            int y0 = Mathf.Clamp((int)Math.Floor(y), 0, _rows - 1), y1 = Mathf.Min(y0 + 1, _rows - 1);
            int xf = (int)Math.Floor(x), x0 = ((xf % CW) + CW) % CW, x1 = (x0 + 1) % CW;
            float fx = (float)(x - xf), fy = Mathf.Clamp01((float)(y - y0));
            float top = Mathf.Lerp(_coarse[y0 * CW + x0], _coarse[y0 * CW + x1], fx), bottom = Mathf.Lerp(_coarse[y1 * CW + x0], _coarse[y1 * CW + x1], fx);
            return TerrainUtils.ScaleDEMHeight(Mathf.Lerp(top, bottom, fy) / Game.MetresPerUnit);
        }
    }

    /// <summary>For tests: heights (metres) and ground cover of an area as files, to try colours without the game (tools/MapGround).</summary>
    internal static string Dump(GeoPosition centre, float span, string file)
    {
        Vector3 at = Game.ToWorld(centre);
        var from = Heights.Now();
        from.WantCover = true;
        SensorViewGround.Source s = from.Read(new Vector2(at.x - span * 0.5f, at.z - span * 0.5f), new Vector2(span, span), 0.01f);
        using var f = new BinaryWriter(File.Create(file + ".bin"));
        f.Write(s.Width); f.Write(s.Height); f.Write(s.Step * Game.MetresPerUnit);
        foreach (float h in s.Heights) f.Write(h * Game.MetresPerUnit);
        foreach (Color32[] map in new[] { from.Bare, from.Town })
            foreach (Color32 c in map ?? new Color32[s.Heights.Length]) { f.Write(c.r); f.Write(c.g); f.Write(c.b); f.Write(c.a); }
        return $"{s.Width} x {s.Height}, cover {(from.Bare != null ? "yes" : "no")}";
    }

    /// <summary>For tests: the heights the ground is painted from against the game's own answer.</summary>
    internal static string Check(GeoPosition centre, float span)
    {
        Vector3 at = Game.ToWorld(centre);
        var from = Heights.Now();
        SensorViewGround.Source s = from.Read(new Vector2(at.x - span * 0.5f, at.z - span * 0.5f), new Vector2(span, span), 0.01f);
        string r = "";
        float worst = 0f, sum = 0f;
        int count = 0, wrongSide = 0;
        for (int z = 4; z < s.Height - 4; z += Mathf.Max(1, s.Height / 24))
            for (int x = 4; x < s.Width - 4; x += Mathf.Max(1, s.Width / 24))
            {
                if (!TerrainUtils.TryGetLCCHeightAt(Game.ToGeo(new Vector3(s.First.x + x * s.Step, 0f, s.First.y + z * s.Step)), out float g)) continue;
                float mine = s.Heights[z * s.Width + x], d = Mathf.Abs(mine - g) * Game.MetresPerUnit;
                worst = Mathf.Max(worst, d); sum += d; count++;
                if (mine > 0f != g > 0f) wrongSide++;
                if (count <= 6) r += $" {mine * Game.MetresPerUnit:0}/{g * Game.MetresPerUnit:0}";
            }
        return $"{count} places, mean difference {sum / Mathf.Max(1, count):0.0} m, worst {worst:0} m, land / sea different {wrongSide}, off the height map {from.Outside}; first (ours / game):{r}";
    }
}
