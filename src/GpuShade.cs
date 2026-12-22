using System;
using System.IO;
using UnityEngine;

namespace SensorView;

/// <summary>
/// Model shading on the graphics card (to-do 102, option 3). Our own shader "SensorView/ModelShade" (source:
/// SensorView/shaders/unity/Assets/SensorView/ModelShade.shader, the demo's formula per pixel) is shipped compiled in the AssetBundle
/// "sensorview_shaders.bundle" beside the dll, built with the Unity editor version the game uses. Loaded once; when the file is
/// missing, will not load (a game moved to a newer Unity) or the shader is not supported on this graphics API, Sensor View falls back
/// to [Models] ShadeFallback: the CPU shading (ModelShade) or the old flat look. Draws the game's own meshes with their own normals,
/// so the front-surface depth pass and the colour pass use the same meshes (no z-fighting) and nothing is copied.
/// </summary>
internal static class GpuShade
{
    internal const string BundleFile = "sensorview_shaders.bundle";
    internal const string ShaderName = "SensorView/ModelShade";

    private static bool _tried;
    private static Material _mat;
    private static AssetBundle _bundle;
    internal static string Status = "not loaded yet";

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), LightDirId = Shader.PropertyToID("_LightDir"),
        P1Id = Shader.PropertyToID("_P1"), P2Id = Shader.PropertyToID("_P2"), P3Id = Shader.PropertyToID("_P3");

    /// <summary>The shader is loaded and usable (loads it the first time).</summary>
    internal static bool Ready
    {
        get
        {
            if (!_tried) Load();
            return _mat != null;
        }
    }

    private const string ProblemsId = "SensorView.Shader";
    internal const string VersionFile = "sensorview_shaders.version";   // the Unity version that built the bundle (written by the build script)

    /// <summary>A warning in the Problems box (Etc; the "!" on the gear) that the shader package needs rebuilding.</summary>
    private static void Rebuild(string why)
    {
        Problems.Report(ProblemsId, "Model shader needs rebuilding", why + " Shading runs on the CPU (or flat) meanwhile - see [Models] ShadeFallback. " +
            "Rebuild: SensorView/shaders/README.md with the game's Unity version (" + Application.unityVersion + ").", true);
    }

    /// <summary>"6000.0" of "6000.0.85f2".</summary>
    private static string Line(string version)
    {
        string[] p = version.Split('.');
        return p.Length > 1 ? p[0] + "." + p[1] : version;
    }

    private static void Load()
    {
        _tried = true;
        string path = Path.Combine(Plugin.ModDirectory, BundleFile);
        try
        {
            if (!File.Exists(path)) { Status = "no " + BundleFile + " - shading falls back"; Plugin.Log.LogInfo("Model shading: " + Status); return; }
            // built with another Unity version than the game runs now (the game was updated): warn, then still try it
            string vf = Path.Combine(Plugin.ModDirectory, VersionFile);
            string built = File.Exists(vf) ? File.ReadAllText(vf).Trim() : null;
            if (!string.IsNullOrEmpty(built) && built != Application.unityVersion)
            {
                Plugin.Log.LogWarning($"Model shading: {BundleFile} was built with Unity {built}, the game runs {Application.unityVersion}");
                // (a patch of the same Unity line, 6000.0.84 -> 6000.0.85, has loaded fine: only a new line is worth the red mark)
                if (Line(built) != Line(Application.unityVersion)) Rebuild($"It was built with Unity {built}; the game now runs Unity {Application.unityVersion}.");
            }
            _bundle = AssetBundle.LoadFromFile(path);
            if (_bundle == null)
            {
                Status = BundleFile + " did not load (built for another Unity version?) - shading falls back";
                Plugin.Log.LogWarning("Model shading: " + Status);
                Rebuild("The game could not load it (a game update with a new Unity version?).");
                return;
            }
            Shader shader = null;
            foreach (Shader s in _bundle.LoadAllAssets<Shader>()) if (s != null && s.name == ShaderName) shader = s;
            if (shader == null) { Status = "no shader " + ShaderName + " in " + BundleFile + " - shading falls back"; Plugin.Log.LogWarning("Model shading: " + Status); Rebuild("The package holds no " + ShaderName + "."); return; }
            if (!shader.isSupported)
            {
                Status = ShaderName + " is not supported on this graphics API (" + SystemInfo.graphicsDeviceType + ") - shading falls back";
                Plugin.Log.LogWarning("Model shading: " + Status);
                Rebuild("It has no code for this graphics API (" + SystemInfo.graphicsDeviceType + ").");
                return;
            }
            _mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            Status = "on the graphics card (" + SystemInfo.graphicsDeviceType + ")";
            Plugin.Log.LogInfo("Model shading: " + Status);
        }
        catch (Exception e)
        {
            Status = "shader bundle failed: " + e.Message + " - shading falls back";
            Plugin.LogOnce("gpu-shade-load", e);
            Rebuild("Loading it failed: " + e.Message);
            _mat = null;
        }
    }

    /// <summary>
    /// Sets the material up for one model (side colour, opacity, light from the camera's view, the [Models] Shade* settings) and makes it
    /// the current pass (ZTest LessEqual, no depth write: with front surface only, colour lands only on the depth pass's nearest surface).
    /// </summary>
    internal static void Begin(Color baseCol, float opacity, Camera cam)
    {
        Transform ct = cam.transform;
        Begin(baseCol, opacity, ct.forward, ct.right, ct.up);
    }

    /// <summary>The same on a camera's axes as plain values (the "?" pictures have no Camera). Split out 2026-11-11.</summary>
    internal static void Begin(Color baseCol, float opacity, Vector3 camForward, Vector3 camRight, Vector3 camUp)
    {
        float az = Plugin.ShadeLightAngle.Value * Mathf.Deg2Rad, el = Plugin.ShadeLightHeight.Value * Mathf.Deg2Rad;
        Vector3 l = -camForward * (Mathf.Cos(el) * Mathf.Cos(az)) + camRight * (Mathf.Cos(el) * Mathf.Sin(az)) + camUp * Mathf.Sin(el);
        _mat.SetColor(BaseColorId, baseCol);
        _mat.SetVector(LightDirId, l.normalized);
        _mat.SetVector(P1Id, new Vector4(Plugin.ShadeSoftness.Value, Plugin.ShadeDark.Value, Plugin.ShadeGlow.Value, Plugin.ShadeGlowWhite.Value));
        _mat.SetVector(P2Id, new Vector4(Plugin.ShadeSheen.Value, Mathf.Lerp(64f, 2f, Plugin.ShadeSheenSize.Value), Plugin.ShadeRim.Value, Mathf.Lerp(8f, 1f, Plugin.ShadeRimWidth.Value)));
        if (Views.Map)
        {
            // pieces on a map are a few dozen pixels long: an even light from over the viewer's left shoulder, no dark sides, no rim
            l = -camForward * 0.8f - camRight * 0.35f + camUp * 0.5f;
            _mat.SetVector(LightDirId, l.normalized);
            _mat.SetVector(P1Id, new Vector4(0.8f, 0.5f, 0.15f, 0.3f));
            _mat.SetVector(P2Id, new Vector4(0f, 64f, 0f, 2f));
        }
        _mat.SetVector(P3Id, new Vector4(Plugin.ShadeContrast.Value, Plugin.ShadeSaturation.Value, Mathf.Clamp01(opacity), 0f));
        _mat.SetPass(0);
    }

    internal static void Forget() { }
}
