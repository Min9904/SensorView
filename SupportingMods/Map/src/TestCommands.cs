using System;
using System.Globalization;
using System.IO;
using BepInEx;
using Noesis;
using UnityEngine;

namespace SensorViewMap;

/// <summary>Commands from a file, for unattended checks (one per line, the file is deleted when read): BepInEx/config/local.sensorview.map.commands.txt.
/// Looked for only when the folder also holds local.sensorview.map.test.</summary>
internal static class TestCommands
{
    private static readonly string _file = System.IO.Path.Combine(Paths.ConfigPath, "local.sensorview.map.commands.txt"), _flag = System.IO.Path.Combine(Paths.ConfigPath, "local.sensorview.map.test");
    private static bool? _on;

    internal static void Poll()
    {
        if (_on == null) _on = File.Exists(_flag);
        if (_on == true && Time.frameCount % 4 == 0) Flown.Watch();
        if (_on == true) Flown.WatchAll();
        if (_on != true || Time.frameCount % 15 != 0 || !File.Exists(_file)) return;
        string[] lines = File.ReadAllLines(_file);
        File.Delete(_file);
        foreach (string l in lines)
        {
            string[] w = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length == 0) continue;
            float F(int i) => float.Parse(w[i], CultureInfo.InvariantCulture);
            string r = "ok";
            try
            {
                switch (w[0])
                {
                    // which map the commands after it are for: 0 = the game's own, 1 ... = our windows
                    case "map": _on1 = (int)F(1); r = It?.Pic.View.Active.ToString() ?? "none"; break;
                    case "open": Windows.Open(); break;
                    case "close": Windows.Toggle(); break;
                    case "x": SeapowerUI.WindowHostCommands.CloseWindowCommand.Execute(It.Map, SeapowerUI.MainGameView.Instance); break;
                    case "swap": Rows.Replace.Value = w[1] == "on"; break;
                    case "set": r = Set(w[1], l.Substring(l.IndexOf(w[1], StringComparison.Ordinal) + w[1].Length).Trim()); break;
                    case "menus": r = WindowMenu.Tell(); break;
                    case "menu": r = WindowMenu.Open((int)F(1), w.Length > 2 ? w[2] : null); break;
                    case "shut": WindowMenu.Shut(); break;
                    case "turn": It.TurnTo(F(1), F(2)); break;
                    case "lift": It.LiftTo(F(1) * Orders.Foot); break;
                    case "warn": { foreach (string b in w[1].Split(',')) { Game.Selected._rwrBearings.Add(float.Parse(b, CultureInfo.InvariantCulture)); if (w.Length > 2) Game.Selected._jamBearings.Add(F(2)); } break; }
                    case "lean": It.Lean(w[1] == "on"); break;
                    case "follow": It.Follow = w[1] == "on"; break;
                    case "zoom": It.ZoomTo(F(1)); break;
                    case "centre": It.CentreOn(Game.Selected); break;
                    case "full": It.Map.ToggleFullScreen(); break;
                    case "size": { var f = Skin.Above<SeapowerUI.Window>(It.Control); f.Width = F(1); f.Height = F(2); if (w.Length > 4) { f.X = F(3); f.Y = F(4); } break; }
                    case "tac": r = It.TestMouse(F(1), F(2), (MouseButton)Enum.Parse(typeof(MouseButton), w[3]), w.Length > 4 ? F(4) : -1f, w.Length > 5 ? F(5) : -1f); break;
                    case "tacon": r = It.TestOn(w[1], (MouseButton)Enum.Parse(typeof(MouseButton), w[2])); break;
                    case "press": r = Press(F(1), F(2), w.Length > 3 ? F(3) : -1f, w.Length > 4 ? F(4) : -1f); break;
                    case "hover": r = It.TestHover(F(1), F(2)); break;
                    case "hoveron": r = It.TestHover(w[1]); break;
                    case "wheel": r = It.TestWheel(F(1), F(2), (int)F(3)); break;
                    case "compare": r = It?.Compare() ?? "none"; break;
                    case "attack": r = Attack(w.Length > 1 ? l.Substring(7) : ""); break;
                    case "gamecode": r = GameCode.Tell(); break;
                    case "keep": r = Flown.Keep(It.Pic); break;
                    case "flown": r = Flown.Tell(); break;
                    case "everyshot": Flown.Everyone = w[1] == "on"; break;
                    case "aim": { r = Orders.Tell(It.Pic); r = $"{Orders.TimeOne(It.Pic):0.0} ms a time, " + r; break; }
                    case "course":
                        r = "";
                        foreach (Orders.Point p in Orders.Course(Game.Selected)) r += $" [{p.At.y / Orders.Foot:0} ft '{p.Text?.Replace("\n", " / ")}']";
                        r += " handles " + It.Handles();
                        break;
                    case "depth": ((SeaPower.Submarine)Game.Selected).setPresetDepth((int)F(1)); break;
                    case "height": Game.Selected.DesiredAltitude.Value = F(1) * Orders.Foot; break;
                    case "select":
                        r = "nobody";
                        foreach (var o in SeaPower.Singleton<SeaPower.ObjectsManager>.Instance._listOfAllObjects)
                            if (o != null && o._taskforce == SeaPower.Globals._playerTaskforce && (o.ClassNameShort + " " + o.DisplayNameShort).IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0 && Chart.Of(o) is SeapowerUI.MapUnitViewModel m) { m.Selected = true; r = o.ClassNameShort; break; }
                        break;
                    case "steady": r = Steady(); break;
                    case "mods": SeaPower.Singleton<SeapowerUI.ViewModels.MenuSystemViewModel>.Instance.CurrentWindow = new SeapowerUI.ModMenuView(); break;
                    case "modset": r = ModSettings.SettingsPage.TestOpen(); break;
                    case "cover": r = Cover.Tell(w[1] + ".txt") + "; " + Land.Dump(It.Pic.Centre, F(2) * Game.UnitsPerNm, w[1]); break;
                    case "key": Skin.TestKey = w.Length > 1 ? w[1] : null; break;
                    case "shot": ScreenCapture.CaptureScreenshot(w[1], w.Length > 2 ? (int)F(2) : 1); break;   // (2 = twice the size)
                    case "list":
                        r = "";
                        for (int i = 0; i < It.Pic.View.Count; i++)
                        {
                            SeaPower.ObjectBase o = It.Pic.View.ObjectAt(i);
                            var v = SeaPower.Globals._playerTaskforce.PlottingTable.VehicleForObject(o);
                            var e = v?.ErrorEllipse;
                            r += $"\n  {o.ClassNameShort} {o._type} own {o._taskforce == SeaPower.Globals._playerTaskforce} name '{Chart.NameOf(o, true)}' head '{Chart.Head(o)}' foot '{Chart.Foot(It.Pic, o)}' alt {(v?.Altitude.HasValue == true ? (v.Altitude.Value.Value.Estimate * 220.47f).ToString("0") + " ft" : "-")} identified {v?.Identified.Value} ellipse {(e != null ? (e.SemiMajorAxis * 60f).ToString("0.0") + " x " + (e.SemiMinorAxis * 60f).ToString("0.0") + " nm" : "-")} fan {v?.BearingFan != null}";
                        }
                        break;
                    case "ruler": Game.Map.EnterRulerMode.Execute(null); r = Game.State?.GetType().Name; break;
                    case "loading": r = Loading(); break;
                    case "route": { var way = Orders.Route(Game.Selected, Game.Selected.transform.position, Orders.Course(Game.Selected)); r = way.Count + " points"; for (int i = 0; i < way.Count; i += Mathf.Max(1, way.Count / 8)) r += $" {way[i].y / Orders.Foot:0}"; break; }
                    case "sv": r = HarmonyLib.AccessTools.Method(HarmonyLib.AccessTools.TypeByName("SensorView.QA"), "RunCommand").Invoke(null, new object[] { l.Substring(3) })?.ToString(); break;
                    case "land": r = It.Pic.LandNote + "; " + Land.Check(It.Pic.Centre, F(1) * Game.UnitsPerNm); break;
                    case "speed": SeaPower.GameTime.TimeCompression = F(1); break;
                    case "lose": { var h = (SeapowerUI.WindowHost)SeapowerUI.MainGameView.Instance.FindName("WindowHost"); var shown = Skin.Find<Noesis.ItemsControl>(SeapowerUI.MainGameView.Instance.OverlayCanvasNew); Skin.Find<SeapowerUI.Window>((Noesis.DependencyObject)shown.ItemContainerGenerator.ContainerFromIndex(h.Windows.Count - 1)).X = 9000f; break; }
                    case "unseen": r = Unseen.Tell(); break;
                    case "windows": r = Windows.Tell(); break;
                    case "status": SeaPower.Globals._mainGameViewModel.ShowUnitStatus((SeapowerUI.ViewModels.UnitStatusTab)Enum.Parse(typeof(SeapowerUI.ViewModels.UnitStatusTab), w[1])); r = "asked"; break;
                    case "state": r = $"windows {Windows.Any} frame {Time.smoothDeltaTime * 1000f:0.0} ms, state {Game.State?.GetType().Name}, selected {Game.Selected?.DisplayNameShort}"; break;
                    default: r = "?"; break;
                }
            }
            catch (Exception e) { r = e.ToString(); }
            Mod.Log.LogInfo($"test '{l}': {r}");
        }
    }

    private static int _on1;
    private static Skin It => _on1 == 0 ? Windows.Main : Skin.All.FindAll(x => Windows.Has(x.Map)) is var own && own.Count >= _on1 ? own[_on1 - 1] : null;

    /// <summary>One of the map's settings by the beginning of its label, as the menus change it.</summary>
    private static string Set(string label, string value)
    {
        foreach (Rows.Section s in Rows.All)
            foreach (Rows.Row r in s.Rows)
            {
                if (r.Get == null || !r.Label.Replace(" ", "").StartsWith(label, StringComparison.OrdinalIgnoreCase)) continue;
                object now = r.Get();
                r.Set(now is bool ? value == "on" : now is int ? Array.FindIndex(r.Names, n => n.Replace(" ", "").Equals(value, StringComparison.OrdinalIgnoreCase)) : (object)float.Parse(value, CultureInfo.InvariantCulture));
                return $"{s.Title} / {r.Label}: {now} -> {r.Get()}";
            }
        return "no such row";
    }

    /// <summary>A click with the left button at a place of the screen (0..1 from the top left), or a drag from there.</summary>
    private static string Press(float x, float y, float toX, float toY)
    {
        View v = SeapowerUI.MainGameView.Instance.View;
        int X(float f) => (int)(f * Screen.width);
        int Y(float f) => (int)(f * Screen.height);
        v.MouseMove(X(x), Y(y));
        v.MouseButtonDown(X(x), Y(y), MouseButton.Left);
        if (toX >= 0f) for (int k = 1; k <= 6; k++) v.MouseMove(X(Mathf.Lerp(x, toX, k / 6f)), Y(Mathf.Lerp(y, toY, k / 6f)));
        v.MouseButtonUp(X(toX >= 0f ? toX : x), Y(toX >= 0f ? toY : y), MouseButton.Left);
        return $"at {X(x)},{Y(y)}";
    }

    /// <summary>The selected unit's weapons, or the order to attack with one whose name has this in it.</summary>
    private static string Attack(string with)
    {
        SeaPower.ObjectBase o = Game.Selected;
        if (o == null) return "nothing selected";
        string all = "";
        foreach (string a in new System.Collections.Generic.List<string>(o.AmmunitionNameToAmmunitionDictionary.Keys))
        {
            all += " " + a + "(" + o.getAmmunitionByName(a)?._ap?._type + ")";
            if (with.Length == 0 || a.IndexOf(with.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;
            object ok = HarmonyLib.AccessTools.Method(HarmonyLib.AccessTools.TypeByName("SeapowerUI.ViewModels.AttackingState"), "TryStart").Invoke(null, new object[] { Game.Main.StateManager, o, a, -1, false });
            return $"{o.ClassNameShort} with {a}: {ok}, {Game.State?.GetType().Name}";
        }
        return o.ClassNameShort + ":" + all;
    }

    private static readonly System.Collections.Generic.Dictionary<SeaPower.ObjectBase, Vector3> _was = new System.Collections.Generic.Dictionary<SeaPower.ObjectBase, Vector3>();

    /// <summary>How far other sides' contacts are drawn from where they are, and which moved since the last call.</summary>
    private static string Steady()
    {
        string s = "";
        SensorView.SensorViewCameraView v = It.Pic.View;
        for (int i = 0; i < v.Count; i++)
        {
            SeaPower.ObjectBase o = v.ObjectAt(i);
            if (o._taskforce == SeaPower.Globals._playerTaskforce) continue;
            Vector3 at = v.PlaceAt(i), off = at - o.transform.position;
            bool moved = _was.TryGetValue(o, out Vector3 w) && (w - at).sqrMagnitude > 1e-8f;
            _was[o] = at;
            s += $" | {o.ClassNameShort} off {new Vector2(off.x, off.z).magnitude * Game.MetresPerUnit:0} m, {at.y / Orders.Foot:0} ft (is {o.transform.position.y / Orders.Foot:0}){(moved ? " moving" : "")}";
        }
        return s;
    }

    /// <summary>What the game's terrain loader is waiting for.</summary>
    private static string Loading()
    {
        var tm = SeaPower.Singleton<SeaPower.TerrainManager>.Instance;
        System.Threading.ThreadPool.GetAvailableThreads(out int free, out _);
        System.Threading.ThreadPool.GetMaxThreads(out int max, out _);
        System.Threading.ThreadPool.GetMinThreads(out int min, out _);
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
        Type tl = typeof(SeaPower.TerrainLoader);
        string N(string f) { object v = tl.GetField(f, all)?.GetValue(null); return $"{f} {(v is System.Collections.ICollection c ? c.Count : v)}"; }
        int received = 0;
        foreach (var c in tm.TerrainChunkDictionary.Values) if (c.hasMesh()) received++;
        string waiting = "";
        foreach (var c in tm.InitialChunkCoordsToLoad)
        {
            bool there = tm.TerrainChunkDictionary.TryGetValue(c, out var chunk);
            waiting += $" {c}{(there ? chunk.hasMesh() ? "(mesh)" : "(no mesh)" : "(gone)")}";
            if (waiting.Length > 300) break;
        }
        return $"done {tm.IsInitialLoadingDone} dem {tm.IsDEMLoadingDone} lcc {tm.LCCBuildingDone} chunks {tm.TerrainChunkDictionary.Count} with mesh {received} waiting {tm.InitialChunkCoordsToLoad.Count}:{waiting}; jobs {SeaPower.Globals._runningLoaderJobs}; pool threads busy {max - free} min {min} max {max}; {N("_pendingLoads")} {N("_queuedRequests")} {N("_uncompressedDEMChunkDictionary")} {N("_freeUncompressedChunks")} {N("_inFlightSlots")} {N("_transientChunks")}; loading screen {Game.Loading}";
    }
}

/// <summary>For tests: a preview kept, and the way a missile of that kind then really flew.</summary>
internal static class Flown
{
    private static readonly System.Collections.Generic.List<Vector3> _said = new System.Collections.Generic.List<Vector3>(), _did = new System.Collections.Generic.List<Vector3>();
    private static string _file;
    private static float _from;
    private static SeaPower.WeaponBase _it;

    private static float Top(System.Collections.Generic.List<Vector3> way) { float t = float.MinValue; foreach (Vector3 v in way) t = Mathf.Max(t, v.y); return t / Orders.Foot; }

    internal static string Keep(Picture pic)
    {
        Orders.Attack a = Orders.Aimed(pic);
        if (a == null || a.Way.Count < 2) return "nothing aimed";
        _said.Clear(); _said.AddRange(a.Way); _did.Clear();
        _it = null;
        _file = ((SeaPower.Ammunition)HarmonyLib.AccessTools.Property(Game.State.GetType(), "Ammo").GetValue(Game.State))._ap._ammunitionFileName;
        _from = (float)SeaPower.GameTime.missionElapsedTime;
        return $"{_file}: {_said.Count} points";
    }

    internal static void Watch()
    {
        if (_file == null) return;
        if (_it == null && _did.Count == 0)
            foreach (var w in SeaPower.Singleton<SeaPower.ObjectsManager>.Instance._listOfAllWeapons)
                if (w != null && w._ap != null && w._ap._ammunitionFileName == _file && w._launchTime > _from && !w.IsDestroyed) { _it = w; break; }
        if (_it != null && !_it.IsDestroyed) _did.Add(_it.transform.position);
    }

    // ---- every missile anyone fires: when it is over, Flight flies the same shot at the points the real one aimed at, and the two are compared (log + a file each)
    internal static bool Everyone;
    private sealed class Shot { public Flight.Start From; public SeaPower.ObjectBase Target; public SeaPower.AmmunitionParameters Ap; public int Id; public Vector3 Seen; public float Loft = -1f; public double Launched; public bool AtAir; public float T0, First; public string Real; public System.Collections.Generic.List<Vector3> Did = new System.Collections.Generic.List<Vector3>(); public System.Collections.Generic.List<(float, Vector3)> Aims = new System.Collections.Generic.List<(float, Vector3)>(); }
    private static readonly System.Collections.Generic.Dictionary<SeaPower.Missile, Shot> _shots = new System.Collections.Generic.Dictionary<SeaPower.Missile, Shot>();
    private static readonly System.Collections.Generic.HashSet<(int, double)> _done = new System.Collections.Generic.HashSet<(int, double)>();   // (the game uses missile objects again)
    private static int _files;

    internal static void WatchAll()
    {
        if (!Everyone) return;
        float now = (float)SeaPower.GameTime.missionElapsedTime;
        foreach (var w in SeaPower.Singleton<SeaPower.ObjectsManager>.Instance._listOfAllWeapons)
        {
            if (!(w is SeaPower.Missile m) || m.IsDestroyed || m._ap == null || m._launchPlatform == null || m._usingSubmunition && m._submunitionDropped) continue;
            if (!_shots.TryGetValue(m, out Shot s))
            {
                if (_done.Contains((m.GetInstanceID(), m._launchTime)) || now - m._launchTime > 1.5f) { if (now - m._launchTime < 30f && !_done.Contains((m.GetInstanceID(), m._launchTime))) Mod.Log.LogInfo($"shot {m._ap._ammunitionFileName}: first seen {now - m._launchTime:0.0} s after launch, left out"); _done.Add((m.GetInstanceID(), m._launchTime)); continue; }
                _shots[m] = s = new Shot { From = new Flight.Start(m._launchPlatform, m.transform.position, m.transform.forward), Target = m._initialSetTargetObject, Ap = m._ap, Id = m.GetInstanceID(), Launched = m._launchTime, AtAir = m._isTargetAirborne, T0 = now };
            }
            s.Did.Add(m.transform.position);
            if (s.Real == null && m.Waypoints.Count > 0)
            {
                // (the height to climb to as the preview works it out, now: the target may be gone when the shot is over)
                s.First = now - s.T0; s.Seen = s.Target != null ? s.Target.transform.position : m._targetInterceptPosition.ToUnity();
                Flight.Fly(new System.Collections.Generic.List<Vector3>(), s.From, s.Ap, s.Seen, s.Seen, s.Target, s.AtAir); s.Loft = Flight.Loft;
            }
            if (s.Real == null && m.Waypoints.Count > 0) s.Real = $"{Flight.Stages(m.Waypoints)} at {now - s.T0:0.0} s, launched from {m._launchPosition.ToUnity().y / Orders.Foot:0} ft at {m._velocityInKnots:0} kts";
            s.Aims.Add((now - s.T0, m._targetInterceptPosition.ToUnity()));
        }
        foreach (var k in new System.Collections.Generic.List<SeaPower.Missile>(_shots.Keys))
        {
            Shot s = _shots[k];
            if (k != null && !k.IsDestroyed && s.Aims[s.Aims.Count - 1].Item1 + s.T0 > now - 0.5f) continue;
            _shots.Remove(k); _done.Add((s.Id, s.Launched));
            // (its object may be gone already after a hit: only what was kept is used)
            if (s.Did.Count < 20) { Mod.Log.LogInfo($"shot {s.Ap._ammunitionFileName}: seen only {s.Did.Count} times"); continue; }
            // (while it drops it has no point to aim at yet, only what this missile object aimed at in an earlier flight)
            if (s.First <= 0f && s.Real == null) { Mod.Log.LogInfo($"shot {s.Ap._ammunitionFileName}: never guided (dud or lost at once)"); continue; }
            int first = s.Aims.FindIndex(x => x.Item1 >= s.First);
            for (int i = 0; i < first; i++) s.Aims[i] = (s.Aims[i].Item1, s.Aims[first].Item2);
            var way = new System.Collections.Generic.List<Vector3> { s.From.At };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool there = Flight.Fly(way, s.From, s.Ap, s.Did[s.Did.Count - 1], s.Seen, s.Target, s.AtAir, s.Aims, s.Loft);
            float ms = (float)sw.Elapsed.TotalMilliseconds;
            if (!s.From.Air && SensorView.SensorViewApi.LaunchOf(s.Ap) != null)
            {
                // the first 600 m flown, against both
                var bare = new System.Collections.Generic.List<Vector3> { s.From.At };
                Flight.Plain = true;
                try { Flight.Fly(bare, s.From, s.Ap, s.Did[s.Did.Count - 1], s.Seen, s.Target, s.AtAir, s.Aims, s.Loft); } finally { Flight.Plain = false; }
                float a1 = 0f, a2 = 0f; int n = 0;
                foreach (Vector3 d in s.Did) { if ((d - s.From.At).magnitude * Game.MetresPerUnit > 600f) break; n++; a1 = Mathf.Max(a1, Off(way, d)); a2 = Mathf.Max(a2, Off(bare, d)); }
                Mod.Log.LogInfo($"launch {s.Ap._ammunitionFileName}: in the first 600 m ({n} points) at most {a1 * Game.MetresPerUnit:0} m off, without its launch control {a2 * Game.MetresPerUnit:0} m");
            }
            Mod.Log.LogInfo($"shot {++_files} {(s.From.Air ? "air" : "surface")}->{(s.AtAir ? "air" : "surface")} {s.Ap.Kinematics} there {there} {ms:0.0} ms: " + Apart(s.Ap._ammunitionFileName, way, s.Did, _files + "." + s.Ap._ammunitionFileName) + $" | real{s.Real} | mine{Flight.Note} from {s.From.Knots:0} kts");
        }
    }

    private static float Off(System.Collections.Generic.List<Vector3> way, Vector3 d)
    {
        float best = float.MaxValue;
        for (int i = 1; i < way.Count; i++)
        {
            Vector3 a = way[i - 1], b = way[i] - a;
            float t = b.sqrMagnitude > 1e-9f ? Mathf.Clamp01(Vector3.Dot(d - a, b) / b.sqrMagnitude) : 0f;
            best = Mathf.Min(best, (a + b * t - d).magnitude);
        }
        return best;
    }

    /// <summary>How far the real way ran from the one shown: across at its worst, in height at its worst, on average.</summary>
    internal static string Tell()
    {
        if (_did.Count < 10) return $"{_file}: not flown yet ({_did.Count})";
        return Apart(_file, _said, _did, _file) + (_it == null || _it.IsDestroyed ? "; over" : "; still flying");
    }

    private static string Apart(string name, System.Collections.Generic.List<Vector3> said, System.Collections.Generic.List<Vector3> did, string file)
    {
        // nearest point of the way shown, in all three directions (a dive is all height)
        float worst = 0f, sum = 0f, length = 0f, real = 0f;
        for (int i = 1; i < said.Count; i++) length += (said[i] - said[i - 1]).magnitude;
        for (int i = 1; i < did.Count; i++) real += (did[i] - did[i - 1]).magnitude;
        foreach (Vector3 d in did)
        {
            float best = float.MaxValue;
            for (int i = 1; i < said.Count; i++)
            {
                Vector3 a = said[i - 1], b = said[i] - a;
                float t = b.sqrMagnitude > 1e-9f ? Mathf.Clamp01(Vector3.Dot(d - a, b) / b.sqrMagnitude) : 0f;
                best = Mathf.Min(best, (a + b * t - d).magnitude);
            }
            worst = Mathf.Max(worst, best); sum += best;
        }
        // both ways to a file, for a drawing: which one, nm from the start, ft high, and the place
        var o = new System.Text.StringBuilder();
        foreach (var (n, way) in new[] { ("said", said), ("did", did) })
            foreach (Vector3 v in way) o.AppendLine(FormattableString.Invariant($"{n} {new Vector2(v.x - said[0].x, v.z - said[0].z).magnitude / Game.UnitsPerNm:0.000} {v.y / Orders.Foot:0} {v.x:0.000} {v.z:0.000}"));
        System.IO.File.WriteAllText(System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "local.sensorview.map.flown." + file + ".txt"), o.ToString());
        string s = $"{name}: shown {length / Game.UnitsPerNm:0.00} nm, flown {real / Game.UnitsPerNm:0.00} nm in {did.Count} steps; apart mean {sum / did.Count / Game.UnitsPerNm:0.000} worst {worst / Game.UnitsPerNm:0.000} nm; highest shown {Top(said):0} flown {Top(did):0} ft";
        return s;
    }
}
