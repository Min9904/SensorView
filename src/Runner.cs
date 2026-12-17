using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using SeaPower;
using SeapowerUI;
using UnityEngine;

namespace SensorView;

/// <summary>One thing the player's side knows about, copied once per frame from the plotting table.</summary>
internal struct Contact
{
    internal Vector3 Pos;
    internal Vector3 Vel;      // Unity units per second
    internal RelationsState Rel; // side as the player sees it (own = Friendly): picks the NTDS outline
    internal Color Color;
    internal int Domain;       // 0 surface, 1 air, 2 subsurface
    internal bool Own, Live, Selected, Identified, IsWeapon, IsCountermeasure, Dead, IsBuoy, HasAux, IsMine, IsSurvivor;
    internal Vector3 Aux;   // buoys: where the hydrophone hangs
    internal string Line1, Line2, Line3, Line4;
    /// <summary>The layout its label was drawn with (offset and row spacing when placed).</summary>
    internal Layout Layout;
    internal ObjectBase Obj;
    /// <summary>Label lines in Runner.Lines (one stat per line); colour alpha 0 = the contact's colour.</summary>
    internal int LineStart, LineCount;
    /// <summary>Cavitating, and your side knows it (bubble rings at the propellers).</summary>
    internal bool Cavitating;
    /// <summary>Everything mode or own unit: all of its state may be shown; else only what Heard says your side detects.</summary>
    internal bool Knows;
    internal SensorSystem.SensorTypeSet Heard;
    /// <summary>Velocity relative to the selected unit (world units per second), for the relative-speed icon line.</summary>
    internal Vector3 RelVel;
    internal bool HasRel;
    /// <summary>Fair mode, how well the position is known: 0 precise (true position), 1 ellipse (the game's estimate, its error
    /// ellipse drawn), 2 frozen (the ellipse is too large to mean anything: held still, dimmed, no ellipse).</summary>
    internal int Place;
    /// <summary>0 = full strength, 1 = gone: a lost track fading out at its last known position (MapContacts).</summary>
    internal float Dim;
    /// <summary>Error ellipse in world units around Pos: semi-axes and the major axis's compass heading (radians).</summary>
    internal float EllA, EllB, EllHeading;
    /// <summary>Made-up contacts only (the menu's "?" pictures, no game object): the NTDS type ("Submarine", "Missile" ...) and letter.</summary>
    internal string MapTypeHint;
    internal char MapLetter;
    /// <summary>
    /// Fair mode, a missile your side does not track, drawn because it is aimed (commanded or locked) at the unit you follow: its model
    /// and its seeker guidance (cones, the guiding radar's beam on the target) only - no label, symbol, heading needle, velocity vector,
    /// drop line, trail, end X, datalink line or radio-command beam to the missile; those come back once your side detects it
    /// (user 2026-12-07).
    /// </summary>
    internal bool Bare;
    /// <summary>
    /// Strict fair, a contact that is not yours and not an identified ally or neutral (Runner.StrictOutsider): its name label at the
    /// map's position and nothing else - no model, symbol, needle, vector, drop line, trail, beams, cones, routes or end X (to-do 120).
    /// </summary>
    internal bool LabelOnly;
}

/// <summary>Where a fair-mode track is drawn and how sure that is (see Contact.Place).</summary>
internal struct TrackPlace
{
    /// <summary>0 true position, 1 ellipse, 2 frozen (ContactEllipses); 3 estimated - the map's position, dashed symbol (MapContacts).</summary>
    internal int State;
    internal float Dim;
    internal float A, B, Heading;
}

/// <summary>Per-frame driver: a hidden object that survives scene changes. Owns the switch, the camera swap, the drawing and the labels.</summary>
[DefaultExecutionOrder(10000)]
internal sealed class Runner : MonoBehaviour
{
    internal const float MetersPerUnit = 67.200066f;
    internal const float UnitsPerNm = 1852f / MetersPerUnit;

    private static GameObject _go;
    private static Runner _instance;
    private static bool _hooked, _inMissionBefore;
    /// <summary>Sensor View has run its mission start (view state, exceptions, texts, layouts) - QA waits for it before its first step.</summary>
    internal static bool MissionStarted => _inMissionBefore;

    internal static bool On;

    private static Camera _camera;
    private static bool _applied;
    private static int _ourMask;   // the culling mask the view last gave the camera (anything else there was written by the game)
    private static readonly List<Behaviour> _effectsBackOn = new List<Behaviour>();
    private static bool _terrainLoadedOnce;
    internal static int TerrainReloadFrames;
    private static CameraClearFlags _clearFlags;
    private static Color _background;
    private static int _cullingMask;
    private static float _farClip;
    private static readonly Dictionary<Behaviour, bool> _effects = new Dictionary<Behaviour, bool>();
    private static int _gameEffectLayers, _gameEffectLayersLogged;
    private static float _gameEffectNext;

    private static readonly List<Contact> _contacts = new List<Contact>();
    private static Vector3 _ringCenter;
    private static bool _haveRingCenter;
    private static Material _material;

    /// <summary>Back to the line material after a draw that set its own pass (game particle meshes, shock cones): GL lines use
    /// whatever pass was set last (bug list 2026-11-12 #16).</summary>
    internal static void LinePass() { if (_material != null) _material.SetPass(0); }

    private static readonly string[] EffectNames = { "Amplify", "UnderWater", "UD_Camera", "SunShafts", "SSMS", "FullscreenShader", "Bloom", "FlareLayer" };

    internal static void Ensure()
    {
        if (_go != null) return;
        try
        {
            _go = new GameObject("SensorView") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(_go);
            _instance = _go.AddComponent<Runner>();
            if (!_hooked)
            {
                _hooked = true;
                Camera.onPreCull += OnPreCull;
                Camera.onPostRender += OnPostRender;
            }
        }
        catch (Exception e)
        {
            Plugin.LogOnce("runner-create", e);
        }
    }

    // ---- per frame ------------------------------------------------------------------------------------------

    private static bool InMission()
    {
        return Singleton<CameraManager>.InstanceExists() && Singleton<GameMain>.InstanceExists() && CameraManager.Main != null
               && Globals._playerTaskforce != null;
    }

