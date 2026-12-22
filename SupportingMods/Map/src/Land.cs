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
/// The ground under the 3D map: land and sea bed in Sensor View's own terrain look (SensorViewGround: its colours, shading, shadows and
/// contours, by its Terrain settings). Heights from the game: the mission area's height map (TerrainManager.terrainTextureArray, half a mile
/// a point, the one the game makes its 3D terrain from), else its world-wide coarse heights (terrain/data/lowres.raw, 3 minutes of arc,
/// 7200 x 3600 shorts, north row first). Never the 3D terrain's own chunks: the game loads those round every unit too, so they would give an
/// undetected one away. A square grid round the map's middle, worked out on another thread and kept until the map has moved or zoomed enough.
/// </summary>
internal sealed class Land
{
    private readonly int _fine;                  // cells across, finished
    private const int Quick = 160;               // and for the first look at a new place
    private const float Tile = 330.71396f;       // world units of one of the game's terrain tiles: 24 points of the height map
    private const float Finest = Tile / 192f;    // an eighth of a point: between the points the ground is a smooth curve

    internal readonly SensorViewGround Ground = new SensorViewGround();

    internal Land(int across = 768) => _fine = across;

    private Task<SensorViewGround.Built> _work;
    private GeoPosition _newAnchor, _anchor;
    private Vector3 _newOrigin, _origin;
    private float _newSize, _size, _retryAt;
    private int _newStamp, _stamp;
    private bool _built, _rough, _newRough;

    /// <summary>What was asked for last lies within the ground there is.</summary>
    internal bool Covers { get; private set; }
    internal string Last = "";                   // for tests

