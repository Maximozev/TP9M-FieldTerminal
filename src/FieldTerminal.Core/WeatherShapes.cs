using System;
using System.Numerics;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>What one mesh of the weather is made of, as plain numbers.</summary>
public abstract class Shapes
{
    protected Shapes(int points)
    {
        (At, Normals, Places) = (new Vector3[points], new Vector3[points], new Vector2[points]);
        for (int i = 0; i < points; i++) Normals[i] = -Vector3.UnitZ;
    }

    public Vector3[] At { get; }
    public Vector3[] Normals { get; }
    public Vector2[] Places { get; }
    /// <summary>How many can be seen.</summary>
    public int Count { get; protected set; }
    /// <summary>Something is different since this was last set to false.</summary>
    public bool Changed { get; set; }
    /// <summary>Three for each triangle, clockwise as the player sees it.</summary>
    public abstract int[] Corners();
}

/// <summary>
/// Many small shapes of the same build for one mesh: drops, flakes, glints. Each has a middle and one or two rings around it. Only plain numbers, so that
/// the tests can look at what the game will draw: seen from outside the corners go clockwise, or the graphics card leaves the shape out.
/// </summary>
/// <param name="most">So many shapes.</param>
/// <param name="around">Points in a ring.</param>
/// <param name="rings">1 to 3. Only drops have 3.</param>
public sealed class ShapeList(int most, int around, int rings) : Shapes(Math.Max(1, most) * (1 + rings * around))
{
    private readonly Vector2[] _ring = MakeRing(around);
    private readonly float[] _outline = MakeOutlines(around);
    // From the inside to the outside, for a drop with 1, 2 or 3 rings: how wide each is, how high, how far it looks into the picture, and which way it faces.
    private readonly (float Wide, float Rise, float Shows, float Cos, float Sin)[] _dome = rings switch
    {
        1 => [(1f, 0f, 1f, 0.4085f, 0.9128f)],
        2 => [(0.62f, 0.72f, 0.35f, 0.8525f, 0.5227f), (1f, 0f, 1f, 0.4085f, 0.9128f)],
        _ => [(0.42f, 0.90f, 0.15f, 0.9211f, 0.3894f), (0.78f, 0.55f, 0.52f, 0.6675f, 0.7446f), (1f, 0f, 1f, 0.3624f, 0.9320f)],
    };
    private readonly bool[] _shown = new bool[Math.Max(1, most)];

    public int Each => 1 + rings * around;

    private static Vector2[] MakeRing(int around)
    {
        var ring = new Vector2[around];
        for (int k = 0; k < around; k++) ring[k] = new Vector2(MathF.Cos(k * 2f * MathF.PI / around), MathF.Sin(k * 2f * MathF.PI / around));
        return ring;
    }

    private const int Outlines = 24;

    /// <summary>No drop on glass is a true circle: some outlines to choose from, each as large as the circle.</summary>
    private static float[] MakeOutlines(int around)
    {
        var all = new float[Outlines * around];
        for (int o = 0; o < Outlines; o++)
        for (int k = 0; k < around; k++)
        {
            float a = k * 2f * MathF.PI / around;
            all[o * around + k] = 0.055f * MathF.Sin(2f * a + o * 2.4f) + 0.040f * MathF.Sin(3f * a + o * 4.1f) + 0.022f * MathF.Sin(5f * a + o * 1.7f);
        }
        return all;
    }

    public override int[] Corners()
    {
        var corners = new int[_shown.Length * around * (rings * 6 - 3)];
        for (int b = 0, i = 0; b < _shown.Length; b++)
        for (int k = 0; k < around; k++)
        {
            int first = b * Each, inner = first + 1 + k, next = first + 1 + (k + 1) % around;
            (corners[i++], corners[i++], corners[i++]) = (first, next, inner);
            for (int ring = 1; ring < rings; ring++, inner += around, next += around)
            {
                (corners[i++], corners[i++], corners[i++]) = (inner, next, next + around);
                (corners[i++], corners[i++], corners[i++]) = (inner, next + around, inner + around);
            }
        }
        return corners;
    }

    /// <summary>A drop.</summary>
    /// <param name="tall">Longer than wide, while it runs.</param>
    /// <param name="tail">Where its thin end points while it runs, on the glass.</param>
    /// <param name="high">Its height as a part of its radius.</param>
    /// <param name="place">The place of its middle in the picture.</param>
    /// <param name="perMetre">How much of the picture a metre is.</param>
    /// <param name="lens">How far from its middle it shows the picture, turned upside down.</param>
    /// <param name="turn">From 0 to 1, its own: which outline it has.</param>
    /// <param name="uneven">How far that is from a circle: 1 at rest, more while it splashes, 0 a circle.</param>
    public void Dome(int shape, Vector3 at, Vector3 normal, float radius, float tall, float high, Vector2 tail, Vector2 place, Vector2 perMetre, float lens, float turn = 0f, float uneven = 0f)
    {
        if (!Begin(shape, radius)) return;
        (Vector3 right, Vector3 up) = Sides(normal);
        int i = shape * Each;
        Write(i++, at + normal * (radius * high), normal, place);
        int outline = Math.Clamp((int)(turn * Outlines), 0, Outlines - 1) * around;
        foreach ((float part, float rise, float looks, float cos, float sin) in _dome)
        {
            float shows = -looks * lens;
            for (int k = 0; k < around; k++)
            {
                // Laid out along the way it runs, so that its thin end always has a corner of its own.
                (float along, float across) = (_ring[k].X, -_ring[k].Y);
                Vector2 way = tail * along + new Vector2(tail.Y, -tail.X) * across;
                float wide = part * (1f + uneven * _outline[outline + k]);
                // Heavy at the bottom, thin at the top.
                if (along > 0f) (along, across) = (along * (1f + 2f * (tall - 1f) * along), across * (1f - 0.35f * (tall - 1f) * along));
                float x = along * tail.X + across * tail.Y, y = along * tail.Y - across * tail.X;
                Write(i++, at + (right * x + up * y) * (radius * wide) + normal * (radius * high * rise), normal * cos + (right * way.X + up * way.Y) * sin, place + way * perMetre * (radius * shows));
            }
        }
    }

