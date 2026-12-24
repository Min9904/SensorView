using System;
using System.Collections.Generic;
using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>API 10: how a camera view's labels look (the options menu's Label style); AsMainView: as the user has it there.</summary>
public enum SensorViewLabelStyle { AsMainView, Classic, Labels, Symbols, SymbolsOnly }

/// <summary>What a camera view writes beside its contacts (API 9).</summary>
public enum SensorViewLabels
{
    None,
    /// <summary>The name only; everything the label has for the units <see cref="SensorViewCameraView.Detailed"/> picks.</summary>
    Names,
    /// <summary>As the main view.</summary>
    Full,
}

/// <summary>
/// API 9 (2026-12-22): Sensor View's picture in a camera of your own - a map, a second window, a monitor. Register it with
/// SensorViewApi.AddCameraView, set Active, and in OnCollected (each frame, after the contacts are worked out) place your camera and call
/// Render. The contacts, fair-mode rules, beams, cones and colours are the main view's; the switches here only leave things out. It works
/// with the main view on or off and shows contacts the main camera is too far from.
/// An orthographic camera needs the matching field of view set as well (marks are sized from it): <see cref="SetOrthographic"/>.
/// </summary>
public sealed class SensorViewCameraView
{
    /// <summary>Your camera: disabled (Render draws it by hand), culling mask 0, with a render texture that has depth and stencil.</summary>
    public Camera Camera;
    /// <summary>Contacts are worked out for it, and it may be rendered.</summary>
    public bool Active;

    public bool Terrain = true, Grid = true, Symbols = true, Models = true, Beams = true, Routes = true, Trails = true, Effects = true;

    /// <summary>
    /// API 10: what the picture shows. The user's switches for the view in the world (the options menu's Layers) do not reach a camera view: this is its own list.
    /// (The switches above only take away from it.)
    /// </summary>
    public SensorViewLayers Layers = SensorViewLayers.All;

    /// <summary>API 10: half a symbol's width on the screen (pixels), whatever the user has set for the view in the world; 0: as there. The game's map: 10 at an
    /// interface scale of 1.</summary>
    public float SymbolPixels;
    /// <summary>API 10: how thick a symbol's lines are (pixels), over a dark edge; 0: the thin lines of the view in the world.</summary>
    public float StrokePixels;

    /// <summary>API 10, with EveryLabel: a label style of its own; whole labels then have everything, whatever the user leaves out in the view in the world. Camera
    /// views with one share it: the first active one's.</summary>
    public SensorViewLabelStyle LabelStyle;
    /// <summary>API 15, with a LabelStyle of its own: rows of the labels (2, 3 or 4) and the speed in them (0 speed, 1 relative, 2 both); 0 / -1: as the user has them in the view in the world.</summary>
    public int LabelRows, LabelSpeed = -1;
    /// <summary>API 15: seeker cones in this picture: 1 search, 2 tracking, 3 both; 0: as in the view in the world.</summary>
    public int SeekerCones;
    /// <summary>API 15: guidance lines in this picture: 1 of the selected or followed launcher, 2 every launcher's; 0: as in the view in the world.</summary>
    public int GuidanceLines;
    /// <summary>API 15: the size of the dots of ship wakes (pixels); 0: as in the view in the world.</summary>
    public float WakeDotPixels;
    internal bool OwnStyle => LabelStyle != SensorViewLabelStyle.AsMainView;

    /// <summary>API 10: false: no fans for contacts known only by their bearing, no lines from contacts to the sea (a map that already has them, or draws its own).</summary>
    public bool BearingFans = true, DropLines = true;

