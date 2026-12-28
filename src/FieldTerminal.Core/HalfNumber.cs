using System;

namespace FieldTerminal.Core;

/// <summary>Numbers of 16 bits, as the graphics card has them in a picture. By JoelHauser.</summary>
public static class HalfNumber
{
    public static float Of(ushort half)
    {
        int sign = half >> 15, power = half >> 10 & 31, rest = half & 1023;
        float size = power == 0 ? rest * 5.9604645E-08f : power == 31 ? rest == 0 ? float.PositiveInfinity : float.NaN : (1f + rest / 1024f) * MathF.Pow(2f, power - 15);
        return sign == 0 ? size : -size;
    }
}
