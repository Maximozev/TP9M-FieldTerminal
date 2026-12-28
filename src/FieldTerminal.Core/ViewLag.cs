using System;

namespace FieldTerminal.Core;

/// <summary>
/// How far the PDA stays behind when the view turns, in degrees. The further it is behind, the harder it is pulled along. There is no
/// largest angle at which it stops: that was felt as an invisible wall in the middle of a turn.
/// </summary>
public static class ViewLag
{
    private const float Rate = 13f, Stiffer = 7f;

    public static float Step(float degrees, float seconds)
    {
        if (seconds <= 0f) return degrees;
        degrees *= MathF.Exp(-Rate * seconds);
        return degrees / (1f + Stiffer * degrees * seconds);
    }
}
