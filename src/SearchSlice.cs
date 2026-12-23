using System.Collections.Generic;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The search area of a missile at ships as a watermelon slice (to-do 165, user 2026-12-23: "blunt tip triangle pyramid watermelon shape at certain height range to differentiate between high
/// fliers and low ones"): four flat sides that run together at the seeker, cut there as the seeker's face is; at the far end, at the seeker's range, one curved wall standing on the sea, always
/// as high for the same range. So the slice of a missile high up slants down to the sea and a sea-skimmer's lies flat on it. One colour all over, no lines (the sketch's paler rind: "don't have the melon base please"). As wide as the
/// seeker's field of view, level across. Works out triangles only: the view in the world and the map's planned attack draw the same ones. No game types.
/// </summary>
internal static class SearchSlice
{
    private const int Steps = 28;
    private static readonly Vector3[,] _low = new Vector3[Steps + 1, 2], _high = new Vector3[Steps + 1, 2];   // across, and: at the seeker, at the end

    /// <summary>
    /// Adds the triangles. eye: the seeker, face: half the width of its head, look: where it looks, halfDeg: half its field of view, reach: its range, wallDeg: the wall's height as an angle from the
    /// sea below the seeker, cut: the normal of the plane the near end is cut at (zero: straight across). False: no slice can be made (under water, looking nearly straight down or up,
    /// seeing nearly all round): the usual cone then. grow: 1, or more for the glow round it.
    /// </summary>
    internal static bool Build(List<(Vector3 at, Color c)> into, Vector3 eye, float face, Vector3 look, float halfDeg, float reach, float wallDeg, Vector3 cut, Color col, float alpha, float grow = 1f)
    {
        var level = new Vector3(look.x, 0f, look.z);
        if (eye.y <= 0f || !(reach > 1e-3f) || halfDeg > 75f || wallDeg <= 0f || level.sqrMagnitude < 0.03f * look.sqrMagnitude || eye.y > reach * 0.9f) return false;
        level.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, level);
        // (its range is measured from the seeker: so far over the sea from the place under it)
        float far = Mathf.Sqrt(reach * reach - eye.y * eye.y), wall = far * Mathf.Tan(Mathf.Min(wallDeg, 45f) * Mathf.Deg2Rad), half = halfDeg * Mathf.Deg2Rad * grow, spare = wall * (grow - 1f) * 0.5f;
        face *= grow;
        float floor = Mathf.Max(-face, -eye.y);
        for (int i = 0; i <= Steps; i++)
        {
            float s = i / (float)Steps * 2f - 1f;
            Vector3 dir = level * Mathf.Cos(half * s) + side * Mathf.Sin(half * s), under = new Vector3(eye.x, 0f, eye.z);
            _low[i, 0] = eye + side * (face * s) + Vector3.up * floor;
            _high[i, 0] = eye + side * (face * s) + Vector3.up * face;
            _low[i, 1] = under + dir * far;
            _high[i, 1] = under + dir * far + Vector3.up * (wall + spare);
            if (cut.sqrMagnitude > 1e-8f) { Cut(ref _low[i, 0], _low[i, 1], eye, cut); Cut(ref _high[i, 0], _high[i, 1], eye, cut); }
        }
        Color near = col, end = col;
        near.a = alpha; end.a = alpha * 0.7f;
        void Quad(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc, Vector3 d, Color cd) { into.Add((a, ca)); into.Add((b, cb)); into.Add((c, cc)); into.Add((a, ca)); into.Add((c, cc)); into.Add((d, cd)); }
        for (int i = 0; i < Steps; i++)
        {
            int j = i + 1;
            Quad(_low[i, 0], near, _low[i, 1], end, _low[j, 1], end, _low[j, 0], near);
            Quad(_high[i, 0], near, _high[i, 1], end, _high[j, 1], end, _high[j, 0], near);
            Quad(_low[i, 1], end, _high[i, 1], end, _high[j, 1], end, _low[j, 1], end);
            Quad(_low[i, 0], near, _high[i, 0], near, _high[j, 0], near, _low[j, 0], near);
        }
        for (int i = 0; i <= Steps; i += Steps) Quad(_low[i, 0], near, _low[i, 1], end, _high[i, 1], end, _high[i, 0], near);
        return true;
    }

    /// <summary>A corner of the near end moved along its edge to the plane of the seeker's face; one that runs along that plane stays.</summary>
    private static void Cut(ref Vector3 p, Vector3 to, Vector3 eye, Vector3 normal)
    {
        Vector3 d = to - p;
        float along = Vector3.Dot(d, normal), need = Vector3.Dot(eye - p, normal);
        if (Mathf.Abs(along) < 0.05f * d.magnitude * normal.magnitude) return;
        float t = need / along;
        if (t > -0.2f && t < 0.5f) p += d * t;
        if (p.y < 0f) p.y = 0f;
    }
}
