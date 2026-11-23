using System.Collections.Generic;
using AnchorChain;
using SeaPower;
using SensorView;
using UnityEngine;

// Example Sensor View modules (extension API 2 and 3). ThreatPanel: a panel in the top-right corner listing the weapons coming at the selected unit
// with their time to impact, a ring of a fixed pixel size round each of them, and the last few weapon ends. Not installed; it shows
// every v2 call (Settings, Frame, DrawScreen, OnEvent). DotTrails (API 3): takes over the trails, rows in the Etc tab, offers a preset.
// MadDiamonds (API 6): takes over only the MAD marks (cables.mad). All build against SensorView.dll as a separate mod would.

[ACPlugin("example.sensorview.threats", "Sensor View Threat Panel (example)", "1.0", after: new[] { "local.sensorview" })]
public class ThreatPanelEntry : IAnchorChainMod
{
    public void TriggerEntryPoint()
    {
        SensorViewApi.RegisterModule("example.threats", new ThreatPanel());
        SensorViewApi.RegisterModule("example.dottrails", new DotTrails());
        SensorViewApi.RegisterModule("example.terminalsarh", new TerminalSarh());
        SensorViewApi.RegisterModule("example.maddiamonds", new MadDiamonds());
        // a preset the user can save from the Mods tab (nothing changes until they load it)
        SensorViewApi.OfferPreset("example.dottrails", "Dotted trails, no wakes", "General|Display|WakeBubbles = false");
    }
}

public sealed class ThreatPanel : SensorViewModule
{
    public override string Name => "Threat panel (example)";
    public override string Description => "Weapons coming at the selected unit, with their time to impact.";

    private SensorViewSetting<bool> _rings;
    private SensorViewSetting<float> _ringPx;
    private SensorViewColour _colour;

    private readonly List<ObjectBase> _threats = new List<ObjectBase>();
    private readonly List<string> _ends = new List<string>();
    private ObjectBase _unit;

    public override void Settings(SensorViewSettings s)
    {
        _rings = s.Switch("Rings", "Rings round the weapons", true, "A ring of a fixed size round each weapon in the panel.");
        _ringPx = s.Slider("RingPixels", "Ring size (pixels)", 14f, 6f, 40f, 1f);
        _colour = s.Colour("Colour", "Panel colour", new Color(1f, 0.55f, 0.2f, 1f));
    }

    public override void Frame(SensorViewInfo info)
    {
        _unit = info.Selected;
        if (_unit == null) _threats.Clear();
        else info.WeaponsAimedAt(_unit, _threats);
    }

    public override void DrawScreen(SensorViewScreen screen)
    {
        if (_unit == null || (_threats.Count == 0 && _ends.Count == 0)) return;
        SensorViewInfo info = screen.Info;
        Color c = _colour.Value;
        float lh = screen.LineHeight;
        int lines = 1 + _threats.Count + _ends.Count;
        Rect r = screen.Panel(SensorViewCorner.TopRight, 260f, lines * lh + 8f);
        screen.Box(r, new Color(0f, 0f, 0f, 0.55f));
        screen.Outline(r, c);
        float y = r.y + 4f;
        screen.Text(r.x + 6f, y, $"At {_unit.name}: {_threats.Count}", c);
        y += lh;
        foreach (ObjectBase w in _threats)
        {
            float t = info.TimeToImpact(w);
            screen.Text(r.x + 12f, y, t >= 0f ? $"{w.name}  {Mathf.FloorToInt(t / 60f)}:{Mathf.FloorToInt(t % 60f):00}" : w.name, Color.white);
            y += lh;
            if (_rings.Value && info.DrawnAt(w, out Vector3 p) && screen.ToScreen(p, out Vector2 px)) screen.Ring(px.x, px.y, _ringPx.Value, c);
        }
        foreach (string e in _ends) { screen.Text(r.x + 12f, y, e, new Color(0.7f, 0.7f, 0.7f, 1f)); y += lh; }
    }

