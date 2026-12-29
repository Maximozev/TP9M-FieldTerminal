using EFT.CameraControl;
using UnityEngine;

namespace FieldTerminal.Compat;

/// <summary>
/// Rain and snow of the game right now. In 5.0 the old RainController is an empty shell that always says it is dry. PrecipitationController does the work,
/// and has a number of its own for snow. It is no part of the scene, so what is above the PDA is looked up here.
/// </summary>
internal static class Falling
{
    private const float Far = 60f;

    /// <summary>0 to 1.</summary>
    public static float Hard => Mathf.Max(PrecipitationController.Intensity, PrecipitationController.SnowIntensity);
    public static bool IsSnow => PrecipitationController.SnowIntensity > PrecipitationController.Intensity;
    public static Vector3 Way => PrecipitationController.FallingVectorV3;

    /// <summary>Nothing is above that place, against the way it falls.</summary>
    public static bool Reaches(Vector3 place)
    {
        Vector3 way = Way;
        // Without wind, or before the game has said it: straight down.
        Vector3 up = way.y < -0.1f ? -way.normalized : Vector3.up;
        return !Physics.Raycast(place, up, Far, SkySense.Walls);
    }
}
