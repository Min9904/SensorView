using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using SeaPower;
using UnityEngine;

namespace SensorView;

// Extension API v2 (to-do 74, stage 1; user 2026-11-03: "next time adding in features gonna be lego"). A module is one brick: it
// overrides only the calls it needs. New calls are only ever added to SensorViewModule as virtual methods with an empty body, so a
// module built against an older Sensor View keeps loading (an interface would break every old module on each addition).
// See EXTENSIONS.md (section 3) and DESIGN-extensions-v2.md.

/// <summary>
/// One brick of Sensor View: register it with <see cref="SensorViewApi.RegisterModule"/>. Override what you need; every call is
/// optional, runs only while the view is on (except the mission events) and its own switch in the options menu's Mods tab is on.
/// A call that throws switches the module off until the game restarts (the error is in LogOutput.log and the Mods tab).
/// </summary>
public abstract class SensorViewModule : ISensorViewExtension
{
    /// <summary>The lowest Sensor View API version this module needs (<see cref="SensorViewApi.ApiVersion"/>); a newer one than the
    /// installed Sensor View has is not loaded and the Mods tab says why.</summary>
    public virtual int MinApi => 2;

    /// <summary>The name shown in the Mods tab (default: the id it was registered with).</summary>
    public virtual string Name => null;

    /// <summary>One line under its name in the Mods tab: what it adds.</summary>
    public virtual string Description => null;

    /// <summary>
    /// API 3: Sensor View features this module draws instead (ids: <see cref="SensorViewApi.FeatureIds"/>, e.g. "beams", "trails").
    /// While the module runs and owns one, Sensor View's own drawing of it is off and its menu rows show "handled by" this module.
    /// Several modules on one feature: the user picks in the Mods tab (default: the first in load order). Draw your version only
    /// while <see cref="Owns"/> says so.
    /// </summary>
    public virtual string[] Replaces => null;

    /// <summary>API 3: this module draws that feature now (it claims it, runs, and the user's choice or the load order gave it to it).</summary>
    public bool Owns(string feature) => Id != null && string.Equals(SensorViewApi.FeatureOwner(feature), Id, StringComparison.OrdinalIgnoreCase);

    /// <summary>The id it was registered with (null before).</summary>
    public string Id { get; internal set; }

    /// <summary>Once, when registered: declare the module's menu rows (switches, sliders, colours, choices) and keep what they
    /// return to read their values. They are saved in SensorViewExtensions.cfg, section [ext.&lt;id&gt;].</summary>
    public virtual void Settings(SensorViewSettings settings) { }

    /// <summary>Once a frame after the view has collected what it shows, before it draws: work out what you will draw.</summary>
    public virtual void Frame(SensorViewInfo info) { }

    /// <summary>Each label the view draws (units, weapons, end markers): change or add lines.</summary>
    public virtual void Label(SensorViewLabel label) { }

    /// <summary>Once a frame after the view's own world drawing: shapes in the world (lines, rings, cones, notes).</summary>
    public virtual void Draw(SensorViewCanvas canvas) { }

    /// <summary>Once a frame after the labels: drawing in screen pixels (text, boxes, lines, rings; corner panels).</summary>
    public virtual void DrawScreen(SensorViewScreen screen) { }

    /// <summary>Mission start / end, a contact appearing in or leaving the view, a weapon ending (with the end marker's reason).</summary>
    public virtual void OnEvent(SensorViewEvent e) { }

    // ---- API 4: truth providers - answer the questions the view asks (null = no answer: the next module, then the game's own) ----
    // Asked in load order; the first answer that is not null wins. The view still decides what the player may see (fair mode):
    // these say what is true, not what is drawn. Keep them cheap - answers are cached for the frame.

    /// <summary>Is this radar lighting (illuminating / tracking for a missile) this target now? true draws its beam on it.</summary>
    public virtual bool? IsLighting(SensorSystemRadar radar, ObjectBase target) => null;

    /// <summary>Which radar illuminates this semi-active missile, and on what (true = that one, false = none).</summary>
    public virtual bool? Illuminator(WeaponBase missile, out SensorSystemRadar radar, out ObjectBase target)
    {
        radar = null;
        target = null;
        return null;
    }

    /// <summary>Is this weapon's seeker tracking its target now (false: coasting / memory / lost - no cone onto the target)?</summary>
    public virtual bool? SeekerTracking(WeaponBase weapon) => null;

    /// <summary>The weapon's guidance state for its label ("SARH track", "coast / notch (4s)" - "what / why" = not tracking).</summary>
    public virtual string GuidanceState(WeaponBase weapon) => null;

    /// <summary>
    /// API 11: a symbol for the label styles Symbols and Symbols only, in place of the word GuidanceState gave: how the weapon is guided on its way (a satellite link). What Sensor View knows of
    /// its seeker then stands after it. null: the word. An outline in pixels, 16 wide and 13 high, from the top left: "S1.5:x y x y ..." a line of that width, "F:..." a filled area; "/" between
    /// parts, ";" between shapes. Return the same text each time.
    /// </summary>
    public virtual string GuidanceSymbol(WeaponBase weapon, string state) => null;

