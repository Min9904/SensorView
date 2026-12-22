using SeaPower;
using UnityEngine;

namespace SensorView;

/// <summary>
/// To-do 116 (user 2026-11-12; built 2026-12-21: "make the 3d top view too", "it will be a window in the game, separate render
/// window", then "it should be like the tactical display map + panning"): Sensor View as a tactical map in its own window on top of
/// the game - seen straight down with no perspective (orthographic), north up, range rings round the unit it follows, the sea grid
/// and terrain underneath, every contact, beam, cone and label of the view (same contacts, so the fair rules hold).
/// A second camera of ours (no scene layers: all of it is Sensor View's own drawing) renders into a texture from Runner.LateUpdate,
/// after Collect; Runner.OnPostRender draws DrawWorld + BuildLabels + the map marks (DrawMarks) into it.
/// Window: drag the title to move it; drag the picture to pan, Centre to follow the unit again; the wheel zooms toward the mouse,
/// - / + zoom on the middle; a short click on a symbol selects it (as a click on the game's map); Smaller / Larger; Close.
/// Fair / Strict: centred on your own units only (Runner.TopFocus); panning shows what the view shows anyway.
/// Models drawn with game lighting (ShadeMode 3) are queued for the main camera only and do not show in it.
/// 2026-12-22: taken out for the mod Sensor View Map, and back the same day beside it (user: "gonna need it back for comparison, I don't
/// like the view"): Alt + the toggle key. It is a camera view (Views) drawn as the main view is (Plain); without the range rings (user:
/// "no more range rings"). Disabled the same day ("disable the old map"): only with [TopView] Enabled = true. Self-contained: this file, its settings, and TopView.* in Runner.cs.
/// </summary>
internal static class TopView
{
    private const int WindowId = 0x53565456;   // "SVTV"
    // the camera 1,000 km up: the view sizes its marks by world-per-pixel x depth (fieldOfView below), so the further up the camera,
    // the less a high flyer's symbol shrinks against one on the sea (25 km made a 10 km-high aircraft's symbol 60 % size; now 99 %)
    private const float Height = 1000000f / Runner.MetersPerUnit;
    private const float MinSize = 240f, TitleH = 20f, FooterH = 28f;
    private const int MinimapSize = 200, DockMargin = 12;
    private static GameObject _go;
    private static Camera _cam;
    private static SensorViewCameraView _view;
    private static RenderTexture _rt;
    private static Rect _rect;
    private static bool _rectRead;
    private static bool _rendering, _hasPicture;
    private static int _lastFrame = -1000;
    private static ObjectBase _lastFocus;
    private static float _lastRange;
    private static Vector3 _lastPan;
    private static Plugin.VisibilityMode _lastVisibility;

    /// <summary>The pan from the followed unit (world units, x / z); zero = centred on it.</summary>
    private static Vector3 _pan;
    /// <summary>Where the picture is centred and the unit the rings are round, as last rendered.</summary>
    private static Vector3 _centre, _focusPos;
    private static bool _dragging, _dragMoved;
    private static Vector2 _dragFrom;

    /// <summary>The window is wanted now (setting on, mod active).</summary>
    internal static bool Showing => Plugin.TopViewEnabled != null && Plugin.TopViewEnabled.Value && Plugin.TopViewWindow.Value && Plugin.Active;

    private static bool Minimap => Plugin.TopViewMinimap.Value;

    private static float RangeUnits => Mathf.Clamp(Plugin.TopViewRangeNm.Value, 0.5f, 400f) * Runner.UnitsPerNm;

    /// <summary>Each frame, before the contacts are worked out (Runner.Update): asks for them while the window is open; closed, the texture goes.</summary>
    internal static void Tick()
    {
        if (!Showing) { if (_rt != null || (_view != null && _view.Active)) Release(); return; }
        if (_view == null)
        {
            _view = new SensorViewCameraView { Plain = true, AfterWorld = DrawMarks };
            _view.OnCollected = () => Render(Runner.SafeFocus());
            Views.Add(_view);
        }
        _view.Active = true;
    }

