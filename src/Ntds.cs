using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The game's own map symbols (NTDS), copied from its UI resources (sharedassets / globalgamemanagers: the ResourceDictionary with
/// x:Key="NTDS.&lt;Posture&gt;.&lt;Type&gt;" Geometry entries, drawn on a 22.5 x 22.5 canvas): the outline depends on the side
/// (Allied circles and arcs, Enemy diamond and chevrons, Neutral cross shapes, Unknown squares) and the type (surface, submarine,
/// air, helicopter, missile, torpedo, land unit kinds). Units carry a small circle at (11.5, 11.5), missiles an M and torpedoes a T
/// (the map's ContentTemplates). Paths are read once into polylines in canvas units (y down).
/// </summary>
internal static class Ntds
{
    private static readonly Dictionary<string, string> Paths = new Dictionary<string, string>
    {
        ["Allied.AAA"] = "M 12 12 L 10 10 L 11 9 L 4 2 L 5 1 L 12 8 L 14 7 L 18 11 L 17 12 L 15 12 L 14 14 L 18 14 L 20 15 L 4 15 L 6 14 L 11 14 L 12 12",
        ["Allied.Air"] = "M 3 11 A 8,8 0 0 1 19,11",
        ["Allied.Airbase"] = "M 2 2 L 2 20 L 20 20 L 20 2 z M 16 2 L 2 16 M 6 20 L 20 6 M 8 2 V 10 M 8 20 V 18 M 14 2 V 4 M 14 20 V 12 M 2 8 H 10 M 2 14 H 4 M 20 14 H 12 M 20 8 H 18",
        ["Allied.Bridge"] = "M 2 7.25 L 4 9.25 L 17.5 9.25 L 19.5 7.25 M 2 13.25 L 4 11.25 L 17.5 11.25 L 19.5 13.25",
        ["Allied.Helicopter"] = "M 3 11 A 8 8 0 0 1 19 11 M 7.75 3.7 L 7 2 L 4 3 M 14.25 3.7 L 15 2 L 18 3",
        ["Allied.Installation"] = "M 2 2 L 2 20 L 20 20 L 20 2 z M 8 2 V 20 M 14 20 V 2 M 2 8 H 20 M 20 14 H 2",
        ["Allied.Missile"] = "M 3 11 A 8,8 0 0 1 19,11",
        ["Allied.MobileAAA"] = "M 11 12 L 9 10 L 10 9 L 4 3 L 5 2 L 11 8 L 13 7 L 17 11 L 16 12 L 13 12 L 21 12 L 21 13 L 19 15 L 6 15 L 4 13 L 7 12 L 11 12",
        ["Allied.MobileUnit"] = "M 0 11 L 4 11 L 7 9 L -1 9 L -1 8 L 7 8 L 10 7 L 16 7 L 17 11 L 22 11 L 21 14 L 19 15 L 4 15 L 0 12 L 0 11",
        ["Allied.Port"] = "M 11 3 L 11 13 L 8 14 L 8 17 L 14 17 L 14 14 L 11 13 M 11 3 L 9 1 L 11 -1 L 13 1 L 11 3 M 19 12 L 15 9 L 15 18 L 20 18 L 18 15 M 3 12 L 7 9 L 7 18 L 2 18 L 4 15",
        ["Allied.Radar"] = "M 11 9 L 6 19 L 16 19 L 11 9 M 2 12 C 11 11 13 9 13 0 M 7 11 L 6 4 L 12.418 6.003",
        ["Allied.SAM"] = "M 11 3 V 16 L 6 22 L 16 22 L 11 16 M 8 16 V 4 L 11 0 L 14 4 V 16",
        ["Allied.Submarine"] = "M 3 11 A 8,8 0 0 0 19,11",
        ["Allied.Surface"] = "M 3 11 A 8,8 0 0 0 19,11 M 19 11 A 8,8 0 0 0 3,11",
        ["Allied.Torpedo"] = "M 3 11 A 8,8 0 0 0 19,11",
        ["Enemy.AAA"] = "M 12 12 L 10 10 L 11 9 L 4 2 L 5 1 L 12 8 L 14 7 L 18 11 L 17 12 L 15 12 L 14 14 L 18 14 L 20 15 L 4 15 L 6 14 L 11 14 L 12 12",
        ["Enemy.Air"] = "M 2 11.25 L 11.25 2 L 20.5 11.25",
        ["Enemy.Airbase"] = "M 2 2 L 2 20 L 20 20 L 20 2 z M 16 2 L 2 16 M 6 20 L 20 6 M 8 2 V 10 M 8 20 V 18 M 14 2 V 4 M 14 20 V 12 M 2 8 H 10 M 2 14 H 4 M 20 14 H 12 M 20 8 H 18",
        ["Enemy.Bridge"] = "M 2 7.25 L 4 9.25 L 17.5 9.25 L 19.5 7.25 M 2 13.25 L 4 11.25 L 17.5 11.25 L 19.5 13.25",
        ["Enemy.Helicopter"] = "M 2 11.25 L 11.25 2 L 20.5 11.25 M 8.25 5 L 6.25 1 L 3 3 M 14.25 5 L 16.25 1 L 19.5 3",
        ["Enemy.Installation"] = "M 2 2 L 2 20 L 20 20 L 20 2 z M 8 2 V 20 M 14 20 V 2 M 2 8 H 20 M 20 14 H 2",
        ["Enemy.Missile"] = "M 2 11.25 L 11.25 2 L 20.5 11.25",
        ["Enemy.MobileAAA"] = "M 11 12 L 9 10 L 10 9 L 4 3 L 5 2 L 11 8 L 13 7 L 17 11 L 16 12 L 13 12 L 21 12 L 21 13 L 19 15 L 6 15 L 4 13 L 7 12 L 11 12",
        ["Enemy.MobileUnit"] = "M 0 11 L 4 11 L 7 9 L -1 9 L -1 8 L 7 8 L 10 7 L 16 7 L 17 11 L 22 11 L 21 14 L 19 15 L 4 15 L 0 12 L 0 11",
        ["Enemy.Port"] = "M 11 3 L 11 13 L 8 14 L 8 17 L 14 17 L 14 14 L 11 13 M 11 3 L 9 1 L 11 -1 L 13 1 L 11 3 M 19 12 L 15 9 L 15 18 L 20 18 L 18 15 M 3 12 L 7 9 L 7 18 L 2 18 L 4 15",
        ["Enemy.Radar"] = "M 11 9 L 6 19 L 16 19 L 11 9 M 2 12 C 11 11 13 9 13 0 M 7 11 L 6 4 L 12.418 6.003",
        ["Enemy.SAM"] = "M 11 3 V 16 L 6 22 L 16 22 L 11 16 M 8 16 V 4 L 11 0 L 14 4 V 16",
        ["Enemy.Submarine"] = "M 2 11.25 L 11.25 20.5 L 20.5 11.25",
        ["Enemy.Surface"] = "M 11.25 2 L 2 11.25 L 11.25 20.5 L 20.5 11.25 Z",
        ["Enemy.Torpedo"] = "M 2 11.25 L 11.25 20.5 L 20.5 11.25",
        ["Neutral.AAA"] = "M 12 12 L 10 10 L 11 9 L 4 2 L 5 1 L 12 8 L 14 7 L 18 11 L 17 12 L 15 12 L 14 14 L 18 14 L 20 15 L 4 15 L 6 14 L 11 14 L 12 12",
        ["Neutral.Air"] = "M 4.25 14 V 8.5 H 8.5 V 4.25 H 14 V 8.5 H 18.25 V 14",
        ["Neutral.Airbase"] = "M 2 2 L 2 20 L 20 20 L 20 2 z M 16 2 L 2 16 M 6 20 L 20 6 M 8 2 V 10 M 8 20 V 18 M 14 2 V 4 M 14 20 V 12 M 2 8 H 10 M 2 14 H 4 M 20 14 H 12 M 20 8 H 18",
        ["Neutral.Bridge"] = "M 2 7.25 L 4 9.25 L 17.5 9.25 L 19.5 7.25 M 2 13.25 L 4 11.25 L 17.5 11.25 L 19.5 13.25",
        ["Neutral.Helicopter"] = "M 2 11.25 L 11.25 2 L 20.5 11.25 M 8.25 5 L 6.25 1 L 3 3 M 14.25 5 L 16.25 1 L 19.5 3",
        ["Neutral.Installation"] = "M 2 2 L 2 20 L 20 20 L 20 2 z M 8 2 V 20 M 14 20 V 2 M 2 8 H 20 M 20 14 H 2",
        ["Neutral.Missile"] = "M 2 11.25 L 11.25 2 L 20.5 11.25",
        ["Neutral.MobileAAA"] = "M 11 12 L 9 10 L 10 9 L 4 3 L 5 2 L 11 8 L 13 7 L 17 11 L 16 12 L 13 12 L 21 12 L 21 13 L 19 15 L 6 15 L 4 13 L 7 12 L 11 12",
        ["Neutral.MobileUnit"] = "M 0 11 L 4 11 L 7 9 L -1 9 L -1 8 L 7 8 L 10 7 L 16 7 L 17 11 L 22 11 L 21 14 L 19 15 L 4 15 L 0 12 L 0 11",
        ["Neutral.Port"] = "M 11 3 L 11 13 L 8 14 L 8 17 L 14 17 L 14 14 L 11 13 M 11 3 L 9 1 L 11 -1 L 13 1 L 11 3 M 19 12 L 15 9 L 15 18 L 20 18 L 18 15 M 3 12 L 7 9 L 7 18 L 2 18 L 4 15",
        ["Neutral.Radar"] = "M 11 9 L 6 19 L 16 19 L 11 9 M 2 12 C 11 11 13 9 13 0 M 7 11 L 6 4 L 12.418 6.003",
        ["Neutral.SAM"] = "M 11 3 V 16 L 6 22 L 16 22 L 11 16 M 8 16 V 4 L 11 0 L 14 4 V 16",
        ["Neutral.Submarine"] = "M 4.25 8.5 L 4.25 14 L 8.5 14 L 8.5 18.25 L 14 18.25 L 14 14 L 18.25 14 L 18.25 8.5",
        ["Neutral.Surface"] = "M 8.5 4.25 L 8.5 8.5 L 4.25 8.5 L 4.25 14 L 8.5 14 L 8.5 18.25 L 14 18.25 L 14 14 L 18.25 14 L 18.25 8.5 L 14 8.5 L 14 4.25 Z",
        ["Neutral.Torpedo"] = "M 2 11.25 L 11.25 20.5 L 20.5 11.25",
        ["Unknown.AAA"] = "M 1 1 L 23 23 M 23 1 L 1 23",
        ["Unknown.Air"] = "M 4.25 11.25 L 4.25 4.25 L 18.25 4.25 L 18.25 11.25",
        ["Unknown.Airbase"] = "M 1 1 L 23 23 M 23 1 L 1 23",
        ["Unknown.Bridge"] = "M 1 1 L 23 23 M 23 1 L 1 23",
        ["Unknown.Helicopter"] = "M 4.25 11.25 L 4.25 4.25 L 18.25 4.25 L 18.25 11.25 M 8.25 4.25 L 6.25 0.25 L 3 2.25 M 14.25 4.25 L 16.25 0.25 L 19.5 2.25",
        ["Unknown.Installation"] = "M 1 1 L 23 23 M 23 1 L 1 23",
        ["Unknown.Missile"] = "M 2 11.25 L 11.25 2 L 20.5 11.25",
        ["Unknown.MobileAAA"] = "M 1 1 L 23 23 M 23 1 L 1 23",
        ["Unknown.MobileUnit"] = "M 1 1 L 23 23 M 23 1 L 1 23",
        ["Unknown.Port"] = "M 1 1 L 23 23 M 23 1 L 1 23",
        ["Unknown.Radar"] = "M 1 1 L 23 23 M 23 1 L 1 23",
        ["Unknown.SAM"] = "M 1 1 L 23 23 M 23 1 L 1 23",
        ["Unknown.Submarine"] = "M 4.25 11.25 L 4.25 18.25 L 18.25 18.25 L 18.25 11.25",
        ["Unknown.Surface"] = "M 4.25 4.25 L 4.25 18.25 L 18.25 18.25 L 18.25 4.25 z",
        ["Unknown.Torpedo"] = "M 2 11.25 L 11.25 20.5 L 20.5 11.25",
    };