    /// <summary>Does this radar only carry a datalink (no beam on targets, only the line to its missiles)? A radio-command link from
    /// such a system is drawn as a datalink line too (e.g. a mod's satellite stand-in).</summary>
    public virtual bool? DatalinkOnly(SensorSystemRadar radar) => null;

    // ---- API 14 (2026-12-24): things other mods add that the game has no kind of its own for ----

    /// <summary>API 14: is this countermeasure (the game's object may be a chaff cloud) a decoy that flies by itself? It then has a symbol, its model and a trail, not only the game's chaff effect.</summary>
    public virtual bool? FlyingDecoy(WeaponBase countermeasure) => null;

    /// <summary>API 14: are this ammunition's rounds a laser's? Drawn as one beam from the gun to where it aims, not as shells. Asked once for each kind.</summary>
    public virtual bool? LaserRounds(AmmunitionParameters ammunition) => null;

    /// <summary>API 14: has this missile let go everything it carried (warheads of their own)? What is left of it gets no end mark.</summary>
    public virtual bool? SpentCarrier(WeaponBase weapon) => null;

    /// <summary>API 14: how this missile leaves a ship or a launcher on land when a mod steers its first seconds; null: as the game does. For flights worked out ahead (the map's planned attack).</summary>
    public virtual SensorViewLaunch LaunchControl(AmmunitionParameters ammunition) => null;

    // ---- API 8 (2026-11-09): what the guidance mods' support moved out of Sensor View needed (to-do: mod-mods) ----

    /// <summary>The colour of this weapon's guidance state line (the text GuidanceState gave); null = the label's own colour.</summary>
    public virtual Color? GuidanceColour(WeaponBase weapon, string state) => null;

    /// <summary>The seeker has this target in its Doppler notch now (the view rings the target and labels it "Notching").</summary>
    public virtual bool? Notching(WeaponBase weapon, out ObjectBase target)
    {
        target = null;
        return null;
    }

    /// <summary>A searching seeker looks this way now with a beam this wide (degrees): drawn as the narrow beam inside its search cone.</summary>
    public virtual bool? SeekerLook(WeaponBase weapon, out Vector3 direction, out float beamDegrees)
    {
        direction = default;
        beamDegrees = 0f;
        return null;
    }

    /// <summary>Why the seeker has lost its track now ("notch", "clutter", "jamming" ...): written on the end marker if it ends so.</summary>
    public virtual string LossCause(WeaponBase weapon) => null;

    /// <summary>A chaff cloud's strength (0..1) and spread (1-sigma, metres) at this age: its drawn size and fading.</summary>
    public virtual bool? ChaffState(WeaponBase chaff, float ageSeconds, out float strength, out float spreadMetres)
    {
        strength = 0f;
        spreadMetres = 0f;
        return null;
    }

    // ---- API 4: display filter - cosmetic, after the view has decided to draw a shape ----

    /// <summary>A beam, cone or link about to be drawn: set Hidden, or change Color / Opacity. Does not change what is true.</summary>
    public virtual void FilterShape(SensorViewShape shape) { }

    // ---- API 5: cross-sections ----

    /// <summary>
    /// The outline of a beam or cone across its axis, or null = round (the next module, then Sensor View's circle). Points in order
    /// round the axis, in units of the cone's own radius: x across (level), y up - e.g. SensorViewApi.Rectangle(1f, 0.4f) for a
    /// pyramid from a seeker 2.5 times wider than tall. It must surround the axis (every ray from the middle meets it once). Return
    /// the same array each time for the same shape: it is resampled once per array. A shaped cone has flat ends; every cut (the sea,
    /// the sea-skimmer strip, the surface fan's ceiling) still applies. Kinds: RadarBeam, CiwsBeam, CommandBeam, TrackingCone,
    /// SearchCone, ReceiveCone (links are lines and have none).
    /// </summary>
    public virtual Vector2[] CrossSection(SensorViewShape shape) => null;
}

/// <summary>The kinds of shape a display filter is shown (API 4).</summary>
public enum SensorViewShapeKind
{
    /// <summary>A radar's beam on a target (illuminator, fire control).</summary>
    RadarBeam,
    /// <summary>A CIWS radar's beam on what it shoots at.</summary>
    CiwsBeam,
    /// <summary>A radar's beam on its own radio-command missile (or one it tracks via TrackViaMissile).</summary>
    CommandBeam,
    /// <summary>A seeker's cone onto what it tracks (active / passive / home-on-jam).</summary>
    TrackingCone,
    /// <summary>A seeker's search cone (nothing tracked).</summary>
    SearchCone,
    /// <summary>A semi-active seeker's receive cone, from the lit target into the seeker.</summary>
    ReceiveCone,
    /// <summary>The dashed datalink line to a missile (radio command: RadioCommand).</summary>
    Datalink,
    /// <summary>A wire-guided weapon's wire.</summary>
    Wire,
    /// <summary>The dashed radio-command line from the guiding unit to its missile (added 2026-12-16, after Wire: older values unchanged).</summary>
    RadioCommand,
}