    /// <summary>API 10: objects to leave out of the picture (never the selected one); null: none.</summary>
    public Func<ObjectBase, bool> Hidden;
    /// <summary>API 10: which units belong together (a formation): those of one group whose symbols overlap are one symbol with their number beside it, and one label, as on the
    /// game's map with Auto Label Placement. The leader's, or the selected one's. null for an object, or no such function: never merged.</summary>
    public Func<ObjectBase, object> GroupOf;
    /// <summary>API 11: with EveryLabel, missiles and torpedoes of one kind close together share a label ("3x"); false: each its own.</summary>
    public bool GroupWeaponLabels = true;
    /// <summary>API 11: how far apart (nautical miles) two of them may be at most to be counted together; each only has to be so close to the next one, a long line is one group. Never less than
    /// GroupWeaponsWithinPixels, never more than 200 pixels: zoomed in they part.</summary>
    public float GroupWeaponsWithinNm;
    /// <summary>API 14: this close together on the screen they are always counted together (pixels).</summary>
    public float GroupWeaponsWithinPixels = 60f;
    /// <summary>API 14: the size of the labels' text and symbols (pixels, 8 to 32); 0: 13.</summary>
    public int TextSize;
    /// <summary>API 13: sonobuoys in this picture, and their labels (the selected one always has its own).</summary>
    public bool Buoys = true, BuoyLabels = true;
    /// <summary>API 10: how many units an object's symbol stands for in this picture: 1 for itself alone, 0 when it lies under another one's.</summary>
    public int StandsFor(ObjectBase o) => Stacks.Of(o);
    /// <summary>API 10, with EveryLabel: what a unit is called in its label; null: as in the view in the world.</summary>
    public Func<ObjectBase, string> NameOf;
    /// <summary>API 10, with EveryLabel: rows of your own (a line break between two) above / below the whole label of a unit; null: none.</summary>
    public Func<ObjectBase, string> Head, Foot;
    /// <summary>
    /// For a map that can be tilted, in the fair modes: it knows no more than the game's flat map. Another side's contact stands at the
    /// height that map prints for it (one of your sensors measured it, KnownHeight), else on the sea at the map's spot; its model turns with
    /// its course but does not pitch or bank, an unidentified one is its symbol, and everything that ends on it ends there; what your side
    /// has no contact for (a radar, a missile the crew alone would see) is left out. Nothing changes in the show-everything mode. Your own
    /// units keep their real height.
    /// </summary>
    public bool FlatContacts;
    public SensorViewLabels Labels = SensorViewLabels.Full;
    /// <summary>With Labels = Names: units that get their whole label.</summary>
    public Func<ObjectBase, bool> Detailed;
    /// <summary>
    /// Every contact keeps its symbol (also beside its model) and a label; where it is crowded labels say less and lie over each other instead of being left
    /// out (LabelField). One line each: the name and the figure that counts (height, depth, time to impact); all of it for the selected unit
    /// and those Detailed picks, and with WholeLabels wherever there is room. Labels.Names then has no meaning.
    /// </summary>
    public bool EveryLabel, WholeLabels;
    /// <summary>Models at least this long on the screen (pixels): smaller ones are drawn bigger than life, like pieces on a chart table. 0 =
    /// true size. Weapons take WeaponMiniaturePixels.</summary>
    public float MiniaturePixels, WeaponMiniaturePixels;
    /// <summary>The same for each object on its own (pixels, 0 = true size), in place of the two above; null: those.</summary>
    public Func<ObjectBase, float> MiniatureOf;
    /// <summary>Without MiniaturePixels: a model takes its symbol's place once it is this long on the screen (pixels). 0: the user's own
    /// "smallest model" settings.</summary>
    public float ModelMinPixels;
    /// <summary>Ground of your own, drawn in place of the game's terrain (SensorViewGround); null: Terrain decides.</summary>
    public SensorViewGround Ground;
    /// <summary>What the sea grid is laid round and how far the picture reaches (world units).</summary>
    public Vector3 Centre;
    public float Span = 1f;

    /// <summary>API 17: the game's own sea, ground and units under the picture, without clouds, sky and haze (ViewWorld). Your Ground then shows only as the land the game has not loaded. An
    /// orthographic camera above the sea.</summary>
    public bool World;
    /// <summary>API 17, with World: units as the game draws them (the fair modes: your own); false: Sensor View's models.</summary>
    public bool WorldUnits = true;
    /// <summary>API 17, with World: 0 darker, 1 standard (the world has a steady light of its own, whatever the hour), 2 to 4 brighter.</summary>
    public int WorldBrightness = 1;

