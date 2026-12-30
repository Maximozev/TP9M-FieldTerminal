using System;
using System.Numerics;

namespace FieldTerminal.Core;

/// <summary>
/// How the right hand closes around the cells it collects: from the pinch with thumb and forefinger to a fist. The cell stays between the fingers all
/// the way. The first one ends under the ring and the little finger, the second one under the other two. Solved on the game's glove by
/// .work/bat3/gend.py (the fist) and gway.py (the way there), so nothing goes more than a millimetre into the glove.
/// </summary>
public static class BatteryGrip
{
    public const int Fingers = 12, Values = 27;
    private const int Joints = 17;

    // Five moments, evenly from the pinch to the fist. Degrees: three joints of forefinger, middle, ring and little finger, the turn of the thumb's
    // root on top of the pinch, and its two joints. Then the first cell in millimetres from the fingertips, with its yaw and roll, and the second one.
    private static readonly float[][] Keys =
    [
        [40.5f, 37.6f, 24.4f, 39.6f, 30.6f, 19.9f, 37.2f, 30.3f, 19.7f, 37.2f, 30.3f, 19.7f, 0f, 0f, 0f, 16.2f, 15.8f, -10f, 0f, 0f, 0f, 0f, -10f, 0f, 0f, 0f, 0f],
        [41.5f, 49.7f, 31.5f, 63.6f, 52.6f, 38f, 42.3f, 45.3f, 24.7f, 42.3f, 44.1f, 25.2f, 7f, -1.2f, -4.7f, 8.7f, 5.7f, 7.4f, -7.9f, -27f, 21.7f, -6.9f, 5.5f, -6.9f, -27.6f, 14.1f, -9.1f],
        [45f, 59.9f, 36.6f, 61f, 65.2f, 38.1f, 48.7f, 58.3f, 31f, 49.3f, 56.9f, 31.3f, 11.6f, -0.4f, -5.2f, 8.1f, 3.1f, 24.1f, -15.2f, -39.1f, 19.3f, -4.5f, 12.1f, -12f, -38.6f, 8.4f, -12.7f],
        [49.6f, 70.2f, 41.3f, 60.4f, 73.9f, 40.3f, 56.3f, 68.9f, 38f, 58.5f, 68.4f, 37.9f, 13.6f, 2.4f, -1.9f, 14.6f, 8.1f, 41.1f, -15.7f, -49.6f, 15.3f, 3.7f, 15.4f, -16.1f, -44f, 3.8f, -14.8f],
        [58f, 79.5f, 46f, 61.7f, 81.3f, 46.6f, 64.1f, 78f, 45.3f, 69.3f, 79f, 44.8f, 12f, 3.5f, -3.5f, 21.6f, 16f, 62.3f, -9.2f, -60.2f, 11.5f, 12.1f, 14.8f, -21.7f, -48.6f, 7.1f, -17.8f],
    ];

    /// <param name="value">Its number in a row of the keys.</param>
    /// <param name="closed">0: the pinch. 1: the fist.</param>
    public static float At(int value, float closed)
    {
        int last = Keys.Length - 1;
        float u = Math.Clamp(closed, 0f, 1f) * last;
        int i = Math.Min((int)u, last - 1);
        float t = u - i, b = Keys[i][value], c = Keys[i + 1][value];
        float a = i > 0 ? Keys[i - 1][value] : 2f * b - c, d = i + 2 <= last ? Keys[i + 2][value] : 2f * c - b;
        return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t);
    }

    /// <summary>How much more a joint is bent than in the pinch.</summary>
    public static float More(int value, float closed) => closed <= 0f ? 0f : At(value, closed) - Keys[0][value];

    /// <summary>Where a cell is, from the fingertips, and how it lies.</summary>
    public static (Vector3 At, Quaternion Turn) Cell(bool second, float closed)
    {
        const float rad = MathF.PI / 180f;
        int from = second ? 22 : 17;
        return (new Vector3(At(from, closed), At(from + 1, closed), At(from + 2, closed)) / 1000f,
            Quaternion.CreateFromYawPitchRoll(At(from + 3, closed) * rad, 0f, At(from + 4, closed) * rad));
    }

    /// <summary>In degrees, in the order in which Unity and CreateFromYawPitchRoll put them together.</summary>
    public static (float Pitch, float Yaw, float Roll) Angles(Quaternion q)
    {
        const float deg = 180f / MathF.PI;
        return (deg * (float)Math.Asin(Math.Clamp(2f * (q.W * q.X - q.Y * q.Z), -1f, 1f)),
            deg * MathF.Atan2(2f * (q.X * q.Z + q.W * q.Y), 1f - 2f * (q.X * q.X + q.Y * q.Y)),
            deg * MathF.Atan2(2f * (q.X * q.Y + q.W * q.Z), 1f - 2f * (q.X * q.X + q.Z * q.Z)));
    }
}