/// <summary>One shape before it is drawn (one object reused for every shape: read it in FilterShape, keep nothing).</summary>
public sealed class SensorViewShape
{
    public SensorViewShapeKind Kind { get; internal set; }
    /// <summary>The unit whose radar it comes from, or the weapon (cones, links).</summary>
    public ObjectBase From { get; internal set; }
    /// <summary>The weapon it belongs to (cones, links, command beams), else null.</summary>
    public WeaponBase Weapon { get; internal set; }
    /// <summary>What it points at (may be null: a search cone).</summary>
    public ObjectBase Target { get; internal set; }
    /// <summary>The radar it comes from (beams), else null.</summary>
    public SensorSystem Radar { get; internal set; }
    public Color Color { get; set; }
    /// <summary>0..1, the shape's fill or line opacity.</summary>
    public float Opacity { get; set; }
    public bool Hidden { get; set; }
    public SensorViewInfo Info => SensorViewApi.Info;
}

public enum SensorViewEventKind
{
    /// <summary>A mission has loaded (Sensor View's files are read again just before).</summary>
    MissionStart,
    /// <summary>The mission is gone: forget everything you keep per unit.</summary>
    MissionEnd,
    /// <summary>Something started being shown by the view (Object; Position = where it is drawn).</summary>
    ContactAppeared,
    /// <summary>Something is no longer shown (Object may already be a destroyed Unity object: test it with ReferenceEquals).</summary>
    ContactLost,
    /// <summary>A weapon the view showed has ended: Object (may be destroyed), Position, Name and Reason as on its end marker.</summary>
    WeaponEnded,
}

/// <summary>One event (the same object is reused for every event: copy what you keep).</summary>
public sealed class SensorViewEvent
{
    public SensorViewEventKind Kind { get; internal set; }
    public ObjectBase Object { get; internal set; }
    public Vector3 Position { get; internal set; }
    /// <summary>WeaponEnded: its name as shown.</summary>
    public string Name { get; internal set; }
    /// <summary>WeaponEnded: why it ended, as on its end marker ("shot down by ...", "hit the sea", ...).</summary>
    public string Reason { get; internal set; }
    /// <summary>Own side or Show all units: its inside state may be shown.</summary>
    public bool Insider { get; internal set; }
    public SensorViewInfo Info => SensorViewApi.Info;
}

/// <summary>
/// What Sensor View knows this frame, read-only and fair-mode safe: everything here is what the player may see. Positions are where
/// the view draws a thing (a track's estimate in fair mode, never a hidden true position); a weapon's inner state (target, time to
/// impact, guidance) is given only for an insider weapon (own side, or Show all units on). Answers are worked out once a frame and
/// cached, so asking often is cheap.
/// </summary>
public sealed class SensorViewInfo
{
    internal SensorViewInfo() { }

    // ---- the view ----

