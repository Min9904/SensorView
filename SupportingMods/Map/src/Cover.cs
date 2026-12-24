using System;
using System.Collections.Generic;
using SeaPower;
using Seapower;
using UnityEngine;

namespace SensorViewMap;

/// <summary>
/// What the ground looks like in the game, for the map's terrain "As in the game" (to-do 155, user 2026-12-23): the average colour of each of the game's ground textures (they
/// change with the region and the season) and the rules by which its shader puts them on the ground (TerrainBiomeParameters). Where what grows is on the game's own ground cover maps
/// (TerrainManager.splatMapArray: bare, plants, fields, lasting snow; splat2MapArray: towns, water, snow line), on the same points as its heights: nothing about units in them.
/// </summary>
internal sealed class Cover
{
    internal readonly List<(string name, Color colour)> Layers = new List<(string, Color)>();
    internal TerrainBiomeParameters Rules;
    internal Color Tint = Color.white, Lake = new Color(0.26f, 0.27f, 0.2f);
    internal Seasons Season;

    private static Cover _now;
    private static float _readAt = -100f;

    /// <summary>The textures of the game now (looked at again now and then: they change with the region the game shows); null: none.</summary>
    internal static Cover Now()
    {
        if (Time.unscaledTime - _readAt < 5f) return _now;
        _readAt = Time.unscaledTime;
        try { _now = Read()?.Same(_now) ?? _now; }
        catch (Exception e) { Mod.LogOnce("ground-colours", e); }
        return _now;
    }

    private Cover Same(Cover o)
    {
        if (o == null || o.Layers.Count != Layers.Count || o.Season != Season || o.Rules != Rules) return this;
        for (int i = 0; i < Layers.Count; i++) if (Layers[i].name != o.Layers[i].name) return this;
        return o;   // (nothing new: the ground there is need not be painted again)
    }

    // the normal world view: painted land beside the game's own ground, compared in the game (2026-12-24)
    internal static float World = 0.5f, WorldHill = 1f, WorldGray = 1f, WorldSlope = 0.5f, WorldRelief = 0.45f, SnowFrom = 0.76f, SnowTo = 0.85f;
    // (snow: that channel is 0.51 where there never is any and rises with the height: 0.63 at the shore to 0.87 at 1,100 m by Trollfjorden in winter, where the game has snow on the tops only)
    // what the game's ground has of its textures' average colours in that view, measured beside each other: sand at Hormuz, growth there (summer) and by Trollfjorden (winter)
    private static readonly Color Sand = new Color(0.8f, 0.835f, 0.86f), Summer = new Color(1.1f, 1.25f, 1.5f), Winter = new Color(0.62f, 0.62f, 0.62f), Mild = new Color(0.9f, 0.95f, 1f), Rock = new Color(0.75f, 0.75f, 0.75f);


    private Color Of(string layer)
    {
        foreach (var (name, colour) in Layers) if (colour.a > 0f && name.StartsWith(layer + " =", StringComparison.Ordinal)) return colour;
        return new Color(0.15f, 0.16f, 0.1f);
    }