    /// <summary>After the contacts are worked out, once a frame: place the camera and call Render.</summary>
    public Action OnCollected;
    /// <summary>Before / after Sensor View's drawing, in the camera's world space. GL.Begin / End are yours; a plain vertex-colour material
    /// pass is set. BeforeWorld: Sensor View clears the depth after it.</summary>
    public Action<Camera> BeforeWorld, AfterWorld;

    internal readonly List<(ObjectBase obj, Rect at, bool free)> LabelAt = new List<(ObjectBase, Rect, bool)>();
    internal readonly LabelField Field = new LabelField();
    internal float SolveAt;
    internal readonly SalvoGroups Salvos = new SalvoGroups();
    internal readonly SymbolStacks Stacks = new SymbolStacks();
    internal readonly List<(ObjectBase obj, Vector2 px, Vector3 at)> Drawn = new List<(ObjectBase, Vector2, Vector3)>();

    /// <summary>Draws the camera now (from OnCollected, or later in the same frame).</summary>
    public void Render() => Views.Render(this);

    /// <summary>The camera shows height world units from bottom to top, seen from distance: orthographicSize and the field of view that
    /// makes Sensor View size its marks right.</summary>
    public void SetOrthographic(float height, float distance)
    {
        Camera.orthographic = true;
        Camera.orthographicSize = height * 0.5f;
        Camera.fieldOfView = 2f * Mathf.Atan(height * 0.5f / distance) * Mathf.Rad2Deg;
    }

    /// <summary>
    /// The contact drawn nearest to a pixel of the last picture (from its bottom left), within radius; null: none. As drawn: an estimated
    /// track is found at its symbol. It is the real object, so do not hand the player its true place.
    /// </summary>
    public ObjectBase Pick(Vector2 pixel, float radius)
    {
        ObjectBase best = null;
        float d2 = radius * radius;
        foreach (var (obj, px, _) in Drawn)
        {
            if (obj == null || obj.IsDestroyed) continue;
            float d = (px - pixel).sqrMagnitude;
            if (d < d2) { d2 = d; best = obj; }
        }
        return best;
    }

    /// <summary>
    /// Everything drawn within radius of a pixel (from the bottom left), the nearest first; when that is nothing, whose label is there (EveryLabel).
    /// </summary>
    public void PickAll(Vector2 pixel, float radius, List<ObjectBase> into)
    {
        into.Clear();
        _near.Clear();
        foreach (var (obj, px, _) in Drawn)
        {
            if (obj == null || obj.IsDestroyed) continue;
            float d = (px - pixel).sqrMagnitude;
            if (d < radius * radius) _near.Add((d, obj));
        }
        _near.Sort((a, b) => a.d.CompareTo(b.d));
        foreach (var (_, obj) in _near) into.Add(obj);
        if (into.Count > 0 || Camera == null) return;
        var p = new Vector2(pixel.x, Camera.pixelHeight - pixel.y);
        // (the readable ones lie on top)
        for (int pass = 0; pass < 2; pass++)
            foreach (var (obj, at, free) in LabelAt)
                if (free == (pass == 0) && obj != null && !obj.IsDestroyed && at.Contains(p) && !into.Contains(obj)) into.Add(obj);
    }

    private static readonly List<(float d, ObjectBase obj)> _near = new List<(float, ObjectBase)>();

    /// <summary>
    /// Selects an object as a click in the main view does, also one the game's own map has no entry for. False: the fair modes do not let the player know
    /// where it is.
    /// </summary>
    public bool Select(ObjectBase o)
    {
        if (o == null || o.IsDestroyed || !Singleton<RenderPosition>.InstanceExists()) return false;
        if (!Plugin.AllUnits && o._taskforce != Globals._playerTaskforce && Globals._playerTaskforce?.PlottingTable?.VehicleForObject(o) == null) return false;
        Singleton<RenderPosition>.Instance.switchToObject(o, performSmoothMove: false);
        return true;
    }

    /// <summary>Where the picture has an object (world); false when it is not in it.</summary>
    public bool PlaceOf(ObjectBase o, out Vector3 at)
    {
        foreach (var d in Drawn) if (ReferenceEquals(d.obj, o)) { at = d.at; return true; }
        at = default;
        return false;
    }