    public Camera Camera => Runner.ViewCamera;
    /// <summary>The sensor view is on (Draw / Frame calls only come while it is).</summary>
    public bool ViewOn => Runner.On;
    /// <summary>The Mode tab's "Show all units" (off = fair mode).</summary>
    public bool ShowAllUnits => Plugin.AllUnits;
    public bool FullMode => Plugin.Full;
    /// <summary>Deprecated in API 8 (ExtendedGuidance support is the addon "Sensor View - ExtendedGuidance" now; goes in API 10):
    /// ExtendedGuidance's Harmony patches are in.</summary>
    public bool HasExtendedGuidance
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        get
        {
            Problems.Deprecated("SensorViewInfo.HasExtendedGuidance", System.Reflection.Assembly.GetCallingAssembly());
            try { return HarmonyLib.Harmony.HasAnyPatches("euromod.extended-guidance"); } catch { return false; }
        }
    }
    public float UnitsPerNm => Runner.UnitsPerNm;
    /// <summary>Metres in one Unity unit (internal only: show the player feet, nautical miles, knots).</summary>
    public float MetersPerUnit => (float)Runner.MetersPerUnit;
    /// <summary>Distance in nautical miles between two world points.</summary>
    public float Nm(Vector3 a, Vector3 b) => (a - b).magnitude / Runner.UnitsPerNm;
    /// <summary>A height above the sea in feet (world y).</summary>
    public float Feet(float worldY) => worldY * (float)Runner.MetersPerUnit * 3.28084f;

    /// <summary>The game's selected unit (or null).</summary>
    public ObjectBase Selected => Runner.ActiveObject;
    /// <summary>What the camera follows (a unit or a weapon; else the selected unit).</summary>
    public ObjectBase Followed => Runner.Spectated;

    // ---- what is shown ----

    /// <summary>The things the view shows this frame (after its filters and fair-mode rules).</summary>
    public int Count => Runner.Contacts.Count;
    public ObjectBase ObjectAt(int i) => Runner.Contacts[i].Obj;
    public Vector3 PositionAt(int i) => Runner.Contacts[i].Pos;
    public bool InsiderAt(int i) => Runner.Contacts[i].Own || ViewRules.Systems;
    public bool DeadAt(int i) => Runner.Contacts[i].Dead;
    public bool IsWeaponAt(int i) => Runner.Contacts[i].IsWeapon;
    /// <summary>Domain: 0 surface / ground, 1 air, 2 under water.</summary>
    public int DomainAt(int i) => Runner.Contacts[i].Domain;
    /// <summary>Own side (the player's taskforce).</summary>
    public bool OwnAt(int i) => Runner.Contacts[i].Own;

    /// <summary>Its index in this frame's list, or -1 when the view does not show it.</summary>
    public int IndexOf(ObjectBase o)
    {
        if (ReferenceEquals(o, null)) return -1;
        Index();
        return _index.TryGetValue(o, out int i) ? i : -1;
    }

    public bool IsShown(ObjectBase o) => IndexOf(o) >= 0;

    /// <summary>Where the view draws it this frame; false when it is not shown.</summary>
    public bool DrawnAt(ObjectBase o, out Vector3 pos)
    {
        int i = IndexOf(o);
        pos = i >= 0 ? Runner.Contacts[i].Pos : default;
        return i >= 0;
    }

    /// <summary>Own side, or Show all units on: its inside state may be shown.</summary>
    public bool Insider(ObjectBase o)
    {
        if (ViewRules.Systems) return true;
        if (ReferenceEquals(o, null) || o == null) return false;
        return o._taskforce == Globals._playerTaskforce;
    }

    // ---- weapons ----

    /// <summary>
    /// What a weapon is going for (its intended target, else what its seeker holds), or null. For an insider weapon always; for any
    /// other shown weapon only when that target is one of your side's units (the view's "Weapons at us" rule: you know it is coming
    /// at you, not where else it goes).
    /// </summary>
    public ObjectBase TargetOf(ObjectBase weapon)
    {
        if (!(weapon is WeaponBase w) || w == null) return null;
        ObjectBase t = w.CurrentIntendedTargetObject;
        if (t is WakeBubble bubble) t = bubble._launchPlatform;
        if (t == null || t.IsDestroyed) t = w._seeker?._lockedOnTarget;
        if (t == null || t.IsDestroyed) return null;
        if (Insider(w)) return t;
        return t._taskforce == Globals._playerTaskforce && IsShown(w) ? t : null;
    }

    /// <summary>The shown weapons going for this target, as far as you may know (see TargetOf; into the list, cleared first); how many.</summary>
    public int WeaponsAimedAt(ObjectBase target, List<ObjectBase> into)
    {
        into?.Clear();
        if (ReferenceEquals(target, null)) return 0;
        Aimed();
        if (!_aimed.TryGetValue(target, out List<ObjectBase> l)) return 0;
        into?.AddRange(l);
        return l.Count;
    }

    /// <summary>
    /// Seconds until a shown weapon reaches its target or aim point at its speed now; below 0 = not known. An insider weapon from its
    /// own state; another side's weapon only when it comes at your units (TargetOf), from where the view draws its track.
    /// </summary>
    public float TimeToImpact(ObjectBase weapon)
    {
        if (!(weapon is WeaponBase w) || w == null) return -1f;
        Frame();
        if (_eta.TryGetValue(w, out float s)) return s;
        s = -1f;
        int i = IndexOf(w);
        bool insider = Insider(w);
        if (i >= 0 && (insider || TargetOf(w) != null))
        {
            Vector3 pos = insider ? w.transform.position : Runner.Contacts[i].Pos, vel = Runner.Contacts[i].Vel;
            float speed = vel.magnitude;
            Vector3 goal = default;
            bool have;
            if (w is Torpedo)
            {
                ObjectBase t = TargetOf(w);
                have = t != null;
                if (have) goal = t.transform.position;
                else have = Scene.AimPoint(w, out goal);
            }
            else if (insider) have = Runner.StageReference(w, out goal) && Vector3.Dot(goal - pos, vel) > 0f;
            else
            {
                ObjectBase t = TargetOf(w);
                have = t != null && Vector3.Dot(t.transform.position - pos, vel) > 0f;
                if (have) goal = t.transform.position;
            }
            if (have && speed > 1e-4f) s = (goal - pos).magnitude / speed;
        }
        _eta[w] = s;
        return s;
    }

    /// <summary>The guidance state line of an insider weapon (a truth provider's, e.g. the ExtendedGuidance addon's "SARH track"), or null.</summary>
    public string Guidance(ObjectBase weapon) => weapon is WeaponBase w && w != null && Insider(w) ? Truth.GuidanceState(w) : null;

    /// <summary>The unit is beaming a radar missile now (the view's "Notching" flag; only for missiles you may know about).</summary>
    public bool Notching(ObjectBase unit) => Truth.NotchingNow(unit);

    // ---- illumination (the beams the view drew last) ----

    /// <summary>The units whose radar the view shows lighting this target (into the list, cleared first); how many.</summary>
    public int IlluminatedBy(ObjectBase target, List<ObjectBase> into)
    {
        into?.Clear();
        int n = 0;
        foreach (var (radar, t) in Scene.Illuminated)
        {
            if (!ReferenceEquals(t, target) || radar?._baseObject == null) continue;
            into?.Add(radar._baseObject);
            n++;
        }
        return n;
    }

    /// <summary>The first target the view shows this unit's radars lighting, or null.</summary>
    public ObjectBase Illuminating(ObjectBase unit)
    {
        foreach (var (radar, t) in Scene.Illuminated)
            if (radar != null && ReferenceEquals(radar._baseObject, unit)) return t;
        return null;
    }

    // ---- colours ----

    /// <summary>A Sensor View colour by its SensorViewColors.cfg key (e.g. "Hostile", "Radar", "InfraredSeeker"); magenta when there is none.</summary>
    public Color Colour(string key)
    {
        ConfigEntry<string> e = Style.EntryNamed(key);
        if (e == null) return Color.magenta;
        return Hex.Cached(e.Value, Color.magenta);
    }

    // ---- the per-frame cache ----

    private int _frame = -1, _indexFrame = -1, _aimedFrame = -1;
    private readonly Dictionary<ObjectBase, int> _index = new Dictionary<ObjectBase, int>();
    private readonly Dictionary<ObjectBase, List<ObjectBase>> _aimed = new Dictionary<ObjectBase, List<ObjectBase>>();
    private readonly Stack<List<ObjectBase>> _spare = new Stack<List<ObjectBase>>();
    private readonly Dictionary<WeaponBase, float> _eta = new Dictionary<WeaponBase, float>();

    /// <summary>A new frame (or a new contact list) drops the answers cached for the last one.</summary>
    private void Frame()
    {
        int f = Runner.CollectFrame;
        if (f == _frame) return;
        _frame = f;
        _eta.Clear();
    }

    private void Index()
    {
        int f = Runner.CollectFrame;
        if (f == _indexFrame) return;
        _indexFrame = f;
        _index.Clear();
        List<Contact> cs = Runner.Contacts;
        for (int i = 0; i < cs.Count; i++)
            if (!ReferenceEquals(cs[i].Obj, null) && !_index.ContainsKey(cs[i].Obj)) _index[cs[i].Obj] = i;
    }

    private void Aimed()
    {
        int f = Runner.CollectFrame;
        if (f == _aimedFrame) return;
        _aimedFrame = f;
        foreach (List<ObjectBase> l in _aimed.Values) { l.Clear(); _spare.Push(l); }
        _aimed.Clear();
        List<Contact> cs = Runner.Contacts;
        for (int i = 0; i < cs.Count; i++)
        {
            if (!cs[i].IsWeapon) continue;
            ObjectBase t = TargetOf(cs[i].Obj);
            if (t == null) continue;
            if (!_aimed.TryGetValue(t, out List<ObjectBase> l)) _aimed[t] = l = _spare.Count > 0 ? _spare.Pop() : new List<ObjectBase>();
            l.Add(cs[i].Obj);
        }
    }

    internal void Forget()
    {
        _frame = _indexFrame = _aimedFrame = -1;
        _index.Clear();
        _aimed.Clear();
        _spare.Clear();
        _eta.Clear();
    }
}

