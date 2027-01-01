using System;

namespace FieldTerminal.Core;

/// <summary>A quick look leaves a long gun in one hand, and that tires the arms: several times as fast as aiming does.</summary>
public static class ArmStrain
{
    /// <summary>The game calls the arms exhausted below this. Rested they have 80 of it, and more with the skill.</summary>
    public const float Tired = 15f;
    /// <summary>For a gun of 1 kg. As when aiming it goes with the root of the weight: 4 kg are held for about 7 seconds.</summary>
    private const float Rate = 5.6f;

    /// <summary>What it costs in a second. Crouching and lying down help as much as they do when aiming.</summary>
    /// <param name="weight">Of the gun with all that is on it, in kg.</param>
    public static float PerSecond(float weight, bool crouches, bool lies) =>
        Rate * MathF.Sqrt(Math.Min(Math.Max(float.IsNaN(weight) ? 0f : weight, 1f), 12f)) * (lies ? 0.15f : crouches ? 0.75f : 1f);
}