    private static readonly Dictionary<string, List<List<Vector2>>> _parsed = new Dictionary<string, List<List<Vector2>>>();

    internal const float Centre = 11.25f;

    /// <summary>The polylines of a symbol (canvas units), or null when the game has none of that name.</summary>
    internal static List<List<Vector2>> Get(string key)
    {
        if (_parsed.TryGetValue(key, out var lines)) return lines;
        lines = Paths.TryGetValue(key, out string data) ? Parse(data) : null;
        _parsed[key] = lines;
        return lines;
    }

    /// <summary>A path's M L H V A C Z commands (upper case, absolute, as the game's are) as polylines; arcs and curves sampled.</summary>
    private static List<List<Vector2>> Parse(string data)
    {
        var tokens = new List<string>();
        foreach (Match m in Regex.Matches(data, @"[A-Za-z]|-?\d*\.?\d+(?:[eE][-+]?\d+)?")) tokens.Add(m.Value);
        var result = new List<List<Vector2>>();
        List<Vector2> cur = null;
        Vector2 pos = Vector2.zero, start = Vector2.zero;
        char cmd = 'M';
        int i = 0;
        float Num() => float.Parse(tokens[i++], CultureInfo.InvariantCulture);
        while (i < tokens.Count)
        {
            if (char.IsLetter(tokens[i][0])) cmd = char.ToUpperInvariant(tokens[i++][0]);
            switch (cmd)
            {
                case 'M':
                    pos = start = new Vector2(Num(), Num());
                    cur = new List<Vector2> { pos };
                    result.Add(cur);
                    cmd = 'L'; // further pairs are lines
                    break;
                case 'L': pos = new Vector2(Num(), Num()); cur?.Add(pos); break;
                case 'H': pos = new Vector2(Num(), pos.y); cur?.Add(pos); break;
                case 'V': pos = new Vector2(pos.x, Num()); cur?.Add(pos); break;
                case 'Z':
                    cur?.Add(start);
                    pos = start;
                    break;
                case 'C':
                {
                    Vector2 c1 = new Vector2(Num(), Num()), c2 = new Vector2(Num(), Num()), end = new Vector2(Num(), Num()), p0 = pos;
                    for (int k = 1; k <= 12; k++)
                    {
                        float t = k / 12f, u = 1f - t;
                        cur?.Add(u * u * u * p0 + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * end);
                    }
                    pos = end;
                    break;
                }
                case 'A':
                {
                    float rx = Num(), ry = Num();
                    Num(); // x-axis rotation (0 in every game symbol)
                    bool large = Num() != 0f, sweep = Num() != 0f;
                    Vector2 end = new Vector2(Num(), Num());
                    Arc(cur, pos, end, rx, ry, large, sweep);
                    pos = end;
                    break;
                }
                default: i++; break;
            }
        }
        return result;
    }