    private void Update()
    {
        try
        {
            bool inMission = InMission();
            if (!inMission)
            {
                OptionsMenu.Close();
                SetOverUi(false);
                _hits.Clear();
                _dragging = false;
                _pressOurs = _clickArmed = _clickPending = false;
                _terrainLoadedOnce = false;
                if (_inMissionBefore) { On = false; Restore(); _contacts.Clear(); Markers.Clear(); _seenWeapons.Clear(); Wakes.Clear(); Models.Forget(); Explosions.Forget(); Rounds.Forget(); Trails.Forget(); Modules.Forget(); WireBays.Forget(); _deadSince.Clear(); _held.Clear(); Scene.ForgetUnits(); Scene.ForgetPuffs(true); Scene.ForgetIlluminators();  Cats.Forget(); Arrays.Forget(); MeshReader.Forget(); Scene.ForgetCiws(); Scene.ForgetScans(); Terrain.Forget(); ForgetGameEffects(); _etas.Clear(); HomeOnJam.Forget(); _noLinkSince.Clear(); DrawLog.Forget(); _flights.Clear(); _lastErp.Clear(); _lastNoise.Clear(); _placeMemory.Clear(); _lostSince.Clear(); Extensions.MissionEnd(); }
                _inMissionBefore = false;
                return;
            }
            if (!_inMissionBefore)
            {
                _inMissionBefore = true;
                Reflect.CheckOnce();   // once: is every game / mod part read by name still there
                Style.Reload();
                Exceptions.Load();   // SensorViewExceptions.ini of Sensor View and of every ticked mod
                Tx.Load();           // SensorViewText.ini (words)
                Layouts.Load();      // SensorViewLayout.ini (label layouts)
                On = Plugin.Active && Plugin.StartOn.Value;
                Plugin.Log.LogInfo($"Mission start: active={Plugin.Active}, sensor view {(On ? "ON" : "OFF")}");
                try { Extensions.MissionStart(); }
                catch (Exception e) { Plugin.LogOnce("extensions-start", e); }
                Problems.MissionStart();   // one short note under the main button when anything is off (to-do 78)
            }
            Relocation.Ensure();   // joins the game's world-move event of each mission (bug list 2026-11-12 #1)
            try { FollowHideOption(); }   // the game's Hide Unidentified In 3D switches strict fair on and off (to-do 120)
            catch (Exception e) { Plugin.LogOnce("strict-follow", e); }
            if (Plugin.DebugCommands.Value) PollDebugCommands();   // only when asked for (bug list 2026-11-12 #34: ran in every game)
            if (!Plugin.Active)
            {
                if (On) On = false;
            }
            else if (Plugin.ToggleKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.ToggleKey.Value) && !OptionsMenu.Typing)
            {
                // Shift + the key: the options menu; the key alone: the view
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) OptionsMenu.Toggle();
                else Toggle();
            }
            else if (Plugin.PresetKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.PresetKey.Value) && !OptionsMenu.Typing)
                Flash(OptionsMenu.CyclePreset());
            if (!On && _applied) Restore();
            if (!On && !_applied) _camera = null;
            if (Plugin.Active) UpdateMouse();
            else SetOverUi(false);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("runner-update", e);
        }
    }

    private static float _lastCommandCheck;

    /// <summary>
    /// Once a real second, run the lines of debug-command.txt (one QA action each, '#' starts a comment) and delete the file. Each
    /// command and its result go to debug/commands.log and LogOutput.log, so a test can drive a running game without restarting it.
    /// </summary>
    private static void PollDebugCommands()
    {
        if (Time.realtimeSinceStartup - _lastCommandCheck < 1f) return;
        _lastCommandCheck = Time.realtimeSinceStartup;
        DebugState.CheckTimeouts();
        string path = Path.Combine(Plugin.ModDirectory, "debug-command.txt");
        string[] lines;
        try
        {
            if (!File.Exists(path)) return;
            lines = File.ReadAllLines(path);
            File.Delete(path);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("debug-command", e);
            return;
        }
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            string result;
            try { result = QA.RunCommand(line); }
            catch (Exception e) { result = "failed: " + e.Message; }
            DebugState.LogCommand(line, result);
        }
    }

    /// <summary>The options menu (IMGUI: on top of the game's windows, unlike the TextGL HUD).</summary>
    private void OnGUI()
    {
        if (!OptionsMenu.Open) return;
        if (!_inMissionBefore || !Plugin.Active) { OptionsMenu.Close(); return; }
        OptionsMenu.Draw();
    }

    private void LateUpdate()
    {
        try
        {
            _collectWatch.Restart();
            if (_clickPending)
            {
                _clickPending = false;
                // (before Collect: against the contacts as they were drawn when the click was made)
                try { if (On && InMission()) ClickPick(); }
                catch (Exception e) { Plugin.LogOnce("click-pick", e); }
            }
            if (On && InMission()) { Collect(); Radome.Service(); Perf.Collected(_collectWatch.Elapsed.TotalMilliseconds); }
            else if (_contacts.Count > 0) _contacts.Clear();
        }
        catch (Exception e)
        {
            Plugin.LogOnce("runner-collect", e);
        }
        // extension modules: last frame's times, contacts in / out events, their Frame call (each module guards itself)
        if (On && InMission())
        {
            try { Extensions.AfterCollect(_contacts); }
            catch (Exception e) { Plugin.LogOnce("extensions-frame", e); }
        }
        // the master switch stops these too (bug list 2026-11-12 #32): off = treated as out of a mission, so the listener goes back
        try { Perf.Frame(InMission() && Plugin.Active); }
        catch (Exception e) { Plugin.LogOnce("perf-log", e); }
        try { SoundListener.Service(InMission() && Plugin.Active); }
        catch (Exception e) { Plugin.LogOnce("sound-listener", e); }
    }

    private static string _flash;
    private static float _flashUntil;

    /// <summary>A short note under the main button for 3 s (e.g. the preset the preset key loaded).</summary>
    internal static void Flash(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        _flash = text;
        _flashUntil = Time.unscaledTime + 3f;
        Plugin.Log.LogInfo(text);
    }

    internal static void Toggle()
    {
        On = !On;
        Plugin.Log.LogInfo("Sensor view " + (On ? "ON" : "OFF"));
    }

    // ---- camera swap ----------------------------------------------------------------------------------------

    private static void OnPreCull(Camera cam)
    {
        if (!On || cam == null) return;
        try
        {
            if (cam != CameraManager.Main) return;
            // hybrid view: the game's own 3D picture stays (camera, models, terrain, water, effects untouched); the overlay is drawn
            // on top in OnPostRender. Keep _applied false so switching hybrid off applies the normal sensor view again next frame.
            if (Plugin.HybridView.Value)
            {
                if (_applied) Restore();
                _camera = cam;
                return;
            }
            // the game's loading screen waits for the initial terrain chunks, which need the normal camera: take over only after that.
            // Only the first load of a mission counts - the flag drops again whenever new chunks are queued (jumping the camera to a
            // far unit), and handing the camera back then flashed the normal view.
            if (!_terrainLoadedOnce)
            {
                if (Singleton<TerrainManager>.InstanceExists())
                {
                    if (!Singleton<TerrainManager>.Instance.IsInitialLoadingDone)
                    {
                        if (_applied) Restore();
                        return;
                    }
                    _terrainLoadedOnce = true;
                }
            }
            else if (Singleton<TerrainManager>.InstanceExists() && !Singleton<TerrainManager>.Instance.IsInitialLoadingDone)
                TerrainReloadFrames++;   // for QA: frames that used to flash the normal view
            if (!_applied || _camera != cam) Apply(cam);
            // the game rewrites the mask itself now and then (camera diving under / coming out of the sea): what it wrote is the mask
            // to hand back later, not the one saved when the view was switched on (to-do 88: effects missing after a switch)
            else if (cam.cullingMask != _ourMask) _cullingMask = cam.cullingMask;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Style.Background;
            cam.cullingMask = Plugin.GameEffectsOverlay.Value ? GameEffectLayers() : 0;
            // game lighting: our models join the camera's own render pass on a free layer, lit by the game's sun and sky
            if (ModelShade.On && Plugin.ShadeGameLighting.Value && Models.LitLayer(_cullingMask) >= 0 && Models.GameLit)
            {
                cam.cullingMask |= 1 << Models.LitLayer(_cullingMask);
                Models.Submit(cam, _contacts);
            }
            // far contacts: their symbols and models are 3D geometry and would be clipped at the game camera's far plane while their
            // labels (screen space) still show - push the far plane out past the farthest contact, only when one is beyond it
            float far = FarPlaneFor(cam);
            if (!Mathf.Approximately(cam.farClipPlane, far)) cam.farClipPlane = far;
            _ourMask = cam.cullingMask;
            _effectsBackOn.Clear();
            foreach (var kv in _effects)
            {
                if (kv.Key == null || !kv.Key.enabled) continue;
                kv.Key.enabled = false;
                if (!kv.Value) _effectsBackOn.Add(kv.Key);   // off when the view came on, switched on by the game since: on again afterwards
            }
            for (int i = 0; i < _effectsBackOn.Count; i++) _effects[_effectsBackOn[i]] = true;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("precull", e);
        }
    }

    /// <summary>
    /// The far plane the view needs: the game camera's own, or just past the farthest contact in front of the camera when one lies beyond
    /// it (so the near-range depth precision of the terrain pass stays as it was in the usual case). At most ~7000 nm.
    /// </summary>
    private static float FarPlaneFor(Camera cam)
    {
        float far = _farClip > 0f ? _farClip : cam.farClipPlane;
        Vector3 p = cam.transform.position, f = cam.transform.forward;
        float deepest = 0f;
        for (int i = 0; i < _contacts.Count; i++)
        {
            float d = Vector3.Dot(_contacts[i].Pos - p, f);
            if (d > deepest) deepest = d;
        }
        for (int i = 0; i < Markers.Count; i++)
        {
            float d = Vector3.Dot(Markers[i].Pos - p, f);
            if (d > deepest) deepest = d;
        }
        if (deepest * 1.05f <= far) return far;
        return Mathf.Min(deepest * 1.25f + 50f, 200000f);
    }

    private static void Apply(Camera cam)
    {
        if (_applied) Restore();
        _camera = cam;
        _clearFlags = cam.clearFlags;
        _background = cam.backgroundColor;
        _cullingMask = cam.cullingMask;
        _ourMask = _cullingMask;
        _farClip = cam.farClipPlane;
        _effects.Clear();
        var names = new List<string>();
        foreach (Behaviour b in cam.GetComponents<Behaviour>())
        {
            if (b == null || b is Camera) continue;
            string n = b.GetType().Name;
            if (Plugin.GlowBloom.Value && n.IndexOf("Bloom", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            foreach (string part in EffectNames)
            {
                if (n.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _effects[b] = b.enabled;
                names.Add(n + (b.enabled ? "" : "(off)"));
                break;
            }
        }
        _applied = true;
        Plugin.Log.LogInfo($"Camera swapped: mask {_cullingMask:X} flags {_clearFlags}, far plane {_farClip:F0} units ({_farClip / UnitsPerNm:F0} nm); effects switched off: {string.Join(", ", names)}");
    }

    private static readonly Dictionary<ParticleSystem, ParticleSystemCullingMode> _simCulling = new Dictionary<ParticleSystem, ParticleSystemCullingMode>();

    /// <summary>No camera sees the scene in the sensor view and Unity may pause a system nobody sees: keep it simulating, and
    /// remember its own culling mode so Restore can hand it back (bug list 2026-11-12 #17: it was never switched back).</summary>
    internal static void KeepSimulating(ParticleSystem s)
    {
        if (s == null) return;
        ParticleSystem.MainModule m = s.main;
        if (m.cullingMode == ParticleSystemCullingMode.AlwaysSimulate) return;
        if (_simCulling.Count < 4000) _simCulling[s] = m.cullingMode;
        m.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
    }

    private static void RestoreSimulating()
    {
        foreach (var kv in _simCulling)
            if (kv.Key != null) { ParticleSystem.MainModule m = kv.Key.main; m.cullingMode = kv.Value; }
        _simCulling.Clear();
    }

    private static void Restore()
    {
        if (!_applied) return;
        _applied = false;
        try { RestoreSimulating(); } catch (System.Exception e) { Plugin.LogOnce("restore-culling", e); }
        try
        {
            if (_camera != null)
            {
                _camera.clearFlags = _clearFlags;
                _camera.backgroundColor = _background;
                _camera.cullingMask = _cullingMask;
                if (_farClip > 0f) _camera.farClipPlane = _farClip;
            }
            foreach (var kv in _effects)
                if (kv.Key != null && kv.Value) kv.Key.enabled = true;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("restore", e);
        }
        _effects.Clear();
        _camera = null;
    }

    /// <summary>
    /// Layers the game's own effects render on, for the raw testing overlay. Collected from the active particle / trail / line
    /// renderers at most every two real seconds; a layer that also carries a unit's mesh is never let through (that would draw the
    /// unit models). Logged once whenever the set changes.
    /// </summary>
    private static int GameEffectLayers()
    {
        float now = Time.realtimeSinceStartup;
        if (now < _gameEffectNext) return _gameEffectLayers;
        _gameEffectNext = now + 2f;
        int mask = 0;
        int unitLayers = UnitMeshLayers();
        AddRendererLayers<ParticleSystemRenderer>(unitLayers, ref mask);
        AddRendererLayers<TrailRenderer>(unitLayers, ref mask);
        AddRendererLayers<LineRenderer>(unitLayers, ref mask);
        _gameEffectLayers = mask;
        if (mask == _gameEffectLayersLogged) return mask;
        _gameEffectLayersLogged = mask;
        var names = new List<string>();
        for (int i = 0; i < 32; i++)
            if ((mask & (1 << i)) != 0) names.Add(i + ":" + (LayerMask.LayerToName(i) ?? ""));
        Plugin.Log.LogInfo("Game effects overlay: letting layers through: " + (names.Count == 0 ? "none" : string.Join(", ", names)));
        return mask;
    }

    private static int UnitMeshLayers()
    {
        int mask = 0;
        foreach (ObjectBase o in UnityEngine.Object.FindObjectsOfType<ObjectBase>())
        {
            if (o == null) continue;
            foreach (MeshRenderer r in o.GetComponentsInChildren<MeshRenderer>(true))
                if (r != null) mask |= 1 << r.gameObject.layer;
        }
        return mask;
    }

    private static void AddRendererLayers<T>(int exclude, ref int mask) where T : Renderer
    {
        foreach (T r in UnityEngine.Object.FindObjectsOfType<T>())
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            int layer = r.gameObject.layer;
            if ((exclude & (1 << layer)) != 0) continue;
            mask |= 1 << layer;
        }
    }

    /// <summary>The raw game-effects switch changed: drop the cached layer set and put the camera mask right immediately.</summary>
    internal static void GameEffectsChanged()
    {
        _gameEffectNext = 0f;
        _gameEffectLayers = 0;
        _gameEffectLayersLogged = 0;
        if (!_applied || _camera == null || Plugin.HybridView.Value) return;
        _camera.cullingMask = Plugin.GameEffectsOverlay.Value ? GameEffectLayers() : 0;
        _ourMask = _camera.cullingMask;
    }

    private static void ForgetGameEffects()
    {
        _gameEffectNext = 0f;
        _gameEffectLayers = 0;
        _gameEffectLayersLogged = 0;
    }

    // ---- what the player's side knows -----------------------------------------------------------------------

    private sealed class FlightLog
    {
        internal Vector3 Last;
        internal float Distance;
        internal int Frame;
    }

    private static readonly Dictionary<ObjectBase, FlightLog> _flights = new Dictionary<ObjectBase, FlightLog>();
    private static double _lastCollectTime = -1.0;

    private static void Collect()
    {
        _contacts.Clear();
        Lines.Clear();
        Imprecise.Clear();
        Bare.Clear();
        LabelOnly.Clear();
        Collected.Clear();
        DrawnShift.Clear();
        _seenGroups.Clear();
        ModelOnly.Clear();
        PlacePrecise = PlaceEllipse = PlaceFrozen = PlaceMapTrue = PlaceMapEstimated = PlaceMapLost = 0;
        PlaceLog.Clear();
        DetectedTowedDecoys.Clear();
        Fans.Clear();
        foreach (var list in Wakes.Values) list.Clear();
        PingPong.Clear();
        _haveRingCenter = false;
        if (Time.frameCount - _lastCollectFrame > 5)
        {
            _seenWeapons.Clear();
            Markers.Clear();
        }
        _prevCollectFrame = _lastCollectFrame;
        _lastCollectFrame = Time.frameCount;
        CollectFrame++;
        ActiveObject = null;
        Taskforce us = Globals._playerTaskforce;
        if (us == null) return;
        ObjectBase active = Singleton<ObjectsManager>.InstanceExists() ? Singleton<ObjectsManager>.Instance.getActiveObject() : null;
        ActiveObject = active;
        // what the camera follows (RenderPosition.SelectedObject - can be a weapon), else the selected unit
        Spectated = Singleton<RenderPosition>.InstanceExists() ? Singleton<RenderPosition>.Instance.getSelectedObject() : null;
        if (Spectated == null || Spectated.IsDestroyed && !(Spectated is WeaponBase)) Spectated = active;
        FindWakeTargets(us);
        if (active != null)
        {
            _ringCenter = active.transform.position;
            _haveRingCenter = true;
        }
        double now = GameTime.missionElapsedTime;
        float dt = _lastCollectTime < 0.0 ? 0f : Mathf.Clamp((float)(now - _lastCollectTime), 0f, 5f);
        _lastCollectTime = now;

        if (Plugin.Visibility.Value == Plugin.VisibilityMode.Everything)
        {
            if (!Singleton<ObjectsManager>.InstanceExists()) return;
            List<ObjectBase> all = Singleton<ObjectsManager>.Instance._listOfAllObjects;
            for (int i = 0; i < all.Count; i++)
            {
                ObjectBase obj = all[i];
                if (obj == null || !Wanted(obj._type) || !obj.gameObject.activeInHierarchy) continue;
                if (obj.IsDestroyed && (obj is WeaponBase || obj is WakeBubble || !Plugin.ShowDestroyed.Value)) continue;
                if (obj is WakeBubble) continue;   // wakes come from WakeBubbleRegistry below (each bubble once)
                bool own = obj._taskforce == us;
                RelationsState rel = own ? RelationsState.Friendly : us.RelationshipTo(obj._taskforce);
                Add(obj, obj.transform.position, true, true, own, rel, obj.UnityVelocityVector, active, dt);
            }
            // every ship's wake bubbles (0.9.1 keeps them in WakeBubbleRegistry, not in _listOfAllObjects - 2026-12-15)
            if (Plugin.ShowWakeBubbles.Value) CollectRegistryWakes(us, false);
        }
        else
        {
            var table = us.PlottingTable;
            if (table == null) return;
            var vehicles = table.Vehicles;
            // missile groups (SS-N-12 / SS-N-19 salvos on one datalink): one member held by your table shows the whole group
            for (int i = 0; i < vehicles.Count; i++)
            {
                if (!(vehicles[i]?.Object is Missile gm) || gm._missileGroup == null || gm.IsDestroyed || gm._taskforce == us) continue;
                _seenGroups.TryGetValue(gm._missileGroup, out bool known);
                _seenGroups[gm._missileGroup] = known || vehicles[i].Identified.Value;
            }
            for (int i = 0; i < vehicles.Count; i++)
            {
                Vehicle v = vehicles[i];
                ObjectBase obj = v?.Object;
                if (obj == null) continue;
                if (obj.IsDestroyed && (obj is WeaponBase || !Plugin.ShowDestroyed.Value)) continue;
                bool own = obj._taskforce == us;
                Vector3 pos;
                bool live, estimated = false;
                SensorSystem.SensorTypeSet heardNow = AllSensors;
                TrackPlace place = default;
                if (own)
                {
                    pos = obj.transform.position;
                    live = true;
                }
                else
                {
                    // only a bearing (passive sonar / ESM without a fix): the game's map shows a bearing fan, so do we
                    var fan = v.BearingFan;
                    if (fan != null)
                    {
                        if (StrictOutsider(obj)) continue;   // strict fair: no position, so no label - and nothing else is drawn
                        AddFan(v, fan, us);
                        continue;
                    }
                    if (!v.KnownUnityPosition.HasValue) continue;
                    // where it is drawn depends on how well the position is known (Placement): precise = where it really is, every
                    // frame; else the game's estimate with its error ellipse, or held still when the ellipse is too large to mean anything
                    heardNow = FreshSensors(v, out bool precise);
                    pos = Plugin.ContactEllipses.Value ? Placement(v, obj, precise, out place) : obj.transform.position;
                    // lost = the game's own "contact faded" (dormant); a passive / motion-analysis solution without a fresh fix is
                    // still held, only estimated
                    live = !v.IsDormant.Value;
                    estimated = live && !v.HasLiveTrack;
                    if (Plugin.MapContacts.Value && !Plugin.ContactEllipses.Value)
                    {
                        pos = MapPlace(v, obj, precise, live, out place);
                        if (place.Dim >= 1f) continue;   // a lost track that has faded out
                    }
                }
                bool identified = own || v.Identified.Value;
                string name = null;
                if (identified && !own && v.Class.HasValue) name = ClassDisplayName(obj, v.Class.Value.Value);
                int before = _contacts.Count;
                Add(obj, pos, live, identified, own, own ? RelationsState.Friendly : v.CurrentRelationship(), v.UnityVelocityVector, active, dt, name, estimated,
                    heardNow, place);
                if (place.State != 0)
                {
                    Imprecise.Add(obj);
                    // where its stand-in is drawn, so beams from its radars start there too (Scene.SensorBeam)
                    if (!own && _contacts.Count > before) DrawnShift[obj] = _contacts[_contacts.Count - 1].Pos - obj.transform.position;
                }
            }
            // weapons going for one of your aircraft: the crew sees them coming even when the side has no track on them
            // (not in strict fair: only tracked weapons, as the game's map shows them)
            if (!Plugin.Strict && (Plugin.ShowOtherWeapons.Value || Plugin.ShowWeaponsAtUs.Value) && Singleton<ObjectsManager>.InstanceExists())
            {
                Vector3 eye = _camera != null ? _camera.transform.position : (CameraManager.Main != null ? CameraManager.Main.transform.position : Vector3.zero);
                foreach (WeaponBase w in Singleton<ObjectsManager>.Instance._listOfAllWeapons)
                {
                    if (w == null || w.IsDestroyed || w._launchTime <= 0.0 || w._taskforce == us) continue;
                    if (table.VehicleForObject(w) != null) continue;
                    // and every anti-air missile (air-to-air, surface-to-air at an aircraft or missile - not one in ground-attack mode), and
                    // every missile of a group your table holds one member of (named if that one is identified)
                    bool inGroup = w is Missile gw && gw._missileGroup != null && _seenGroups.TryGetValue(gw._missileGroup, out bool groupKnown);
                    // (and a missile at the unit you follow - e.g. an anti-ship missile at your spectated ship: bare, below)
                    if (AtOwnAircraft(w, us) || AntiAirShown(w) || inGroup || (w is Missile && AtSpectated(w)))
                    {
                        bool named = !inGroup || AtOwnAircraft(w, us) || AntiAirShown(w) || _seenGroups[((Missile)w)._missileGroup];
                        // a missile your side does not see, aimed at the unit you follow: model and guidance only (Contact.Bare,
                        // user 2026-12-07: missiles only, only those at the spectated unit)
                        _addBare = w is Missile && AtSpectated(w);
                        Add(w, w.transform.position, true, named, false, us.RelationshipTo(w._taskforce), w.UnityVelocityVector, active, dt);
                        _addBare = false;
                        continue;
                    }
                    // an anti-ship / land-attack missile nobody tracks, close to the camera: its model only - no symbol, label, cones or end X
                    // (not while the game hides unidentified things in 3D: then only what your side tracks is drawn)
                    if (!HideActive && w is Missile && WeaponShown(w, false, us) && (w.transform.position - eye).sqrMagnitude <= NearbyModelUnits * NearbyModelUnits)
                        ModelOnly.Add((w, RelationColor(us.RelationshipTo(w._taskforce))));
                }
            }
            // countermeasures: chaff and noisemakers are not plotting-table tracks, so draw your own and those dropped by a unit your side
            // tracks (an enemy towed decoy only when the table holds it - added above)
            if (Plugin.CountermeasuresBy.Any && Singleton<ObjectsManager>.InstanceExists())
            {
                List<ObjectBase> objs = Singleton<ObjectsManager>.Instance._listOfAllObjects;
                for (int i = 0; i < objs.Count; i++)
                {
                    ObjectBase o = objs[i];
                    if (!IsCountermeasureType(o) || o.IsDestroyed || !o.gameObject.activeInHierarchy) continue;
                    if (table.VehicleForObject(o) != null) continue;
                    bool mine = o._taskforce == us;
                    if (!mine)
                    {
                        if (o is Noisemaker nm && nm._isTowedDecoy) continue;
                        ObjectBase from = (o as WeaponBase)?._launchPlatform;
                        if (from == null || !Visible(from)) continue;
                    }
                    Add(o, o.transform.position, true, true, mine, mine ? RelationsState.Friendly : us.RelationshipTo(o._taskforce),
                        o.UnityVelocityVector, active, dt);
                }
            }
            // wakes of own ships and of ships your side is tracking
            if (Plugin.ShowWakeBubbles.Value) CollectRegistryWakes(us, true);
        }

        Reap();
        if (Time.frameCount % 300 == 0)
        {
            var stale = new List<ObjectBase>();
            foreach (var kv in _flights)
                if (kv.Key == null || kv.Key.IsDestroyed || Time.frameCount - kv.Value.Frame > 36000) stale.Add(kv.Key);
            foreach (var k in stale) _flights.Remove(k);   // (a destroyed key compares == null: remove it anyway)
            // kept while the weapon lives (bug list 2026-11-12 #6: a 200-frame gap out of sight restarted the distance from 0 while
            // the flight time kept counting); the long limit only stops a leak
        }
    }

    private static bool Wanted(ObjectBase.ObjectType t)
    {
        switch (t)
        {
            case ObjectBase.ObjectType.Chaff:
            case ObjectBase.ObjectType.Noisemaker:
            case ObjectBase.ObjectType.Decoy:
                return Plugin.CountermeasuresBy.Any;
            case ObjectBase.ObjectType.Wakebubble:
                return Plugin.ShowWakeBubbles.Value;
            case ObjectBase.ObjectType.Other:
            case ObjectBase.ObjectType.Projectile:
            case ObjectBase.ObjectType.AI_Marker:
            case ObjectBase.ObjectType.Any:
                return false;
            default:
                return true;
        }
    }

    private const SensorSystem.SensorTypeSet AllSensors = (SensorSystem.SensorTypeSet)0x7FF;

    /// <summary>Label lines of this frame's contacts (Contact.LineStart / LineCount); colour alpha 0 = the contact's colour.</summary>
    internal static readonly LabelLines Lines = new LabelLines();

    /// <summary>When each unit was first seen destroyed (game seconds), so it can disappear DestroyedSeconds later.</summary>
    private static readonly Dictionary<ObjectBase, double> _deadSince = new Dictionary<ObjectBase, double>();

    private static bool GoneLongDead(ObjectBase obj)
    {
        if (Plugin.KeepDestroyed.Value) return false;   // (was Full mode) destroyed units stay until the game removes them
        float keep = Plugin.DestroyedHideSeconds.Value;
        double now = GameTime.missionElapsedTime;
        if (!_deadSince.TryGetValue(obj, out double since))
        {
            _deadSince[obj] = now;
            if (_deadSince.Count > 400) PruneDead();
            return false;
        }
        return keep > 0f && now - since > keep;
    }

    private static void PruneDead()
    {
        var gone = new List<ObjectBase>();
        foreach (var kv in _deadSince) if (kv.Key == null) gone.Add(kv.Key);
        foreach (ObjectBase k in gone) _deadSince.Remove(k);
    }

    /// <summary>A contact with a plain label (countermeasures, survivors, sonobuoys, mines): Line1 to Line4, each when set.</summary>
    /// <summary>A plain label (countermeasures, survivors, sonobuoys, mines): the values already in LF, laid out by its type's layout.</summary>
    /// <summary>Set around an Add: the contact is Bare (model and guidance only, no label lines).</summary>
    private static bool _addBare;
    /// <summary>This frame's Bare weapons (Contact.Bare): Scene draws no datalink line and no radio-command beam to them.</summary>
    internal static readonly HashSet<ObjectBase> Bare = new HashSet<ObjectBase>();

    private static void AddPlain(Contact c, string type)
    {
        c.LineStart = Lines.Count;
        c.Layout = Layouts.For(type, c.Obj);
        c.Layout?.Render(LF, Lines);
        if (Lines.Count > c.LineStart) Extensions.Label(c.Obj, c.Obj is WeaponBase, c.Own || Plugin.AllUnits, false, Lines, c.LineStart);
        if (!c.Own && StrictOutsider(c.Obj))
        {
            // strict fair: an outsider's sonobuoy, mine, survivors: the name only, nothing else (Contact.LabelOnly)
            bool hadLabel = Lines.Count > c.LineStart;
            if (hadLabel) Lines.RemoveRange(c.LineStart, Lines.Count - c.LineStart);
            if (hadLabel && !string.IsNullOrEmpty(c.Line1)) Lines.Add("name", (c.Line1, default));
            c.LabelOnly = true;
            c.HasAux = false;
            LabelOnly.Add(c.Obj);
        }
        c.LineCount = Lines.Count - c.LineStart;
        _contacts.Add(c);
        if (c.Obj != null) Collected.Add(c.Obj);
    }

    /// <summary>One contact; an exception in one object only drops that object (bug list 2026-11-12 #4: it used to end Collect
    /// for every object after it, every frame).</summary>
    private static void Add(ObjectBase obj, Vector3 pos, bool live, bool identified, bool own, RelationsState rel, Vector3 vel,
                            ObjectBase active, float dt, string knownName = null, bool estimated = false,
                            SensorSystem.SensorTypeSet heard = AllSensors, TrackPlace place = default)
    {
        try { AddOne(obj, pos, live, identified, own, rel, vel, active, dt, knownName, estimated, heard, place); }
        catch (System.Exception e) { Plugin.LogOnce("collect-add", e); }
    }

    private static void AddOne(ObjectBase obj, Vector3 pos, bool live, bool identified, bool own, RelationsState rel, Vector3 vel,
                               ObjectBase active, float dt, string knownName, bool estimated,
                               SensorSystem.SensorTypeSet heard, TrackPlace place)
    {
        // launch transients (the game's short-lived marker for a heard / seen launch) are not drawn (user 2026-10-28)
        if (obj is LaunchTransient) return;
        WeaponBase weapon = obj as WeaponBase;
        bool isWeapon = weapon != null;
        // strict fair: not yours, not an identified ally or neutral - its name at the map's position, nothing else (Contact.LabelOnly)
        bool labelOnly = StrictOutsider(obj);
        if (IsCountermeasureType(obj))
        {
            if (labelOnly) return;   // another side's chaff, flares, decoys: the game's own effect only
            if (!Plugin.CountermeasuresBy.On(Cats.Of(obj)) || !(own ? Plugin.ShowOwnWeapons.Value : Plugin.ShowOtherWeapons.Value)) return;
            if (obj is Noisemaker towed && towed._isTowedDecoy)
            {
                if (!TowedDecoyOut(towed)) return;
                // drawn with its tow cable (an open pyramid at the cable end, labelled) wherever cables are drawn
                // the owner's own Beams switch, the one Scene uses for the cable (bug list 2026-11-12 #9 / #28: Ship-or-Sub dropped a
                // ship's decoy with Ship beams off and Sub beams on, and its cable was not drawn either)
                // (a ship's: its own Towed decoys switch, Scene.TowShown)
                if (towed._launchPlatform != null && Scene.TowShown(towed._launchPlatform, Scene.TowKind.Decoy))
                {
                    if (Plugin.Visibility.Value == Plugin.VisibilityMode.Everything || own) return;
                    // fair mode: an enemy towed decoy your side has detected is drawn with its cable too
                    DetectedTowedDecoys.Add(towed);
                    return;
                }
            }
            if (OutOfView(pos)) return;
            // chaff and flares: no label (to-do 123) - the contact stays, for the game's own effect (GameFx) and capture lines
            if (Scene.ChaffAsIs && Scene.KindOfCm(obj) == Scene.CmKind.Chaff)
            {
                _contacts.Add(new Contact
                {
                    Pos = pos, Color = Style.Countermeasure, Live = live, IsCountermeasure = true, Obj = obj, Own = own,
                    LineStart = Lines.Count, LineCount = 0, Domain = pos.y > 0.3f ? 1 : pos.y < -0.02f ? 2 : 0,
                });
                Collected.Add(obj);
                return;
            }
            string cmName = CountermeasureName(obj);
            try { cmName += CountermeasureState(obj, pos); }
            catch (Exception e) { Plugin.LogOnce("cm-state", e); }
            LF.Begin(obj, own || Plugin.AllUnits);
            LF.Set("name", cmName);
            AddPlain(new Contact
            {
                Pos = pos, Color = Style.Countermeasure, Live = live, IsCountermeasure = true, Line1 = LookSettings.CountermeasureLabels.Of(Cats.Of(obj)) ? cmName : null, Obj = obj,
                Domain = pos.y > 0.3f ? 1 : pos.y < -0.02f ? 2 : 0,
            }, "countermeasure");
            return;
        }
        if (isWeapon && weapon._launchTime <= 0.0) return;
        if (weapon is Bomb carried && carried._ap != null)
        {
            // drop tanks (Bomb subtype Fueltank) are not weapons for this view
            if (carried._ap._subType == Ammunition.Type.Fueltank) return;
            // ejected aircrew come down as a Bomb of subtype Paratrooper (all_pilot, usn_pilot_* ...): gray like the raft they become
            if (carried._ap._subType == Ammunition.Type.Paratrooper)
            {
                if (!Plugin.ShowSurvivors.Value || OutOfView(pos)) return;
                string file = carried._ap._ammunitionFileName ?? "";
                string who = (file.IndexOf("pilot", StringComparison.OrdinalIgnoreCase) >= 0 ? S.EjectedPilot : S.Paratrooper).T;
                LF.Begin(obj, own || Plugin.AllUnits);
                LF.Set("name", who);
                AddPlain(new Contact
                {
                    Pos = pos, Vel = vel, Color = Style.Survivors, Live = live, Obj = obj, Own = own, Identified = true, IsSurvivor = true,
                    Rel = own ? RelationsState.Friendly : rel,
                    Domain = pos.y > 0.02f ? 1 : 0, Line1 = who,
                }, "paratrooper");
                return;
            }
        }
        // the game models a sonobuoy as a Bomb with ammunition subtype Sonobuoy
        if (weapon is Bomb buoy && buoy._ap != null && buoy._ap._subType == Ammunition.Type.Sonobuoy)
        {
            if (!Plugin.ShowSonobuoys.Value || OutOfView(pos)) return;
            bool hasPhone = false;
            float passiveKm = 0f, activeKm = 0f;
            Vector3 phone = pos;
            foreach (SensorSystem s in buoy._sensors)
            {
                if (!(s is SensorSystemSonar)) continue;
                SonarParameters bsp = (s as SensorSystemSonar)._sonar?._sp;
                if (bsp != null)
                {
                    passiveKm = Mathf.Max(passiveKm, bsp._passiveRangeInKm);
                    activeKm = Mathf.Max(activeKm, bsp._activeRangeInKm);
                }
                phone = s.SensorPosition;
                hasPhone = true;
            }
            bool falling = pos.y > 0.3f;
            string bname = buoy.ClassNameShort;
            // range (passive and active on one line, nm) and the time left (HH:MM) of your own buoys, or any in Everything mode
            string rangeLine = null, activeLine = null, lifeLine = null;
            if (own || Plugin.Visibility.Value == Plugin.VisibilityMode.Everything)
            {
                const float nmPerKm = 1f / 1.852f;
                rangeLine = passiveKm > 0f ? $"{passiveKm * nmPerKm:F1}" : null;
                activeLine = activeKm > 0f ? $"{activeKm * nmPerKm:F1}" : null;
                float lifeSec = buoy.Deployed.Value ? buoy.RemainingLife.Value : buoy._ap._lifeTime;
                int lifeMin = Mathf.Max(0, (int)(lifeSec / 60f));
                lifeLine = $"{lifeMin / 60:00}:{lifeMin % 60:00}";
            }
            string layerSide = hasPhone && !falling && phone.y < 0f ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Scene.LayerSide(phone).Trim()) : "";
            string buoyName = string.IsNullOrEmpty(bname) ? S.Sonobuoy.T : bname;
            LF.Begin(obj, own || Plugin.AllUnits);
            LF.Set("name", buoyName);
            LF.Flag("falling", falling, S.Falling);
            if (!falling) LF.Set("layer", layerSide);   // the hydrophone's side of the layer, nothing when there is no layer
            LF.Set("passive", rangeLine);
            LF.Set("active", activeLine);
            LF.Set("life", lifeLine);
            AddPlain(new Contact
            {
                Pos = pos, Color = own ? Style.Own : Style.Buoy, Live = live, IsBuoy = true, Obj = obj, Own = own,
                Domain = falling ? 1 : 0, Identified = identified, HasAux = hasPhone && !falling && phone.y < pos.y - 0.01f, Aux = phone,
                Line1 = buoyName,
            }, "sonobuoy");
            return;
        }
        bool selected = obj == active;
        if (own && !isWeapon && !Plugin.ShowOwnUnits.Value && !selected) return;
        if (obj._obp != null && obj._obp._unitRoles.Contains(ObjectBaseParameters.UnitRoles.SeaMine))
        {
            if (!Plugin.ShowMines.Value || obj.IsDestroyed || OutOfView(pos)) return;
            LF.Begin(obj, own || Plugin.AllUnits);
            LF.Set("name", S.Mine.T);
            if (pos.y < -0.01f) Height(2, pos, false);
            AddPlain(new Contact
            {
                Pos = pos, Color = Style.Mine, Live = live, IsMine = true, Obj = obj, Own = own, Identified = identified,
                Domain = pos.y < -0.02f ? 2 : 0, Line1 = S.Mine.T,
            }, "mine");
            return;
        }

        int domain = DomainOf(obj._type);   // the game's own track kind (Track.FromObjectType), shown on its map for every track
        // a torpedo still in the air (dropped by an aircraft, under its parachute, off an ASROC) is drawn where it falls, not on the sea
        if (isWeapon && domain == 2 && pos.y > 0.02f) domain = 1;
        // other sides' surface tracks sit on the sea; a land unit sits on the ground (sea level put a hill-top site's symbol, label and model
        // under the hill): its own height where it is drawn at its real spot, else the ground height at the estimated spot
        if (!own && domain == 0)
        {
            if (!(obj is LandUnit)) pos.y = 0f;
            else
            {
                Vector3 real = obj.transform.position;
                if (new Vector2(pos.x - real.x, pos.z - real.z).sqrMagnitude < 1e-6f) pos.y = real.y;
                else
                {
                    try { pos.y = Mathf.Max(0f, Terrain.HeightAt(pos)); }
                    catch (Exception e) { Plugin.LogOnce("land-height", e); pos.y = 0f; }
                }
            }
        }
        else if (!own && domain == 2 && pos.y > 0f) pos.y = 0f;
        // strict fair: the map gives no depth - an outsider under water is labelled on the surface above its track
        if (labelOnly && domain == 2) pos.y = 0f;
        bool dead = obj.IsDestroyed;
        if (dead && !isWeapon && GoneLongDead(obj)) return;

        Color color;
        bool raft = obj._obp != null && obj._obp._unitRoles.Contains(ObjectBaseParameters.UnitRoles.LifeRaft);
        if (dead) color = Style.Destroyed;
        else if (raft) color = Style.Survivors;
        else if (own) color = Style.Own;
        else
        {
            switch (rel)
            {
                case RelationsState.Hostile: color = Style.Hostile; break;
                case RelationsState.Friendly: color = Style.Friendly; break;
                case RelationsState.Neutral: color = Style.Neutral; break;
                default: color = Style.Unknown; break;
            }
        }

        if (isWeapon)
        {
            Remember(weapon, pos, vel, color, own || place.State == 0);
        }
        if (!selected)
        {
            if (isWeapon) { if (!WeaponShown(weapon, own, Globals._playerTaskforce)) return; }
            else if (!KindShown(obj, domain) || (!own && !SideShown(rel))) return;
            if (OutOfView(pos)) return;
        }

        float knots = vel.magnitude * MetersPerUnit * 1.9438445f;
        string name = knownName;
        if (identified && string.IsNullOrEmpty(name))
        {
            name = obj.ClassNameShort;
            if (string.IsNullOrEmpty(name)) name = FallbackName(obj);
        }
        string line1 = identified ? name : UnidentifiedName(obj, domain);
        string plainName = line1;
        if (raft)
        {
            // the game puts downed aircrew in a single-seat raft (all_life_raft_single) and sailors in the larger ones
            string ini = obj._obp._objectIniName ?? "";
            line1 = ini.IndexOf("single", StringComparison.OrdinalIgnoreCase) >= 0 ? S.DownedPilot.T : S.Survivors.T;
        }
        bool insider = own || Plugin.Visibility.Value == Plugin.VisibilityMode.Everything;
        bool states = isWeapon && Plugin.WeaponStatesBy.On(Cats.Of(obj));

        // relative speed (RTS), see relRef below
        // relative to the munition you follow when it is one (a missile, torpedo ...), else to the selected unit
        ObjectBase relRef = Spectated is WeaponBase followed && !followed.IsDestroyed ? Spectated : active;
        bool hasRel = Plugin.ShowRadial.Value && relRef != null && obj != relRef && !dead && obj != Spectated;
        Vector3 relVel = hasRel ? vel - relRef.UnityVelocityVector : Vector3.zero;
        // closing on the reference = positive (no sign), opening = minus
        float relSign = hasRel && Vector3.Dot(relVel, pos - relRef.transform.position) > 0f ? -1f : 1f;

        // ---- the label's values by name (LabelFields); the layout (Layout.cs, user 2026-11-03) decides what shows where ----
        LF.Begin(obj, insider);
        LF.Set("name", raft ? line1 : plainName);
        LF.Set("speed", $"{knots:F0}");
        LF.Set("speed_kmh", $"{knots * 1.852f:F0}");
        if (hasRel && !raft)
        {
            float relKts = relVel.magnitude * MetersPerUnit * 1.9438445f;
            int relKn = Mathf.RoundToInt(relKts);
            string sign = relSign < 0f && relKn > 0 ? "-" : "";
            LF.Set("relspeed", sign + relKn);
            LF.Set("relspeed_kmh", sign + Mathf.RoundToInt(relKts * 1.852f));
        }
        if (!live) LF.Set("lost", S.Lost.T);
        else if (DetectedBy(obj) is string by) LF.Set("detected", by);
        LF.Flag("destroyed", dead, S.Destroyed);
        if (states && PhaseText(weapon) is string phase) LF.Set("phase", phase);

        if (isWeapon && Plugin.WeaponDataBy.On(Cats.Of(obj)))
        {
            if (!_flights.TryGetValue(obj, out FlightLog log))
            {
                log = new FlightLog { Last = pos };
                _flights[obj] = log;
            }
            log.Distance += Vector3.Distance(pos, log.Last) * MetersPerUnit;
            log.Last = pos;
            log.Frame = Time.frameCount;
            float life = (float)(GameTime.missionElapsedTime - weapon._launchTime);
            LF.Set("flighttime", $"{life:F0}");
            LF.Set("flightdist", $"{log.Distance / 1852f:F1}");
        }

        bool knows = insider || rel == RelationsState.Friendly;
        int start = Lines.Count;
        bool cavitating = false;
        // a munition whose seeker or launch failed (owner's knowledge): only its name (red, with the X below) and the speed row
        bool failed = isWeapon && insider && !dead && (weapon._seekerMalfunction.Value || weapon._launchMalfunction.Value);
        bool dumb = isWeapon && Scene.IsDumb(weapon) && !Scene.IsInertialMissile(weapon);
        string type;
        if (failed)
        {
            type = "failed";
            // which part failed, and the game's only cause for it (FailText) - the label used to say only "X name" while in flight
            LF.Set("failure", FailText(weapon).Trim());
        }
        else if (!isWeapon && !raft && Plugin.UnitStats.Value)
        {
            type = obj.IsAirUnit ? (obj is Helicopter ? "helicopter" : "aircraft") : obj is Submarine ? "submarine" : obj is Vessel ? "ship" : obj is LandUnit ? "ground" : "unit";
            // one stat per line: name, speed, noise, depth / altitude, then what your side detects it doing, in orange
            bool ship = obj._type == ObjectBase.ObjectType.Vessel || obj._type == ObjectBase.ObjectType.Submarine;
            bool onSonar = (heard & (SensorSystem.SensorTypeSet.ActiveIntercept | SensorSystem.SensorTypeSet.PassiveSonar)) != 0;
            // held over flicker; worked out first so the noise line can turn orange with it
            cavitating = !dead && Held(obj, 2, ship && obj._isCavitating && (knows || onSonar));
            bool pinging = !dead && Held(obj, 1, HullPinging(obj) && (knows || onSonar));
            // what it radiates, as the game puts it (SI units, DevModeUtils.LocalizedNumberConversion): your own units their full
            // transmit power while they radiate; anything else the signal your side's ESM receives from it, only while one does.
            // Held over flicker with its last value.
            double watts = obj._taskforce == Globals._playerTaskforce ? EmissionWatts(obj) : EsmSignal(obj);
            bool emitting = watts > 0.0;
            if (emitting) _lastErp[obj] = watts;
            if (!dead && Held(obj, 0, emitting) && _lastErp.TryGetValue(obj, out double shownW)) LF.Set("emission", WattsText(shownW), Style.Alert);
            // noise, measured the way emission is: your own units the noise they make (getNoise, dB); anything else the level your
            // side's passive sonar hears from it (the map's "Noise: x db" on its fresh passive sonar track), only while one does.
            // Held over flicker with its last value.
            string noise = null;
            if (ship && !dead)
            {
                bool heardNoise = false;
                double db = 0.0;
                if (obj._taskforce == Globals._playerTaskforce)
                {
                    if (obj._sensorData != null && obj._sensorData._baseNoise >= 0f)
                    {
                        try { db = obj.getNoise(); } catch (Exception e) { Plugin.LogOnce("noise", e); }
                        heardNoise = db > 0.0;
                    }
                }
                else heardNoise = TrackSignal(obj, SensorSystem.SensorType.PassiveSonar, out db, 30f);
                if (heardNoise) _lastNoise[obj] = db;
                bool shown = Held(obj, 3, heardNoise);
                if (!shown && obj._taskforce != Globals._playerTaskforce)
                {
                    // a quiet contact drifts in and out of sonar detection: keep its last heard level while your side still holds
                    // the contact (not faded), forget it once it fades
                    Vehicle held = Globals._playerTaskforce?.PlottingTable?.VehicleForObject(obj);
                    if (held != null && !held.IsDormant.Value) shown = true;
                    else _lastNoise.Remove(obj);
                }
                if (shown && _lastNoise.TryGetValue(obj, out double shownDb)) noise = $"{shownDb:F1}";
            }
            // a submarine with a mast up (periscope, radar, ESM or snorkel) can be seen: "Visible" after the emission; while
            // snorkelling its diesels run, so the noise turns orange too. Enemies in fair mode: only while your side sees it
            // (visual or radar) - a mast is what it sees then
            bool seenAbove = knows || (heard & (SensorSystem.SensorTypeSet.Visual | SensorSystem.SensorTypeSet.SearchRadar | SensorSystem.SensorTypeSet.FCR)) != 0;
            Submarine masted = !dead ? obj as Submarine : null;
            bool visible = masted != null && seenAbove && masted.getRaisedMastsCount() > 0;
            bool snorkel = masted != null && masted.isSnorkelMastOut() && (knows || onSonar || seenAbove);
            LF.Set("noise", noise, cavitating || pinging || snorkel ? Style.Alert : default);
            LF.Flag("visible", visible, S.Visible, Style.Alert);
            if (domain == 2)
            {
                float depthFt = -pos.y * MetersPerUnit * 3.28084f;
                // a submarine (not a whale) on the surface: the game's own state, else within 5 ft of the surface - in red
                bool surfaced = !dead && obj is Submarine sub && (sub.IsFullySurfaced || depthFt <= 5f);
                Color dc = surfaced ? Style.Surfaced : default;
                LF.Set("depth", $"{(surfaced ? Mathf.Max(0f, depthFt) : depthFt):F0}", dc);
                LF.Set("depth_m", $"{(surfaced ? Mathf.Max(0f, -pos.y * MetersPerUnit) : -pos.y * MetersPerUnit):F0}", dc);
                LF.Flag("surfaced", surfaced, S.Surfaced, Style.Surfaced);
            }
            else if (domain == 1) Height(1, pos, false);
            // gun / CIWS damage an aircraft has taken (the game's GunDamageFraction, as for missiles): for whoever knows it
            if (insider && !dead && obj.IsAirUnit)
            {
                float gunDamage = obj.GunDamageFraction();
                if (gunDamage > 0.01f) LF.Set("damage", $"{gunDamage * 100f:F0}", Style.Warning);
            }
            LF.Flag("activesonar", !dead && pinging, S.ActiveSonar, Style.Alert);
            LF.Flag("cavitating", !dead && cavitating, S.Cavitating, Style.Alert);
            // ExtendedGuidance: a missile seeker has this unit in its Doppler notch (your missile, or Show all units on)
            LF.Flag("notching", !dead && Truth.NotchingNow(obj), S.Notching, Style.Alert);
        }
        else if (weapon is Torpedo torp && Plugin.UnitStats.Value)
        {
            type = "torpedo";
            TorpedoFields(torp, pos, vel, insider, dead);
        }
        // guided missiles, bombs and rockets (unguided munitions keep just their name)
        else if (weapon != null && Plugin.UnitStats.Value && (!Scene.IsDumb(weapon) || Scene.IsInertialMissile(weapon)) && !Explosions.NotAMunition(weapon)
                 && (weapon is Missile || ((weapon is Bomb || weapon is UnguidedRocket) && weapon._ap != null
                                           && weapon._ap._guidanceType != AmmunitionParameters.GuidanceType.None)))
        {
            type = weapon is Bomb ? "bomb" : weapon is UnguidedRocket ? "rocket" : "missile";
            MissileFields(weapon, pos, vel, insider, dead);
        }
        else if (raft)
        {
            type = "survivors";
            Height(domain, pos, false);
        }
        else if (dumb)
        {
            // unguided munitions: just the name (their line on the view says the rest)
            type = "unguided";
        }
        else
        {
            // one stat per line off: name (with the flight stage) and one summary row
            type = "compact";
            Height(domain, pos, false);
            if (isWeapon)
            {
                if (IsSpoofed(weapon)) LF.Set("spoofed", S.Spoofed.T);
                else if (NoLinkShown(weapon)) LF.Set("nolink", NoLinkText(weapon));
                if (insider && states) FlagFields(weapon);
            }
        }

        Layout layout = Layouts.For(type, obj);
        layout?.Render(LF, Lines);

        // lines added or changed by mod extensions and [Rule:...] sections (Extensions.cs, Rules.cs) - on every label
        if (Lines.Count > start) Extensions.Label(obj, isWeapon, insider, failed, Lines, start);

        // a weapon whose seeker or launch failed (owner's knowledge): an X before its name and the whole label red
        if (failed && Lines.Count > start)
        {
            for (int k = start; k < Lines.Count; k++) Lines[k] = (k == start ? S.FailedMark.F(Lines[k].text) : Lines[k].text, Style.Warning);
        }

        bool bare = _addBare;
        if (bare && Lines.Count > start) Lines.RemoveRange(start, Lines.Count - start);   // no label at all
        if (bare) Bare.Add(obj);
        if (labelOnly)
        {
            // strict fair: the name only (identified class, else the track number - as the map writes it), whatever the layout
            bool hadLabel = Lines.Count > start;
            if (hadLabel) Lines.RemoveRange(start, Lines.Count - start);
            if (hadLabel && !string.IsNullOrEmpty(line1)) Lines.Add("name", (line1, default));
            LabelOnly.Add(obj);
            // whatever of yours ends on it ends where its label is (Scene.LinkEnd)
            DrawnShift[obj] = pos - obj.transform.position;
        }
        _contacts.Add(new Contact
        {
            Pos = pos, Vel = vel, Color = color, Domain = domain, Own = own, Live = live, Identified = identified, Bare = bare, LabelOnly = labelOnly,
            Selected = selected, IsWeapon = isWeapon, Line1 = bare ? null : line1, Obj = obj, Dead = dead, IsSurvivor = raft,
            Rel = own ? RelationsState.Friendly : rel,
            LineStart = start, LineCount = Lines.Count - start, Cavitating = cavitating, Knows = knows, Heard = heard,
            RelVel = relVel, HasRel = hasRel, Layout = layout,
            Place = place.State, Dim = place.Dim, EllA = place.A, EllB = place.B, EllHeading = place.Heading,
        });
        Collected.Add(obj);
    }

    /// <summary>A label line that is the relative-motion icon (a ring with a pointer), followed inline by the relative speed.</summary>
    internal const char Icon = '\u0002';
    private const float IconWidth = 15f;   // the ring and a gap

    /// <summary>The label values every label can show by name (Layout.cs).</summary>
    private static readonly LabelFields LF = new LabelFields();

    /// <summary>Altitude (domain 1, never below 0 when clampAir) or depth (domain 2) fields, in feet and metres.</summary>
    private static void Height(int domain, Vector3 pos, bool clampAir)
    {
        float m = pos.y * MetersPerUnit;
        if (domain == 1)
        {
            if (clampAir) m = Mathf.Max(0f, m);
            LF.Set("altitude", $"{m * 3.28084f:F0}");
            LF.Set("altitude_m", $"{m:F0}");
        }
        else if (domain == 2)
        {
            LF.Set("depth", $"{-m * 3.28084f:F0}");
            LF.Set("depth_m", $"{-m:F0}");
        }
    }

    private static string NoLinkText(WeaponBase w)
    {
        string why = Ends.LinkLossReason(w);
        return why == null ? S.NoLink.T : S.NoLinkWhy.F(why);
    }

    /// <summary>What only the owner knows (the compact label's flags): run left, set depth, damage, malfunctions, jamming, wire.</summary>
    private static void FlagFields(WeaponBase w)
    {
        if (w is Missile || w is Torpedo)
        {
            float run = Scene.RunLeft(w);
            if (run > 0f && w._remainingRangePercent < 100f) LF.Set("runleft", $"{run / UnitsPerNm:F1}");
        }
        if (w is Torpedo t && t.SearchDepth < 0f) LF.Set("setdepth", $"{-t.SearchDepth * MetersPerUnit * 3.28084f:F0}");
        if (w._isCiwsWreck) LF.Set("wrecked", S.Wrecked.T);
        else
        {
            float ciws = w.CiwsDamageFraction();
            if (ciws > 0.01f) LF.Set("damage", $"{ciws * 100f:F0}");
        }
        string fail = FailText(w).Trim();
        LF.Set("failure", fail);
        LF.Flag("jammed", w._jammed, S.Jammed);
        LF.Flag("onwire", w._onWire, S.GuideOnWire);
        LF.Flag("targetlost", w._targetLost, S.TargetLost);
    }

    /// <summary>Marks a label line drawn on after the previous one, on the same row (a second colour on one line).</summary>
    internal const char Inline = '\u0001';

    /// <summary>
    /// A torpedo's label, one stat per line: name, speed, depth, then for your own (or in Everything mode) the fuel left as run
    /// distance and the time to impact, and a line with the wire state (On Wire, or WIRE OUT in red) followed by the stage it is in
    /// and its flags.
    /// </summary>
    /// <summary>
    /// Missile label values: altitude; for your own missiles (or Everything mode) the time to impact, the flight stage with "seeker
    /// on", and how it is guided right now; problems in red (SPOOFED / DESTROYED for anyone who sees it, the rest owner's knowledge).
    /// </summary>
    private static void MissileFields(WeaponBase m, Vector3 pos, Vector3 vel, bool insider, bool dead)
    {
        Height(1, pos, true);
        if (insider && !dead)
        {
            float speed = vel.magnitude;
            // (no time to impact once the point is behind the missile - it has missed)
            if (speed > 1e-4f && StageReference(m, out Vector3 goal) && Vector3.Dot(goal - pos, vel) > 0f)
            {
                _lastEtaSeconds = (goal - pos).magnitude / speed;
                string eta = EtaText(_lastEtaSeconds);
                if (eta != null) LF.Set("impact", EtaReliable(m, _lastEtaSeconds) ? eta : S.EtaUnsure.T);
            }
            if (Plugin.WeaponStatesBy.On(Cats.Of(m)))
            {
                LF.Flag("seekeron", m._seeker != null && m._seeker.isActive() && m._ap._guidanceType != AmmunitionParameters.GuidanceType.None, S.SeekerOn);
                // with ExtendedGuidance: its own state (SARH track, ARH coast / notch (4s), Chaff track ...) - it decides the guidance
                if (!Plugin.Strict && Truth.GuidanceState(m) is string eg) LF.Set("guidance", eg, Truth.GuidanceColour(m, eg));   // an addon's (e.g. ExtendedGuidance's)
                else if (NoLinkShown(m)) LF.Set("guidance", NoLinkText(m), Style.Warning);
                else if (GuidanceText(m, out bool wireOut) is string guide) LF.Set("guidance", guide, wireOut ? Style.Warning : default);
                LF.Flag("unknownguidance", Unknown.Of(m), S.GuideUnknown);   // to-do 76: the line below the status
            }
        }
        else LF.Remove("phase");   // the stage is the owner's knowledge here, as before
        LF.Flag("destroyed", dead, S.Destroyed, Style.Warning);
        LF.Flag("spoofed", IsSpoofed(m), S.Spoofed, Style.Warning);
        if (insider)
        {
            LF.Set("failure", FailText(m).Trim(), Style.Warning);
            LF.Flag("jammed", m._jammed, S.Jammed, Style.Warning);
            if (m._isCiwsWreck) LF.Set("wrecked", S.Wrecked.T, Style.Warning);
            else
            {
                float ciws = m.CiwsDamageFraction();
                if (ciws > 0.01f) LF.Set("damage", $"{ciws * 100f:F0}", Style.Warning);
            }
            LF.Flag("targetlost", m._targetLost, S.TargetLost, Style.Warning);
        }
    }

    /// <summary>
    /// The point the game measures a missile's stages to (Missile states): its intercept position, or for a semi-active missile at an
    /// air target the target itself; else its aim point.
    /// </summary>
    internal static bool StageReference(WeaponBase w, out Vector3 at)
    {
        ObjectBase target = w.CurrentIntendedTargetObject;
        // a guided bomb or rocket: its target, else its aim point
        if (!(w is Missile m))
        {
            if (target != null && !target.IsDestroyed)
            {
                at = target.transform.position;
                return true;
            }
            return Scene.AimPoint(w, out at);
        }
        if (target != null && !target.IsDestroyed && m._isTargetAirborne && m._seeker != null
            && m._seeker._guidanceType == AmmunitionParameters.GuidanceType.SemiActiveRadarHoming)
        {
            at = target.transform.position;
            return true;
        }
        GeoPosition ip = m._targetInterceptPosition;
        if (!double.IsNaN(ip._latitude) && !(ip._latitude == 0.0 && ip._longitude == 0.0))
        {
            at = ip.ToUnity();
            return true;
        }
        return Scene.AimPoint(m, out at);
    }

    /// <summary>
    /// How the missile is guided now: once its seeker is on, by the seeker (semi-active radar = "illuminated", so the SA-N-6 with its
    /// datalink mid-course reads "illuminated" once its seeker is on); a wingman of a missile group "wingman"; before, by its mid-course
    /// link (datalink, radar command - the radar tracks the missile -, wire, or none = inertial).
    /// </summary>
    private static string GuidanceText(WeaponBase m, out bool wireOut)
    {
        wireOut = false;
        AmmunitionParameters ap = m._ap;
        if (ap == null) return null;
        // its own radar lock gone, homing on a jammer's (or emitter's) noise with its passive back-up
        if (HomeOnJam.Active(m, out _)) return ap._secondaryPassiveRadarGuidanceType == AmmunitionParameters.SecondaryPassiveRadarGuidanceType.Full ? S.GuideHomeOnEmitter.T : S.GuideHomeOnJam.T;
        if (m._seeker != null && m._seeker.isActive())
        {
            switch (m._seeker._guidanceType)
            {
                case AmmunitionParameters.GuidanceType.SemiActiveRadarHoming: return S.GuideIlluminated.T;
                case AmmunitionParameters.GuidanceType.ActiveRadarHoming: return S.GuideActiveRadar.T;
                case AmmunitionParameters.GuidanceType.IRHoming: return S.GuideInfrared.T;
                case AmmunitionParameters.GuidanceType.AntiRadiationHoming: return S.GuideAntiRadiation.T;
                case AmmunitionParameters.GuidanceType.LaserHoming: return S.GuideLaser.T;
                case AmmunitionParameters.GuidanceType.TVHoming: return S.GuideTv.T;
            }
        }
        // a wingman of a missile group flies off its leader, not off the launcher
        if (m is Missile mw && mw.GroupWingman.Value) return S.GuideWingman.T;
        var mcc = ap._midCourseCorrection;
        if (mcc == null || mcc.IsNone) return S.GuideInertial.T;
        if (mcc.IsWireGuided) { wireOut = !m._onWire; return m._onWire ? S.GuideOnWire.T : S.GuideWireOut.T; }
        // datalink / radar command, but the game is not guiding it from the launcher (yet): in the launch and first turn no guidance
        // line at all (the link starts after); out of a split group, or taking no outside guidance, it is inertial
        if ((mcc.IsDatalink || mcc.IsRadioCommand) && !Scene.GuidedFromLauncher(m))
        {
            var st = m._flightStage;
            bool launching = st == WeaponBase.FlightStage.Launch || st == WeaponBase.FlightStage.DropFromAircraft || st == WeaponBase.FlightStage.ToBearing;
            return launching && m._requiresExternalGuidance ? null : S.GuideInertial.T;
        }
        // radio command from an aircraft (Walleye II) is drawn and named as the datalink it really was
        if (mcc.IsRadioCommand) return m._guidingRadarSystem?._baseObject != null && m._guidingRadarSystem._baseObject.IsAirUnit ? S.GuideDatalink.T : S.GuideRadarCommand.T;
        if (mcc.IsDatalink) return S.GuideDatalink.T;
        // a mid-course type another mod added (to-do 76; e.g. Euromod's SATCOM without the Satellite addon): no text here, the
        // "unknownguidance" line below the status says so
        return null;
    }

    /// <summary>
    /// Torpedo label values: altitude (in the air) or depth, then for your own (or in Everything mode) the fuel left as run distance
    /// and the time to impact, the wire state (On Wire, or WIRE OUT in red), the stage it is in and its flags.
    /// </summary>
    private static void TorpedoFields(Torpedo t, Vector3 pos, Vector3 vel, bool insider, bool dead)
    {
        float ft = pos.y * MetersPerUnit * 3.28084f;
        if (ft > 1f) Height(1, pos, false);
        else Height(2, pos, false);
        if (!insider) LF.Remove("phase");   // the run stage (homing, reattack ...) is the owner's knowledge (2026-11-10: fair mode showed it)
        if (insider)
        {
            LF.Set("fuel", $"{Scene.RunLeft(t) / UnitsPerNm:F2}");
            LF.Set("fuel_km", $"{Scene.RunLeft(t) / UnitsPerNm * 1.852f:F2}");
            string eta = TimeToImpact(t, pos, vel);
            if (eta != null) LF.Set("impact", EtaReliable(t, _lastEtaSeconds) ? eta : S.EtaUnsure.T);
        }
        // its seeker already on while it still runs out to the aim point (a wire-guided torpedo switches it on near the aim point)
        bool runningOut = t._flightStage == WeaponBase.FlightStage.UnderwaterToBearing || t._flightStage == WeaponBase.FlightStage.UnderwaterToPosition
                          || t._flightStage == WeaponBase.FlightStage.UnderwaterToDepth || t._flightStage == WeaponBase.FlightStage.UnderwaterMovement;
        LF.Flag("seekeron", insider && runningOut && t._seeker != null && t._seeker.isActive() && t._ap._guidanceType != AmmunitionParameters.GuidanceType.None, S.SeekerOn);
        bool wired = t._ap?._midCourseCorrection != null && t._ap._midCourseCorrection.IsWireGuided;
        if (IsSpoofed(t)) LF.Set("spoofed", S.Spoofed.T);
        else if (!wired && NoLinkShown(t)) LF.Set("nolink", NoLinkText(t));
        if (insider)
        {
            LF.Set("failure", FailText(t).Trim());
            LF.Flag("jammed", t._jammed, S.Jammed);
            LF.Flag("targetlost", t._targetLost, S.TargetLost);
            if (wired) LF.Set("wire", t._onWire ? S.OnWire.T : S.WireOut.T, t._onWire ? default : Style.Warning);
        }
    }

    /// <summary>Time to reach the target (its commanded target, else the aim point) at the present speed, as "1h 2m 3s" without zero parts; null if none.</summary>
    private static float _lastEtaSeconds;

    private sealed class EtaTrack
    {
        internal double LastTime;
        internal float Reference, Last, FallingFor;
    }

    private static readonly Dictionary<WeaponBase, EtaTrack> _etas = new Dictionary<WeaponBase, EtaTrack>();

    /// <summary>
    /// Whether the time to impact can be trusted: it should count down with the game clock. A reference counts down from the best
    /// value seen; while the estimate is more than max(10 s, 15 %) above it (the target turned away, the torpedo is chasing, a
    /// search leg), the label shows "-". Once the estimate has been counting down again for 10 game seconds, it is trusted from there.
    /// </summary>
    private static bool EtaReliable(WeaponBase t, float eta)
    {
        double now = GameTime.missionElapsedTime;
        if (!_etas.TryGetValue(t, out EtaTrack e))
        {
            _etas[t] = new EtaTrack { LastTime = now, Reference = eta, Last = eta };
            if (_etas.Count > 200) PruneEtas();
            return true;
        }
        float dt = (float)(now - e.LastTime);
        if (dt <= 0f) return eta <= e.Reference + Mathf.Max(10f, e.Reference * 0.15f);
        e.LastTime = now;
        e.Reference = Mathf.Max(0f, e.Reference - dt);
        // counting down (or holding within a fraction of a second) keeps the run going; rising resets it
        e.FallingFor = eta <= e.Last + 0.25f * dt + 0.01f ? e.FallingFor + dt : 0f;
        e.Last = eta;
        if (eta < e.Reference || e.FallingFor >= 10f) e.Reference = eta;
        return eta <= e.Reference + Mathf.Max(10f, e.Reference * 0.15f);
    }

    private static void PruneEtas()
    {
        var gone = new List<WeaponBase>();
        foreach (var kv in _etas) if (kv.Key == null || kv.Key.IsDestroyed) gone.Add(kv.Key);
        foreach (WeaponBase t in gone) _etas.Remove(t);
    }

    private static string TimeToImpact(Torpedo t, Vector3 pos, Vector3 vel)
    {
        float speed = vel.magnitude;
        if (speed < 1e-4f) return null;
        ObjectBase target = t.CurrentIntendedTargetObject;
        if (target is WakeBubble bubble) target = bubble._launchPlatform;
        Vector3 goal;
        if (target != null && !target.IsDestroyed) goal = target.transform.position;
        else if (!Scene.AimPoint(t, out goal)) return null;
        _lastEtaSeconds = (goal - pos).magnitude / speed;
        return EtaText(_lastEtaSeconds);
    }

    private static string EtaText(float seconds)
    {
        int secs = Mathf.RoundToInt(seconds);
        if (secs < 1) return null;
        int h = secs / 3600, m = secs / 60 % 60, s = secs % 60;
        string text = "";
        if (h > 0) text += S.EtaHours.F(h) + " ";
        if (m > 0) text += S.EtaMinutes.F(m) + " ";
        if (s > 0) text += S.EtaSeconds.F(s);
        return text.Trim();
    }

    /// <summary>
    /// The sensor kinds that have a fresh track on this unit right now (the vehicle's track buffer, each track within its MaxAge, as
    /// Vehicle.HasFreshPrecisePositionTrack checks). The game's Vehicle.DetectingSensors is only overwritten when something detects
    /// the unit, so it keeps an old ESM or sonar contact after it ended. precise = a fresh range and bearing from a sensor other than
    /// passive sonar, sonar intercept or ESM (the game's own test for "no error ellipse needed").
    /// </summary>
    private static SensorSystem.SensorTypeSet FreshSensors(Vehicle v, out bool precise)
    {
        precise = true;
        try
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null) return v.DetectingSensors;
            Unity.Entities.EntityManager em = world.EntityManager;
            precise = false;
            if (v.Entity == Unity.Entities.Entity.Null || !em.Exists(v.Entity) || !em.HasBuffer<TrackBufferElement>(v.Entity)) return 0;
            SensorSystem.SensorTypeSet set = 0;
            float now = (float)GameTime.missionSessionTime;
            foreach (TrackBufferElement item in em.GetBuffer<TrackBufferElement>(v.Entity))
            {
                Unity.Entities.Entity track = item.Track;
                if (track == Unity.Entities.Entity.Null || !em.HasComponent<TrackComponent>(track)) continue;
                TrackComponent tc = em.GetComponentData<TrackComponent>(track);
                if (now - tc.Epoch.ToLive() > tc.MaxAge) continue;
                set |= SensorSystem.SensorSetForSensor(tc.SensorType);
                if (tc.SensorType != SensorSystem.SensorType.PassiveSonar && tc.SensorType != SensorSystem.SensorType.ActiveIntercept
                    && tc.SensorType != SensorSystem.SensorType.ESM && em.HasComponent<TrackBearing>(track) && em.HasComponent<TrackRangeInMeters>(track))
                    precise = true;
            }
            return set;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("fresh-sensors", e);
            precise = true;
            return v.DetectingSensors;
        }
    }

    /// <summary>
    /// The unit radiates what ESM picks up, by the game's own rule (RadarCalculator.getSignalStrength): a radar that can work and is
    /// transmitting (_radar._isActive, or guiding a missile; a fire-control radar only while guiding), or a jammer jamming (offensive
    /// jamming switched on, or self-screening against a weapon it is working on). A radar merely powered (IsOn) does not count.
    /// </summary>
    /// <summary>
    /// The strongest signal your side's ESM receives from the unit right now (IncomingSignalData._incomingSignalValue, watts, on its
    /// fresh ESM tracks in your plotting table - what the map shows as the contact's second line); 0 when no ESM hears it.
    /// </summary>
    private static double EsmSignal(ObjectBase obj) => TrackSignal(obj, SensorSystem.SensorType.ESM, out double w) ? w : 0.0;

    /// <summary>
    /// The strongest IncomingSignalData._incomingSignalValue on the unit's fresh tracks of one sensor type in your plotting table
    /// (what the map shows as the contact's second line): ESM in watts, passive sonar in dB ("Noise: x db"). False when no fresh
    /// track of that type holds it.
    /// </summary>
    private static readonly HarmonyLib.AccessTools.FieldRef<Vehicle, Unity.Entities.Entity> _bestTrackOf = Reflect.Field<Vehicle, Unity.Entities.Entity>("_bestTrack");

    private static bool TrackSignal(ObjectBase obj, SensorSystem.SensorType type, out double value, float minAge = 0f)
    {
        value = 0.0;
        Vehicle v = Globals._playerTaskforce?.PlottingTable?.VehicleForObject(obj);
        if (v == null) return false;
        try
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null) return false;
            Unity.Entities.EntityManager em = world.EntityManager;
            if (v.Entity == Unity.Entities.Entity.Null || !em.Exists(v.Entity) || !em.HasBuffer<TrackBufferElement>(v.Entity)) return false;
            bool found = false;
            double best = double.MinValue;
            float now = (float)GameTime.missionSessionTime;
            foreach (TrackBufferElement item in em.GetBuffer<TrackBufferElement>(v.Entity))
            {
                Unity.Entities.Entity track = item.Track;
                if (track == Unity.Entities.Entity.Null || !em.HasComponent<TrackComponent>(track) || !em.HasComponent<IncomingSignalData>(track)) continue;
                TrackComponent tc = em.GetComponentData<TrackComponent>(track);
                if (tc.SensorType != type || now - tc.Epoch.ToLive() > Mathf.Max(tc.MaxAge, minAge)) continue;
                double w = em.GetComponentData<IncomingSignalData>(track)._incomingSignalValue;
                if (!found || w > best) best = w;
                found = true;
            }
            // a quiet contact's sonar track goes stale between sonar updates: the map keeps showing the level of the vehicle's best
            // track, so use that while the contact is still held
            if (!found && minAge > 0f && !v.IsDormant.Value && _bestTrackOf != null)
            {
                Unity.Entities.Entity bt = _bestTrackOf(v);
                if (bt != Unity.Entities.Entity.Null && em.Exists(bt) && em.HasComponent<IncomingSignalData>(bt))
                {
                    IncomingSignalData d = em.GetComponentData<IncomingSignalData>(bt);
                    if (d._sensorType == type) { best = d._incomingSignalValue; found = true; }
                }
            }
            if (found) value = best;
            return found;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("track-signal-" + type, e);
            return false;
        }
    }

    /// <summary>Watts with the game's SI prefixes and its own unit text (pW ... TW).</summary>
    private static string WattsText(double w)
    {
        try
        {
            string unit = Singleton<LanguageResourceHandler>.Instance.getText("MeasurmentUnits", "Watts");
            return DevModeUtils.LocalizedNumberConversion(w, string.IsNullOrEmpty(unit) || unit.Contains("MISSING") ? "W" : unit);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("watts", e);
            return $"{w:G3} W";
        }
    }

    internal static bool Emitting(ObjectBase obj) => EmissionWatts(obj) > 0.0;

    private static readonly Dictionary<ObjectBase, double> _lastErp = new Dictionary<ObjectBase, double>();
    private static readonly Dictionary<ObjectBase, double> _lastNoise = new Dictionary<ObjectBase, double>();

    /// <summary>
    /// The full power the unit transmits by the rule below: the strongest transmitting radar's or jamming jammer's PeakPower (kW, as
    /// watts); 0 when nothing radiates (a radiating system without a power figure counts as 1 W).
    /// </summary>
    internal static double EmissionWatts(ObjectBase obj)
    {
        var obp = obj._obp;
        if (obp == null) return 0.0;
        double best = 0.0;
        bool any = false;
        foreach (SensorSystem s in obp._sensorSystems)
        {
            if (s == null || !s.CanProduceContacts) continue;
            if (s is SensorSystemRadar r && r._radar != null)
            {
                bool targeting = r._type == SensorSystemRadar.RadarType.Targeting;
                if (!(targeting ? r._isGuiding : (r._radar._isActive || r._isGuiding))) continue;
                any = true;
                var rp = r._radar._rp;
                if (rp != null) best = Math.Max(best, rp._peakPower * 1000.0);
            }
            else if (s is SensorSystemECM e && e._ecm?._ep != null)
            {
                var ep = e._ecm._ep;
                bool offensive = (ep._type == ECMParameters.ECMType.Offensive || ep._type == ECMParameters.ECMType.Universal) && e.Jams.Value;
                if (!(offensive || (e._ecm._jammedWeapons != null && e._ecm._jammedWeapons.Count > 0))) continue;
                any = true;
                best = Math.Max(best, Math.Max(ep._peakPower, ep._noiseJamPower) * 1000.0);
            }
        }
        if (!any) return 0.0;
        if (_lastErp.Count > 2000) _lastErp.Clear();
        if (_lastNoise.Count > 2000) _lastNoise.Clear();
        return Math.Max(best, 1.0);
    }

    /// <summary>
    /// Orange lines are held for a moment after they were last true, so a state that flickers (speed hovering at the cavitation
    /// onset, a sonar contact coming and going between updates) does not blink: 3 real seconds or 6 game seconds, whichever is longer.
    /// </summary>
    private static readonly Dictionary<(ObjectBase, int), (float real, double game)> _held = new Dictionary<(ObjectBase, int), (float, double)>();

    private static bool Held(ObjectBase obj, int kind, bool now)
    {
        var key = (obj, kind);
        if (now)
        {
            _held[key] = (Time.unscaledTime, GameTime.missionElapsedTime);
            if (_held.Count > 2000) _held.Clear();
            return true;
        }
        if (!_held.TryGetValue(key, out var t)) return false;
        if (Time.unscaledTime - t.real < 3f || GameTime.missionElapsedTime - t.game < 6.0) return true;
        _held.Remove(key);
        return false;
    }

    /// <summary>
    /// The unit's own active sonar is pinging, as the game counts it (Sonar.ActivePingNoiseSL): a hull sonar, or a helicopter's
    /// dipping sonar (a towed sonar). A ship's VDS has its own line at the VDS.
    /// </summary>
    internal static bool HullPinging(ObjectBase obj)
    {
        var obp = obj._obp;
        if (obp == null || !obj.IsActiveSonarsOn.Value) return false;
        foreach (SensorSystemSonar s in obp._activeSonarSystems)
            if (s != null && s._sonar != null && s._sonar.IsActive.Value && s.CanProduceContacts) return true;
        foreach (SensorSystemSonar s in obp._towedSonarSystems)
            if (s?._sonar?._sp != null && s._sonar._sp._type == SonarParameters.SonarType.DippingSonar && TowedPinging(s, obj)) return true;
        return false;
    }

    /// <summary>A towed sonar (VDS, towed array that can transmit) of this unit is pinging.</summary>
    internal static bool TowedPinging(SensorSystemSonar s, ObjectBase owner)
    {
        return s != null && owner != null && owner.IsActiveSonarsOn.Value && s.IsActiveSensor && s._sonar != null && s._sonar.IsActive.Value
               && s.CanProduceContacts;
    }

    /// <summary>The flight stage the game has the weapon in (WeaponBase.FlightStage), in a few words.</summary>
    internal static string PhaseText(WeaponBase w)
    {
        if (Scene.IsDecoyTorpedo(w))
        {
            switch (w._flightStage)
            {
                case WeaponBase.FlightStage.EnterSearchMode:
                case WeaponBase.FlightStage.TerminalApproach:
                case WeaponBase.FlightStage.Reattack:
                case WeaponBase.FlightStage.ReattackCircle: return S.PhaseDecoyRun.T;
            }
        }
        if (w is Torpedo && w._ap != null && w._ap._reattackMode != AmmunitionParameters.ReattackMode.Circle
            && (w._flightStage == WeaponBase.FlightStage.Reattack || w._flightStage == WeaponBase.FlightStage.ReattackCircle))
            return S.PhaseReattackStraight.T;
        switch (w._flightStage)
        {
            case WeaponBase.FlightStage.DropFromAircraft: return S.PhaseDrop.T;
            case WeaponBase.FlightStage.Launch:
            case WeaponBase.FlightStage.UnderwaterLaunch:
            case WeaponBase.FlightStage.AboveWaterLaunch:
            case WeaponBase.FlightStage.AircraftDropLaunch: return S.PhaseLaunch.T;
            case WeaponBase.FlightStage.SurfaceWaterEntry:
            case WeaponBase.FlightStage.TorpedoWaterEntry: return S.PhaseWaterEntry.T;
            case WeaponBase.FlightStage.GoToSurface: return S.PhaseSurfacing.T;
            case WeaponBase.FlightStage.ToBearing: return S.PhaseTurning.T;
            case WeaponBase.FlightStage.MaintainHeight: return S.PhaseCruise.T;
            case WeaponBase.FlightStage.MoveToLoftAlt:
            case WeaponBase.FlightStage.MaintainLoftAlt: return S.PhaseLoft.T;
            case WeaponBase.FlightStage.MoveToSeaSkimming:
            case WeaponBase.FlightStage.MaintainSeaSkimming: return S.PhaseSeaSkim.T;
            case WeaponBase.FlightStage.MoveToFinalFlightAlt:
            case WeaponBase.FlightStage.MaintainFinalFlightAlt: return S.PhaseFinalAlt.T;
            case WeaponBase.FlightStage.AlignSensorToTarget: return S.PhaseAligning.T;
            case WeaponBase.FlightStage.TerminalApproach:
                if (w is Missile m && m._poppingUp) return S.PhasePopUp.T;
                // a torpedo in terminal approach without an echo (search mode None) runs straight on looking: not homing yet
                if (w is Torpedo tt && !IsWakeHomer(tt) && tt.CurrentStrongestTargetEcho == null) return S.PhaseSearching.T;
                return w is Torpedo ? S.PhaseHoming.T : S.PhaseTerminal.T;
            case WeaponBase.FlightStage.SelfDestruct: return S.PhaseSelfDestruct.T;
            case WeaponBase.FlightStage.Debris: return S.PhaseDebris.T;
            case WeaponBase.FlightStage.TorpedoAboveWaterPhase: return S.PhaseAirPhase.T;
            case WeaponBase.FlightStage.ASROCFlight: return S.PhaseFlight.T;
            case WeaponBase.FlightStage.ASROCSeparation: return S.PhaseSeparation.T;
            case WeaponBase.FlightStage.TorpedoDropping:
            case WeaponBase.FlightStage.TorpedoParachuteEject:
            case WeaponBase.FlightStage.TorpedoParachuteDropping: return S.PhaseParachute.T;
            case WeaponBase.FlightStage.UnderwaterToBearing:
            case WeaponBase.FlightStage.UnderwaterToPosition:
            case WeaponBase.FlightStage.UnderwaterToDepth:
            case WeaponBase.FlightStage.UnderwaterMovement: return S.PhaseCruising.T;
            case WeaponBase.FlightStage.EnterSearchMode: return S.PhaseEnable.T;
            case WeaponBase.FlightStage.EnterSpiralSearch:
            case WeaponBase.FlightStage.SpiralSearchDown:
            case WeaponBase.FlightStage.SpiralSearchUp: return S.PhaseSpiral.T;
            case WeaponBase.FlightStage.EnterSnakeSearch:
            case WeaponBase.FlightStage.PerformSnakeSearch: return S.PhaseSnake.T;
            case WeaponBase.FlightStage.EnterCircleSearch:
            case WeaponBase.FlightStage.PerformCircleSearch: return S.PhaseCircle.T;
            case WeaponBase.FlightStage.EnterLadderSearch:
            case WeaponBase.FlightStage.PerformLadderSearch: return S.PhaseLadder.T;
            case WeaponBase.FlightStage.Reattack:
            case WeaponBase.FlightStage.ReattackCircle: return S.PhaseReattack.T;
            case WeaponBase.FlightStage.GuidedByWire: return S.PhaseWireGuided.T;
            default: return null;
        }
    }

    /// <summary>
    /// The weapon has lost a link it still needs. The game raises ConnectionLost in many cases that are not a lost link: a failed
    /// seeker, a missile-group wingman (it follows the leader), a weapon that never takes guidance from outside, a missile handed
    /// over to its own active seeker (LocalTerminalOnly, radio command finishing on its own radar / infra-red). Same order as the
    /// game's own weapon panel (ObjectMissileControlViewModel.GetState): malfunction, needs guidance, wingman, connection.
    /// </summary>
    /// <summary>": <why>" after NO LINK, from the reason the game keeps for its own event log (Ends.LinkLossReason); empty when none.</summary>
    internal static string LinkLossSuffix(WeaponBase w)
    {
        string text = Ends.LinkLossReason(w);
        return text == null ? "" : ": " + text;
    }

    // NO LINK on a label only once the link has been lost for a moment: the game drops and restores it for a frame or two (radar
    // checks, channel hand-overs), which made the red NO LINK flash
    private const double NoLinkGraceSeconds = 2.0;
    private static readonly Dictionary<WeaponBase, double> _noLinkSince = new Dictionary<WeaponBase, double>();

    internal static bool NoLinkShown(WeaponBase w)
    {
        if (!NoLink(w)) { _noLinkSince.Remove(w); return false; }
        double now = GameTime.missionElapsedTime;
        if (!_noLinkSince.TryGetValue(w, out double since))
        {
            if (_noLinkSince.Count > 400)
            {
                // drop the gone weapons first; clearing all restarted every live weapon's grace (bug list 2026-11-12 #10)
                var gone = new List<WeaponBase>();
                foreach (WeaponBase k in _noLinkSince.Keys) if (k == null || k.IsDestroyed) gone.Add(k);
                foreach (WeaponBase k in gone) _noLinkSince.Remove(k);
                if (_noLinkSince.Count > 400) _noLinkSince.Clear();
            }
            _noLinkSince[w] = since = now;
        }
        return now - since >= NoLinkGraceSeconds;
    }

    /// <summary>The game's Weapon failures option: its own missile panel shows a malfunction only with it on (GetState).</summary>
    private static bool FailuresOn
    {
        get
        {
            try { return Singleton<OptionsManager>.Instance.WeaponFailuresEnabled; }
            catch (System.Exception) { return true; }
        }
    }

    internal static bool NoLink(WeaponBase w)
    {
        if (w == null || !w.ConnectionLost.Value) return false;
        if (FailuresOn && (w._launchMalfunction.Value || w._seekerMalfunction.Value)) return false;
        AmmunitionParameters ap = w._ap;
        if (ap == null || !ap._requiresGuidance) return false;
        if (w is Missile m && (m.GroupWingman.Value || (m._inMissileGroup && m._missileGroup != null && m._missileGroup._leader != m))) return false;
        SeekerBase sk = w._seeker;
        if (sk != null && sk.isActive())
        {
            var g = sk._guidanceType;
            if (g != AmmunitionParameters.GuidanceType.None && g != AmmunitionParameters.GuidanceType.SemiActiveRadarHoming
                && g != AmmunitionParameters.GuidanceType.LaserHoming) return false;
        }
        return true;
    }

    /// <summary>
    /// Which of your side's sensor kinds hold the contact, as the game's map writes it (SensorSystem.MakeSourceDescription of
    /// Vehicle.DetectingSensors: V visual, R radar, S sonar, E ESM, M MAD, Ars, Tvs, joined by "/"); null for your own units and
    /// for anything your plotting table does not hold.
    /// </summary>
    internal static string DetectedBy(ObjectBase obj)
    {
        if (obj == null || obj._taskforce == Globals._playerTaskforce) return null;
        try
        {
            Vehicle v = Globals._playerTaskforce?.PlottingTable?.VehicleForObject(obj);
            if (v == null) return null;
            string d = SensorSystem.MakeSourceDescription(v.DetectingSensors);
            return string.IsNullOrEmpty(d) ? null : d;
        }
        catch (Exception e)
        {
            Plugin.LogOnce("detected-by", e);
            return null;
        }
    }

    /// <summary>
    /// A munition's malfunction (the game's only cause is a random roll against the reliability in its data - not shown, user
    /// 2026-11-01; notes 201). Every label uses this one text (2026-11-01, user: some showed the failure, some only a red X).
    /// </summary>
    internal static string FailText(WeaponBase w)
    {
        if (ReferenceEquals(w, null) || !FailuresOn) return "";
        string s = "";
        if (w._launchMalfunction.Value) s += "  " + S.LaunchFail.T;
        if (w._seekerMalfunction.Value) s += "  " + S.SeekerFail.T;
        return s;
    }

    /// <summary>
    /// A name for an object with no class name. A launch transient (the game's marker for a heard / seen launch, named
    /// "[id=47] SS-N-22 Launch Transient" by LaunchTransient.Init) is "SS-N-22 launch transient"; anything else is its object name
    /// without the game's leading "[id=N]" / "[N]" tag.
    /// </summary>
    private static string FallbackName(ObjectBase obj)
    {
        if (obj is LaunchTransient lt && lt._masterObject != null && !string.IsNullOrEmpty(lt._masterObject.ClassNameShort))
            return S.LaunchTransient.F(lt._masterObject.ClassNameShort);
        string n = obj.gameObject.name ?? "";
        if (n.StartsWith("[", StringComparison.Ordinal))
        {
            int close = n.IndexOf(']');
            if (close > 0 && close + 1 < n.Length) n = n.Substring(close + 1).TrimStart();
        }
        return n;
    }

    private static string CountermeasureName(ObjectBase o)
    {
        if (o is Noisemaker n && n._isTowedDecoy)
        {
            string name = o.ClassNameShort;
            return S.TowedDecoy.T + (string.IsNullOrEmpty(name) ? "" : " " + name);
        }
        switch (o._type)
        {
            case ObjectBase.ObjectType.Chaff: return Scene.KindOfCm(o) == Scene.CmKind.PoweredDecoy ? S.PoweredDecoy.T : S.Chaff.T;
            case ObjectBase.ObjectType.Decoy: return S.Decoy.T;
            default: return S.Noisemaker.T;
        }
    }

    /// <summary>
    /// After a countermeasure's name (to-do 65): chaff "  34 s" (life left: ExtendedGuidance's model or the game's
    /// DefensiveEffectTime), a noisemaker / sea decoy under water its depth.
    /// </summary>
    private static string CountermeasureState(ObjectBase obj, Vector3 pos)
    {
        switch (Scene.KindOfCm(obj))
        {
            case Scene.CmKind.Chaff:
                if (!(obj is WeaponBase w)) return "";
                Scene.ChaffLife(w, 0f, out _, out _, out float left, out _);
                return left >= 0f ? "  " + S.CmSecondsLeft.F(Mathf.CeilToInt(left)) : "";
            case Scene.CmKind.Noisemaker:
            case Scene.CmKind.SeaDecoy:
                return pos.y < -0.02f ? "  " + S.CmDepth.F(Mathf.RoundToInt(-pos.y * (float)MetersPerUnit * 3.28084f)) : "";
            default:
                return "";
        }
    }

    // ---- wakes ----------------------------------------------------------------------------------------------

    internal struct WakePoint
    {
        internal Vector3 Pos;
        internal float Life;   // 1 = just dropped, 0 = about to vanish
    }

    /// <summary>Per ship: how far either side of its wake a wake-homing torpedo on it swings before turning back (speed x TurnDelay + TurnDelayStartRange).</summary>
    internal static readonly Dictionary<ObjectBase, float> PingPong = new Dictionary<ObjectBase, float>();

    /// <summary>A wake homer's speed in world units per second (its search speed while it is still slow off the launcher).</summary>
    internal static float HomerSpeed(WeaponBase w)
    {
        Vector3 v = w.UnityVelocityVector;
        v.y = 0f;
        float search = w._ap != null ? w._ap._searchVelocityInKnots * 1852f / 3600f / MetersPerUnit : 0f;
        return Mathf.Max(v.magnitude, search);
    }

    /// <summary>The ship a wake homer is after (kept once known), or null.</summary>
    internal static ObjectBase WakeTargetOf(WeaponBase w)
    {
        return w != null && _homerTargets.TryGetValue(w, out ObjectBase t) && t != null && !t.IsDestroyed ? t : null;
    }

    /// <summary>Wake bubbles of this frame, per ship that dropped them.</summary>
    internal static readonly Dictionary<ObjectBase, List<WakePoint>> Wakes = new Dictionary<ObjectBase, List<WakePoint>>();

    /// <summary>The unit or weapon the camera follows this frame.</summary>
    internal static ObjectBase Spectated;

    /// <summary>
    /// The class name for what your side classified a contact as (the plotting table holds the class's ini name, e.g. wp_bpk_udaloy):
    /// the unit's own short class name when the class is right (as in the cheat view), else the game's class name for that ini.
    /// </summary>
    private static string ClassDisplayName(ObjectBase obj, string ini)
    {
        if (string.IsNullOrEmpty(ini)) return null;
        // weapons: the plotting table holds the ammunition file name (e.g. wp_ss-n-19); show the weapon's own name
        if (obj is WeaponBase) return obj.ClassNameShort;
        if (obj._obp != null && string.Equals(ini, obj._obp._objectIniName, StringComparison.OrdinalIgnoreCase)) return obj.ClassNameShort;
        try
        {
            if (obj._obp != null && Singleton<UnitMetadataProvider>.InstanceExists()
                && Singleton<UnitMetadataProvider>.Instance.UnitData.TryGetValue((obj._obp._objectIniFolder, ini), out var data)
                && data.Item2?._variants != null && data.Item2._variants.TryGetValue("Default", out VariantInfo info)
                && !string.IsNullOrEmpty(info.ClassName))
                return info.ClassName;
        }
        catch (Exception e) { Plugin.LogOnce("class-name", e); }
        return ini;
    }

    /// <summary>Ships a wake-homing torpedo is running at this frame: only their wakes are drawn.</summary>
    private static readonly HashSet<ObjectBase> _wakeTargets = new HashSet<ObjectBase>();
    private static readonly Dictionary<WeaponBase, ObjectBase> _homerTargets = new Dictionary<WeaponBase, ObjectBase>();
    private static readonly HashSet<WeaponBase> _homersSeen = new HashSet<WeaponBase>();
    private static readonly List<WeaponBase> _staleHomers = new List<WeaponBase>();

    internal static bool IsWakeHomer(WeaponBase w) =>
        w is Torpedo t && t._ap != null && (t._ap._guidanceType == AmmunitionParameters.GuidanceType.WakeHoming
                                            || t._seeker != null && t._seeker._guidanceType == AmmunitionParameters.GuidanceType.WakeHoming);

    private static void FindWakeTargets(Taskforce us)
    {
        _wakeTargets.Clear();
        if (!Plugin.ShowWakeBubbles.Value || !Singleton<ObjectsManager>.InstanceExists()) return;
        bool fair = Plugin.Fair;
        _homersSeen.Clear();
        foreach (WeaponBase w in Singleton<ObjectsManager>.Instance._listOfAllWeapons)
        {
            if (w == null || w.IsDestroyed || w._launchTime <= 0.0 || !IsWakeHomer(w)) continue;
            _homersSeen.Add(w);   // (alive: its remembered target is kept while its track is lost, 2026-11-10)
            if (fair && !Visible(w)) continue;
            // the ship it is after: its commanded target, or the ship whose wake bubble the seeker holds. Kept once known, so the
            // wake does not blink while the torpedo's target flips between the ship, a bubble and nothing
            ObjectBase target = w.CurrentIntendedTargetObject;
            if (target is WakeBubble b) target = b._launchPlatform;
            if (target == null && w._seeker?._lockedOnTarget is WakeBubble lb) target = lb._launchPlatform;
            if (target != null && !target.IsDestroyed && !(target is WeaponBase)) _homerTargets[w] = target;
            if (_homerTargets.TryGetValue(w, out ObjectBase kept) && kept != null && !kept.IsDestroyed)
            {
                _wakeTargets.Add(kept);
                // how far it swings out of the wake before turning back: it drops the lock within the start range of a bubble and
                // runs straight for the turn delay (WakeSeeker) - steady every frame, so the lines do not blink
                float swing = HomerSpeed(w) * w._ap._turnDelay + w._ap._turnDelayStartRange;
                if (!PingPong.TryGetValue(kept, out float old) || swing > old) PingPong[kept] = swing;
            }
        }
        if (_homerTargets.Count > _homersSeen.Count)
        {
            _staleHomers.Clear();
            foreach (var kv in _homerTargets) if (!_homersSeen.Contains(kv.Key)) _staleHomers.Add(kv.Key);
            foreach (WeaponBase w in _staleHomers) _homerTargets.Remove(w);
        }
    }

    /// <summary>
    /// The wake bubbles of this frame. Game 0.9.1 keeps them in WakeBubbleRegistry and no longer adds them to
    /// ObjectsManager._listOfAllObjects, where the view used to find them - so no wake was drawn at all (attended test 2026-12-15).
    /// fair: only own ships and ships your side tracks.
    /// </summary>
    private static void CollectRegistryWakes(Taskforce us, bool fair)
    {
        IReadOnlyList<WakeBubble> all = WakeBubbleRegistry.All;
        if (all == null) return;
        var table = fair ? us.PlottingTable : null;
        if (fair && table == null) return;
        for (int i = 0; i < all.Count; i++)
        {
            WakeBubble bubble = all[i];
            if (bubble == null || bubble.IsDestroyed || bubble._launchPlatform == null || !bubble.gameObject.activeInHierarchy) continue;
            ObjectBase ship = bubble._launchPlatform;
            if (fair && ship._taskforce != us && table.VehicleForObject(ship) == null) continue;
            if (StrictOutsider(ship)) continue;   // strict fair: an enemy's wake is the game's own, not ours
            CollectWake(bubble);
        }
    }

    private static void CollectWake(WakeBubble bubble)
    {
        if (!Plugin.ShowWakeBubbles.Value || bubble._isPermamentTailWakeBubble) return;
        ObjectBase ship = bubble._launchPlatform;
        if (ship == null || ship.IsDestroyed) return;
        if (!_wakeTargets.Contains(ship))
        {
            // Full mode: every ship's wake; in fair mode only of ships drawn where they really are (a wake at the true spot would give away
            // a track drawn from an estimate)
            if (!Plugin.AllWakes.Value) return;   // (was Full mode) every ship's wake
            if (!Plugin.AllUnits && ship._taskforce != Globals._playerTaskforce && Imprecise.Contains(ship)) return;
        }
        if (!Wakes.TryGetValue(ship, out List<WakePoint> list))
        {
            list = new List<WakePoint>();
            Wakes[ship] = list;
        }
        float full = Globals.WakeBubbleParameters != null ? Globals.WakeBubbleParameters._lifetime : 580f;
        Vector3 p = bubble.transform.position;
        p.y = 0f;
        list.Add(new WakePoint { Pos = p, Life = Mathf.Clamp01(bubble._remainingLifetime / Mathf.Max(1f, full)) });
    }

    /// <summary>Enemy towed decoys your side detects this frame (fair mode), drawn with their tow cable.</summary>
    internal static readonly List<Noisemaker> DetectedTowedDecoys = new List<Noisemaker>();

    /// <summary>A towed decoy counts as out only while its towed system is not retracted.</summary>
    private static bool TowedDecoyOut(Noisemaker n)
    {
        ObjectBase ship = n._launchPlatform;
        if (ship == null || ship._obp == null) return true;
        foreach (TowedSystem ts in ship._obp._towedSystems)
        {
            if (ts == null || !ts._isDecoySystem || ts._towedDecoy == null || ts._towedDecoy._decoyObject != n) continue;
            return ts.TowedSystemState != TowedSystem.SystemState.SystemRetracted;
        }
        return true;
    }

    internal struct Fan
    {
        internal Vector3 Origin;
        internal float HeadingDeg, WidthDeg, Range;
        internal Color Color;
        internal string Label;
    }

    /// <summary>Bearing-only tracks of this frame (fair mode).</summary>
    internal static readonly List<Fan> Fans = new List<Fan>();

    // Utils.TrueHeadingToUnityYaw(float, GeoPosition): only in game builds with the LCC / globe map (beta 261026 and later)
    private static readonly System.Reflection.MethodInfo _trueToYaw = FindTrueToYaw();
    private static readonly object[] _yawArgs = new object[2];

    private static System.Reflection.MethodInfo FindTrueToYaw()
    {
        try
        {
            return typeof(Utils).GetMethod("TrueHeadingToUnityYaw", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Static, null, new[] { typeof(float), typeof(GeoPosition) }, null);
        }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// A true heading the game gives (bearing fans, error ellipses: true since the LCC map) as the yaw to draw it with. On the new
    /// map Unity +z is grid north, not true north: off by the grid convergence, 0 at the map centre and several degrees far east or
    /// west at high latitude. The game's own conversion; on 0.8.7 (no such method) headings are already yaw.
    /// </summary>
    internal static float GridYaw(float trueHeadingDeg, GeoPosition at)
    {
        if (_trueToYaw == null) return trueHeadingDeg;
        try
        {
            _yawArgs[0] = trueHeadingDeg;
            _yawArgs[1] = at;
            return (float)_trueToYaw.Invoke(null, _yawArgs);
        }
        catch (Exception e) { Plugin.LogOnce("grid-yaw", e); return trueHeadingDeg; }
    }

    private static void AddFan(Vehicle v, BearingFanViewModel fan, Taskforce us)
    {
        if (!Plugin.ShowBearingFans.Value || fan.Range <= 0f) return;
        ObjectBase obj = v.Object;
        int domain = DomainOf(obj._type);
        if (!KindShown(obj, domain) || !SideShown(v.CurrentRelationship())) return;
        Color color;
        switch (v.CurrentRelationship())
        {
            case RelationsState.Hostile: color = Style.Hostile; break;
            case RelationsState.Friendly: color = Style.Friendly; break;
            case RelationsState.Neutral: color = Style.Neutral; break;
            default: color = Style.Unknown; break;
        }
        Vector3 origin = Utils.longLatToLocalV3(fan.Center, Globals._currentCenterTile);
        origin.y = 0f;
        string name = v.Identified.Value && v.Class.HasValue ? v.Class.Value.Value : TrackText(v.Id, domain);
        Fans.Add(new Fan
        {
            Origin = origin, HeadingDeg = GridYaw(fan.Heading, fan.Center), WidthDeg = Mathf.Max(fan.Width, 0.5f), Range = fan.Range, Color = color,
            Label = S.NoteFan.F(name, Mathf.Repeat(fan.Heading, 360f)),
        });
    }

    /// <summary>The name of what a weapon hit, as far as the player may know it in fair mode.</summary>
    private static string HitName(ObjectBase hit)
    {
        Taskforce us = Globals._playerTaskforce;
        bool known = Plugin.Visibility.Value == Plugin.VisibilityMode.Everything || hit._taskforce == us
                     || (us?.PlottingTable?.VehicleForObject(hit)?.Identified.Value ?? false);
        string name = known ? hit.ClassNameShort : null;
        return string.IsNullOrEmpty(name) ? S.EndTarget.T : name;
    }

    /// <summary>Own side, or something the player's side has on its plotting table.</summary>
    /// <summary>Fair-mode tracks drawn from the estimate (ellipse) or held still (frozen) this frame: nothing may point at their true position.</summary>
    internal static readonly HashSet<ObjectBase> Imprecise = new HashSet<ObjectBase>();
    internal static int PlacePrecise, PlaceEllipse, PlaceFrozen, PlaceMapTrue, PlaceMapEstimated, PlaceMapLost;
    /// <summary>For the QA log: name, state, ellipse semi-major (nm), drawn-to-true distance (nm).</summary>
    internal static readonly List<string> PlaceLog = new List<string>();

    private sealed class PlaceMemory
    {
        internal int State;
        internal Vector3 Last;
        internal bool HasLast;
        internal int Frame;
    }

    private static readonly Dictionary<ObjectBase, PlaceMemory> _placeMemory = new Dictionary<ObjectBase, PlaceMemory>();

    /// <summary>
    /// How a fair-mode track with a position is drawn, from the size of the game's error ellipse (Vehicle.ErrorEllipse, what the
    /// map draws; semi-axes in degrees of latitude = m / 111120):
    ///  0 precise - a fresh precise fix (radar / visual range and bearing), no ellipse, or an ellipse smaller than the margin
    ///    (PrecisionMarginNm, or 1.5 hull lengths for big ships): the true position, every frame;
    ///  1 ellipse - the game's estimate (Vehicle.KnownUnityPosition), which moves when the map does (its plot tick), with the
    ///    ellipse outline;
    ///  2 frozen - the ellipse is larger than FreezeAboveNm: held where it was last drawn, dimmed, no ellipse.
    /// Each edge has a margin (precise until 1.4 x the margin, frozen until 0.8 x the freeze size) so contacts do not flicker.
    /// </summary>
    /// <summary>
    /// Fair mode (ContactEllipses): 0 true position, 1 ellipse, 2 frozen, from the error ellipse's semi-major axis (nm), the hull size
    /// and the last state (with some hysteresis). Split out 2026-11-10 so the menu's "?" picture uses the same rule.
    /// </summary>
    internal static int PlaceState(int last, float semiNm, float hullNm, bool precise)
    {
        if (precise) return 0;
        float margin = Mathf.Max(Plugin.PrecisionMarginNm.Value, 1.5f * hullNm);
        float freeze = Mathf.Max(margin * 2f, Plugin.FreezeAboveNm.Value);
        switch (last)
        {
            case 0: return semiNm > margin * 1.4f ? (semiNm > freeze ? 2 : 1) : 0;
            case 1: return semiNm < margin ? 0 : semiNm > freeze ? 2 : 1;
            default: return semiNm < freeze * 0.8f ? (semiNm < margin ? 0 : 1) : 2;
        }
    }

    /// <summary>MapContacts: how far a lost track has faded after ageS game seconds (0 full, 1 gone).</summary>
    internal static float LostDim(float ageS) => Mathf.Clamp01(ageS / Mathf.Max(1f, Plugin.LostFadeSeconds.Value));

    private static Vector3 Placement(Vehicle v, ObjectBase obj, bool precise, out TrackPlace place)
    {
        place = default;
        if (!_placeMemory.TryGetValue(obj, out PlaceMemory m))
        {
            m = new PlaceMemory();
            _placeMemory[obj] = m;
        }
        m.Frame = Time.frameCount;
        ErrorEllipseViewModel el = null;
        try { el = v.ErrorEllipse; } catch (Exception e) { Plugin.LogOnce("ellipse", e); }
        float semiNm = el != null ? el.SemiMajorAxis * 111120f / 1852f : 0f;
        float hullNm = Models.RadiusOf(obj) * 2f / UnitsPerNm;
        int state = PlaceState(m.State, semiNm, hullNm, precise || el == null);
        m.State = state;
        Vector3 truth = obj.transform.position;
        Vector3 estimate = v.KnownUnityPosition ?? truth;
        Vector3 pos;
        if (state == 0) { pos = truth; m.HasLast = false; PlacePrecise++; }
        else if (state == 1)
        {
            pos = estimate;
            m.Last = pos;
            m.HasLast = true;
            place.A = el.SemiMajorAxis * 111120f / MetersPerUnit;
            place.B = el.SemiMinorAxis * 111120f / MetersPerUnit;
            place.Heading = GridYaw(el.Heading, el.Center) * Mathf.Deg2Rad;
            PlaceEllipse++;
        }
        else
        {
            if (!m.HasLast) { m.Last = estimate; m.HasLast = true; }
            pos = m.Last;
            PlaceFrozen++;
        }
        place.State = state;
        if (QA.Active)
            PlaceLog.Add($"{obj.ClassNameShort}:{(state == 0 ? "precise" : state == 1 ? "ellipse" : "frozen")} {semiNm:F2}nm A {place.A:F1}u B {place.B:F2}u off {Vector3.Distance(new Vector3(pos.x, 0f, pos.z), new Vector3(truth.x, 0f, truth.z)) / UnitsPerNm:F2}nm");
        if (_placeMemory.Count > 1500)
        {
            var stale = new List<ObjectBase>();
            foreach (var kv in _placeMemory) if (kv.Key == null || Time.frameCount - kv.Value.Frame > 600) stale.Add(kv.Key);
            foreach (ObjectBase o in stale) _placeMemory.Remove(o);
        }
        return pos;
    }

    private static readonly Dictionary<ObjectBase, double> _lostSince = new Dictionary<ObjectBase, double>();
    private static readonly List<ObjectBase> _lostGone = new List<ObjectBase>();

    /// <summary>
    /// MapContacts: identified, or held on a precise fix (radar / visual range and bearing) -> the true position (the game's own 3D
    /// view shows identified units' models there too). Otherwise the map's position for the track (Vehicle.Position = the centre of
    /// its position estimate, what the minimap draws; it moves on the plot tick) with a dashed symbol. Lost (dormant) -> the map's
    /// last position, dashed, fading out over LostFadeSeconds.
    /// </summary>
    private static Vector3 MapPlace(Vehicle v, ObjectBase obj, bool precise, bool live, out TrackPlace place)
    {
        place = default;
        Vector3 truth = obj.transform.position;
        Vector3 map = v.KnownUnityPosition ?? truth;
        if (!live)
        {
            double now = GameTime.missionElapsedTime;
            if (!_lostSince.TryGetValue(obj, out double t0)) { t0 = now; _lostSince[obj] = t0; }
            place.State = 3;
            place.Dim = LostDim((float)(now - t0));
            PlaceMapLost++;
            if (QA.Active) PlaceLog.Add($"{obj.ClassNameShort}:lost dim {place.Dim:F2} off {Vector3.Distance(new Vector3(map.x, 0f, map.z), new Vector3(truth.x, 0f, truth.z)) / UnitsPerNm:F2}nm");
            return map;
        }
        _lostSince.Remove(obj);
        if (_lostSince.Count > 500)
        {
            // (only the ones that are gone: clearing all of it restarted every lost track's fade, 2026-11-10)
            _lostGone.Clear();
            foreach (var kv in _lostSince) if (kv.Key == null || kv.Key.IsDestroyed) _lostGone.Add(kv.Key);
            foreach (ObjectBase k in _lostGone) _lostSince.Remove(k);
            if (_lostSince.Count > 2000) _lostSince.Clear();
        }
        if (precise || v.Identified.Value)
        {
            PlaceMapTrue++;
            if (QA.Active) PlaceLog.Add($"{obj.ClassNameShort}:true ({(precise ? "fix" : "identified")})");
            return truth;
        }
        place.State = 3;
        PlaceMapEstimated++;
        if (QA.Active) PlaceLog.Add($"{obj.ClassNameShort}:estimated off {Vector3.Distance(new Vector3(map.x, 0f, map.z), new Vector3(truth.x, 0f, truth.z)) / UnitsPerNm:F2}nm");
        return map;
    }

    internal static bool Visible(ObjectBase o)
    {
        Taskforce us = Globals._playerTaskforce;
        if (o == null || us == null) return false;
        if (StrictOutsider(o)) return false;   // strict fair: its own contact is a bare label, nothing of it is drawn
        return o._taskforce == us || us.PlottingTable?.VehicleForObject(o) != null || o is WeaponBase w && (AtOwnAircraft(w, us) || AntiAirShown(w))
               || o is Missile gm && gm._missileGroup != null && _seenGroups.ContainsKey(gm._missileGroup);
    }

    /// <summary>Fair mode, the game's "Hide Unidentified In 3D" off: every anti-air missile; on: only what your side tracks.</summary>
    private static bool AntiAirShown(WeaponBase w) => !HideActive && AntiAir(w);

    /// <summary>The game's Gameplay option "Hide Unidentified In 3D" (OptionsManager.HideUnidentifiedIn3D).</summary>
    internal static bool HideOption => Singleton<OptionsManager>.InstanceExists() && Singleton<OptionsManager>.Instance.HideUnidentifiedIn3D;

    /// <summary>Fair mode with the game hiding unidentified things in 3D.</summary>
    internal static bool HideActive => Plugin.Fair && HideOption || Plugin.Strict;

    /// <summary>
    /// A unit the game hides in 3D right now (ObjectsManager's rule: a unit of another side, not destroyed, that your side has not
    /// identified), while fair mode follows that option.
    /// </summary>
    internal static bool HiddenUnit(ObjectBase o)
    {
        if (StrictOutsider(o)) return true;   // strict fair: nothing of it but its label (Contact.LabelOnly)
        if (!HideActive || o == null || !o.isUnit() || o.IsDestroyed) return false;
        Taskforce us = Globals._playerTaskforce;
        if (us == null || o._taskforce == us) return false;
        return !(us.PlottingTable?.VehicleForObject(o)?.Identified.Value ?? false);
    }

    /// <summary>
    /// Strict fair (to-do 120): not yours and not an identified ally or neutral - by the game's real side, only once identified, never
    /// the player's manual mark. Such a contact is a name label only (Contact.LabelOnly); nothing else of it or aimed at it is drawn
    /// past where its track is drawn.
    /// </summary>
    internal static bool StrictOutsider(ObjectBase o)
    {
        if (!Plugin.Strict || o == null) return false;
        Taskforce us = Globals._playerTaskforce;
        if (us == null || o._taskforce == us) return false;
        if (!(us.PlottingTable?.VehicleForObject(o)?.Identified.Value ?? false)) return true;
        RelationsState r = us.RelationshipTo(o._taskforce);
        return r != RelationsState.Friendly && r != RelationsState.Neutral;
    }

    /// <summary>This frame's strict-fair label-only contacts (Contact.LabelOnly).</summary>
    internal static readonly HashSet<ObjectBase> LabelOnly = new HashSet<ObjectBase>();

    private static bool? _lastHideOption;

    /// <summary>
    /// The game's Hide Unidentified In 3D turned on (or found on at start): Sensor View goes to Strict fair and remembers the mode it
    /// was in; turned off: back to that mode (Fair when none). Only on a change, so the menu can still pick another mode meanwhile.
    /// </summary>
    internal static void FollowHideOption()
    {
        if (!Singleton<OptionsManager>.InstanceExists()) return;
        bool on = HideOption;
        if (_lastHideOption == on) return;
        bool first = _lastHideOption == null;
        _lastHideOption = on;
        if (on && !Plugin.Strict)
        {
            Plugin.StrictReturn.Value = Plugin.Visibility.Value.ToString();
            Plugin.Visibility.Value = Plugin.VisibilityMode.Strict;
            Plugin.Log.LogInfo("Hide Unidentified In 3D is on: strict fair mode");
        }
        else if (!on && !first && Plugin.Strict)
        {
            Plugin.VisibilityMode back = Plugin.VisibilityMode.PlayerTracks;
            if (System.Enum.TryParse(Plugin.StrictReturn.Value, out Plugin.VisibilityMode saved) && saved != Plugin.VisibilityMode.Strict) back = saved;
            Plugin.Visibility.Value = back;
            Plugin.StrictReturn.Value = "";
            Plugin.Log.LogInfo("Hide Unidentified In 3D is off: back to " + back);
        }
    }

    /// <summary>Objects drawn as contacts this frame (a hidden unit's stand-in exists only then).</summary>
    internal static readonly HashSet<ObjectBase> Collected = new HashSet<ObjectBase>();

    /// <summary>
    /// Switches the game's own option the way its options menu applies it (OptionsMenuViewModel.ApplyOptions): reload usersettings.ini from
    /// disk (OptionsManager.ReadOptions - so nothing else in that file, the mod list included, is written back stale), write the entry, set
    /// the live value and save the file (OptionsManager.WriteOptions). The menu, the saved settings and the button then agree.
    /// </summary>
    internal static void SetHideOption(bool on)
    {
        try
        {
            if (!Singleton<OptionsManager>.InstanceExists()) return;
            OptionsManager om = Singleton<OptionsManager>.Instance;
            om.ReadOptions();
            om.OptionsIni.writeValue("Gameplay", "HideUnidentifiedIn3D", on);
            om.HideUnidentifiedIn3D = on;
            om.WriteOptions();
            Plugin.Log.LogInfo("Hide Unidentified In 3D " + (on ? "on" : "off") + " (saved to usersettings.ini)");
        }
        catch (Exception e) { Plugin.LogOnce("hide-option", e); }
    }

    /// <summary>An unidentified contact's name: just its track number (the game's Vehicle.Id, e.g. 7003), else the old "AIR ?" form.</summary>
    private static string UnidentifiedName(ObjectBase obj, int domain)
    {
        Vehicle v = Globals._playerTaskforce?.PlottingTable?.VehicleForObject(obj);
        return v != null ? TrackText(v.Id, domain) : UnknownTrack(domain);
    }

    private static string TrackText(int id, int domain) => id > 0 ? id.ToString() : UnknownTrack(domain);

    private static string UnknownTrack(int domain) => (domain == 1 ? S.UnknownAir : domain == 2 ? S.UnknownSub : S.UnknownSurface).T;

    /// <summary>Fair mode: the missile groups your table holds at least one member of (value: that member is identified).</summary>
    private static readonly Dictionary<MissileGroup, bool> _seenGroups = new Dictionary<MissileGroup, bool>();

    /// <summary>Fair mode: units drawn at an estimated spot -> offset from where they really are (their radars' beams start there too).</summary>
    internal static readonly Dictionary<ObjectBase, Vector3> DrawnShift = new Dictionary<ObjectBase, Vector3>();

    /// <summary>Fair mode: untracked anti-ship / land-attack missiles near the camera, drawn as a model only (Models.Draw).</summary>
    internal static readonly List<(ObjectBase obj, Color col)> ModelOnly = new List<(ObjectBase, Color)>();
    private const float NearbyModelUnits = 5f * UnitsPerNm;

    private static Color RelationColor(RelationsState rel)
    {
        switch (rel)
        {
            case RelationsState.Hostile: return Style.Hostile;
            case RelationsState.Friendly: return Style.Friendly;
            case RelationsState.Neutral: return Style.Neutral;
            default: return Style.Unknown;
        }
    }

    /// <summary>Fair mode shows every anti-air missile in flight: fired at something airborne (Scene.IsAirShot), so not a dual-mode SAM fired at a ship or land.</summary>
    private static bool AntiAir(WeaponBase w) => w is Missile m && m._launchTime > 0.0 && !m.IsDestroyed && Scene.IsAirShot(m);

    /// <summary>The weapon's target (commanded or locked) is one of your aircraft or helicopters.</summary>
    /// <summary>The weapon's commanded or locked target is the unit you follow (Spectated).</summary>
    private static bool AtSpectated(WeaponBase w)
    {
        ObjectBase spec = Spectated;
        if (spec == null || spec._taskforce != Globals._playerTaskforce) return false;   // one of your own units
        return w.CurrentIntendedTargetObject == spec || w._seeker?._lockedOnTarget == spec;
    }

    private static bool AtOwnAircraft(WeaponBase w, Taskforce us)
    {
        ObjectBase t = w.CurrentIntendedTargetObject;
        if (t == null || t._taskforce != us) t = w._seeker?._lockedOnTarget;
        return t != null && t._taskforce == us && t.IsAirUnit && !t.IsDestroyed;
    }

    internal static bool IsCountermeasureType(ObjectBase o)
    {
        return o != null && (o._type == ObjectBase.ObjectType.Chaff || o._type == ObjectBase.ObjectType.Noisemaker || o._type == ObjectBase.ObjectType.Decoy);
    }

    /// <summary>The weapon's seeker is locked on a countermeasure (or its commanded target has become one).</summary>
    internal static bool IsSpoofed(WeaponBase w)
    {
        SeekerBase sk = w._seeker;
        return IsCountermeasureType(sk?.getLockedOnCountermeasure()) || IsCountermeasureType(sk?._lockedOnTarget)
               || IsCountermeasureType(w.CurrentIntendedTargetObject);
    }

    // ---- where weapons ended ---------------------------------------------------------------------------------

    internal struct Marker
    {
        internal Vector3 Pos;
        internal string Text;
        internal string Reason;   // name + reason, for merging a salvo that ended the same way
        internal string Name, Why;   // the weapon's name and why it ended (the "marker" layout's name / reason)
        internal int Count;
        internal Color Color;
        internal float Until;
        internal float Life;   // seconds it stays: its weapon section's "End markers stay for" (LookSettings)
    }

    internal static readonly List<Marker> Markers = new List<Marker>();

    /// <summary>The game moved the world by delta (Relocation): end markers and the weapons' last seen places move with it.</summary>
    internal static void Shift(Vector3 delta)
    {
        for (int i = 0; i < Markers.Count; i++) { Marker m = Markers[i]; m.Pos += delta; Markers[i] = m; }
        foreach (LastSeen s in _seenWeapons.Values) { s.Pos += delta; s.TargetPos += delta; }
        foreach (FlightLog f in _flights.Values) f.Last += delta;                   // bug list 2026-11-12 #2: no distance jump
        foreach (PlaceMemory m in _placeMemory.Values) if (m.HasLast) m.Last += delta;
    }

    private sealed class LastSeen
    {
        internal Vector3 Pos, TargetPos;
        internal float Speed;
        internal bool HasTarget, Lost, Spoofed, CiwsWreck, SeekerFail, LaunchFail, Precise;   // Precise: drawn where it really is, so its end can be too
        internal string EgCause;   // ExtendedGuidance's track loss cause on the last collect (notch, clutter ...), null while tracking
        internal bool Own, AtUs;   // your side's; another side's aimed at your side (for the weapon filters)
        internal bool Bare;        // last collected as a Bare contact (fair mode, untracked missile at the spectated unit): no end X
        internal bool LabelOnly;   // last collected as a strict-fair outsider (Contact.LabelOnly): no end X, no module event
        internal float Fuel, FuelBurn;   // percent left, and percent used per collect (a weapon is destroyed the frame its fuel goes below 0)
        internal WeaponBase.FlightStage Stage;
        internal string Name;
        internal Color Color;
        internal int Frame;
    }

    private static readonly Dictionary<ObjectBase, LastSeen> _seenWeapons = new Dictionary<ObjectBase, LastSeen>();
    private static int _lastCollectFrame = -1000, _prevCollectFrame = -1000;

    // ---- the Show filters (panel tab Show) ----------------------------------------------------------------------------------

    /// <summary>Kind filters: Air, Subsurface, Ground (land units), Surface (ships and anything else on the surface).</summary>
    internal static bool KindShown(ObjectBase obj, int domain)
    {
        // life rafts are Vessels in the game: their own switch (user 2026-11-03), not Surface ships
        if (obj._obp != null && obj._obp._unitRoles.Contains(ObjectBaseParameters.UnitRoles.LifeRaft)) return Plugin.ShowSurvivors.Value;
        if (domain == 1) return Plugin.ShowAir.Value;
        if (domain == 2) return Plugin.ShowSub.Value;
        return obj is LandUnit ? Plugin.ShowGround.Value : Plugin.ShowSurface.Value;
    }

    /// <summary>Side filters for units of other sides (your own units have Own units).</summary>
    internal static bool SideShown(RelationsState rel)
    {
        switch (rel)
        {
            case RelationsState.Friendly: return Plugin.ShowFriendly.Value;
            case RelationsState.Neutral: return Plugin.ShowNeutral.Value;
            case RelationsState.Hostile: return Plugin.ShowHostile.Value;
            default: return Plugin.ShowUnknown.Value;
        }
    }

    /// <summary>Weapon filters: Own weapons; other sides' weapons aimed at your side; the rest (Other weapons).</summary>
    internal static bool WeaponShown(WeaponBase w, bool own, Taskforce us)
    {
        if (own) return Plugin.ShowOwnWeapons.Value;
        return AimedAtUs(w, us) ? Plugin.ShowWeaponsAtUs.Value : Plugin.ShowOtherWeapons.Value;
    }

    /// <summary>The weapon's commanded or locked target is one of your side's units or weapons.</summary>
    internal static bool AimedAtUs(WeaponBase w, Taskforce us)
    {
        if (w == null || us == null) return false;
        ObjectBase t = w.CurrentIntendedTargetObject;
        if (t != null && t._taskforce == us) return true;
        ObjectBase locked = w._seeker?._lockedOnTarget;
        return locked != null && locked._taskforce == us;
    }

    private static void Remember(WeaponBase w, Vector3 pos, Vector3 vel, Color color, bool precise)
    {
        WireBays.Note(w);
        if (!_seenWeapons.TryGetValue(w, out LastSeen s))
        {
            s = new LastSeen();
            _seenWeapons[w] = s;
        }
        ObjectBase target = w.CurrentIntendedTargetObject;
        s.HasTarget = target != null && !target.IsDestroyed;
        s.TargetPos = s.HasTarget ? target.transform.position : pos;
        s.Pos = pos;
        s.Precise = precise;
        s.Speed = vel.magnitude;
        s.Lost = NoLink(w);
        s.SeekerFail = w._seekerMalfunction.Value;
        s.LaunchFail = w._launchMalfunction.Value;
        s.Spoofed = IsSpoofed(w);
        s.CiwsWreck = w._isCiwsWreck;
        s.EgCause = Truth.LossCause(w);
        // the target's "Notching" line: recorded here for every collected missile, not only those whose beams are drawn (2026-11-04)
        Truth.Notched(w, out _);
        float fuel = w._remainingRangePercent;
        if (s.Frame > 0 && fuel < s.Fuel) s.FuelBurn = Mathf.Max(s.FuelBurn * 0.9f, s.Fuel - fuel);
        s.Fuel = fuel;
        s.Stage = w._flightStage;
        s.Name = w.ClassNameShort;
        Taskforce us = Globals._playerTaskforce;
        s.Own = w._taskforce == us;
        s.AtUs = !s.Own && AimedAtUs(w, us);
        s.Bare = _addBare;
        s.LabelOnly = StrictOutsider(w);
        s.Color = color;
        s.Frame = Time.frameCount;
    }

    /// <summary>A weapon seen on an earlier frame that no longer exists left a marker where it was last seen, with a guess at why it ended.</summary>
    private static void Reap()
    {
        Markers.RemoveAll(m => m.Until < Time.unscaledTime);
        if (_seenWeapons.Count == 0) return;
        List<ObjectBase> done = null;
        foreach (var kv in _seenWeapons)
        {
            LastSeen s = kv.Value;
            if (s.Frame == Time.frameCount) continue;
            if (kv.Key == null || kv.Key.IsDestroyed)
            {
                if (done == null) done = new List<ObjectBase>();
                done.Add(kv.Key);
                AddMarker(kv.Key, kv.Key as WeaponBase, s, s.Frame >= _prevCollectFrame);
            }
            else if (Time.frameCount - s.Frame > 600)
            {
                if (done == null) done = new List<ObjectBase>();
                done.Add(kv.Key);
            }
        }
        if (done != null) foreach (ObjectBase k in done) _seenWeapons.Remove(k);
    }

    /// <summary>
    /// A marker where a weapon ended, with why (see <see cref="EndReason"/>). seenAtEnd: it was collected on the last collect before
    /// it ended. In fair mode a weapon of another side whose track your side had lost before it ended leaves no marker (you did not
    /// see it end), unless it hit one of your units.
    /// </summary>
    private static void AddMarker(ObjectBase key, WeaponBase weapon, LastSeen s, bool seenAtEnd)
    {
        Ends.Outcome o = Ends.Take(key);
        string end = Ends.TakeEnd(weapon);
        Vector3 endPos = default;
        bool haveEnd = !ReferenceEquals(key, null) && Explosions.EndPos.TryGetValue(key, out endPos);
        if (!ReferenceEquals(key, null)) Explosions.EndPos.Remove(key);
        if (s.LabelOnly) return;   // strict fair: another side's weapon ends unseen - the game's own effects show it
        bool markerOn = !s.Bare && Features.Ours(Feature.EndMarkers) && Plugin.EndMarkersBy.On(Cats.Of(weapon)) &&
                        (s.Own ? Plugin.ShowOwnWeapons.Value : s.AtUs ? Plugin.ShowWeaponsAtUs.Value : Plugin.ShowOtherWeapons.Value);
        bool tell = Extensions.WantsEvents;   // modules hear of every end the player may know of, with or without a marker
        if (!markerOn && !tell) return;
        Taskforce us = Globals._playerTaskforce;
        // (a destroyed weapon's Unity object already compares equal to null: test the reference)
        if (Plugin.Fair && !seenAtEnd && !ReferenceEquals(weapon, null) && weapon._taskforce != us)
        {
            bool hitOurs = false;
            if (o != null) foreach (ObjectBase h in o.Hits) if (!ReferenceEquals(h, null) && h._taskforce == us) { hitOurs = true; break; }
            if (!hitOurs) return;
        }
        bool blasted = o != null && o.Blasted;
        // the exact spot the game destroyed it at; a track drawn from an estimate keeps the position the view showed
        // (to-do 50: also the game's spot when the last drawn one is stale - not collected at the end - or when it was shot down: a
        // kill is seen where it happens, while a frozen or estimated plot can sit miles from the missile)
        bool trueSpot = haveEnd && (s.Precise || !seenAtEnd || (o != null && o.Killed));
        Vector3 where = blasted ? o.BlastPos : trueSpot ? endPos : s.Pos;
        bool outOfView = OutOfView(where);
        if (outOfView && !tell) return;
        string reason = EndReason(weapon, s, o, end);
        if (tell)
        {
            try { Extensions.WeaponEnded(key, where, string.IsNullOrEmpty(s.Name) ? S.EndWeapon.T : s.Name, reason, s.Own || Plugin.AllUnits); }
            catch (Exception e) { Plugin.LogOnce("extensions-ended", e); }
        }
        if (!markerOn || outOfView) return;
        // to-do 50 (an end X far from where the missile died): which position the marker took and how far apart the candidates were
        if (DrawLog.On)
        {
            const float nm = 67.200066f / 1852f;
            Plugin.Log.LogInfo($"End marker {s.Name}: {reason}; placed at the {(blasted ? "blast" : trueSpot ? "game's end spot" : "last drawn spot")}" +
                               $" (blast {(blasted ? "yes" : "no")}, end spot {(haveEnd ? $"{(endPos - where).magnitude * nm:0.00} nm off" : "none")}, last drawn " +
                               $"{(s.Pos - where).magnitude * nm:0.00} nm off, precise {s.Precise}, seen at end {seenAtEnd}, compression {Time.timeScale:0.#})");
        }
        string weaponName = string.IsNullOrEmpty(s.Name) ? S.EndWeapon.T : s.Name;
        string reasonKey = weaponName + ": " + reason;
        // a salvo that ended the same way in the same place is one marker with a count
        const float mergeUnits = 13.78f;   // half a nautical mile
        for (int i = 0; i < Markers.Count; i++)
        {
            Marker m = Markers[i];
            if (m.Reason != reasonKey || (m.Pos - where).sqrMagnitude > mergeUnits * mergeUnits) continue;
            m.Count++;
            m.Text = m.Count + "x " + reasonKey;   // (the log's form; the label comes from the marker layout)
            m.Life = Mathf.Max(1f, LookSettings.DeathMarkerSeconds.Of(Cats.Of(weapon)));
            m.Until = Time.unscaledTime + m.Life;
            Markers[i] = m;
            return;
        }
        Markers.Add(new Marker
        {
            Pos = where,
            Reason = reasonKey,
            Name = weaponName,
            Why = reason,
            Count = 1,
            Text = reasonKey,
            Color = _decoyedEnd ? Style.Spoofed : s.Color,
            Until = Time.unscaledTime + Mathf.Max(1f, LookSettings.DeathMarkerSeconds.Of(Cats.Of(weapon))),
            Life = Mathf.Max(1f, LookSettings.DeathMarkerSeconds.Of(Cats.Of(weapon))),
        });
    }

    /// <summary>
    /// Why a weapon ended, from the game's own records (<see cref="Ends"/>): a failed warhead, the units its blast hit, the weapons it
    /// shot down, what shot it down; else what happened before the end (missed its target on the game's hit roll, decoyed, jammed,
    /// seeker failed, guidance lost and why) joined to how it ended (hit the sea or land, out of fuel / end of run, max flight time,
    /// self-destructed, too deep, a burst that hit nothing). Only when the game gave no reason does it fall back to the last frame's
    /// guesses (fuel nearly gone, the self-destruct stage).
    /// </summary>
    /// <summary>The last EndReason was "decoyed" (the marker goes orange).</summary>
    private static bool _decoyedEnd;

    private static string EndReason(WeaponBase w, LastSeen s, Ends.Outcome o, string end)
    {
        _decoyedEnd = false;
        bool underwater = w is Torpedo;
        if (o != null)
        {
            if (o.Blasted && o.Dud) return S.EndDud.T;
            if (o.Hits.Count > 0 && !ReferenceEquals(o.Hits[0], null)) return More(S.EndHit.F(HitName(o.Hits[0])), o.Hits.Count);
            if (o.Kills > 0 && !ReferenceEquals(o.Downed, null))
                return More((o.Downed is Torpedo ? S.EndDestroyedWeapon : S.EndShotDownWeapon).F(HitName(o.Downed)), o.Kills);
            if (o.Killed)
                return string.IsNullOrEmpty(o.KillerName) || Plugin.Strict ? (underwater ? S.EndDestroyed : S.EndShotDown).T
                                                          : (underwater ? S.EndDestroyedBy : S.EndShotDownBy).F(o.KillerName);
        }
        if (end == "external") return (underwater ? S.EndDestroyed : S.EndShotDown).T;

        // what happened before the end
        string why = null;
        bool egCauseUsed = false;
        if (s.LaunchFail) why = S.EndLaunchFailed.T;
        else if (Ends.Missed(w, out ObjectBase missedTarget, out bool jammedMiss))
        {
            // (ExtendedGuidance zeroes the game's jamming deviation that Ends.Missed reads: its own cause says it instead)
            if (s.EgCause == "jamming") { jammedMiss = true; egCauseUsed = true; }
            why = (jammedMiss ? S.EndMissedJammed : S.EndMissed).F(HitName(missedTarget));
        }
        else if ((o != null && o.Decoyed) || s.Spoofed || (w is Missile m && m._wasSpoofed)) { why = S.EndDecoyed.T; _decoyedEnd = true; }
        else if (o != null && o.Jammed) why = S.EndJammed.T;
        else if (s.SeekerFail) why = S.EndSeekerFailed.T;
        else if (s.Lost)
        {
            string link = Ends.LinkLossReason(w);
            why = link == null ? S.EndGuidanceLost.T : S.EndGuidanceLostWhy.F(link);
        }
        // strict fair: none of the above but your own weapon's failures - why it missed, decoys and jamming are not shown by the game
        if (Plugin.Strict)
        {
            _decoyedEnd = false;
            why = s.LaunchFail ? S.EndLaunchFailed.T : s.SeekerFail ? S.EndSeekerFailed.T : s.Lost ? S.EndGuidanceLost.T : null;
        }
        // ExtendedGuidance had lost the track when it ended: why (notch, clutter, jamming ...)
        if (s.EgCause != null && !egCauseUsed && !Plugin.Strict && !s.LaunchFail && !s.SeekerFail) why = why == null ? S.EndTrackLost.F(s.EgCause) : S.EndWhyCause.F(why, s.EgCause);
        if ((!ReferenceEquals(w, null) && w._isCiwsWreck) || s.CiwsWreck) why = why == null ? S.EndCiwsWreck.T : S.EndCiwsWreckAnd.F(why);

        // how it ended
        string how;
        if (o != null && o.Blasted)
        {
            if (end == "land") how = S.EndHitLand.T;
            else if (o.DirectHit is WeaponBase dw && dw._type != ObjectBase.ObjectType.Chaff) how = S.EndBurstOn.F(HitName(dw));
            else how = S.EndBurstNoHit.T;
        }
        else
        {
            switch (end)
            {
                case "water": how = S.EndHitSea.T; break;
                case "land": how = S.EndHitLand.T; break;
                case "range": how = (underwater ? S.EndOfRun : S.EndOutOfFuel).T; break;
                case "lifetime": how = S.EndMaxTime.T; break;
                case "selfdestruct": case "targetlost": how = S.EndSelfDestructed.T; break;
                case "order": how = S.EndSelfDestructedOrder.T; break;
                case "depth": how = (underwater ? S.EndTooDeep : S.EndEnded).T; break;
                default: how = null; break;
            }
        }
        if (how == null)
        {
            bool ranOut = (w is Missile || w is Torpedo) && s.Fuel <= Mathf.Max(0.5f, 3f * s.FuelBurn);
            if (s.Stage == WeaponBase.FlightStage.SelfDestruct) how = S.EndSelfDestructed.T;
            else if (ranOut) how = (underwater ? S.EndOfRun : S.EndOutOfFuel).T;
        }
        if (why == null) return how ?? S.EndEnded.T;
        return how == null ? why : S.EndWhyHow.F(why, how);
    }

    private static string More(string reason, int count) => count > 1 ? S.EndMore.F(reason, count - 1) : reason;

    /// <summary>
    /// Not drawn: beyond the camera's horizon (Horizon limit, Show all units only) or beyond the draw distance ([Visibility]
    /// DrawDistanceNm, both modes; 0 = no limit), counted from the camera.
    /// </summary>
    internal static bool OutOfView(Vector3 pos)
    {
        if (Plugin.Horizon && !WithinHorizon(pos)) return true;
        return _camera != null && BeyondDrawDistance(pos, _camera.transform.position);
    }

    /// <summary>[General] DrawDistanceNm: pos is further from the camera than that (0 = no limit). Split out 2026-11-10.</summary>
    internal static bool BeyondDrawDistance(Vector3 pos, Vector3 camPos)
    {
        float nm = Plugin.DrawDistanceNm.Value;
        if (nm <= 0f) return false;
        float lim = nm * 1852f / MetersPerUnit;
        return (pos - camPos).sqrMagnitude > lim * lim;
    }

    /// <summary>The contact is inside the geometric horizon of the camera plus the horizon of its own height (a floor of 3 nm, so a low camera does not blank the view).</summary>
    internal static bool WithinHorizon(Vector3 pos)
    {
        if (_camera == null) return true;
        Vector3 cp = _camera.transform.position;
        // a camera under the sea is the sonar's world: no eye horizon
        if (cp.y < 0f) return true;
        float dx = pos.x - cp.x, dz = pos.z - cp.z;
        float distM = Mathf.Sqrt(dx * dx + dz * dz) * MetersPerUnit;
        return distM <= HorizonMeters(cp.y * MetersPerUnit, Mathf.Max(0f, pos.y) * MetersPerUnit + 10f, 3.57f);
    }

    /// <summary>Distance in metres to the horizon for an eye at heightA and a target at heightB (k = 3.57 geometric, 4.12 radar).</summary>
    internal static float HorizonMeters(float heightA, float heightB, float k)
    {
        float meters = 1000f * k * (Mathf.Sqrt(Mathf.Max(heightA, 2f)) + Mathf.Sqrt(Mathf.Max(heightB, 2f)));
        return Mathf.Max(meters, 5556f);
    }

    private static int DomainOf(ObjectBase.ObjectType t)
    {
        switch (t)
        {
            case ObjectBase.ObjectType.Aircraft:
            case ObjectBase.ObjectType.Helicopter:
            case ObjectBase.ObjectType.Missile:
            case ObjectBase.ObjectType.ASROC:
            case ObjectBase.ObjectType.RBU:
            case ObjectBase.ObjectType.Bomb:
            case ObjectBase.ObjectType.AerialRocket:
                return 1;
            case ObjectBase.ObjectType.Submarine:
            case ObjectBase.ObjectType.Torpedo:
            case ObjectBase.ObjectType.Biologic:
                return 2;
            default:
                return 0;
        }
    }

    // ---- drawing --------------------------------------------------------------------------------------------

    /// <summary>For the QA log: what was collected and how long the view's own drawing took (average over recent frames).</summary>
    internal static int ContactCount => _contacts.Count;
    /// <summary>This frame's contacts, for the extension API (SensorViewInfo / SensorViewCanvas).</summary>
    internal static List<Contact> Contacts => _contacts;
    /// <summary>Counts Collect runs: the extension API's per-frame caches key on it.</summary>
    internal static int CollectFrame;
    /// <summary>The game's selected unit at the last Collect.</summary>
    internal static ObjectBase ActiveObject;
    /// <summary>The camera the view draws in (screen drawing for extensions).</summary>
    internal static Camera ViewCamera => _camera;
    /// <summary>Lowest pixel row (from the top) of the main button when it sits in the top-right corner, else 0.</summary>
    internal static float ControlsBottom;
    internal static int WeaponContactCount => _contacts.Count(c => c.IsWeapon);
    internal static double DrawMsAverage;
    private static readonly System.Diagnostics.Stopwatch _drawWatch = new System.Diagnostics.Stopwatch();
    private static readonly System.Diagnostics.Stopwatch _collectWatch = new System.Diagnostics.Stopwatch();

    private static void OnPostRender(Camera cam)
    {
        if (cam == null) return;
        bool drawWorld = On && cam == _camera;
        bool overlay = _inMissionBefore && Plugin.Active && (drawWorld || (!On && cam == CameraManager.Main));
        if (!overlay) return;
        _drawWatch.Restart();
        try
        {
            if (_material == null) _material = MakeMaterial();
            if (_material == null) return;
            TextGL.Begin(cam);
            if (drawWorld)
            {
                DebugState.BeginFrame();
                DrawWorld(cam);
                BuildLabels(cam);
            }
            BuildControls();
            if (drawWorld)
            {
                try { Extensions.DrawScreen(); }
                catch (Exception e) { Plugin.LogOnce("extensions-screen", e); }
            }
            TextGL.Flush(_material);
            if (drawWorld) DebugState.EndFrame(cam);
            // the options menu's "?" preview, into its own texture (shown by the menu)
            if (OptionsMenu.Open) Scene.RenderPreview(cam, _material);
        }
        catch (Exception e)
        {
            Plugin.LogOnce("postrender", e);
        }
        DrawMsAverage = DrawMsAverage * 0.95 + _drawWatch.Elapsed.TotalMilliseconds * 0.05;
        Perf.Drew(_drawWatch.Elapsed.TotalMilliseconds);
    }

    private static void DrawWorld(Camera cam)
    {
        GL.PushMatrix();
        bool lines = false;
        // (try / finally, 2026-11-10: an error part-way used to leave the matrix pushed and a GL.Begin open for the game's own drawing)
        try
        {
            // hybrid view: the game draws the world (terrain, grid, models) itself, so only the overlay passes run here; clear the
            // drawn-model set so symbols are not hidden under models the game drew
            if (Plugin.HybridView.Value)
            {
                Models.Drawn.Clear();
                // our own world layers on top of the game's picture, each by its own setting (to-do 104); the game's depth is cleared
                // first so ours are not cut by its terrain and sea
                bool tOn = Plugin.HybridTerrain.Value, gOn = Plugin.HybridGrid.Value, mOn = Plugin.HybridModels.Value;
                if (tOn || gOn || mOn) GL.Clear(true, false, Color.black);
                bool terrain = tOn && Terrain.Draw(cam);
                if (gOn)
                {
                    if (_depthMaterial == null) _depthMaterial = MakeMaterial(depthTest: true);
                    if (_depthMaterial != null) _depthMaterial.SetPass(0);
                    Scene.DrawGridPass(cam, _ringCenter, _haveRingCenter);
                }
                else Scene.DrawGridPass(cam, _ringCenter, _haveRingCenter, spacingOnly: true);   // nothing drawn: the sonar layer's size
                if (terrain) GL.Clear(true, false, Color.black);
                if (mOn) Models.Draw(cam, _contacts);
            }
            else
            {
                // terrain first (depth-tested), then the sea grid tested against it so land hides the grid under it, then the depth is
                // cleared so everything else draws over the terrain as before
                bool terrain = Terrain.Draw(cam);
                if (_depthMaterial == null) _depthMaterial = MakeMaterial(depthTest: true);
                if (_depthMaterial != null) _depthMaterial.SetPass(0);
                Scene.DrawGridPass(cam, _ringCenter, _haveRingCenter);
                if (terrain) GL.Clear(true, false, Color.black);
                Models.Draw(cam, _contacts);
            }
            Explosions.DrawSolids(cam);
            _material.SetPass(0);
            Scene.Draw(cam, _contacts, _ringCenter, _haveRingCenter);
            _material.SetPass(0);
            GL.Begin(GL.LINES);
            lines = true;
            Rounds.Draw(cam);
            Explosions.DrawSplashes(cam);
            GL.End();
            lines = false;
            Rounds.DrawTracers();
        }
        finally
        {
            if (lines) GL.End();
            GL.PopMatrix();
        }
    }

    private static Material _depthMaterial;

    private static Material MakeMaterial(bool depthTest = false)
    {
        Shader shader = Shader.Find("Hidden/Internal-Colored");
        if (shader == null)
        {
            Plugin.Log.LogError("Shader Hidden/Internal-Colored not found: the sensor view cannot draw.");
            return null;
        }
        var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
        m.SetInt("_ZWrite", 0);
        m.SetInt("_ZTest", (int)(depthTest ? UnityEngine.Rendering.CompareFunction.LessEqual : UnityEngine.Rendering.CompareFunction.Always));
        // depth-tested lines (the grid on the terrain) are pulled a little towards the camera so they sit on the ground, not in it
        if (depthTest && m.HasProperty("_ZBias")) m.SetFloat("_ZBias", -4f);
        return m;
    }

    // ---- labels and the button ------------------------------------------------------------------------------

    // ---- overlay: labels, the button and the filter row, drawn into the main camera's image --------------------

    /// <summary>
    /// Labels are queued here from Camera.onPostRender and drawn by TextGL into the 3D image, so the game's interface (drawn
    /// afterwards by its own UI camera) covers them instead of the other way round.
    /// </summary>
    private static void BuildLabels(Camera cam)
    {
        if (Plugin.LabelsBy.Any) DrawLabels(cam);
        else _placed.Clear();
        Scene.DrawRadarRingLabels(cam);
        if (Scene.LayerLabel.HasValue)
        {
            Vector3 lp = cam.WorldToScreenPoint(Scene.LayerLabel.Value.pos);
            if (lp.z > 0f) Shadowed(new Rect(lp.x + 4f, TextGL.Height - lp.y - 8f, 160f, 16f), Scene.LayerLabel.Value.text, Style.Sonar);
        }
        // the same note from several weapons on one course (e.g. "dive") is written once, and a note never covers a label
        _placedNotes.Clear();
        foreach (var note in Scene.Notes)
        {
            Vector3 np = cam.WorldToScreenPoint(note.pos);
            if (np.z <= 0f) continue;
            bool dup = false;
            foreach (var placed in _placedNotes)
                if (placed.text == note.text && (placed.at - (Vector2)np).sqrMagnitude < 24f * 24f) { dup = true; break; }
            if (dup) continue;
            var nr = new Rect(np.x + 4f, TextGL.Height - np.y - 8f, TextGL.Measure(Title(note.text)) + 4f, 14f);
            bool covers = false;
            if (Plugin.HideOverlappingLabels.Value)
                foreach (Rect p in _placed)
                    if (p.Overlaps(nr)) { covers = true; break; }
            if (covers) continue;
            _placed.Add(nr);
            _placedNotes.Add((note.text, np));
            Shadowed(new Rect(np.x + 6f, TextGL.Height - np.y - 8f, 200f, 16f), note.text, note.col);
        }
        foreach (var fl in Scene.FanLabels)
        {
            Vector3 fp = cam.WorldToScreenPoint(fl.pos);
            if (fp.z > 0f) Shadowed(new Rect(fp.x + 6f, TextGL.Height - fp.y - 8f, 220f, 16f), fl.text, fl.col);
        }
        foreach (var tl in Scene.TurnLabels)
        {
            Vector3 tp = cam.WorldToScreenPoint(tl.pos);
            if (tp.z > 0f) Shadowed(new Rect(tp.x + 8f, TextGL.Height - tp.y - 8f, 60f, 16f), tl.text, Style.Sonar);
        }
        if ((!Plugin.HybridView.Value || Plugin.HybridGrid.Value) && _haveRingCenter) Scene.DrawRingLabels(cam, _ringCenter, null);
    }

    private static readonly List<(string text, Vector2 at)> _placedNotes = new List<(string, Vector2)>();

    private struct HitRect
    {
        internal Rect R;
        internal Action Act;
        internal bool Drag;   // pressing here and moving drags the panel; a press without moving still runs Act
    }

    // dragging the panel (title bar or main button): offsets live here while the mouse is held, saved to the cfg on release
    private static bool _dragging, _dragMoved;
    private static Vector2 _dragStart;
    private static float _dragOrigX, _dragOrigY, _dragX, _dragY;
    private static Action _dragAct;
    private static float OffX => _dragging ? _dragX : Plugin.ButtonOffsetX.Value;
    private static float OffY => _dragging ? _dragY : Plugin.ButtonOffsetY.Value;

    /// <summary>A panel background colour made see-through by PanelOpacity.</summary>
    private static Color Bg(Color c)
    {
        c.a *= Mathf.Clamp(Plugin.PanelOpacity.Value, 0.15f, 1f);
        return c;
    }

    /// <summary>Text on a see-through panel gets a shadow so it stays readable over the scene.</summary>
    private static bool TextShadow => Plugin.PanelOpacity.Value < 0.9f;

    /// <summary>The clickable rectangles drawn last frame (main-camera pixels, origin top left).</summary>
    private static readonly List<HitRect> _hits = new List<HitRect>();
    private static float _hitW = 1920f, _hitH = 1080f;
    private static Vector2 _mouseCam = new Vector2(-1f, -1f);
    private static bool _mouseOverGameUi, _weSetOverUi;
    private static bool _pressOurs;   // a mouse press that began on the menu or a button: ours until every button is up (to-do 90)
    private static bool _clickArmed, _clickPending;   // to-do 105: a short left click in the open view (see ClickPick)
    private static float _clickAt;
    private static Vector3 _clickPos;
    private static ObjectBase _clickSelBefore;
    private static AccessTools.FieldRef<MouseControlState, bool> _overNoesis, _overContextMenu;
    private static bool _mouseFieldsBound;

    // ---- the main button and the gear (the options menu replaced the old switch panel, user 2026-11-02) --------------------------

    private const float ButtonW = 196f, ButtonH = 24f, GearW = 26f, ArrowW = 16f;

    /// <summary>
    /// The main button (view on / off; drag it to move both) and a gear beside it that opens / closes the options menu
    /// (OptionsMenu). Shift + the toggle key does the same as the gear.
    /// </summary>
    private static void BuildControls()
    {
        _hits.Clear();
        ControlsBottom = 0f;
        if (!Plugin.ShowButton.Value || !SeapowerUI.ViewModels.MainGameViewModel.GetHudVisible()) return;
        _hitW = TextGL.Width;
        _hitH = TextGL.Height;
        float right = _hitW - 8f - OffX, top = 4f + OffY;
        if (right > _hitW - 420f && top < 200f) ControlsBottom = top + ButtonH;   // extension panels in that corner start below it
        // the fold arrow sits at the right end and stays put: folded, it is all that is left (user 2026-11-03)
        bool folded = Plugin.ButtonCollapsed.Value;
        ArrowGL(new Rect(right - ArrowW, top, ArrowW, ButtonH), folded, ToggleFold);
        string note = Time.unscaledTime < _flashUntil ? _flash : Problems.Note;
        if (note != null)
        {
            float nw = TextGL.Measure(note);
            TextGL.Add(right - nw, top + ButtonH + 4f, note, new Color(0.84f, 0.66f, 0.46f, 1f), shadow: true);
        }
        if (folded) return;
        string main = S.Button.F((On ? (Plugin.HybridView.Value ? S.ButtonHybrid : S.ButtonOn) : S.ButtonOff).T, OptionsMenu.KeyName(Plugin.ToggleKey.Value));
        float gx = right - ArrowW - 2f - GearW;
        GearGL(new Rect(gx, top, GearW, ButtonH), OptionsMenu.Open, OptionsMenu.Toggle);
        ButtonGL(new Rect(gx - 2f - ButtonW, top, ButtonW, ButtonH), main, On, Toggle, drag: true);
    }

    /// <summary>A plain gear (user 2026-11-03: "make it simple looking"): a thick ring with six short square teeth, lit while the menu is open.</summary>
    private static void GearGL(Rect r, bool lit, Action act)
    {
        bool hover = !_dragging && !_mouseOverGameUi && r.Contains(_mouseCam);
        CellGL(r, lit, hover);
        Color c = lit || hover ? Color.white : new Color(0.72f, 0.78f, 0.80f, 1f);
        float x = r.center.x, y = r.center.y;
        const int n = 24;
        foreach (float rad in new[] { 3.2f, 3.8f, 4.4f, 5.0f })
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.PI * 2f * i / n, a1 = Mathf.PI * 2f * (i + 1) / n;
                TextGL.Line(x + rad * Mathf.Cos(a0), y + rad * Mathf.Sin(a0), x + rad * Mathf.Cos(a1), y + rad * Mathf.Sin(a1), c);
            }
        for (int i = 0; i < 6; i++)
        {
            float a = Mathf.PI * 2f * i / 6f, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            for (float o = -1.2f; o <= 1.21f; o += 0.6f)   // a tooth: parallel strokes 2.4 px wide
                TextGL.Line(x + 4.6f * ca - o * sa, y + 4.6f * sa + o * ca, x + 7f * ca - o * sa, y + 7f * sa + o * ca, c);
        }
        // "!" when anything is off (to-do 68): orange = a hint (e.g. ExtendedGuidance not running), red = something broken
        if (Problems.Any)
        {
            Color bc = Problems.AnyWarning ? new Color(0.75f, 0.29f, 0.24f, 1f) : new Color(0.84f, 0.66f, 0.46f, 1f);
            float bw = TextGL.Measure("!") + 5f, bh = TextGL.Size + 2f;
            Rect b = new Rect(r.xMax - bw + 3f, r.y - 4f, bw, bh);
            TextGL.Box(b, Bg(bc));
            TextGL.Add(b.x + (b.width - TextGL.Measure("!")) * 0.5f, b.y + (b.height - TextGL.Size) * 0.5f - 1f, "!", Color.black, shadow: false);
        }
        _hits.Add(new HitRect { R = r, Act = act });
    }

    private static void ToggleFold() { Plugin.ButtonCollapsed.Value = !Plugin.ButtonCollapsed.Value; OptionsMenu.MarkDirty(); }

    /// <summary>The fold arrow: points to the edge (fold away) when open, back out when folded; drag it to move the button.</summary>
    private static void ArrowGL(Rect r, bool folded, Action act)
    {
        bool hover = (_dragging && _dragAct == act) || (!_dragging && !_mouseOverGameUi && r.Contains(_mouseCam));
        CellGL(r, false, hover);
        Color c = hover ? Color.white : new Color(0.72f, 0.78f, 0.80f, 1f);
        float x = r.center.x, y = r.center.y, d = folded ? -1f : 1f;   // tip to the right when open, to the left when folded
        for (float o = -0.5f; o <= 0.51f; o += 0.5f)
        {
            TextGL.Line(x - 2.5f * d + o, y - 5f, x + 2.5f * d + o, y, c);
            TextGL.Line(x + 2.5f * d + o, y, x - 2.5f * d + o, y + 5f, c);
        }
        _hits.Add(new HitRect { R = r, Act = act, Drag = true });
    }

    /// <summary>A small cell's dark outline and background (green while lit, lighter under the mouse).</summary>
    private static void CellGL(Rect r, bool lit, bool hover)
    {
        Color bg = lit ? new Color(0.10f, 0.40f, 0.33f, 0.92f) : new Color(0.05f, 0.08f, 0.10f, 0.85f);
        if (hover) bg = new Color(bg.r + 0.08f, bg.g + 0.08f, bg.b + 0.08f, 0.95f);
        TextGL.Box(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), Bg(new Color(0f, 0f, 0f, 0.9f)));
        TextGL.Box(r, Bg(bg));
    }

    private static void ButtonGL(Rect r, string text, bool lit, Action act, bool drag = false)
    {
        bool hover = (_dragging && drag) || (!_dragging && !_mouseOverGameUi && r.Contains(_mouseCam));
        Color bg = lit ? new Color(0.10f, 0.40f, 0.33f, 0.92f) : new Color(0.05f, 0.08f, 0.10f, 0.85f);
        if (hover) bg = new Color(bg.r + 0.08f, bg.g + 0.08f, bg.b + 0.08f, 0.95f);
        TextGL.Box(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), Bg(new Color(0f, 0f, 0f, 0.9f)));
        TextGL.Box(r, Bg(bg));
        float tw = TextGL.Measure(text);
        TextGL.Add(r.x + Mathf.Max(2f, (r.width - tw) * 0.5f), r.y + (r.height - TextGL.Size) * 0.5f - 1f, text,
            lit ? Color.white : new Color(0.75f, 0.8f, 0.82f, 1f), shadow: TextShadow);
        _hits.Add(new HitRect { R = r, Act = act, Drag = drag });
    }

    /// <summary>The game's own idea of the mouse being over its interface (Noesis hit test, context menu, the bottom bar band).</summary>
    private static bool GameUiUnderMouse()
    {
        if (!Singleton<MouseControlState>.InstanceExists()) return false;
        if (!_mouseFieldsBound)
        {
            _mouseFieldsBound = true;
            try
            {
                _overNoesis = AccessTools.FieldRefAccess<MouseControlState, bool>("_isMouseOverNoesis");
                _overContextMenu = AccessTools.FieldRefAccess<MouseControlState, bool>("_isMouseOverContextMenu");
            }
            catch (Exception e) { Plugin.LogOnce("mouse-fields", e); }
        }
        MouseControlState m = Singleton<MouseControlState>.Instance;
        bool over = (_overNoesis != null && _overNoesis(m)) || (_overContextMenu != null && _overContextMenu(m));
        float scale = Screen.height / 1080f;
        if (Input.mousePosition.y / Mathf.Max(scale, 0.01f) < 35f) over = true;   // MouseControlState treats the bottom band as interface
        return over;
    }

    /// <summary>
    /// Hover and click on the drawn controls. While the mouse is over one (and not over the game's interface) the game is told the
    /// mouse is over a window, so the click does not also go to the 3D world (selecting, waypoints).
    /// </summary>
    private static void UpdateMouse()
    {
        bool overUi = GameUiUnderMouse();
        Vector3 m = Input.mousePosition;
        _mouseCam = new Vector2(m.x * _hitW / Mathf.Max(1, Screen.width), _hitH - m.y * _hitH / Mathf.Max(1, Screen.height));
        _mouseOverGameUi = overUi;
        if (_dragging)
        {
            SetOverUi(true);   // the held mouse stays ours, even over the 3D world
            Vector2 d = _mouseCam - _dragStart;
            if (!_dragMoved && d.sqrMagnitude > 16f) _dragMoved = true;   // 4 px before a press becomes a drag
            if (_dragMoved)
            {
                _dragX = Mathf.Clamp(_dragOrigX - d.x, -4f, Mathf.Max(0f, _hitW - 300f));
                _dragY = Mathf.Clamp(_dragOrigY + d.y, -4f, Mathf.Max(0f, _hitH - 80f));
            }
            if (!Input.GetMouseButton(0))
            {
                _dragging = false;
                if (_dragMoved)
                {
                    Plugin.ButtonOffsetX.Value = Mathf.Round(_dragX);
                    Plugin.ButtonOffsetY.Value = Mathf.Round(_dragY);
                    OptionsMenu.MarkDirty();
                }
                else _dragAct?.Invoke();
            }
            return;
        }
        bool pressed = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
        if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2)) _pressOurs = false;
        // over the options menu: the mouse is ours, the menu (IMGUI) handles it
        if (OptionsMenu.ContainsMouse())
        {
            if (pressed) _pressOurs = true;
            _clickArmed = false;
            SetOverUi(true);
            return;
        }
        // a press that began on the menu (a slider or the window dragged off its edge) stays ours until it is let go
        if (_pressOurs) { SetOverUi(true); return; }
        int hit = -1;
        if (!overUi)
            for (int i = 0; i < _hits.Count; i++)
                if (_hits[i].R.Contains(_mouseCam)) { hit = i; break; }
        SetOverUi(hit >= 0);
        if (hit >= 0 && pressed) _pressOurs = true;   // the release must not land on the world if the button moves away
        // to-do 105: a short left click on the open view, for ClickPick (LateUpdate, after the game's own pick)
        if (hit < 0 && !overUi && On)
        {
            if (Input.GetMouseButtonDown(0))
            {
                _clickArmed = true;
                _clickAt = Time.realtimeSinceStartup;
                _clickPos = m;
                _clickSelBefore = Singleton<RenderPosition>.InstanceExists() ? Singleton<RenderPosition>.Instance.getSelectedObject() : null;
            }
            else if (_clickArmed && Input.GetMouseButtonUp(0))
            {
                _clickArmed = false;
                if (Time.realtimeSinceStartup - _clickAt < 0.2f && (m - _clickPos).sqrMagnitude < 36f) _clickPending = true;
            }
        }
        else if (!Input.GetMouseButton(0)) _clickArmed = false;
        if (hit >= 0 && Input.GetMouseButtonDown(0))
        {
            if (_hits[hit].Drag)
            {
                _dragging = true;
                _dragMoved = false;
                _dragStart = _mouseCam;
                _dragOrigX = _dragX = Plugin.ButtonOffsetX.Value;
                _dragOrigY = _dragY = Plugin.ButtonOffsetY.Value;
                _dragAct = _hits[hit].Act;
            }
            else _hits[hit].Act?.Invoke();
        }
    }

    /// <summary>
    /// The mouse belongs to Sensor View right now (over the menu or a button, or a press that began there). Asked by
    /// <see cref="MouseStatePatch"/> straight after the game worked out its own mouse state, so it holds on the very frame of the
    /// click, with the game's interface hidden too, and whichever of the two Updates ran first (to-do 90).
    /// </summary>
    internal static bool MouseOurs()
    {
        if (!_inMissionBefore || !Plugin.Active) return false;
        if (_dragging || _pressOurs || OptionsMenu.ContainsMouse()) return true;
        if (_mouseOverGameUi) return false;
        Vector3 m = Input.mousePosition;
        var mc = new Vector2(m.x * _hitW / Mathf.Max(1, Screen.width), _hitH - m.y * _hitH / Mathf.Max(1, Screen.height));
        for (int i = 0; i < _hits.Count; i++)
            if (_hits[i].R.Contains(mc)) return true;
        return false;
    }

    /// <summary>
    /// To-do 105 (a target under a beam could not be clicked): the game picks a unit by a ray against its collider, which is tiny for
    /// a far aircraft or missile while the view draws a symbol many times that size. So when a short left click selected nothing new
    /// in the game, the nearest drawn symbol within 18 px of the click is selected instead. Only contacts drawn at their true
    /// position (show-everything mode, own units, precise tracks), so a click never reveals more than the view shows.
    /// </summary>
    private static void ClickPick()
    {
        Camera cam = _camera != null ? _camera : CameraManager.Main;
        if (cam == null || !Singleton<RenderPosition>.InstanceExists()) return;
        if (Singleton<CameraManager>.InstanceExists() && Singleton<CameraManager>.Instance.IsOpticalViewActive) return;
        RenderPosition rp = Singleton<RenderPosition>.Instance;
        ObjectBase now = rp.getSelectedObject();
        if (!ReferenceEquals(now, _clickSelBefore)) return;   // the game's own pick took the click
        Vector3 click = SeapowerUI.Pip3DView.RemapMouse(_clickPos);
        float best = 18f * Screen.height / 1080f;
        best *= best;
        ObjectBase pick = null;
        for (int i = 0; i < _contacts.Count; i++)
        {
            Contact c = _contacts[i];
            if (c.Obj == null || c.Dead || c.IsCountermeasure || c.IsBuoy || c.IsMine || c.IsSurvivor) continue;
            if (!(Plugin.AllUnits || c.Own || c.Place == 0)) continue;
            Vector3 sp = cam.WorldToScreenPoint(c.Pos);
            if (sp.z <= 0f) continue;
            float d = (sp.x - click.x) * (sp.x - click.x) + (sp.y - click.y) * (sp.y - click.y);
            if (d < best) { best = d; pick = c.Obj; }
        }
        if (pick == null || ReferenceEquals(pick, now)) return;
        rp.switchToObject(pick, performSmoothMove: false);
    }

    private static void SetOverUi(bool over)
    {
        if (over == _weSetOverUi) return;
        _weSetOverUi = over;
        try
        {
            if (Singleton<MouseControlState>.InstanceExists()) Singleton<MouseControlState>.Instance.setMouseIsOverUIWindow(over);
        }
        catch (Exception e) { Plugin.LogOnce("mouse-over-ui", e); }
    }

    private struct LabelCandidate
    {
        internal float X, Y, W, H, Priority;
        internal int Start, Count;   // lines in _labelLines
        internal Color Col;
        internal float IconAngle;    // screen angle of the relative-motion pointer (radians, y up); NaN = no pointer
        internal float Step;         // pixels from row to row (the layout's LineSpacing)
    }

    private static readonly List<LabelCandidate> _candidates = new List<LabelCandidate>();
    private static readonly List<Rect> _placed = new List<Rect>();
    private static readonly List<(string text, Color col)> _labelLines = new List<(string, Color)>();
    private const float LineStep = 13f;
    private static readonly LabelLines _scratch = new LabelLines();

    private static void Candidate(float x, float y, float priority, Color col, int start, Layout layout, float iconAngle = float.NaN)
    {
        float step = layout != null ? layout.LineSpacing : LineStep;
        if (layout != null) { x += layout.OffsetX; y += layout.OffsetY; }
        int count = _labelLines.Count - start;
        if (count <= 0) return;
        float w = 0f, row = 0f;
        int rows = 0;
        for (int i = start; i < _labelLines.Count; i++)
        {
            string text = _labelLines[i].text;
            bool inline = text.Length > 0 && text[0] == Inline;
            string bare = inline ? text.Substring(1) : text;
            float tw = bare.Length > 0 && bare[0] == Icon ? IconWidth : TextGL.Measure(Title(bare));
            if (inline && rows > 0) row += tw;
            else { row = tw; rows++; }
            w = Mathf.Max(w, row);
        }
        _candidates.Add(new LabelCandidate
        {
            X = x, Y = y, W = w, H = 14f + (rows - 1) * step, Priority = priority, Start = start, Count = count, Col = col,
            IconAngle = iconAngle, Step = step,
        });
    }

    /// <summary>
    /// Contact labels and weapon-end markers, decluttered: labels are placed most important first and a label that would overlap one
    /// already placed is left out (its symbol stays). Order: the spectated unit, own units and weapons heading for the spectated unit,
    /// end markers, then everything else nearest first. Each label is a stack of lines, one stat per line, each with its own colour.
    /// </summary>
    private static void DrawLabels(Camera cam)
    {
        _candidates.Clear();
        _labelLines.Clear();
        ObjectBase spec = Spectated;
        for (int i = 0; i < Markers.Count; i++)
        {
            Marker m = Markers[i];
            Vector3 mp = cam.WorldToScreenPoint(m.Pos);
            if (mp.z <= 0f) continue;
            float fade = Mathf.Clamp01((m.Until - Time.unscaledTime) / Mathf.Max(1f, m.Life));
            Color mc = m.Color;
            mc.a = Mathf.Max(0.2f, fade);
            int st = _labelLines.Count;
            Layout ml = Layouts.For("marker", null);
            LF.Begin(null, true);
            if (m.Count > 1) LF.Set("count", m.Count.ToString(CultureInfo.InvariantCulture));
            LF.Set("name", m.Name);
            LF.Set("reason", m.Why);
            _scratch.Clear();
            ml?.Render(LF, _scratch);
            if (_scratch.Count > 0) Extensions.Label(null, true, true, false, _scratch, 0, marker: true);
            _labelLines.AddRange(_scratch);
            Candidate(mp.x + Scene.SymbolPixelsAt(cam, mp.z) + 4f, TextGL.Height - mp.y - 8f, 2000f + mp.z, mc, st, ml);
        }
        foreach (var tl in Scene.TowLabels)
        {
            // (only drawn tows add labels: each kind is checked where it is drawn, Scene.DrawTow / FixedMad)
            Vector3 tp = cam.WorldToScreenPoint(tl.pos);
            if (tp.z <= 0f) continue;
            int st = _labelLines.Count;
            Layout tw = Layouts.For("towed", null);
            LF.Begin(null, true);
            LF.Set("name", tl.text);
            LF.Set("activesonar", tl.text2, Style.Alert);
            _scratch.Clear();
            tw?.Render(LF, _scratch);
            _labelLines.AddRange(_scratch);
            Candidate(tp.x + Scene.SymbolPixelsAt(cam, tp.z) * 0.6f + 4f, TextGL.Height - tp.y - 8f, 1500f + tp.z, tl.col, st, tw);
        }
        bool labels = Features.Ours(Feature.Labels);
        for (int i = 0; i < _contacts.Count && labels; i++)
        {
            Contact c = _contacts[i];
            if (string.IsNullOrEmpty(c.Line1) || c.LineCount <= 0) continue;
            if (!Plugin.LabelsBy.On(Cats.Of(c.Obj))) continue;   // the type's own Labels switch (options menu)
            Vector3 sp = cam.WorldToScreenPoint(c.Pos);
            if (sp.z <= 0f) continue;
            Color col = c.Color;
            if (!c.Live || c.Place == 2) col.a = 0.55f;
            col.a *= 1f - c.Dim;
            float priority = 3000f + sp.z;
            if (c.Obj != null && c.Obj == spec) priority = 0f;
            else if (c.Selected) priority = 1f;
            else if (c.Own || (c.Obj is WeaponBase w && spec != null && w.CurrentIntendedTargetObject == spec)) priority = 1000f + sp.z;
            int st = _labelLines.Count;
            for (int k = 0; k < c.LineCount; k++) _labelLines.Add(Lines[c.LineStart + k]);
            // (the heading needle is drawn with the symbol, Scene.Symbol)
            Candidate(sp.x + Scene.SymbolPixelsAt(cam, sp.z) + 4f, TextGL.Height - sp.y - 8f, priority, col, st, c.Layout);
        }
        _candidates.Sort((a, b) => a.Priority.CompareTo(b.Priority));
        _placed.Clear();
        foreach (LabelCandidate l in _candidates)
        {
            var r = new Rect(l.X - 2f, l.Y, l.W + 4f, l.H);
            bool overlaps = false;
            if (Plugin.HideOverlappingLabels.Value)
                foreach (Rect p in _placed)
                    if (p.Overlaps(r)) { overlaps = true; break; }
            if (overlaps) continue;
            _placed.Add(r);
            int row = -1;
            float x = l.X;
            for (int k = 0; k < l.Count; k++)
            {
                var line = _labelLines[l.Start + k];
                Color lc = line.col.a > 0f ? new Color(line.col.r, line.col.g, line.col.b, line.col.a * l.Col.a) : l.Col;
                string text = line.text;
                bool inline = text.Length > 0 && text[0] == Inline && row >= 0;
                if (text.Length > 0 && text[0] == Inline) text = text.Substring(1);
                if (!inline) { row++; x = l.X; }
                if (text.Length > 0 && text[0] == Icon)
                {
                    TextGL.Pointer(x + 5f, l.Y + row * l.Step + 7f, 4.5f, l.IconAngle, lc);
                    x += IconWidth;
                    continue;
                }
                Shadowed(new Rect(x, l.Y + row * l.Step, l.W, 16f), text, lc);
                x += TextGL.Measure(Title(text));
            }
        }
    }

    /// <summary>Queues a label with a drop shadow; r is in main-camera pixels with the origin top left.</summary>
    internal static void Shadowed(Rect r, string text, Color col)
    {
        TextGL.Add(r.x, r.y, Title(text), col);
    }

    private static readonly Dictionary<string, string> _titles = new Dictionary<string, string>();
    private static int _titlesVersion = -1;
    private static readonly HashSet<string> _keepLower = new HashSet<string>
    {
        "kts", "kt", "ft", "nm", "km", "m", "s", "h", "x", "deg", "db", "in", "on", "of", "to", "at", "by", "from", "and", "or", "the", "a", "an", "per",
    };

    /// <summary>
    /// Label text with each word capitalised ("snake search" -> "Snake Search"); units and small words stay lower case (except as
    /// the first word), words that already have capitals and numbers are left as they are.
    /// </summary>
    internal static string Title(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (_titlesVersion != Tx.Version) { _titles.Clear(); _titlesVersion = Tx.Version; }
        if (_titles.TryGetValue(text, out string done)) return done;
        // the text table's [Replace] pairs (game names, words), then each word capitalised unless [Options] TitleCase = false
        string source = text;
        text = Tx.Replace(text);
        if (!Tx.TitleCase)
        {
            if (_titles.Count > 4000) _titles.Clear();
            _titles[source] = text;
            return text;
        }
        var sb = new System.Text.StringBuilder(text.Length);
        int i = 0;
        bool firstWord = true;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i])) { sb.Append(text[i++]); continue; }
            int j = i;
            while (j < text.Length && !char.IsWhiteSpace(text[j])) j++;
            string word = text.Substring(i, j - i);
            int letter = 0;
            while (letter < word.Length && !char.IsLetterOrDigit(word[letter])) letter++;
            bool plain = letter < word.Length && char.IsLower(word[letter]);
            for (int k = letter; k < word.Length && plain; k++) if (char.IsUpper(word[k])) plain = false;
            string core = word.Substring(letter).TrimEnd(')', ',', ':', '.');
            if (plain && (firstWord || !_keepLower.Contains(core.ToLowerInvariant())))
                word = word.Substring(0, letter) + char.ToUpperInvariant(word[letter]) + word.Substring(letter + 1);
            sb.Append(word);
            firstWord = false;
            i = j;
        }
        string result = sb.ToString();
        if (_titles.Count > 4000) _titles.Clear();
        _titles[source] = result;
        return result;
    }
}