/// <summary>API 14: a missile's first seconds as a mod steers them (SensorViewModule.LaunchControl): straight along the launch axis, a turn on the spot, then its own flight.</summary>
public sealed class SensorViewLaunch
{
    /// <summary>Thrown out without its motor, which starts after the turn / only for the straight part.</summary>
    public bool Soft, EjectFirst;
    /// <summary>With its motor on it keeps its old way while it turns (else it always moves where its nose points).</summary>
    public bool KeepsMomentum;
    /// <summary>Metres along the launch axis before it turns; metres a second it is thrown out with.</summary>
    public float Clearance, EjectionSpeed;
    /// <summary>Degrees a second; degrees from its new direction at which the turn is over.</summary>
    public float TurnRate = 180f, Tolerance = 3f;
    /// <summary>The nose's angle over the horizon to turn to / to add to the launch angle; both null: where its own flight goes.</summary>
    public float? FixedPitch, RelativePitch;
    /// <summary>Seconds: blending into its own flight; the longest straight part and turn together.</summary>
    public float Handoff, MaxSeconds = 3f;
    /// <summary>It stops climbing after the turn, within so many seconds.</summary>
    public bool StopsClimb;
    public float StopSeconds;
    /// <summary>The game's own straight first part falls away.</summary>
    public bool ReplacesStraight = true;
}

public enum SensorViewCorner { TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>
/// Drawing in screen pixels (x from the left, y from the top of the game's image), over the world and the labels, under the game's
/// own windows. Sizes stay the same at any zoom: rings round a unit, threat boxes, panels. Use <see cref="Panel"/> for a box in a
/// corner so two modules never draw over each other or over Sensor View's button.
/// </summary>
public sealed class SensorViewScreen
{
    internal SensorViewScreen() { }

    public SensorViewInfo Info => SensorViewApi.Info;
    public float Width => TextGL.Width;
    public float Height => TextGL.Height;
    /// <summary>The height of one text line in pixels.</summary>
    public float LineHeight => TextGL.Size + 3f;

    public float Measure(string text) => string.IsNullOrEmpty(text) ? 0f : TextGL.Measure(text);

