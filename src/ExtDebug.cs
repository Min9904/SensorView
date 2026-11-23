using System.Collections.Generic;
using UnityEngine;

namespace SensorView;

/// <summary>
/// To-do 80: the extension debug view ([Debug] ExtensionDebug, Etc / Debug). While on, everything an extension draws on the world
/// canvas or the screen is drawn in that extension's own colour (alpha kept), its name and average draw time sit at the first point
/// it drew this frame, label lines it added or changed take its colour, and a top-left panel lists every registered extension with
/// its colour, time (average / worst), shapes, label lines and why it is off. Costs nothing while off (Drawing stays null).
/// </summary>
internal static class ExtDebug
{
    internal static bool On => Plugin.ExtensionDebug != null && Plugin.ExtensionDebug.Value;

    /// <summary>The extension whose Draw / DrawScreen is running right now (only set while the debug view is on).</summary>
    internal static Extensions.Entry Drawing;

    /// <summary>A distinct colour per registration order (golden-ratio hue steps).</summary>
    internal static Color TintFor(int index) => Color.HSVToRGB((0.13f + index * 0.618034f) % 1f, 0.75f, 1f);

    /// <summary>World canvas colour: the drawing extension's tint with the asked alpha; counts the shape and keeps its first point.</summary>
    internal static Color Col(Color c, Vector3 at, bool count = true)
    {
        Extensions.Entry e = Drawing;
        if (e == null) return c;
        if (count) e.Shapes++;
        if (!e.HasMark) { e.HasMark = true; e.Mark = at; }
        return new Color(e.Tint.r, e.Tint.g, e.Tint.b, c.a);
    }

    internal static Color ScreenCol(Color c)
    {
        Extensions.Entry e = Drawing;
        return e == null ? c : new Color(e.Tint.r, e.Tint.g, e.Tint.b, c.a);
    }

    // ---- labels: lines an extension added or changed take its colour ----

    private static readonly List<string> _before = new List<string>();

    internal static void BeforeLabel(LabelLines lines, int start)
    {
        _before.Clear();
        for (int i = start; i < lines.Count; i++) _before.Add(lines[i].text);
    }

    internal static void AfterLabel(Extensions.Entry e, LabelLines lines, int start)
    {
        bool any = false;
        for (int i = start; i < lines.Count; i++)
        {
            string t = lines[i].text;
            if (_before.Contains(t)) continue;
            lines[i] = (t, new Color(e.Tint.r, e.Tint.g, e.Tint.b, lines[i].col.a));
            any = true;
        }
        if (any || lines.Count - start != _before.Count) e.Labels++;
    }

    // ---- world: name + time at each extension's first point ----

    internal static void Marks(IReadOnlyList<Extensions.Entry> list)
    {
        foreach (Extensions.Entry e in list)
            if (e.HasMark) Scene.Notes.Add((e.Mark, S.ExtDbgMark.F(e.Name ?? e.Id, e.AvgMs.ToString("F2")), e.Tint));
    }

    // ---- screen: the list ----

    private static readonly List<(string text, Color col, Color swatch)> _rows = new List<(string, Color, Color)>();

    internal static void Panel(SensorViewScreen screen, IReadOnlyList<Extensions.Entry> list)
    {
        _rows.Clear();
        double total = Extensions.TotalMs(out _, out _);
        _rows.Add((S.ExtDbgTitle.F(list.Count, total.ToString("F2")), Color.white, Color.clear));
        foreach (Extensions.Entry e in list)
        {
            string state = e.Refused != null ? S.ExtDbgRefused.T
                : e.Off ? S.ExtDbgError.F(e.Error ?? "?")
                : !e.Runs ? S.ExtDbgOff.T
                : S.ExtDbgRuns.F(e.AvgMs.ToString("F2"), e.WorstMs.ToString("F1"), e.Shapes, e.LastLabels);
            _rows.Add(((e.Name ?? e.Id) + (e.Core ? " *" : "") + "  " + state, e.Runs ? Color.white : new Color(1f, 0.55f, 0.45f), e.Tint));
        }
        _rows.Add((S.ExtDbgFoot.T, new Color(0.75f, 0.75f, 0.75f), Color.clear));

        float lh = screen.LineHeight, sw = lh - 4f, w = 0f;
        foreach (var r in _rows) w = Mathf.Max(w, screen.Measure(r.text));
        w = Mathf.Min(w + sw + 22f, screen.Width * 0.6f);
        Rect box = screen.Panel(SensorViewCorner.TopLeft, w, _rows.Count * lh + 10f);
        TextGL.Box(box, new Color(0f, 0f, 0f, 0.6f));
        float y = box.y + 5f;
        foreach (var r in _rows)
        {
            float x = box.x + 6f;
            if (r.swatch.a > 0f) TextGL.Box(new Rect(x, y + 2f, sw, sw), r.swatch);
            TextGL.Add(x + sw + 6f, y, r.text, r.col);
            y += lh;
        }
    }
}

internal static partial class S
{
    internal static readonly TextKey ExtDbgMark = new TextKey("extdbg.mark", "{0} {1} ms", "extension debug view, at its drawing; {0} = extension, {1} = ms a frame");
    internal static readonly TextKey ExtDbgTitle = new TextKey("extdbg.title", "Extension debug: {0} registered, {1} ms a frame", "{0} = count, {1} = total ms");
    internal static readonly TextKey ExtDbgRuns = new TextKey("extdbg.runs", "{0} ms (worst {1}), {2} shapes, {3} label lines", "{0} avg ms, {1} worst ms, {2} shapes drawn, {3} label lines changed");
    internal static readonly TextKey ExtDbgOff = new TextKey("extdbg.off", "switched off (Mods tab)");
    internal static readonly TextKey ExtDbgRefused = new TextKey("extdbg.refused", "not loaded (needs a newer Sensor View)");
    internal static readonly TextKey ExtDbgError = new TextKey("extdbg.error", "off after an error: {0}", "{0} = the error");
    internal static readonly TextKey ExtDbgFoot = new TextKey("extdbg.foot", "* = Sensor View's own feature. Off: Etc / Debug");

    internal static readonly TextKey DbgCardTitle = new TextKey("dbg.card", "Debug status");
    internal static readonly TextKey DbgDraw = new TextKey("dbg.draw", "Sensor View draws in {0} ms a frame (average)", "{0} = ms");
    internal static readonly TextKey DbgExt = new TextKey("dbg.ext", "Extensions: {0} ms a frame, {1} running, {2} off; slowest {3}", "{0} ms, {1} running, {2} off, {3} = slowest id");
    internal static readonly TextKey DbgGameOk = new TextKey("dbg.game.ok", "Game check: everything found");
    internal static readonly TextKey DbgGameBad = new TextKey("dbg.game.bad", "Game check: {0} features off, {1} patches failed", "{0}, {1} = counts");
    internal static readonly TextKey DbgProblems = new TextKey("dbg.problems", "Problems: {0} (the box at the top of this tab)", "{0} = count");
    internal static readonly TextKey DbgFiles = new TextKey("dbg.files", "Files: performance line in BepInEx/LogOutput.log; drawlog.txt and debug/ (state files) beside the dll");
    internal static readonly TextKey DbgShowProblems = new TextKey("dbg.show_problems", "Show problems");
    internal static readonly TextKey DbgResetWorst = new TextKey("dbg.reset_worst", "Reset worst times");
}
