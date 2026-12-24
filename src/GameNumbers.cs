namespace SensorView;

/// <summary>
/// Numbers the game has written out in its own code, here once each (2026-12-24, they stood in up to eight files). They are not in any file or class of the game that could be read, so after
/// a game update tools/UpdateCheck looks whether the game's code still uses them.
/// </summary>
internal static class GameNumbers
{
    internal const float MetresPerUnit = 67.200066f;       // a world unit
    internal const float UnitsPerMetre = 0.0148809375f;    // (the game's own rounding, not 1 / 67.200066)
    internal const float KnotsToUnits = 0.0076554087f;     // world units a second in a knot
    internal const float Gravity = 0.145982f;              // world units a second, each second
    internal const int GroundLayer = 10;                   // the layer of the 3D terrain (TerrainChunk's constructor)
    internal const float WakeReach = 6.889874f;            // Constants.MAX_WAKEGOMING_SENSOR_RANGE, used when that name is gone
}
