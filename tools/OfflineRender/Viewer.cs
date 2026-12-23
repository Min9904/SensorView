using System;
using System.Collections.Generic;
using System.Linq;
using Raylib_cs;
using SensorView;
using UVec = UnityEngine.Vector3;
using UCol = UnityEngine.Color;
using NVec = System.Numerics.Vector3;

/// <summary>
/// Live 3D window over the same scenes: the looks are re-run every frame with the orbit camera's right / up (camera-facing shapes
/// and the cumulus outline depend on the view), time running. Left drag: orbit. Wheel: zoom. Right drag: pan. 1-9 / up / down / tab: scene. F: the PNG's frame 1-4.
/// Space: pause. Left / right arrows: step time 0.1 s (paused). R: reset the camera.
/// Unity's world is left-handed (z forward), raylib's right-handed: z is flipped going in and out.
/// </summary>
internal sealed class Viewer : IFillView
{
    private float _yaw, _pitch, _dist, _fov = 45f;
    private UVec _target, _pos, _r, _u, _f;
    private bool _camSet;

    public UVec Right => _r;
    public UVec Up => _u;
    public UVec CamPos => _pos;
    public UVec CamFwd => _f;
    public float PxPerDepth => MathF.Tan(_fov * 0.5f * MathF.PI / 180f) / (Raylib.GetScreenHeight() * 0.5f);

    private static NVec N(UVec v) => new NVec(v.x, v.y, -v.z);
    private static Color C(UCol c) => new Color((byte)(Math.Clamp(c.r, 0f, 1f) * 255), (byte)(Math.Clamp(c.g, 0f, 1f) * 255), (byte)(Math.Clamp(c.b, 0f, 1f) * 255), (byte)(Math.Clamp(c.a, 0f, 1f) * 255));

    public void Camera(int frame, UVec pos, UVec target, float fovDeg)
    {
        if (_camSet) return;
        _camSet = true;
        _target = target;
        UVec d = pos - target;
        _dist = d.magnitude;
        _yaw = MathF.Atan2(d.x, d.z);
        _pitch = MathF.Asin(Math.Clamp(d.y / Math.Max(_dist, 1e-6f), -0.99f, 0.99f));
        _fov = fovDeg;
        UpdateBasis();
    }

    private void UpdateBasis()
    {
        float cp = MathF.Cos(_pitch);
        _pos = _target + new UVec(MathF.Sin(_yaw) * cp, MathF.Sin(_pitch), MathF.Cos(_yaw) * cp) * _dist;
        _f = (_target - _pos).normalized;
        _r = UVec.Cross(UVec.up, _f).normalized;
        _u = UVec.Cross(_f, _r);
    }

    public float Px(UVec p, float pixels)
    {
        float focal = Raylib.GetScreenHeight() * 0.5f / MathF.Tan(_fov * 0.5f * MathF.PI / 180f);
        return pixels * Math.Max(0.01f, UVec.Dot(p - _pos, _f)) / focal;
    }

    public void Line(UVec a, UVec b, UCol ca, UCol cb)
    {
        UCol c = UCol.Lerp(ca, cb, 0.5f);
        if (c.a < 0.01f) return;
        Raylib.DrawLine3D(N(a), N(b), C(c));
    }

    public void Tri(UVec a, UVec b, UVec c, UCol col) => TriV(a, col, b, col, c, col);

    /// <summary>A triangle with a colour per corner (terrain, glow shells), both sides: back faces are culled otherwise.</summary>
    public void TriV(UVec a, UCol ca, UVec b, UCol cb, UVec c, UCol cc)
    {
        if (ca.a < 0.004f && cb.a < 0.004f && cc.a < 0.004f) return;
        Rlgl.CheckRenderBatchLimit(6);
        Rlgl.Begin(DrawMode.Triangles);
        V(a, ca); V(b, cb); V(c, cc);
        V(a, ca); V(c, cc); V(b, cb);
        Rlgl.End();
    }

    private static void V(UVec p, UCol c)
    {
        Color k = C(c);
        Rlgl.Color4ub(k.R, k.G, k.B, k.A);
        NVec n = N(p);
        Rlgl.Vertex3f(n.X, n.Y, n.Z);
    }

