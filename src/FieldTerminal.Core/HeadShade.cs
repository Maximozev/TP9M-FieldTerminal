using System;
using System.Collections.Generic;
using System.Numerics;

namespace FieldTerminal.Core;

/// <summary>The player as the glass sees him: head, neck, shoulders and chest, in metres and in the directions of the glass.</summary>
/// <param name="Eye">Where the picture is seen from.</param>
/// <param name="Head">The middle of the head, behind the eyes.</param>
/// <param name="Shoulders">Between the shoulders.</param>
/// <param name="Chest">The middle of the chest.</param>
/// <param name="Side">To the player's right, length 1.</param>
public readonly record struct Onlooker(Vector3 Eye, Vector3 Head, Vector3 Shoulders, Vector3 Chest, Vector3 Side);

/// <summary>
/// The sky on the glass is a picture without the player in it, so the sun shone in it even through his own head. This finds
/// where on the glass a mirror would show him instead, and whether he hides the sun there. Everywhere else he
/// is a shape that can be seen through: with ray-traced reflections the glass shows the whole world behind him, and he would be a black hole in it.
/// </summary>
/// <param name="points">Places on the glass, in metres.</param>
/// <param name="normals">Which way it faces there, length 1.</param>
public sealed class HeadShade(IReadOnlyList<Vector3> points, IReadOnlyList<Vector3> normals)
{
    private const float HeadWide = 0.105f, NeckWide = 0.065f, ShoulderWide = 0.09f, ShoulderHalf = 0.16f, ChestWide = 0.15f, ChestHalf = 0.10f;
    private const float Edge = 0.03f; // how far the soft edge reaches to both sides
    // The sun counts at every point that mirrors nearly at it: the points lie a few degrees apart.
    private const float Near = 0.09f, Enough = 0.25f; // radians; the sum of all points from which on the sun is on the glass

    /// <summary>How much of the world behind him he hides.</summary>
    public const float Body = 0.5f;
    // Around the sun's own place in the mirror he is solid, then he fades to that. Radians.
    private const float Solid = 0.06f, Gone = 0.17f;

    private readonly float[] _covers = new float[points.Count];

    /// <summary>For each point how dark the player makes it, 0 to 1.</summary>
    public IReadOnlyList<float> Covers => _covers;

    /// <param name="sun">The way to the sun or the moon, length 1.</param>
    /// <param name="shines">0 to 1: how much of it reaches the player. Behind a wall or clouds there is nothing to hide.</param>
    /// <returns>0 to 1: how much of the sun's picture on the glass is behind the player. 0 when it is not on the glass at all.</returns>
    public float Update(in Onlooker who, Vector3 sun, float shines = 1f)
    {
        float all = 0f, hidden = 0f;
        for (int i = 0; i < _covers.Length; i++)
        {
            Vector3 at = points[i], way = Mirrored(at, normals[i], who.Eye);
            float cover = Cover(at, way, who);
            _covers[i] = cover * (Body + (1f - Body) * shines * Beside(Vector3.Dot(way, sun)));
            float off = 2f * (1f - Vector3.Dot(way, sun)) / (Near * Near); // the angle between them, squared
            if (off > 9f) continue;
            float weight = MathF.Exp(-off);
            all += weight;
            hidden += weight * cover;
        }
        // The points around it count too, and some of them are already past the edge of the head: a little more, or a rest of the sun stays.
        return Math.Min(1f, 1.2f * hidden / (all + 0.05f)) * Math.Min(1f, all / Enough);
    }

    /// <summary>1 where the glass mirrors the sun, 0 where it is far from it.</summary>
    /// <param name="same">Of the two directions, 1 when they are the same.</param>
    private static float Beside(float same)
    {
        float t = Math.Clamp((Gone - MathF.Acos(Math.Clamp(same, -1f, 1f))) / (Gone - Solid), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>Which way the eye looks on from a mirror.</summary>
    public static Vector3 Mirrored(Vector3 at, Vector3 normal, Vector3 eye)
    {
        Vector3 back = Vector3.Normalize(eye - at);
        return 2f * Vector3.Dot(back, normal) * normal - back;
    }

    /// <summary>How much of the player lies on a line that starts at the glass, 0 to 1.</summary>
    public static float Cover(Vector3 from, Vector3 way, in Onlooker who)
    {
        float free = Free(from, way, who.Head, who.Head, HeadWide);
        if (free > 0f) free *= Free(from, way, who.Head, who.Shoulders, NeckWide);
        if (free > 0f) free *= Free(from, way, who.Shoulders - who.Side * ShoulderHalf, who.Shoulders + who.Side * ShoulderHalf, ShoulderWide);
        if (free > 0f) free *= Free(from, way, who.Chest - who.Side * ChestHalf, who.Chest + who.Side * ChestHalf, ChestWide);
        return 1f - free;
    }

    private static float Free(Vector3 from, Vector3 way, Vector3 a, Vector3 b, float wide)
    {
        float t = Math.Clamp((Distance(from, way, a, b) - wide + Edge) / (2f * Edge), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>The smallest distance between a line that starts somewhere (way: length 1) and a rod from a to b.</summary>
    public static float Distance(Vector3 from, Vector3 way, Vector3 a, Vector3 b)
    {
        Vector3 rod = b - a, to = a - from;
        float length = Vector3.Dot(rod, rod), along = Vector3.Dot(rod, way), slant = length - along * along, s = 0f;
        if (slant > 1E-8f) s = Math.Clamp((along * Vector3.Dot(to, way) - Vector3.Dot(to, rod)) / slant, 0f, 1f);
        float t = Vector3.Dot(to + rod * s, way);
        if (t < 0f)
        {
            t = 0f; // the rod's nearest place is behind the start
            if (length > 1E-8f) s = Math.Clamp(-Vector3.Dot(to, rod) / length, 0f, 1f);
        }
        return (to + rod * s - way * t).Length();
    }
}