/// <summary>Every colour the sensor view uses, read from SensorViewColors.cfg (hex RRGGBB or RRGGBBAA) and re-read at each mission start.</summary>
internal static class Style
{
    internal static Color Background, Grid, Ring;
    internal static Color Own, Friendly, Hostile, Neutral, Unknown;
    internal static Color TowedArray, Vds, TowedCable, TowedDecoy, RadioCommand;
    internal static Color Radar, Sonar, Seeker, Receive, Datalink, Lost, Countermeasure, Spoofed, Explosion, Dud, Wake, Shell, GuidedShell, Ciws, Destroyed, Swarm, Buoy, Laser, Splash, Mine, Jamming, Survivors, Mad, Fire, Alert, Surfaced, Warning, Terrain, TerrainGrid;

    private static ConfigFile _file;
    private static readonly List<(ConfigEntry<string> entry, string name, string fallback, int slot)> _entries =
        new List<(ConfigEntry<string>, string, string, int)>();
    private static readonly HashSet<string> _warned = new HashSet<string>();

    internal static void Init()
    {
        _file = new ConfigFile(Plugin.SettingsFile(Entry.Guid + ".colors.cfg", "SensorViewColors.cfg"), true);
        Bind("Scene", "Background", "040A0C", "Background behind everything.", 0);
        Bind("Scene", "Grid", "1A7361", "Sea grid lines.", 1);
        Bind("Scene", "RangeRings", "2EB38C", "Range rings, bearing ticks and their labels.", 2);
        Bind("Contacts", "Own", "59CCFF", "Your own side's units (the force you command).", 3);
        Bind("Contacts", "Friendly", "73FF99", "Other friendly units.", 4);
        Bind("Contacts", "Hostile", "FF4738", "Hostile units.", 5);
        Bind("Contacts", "Neutral", "D9D9D9", "Neutral units.", 6);
        Bind("Contacts", "Unknown", "FFD933", "Units whose side is not known.", 7);
        Bind("Sensors", "Radar", "59FF8C", "Everything radar: fire-control and illuminator cones, radar seeker cones, radar range rings.", 8);
        Bind("Sensors", "Sonar", "4DA6FF", "Active sonar rings and sonar seeker cones.", 9);
        Bind("Sensors", "InfraredSeeker", "FFBF33", "Infra-red, TV and laser seeker cones.", 10);
        Bind("Sensors", "SemiActiveReceiveLink", "FFE14D", "Receive cones of illuminated seekers (semi-active radar / laser): from the target into the seeker head (yellow).", 11);
        Bind("Sensors", "Datalink", "BFE6FF", "Dashed datalink link and solid wire from the missile tail.", 12);
        Bind("Sensors", "RadioCommand", "59FF8C", "Dashed radio-command link from the guiding unit to its missile (SS-N-14, SA-N-1/3/4, SA-2, Walleye II ...).", 41);
        Bind("Sensors", "LostLink", "999999", "(not drawn any more: a lost link is simply not shown).", 13);
        Bind("Contacts", "Countermeasure", "FFF000", "Chaff, decoys and noisemakers: circle and label.", 14);
        Bind("Sensors", "Spoofed", "FF8C1A", "End marker of a weapon that was decoyed.", 15);
        Bind("Sensors", "Explosion", "FF2A1F", "The expanding blast sphere.", 16);
        Bind("Sensors", "DudExplosion", "8C8C8C", "The small sphere of a warhead that malfunctioned.", 17);
        Bind("Sensors", "Laser", "FF3B5C", "Laser designator beams and their spot.", 24);
        Bind("Sensors", "ShellSplash", "D6F2FF", "Rounds and weapons that hit the sea instead of something: a splash ring and a water column.", 25);
        Bind("Contacts", "Survivors", "A6A6A6", "Life rafts: downed aircrew and ships' survivors (symbol, model glow, label).", 28);
        Bind("Sensors", "Jamming", "FF66FF", "Offensive jamming wedge on the sea, and the zigzag of defensive jamming to a weapon.", 27);
        Bind("Contacts", "SeaMine", "FFB0B0", "Sea mines (symbol and label).", 26);
        Bind("Contacts", "Sonobuoy", "7FE0D0", "Other sides' sonobuoys (your own use the Own colour).", 23);
        Bind("Contacts", "Destroyed", "9A9A9A", "Destroyed / sinking units: model glow, symbol and label.", 21);
        Bind("Sensors", "SwarmLink", "C58CFF", "Dashed links between the leader of a missile group (SS-N-12, SS-N-19 ...) and its members.", 22);
        Bind("Contacts", "WakeBubble", "8FD0FF", "Wake bands behind ships (border lines, faint fill, ticks at the bubbles).", 18);
        Bind("Sensors", "GunShell", "FFD84D", "Gun shells: streak and hot head.", 19);
        Bind("Sensors", "GuidedShell", "FF3030", "Guided gun shells (laser-guided, and radio-command with the Guided Shells mod): streak, head and aim cross.", 36);
        Bind("Contacts", "Fire", "FF5A1F", "Fires on board: the rising boxes over each burning compartment (they start yellow-white and turn red as they rise).", 30);
        Bind("Sensors", "MadBird", "FF9F1A", "Towed magnetic anomaly detector (MAD bird) cable and its end.", 29);
        Bind("Sensors", "CiwsRound", "FF8C33", "CIWS rounds: streaks and the faint line along the stream.", 20);
        Bind("Contacts", "Alert", "FF9A1F", "Orange label lines: Emission, Active Sonar, Cavitating (and the cavitation bubble rings, the VDS Active Sonar line).", 31);
        Bind("Contacts", "Surfaced", "FF3B30", "Red depth line of a submarine on the surface: \"Depth: 0ft SURFACED\".", 32);
        Bind("Scene", "Terrain", "555555", "(not used any more: the terrain is tinted by height).", 34);
        Bind("Scene", "TerrainGrid", "1A1A1AB3", "The grid on the land (RRGGBBAA; the last pair is opacity).", 35);
        Bind("Sensors", "TowedArray", "4DA6FF", "Towed sonar arrays: the end mark and label (it was the Sonar colour).", 37);
        Bind("Sensors", "Vds", "4DA6FF", "Variable depth sonar bodies: the end mark and label (its Active Sonar line stays Alert orange).", 38);
        Bind("Sensors", "TowedDecoy", "FFF000", "Towed torpedo decoys (Nixie-type): the end mark, pulse and label (it was the Countermeasure colour).", 40);
        Bind("Sensors", "TowedCable", "4DA6FF", "Tow cables of arrays, VDS, dipping sonars and towed decoys (the MAD bird's cable stays MadBird).", 39);
        Bind("Contacts", "Warning", "FF3B30", "Red label text: a torpedo's WIRE OUT.", 33);
        Load();
    }

