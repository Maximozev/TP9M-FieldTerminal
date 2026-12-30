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

    // The same for the pack, from .work/bat3/pkend.py: it slides from the fingertips into the palm, the fingers close behind it and the thumb below. The same
    // joints, then the middle of the pack in millimetres from the fingertips, with its pitch, yaw and roll.
    private static readonly float[][] PackKeys =
    [
        [37.3f, 26.3f, 17.1f, 35.4f, 25.8f, 16.8f, 35.3f, 25.8f, 16.8f, 35.3f, 25.8f, 16.8f, 0f, 0f, 0f, 15.4f, 14.5f, -34f, 0f, 0f, 0f, 0f, 0f],
        [34.5f, 34.6f, 21.1f, 44.8f, 39.5f, 22.9f, 42.1f, 37.4f, 21.5f, 41.3f, 36.8f, 21.1f, -0.5f, 7.3f, -1.5f, 15.7f, 16.8f, -12f, -6.8f, -15f, 2.9f, 4.9f, 4.3f],
        [37f, 43.1f, 25.1f, 46.4f, 47.4f, 26.2f, 47.2f, 47.4f, 26.4f, 47.1f, 47.2f, 26.3f, 0.2f, 11f, -4.1f, 18.3f, 19f, 6.1f, -13.5f, -26.7f, 5.2f, 7.2f, 4.3f],
        [41.2f, 51f, 29.1f, 51.4f, 56.6f, 30.9f, 52.2f, 57.1f, 31.8f, 53.5f, 58.5f, 32.5f, 2.3f, 11.7f, -6f, 23f, 21.9f, 22.8f, -18.7f, -36.9f, 8f, 7.4f, 2.9f],
        [45.9f, 59.5f, 33.6f, 57.5f, 64.5f, 35.5f, 58.2f, 68.2f, 38.3f, 62.1f, 72.1f, 40f, 5.6f, 9.2f, -7.1f, 29.3f, 25.8f, 39.1f, -23f, -47.1f, 11.2f, 6.8f, 0.8f],
    ];

    /// <param name="value">Its number in a row of the keys.</param>
    /// <param name="closed">0: the pinch. 1: the fist.</param>
    public static float At(int value, float closed) => At(Keys, value, closed);

    private static float At(float[][] Keys, int value, float closed)
    {
        int last = Keys.Length - 1;
        float u = Math.Clamp(closed, 0f, 1f) * last;
        int i = Math.Min((int)u, last - 1);
        float t = u - i, b = Keys[i][value], c = Keys[i + 1][value];
        float a = i > 0 ? Keys[i - 1][value] : 2f * b - c, d = i + 2 <= last ? Keys[i + 2][value] : 2f * c - b;
        return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t);
    }

    /// <summary>How much more a joint is bent than in the pinch.</summary>
    /// <param name="wide">0: around cells. 1: around the pack.</param>
    public static float More(int value, float closed, float wide = 0f)
    {
        if (closed <= 0f) return 0f;
        wide = Math.Clamp(wide, 0f, 1f);
        float cells = wide >= 1f ? 0f : At(value, closed) - Keys[0][value], pack = wide <= 0f ? 0f : At(PackKeys, value, closed) - PackKeys[0][value];
        return cells + (pack - cells) * wide;
    }

    /// <summary>Where the pack is, from the fingertips, and how it lies.</summary>
    public static (Vector3 At, Quaternion Turn) Pack(float closed)
    {
        const float rad = MathF.PI / 180f;
        float V(int i) => At(PackKeys, Joints + i, closed);
        return (new Vector3(V(0), V(1), V(2)) / 1000f, Quaternion.CreateFromYawPitchRoll(V(4) * rad, V(3) * rad, V(5) * rad));
    }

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