    /// <summary>A flake: crystals that hang together, frayed all around. A high one is a lump of snow, and rounder.</summary>
    /// <param name="turn">From 0 to 1, its own: no two look the same.</param>
    /// <param name="high">Its height as a part of its radius.</param>
    public void Flake(int shape, Vector3 at, Vector3 normal, float radius, float turn, float high = 0.35f)
    {
        if (!Begin(shape, radius)) return;
        (Vector3 right, Vector3 up) = Sides(normal);
        int i = shape * Each;
        bool lump = high > 0.5f;
        var place = new Vector2(at.X * SnowCover.Grains + turn, at.Y * SnowCover.Grains);
        Write(i++, at + normal * (radius * high), normal, place);
        for (int ring = 2 - rings; ring < 2; ring++)
            for (int k = 0; k < around; k++)
            {
                float rough = Rough(k + ring * around, turn);
                Vector3 side = right * _ring[k].X + up * _ring[k].Y;
                float wide = radius * (ring == 0 ? 0.40f + 0.2f * rough : lump ? 0.68f + 0.30f * rough : 0.60f + 0.46f * rough);
                Write(i++, at + side * wide + normal * (ring == 0 ? radius * high * (lump ? 0.5f + 0.6f * rough : 0.80f + 0.08f * rough) : 0f), Vector3.Normalize(normal + side * (ring == 0 ? lump ? 0.5f * rough : 0.12f : 0.7f)), place + _ring[k] * (wide * SnowCover.Grains));
            }
    }

    /// <summary>A film of water, long and thin, with round ends. It shows the page a little out of its place.</summary>
    /// <param name="way">Which way it lies on the glass, of length 1.</param>
    /// <param name="round">1: it bends the light as it does when it is fresh. 0: flat, so nothing of it can be seen on the glass.</param>
    public void Film(int shape, Vector3 at, Vector2 way, float halfLong, float halfWide, float high, Vector2 place, Vector2 perMetre, float lens, float round = 1f)
    {
        if (!Begin(shape, halfWide)) return;
        int i = shape * Each;
        var lies = new Vector3(way, 0f);
        var across = new Vector3(-way.Y, way.X, 0f);
        Write(i++, at - Vector3.UnitZ * high, -Vector3.UnitZ, place);
        for (int ring = 2 - rings; ring < 2; ring++)
        {
            float wide = ring == 0 ? 0.55f : 1f, bent = (ring == 0 ? 0.22f : 0.50f) * round, body = halfLong - halfWide;
            foreach (Vector2 r in _ring)
            {
                // Two half circles, and what is between them.
                float along = MathF.Max(0f, body) * Math.Clamp(3f * r.X, -1f, 1f) + r.X * halfWide * wide, aside = r.Y * halfWide * wide;
                Vector3 off = lies * along + across * aside, lean = lies * (r.X * 0.4f) + across * r.Y;
                Write(i++, at + off - Vector3.UnitZ * (ring == 0 ? 0.75f * high : 0f), Vector3.Normalize(lean * bent - Vector3.UnitZ), place + (new Vector2(off.X, off.Y) - new Vector2(across.X, across.Y) * (aside * lens * round)) * perMetre);
            }
        }
    }

    /// <summary>A flat spot, all of one place in the picture.</summary>
    public void Spot(int shape, Vector3 at, Vector3 normal, float wide, float high, Vector2 place)
    {
        if (!Begin(shape, wide)) return;
        (Vector3 right, Vector3 up) = Sides(normal);
        int i = shape * Each;
        Write(i++, at, normal, place);
        for (int ring = 2 - rings; ring < 2; ring++)
            foreach (Vector2 way in _ring) Write(i++, at + (right * (way.X * wide) + up * (way.Y * high)) * (ring == 0 ? 0.6f : 1f), normal, place);
    }

    /// <summary>From 0 to 1, always the same for the same corner of the same flake.</summary>
    private static float Rough(int corner, float turn)
    {
        float far = MathF.Sin(corner * 12.99f + turn * 78.23f) * 437.58f;
        return far - MathF.Floor(far);
    }

    /// <summary>To the right and up as the player sees it who looks at the surface.</summary>
    private static (Vector3 Right, Vector3 Up) Sides(Vector3 normal)
    {
        Vector3 up = Vector3.UnitY - normal * normal.Y;
        up = up.LengthSquared() < 1e-6f ? Vector3.UnitZ : Vector3.Normalize(up);
        return (Vector3.Cross(normal, up), up);
    }

    /// <summary>False: there is nothing to draw, and it is taken away if it was there.</summary>
    private bool Begin(int shape, float radius)
    {
        bool shown = radius > 0.00005f;
        if (!shown && !_shown[shape]) return false;
        Changed = true;
        if (shown != _shown[shape]) { _shown[shape] = shown; Count += shown ? 1 : -1; }
        if (!shown) Array.Clear(At, shape * Each, Each);
        return shown;
    }

    public void Hide(int shape) => Begin(shape, 0f);

    private void Write(int i, Vector3 at, Vector3 normal, Vector2 place) => (At[i], Normals[i], Places[i]) = (at, normal, place);
}