    /// <summary>Text with its top-left corner at (x, y).</summary>
    public void Text(float x, float y, string text, Color color, bool shadow = true) => TextGL.Add(x, y, Tx.Replace(text), ExtDebug.ScreenCol(color), shadow);

    public void Box(Rect r, Color color) => TextGL.Box(r, ExtDebug.ScreenCol(color));

    public void Line(float x1, float y1, float x2, float y2, Color color) => TextGL.Line(x1, y1, x2, y2, ExtDebug.ScreenCol(color));

    public void Outline(Rect r, Color color)
    {
        color = ExtDebug.ScreenCol(color);
        TextGL.Line(r.xMin, r.yMin, r.xMax, r.yMin, color);
        TextGL.Line(r.xMax, r.yMin, r.xMax, r.yMax, color);
        TextGL.Line(r.xMax, r.yMax, r.xMin, r.yMax, color);
        TextGL.Line(r.xMin, r.yMax, r.xMin, r.yMin, color);
    }

    /// <summary>A circle of a fixed pixel radius.</summary>
    public void Ring(float cx, float cy, float radius, Color color, int segments = 32)
    {
        color = ExtDebug.ScreenCol(color);
        segments = Mathf.Clamp(segments, 6, 128);
        float px = cx + radius, py = cy;
        for (int k = 1; k <= segments; k++)
        {
            float a = k * Mathf.PI * 2f / segments;
            float x = cx + Mathf.Cos(a) * radius, y = cy + Mathf.Sin(a) * radius;
            TextGL.Line(px, py, x, y, color);
            px = x; py = y;
        }
    }

    /// <summary>A world point on the screen; false when it is behind the camera.</summary>
    public bool ToScreen(Vector3 world, out Vector2 px)
    {
        px = default;
        Camera cam = Runner.ViewCamera;
        if (cam == null) return false;
        Vector3 s = cam.WorldToScreenPoint(world);
        if (s.z <= 0f) return false;
        px = new Vector2(s.x, TextGL.Height - s.y);
        return true;
    }

    /// <summary>Where the i-th shown thing is on the screen (see <see cref="SensorViewInfo.PositionAt"/>).</summary>
    public bool At(int i, out Vector2 px) => ToScreen(Runner.Contacts[i].Pos, out px);

    /// <summary>
    /// Space for a box in a corner, below / above the boxes other modules took this frame (top-right starts under Sensor View's
    /// button). Returns the box's rectangle; draw it yourself (e.g. Box + Outline + Text).
    /// </summary>
    public Rect Panel(SensorViewCorner corner, float width, float height)
    {
        const float m = 8f, gap = 6f;
        width = Mathf.Max(1f, width);
        height = Mathf.Max(1f, height);
        Rect r;
        switch (corner)
        {
            case SensorViewCorner.TopRight:
                r = new Rect(Width - m - width, Mathf.Max(m, Runner.ControlsBottom + gap) + _used[1], width, height);
                _used[1] += height + gap;
                break;
            case SensorViewCorner.BottomLeft:
                r = new Rect(m, Height - m - height - _used[2], width, height);
                _used[2] += height + gap;
                break;
            case SensorViewCorner.BottomRight:
                r = new Rect(Width - m - width, Height - m - height - _used[3], width, height);
                _used[3] += height + gap;
                break;
            default:
                r = new Rect(m, m + _used[0], width, height);
                _used[0] += height + gap;
                break;
        }
        return r;
    }

    private readonly float[] _used = new float[4];

    internal void Begin() { for (int i = 0; i < 4; i++) _used[i] = 0f; }
}

/// <summary>A module's saved setting (a row in the Mods tab).</summary>
public sealed class SensorViewSetting<T>
{
    internal ConfigEntry<T> Entry;

    public T Value
    {
        get
        {
            if (Follows != null && Follows.Value) try { return Live(); } catch (Exception e) { Plugin.LogOnce("follow-" + Entry.Definition.Key, e); }
            return Entry.Value;
        }
        set { if (Follows != null) Follows.Value = false; Entry.Value = value; }
    }

    internal ConfigEntry<bool> Follows;
    internal Func<T> Live;
    /// <summary>API 15: it takes Sensor View's value now (SensorViewSettings.Follow).</summary>
    public bool Following { get => Follows != null && Follows.Value; set { if (Follows != null) Follows.Value = value; } }
    /// <summary>API 15: the value of its own, also while it follows Sensor View's.</summary>
    public T Own { get => Entry.Value; set => Entry.Value = value; }

    public T Default => (T)Entry.DefaultValue;
}

/// <summary>A module's saved colour (hex in the file); <see cref="Value"/> is parsed once per change.</summary>
public sealed class SensorViewColour
{
    internal ConfigEntry<string> Entry;
    internal Color Fallback;