    private static void Bind(string section, string key, string fallback, string description, int slot)
    {
        var entry = _file.Bind(section, key, fallback, description + " Hex RRGGBB or RRGGBBAA.");
        _entries.Add((entry, section + "." + key, fallback, slot));
    }

    /// <summary>Every colour entry with its section (Scene / Contacts / Sensors), for the options menu.</summary>
    internal static IEnumerable<(ConfigEntry<string> entry, string section)> Entries
    {
        get { foreach (var e in _entries) yield return (e.entry, e.entry.Definition.Section); }
    }

    /// <summary>The colour entry with this key ("Radar", "WakeBubble" ...), for a menu row's colour box; null if none.</summary>
    internal static ConfigEntry<string> EntryNamed(string key)
    {
        foreach (var e in _entries) if (e.entry.Definition.Key == key) return e.entry;
        return null;
    }

    /// <summary>Re-read the colour fields from the entries (after the menu changed one).</summary>
    internal static void Apply() => Load();

    internal static void Save() => _file?.Save();

    internal static void SetSaveOnSet(bool on)
    {
        if (_file != null) _file.SaveOnConfigSet = on;
    }

    internal static void Reload()
    {
        if (_file == null) return;
        try { _file.Reload(); } catch (Exception e) { Plugin.Log.LogWarning("Could not re-read SensorViewColors.cfg: " + e.Message); }
        Load();
    }

