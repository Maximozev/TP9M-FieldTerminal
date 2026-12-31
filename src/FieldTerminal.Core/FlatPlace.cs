using System;
using System.Collections.Generic;
using System.Linq;

namespace FieldTerminal.Core;

/// <summary>Where a flat thing lies best near a spot: on as much as possible, in nothing, and moved and turned as little as possible.</summary>
/// <param name="X">To the side, in metres.</param>
/// <param name="Turn">In degrees, clockwise from above.</param>
/// <param name="On">How many of its points have something below them.</param>
/// <param name="In">How many of them are in something.</param>
public readonly record struct FlatPlace(float X, float Z, float Turn, int On, int In = 0)
{
    /// <summary>It neither sticks in something nor hangs over an edge by half.</summary>
    public bool IsGood => In == 0 && On >= 6;

    public const int All = 9;
    private const float Even = 0.012f;
    private static readonly float[] Steps = [0f, 0.04f, -0.04f, 0.08f, -0.08f, 0.12f, -0.12f], Turns = [0f, 15f, -15f, 30f, -30f, 45f, -45f, 90f];
    private static readonly (float X, float Z, float Turn)[] Ways = [.. (from x in Steps from z in Steps from t in Turns select (x, z, t)).OrderBy(w => MathF.Sqrt(w.x * w.x + w.z * w.z) * 1000f + MathF.Abs(w.t))];

    /// <param name="height">How far something is above the spot at this place, or null when there is nothing.</param>
    public static FlatPlace Find(float halfX, float halfZ, Func<float, float, float?> height)
    {
        (FlatPlace best, int most) = (default, int.MinValue);
        foreach ((float x, float z, float turn) in Ways)
        {
            (float sin, float cos) = (MathF.Sin(turn * MathF.PI / 180f), MathF.Cos(turn * MathF.PI / 180f));
            int on = 0, inside = 0, worth = 0;
            for (int i = -1; i <= 1; i++)
                for (int k = -1; k <= 1; k++)
                {
                    (float a, float b) = (i * halfX, k * halfZ);
                    float? at = height(x + a * cos + b * sin, z - a * sin + b * cos);
                    if (at > Even) { inside++; worth -= 2; } // it would lie in that
                    else if (at >= -Even) { on++; worth++; }
                    else worth--;
                }
            if (worth <= most) continue;
            (best, most) = (new FlatPlace(x, z, turn, on, inside), worth);
            if (on == All) break;
        }
        return best;
    }
}