    public static void Run(string first)
    {
        var names = Program.All.Keys.ToList();
        int idx = Math.Max(0, first != null ? names.IndexOf(first) : 0);
        var v = new Viewer();
        Raylib.SetConfigFlags(ConfigFlags.Msaa4xHint | ConfigFlags.ResizableWindow);
        Raylib.InitWindow(1280, 760, "Sensor View - offline viewer");
        Raylib.SetTargetFPS(60);
        Font font = Raylib.GetFontDefault();
        foreach (string f in new[] { "/usr/share/fonts/google-noto/NotoSans-Medium.ttf", "/usr/share/fonts/google-noto/NotoSans-Regular.ttf" })
            if (System.IO.File.Exists(f)) { font = Raylib.LoadFontEx(f, 40, null, 0); Raylib.SetTextureFilter(font.Texture, TextureFilter.Bilinear); break; }
        void Text(string s, float x, float y, float size, Color c) => Raylib.DrawTextEx(font, s, new System.Numerics.Vector2(x, y), size, 0.5f, c);
        float t = 0f;
        bool paused = false;
        int frame = 1;   // terrain frame 1 is the old pre-11-10 look; 2 is the live one
        var bg = new Color(10, 15, 20, 255);
        while (!Raylib.WindowShouldClose())
        {
            // input
            for (int k = 0; k < Math.Min(9, names.Count); k++)
                if (Raylib.IsKeyPressed(KeyboardKey.One + k)) { idx = k; v._camSet = false; t = 0f; }
            int step = 0;
            if (Raylib.IsKeyPressed(KeyboardKey.PageDown) || Raylib.IsKeyPressed(KeyboardKey.Down) || (Raylib.IsKeyPressed(KeyboardKey.Tab) && !Raylib.IsKeyDown(KeyboardKey.LeftShift))) step = 1;
            if (Raylib.IsKeyPressed(KeyboardKey.PageUp) || Raylib.IsKeyPressed(KeyboardKey.Up) || (Raylib.IsKeyPressed(KeyboardKey.Tab) && Raylib.IsKeyDown(KeyboardKey.LeftShift))) step = -1;
            if (step != 0) { idx = (idx + step + names.Count) % names.Count; v._camSet = false; t = 0f; }
            if (Raylib.IsKeyPressed(KeyboardKey.F)) { frame = (frame + 1) % 4; v._camSet = false; }   // the PNG's four frames (terrain: old / stepped / smooth / close)
            if (Raylib.IsKeyPressed(KeyboardKey.R)) v._camSet = false;
            if (Raylib.IsKeyPressed(KeyboardKey.Space)) paused = !paused;
            if (paused && Raylib.IsKeyPressed(KeyboardKey.Right)) t += 0.1f;
            if (paused && Raylib.IsKeyPressed(KeyboardKey.Left)) t = Math.Max(0f, t - 0.1f);
            var md = Raylib.GetMouseDelta();
            if (Raylib.IsMouseButtonDown(MouseButton.Left))
            {
                v._yaw += md.X * 0.008f;
                v._pitch = Math.Clamp(v._pitch + md.Y * 0.008f, -1.5f, 1.5f);
            }
            if (Raylib.IsMouseButtonDown(MouseButton.Right))
            {
                float k = v._dist * 0.0015f;
                v._target += (-v._r * md.X + v._u * md.Y) * k;
            }
            float wheel = Raylib.GetMouseWheelMove();
            if (wheel != 0f) v._dist = Math.Clamp(v._dist * MathF.Pow(0.88f, wheel), 0.05f, 2000f);
            if (!paused) t += Raylib.GetFrameTime();

            // a pass to let the scene set its camera (first frame of a scene), then the real draw with the orbit camera
            var scene = Program.All[names[idx]];
            if (!v._camSet) { var probe = new Probe(); scene(probe, frame, t); v.Camera(frame, probe.Pos, probe.Target, probe.Fov); }
            v.UpdateBasis();
            var cam = new Camera3D(N(v._pos), N(v._target), N(v._u), v._fov, CameraProjection.Perspective);

            Raylib.BeginDrawing();
            Raylib.ClearBackground(bg);
            Raylib.BeginMode3D(cam);
            scene(v, frame, t);
            Raylib.EndMode3D();
            Text($"{idx + 1}. {names[idx]}   frame {frame + 1}/4   t = {t:0.0} s{(paused ? "  (paused)" : "")}", 12, 10, 22, new Color(215, 225, 232, 255));
            Text("drag: orbit   wheel: zoom   right drag: pan   1-" + Math.Min(9, names.Count) + ", up/down/tab: scene   F: frame   space: pause   left/right: step   R: reset view",
                12, Raylib.GetScreenHeight() - 28, 17, new Color(132, 150, 163, 255));
            for (int k = 0; k < names.Count; k++)
                Text($"{k + 1,2} {names[k]}", Raylib.GetScreenWidth() - 190, 10 + k * 22, 18, k == idx ? new Color(232, 197, 71, 255) : new Color(132, 150, 163, 255));
            Raylib.EndDrawing();
        }
        Raylib.CloseWindow();
    }

    /// <summary>Catches the scene's suggested camera without drawing anything.</summary>
    private sealed class Probe : IFillView
    {
        internal UVec Pos, Target;
        internal float Fov = 45f;
        public void Camera(int frame, UVec pos, UVec target, float fovDeg) { Pos = pos; Target = target; Fov = fovDeg; }
        public UVec Right => UVec.right;
        public UVec Up => UVec.up;
        public UVec CamPos => UVec.zero;
        public UVec CamFwd => UVec.forward;
        public float PxPerDepth => 0.001f;
        public float Px(UVec p, float pixels) => pixels * 0.001f;
        public void Line(UVec a, UVec b, UCol ca, UCol cb) { }
        public void Tri(UVec a, UVec b, UVec c, UCol col) { }
        public void TriV(UVec a, UCol ca, UVec b, UCol cb, UVec c, UCol cc) { }
    }
}