    private static void Load()
    {
        foreach (var item in _entries)
        {
            Color c = Parse(item.entry.Value, item.fallback, item.name);
            switch (item.slot)
            {
                case 0: Background = c; break;
                case 1: Grid = c; break;
                case 2: Ring = c; break;
                case 3: Own = c; break;
                case 4: Friendly = c; break;
                case 5: Hostile = c; break;
                case 6: Neutral = c; break;
                case 7: Unknown = c; break;
                case 8: Radar = c; break;
                case 9: Sonar = c; break;
                case 10: Seeker = c; break;
                case 11: Receive = c; break;
                case 12: Datalink = c; break;
                case 13: Lost = c; break;
                case 14: Countermeasure = c; break;
                case 15: Spoofed = c; break;
                case 16: Explosion = c; break;
                case 17: Dud = c; break;
                case 18: Wake = c; break;
                case 19: Shell = c; break;
                case 20: Ciws = c; break;
                case 21: Destroyed = c; break;
                case 22: Swarm = c; break;
                case 23: Buoy = c; break;
                case 24: Laser = c; break;
                case 25: Splash = c; break;
                case 26: Mine = c; break;
                case 27: Jamming = c; break;
                case 28: Survivors = c; break;
                case 29: Mad = c; break;
                case 30: Fire = c; break;
                case 31: Alert = c; break;
                case 32: Surfaced = c; break;
                case 33: Warning = c; break;
                case 34: Terrain = c; break;
                case 35: TerrainGrid = c; break;
                case 36: GuidedShell = c; break;
                case 37: TowedArray = c; break;
                case 38: Vds = c; break;
                case 39: TowedCable = c; break;
                case 40: TowedDecoy = c; break;
                case 41: RadioCommand = c; break;
            }
        }
        Background.a = 1f;
    }