    public override void OnEvent(SensorViewEvent e)
    {
        if (e.Kind == SensorViewEventKind.MissionEnd) { _ends.Clear(); _threats.Clear(); _unit = null; return; }
        if (e.Kind != SensorViewEventKind.WeaponEnded || !_threats.Contains(e.Object)) return;
        _ends.Insert(0, e.Name + ": " + e.Reason);
        if (_ends.Count > 3) _ends.RemoveAt(3);
    }
}

/// <summary>API 3 example: takes over Sensor View's trails ("trails") and draws them as dots of a fixed pixel size.</summary>
public sealed class DotTrails : SensorViewModule
{
    public override int MinApi => 3;
    public override string Name => "Dotted trails (example)";
    public override string Description => "Draws the trails as dots instead of lines.";
    public override string[] Replaces => new[] { "trails" };

    private SensorViewSetting<float> _seconds, _dot;
    private readonly Dictionary<ObjectBase, List<Vector3>> _trails = new Dictionary<ObjectBase, List<Vector3>>();
    private float _last;

    public override void Settings(SensorViewSettings s)
    {
        s.InTab("Etc", "Dotted trails");
        _seconds = s.Slider("EverySeconds", "A dot every (real s)", 2f, 0.5f, 10f, 0.5f);
        _dot = s.Slider("DotPixels", "Dot size (pixels)", 2f, 1f, 6f, 0.5f);
    }

    public override void Frame(SensorViewInfo info)
    {
        if (!Owns("trails") || Time.unscaledTime - _last < _seconds.Value) return;
        _last = Time.unscaledTime;
        for (int i = 0; i < info.Count; i++)
        {
            if (info.DeadAt(i)) continue;
            ObjectBase o = info.ObjectAt(i);
            if (!_trails.TryGetValue(o, out List<Vector3> l)) _trails[o] = l = new List<Vector3>();
            l.Add(info.PositionAt(i));
            if (l.Count > 40) l.RemoveAt(0);
        }
    }

    public override void DrawScreen(SensorViewScreen screen)
    {
        if (!Owns("trails")) return;
        foreach (var kv in _trails)
        {
            if (!screen.Info.IsShown(kv.Key)) continue;
            Color c = screen.Info.InsiderAt(screen.Info.IndexOf(kv.Key)) ? screen.Info.Colour("Own") : screen.Info.Colour("Hostile");
            foreach (Vector3 p in kv.Value)
                if (screen.ToScreen(p, out Vector2 px)) screen.Box(new Rect(px.x - _dot.Value * 0.5f, px.y - _dot.Value * 0.5f, _dot.Value, _dot.Value), c);
        }
    }

    public override void OnEvent(SensorViewEvent e)
    {
        if (e.Kind == SensorViewEventKind.MissionEnd) _trails.Clear();
        else if (e.Kind == SensorViewEventKind.ContactLost) _trails.Remove(e.Object);
    }
}

/// <summary>
/// API 6 example (to-do 86): takes over only the MAD marks ("cables.mad") - Sensor View keeps drawing towed arrays, VDS, dipping
/// sonars and decoys. Draws a diamond and "MAD" on every shown unit that carries a working MAD (towed or fixed boom).
/// </summary>
public sealed class MadDiamonds : SensorViewModule
{
    public override int MinApi => 6;
    public override string Name => "MAD diamonds (example)";
    public override string Description => "Draws MAD as a diamond on the unit instead of Sensor View's MAD mark.";
    public override string[] Replaces => new[] { "cables.mad" };

