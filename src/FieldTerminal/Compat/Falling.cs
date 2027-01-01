using UnityEngine;

namespace FieldTerminal.Compat;

/// <summary>Rain and snow of the game right now. In 5.0 this is another class.</summary>
internal static class Falling
{
    /// <summary>0 to 1.</summary>
    public static float Hard => RainController.Intensity;
    /// <summary>In 4.1 only the season tells.</summary>
    public static bool IsSnow => false;
    public static Vector3 Way => RainController.FallingVectorV3;
    public static bool Reaches(Vector3 place) => RainController.IsCameraUnderRain;
}
