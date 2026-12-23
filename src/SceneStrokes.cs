using System.Collections.Generic;
using UnityEngine;

namespace SensorView;

/// <summary>
/// The lines of a map's symbols (2026-12-23): GL lines are one pixel wide whatever the screen, half as strong as the signs of the game's own map. A view with StrokePixels has its
/// symbols collected here line by line and drawn as thin quads after the line pass, each symbol over a dark edge, so it reads on land, on beams and on other symbols.
/// </summary>
internal static partial class Scene
{
    private sealed class StrokeSink : ILookSink
    {
        internal readonly List<(Vector3 a, Vector3 b, Color ca, Color cb)> Lines = new List<(Vector3, Vector3, Color, Color)>();
        internal readonly List<int> Starts = new List<int>();
        public void Line(Vector3 a, Vector3 b, Color ca, Color cb) => Lines.Add((a, b, ca, cb));
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col) { }
    }

    private static readonly StrokeSink _strokes = new StrokeSink();
    private static bool _stroking;
    private static readonly List<(Vector3 side, Vector3 along, float wa, float wb)> _strokeAt = new List<(Vector3, Vector3, float, float)>();

    private static ILookSink StrokesBegin()
    {
        _strokes.Lines.Clear();
        _strokes.Starts.Clear();
        _stroking = Views.Now != null && Views.Now.StrokePixels > 0f;
        return _stroking ? _strokes : Gl;
    }

    /// <summary>The next lines belong to another symbol.</summary>
    private static void StrokesNext()
    {
        if (_stroking && (_strokes.Starts.Count == 0 || _strokes.Starts[_strokes.Starts.Count - 1] != _strokes.Lines.Count)) _strokes.Starts.Add(_strokes.Lines.Count);
    }

    private static void StrokesEnd(Vector3 camPos, Vector3 fwd, float wppScale)
    {
        if (!_stroking || _strokes.Lines.Count == 0) return;
        _stroking = false;
        var lines = _strokes.Lines;
        float half = Views.Now.StrokePixels * 0.5f, edge = half + Mathf.Max(1f, half);
        Color dark = Style.Background * 0.5f;
        GL.Begin(GL.QUADS);
        for (int s = 0; s < _strokes.Starts.Count; s++)
        {
            int from = _strokes.Starts[s], to = s + 1 < _strokes.Starts.Count ? _strokes.Starts[s + 1] : lines.Count;
            _strokeAt.Clear();
            for (int i = from; i < to; i++)
            {
                var (a, b, ca, _) = lines[i];
                Vector3 along = b - a;
                float length = along.magnitude;
                along = length > 1e-9f ? along / length : Vector3.zero;
                Vector3 side = Vector3.Cross(fwd, along);
                float wide = side.magnitude;
                side = wide > 1e-4f ? side / wide : Vector3.zero;   // (straight away from the eye: nothing to see)
                float wa = wppScale * Vector3.Dot(a - camPos, fwd), wb = wppScale * Vector3.Dot(b - camPos, fwd);
                _strokeAt.Add((side, along, wa, wb));
                if (side == Vector3.zero) continue;
                dark.a = 0.6f * ca.a;
                Stroke(a, b, side, along, wa, wb, edge, dark, dark);
            }
            for (int i = from; i < to; i++)
            {
                var (side, along, wa, wb) = _strokeAt[i - from];
                if (side != Vector3.zero) Stroke(lines[i].a, lines[i].b, side, along, wa, wb, half, lines[i].ca, lines[i].cb);
            }
        }
        GL.End();
    }

    private static void Stroke(Vector3 a, Vector3 b, Vector3 side, Vector3 along, float wa, float wb, float half, Color ca, Color cb)
    {
        // (a little longer than the line, so corners close)
        a -= along * (half * 0.6f * wa);
        b += along * (half * 0.6f * wb);
        Vector3 sa = side * (half * wa), sb = side * (half * wb);
        GL.Color(ca);
        GL.Vertex(a - sa);
        GL.Vertex(a + sa);
        GL.Color(cb);
        GL.Vertex(b + sb);
        GL.Vertex(b - sb);
    }
}
