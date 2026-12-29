using System;

namespace FieldTerminal.Core;

/// <summary>How bright it is around the player, in stops: one more is twice as bright.</summary>
public static class Surroundings
{
    // What gets in under a roof through doors and cracks, and what the lamps of a building give.
    private const float Leaks = 0.03f, Lamps = -4.6f;
    // What comes in from the sides under a roof that the game does not take for a building: a shed, a filling station.
    private const float Sides = 0.18f;

    /// <param name="sun">How high the sun stands, -1 to 1: the upward part of the way to it.</param>
    /// <param name="clouds">0 is a clear sky, 1 is covered.</param>
    /// <param name="open">How much of the sky is above the player, 0 to 1.</param>
    /// <param name="sunlit">Nothing stands between him and the sun.</param>
    public static float Stops(float sun, float clouds, float open, bool sunlit, bool inside)
    {
        clouds = Math.Clamp(clouds, 0f, 1f);
        // From the last light after sunset to a sun that stands well above the trees.
        float day = Math.Clamp((sun + 0.10f) / 0.42f, 0f, 1f), light = -6.2f + 4.8f * MathF.Sqrt(day) - 1.2f * clouds * day;
        // The clearer it is, the more of the light comes straight from the sun.
        float straight = 0.40f * (1f - clouds) * day, reaches = (1f - straight) * (Leaks + (1f - Leaks) * MathF.Pow(Math.Clamp(open, 0f, 1f), 0.7f)) + (sunlit ? straight : 0f);
        if (!inside) reaches = Math.Max(reaches, Sides);
        light += (float)Math.Log(reaches, 2);
        return inside ? Math.Max(light, Lamps) : Math.Max(light, -7f);
    }
}

/// <summary>Numbers of 16 bits, as the graphics card has them in a picture.</summary>
public static class HalfNumber
{
    public static float Of(ushort half)
    {
        int sign = half >> 15, power = half >> 10 & 31, rest = half & 1023;
        float size = power == 0 ? rest * 5.9604645E-08f : power == 31 ? rest == 0 ? float.PositiveInfinity : float.NaN : (1f + rest / 1024f) * MathF.Pow(2f, power - 15);
        return sign == 0 ? size : -size;
    }
}