    /// <summary>
    /// The land's colour at each point: the shader's order and thresholds (grass; forest; fields and towns on flat ground; rock on slopes; bare soil; lakes; snow), as bright as its
    /// sun makes them. bright: 1 as in the game, less = darker and grayer, as the other colours. Any thread.
    /// </summary>
    internal Color32[] Paint(SensorView.SensorViewGround.Source s, Color32[] bare, Color32[] town, float bright, int left, int bottom)
    {
        if (Rules == null) return null;
        // (the desert is the pale sand of its layer "Seabed", compared at Hormuz and Sidra 2026-12-24; its layer "Desert" is a brown soil the land was muddy with)
        const float sunlit = 2.3f;               // (measured: the game's grass, fields and towns in the sun against their textures)
        Color grass = Of("Grass"), forest = Of("Forest"), farm = Of("Farmland"), city = Of("City"), soil = Of("Seabed"), hill = Of("Hill") * _mountain * (bright < 0f ? WorldHill : 2f), snow = new Color(0.47f, 0.48f, 0.5f), lake = _lake;
        bool world = bright < 0f;
        if (world)
        {
            Color growth = Season == Seasons.Summer ? Summer : Season == Seasons.Winter ? Winter : Mild;
            snow = new Color(0.59f, 0.595f, 0.625f); soil *= Sand; city *= Sand; hill *= Rock; grass *= growth; forest *= growth; farm *= growth;
        }
        float slopes_ = world ? WorldSlope : 1f;
        float gray = bright < 0f ? WorldGray : Mathf.Lerp(0.35f, 1f, bright), light = (bright < 0f ? -bright : Mathf.Lerp(0.3f, 1f, bright)) * sunlit, toDegrees = 1f / (2f * s.Step);
        int w = s.Width, h = s.Height, fine = Mathf.Max(1, s.Finer), fw = (w - 1) * fine + 1, fh = (h - 1) * fine + 1;
        var slopes = new float[w * h];
        var to = new Color32[fw * fh];
        // (beside the game's cover maps, on the world's coarse heights: what grows there is not known - grass)
        bool map = bare != null && town != null;
        var threads = new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Mathf.Clamp(System.Environment.ProcessorCount / 2, 1, 6) };
        float H(int px, int py) { float v = s.Heights[Mathf.Clamp(py, 0, h - 1) * w + Mathf.Clamp(px, 0, w - 1)]; return float.IsNegativeInfinity(v) ? 0f : Mathf.Max(0f, v); }
        System.Threading.Tasks.Parallel.For(0, h, threads, y =>
        {
            for (int x = 0; x < w; x++)
            {
                float gx = (H(x + 1, y) - H(x - 1, y)) * toDegrees, gz = (H(x, y + 1) - H(x, y - 1)) * toDegrees;
                slopes[y * w + x] = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
            }
        });
        System.Threading.Tasks.Parallel.For(0, fh, threads, y =>
        {
            for (int x = 0; x < fw; x++)
            {
                float px = x / (float)fine, py = y / (float)fine, grain = 1f, edge = -1f, other = -1f, atX = 0f, atY = 0f;
                bool rough = false;
                if (fine > 1 && world)
                {
                    // the normal world view stands beside the game's own ground: what the maps blend over half a mile breaks up into patches with ragged edges, down to the picture's own points
                    int cx = Mathf.Min(x / fine, w - 2), cy = Mathf.Min(y / fine, h - 2);
                    if (H(cx, cy) <= 0f && H(cx + 1, cy) <= 0f && H(cx, cy + 1) <= 0f && H(cx + 1, cy + 1) <= 0f) { to[y * fw + x] = new Color(grass.r * light, grass.g * light, grass.b * light, 1f); continue; }   // (sea: the ground there is not drawn)
                    float gx = left + px, gy = bottom + py;
                    px += (Noise(gx * 2.3f, gy * 2.3f, 1) - 0.5f) * 0.9f + (Noise(gx * 6.1f, gy * 6.1f, 2) - 0.5f) * 0.4f;
                    py += (Noise(gx * 2.3f, gy * 2.3f, 3) - 0.5f) * 0.9f + (Noise(gx * 6.1f, gy * 6.1f, 4) - 0.5f) * 0.4f;
                    rough = true; atX = gx; atY = gy;
                    grain = 1f + (Rough(gx * 1.7f, gy * 1.7f, 37, fine, 5) - 0.5f) * 0.5f;
                }
                else if (fine > 1)
                {
                    // Finer than the game's maps (user 2026-12-23: "game terrain quite blurry"): looked up a little beside the place, here and there by another way, so that what they
                    // blend over half a mile gets an edge; and a grain, as the game's ground textures have. Fixed to the ground: numbers of the height map, not of this picture.
                    float gx = left + px, gy = bottom + py;
                    px += (Noise(gx * 2.3f, gy * 2.3f, 1) - 0.5f) * 0.9f + (Noise(gx * 6.1f, gy * 6.1f, 2) - 0.5f) * 0.4f;
                    py += (Noise(gx * 2.3f, gy * 2.3f, 3) - 0.5f) * 0.9f + (Noise(gx * 6.1f, gy * 6.1f, 4) - 0.5f) * 0.4f;
                    grain = 1f + (Noise(gx * 3.7f, gy * 3.7f, 5) - 0.5f) * 0.22f + (Noise(gx * 8f, gy * 8f, 6) - 0.5f) * 0.2f;
                }
                int x0 = Mathf.Clamp(Mathf.FloorToInt(px), 0, w - 2), y0 = Mathf.Clamp(Mathf.FloorToInt(py), 0, h - 2), i = y0 * w + x0;
                float fx = Mathf.Clamp01(px - x0), fy = Mathf.Clamp01(py - y0), ka = (1f - fx) * (1f - fy), kb = fx * (1f - fy), kc = (1f - fx) * fy, kd = fx * fy;
                float slope = slopes[i] * ka + slopes[i + 1] * kb + slopes[i + w] * kc + slopes[i + w + 1] * kd;
                Color c = grass;
                if (map)
                {
                    Color b = Mix(bare, i, w, ka, kb, kc, kd), t = Mix(town, i, w, ka, kb, kc, kd);
                    // (the rough numbers cost most: worked out only where a layer neither covers all of the ground nor none)
                    float P(float share, bool second)
                    {
                        if (!rough) return share;
                        if (share <= 0.01f) return 0f;
                        if (share >= 0.99f) return 1f;
                        if (second) { if (other < 0f) other = Rough(atX + 31.7f, atY - 17.3f, 23, fine, 7); return Patch(share, other); }
                        if (edge < 0f) edge = Rough(atX, atY, 11, fine, 7);
                        return Patch(share, edge);
                    }
                    c = Color.Lerp(c, forest, P(Between(_forest, b.g), true));
                    c = Color.Lerp(c, farm, P(Between(_farm, b.b) * Between(_farmSlope, slope), false));
                    c = Color.Lerp(c, city, P(Between(_city, t.r) * Between(_citySlope, slope), true));
                    c = Color.Lerp(c, hill, P(slopes_ * Between(_hill, slope), true));
                    c = Color.Lerp(c, soil, P(Between(_desert, b.r), false));
                    c = Color.Lerp(c, lake, Between(_water, t.g));
                    c = Color.Lerp(c, snow, P(Between((SnowFrom, SnowTo), b.a), false));
                }
                else c = Color.Lerp(c, hill, slopes_ * Between(_hill, slope));
                float mean = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f, lit = light * grain;
                to[y * fw + x] = new Color((mean + (c.r - mean) * gray) * lit, (mean + (c.g - mean) * gray) * lit, (mean + (c.b - mean) * gray) * lit, 1f);
            }
        });
        return to;
    }

    private static Color Mix(Color32[] m, int i, int w, float ka, float kb, float kc, float kd)
    {
        Color32 a = m[i], b = m[i + 1], c = m[i + w], d = m[i + w + 1];
        const float k = 1f / 255f;
        return new Color((a.r * ka + b.r * kb + c.r * kc + d.r * kd) * k, (a.g * ka + b.g * kb + c.g * kc + d.g * kd) * k, (a.b * ka + b.b * kb + c.b * kc + d.b * kd) * k, (a.a * ka + b.a * kb + c.a * kc + d.a * kd) * k);
    }

    /// <summary>A layer that covers this share of the ground, as patches: all of it where the rough number is below the share.</summary>
    private static float Patch(float share, float rough)
    {
        float t = Mathf.Clamp01((share - Mathf.Clamp01((rough - 0.27f) / 0.46f)) * 5f + 0.5f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>A rough random number from 0 to 1 (mostly 0.3 to 0.7): large shapes with ever smaller ones on them, no smaller than the points there are (fine: how many to one of the height map's,
    /// about half a mile).</summary>
    private static float Rough(float x, float y, int seed, int fine, int octaves)
    {
        float sum = 0f, weight = 0.34f, f = 1.3f;
        for (int k = 0; k < 7; k++)
        {
            sum += weight * (k < octaves && f < fine * 0.7f ? Noise(x * f + k * 5.3f, y * f - k * 3.1f, seed + k) : 0.5f);
            weight *= 0.68f; f *= 2.35f;
        }
        return sum / 0.99f;   // (the weights together)
    }

    /// <summary>A smooth random number from 0 to 1 for a place.</summary>
    private static float Noise(float x, float y, int seed)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        float a = Hash(x0, y0, seed), b = Hash(x0 + 1, y0, seed), c = Hash(x0, y0 + 1, seed), d = Hash(x0 + 1, y0 + 1, seed);
        return (a + (b - a) * fx) * (1f - fy) + (c + (d - c) * fx) * fy;
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint n = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xFFFF) / 65535f;
        }
    }

    // the shader's thresholds, taken over on the main thread: (none of it, all of it)
    private (float, float) _forest, _farm, _farmSlope, _city, _citySlope, _hill, _desert, _water;
    private Color _mountain, _lake;

    private void TakeRules()
    {
        TerrainBiomeParameters r = Rules;
        if (r == null) return;
        // (a pair that runs down is one that fades out: the forest from 0.28 to 0.1)
        _forest = (Mathf.Min(r._ForestSplatStart, r._ForestSplatEnd), Mathf.Max(r._ForestSplatStart, r._ForestSplatEnd));
        _farm = (r._FarmlandSplatStart, r._FarmlandSplatEnd);
        _farmSlope = (r._FarmlandSlopeFadeStart, r._FarmlandSlopeFadeEnd);
        _city = (r._CitySplatStart, r._CitySplatEnd);
        _citySlope = (r._CitySlopeFadeStart, r._CitySlopeFadeEnd);
        _hill = (r._HillSlopeFadeStart, r._HillSlopeFadeEnd);
        _desert = (r._DesertSplatStart, r._DesertSplatEnd);
        _water = (r._LakeSplatStart, r._LakeSplatEnd);
        _mountain = r._MountainTint;
        _lake = Lake * 0.16f;
    }

    private static float Between((float none, float all) p, float v)
    {
        float t = Mathf.Abs(p.all - p.none) < 1e-4f ? v >= p.all ? 1f : 0f : Mathf.Clamp01((v - p.none) / (p.all - p.none));
        return t * t * (3f - 2f * t);
    }

    private static Cover Read()
    {
        if (!Singleton<AutogenManager>.InstanceExists()) return null;
        AutogenParameters p = Singleton<AutogenManager>.Instance._autogenParameters;
        if (p == null || p._TerrainDiffuseTextures == null) return null;
        var c = new Cover { Tint = p._TerrainDiffuseTint, Lake = p._TerrainInlandWaterTint, Season = Singleton<SeaPower.Environment>.Instance.Season };
        for (int i = 0; i < p._TerrainDiffuseTextures.Length; i++)
        {
            GeoSeasonalAsset a = p._TerrainDiffuseTextures[i];
            string name = i < p._TerrainLayerNames.Length ? p._TerrainLayerNames[i] : i.ToString();
            Texture2D t = a != null ? a.GetAsset<Texture2D>() : null;
            c.Layers.Add((name + (t != null ? " = " + t.name : ""), t != null ? Average(t) : Color.clear));
        }
        var rules = HarmonyLib.AccessTools.Field(typeof(AutogenParameters), "_GeoTerrainParameters")?.GetValue(p) as GeoSeasonalAsset;
        c.Rules = rules?.GetPrefabAsset()?.GetComponent<TerrainBiomeParameters>();
        c.TakeRules();
        return c;
    }

    private static readonly Dictionary<Texture2D, Color> _average = new Dictionary<Texture2D, Color>();
    private static Texture2D _read;

    /// <summary>A texture's average colour: its smallest size, read back from the graphics card.</summary>
    private static Color Average(Texture2D t)
    {
        if (_average.TryGetValue(t, out Color c)) return c;
        RenderTexture small = RenderTexture.GetTemporary(4, 4, 0, RenderTextureFormat.ARGB32), was = RenderTexture.active;
        try
        {
            Graphics.Blit(t, small);
            RenderTexture.active = small;
            if (_read == null) _read = new Texture2D(4, 4, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            _read.ReadPixels(new Rect(0, 0, 4, 4), 0, 0, false);
            c = default;
            foreach (Color32 p in _read.GetPixels32()) c += (Color)p;
            c /= 16f;
            c.a = 1f;
        }
        finally { RenderTexture.active = was; RenderTexture.ReleaseTemporary(small); }
        return _average[t] = c;
    }

    /// <summary>For tests: all of it, and the ground cover of a place.</summary>
    internal static string Tell(string file)
    {
        Cover c = Now();
        if (c == null) return "none";
        var b = new System.Text.StringBuilder($"season {c.Season} space {QualitySettings.activeColorSpace} tint {c.Tint} lake {c.Lake}\n");
        for (int i = 0; i < c.Layers.Count; i++) b.Append($"  {i} {c.Layers[i].name}: {c.Layers[i].colour.r * 255f:0} {c.Layers[i].colour.g * 255f:0} {c.Layers[i].colour.b * 255f:0}\n");
        if (c.Rules != null) foreach (var f in typeof(TerrainBiomeParameters).GetFields()) b.Append($"  {f.Name}={f.GetValue(c.Rules)}");
        System.IO.File.WriteAllText(file, b.ToString());
        return c.Layers.Count + " layers";
    }
}