    public override void DrawScreen(SensorViewScreen screen)
    {
        if (!Owns("cables.mad")) return;
        SensorViewInfo info = screen.Info;
        Color c = info.Colour("MadBird");
        for (int i = 0; i < info.Count; i++)
        {
            ObjectBase o = info.ObjectAt(i);
            if (o == null || info.DeadAt(i) || !info.InsiderAt(i) || o._obp?._sensorSystems == null) continue;
            bool mad = false;
            foreach (SensorSystem s in o._obp._sensorSystems) if (s is SensorSystemMAD m && m.CanProduceContacts) { mad = true; break; }
            if (!mad || !screen.ToScreen(info.PositionAt(i), out Vector2 p)) continue;
            const float r = 9f;
            screen.Line(p.x - r, p.y, p.x, p.y - r, c);
            screen.Line(p.x, p.y - r, p.x + r, p.y, c);
            screen.Line(p.x + r, p.y, p.x, p.y + r, c);
            screen.Line(p.x, p.y + r, p.x - r, p.y, c);
            screen.Text(p.x + r + 2f, p.y - 6f, "MAD", c);
        }
    }
}

/// <summary>
/// API 4 / 5 example (user's idea: "a mod making SARH illuminate only at terminal"): a truth provider - a radar lights a target only
/// while one of its semi-active missiles at that target is within the terminal range; and a display filter that tints the
/// semi-active receive cones.
/// </summary>
public sealed class TerminalSarh : SensorViewModule
{
    public override int MinApi => 5;
    public override string Name => "SARH lights only at terminal (example)";
    public override string Description => "Illuminator beams only once a semi-active missile is close to its target.";

    private SensorViewSetting<float> _terminalNm;
    private SensorViewColour _receive;

    public override void Settings(SensorViewSettings s)
    {
        _terminalNm = s.Slider("TerminalNm", "Terminal range (nm)", 5f, 1f, 30f, 0.5f, "Distance to the target where the dish starts lighting it.");
        _receive = s.Colour("ReceiveColour", "Receive cone colour", new Color(1f, 0.85f, 0.3f, 1f));
        _flat = s.Switch("FlatCones", "Flat (pyramid) receive cones", false, "API 5 cross-section: receive cones as a flat pyramid.");
        // API 5: a "?" on the last row - a ship's beam on a target, the terminal range round it
        s.Preview("Terminal illumination", "The dish lights the target only once a semi-active missile is inside the ring.", 20f, canvas =>
        {
            float u = canvas.UnitsPerNm;
            Vector3 ship = new Vector3(-8f * u, 0.2f, 0f), target = new Vector3(0f, 0.3f, 0f);
            canvas.Ring(new Vector3(0f, 0f, 0f), _terminalNm.Value, _receive.Value, 0.8f);
            canvas.Cone(ship, 0.02f, target, 0.05f, Color.green, 0.25f);
            canvas.Line(ship, new Vector3(ship.x, 0f, ship.z), Color.white, 0.5f);
        });
    }

    private SensorViewSetting<bool> _flat;
    private static readonly Vector2[] Pyramid = SensorViewApi.Rectangle(1f, 0.35f);

    public override Vector2[] CrossSection(SensorViewShape shape) =>
        _flat.Value && shape.Kind == SensorViewShapeKind.ReceiveCone ? Pyramid : null;

    public override bool? IsLighting(SensorSystemRadar radar, ObjectBase target)
    {
        bool sarh = false;
        float terminal = _terminalNm.Value * SensorViewApi.Info.UnitsPerNm;
        foreach (ObjectBase o in radar._associatedWeapons)
        {
            if (!(o is Missile m) || m.CurrentIntendedTargetObject != target || m._seeker == null
                || m._seeker._guidanceType != AmmunitionParameters.GuidanceType.SemiActiveRadarHoming) continue;
            sarh = true;
            if ((m.transform.position - target.transform.position).magnitude <= terminal) return true;
        }
        return sarh ? false : (bool?)null;   // no semi-active missile on it: not this module's question
    }

    public override void FilterShape(SensorViewShape shape)
    {
        if (shape.Kind == SensorViewShapeKind.ReceiveCone) shape.Color = _receive.Value;
    }
}