    /// <summary>The height the game's map prints for a contact (world units above the sea); false when your side has never measured one.</summary>
    public static bool KnownHeight(ObjectBase o, out float height) => Views.KnownHeight(o, out height);

    /// <summary>The objects of the last picture and where they lie in it (world), for marks of your own.</summary>
    public int Count => Drawn.Count;
    public ObjectBase ObjectAt(int i) => Drawn[i].obj;
    public Vector3 PlaceAt(int i) => Drawn[i].at;
    /// <summary>Where it is in the picture (pixels from the bottom left).</summary>
    public Vector2 PixelAt(int i) => Drawn[i].px;

    /// <summary>How long an object's model is (world units; 0: none known). Ask now and then, not every frame for every object.</summary>
    public static float LengthOf(ObjectBase o) => SensorView.Models.RadiusOf(o) * 2f;

    /// <summary>A line of text at a pixel (from the top left) - from AfterWorld only.</summary>
    public void Text(float x, float yFromTop, string text, Color colour) => TextGL.Add(x, yFromTop, text, colour);
    public static float TextWidth(string text) => TextGL.Measure(text);
}

/// <summary>The cameras of addons (API 9) and which of them is being drawn right now.</summary>
internal static class Views
{
    private static readonly List<SensorViewCameraView> _all = new List<SensorViewCameraView>();

    /// <summary>The camera view being drawn; null while the main view draws.</summary>
    internal static SensorViewCameraView Now;

    internal static bool Any
    {
        get
        {
            if (!Plugin.Active) return false;
            foreach (SensorViewCameraView v in _all) if (v.Active) return true;
            return false;
        }
    }

    /// <summary>A camera view is being drawn (they show map pieces).</summary>
    internal static bool Map => Now != null;

    /// <summary>The view being drawn is a map that keeps the fair modes' heights to itself (SensorViewCameraView.FlatContacts).</summary>
    internal static bool Flat => Now != null && Now.FlatContacts && Plugin.Fair;

    /// <summary>
    /// The height the game's map prints for a contact (world units): Vehicle.Altitude, there once a sensor of your side has measured it and
    /// kept after. False: never measured, the map prints 0 ft. Only what flies.
    /// </summary>
    internal static bool KnownHeight(ObjectBase o, out float height)
    {
        height = 0f;
        if (o == null) return false;
        if (o is Submarine || o is Torpedo) return KnownDepth(o, out height);
        if (!(o.IsAirUnit || o.isWeapon())) return false;
        var a = Globals._playerTaskforce?.PlottingTable?.VehicleForObject(o)?.Altitude;
        if (!a.HasValue) return false;
        height = a.Value.Value.Estimate;
        return height > 0.001f;
    }

    private const float Close = 0.5f / 60f;      // half a nautical mile, in degrees
    private static readonly Dictionary<ObjectBase, (float y, float at)> _depth = new Dictionary<ObjectBase, (float, float)>();

    /// <summary>The depth sonar has worked out (Sonar's TrackAltitude: exact from a ping, a guess round the right one while it only listens), once the contact is held within half a mile:
    /// before that a depth would say more than its place. The guess is another one every time: drawn as it settles.</summary>
    private static bool KnownDepth(ObjectBase o, out float depth)
    {
        depth = 0f;
        Vehicle v = Globals._playerTaskforce?.PlottingTable?.VehicleForObject(o);
        if (v == null || !v.Altitude.HasValue) return false;
        var e = v.ErrorEllipse;
        if (v.BearingFan != null || e != null && !(e.SemiMajorAxis < Close)) return false;
        float now = Time.unscaledTime;
        depth = Mathf.Min(0f, v.Altitude.Value.Value.Estimate);
        if (_depth.TryGetValue(o, out var was) && now - was.at < 5f) depth = Mathf.Lerp(was.y, depth, 1f - Mathf.Exp(-(now - was.at) * 0.7f));
        else if (_depth.Count > 300) _depth.Clear();
        _depth[o] = (depth, now);
        return depth < -0.001f;
    }

