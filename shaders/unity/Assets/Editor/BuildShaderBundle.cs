// Builds sensorview_shaders.bundle for the game (Windows 64-bit player; Direct3D 11 + Vulkan + Direct3D 12 shader code).
// Batch: Unity -batchmode -quit -nographics -projectPath <this folder> -executeMethod BuildShaderBundle.Build -logFile -
// Output folder: env SV_OUT, else <project>/Build.
using System.IO;
using UnityEditor;
using UnityEngine.Rendering;

public static class BuildShaderBundle
{
    [MenuItem("Sensor View/Build shader bundle")]
    public static void Build()
    {
        string outDir = System.Environment.GetEnvironmentVariable("SV_OUT");
        if (string.IsNullOrEmpty(outDir)) outDir = "Build";
        Directory.CreateDirectory(outDir);
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan, GraphicsDeviceType.Direct3D12 });
        var b = new AssetBundleBuild
        {
            assetBundleName = "sensorview_shaders.bundle",
            assetNames = new[] { "Assets/SensorView/ModelShade.shader" },
        };
        var m = BuildPipeline.BuildAssetBundles(outDir, new[] { b }, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64);
        if (m == null) throw new System.Exception("shader bundle build failed");
        // the Unity version that built it: Sensor View warns in its Problems box when the game runs another one
        File.WriteAllText(Path.Combine(outDir, "sensorview_shaders.version"), UnityEngine.Application.unityVersion);
        UnityEngine.Debug.Log("Sensor View shader bundle written to " + Path.GetFullPath(outDir));
    }
}
