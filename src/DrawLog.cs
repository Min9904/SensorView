using System.Collections.Generic;
using System.IO;
using System.Text;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Debug log of every cone, beam and wedge the view draws ([Debug] DrawLog = true): which unit and system drew it, how long and
/// how wide it is, and which setting switches it off. Written to drawlog.txt beside the dll: a line the first time a shape shows
/// up (or when it grows by a quarter), and every 10 s the biggest shapes on screen, so a stray drawing can be traced afterwards.
/// </summary>
internal static class DrawLog
{
    private class Entry
    {
        internal float Len, Width, LoggedLen, Last;
        internal int Frames;
    }

    private static string _who = "(untagged)", _setting = "?";
    private static readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
    private static readonly StringBuilder _sb = new StringBuilder();
    private static float _nextDump;
    private static int _lines;
    private static string _path;
    private const int MaxLines = 20000;

    internal static bool On => Plugin.DrawLogOn != null && Plugin.DrawLogOn.Value && _lines < MaxLines;

    /// <summary>Name of a unit for the log: class, side and a short id.</summary>
    internal static string Name(ObjectBase o)
    {
        if (o == null) return "-";
        string side = o._taskforce != null ? o._taskforce.Side.ToString() : "?";
        return $"{o.ClassNameShort} ({side} #{o.GetInstanceID() & 0xFFFF:X})";
    }

    /// <summary>What the next shapes belong to and the setting that hides them.</summary>
    internal static void Tag(string who, string setting)
    {
        _who = who;
        _setting = setting;
    }

    internal static void Untag() => Tag("(untagged)", "?");

    /// <summary>A shape from a to b with its widest radius at either end, in world units.</summary>
    internal static void Shape(string kind, Vector3 a, Vector3 b, float radius)
    {
        if (!On) return;
        float len = (b - a).magnitude / Runner.UnitsPerNm, width = 2f * radius / Runner.UnitsPerNm;
        string key = kind + " | " + _who + " | setting: " + _setting;
        float now = Time.unscaledTime;
        if (!_entries.TryGetValue(key, out Entry e))
        {
            e = new Entry();
            _entries[key] = e;
        }
        e.Len = Mathf.Max(e.Len, len);
        e.Width = Mathf.Max(e.Width, width);
        e.Last = now;
        e.Frames++;
        if (e.LoggedLen <= 0f || len > e.LoggedLen * 1.25f)
        {
            Write($"{(e.LoggedLen <= 0f ? "NEW  " : "GREW ")} {len,7:F1} nm long, {width,6:F2} nm wide  {key}");
            e.LoggedLen = Mathf.Max(len, 0.001f);
        }
    }

    /// <summary>Once a frame after drawing: every 10 s, the biggest shapes drawn in the last 10 s.</summary>
    internal static void EndFrame()
    {
        if (!On) return;
        float now = Time.unscaledTime;
        if (now < _nextDump) return;
        _nextDump = now + 10f;
        var list = new List<KeyValuePair<string, Entry>>();
        foreach (var kv in _entries) if (now - kv.Value.Last < 10f) list.Add(kv);
        if (list.Count == 0) return;
        list.Sort((x, y) => y.Value.Len.CompareTo(x.Value.Len));
        Write($"--- on screen in the last 10 s: {list.Count} shapes, biggest first ---");
        for (int i = 0; i < list.Count && i < 10; i++)
            Write($"      {list[i].Value.Len,7:F1} nm long, {list[i].Value.Width,6:F2} nm wide  {list[i].Key}");
        // keep only what is still drawn, so a shape that comes back is logged as new
        var stale = new List<string>();
        foreach (var kv in _entries) if (now - kv.Value.Last > 30f) stale.Add(kv.Key);
        foreach (string k in stale) _entries.Remove(k);
    }

    internal static void Forget() => _entries.Clear();

    private static void Write(string line)
    {
        try
        {
            if (_path == null)
            {
                _path = Path.Combine(Plugin.ModDirectory, "drawlog.txt");
                File.WriteAllText(_path, $"Sensor View draw log, started {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}{System.Environment.NewLine}");
            }
            _sb.Clear();
            _sb.Append(System.DateTime.Now.ToString("HH:mm:ss")).Append(" t").Append(GameTime.missionElapsedTime.ToString("F0")).Append("s  ").Append(line);
            File.AppendAllText(_path, _sb.ToString() + System.Environment.NewLine);
            _lines++;
        }
        catch (System.Exception ex) { Plugin.LogOnce("drawlog", ex); }
    }
}