    public Color Value => Hex.Cached(Entry.Value, Fallback);
}

/// <summary>
/// Declares a module's rows: they show under its switch in the options menu's Mods tab (with its name, so nobody mistakes them for
/// Sensor View's own), are saved in SensorViewExtensions.cfg under [ext.&lt;id&gt;], and are not touched by Sensor View's presets or
/// "Reset tab". Text keys: menu.row.ext.&lt;id&gt;.&lt;key&gt; (labels) and menu.help.ext.&lt;id&gt;.&lt;key&gt; (help lines).
/// </summary>
public sealed class SensorViewSettings
{
    internal string Id;
    internal List<MenuItem> Rows = new List<MenuItem>();
    private string _sub;

    internal SensorViewSettings(string id) { Id = id; }

    private string Section => "ext." + Id;

    /// <summary>A heading over the rows declared after it: a card of its own in the module's section, in the emptier of two columns.</summary>
    public void Heading(string text) { _sub = string.IsNullOrEmpty(text) ? null : text; _side = -1; }

    /// <summary>API 15: the same with its place: 0 left column, 1 right, 2 the full width.</summary>
    public void Card(string text, int side) { Heading(text); _side = side; }
    private int _side = -1;

    /// <summary>API 15: the row declared last goes behind the gear of the row of that setting.</summary>
    public void Behind<T>(SensorViewSetting<T> of)
    {
        MenuItem row = Rows.Count > 0 ? Rows[Rows.Count - 1] : null, parent = of == null ? null : Rows.Find(r => r.Entry == of.Entry);
        if (row != null && parent != null && parent != row && parent.Parent == null) row.Under(parent);
    }

    /// <summary>
    /// API 15: the setting declared last can take Sensor View's value instead of its own: two buttons before its control. live: Sensor View's value now, converted to this setting's (read
    /// each time, never written); text: how it is shown (null: as it is). follows: where it stands until the user picks. Its Value is then Sensor View's; giving it a value makes it its own again.
    /// </summary>
    public void Follow<T>(SensorViewSetting<T> setting, Func<T> live, Func<T, string> text = null, bool follows = true)
    {
        MenuItem row = setting == null ? null : Rows.Find(r => r.Entry == setting.Entry);
        if (row == null || live == null) return;
        setting.Follows = ExtConfig.File.Bind(Section, setting.Entry.Definition.Key + "FollowsSensorView", follows, "true: Sensor View's value; false: the one above.");
        setting.Live = live;
        row.Follows = setting.Follows;
        row.FollowedText = () => { T v = setting.Value; return text != null ? text(v) : v is bool b ? b ? "on" : "off" : OptionsMenu.TextOf(v); };
    }

    /// <summary>API 15: a row of buttons that is no setting of its own: which one is lit (-1: none), and what a click on one does.</summary>
    public void Buttons(string key, string label, string[] texts, Func<int> lit, Action<int> click, string help = null) =>
        Rows.Add(new MenuItem { Tab = _tab, Group = _tab == SettingsCatalog.Mods ? Id : _group, Sub = _sub, Side = _side, Label = label, Help = help, Picks = texts, Picked = lit, Pick = click, PressKey = "menu.row.ext." + Id + "." + key });

    /// <summary>API 15: a line of text that can change: "label: text".</summary>
    public void Text(string key, string label, Func<string> text) =>
        Rows.Add(new MenuItem { Kind = MenuItem.Shape.Info, Tab = _tab, Group = _tab == SettingsCatalog.Mods ? Id : _group, Sub = _sub, Side = _side, Label = label, LiveText = text, PressKey = "menu.row.ext." + Id + "." + key });

    /// <summary>API 15: the texts of a choice's buttons, by value, where they are not simply the names.</summary>
    public void Texts<TEnum>(string[] texts) where TEnum : struct, Enum
    {
        Array all = Enum.GetValues(typeof(TEnum));
        for (int i = 0; i < all.Length && i < texts.Length; i++) M.Names[all.GetValue(i)] = texts[i];
    }

    /// <summary>API 15: what the file still holds under a key this module no longer declares, once (it is taken out of the file then); null: nothing.</summary>
    public string Old(string key)
    {
        string v = Plugin.Orphan(ExtConfig.File, Section, key);
        if (v != null) Plugin.DropOrphan(ExtConfig.File, Section, key);
        return v;
    }

    /// <summary>API 15: the unit written after the number of the row declared last ("%", " nm").</summary>
    public void Unit(string suffix) { if (Rows.Count > 0) Rows[Rows.Count - 1].Suffix = suffix; }

    public SensorViewSetting<bool> Switch(string key, string label, bool defaultValue, string help = null) =>
        Add(key, label, defaultValue, help, null);

    /// <summary>A number with a slider; step 0 = free. Store game units (feet, nm, knots, degrees) so the row shows them as is.</summary>
    public SensorViewSetting<float> Slider(string key, string label, float defaultValue, float min, float max, float step = 0f, string help = null) =>
        Add(key, label, defaultValue, help, it => { it.Min = min; it.Max = max; it.Step = step; });

    /// <summary>One of an enum's values, as buttons.</summary>
    public SensorViewSetting<TEnum> Choice<TEnum>(string key, string label, TEnum defaultValue, string help = null) where TEnum : struct, Enum =>
        Add(key, label, defaultValue, help, null);

