# Sensor View shaders (to-do 102)

`unity/` is a minimal Unity project: `Assets/SensorView/ModelShade.shader` (the model shading, same formula as src/ModelShade.cs)
and `Assets/Editor/BuildShaderBundle.cs`. Build with the Unity editor version the game uses (Sea Power_Data/globalgamemanagers
starts with it; 2026-11-09: 6000.0.84f1, Windows Build Support module needed):

    SV_OUT=<out> <Unity>/Editor/Unity -batchmode -quit -nographics -projectPath SensorView/shaders/unity -executeMethod BuildShaderBundle.Build -logFile -

Copy `<out>/sensorview_shaders.bundle` and `<out>/sensorview_shaders.version` beside SensorView.dll. When the game runs another Unity
version than the one in the .version file, or the package will not load, Sensor View shows "Model shader needs rebuilding" in its
Problems box (Etc tab, "!" on the gear). Sensor View loads it at start (GpuShade.cs); missing / not loading /
unsupported -> [Models] ShadeFallback (CPU shading or flat).