    /// <summary>SVG / XAML endpoint arc (no rotation), radii grown to fit as the renderer does, sampled into the polyline.</summary>
    private static void Arc(List<Vector2> cur, Vector2 p0, Vector2 p1, float rx, float ry, bool large, bool sweep)
    {
        if (cur == null) return;
        rx = Mathf.Abs(rx); ry = Mathf.Abs(ry);
        if (rx < 1e-4f || ry < 1e-4f || (p1 - p0).sqrMagnitude < 1e-8f) { cur.Add(p1); return; }
        Vector2 h = (p0 - p1) * 0.5f;
        float lambda = h.x * h.x / (rx * rx) + h.y * h.y / (ry * ry);
        if (lambda > 1f) { float s = Mathf.Sqrt(lambda); rx *= s; ry *= s; }
        float num = rx * rx * ry * ry - rx * rx * h.y * h.y - ry * ry * h.x * h.x;
        float den = rx * rx * h.y * h.y + ry * ry * h.x * h.x;
        float coef = Mathf.Sqrt(Mathf.Max(0f, num / den)) * (large == sweep ? -1f : 1f);
        Vector2 cp = new Vector2(coef * rx * h.y / ry, -coef * ry * h.x / rx);
        Vector2 c = cp + (p0 + p1) * 0.5f;
        float a0 = Mathf.Atan2((p0.y - c.y) / ry, (p0.x - c.x) / rx);
        float a1 = Mathf.Atan2((p1.y - c.y) / ry, (p1.x - c.x) / rx);
        float delta = a1 - a0;
        if (sweep && delta < 0f) delta += 2f * Mathf.PI;
        else if (!sweep && delta > 0f) delta -= 2f * Mathf.PI;
        int steps = Mathf.Max(4, Mathf.CeilToInt(Mathf.Abs(delta) / (Mathf.PI / 12f)));
        for (int k = 1; k <= steps; k++)
        {
            float a = a0 + delta * k / steps;
            cur.Add(new Vector2(c.x + rx * Mathf.Cos(a), c.y + ry * Mathf.Sin(a)));
        }
    }
}