    /// <summary>Renders the map into its texture, after the contacts are collected (over what the camera follows, else the selected unit).</summary>
    private static void Render(ObjectBase focus)
    {
        if (!Showing || _rendering) return;
        int size = Minimap
            ? Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) - 2 * DockMargin, 1, MinimapSize)
            : Mathf.Clamp(Mathf.RoundToInt(Plugin.TopViewSize.Value), (int)MinSize, 1400);
        if (_rt == null || _rt.width != size || !_rt.IsCreated())
        {
            FreePicture();
            // one sample, 24-bit depth with stencil (the fill layer cap counts in it)
            _rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { name = "SensorView TopView", antiAliasing = 1, hideFlags = HideFlags.HideAndDontSave };
            if (!_rt.Create()) { Plugin.LogOnce("topview-rt", new System.Exception("RenderTexture.Create failed")); FreePicture(); return; }
            _lastFrame = -1000;
        }
        // nothing safe to centre on (fair: no unit of yours): an empty picture, not the last one
        _hasPicture = focus != null;
        if (focus == null) { _view.Salvos.Clear(); return; }
        if (focus != _lastFocus) _pan = Vector3.zero;   // another unit followed: centred on it again
        // every N frames (it costs about as much as the view itself); at once after a change of focus, zoom or pan
        int every = Mathf.Clamp(Mathf.RoundToInt(Plugin.TopViewEveryFrames.Value), 1, 10);
        float range = RangeUnits;
        Vector3 pan = Minimap ? Vector3.zero : _pan;
        var visibility = Plugin.Visibility.Value;
        if (Time.frameCount - _lastFrame < every && focus == _lastFocus && range == _lastRange && pan == _lastPan && visibility == _lastVisibility
            && !_view.Salvos.IsMember(Runner.ActiveObject) && !_view.Salvos.IsMember(Runner.Spectated)) return;
        _lastFrame = Time.frameCount;
        _lastFocus = focus;
        _lastRange = range;
        _lastPan = pan;
        _lastVisibility = visibility;
        if (_cam == null)
        {
            _go = new GameObject("SensorView TopView") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(_go);
            _cam = _go.AddComponent<Camera>();
            _cam.enabled = false;   // rendered by hand
            _cam.cullingMask = 0;   // nothing of the game's scene: terrain, models and the rest are Sensor View's own drawing
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.allowHDR = false;
            _cam.allowMSAA = false;
            _cam.orthographic = true;
        }
        _cam.backgroundColor = Style.Background;
        _cam.targetTexture = _rt;
        _focusPos = focus.transform.position;
        _centre = new Vector3(_focusPos.x + pan.x, 0f, _focusPos.z + pan.z);
        _cam.orthographicSize = range * 0.5f;
        // the view's drawing sizes symbols, text and lines from the field of view (world per pixel = 2 tan(fov / 2) / height x depth):
        // the angle that gives the map's own scale at the sea, Height below the camera
        _cam.fieldOfView = 2f * Mathf.Atan(range * 0.5f / Height) * Mathf.Rad2Deg;
        _cam.nearClipPlane = 10f;
        _cam.farClipPlane = Height + 2000f;   // (down to the deepest sea bed)
        // north up: the game's map is a Lambert projection, true north turns away from the grid's +z with the longitude
        float north = 0f;
        try { if (Singleton<RenderPosition>.InstanceExists()) north = Runner.GridYaw(0f, Singleton<RenderPosition>.Instance.CurrentGeoPosition); }
        catch (System.Exception e) { Plugin.LogOnce("topview-north", e); }
        _cam.transform.SetPositionAndRotation(_centre + Vector3.up * Height, Quaternion.Euler(90f, north, 0f));
        _view.Camera = _cam;
        _view.Centre = _centre;
        _view.Span = range;
        _rendering = true;
        try { _view.Render(); }
        catch (System.Exception e) { Plugin.LogOnce("topview-render", e); }
        finally { _rendering = false; }
    }

    /// <summary>The map's own marks, after the view's drawing (line pass set): a cross on the followed unit, N at the top. No range rings.</summary>
    private static void DrawMarks(Camera cam)
    {
        Vector3 c = new Vector3(_focusPos.x, 0f, _focusPos.z);
        float h = RangeUnits * 0.02f;
        Color cross = new Color(0.9f, 0.95f, 1f, 0.7f);
        GL.Begin(GL.LINES);
        try
        {
            GL.Color(cross); GL.Vertex(c - cam.transform.right * h); GL.Vertex(c + cam.transform.right * h);
            GL.Color(cross); GL.Vertex(c - cam.transform.up * h); GL.Vertex(c + cam.transform.up * h);
        }
        finally { GL.End(); }
        TextGL.Add(cam.pixelWidth * 0.5f - 4f, 4f, "N", new Color(0.9f, 0.95f, 1f, 0.8f));
    }

    /// <summary>The window (Runner.OnGUI, before the options menu so the menu stays on top of it).</summary>
    internal static void OnGUI()
    {
        if (!Showing || _rt == null) return;
        if (Minimap)
        {
            GUI.Window(WindowId, MinimapRect(), MinimapWindow, "", GUIStyle.none);
            return;
        }
        ReadRect();
        _rect.width = _rt.width + 8f;
        _rect.height = _rt.height + TitleH + FooterH;
        // kept on screen (before the window is drawn, so it is drawn where it is kept)
        _rect.x = Mathf.Clamp(_rect.x, 0f, Mathf.Max(0f, Screen.width - _rect.width));
        _rect.y = Mathf.Clamp(_rect.y, 0f, Mathf.Max(0f, Screen.height - _rect.height));
        string pan = _pan.sqrMagnitude > 1e-6f ? ", panned" : "";
        _rect = GUI.Window(WindowId, _rect, Window, $"Sensor View map (old) - {Plugin.TopViewRangeNm.Value:0.#} nm across, north up{pan}");
        // saved once the mouse is let go after a move (DragWindow can take the mouse-up event itself)
        if (!Input.GetMouseButton(0) && (Mathf.Abs(Plugin.TopViewX.Value - _rect.x) > 0.5f || Mathf.Abs(Plugin.TopViewY.Value - _rect.y) > 0.5f))
        {
            Plugin.TopViewX.Value = Mathf.Round(_rect.x);
            Plugin.TopViewY.Value = Mathf.Round(_rect.y);
            OptionsMenu.MarkDirty();
        }
    }

    private static void Window(int id)
    {
        var img = new Rect(4f, TitleH, _rt.width, _rt.height);
        Picture(img);
        Mouse(Event.current, img);
        float y = img.yMax + 4f;
        if (GUI.Button(new Rect(4f, y, 23f, 20f), "-")) ZoomAt(1.25f, null);
        if (GUI.Button(new Rect(30f, y, 23f, 20f), "+")) ZoomAt(0.8f, null);
        if (GUI.Button(new Rect(56f, y, 46f, 20f), "Centre")) _pan = Vector3.zero;
        if (GUI.Button(new Rect(105f, y, 24f, 20f), "<>")) Plugin.TopViewSize.Value = Mathf.Min(1400f, Plugin.TopViewSize.Value + 80f);
        if (GUI.Button(new Rect(132f, y, 24f, 20f), "><")) Plugin.TopViewSize.Value = Mathf.Max(MinSize, Plugin.TopViewSize.Value - 80f);
        if (GUI.Button(new Rect(159f, y, 38f, 20f), "Mini")) Plugin.TopViewMinimap.Value = true;
        if (GUI.Button(new Rect(_rt.width - 40f, y, 44f, 20f), "Close")) Plugin.TopViewWindow.Value = false;
        GUI.DragWindow(new Rect(0f, 0f, 10000f, TitleH));
    }

    private static Rect MinimapRect()
    {
        var corner = Plugin.TopViewCorner.Value;
        bool right = corner == Plugin.ScreenCorner.TopRight || corner == Plugin.ScreenCorner.BottomRight;
        bool bottom = corner == Plugin.ScreenCorner.BottomLeft || corner == Plugin.ScreenCorner.BottomRight;
        return new Rect(right ? Screen.width - _rt.width - DockMargin : DockMargin,
                        bottom ? Screen.height - _rt.height - DockMargin : DockMargin, _rt.width, _rt.height);
    }

    private static void MinimapWindow(int id)
    {
        var img = new Rect(0f, 0f, _rt.width, _rt.height);
        if (!_hasPicture) GUI.Box(img, GUIContent.none);
        Picture(img);
        if (GUI.Button(new Rect(img.xMax - 62f, img.yMax - 24f, 58f, 20f), "Expand")) Plugin.TopViewMinimap.Value = false;
        Mouse(Event.current, img, minimap: true);
    }

    private static void Picture(Rect img)
    {
        Event ev = Event.current;
        if (ev.type == EventType.Repaint)
        {
            if (_hasPicture) GUI.DrawTexture(img, _rt, ScaleMode.StretchToFill, false);
            else GUI.Label(img, "  No unit of yours to centre on.");
        }
    }

    /// <summary>Pan (drag), zoom toward the mouse (wheel), select (a short click) on the picture.</summary>
    private static void Mouse(Event ev, Rect img, bool minimap = false)
    {
        if (_cam == null || !_hasPicture) return;
        float wpp = RangeUnits / Mathf.Max(1, _rt.height);   // world units per picture pixel
        switch (ev.type)
        {
            case EventType.MouseDown when ev.button == 0 && img.Contains(ev.mousePosition):
                _dragging = true;
                _dragMoved = false;
                _dragFrom = ev.mousePosition;
                ev.Use();
                break;
            case EventType.MouseDrag when _dragging:
            {
                Vector2 d = ev.mousePosition - _dragFrom;
                if (!_dragMoved && d.sqrMagnitude > 16f) _dragMoved = true;   // 4 px before a press becomes a pan
                if (_dragMoved && !minimap)
                {
                    // the picture follows the mouse: the centre moves the other way (screen y is down, the camera's up is north)
                    _pan -= (_cam.transform.right * d.x - _cam.transform.up * d.y) * wpp;
                    _pan.y = 0f;
                    _dragFrom = ev.mousePosition;
                }
                ev.Use();
                break;
            }
            case EventType.MouseUp when _dragging && ev.button == 0:
                _dragging = false;
                if (!_dragMoved && img.Contains(ev.mousePosition))
                {
                    Vector2 p = ev.mousePosition - img.position;
                    try { Runner.PickOnMap(_view, new Vector2(p.x, _rt.height - p.y)); }
                    catch (System.Exception e) { Plugin.LogOnce("topview-pick", e); }
                }
                ev.Use();
                break;
            case EventType.ScrollWheel when img.Contains(ev.mousePosition):
                ZoomAt(ev.delta.y > 0f ? 1.15f : 1f / 1.15f, minimap ? (Vector2?)null : ev.mousePosition - img.position);
                ev.Use();
                break;
        }
    }

    /// <summary>Zoom by k (more nm across when k > 1); at: the picture pixel (from its top left) that stays put, null = the middle.</summary>
    private static void ZoomAt(float k, Vector2? at)
    {
        float before = Plugin.TopViewRangeNm.Value;
        float after = Mathf.Clamp(before * k, 0.5f, 400f);
        Plugin.TopViewRangeNm.Value = after;
        if (at == null || _cam == null || _rt == null) return;
        // the world point under the mouse stays under it: its offset from the centre scales with the zoom
        float wpp = before * Runner.UnitsPerNm / Mathf.Max(1, _rt.height);
        Vector2 off = at.Value - new Vector2(_rt.width * 0.5f, _rt.height * 0.5f);
        Vector3 world = (_cam.transform.right * off.x - _cam.transform.up * off.y) * wpp;
        world.y = 0f;
        _pan += world * (1f - after / before);
    }

    private static void ReadRect()
    {
        if (_rectRead) return;
        _rectRead = true;
        _rect = new Rect(Plugin.TopViewX.Value, Plugin.TopViewY.Value, 100f, 100f);
    }

    /// <summary>The mouse is over the window, or a pan that began on it is still held (its clicks and wheel are ours, not the 3D
    /// world's).</summary>
    internal static bool ContainsMouse()
    {
        if (!Showing || _rt == null || (!Minimap && !_rectRead)) return false;
        if (_dragging && Input.GetMouseButton(0)) return true;
        Vector3 m = Input.mousePosition;
        // IMGUI rects are in GUI points from the top left (the window is drawn unscaled)
        Rect bounds = Minimap ? MinimapRect() : _rect;
        return bounds.Contains(new Vector2(m.x, Screen.height - m.y));
    }

    /// <summary>Closed, mission end, mod off: the texture goes (the camera stays for the next mission).</summary>
    internal static void Release()
    {
        if (_view != null) { _view.Active = false; _view.Salvos.Clear(); }
        FreePicture();
        _lastFocus = null;
        _dragging = false;
    }

    private static void FreePicture()
    {
        if (_cam != null) _cam.targetTexture = null;   // (detached first)
        if (_rt != null) { _rt.Release(); Object.Destroy(_rt); _rt = null; }
        _hasPicture = false;
    }
}