    /// <summary>In such a view: another side's object that is not one of its contacts - nothing starts or ends on it.</summary>
    internal static bool Unseen(ObjectBase o) => Flat && o != null && o._taskforce != Globals._playerTaskforce && !Runner.DrawnShift.ContainsKey(o);

    internal static void Add(SensorViewCameraView v) { if (v != null && !_all.Contains(v)) _all.Add(v); }
    internal static void Remove(SensorViewCameraView v) { _all.Remove(v); if (v != null && v.World) ViewWorld.Forget(v); }

    internal static void Collected()
    {
        for (int i = 0; i < _all.Count; i++)
        {
            SensorViewCameraView v = _all[i];
            if (!v.Active) { if (v.Drawn.Count > 0) { v.Drawn.Clear(); v.Salvos.Clear(); v.Stacks.Clear(); } continue; }
            try { v.OnCollected?.Invoke(); }
            catch (Exception e) { Plugin.LogOnce("camera-view", e); }
        }
    }

    internal static void Render(SensorViewCameraView v)
    {
        if (Now != null || v == null || !v.Active || v.Camera == null || !Plugin.Active) return;
        Now = v;
        bool world = v.World;
        try
        {
            if (world)
                try { ViewWorld.Begin(v); }
                catch (Exception e) { Plugin.LogOnce("view-world", e); }
            v.Camera.Render();
        }
        finally
        {
            if (world) ViewWorld.End(v);
            Now = null;
        }
    }

    internal static void Shift(Vector3 delta) { foreach (SensorViewCameraView v in _all) v.Salvos.Shift(delta); }

    internal static void Forget() { foreach (SensorViewCameraView v in _all) { v.Drawn.Clear(); v.Salvos.Clear(); v.Stacks.Clear(); v.Field.Clear(); v.LabelAt.Clear(); } }

    // what the active views want of the contacts, worked out once a frame (Wanted: Layers.Read asks first)
    private static int _readFrame = -1;
    private static SensorViewLayers _wanted;
    private static bool _every, _ownStyle;
    private static SensorView.LabelStyle.Mode _style;
    private static int _styleRows, _styleSpeed = -1;

    private static void Read()
    {
        if (_readFrame == Time.frameCount) return;
        _readFrame = Time.frameCount;
        _wanted = SensorViewLayers.None;
        _every = _ownStyle = false;
        if (!Plugin.Active) return;
        foreach (SensorViewCameraView v in _all)
        {
            if (!v.Active) continue;
            _wanted |= v.Layers;
            if (!v.EveryLabel) continue;
            if (!v.OwnStyle) _every = true;
            else if (!_ownStyle)
            {
                _ownStyle = true;
                _styleRows = v.LabelRows;
                _styleSpeed = v.LabelSpeed;
                _style = v.LabelStyle == SensorViewLabelStyle.Classic ? SensorView.LabelStyle.Mode.Classic : v.LabelStyle == SensorViewLabelStyle.Labels ? SensorView.LabelStyle.Mode.Labels
                    : v.LabelStyle == SensorViewLabelStyle.Symbols ? SensorView.LabelStyle.Mode.Symbols : SensorView.LabelStyle.Mode.SymbolsOnly;
            }
        }
    }

    /// <summary>The layers of all active views together.</summary>
    internal static SensorViewLayers Wanted { get { Read(); return _wanted; } }

    /// <summary>A view that shows every label, in the user's style, is up: contacts get their one-line label as well.</summary>
    internal static bool Every { get { Read(); return _every; } }

    /// <summary>A view with a label style of its own is up: contacts get a second set of lines, in Style.</summary>
    internal static bool OwnStyle { get { Read(); return _ownStyle; } }
    internal static SensorView.LabelStyle.Mode Style => _style;
    internal static int StyleRows => _styleRows;
    internal static int StyleSpeed => _styleSpeed;

    /// <summary>How long a model is drawn at least in the view being drawn (pixels); 0 = true size.</summary>
    internal static float Miniature(ObjectBase o) => Now == null ? 0f : Now.MiniatureOf != null ? Now.MiniatureOf(o) : o is WeaponBase ? Now.WeaponMiniaturePixels : Now.MiniaturePixels;
}