    /// <summary>API 10: a button that does something at once ("Open"). key names its text.</summary>
    public void Button(string key, string label, string text, Action press, string help = null) =>
        Rows.Add(new MenuItem
        {
            Tab = _tab, Group = _tab == SettingsCatalog.Mods ? Id : _group, Sub = _sub, Side = _side, Label = label, Help = help, Press = press, PressText = text, PressKey = "menu.row.ext." + Id + "." + key,
        });

    /// <summary>API 10: the row declared last shows only while this is true.</summary>
    public void When(Func<bool> shown) { if (Rows.Count > 0) Rows[Rows.Count - 1].Visible = shown; }

    /// <summary>A colour, edited as hex (RRGGBB or RRGGBBAA) with a swatch.</summary>
    public SensorViewColour Colour(string key, string label, Color defaultValue, string help = null)
    {
        string hex = ColorUtility.ToHtmlStringRGBA(defaultValue);
        SensorViewSetting<string> s = Add(key, label, hex, help, it => it.Colour = true);
        if (s == null) return null;
        MenuItem row = Rows[Rows.Count - 1];
        row.ColourEntry = s.Entry;
        return new SensorViewColour { Entry = s.Entry, Fallback = defaultValue };
    }

    private string _tab = SettingsCatalog.Mods, _group;

    /// <summary>
    /// API 3: the rows declared after this go into one of Sensor View's own tabs ("Tactical view", "Weapons &amp; gear", "Appearance", "General",
    /// "Developer cut"; the older names still work; null or "Mods" = back to the Mods tab), in a card of their own at the end of that tab, titled section (default: the
    /// module's name) with the module's name after it, so nobody takes them for Sensor View's own.
    /// </summary>
    public void InTab(string tab, string section = null)
    {
        string t = null, want = tab?.Trim();
        // tabs of the menus before 2026-12-22 land in the nearest one
        if (string.Equals(want, "Surface / Ground", StringComparison.OrdinalIgnoreCase) || string.Equals(want, "Surface", StringComparison.OrdinalIgnoreCase)
            || string.Equals(want, "Subsurface", StringComparison.OrdinalIgnoreCase) || string.Equals(want, "Air", StringComparison.OrdinalIgnoreCase)
            || string.Equals(want, "Ground", StringComparison.OrdinalIgnoreCase)) want = SettingsCatalog.Tactical;
        else if (string.Equals(want, "Etc", StringComparison.OrdinalIgnoreCase)) want = SettingsCatalog.Appearance;
        foreach (string known in OptionsMenu.Tabs)
            if (string.Equals(known, want, StringComparison.OrdinalIgnoreCase)) t = known;
        _tab = t ?? SettingsCatalog.Mods;
        _group = _tab == SettingsCatalog.Mods ? null : section;
        _sub = null;
    }

    /// <summary>API 5, does nothing since 2026-12-24: it described a "?" picture for the row declared last, and the menu has none any more. Kept so older addons load.</summary>
    public void Preview(string title, string text, float sizeNm, Action<SensorViewCanvas> draw) { }

    private SensorViewSetting<T> Add<T>(string key, string label, T def, string help, Action<MenuItem> more)
    {
        if (string.IsNullOrEmpty(key)) throw new ArgumentException("a setting needs a key");
        ConfigFile cfg = ExtConfig.File;
        ConfigEntry<T> e = cfg.Bind(Section, key, def, new ConfigDescription(help ?? label ?? key));
        var row = new MenuItem
        {
            Tab = _tab, Group = _tab == SettingsCatalog.Mods ? Id : _group, Sub = _sub, Side = _side, Label = string.IsNullOrEmpty(label) ? key : label, Entry = e, Help = help,
        };
        more?.Invoke(row);
        Rows.Add(row);
        return new SensorViewSetting<T> { Entry = e };
    }
}

/// <summary>SensorViewExtensions.cfg: every module's settings, apart from Sensor View's own so the two never clash.</summary>
internal static class ExtConfig
{
    internal const string FileName = "SensorViewExtensions.cfg";
    private static ConfigFile _file;

    internal static bool Loaded => _file != null;

    internal static ConfigFile File => _file ??= new ConfigFile(Plugin.SettingsFile(Entry.Guid + ".extensions.cfg", FileName), true) { SaveOnConfigSet = true };

    internal static void SetSaveOnSet(bool on) { if (_file != null) _file.SaveOnConfigSet = on; }

    internal static void Save() { _file?.Save(); }
}

/// <summary>Hex colours parsed once per distinct text.</summary>
internal static class Hex
{
    private static readonly Dictionary<string, Color> _cache = new Dictionary<string, Color>();

    internal static Color Cached(string text, Color fallback)
    {
        if (string.IsNullOrEmpty(text)) return fallback;
        if (_cache.TryGetValue(text, out Color c)) return c;
        // a text that is no colour is not cached: each caller gets its own fallback (code read 2026-12-15 D4: the first caller's was
        // cached and handed to everyone)
        if (!ColorUtility.TryParseHtmlString("#" + text.Trim().TrimStart('#'), out c)) return fallback;
        if (_cache.Count > 512) _cache.Clear();
        _cache[text] = c;
        return c;
    }
}
