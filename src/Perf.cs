using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// [Debug] PerfLog (user 2026-11-02: "just log the performance"): every 10 real seconds in a mission, one "Perf" line in
/// LogOutput.log - fps and frame time (average and worst frame), Sensor View's own draw time (Runner.OnPostRender) and collect time
/// (Runner.LateUpdate: Collect + Radome), average and worst, and what the last frame drew. Lets a slow-down be pinned on the view or not.
/// </summary>
internal static class Perf
{
    private const float Window = 10f;
    private static float _start = -1f;
    private static int _frames;
    private static double _frameSum, _frameMax, _drawSum, _drawMax, _collectSum, _collectMax;
    private static int _draws, _collects;

    internal static void Drew(double ms)
    {
        _drawSum += ms; _draws++;
        if (ms > _drawMax) _drawMax = ms;
    }

    internal static void Collected(double ms)
    {
        _collectSum += ms; _collects++;
        if (ms > _collectMax) _collectMax = ms;
    }

    /// <summary>Once a frame (Runner.LateUpdate).</summary>
    internal static void Frame(bool inMission)
    {
        if (!inMission || !Plugin.PerfLog.Value) { Clear(); _start = -1f; return; }
        float now = Time.realtimeSinceStartup;
        if (_start < 0f) { Clear(); _start = now; return; }
        double ms = Time.unscaledDeltaTime * 1000.0;
        _frames++;
        _frameSum += ms;
        if (ms > _frameMax) _frameMax = ms;
        if (now - _start < Window) return;
        double avg = _frameSum / Mathf.Max(1, _frames);
        Plugin.Log.LogInfo(
            $"Perf ({now - _start:F0} s, view {(Runner.On ? "on" : "off")}, TC {GameTime.TimeCompression:F0}): {1000.0 / Mathf.Max(0.001f, (float)avg):F1} fps, " +
            $"frame {avg:F1} ms (worst {_frameMax:F0}); Sensor View draw {_drawSum / Mathf.Max(1, _draws):F2} ms (worst {_drawMax:F1}, {_draws} draws, " +
            $"running avg {Runner.DrawMsAverage:F2}), " +
            $"collect {_collectSum / Mathf.Max(1, _collects):F2} ms (worst {_collectMax:F1}); last frame: contacts {Runner.ContactCount}, " +
            $"cones {Scene.ConeCount}, triangles {Scene.TriCount}, shells {Rounds.ShellCount}, models {Models.Drawn.Count}, " +
            $"text {TextGL.LastItems}; {ExtText()}rounded ends {(Plugin.RoundedConeEnds.Value ? "on" : "off")}, draw distance {Plugin.DrawDistanceNm.Value:F0} nm");
        Clear();
        _start = now;
    }

    /// <summary>"extensions 0.12 ms (slowest mymod.x 0.10, worst frame 0.8); " while any module or extension is registered.</summary>
    private static string ExtText()
    {
        if (Extensions.All.Count == 0) return "";
        double total = Extensions.TotalMs(out string slow, out double slowMs);
        double worst = 0;
        foreach (Extensions.Entry e in Extensions.All) if (e.WorstMs > worst) worst = e.WorstMs;
        Extensions.ResetWorst();
        return $"extensions {total:F2} ms ({Extensions.All.Count}, slowest {slow ?? "-"} {slowMs:F2}, worst frame {worst:F1}); ";
    }

    private static void Clear()
    {
        _frames = _draws = _collects = 0;
        _frameSum = _frameMax = _drawSum = _drawMax = _collectSum = _collectMax = 0;
    }
}