    /// <summary>Asks for the ground round a place, reach world units each way at least. Cheap when nothing changed.</summary>
    internal void Want(GeoPosition centre, float reach)
    {
        if (_work != null)
        {
            if (!_work.IsCompleted) { Place(); Covers = _built && Reaches(centre, reach); return; }
            Task<SensorViewGround.Built> done = _work;
            _work = null;
            if (done.Status == TaskStatus.RanToCompletion)
            {
                Ground.Show(done.Result);
                _anchor = _newAnchor; _origin = _newOrigin; _size = _newSize; _stamp = _newStamp; _rough = _newRough;
                _built = true;
            }
            else { Mod.LogOnce("land", done.Exception); _retryAt = Time.unscaledTime + 5f; }
        }
        Place();
        Covers = _built && Reaches(centre, reach);
        if (Time.unscaledTime < _retryAt) return;
        Vector3 at = Game.ToWorld(centre);
        SensorViewGround.Look look = SensorViewGround.CurrentLook().Fine();
        if (_built && !_rough && look.Stamp == _stamp && Covers && (reach > _size * 0.27f || _size <= _fine * Finest * 1.01f)) return;
        // a place there is no ground of yet: a rough one at once, the real one after it
        _newRough = !Covers && _fine > Quick * 2;
        int across = _newRough ? Quick : _fine;
        _newSize = Mathf.Max(reach * 2f * 1.3f, _fine * Finest);
        _newAnchor = centre;
        _newOrigin = at;
        _newStamp = look.Stamp;
        TerrainManager tm = Singleton<TerrainManager>.InstanceExists() ? Singleton<TerrainManager>.Instance : null;
        var from = new Source
        {
            Terrain = tm, Lcc = Globals.LCCTerrain.Enabled.Data, Pad = tm != null ? tm.lccRasterPad : 0, Points = Globals.LCCTerrain.TexSize.Data, CentreTile = Globals._currentCenterTile,
            CoarsePath = CoarsePath(), Latitude = centre._latitude,
        };
        float size = _newSize;
        Vector3 corner = at - new Vector3(size * 0.5f, 0f, size * 0.5f);
        _work = System.Threading.Tasks.Task.Factory.StartNew(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            float cell = size / across;
            float[] h = from.Heights(corner, cell, across);
            long read = clock.ElapsedMilliseconds;
            SensorViewGround.Built b = SensorViewGround.Build(look, h, across, cell, corner);
            Last = $"{size / Game.UnitsPerNm:0} nm, cell {cell / Game.UnitsPerNm:0.00} nm, heights {read} ms, build {clock.ElapsedMilliseconds - read} ms, off the height map {from.Outside}";
            return b;
        }, System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);   // (a thread of its own: the game's terrain loader fills the shared ones)
    }

    private bool Reaches(GeoPosition centre, float reach)
    {
        Vector3 off = Game.ToWorld(centre) - Game.ToWorld(_anchor);
        return reach + Mathf.Max(Mathf.Abs(off.x), Mathf.Abs(off.z)) < _size * 0.5f;
    }

    /// <summary>The game shifts its world now and then: the ground goes with it.</summary>
    private void Place() { if (_built) Ground.Offset = Game.ToWorld(_anchor) - _origin; }

    internal void Forget()
    {
        _built = Covers = false;
        _work = null;   // (one that still runs ends on its own, nobody takes it)
        _retryAt = 0f;
        Ground.Clear();
    }

    private static string _path;

    private static string CoarsePath()
    {
        if (_path != null) return _path;
        try { _path = Singleton<FileManager>.Instance.GetTerrainFile("lowres.raw"); }
        catch (Exception e) { Mod.LogOnce("coarse-path", e); }
        if (string.IsNullOrEmpty(_path) || !File.Exists(_path)) _path = Path.Combine(Application.streamingAssetsPath, "original/terrain/data/lowres.raw");
        return _path;
    }

    /// <summary>Where the heights come from, fixed at the moment they were asked for; read on another thread.</summary>
    private sealed class Source
    {
        internal TerrainManager Terrain;
        internal bool Lcc;
        internal int Pad, Points, Outside;
        internal Vector2 CentreTile;
        internal string CoarsePath;
        internal double Latitude;

        private const float NoHeight = float.NegativeInfinity;
        // (the game's own lock on its height map: held while it is copied, so the game cannot free it meanwhile)
        private static readonly System.Reflection.FieldInfo _lock = HarmonyLib.AccessTools.Field(typeof(TerrainManager), "LCCDataLock");

        // the part of the height map under the grid
        private half[] _map;
        private int _x0, _y0, _w, _h;

        internal float[] Heights(Vector3 corner, float cell, int Across)
        {
            int n = Across + 1;
            var h = new float[n * n];
            // a world place on the height map: tiles from the world's centre tile, z runs north and the rows south (Utils.longLatToLocalLCC)
            double perUnit = 24.0 / Tile;
            double mx = ((double)corner.x / Tile + Mathf.FloorToInt(CentreTile.x) + 0.5) * 24.0 + Pad, my = (-(double)corner.z / Tile + Mathf.FloorToInt(CentreTile.y) + 0.5) * 24.0 + Pad;
            double step = cell * perUnit;
            bool map = Lcc && Terrain != null && _lock != null && Read(mx, my - Across * step, Across * step);
            int k = Mathf.Max(1, Mathf.CeilToInt((float)step));   // wide cells: the mean of what they cover, not one point of it
            int outside = 0;
            Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = Mathf.Clamp(System.Environment.ProcessorCount / 2, 1, 6) }, z =>
            {
                int off = 0;
                for (int x = 0; x < n; x++)
                {
                    float v = NoHeight;
                    if (map)
                    {
                        double px = mx + x * step, py = my - z * step;
                        if (k == 1) v = Curve(px, py);
                        else
                        {
                            float sum = 0f;
                            int count = 0;
                            for (int j = 0; j < k; j++)
                                for (int i = 0; i < k; i++)
                                {
                                    float s = At(px + ((i + 0.5) / k - 0.5) * step, py + ((j + 0.5) / k - 0.5) * step);
                                    if (s != NoHeight) { sum += s; count++; }
                                }
                            if (count > 0) v = sum / count;
                        }
                    }
                    if (v == NoHeight)
                    {
                        off++;
                        if (_coarse == null) lock (this) if (_coarse == null) LoadCoarse(Across * cell);
                        v = Coarse(Utils.worldPositionFromUnityToLongLat(new Vector3(corner.x + x * cell, 0f, corner.z + z * cell), CentreTile));
                    }
                    h[z * n + x] = v;
                }
                System.Threading.Interlocked.Add(ref outside, off);
            });
            Outside = outside;
            return h;
        }

        /// <summary>Copies what the grid needs of the height map; false: there is none, or none here.</summary>
        private bool Read(double left, double top, double size)
        {
            lock (_lock.GetValue(Terrain))
            {
                if (!Terrain.LCCBuildingDone || !Terrain.terrainTextureArray.IsCreated) return false;
                int num = Points + 2 * Pad;
                if ((long)num * num > Terrain.terrainTextureArray.Length) return false;
                _x0 = Math.Max(0, (int)Math.Floor(left) - 2); _y0 = Math.Max(0, (int)Math.Floor(top) - 2);
                int x1 = Math.Min(num, (int)Math.Ceiling(left + size) + 3), y1 = Math.Min(num, (int)Math.Ceiling(top + size) + 3);
                _w = x1 - _x0; _h = y1 - _y0;
                if (_w < 2 || _h < 2) return false;
                _map = new half[_w * _h];
                for (int y = 0; y < _h; y++) NativeArray<half>.Copy(Terrain.terrainTextureArray, (_y0 + y) * num + _x0, _map, y * _w, _w);
                return true;
            }
        }

        /// <summary>The height map between its points (world height).</summary>
        private float At(double px, double py)
        {
            double fx = px - _x0, fy = py - _y0;
            int x = (int)Math.Floor(fx), y = (int)Math.Floor(fy);
            if (x < 0 || y < 0 || x + 1 >= _w || y + 1 >= _h) return NoHeight;
            float tx = (float)(fx - x), ty = (float)(fy - y);
            int i = y * _w + x;
            float a = Scaled(_map[i]), b = Scaled(_map[i + 1]), c = Scaled(_map[i + _w]), d = Scaled(_map[i + _w + 1]);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        private static float Scaled(half v) => TerrainUtils.ScaleDEMHeight((float)v / Game.MetresPerUnit);

        /// <summary>
        /// The same as a smooth curve through the neighbourhood (cubic B-spline over 4 x 4 points): close up there are no facets. It rounds the
        /// ground off by about as much as the game does near the coast (TerrainLoader.loadHeightMap), so the coast is the same line.
        /// </summary>
        private float Curve(double px, double py)
        {
            double fx = px - _x0, fy = py - _y0;
            int x = (int)Math.Floor(fx), y = (int)Math.Floor(fy);
            if (x < 1 || y < 1 || x + 2 >= _w || y + 2 >= _h) return At(px, py);
            float tx = (float)(fx - x), ty = (float)(fy - y), sum = 0f;
            for (int j = 0; j < 4; j++)
            {
                float row = 0f;
                int i = (y - 1 + j) * _w + x - 1;
                for (int k = 0; k < 4; k++) row += Scaled(_map[i + k]) * Spline(k, tx);
                sum += row * Spline(j, ty);
            }
            return sum;
        }

        private static float Spline(int k, float t)
        {
            float u = 1f - t;
            switch (k)
            {
                case 0: return u * u * u / 6f;
                case 1: return (3f * t * t * t - 6f * t * t + 4f) / 6f;
                case 2: return (3f * u * u * u - 6f * u * u + 4f) / 6f;
                default: return t * t * t / 6f;
            }
        }

        // ---- the coarse heights of the whole world ----

        private const int CW = 7200, CH = 3600;
        private short[] _coarse;
        private int _row0, _rows;

        /// <summary>The rows the grid can touch.</summary>
        private void LoadCoarse(float size)
        {
            double degrees = size * 0.75f / Game.UnitsPerNm / 60f + 0.2f;
            int r0 = Mathf.Clamp((int)((90.0 - Latitude - degrees) * 20.0), 0, CH - 1), r1 = Mathf.Clamp((int)((90.0 - Latitude + degrees) * 20.0) + 1, 0, CH - 1);
            int rows = r1 - r0 + 1;
            var bytes = new byte[rows * CW * 2];
            using (FileStream f = File.OpenRead(CoarsePath))
            {
                f.Seek((long)r0 * CW * 2, SeekOrigin.Begin);
                int got = 0, n;
                while (got < bytes.Length && (n = f.Read(bytes, got, bytes.Length - got)) > 0) got += n;
            }
            var data = new short[rows * CW];
            Buffer.BlockCopy(bytes, 0, data, 0, bytes.Length);
            _row0 = r0;
            _rows = rows;
            _coarse = data;
        }

        private float Coarse(GeoPosition g)
        {
            if (_coarse == null || double.IsNaN(g._latitude) || double.IsNaN(g._longitude)) return NoHeight;
            double y = (90.0 - g._latitude) * 20.0 - _row0, x = (g._longitude + 180.0) * 20.0;
            int y0 = Mathf.Clamp((int)Math.Floor(y), 0, _rows - 1), y1 = Mathf.Min(y0 + 1, _rows - 1);
            int xf = (int)Math.Floor(x), x0 = ((xf % CW) + CW) % CW, x1 = (x0 + 1) % CW;
            float fx = (float)(x - xf), fy = Mathf.Clamp01((float)(y - y0));
            float top = Mathf.Lerp(_coarse[y0 * CW + x0], _coarse[y0 * CW + x1], fx), bottom = Mathf.Lerp(_coarse[y1 * CW + x0], _coarse[y1 * CW + x1], fx);
            return TerrainUtils.ScaleDEMHeight(Mathf.Lerp(top, bottom, fy) / Game.MetresPerUnit);
        }
    }

    /// <summary>For tests: the ground's height at places against the game's own answer.</summary>
    internal static string Check(GeoPosition centre, float span)
    {
        TerrainManager tm = Singleton<TerrainManager>.Instance;
        var s = new Source
        {
            Terrain = tm, Lcc = Globals.LCCTerrain.Enabled.Data, Pad = tm.lccRasterPad, Points = Globals.LCCTerrain.TexSize.Data, CentreTile = Globals._currentCenterTile,
            CoarsePath = CoarsePath(), Latitude = centre._latitude,
        };
        const int Across = 512;
        float cell = span / Across;
        Vector3 corner = Game.ToWorld(centre) - new Vector3(span * 0.5f, 0f, span * 0.5f);
        float[] h = s.Heights(corner, cell, Across);
        string r = "";
        float worst = 0f, sum = 0f;
        int count = 0, wrongSide = 0;
        for (int z = 8; z < Across; z += 24)
            for (int x = 8; x < Across; x += 24)
            {
                if (!TerrainUtils.TryGetLCCHeightAt(Game.ToGeo(corner + new Vector3(x * cell, 0f, z * cell)), out float g)) continue;
                float mine = h[z * (Across + 1) + x], d = Mathf.Abs(mine - g) * Game.MetresPerUnit;
                worst = Mathf.Max(worst, d); sum += d; count++;
                if (mine > 0f != g > 0f) wrongSide++;
                if (count <= 6) r += $" {mine * Game.MetresPerUnit:0}/{g * Game.MetresPerUnit:0}";
            }
        return $"{count} places, mean difference {sum / Mathf.Max(1, count):0.0} m, worst {worst:0} m, land / sea different {wrongSide}; first (ours / game):{r}";
    }
}
