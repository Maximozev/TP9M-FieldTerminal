using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

/// <summary>
/// The tablet is only there from the moment the hand takes it off the belt. Looking down, the belt is in full view,
/// and the tablet appeared out of nothing. So the further down the view goes, the further back the belt place moves
/// around the hip, just far enough to stay below the picture.
/// </summary>
public static class BeltReach
{
    private const float Margin = 8f;     // degrees below the edge of the picture; also covers leaning
    private const float Antenna = 0.06f; // what stands out above the case, in metres
    private const float Outward = 0.13f; // past the side of the body, and not through it

    /// <summary>How many degrees below straight ahead the tablet's highest point is.</summary>
    public static float TopAngle(Pose belt, float width, float height, float depth)
    {
        float least = 180f;
        foreach (var (_, y, z) in Corners(belt, width, height, depth)) least = Math.Min(least, Angle(y, z));
        return least;
    }

    /// <summary>Degrees to turn the belt place back around the eyes. 0 while it is out of view anyway.</summary>
    /// <param name="lookDown">How far down the player looks, in degrees.</param>
    /// <param name="view">The height of the picture, in degrees.</param>
    public static float Turn(float topAngle, float lookDown, float view) => Math.Max(0f, lookDown + view / 2f + Margin - topAngle);

    /// <summary>Metres to the left that go with this turn.</summary>
    public static float Aside(float turn)
    {
        float t = Math.Clamp(turn / 50f, 0f, 1f);
        return Outward * t * t * (3f - 2f * t);
    }

    public static float Angle(float y, float z) => (float)(Math.Atan2(-y, z) * 180.0 / Math.PI);

    /// <summary>The corners of the case with its antenna, from the eyes.</summary>
    public static IEnumerable<(float X, float Y, float Z)> Corners(Pose pose, float width, float height, float depth)
    {
        foreach (float x in new[] { -width / 2f, width / 2f })
            foreach (float y in new[] { -height / 2f, height / 2f + Antenna })
                foreach (float z in new[] { -depth / 2f, depth / 2f })
                {
                    // The game's order: roll, then pitch, then yaw.
                    var (sr, cr) = Turned(pose.Roll);
                    var (sp, cp) = Turned(pose.Pitch);
                    var (sy, cy) = Turned(pose.Yaw);
                    float x1 = x * cr - y * sr, y1 = x * sr + y * cr;
                    float y2 = y1 * cp - z * sp, z2 = y1 * sp + z * cp;
                    yield return (pose.X + x1 * cy + z2 * sy, pose.Y + y2, pose.Z - x1 * sy + z2 * cy);
                }
    }

    private static (float, float) Turned(float degrees)
    {
        double a = degrees * Math.PI / 180.0;
        return ((float)Math.Sin(a), (float)Math.Cos(a));
    }
}