    private static Color Parse(string text, string fallback, string name)
    {
        string t = (text ?? "").Trim().TrimStart('#');
        if (ColorUtility.TryParseHtmlString("#" + t, out Color c)) return c;
        if (_warned.Add(name)) Plugin.Log.LogWarning($"SensorViewColors.cfg: '{text}' for {name} is not a hex colour, using {fallback}");
        ColorUtility.TryParseHtmlString("#" + fallback, out c);
        return c;
    }
}

/// <summary>
/// To-do 90 (a click on the Sensor View menu or buttons also moved the game's camera / selected in the world). The game decides once
/// a frame whether the mouse is on its interface (MouseControlState.OnUpdate); Sensor View's own flag (setMouseIsOverUIWindow) only
/// counts there while the game's HUD is shown and is a frame late when the game's Update runs first. So right after the game's
/// decision: if the mouse is Sensor View's, the state is "interface" and the camera takes no mouse. OnUpdate has no try / foreach
/// (the HarmonyX leave bug does not apply).
/// </summary>
[HarmonyPatch(typeof(MouseControlState), nameof(MouseControlState.OnUpdate))]
internal static class MouseStatePatch
{
    private static AccessTools.FieldRef<MouseControlState, MouseControlState.State> _state;
    private static bool _bound;

    private static void Postfix(MouseControlState __instance)
    {
        try
        {
            if (!Runner.MouseOurs()) return;
            if (!_bound)
            {
                _bound = true;
                _state = AccessTools.FieldRefAccess<MouseControlState, MouseControlState.State>("_currentState");
            }
            if (_state != null) _state(__instance) = MouseControlState.State.UI;
            if (Singleton<CameraManager>.InstanceExists()) Singleton<CameraManager>.Instance.setMouseInteractionFlag(isMouseInteractionPossible: false);
        }
        catch (Exception e) { Plugin.LogOnce("mouse-state", e); }
    }
}
