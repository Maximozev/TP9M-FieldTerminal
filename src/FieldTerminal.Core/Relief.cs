using System;
using System.Collections.Generic;
using System.Numerics;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>A place on the front of the case where a drop can lie.</summary>
public readonly record struct CaseSpot(Vector3 At, Vector3 Normal, Vector2 Place);

/// <summary>What lies under a point of the net.</summary>
public enum Ground : byte { Nothing, Case, Glass }

/// <summary>
/// The front and the top face of a device as a net of points: columns from left to right, rows from the lower edge up over the front and then back over
/// the top face. Snow lies on this net. It is measured from the device's own mesh once, away from the game's thread.
/// </summary>
public sealed class Relief
{
    /// <summary>From one point to the next, in metres.</summary>
    public const float Cell = 0.0016f;
    /// <summary>So far below everything around it a point without snow lies, so that nothing of the net shows through.</summary>
    private const float Hidden = 0.0011f;
    private const int Top = 12, MostSpots = 210;

    /// <summary>How many rows are on the front. Those after them are on the top face.</summary>
    public int Front { get; }
    public int Columns { get; }
    public int Rows => Front + Top;
    public int Count => Columns * Rows;
    public float Left { get; }
    public float Bottom { get; }
    public Area Screen { get; }
    /// <summary>On the surface, and under it where the net hides without snow.</summary>
    public Vector3[] At { get; }
    public Vector3[] Low { get; }
    public Vector3[] Normal { get; }
    /// <summary>Its place in the picture of the case. Nothing on the glass.</summary>
    public Vector2[] Place { get; }
    public float GlassAt { get; }
    public Ground[] Kind { get; }
    /// <summary>0 to 1, changes from one centimetre to the next: where snow holds better. And from point to point.</summary>
    public float[] Rough { get; }
    public float[] Grain { get; }
    /// <summary>1, and more where thumbs and buttons are: snow is slow to stay there.</summary>
    public float[] Used { get; }
    public IReadOnlyList<CaseSpot> Spots { get; }

    /// <summary>Only the glass, for a device without a model.</summary>
    public static Relief Flat(DeviceUnit unit) => new([], [], default, unit);

    /// <param name="points">Eight numbers each: position, normal, place in the picture.</param>
    /// <param name="corners">Three for each triangle.</param>
    /// <param name="pivot">Where the mesh lies on the device.</param>
    public Relief(float[] points, int[] corners, Vector3 pivot, DeviceUnit unit)
    {
        Screen = unit.Screen;
        float left = -unit.Width / 2f, right = unit.Width / 2f, bottom = -unit.Height / 2f, top = unit.Height / 2f;
        for (int i = 0; i < points.Length; i += 8)
        {
            (left, right) = (MathF.Min(left, points[i] + pivot.X), MathF.Max(right, points[i] + pivot.X));
            (bottom, top) = (MathF.Min(bottom, points[i + 1] + pivot.Y), MathF.Max(top, points[i + 1] + pivot.Y));
        }
        (Left, Bottom, Columns, Front) = (left, bottom, (int)MathF.Ceiling((right - left) / Cell) + 1, (int)MathF.Ceiling((top - bottom) / Cell) + 1);
        (Place, GlassAt) = (new Vector2[Count], -unit.Front);
        (At, Low, Normal, Kind, Rough, Grain, Used) = (new Vector3[Count], new Vector3[Count], new Vector3[Count], new Ground[Count], new float[Count], new float[Count], new float[Count]);

        var random = new Random(11);
        for (int i = 0; i < Count; i++)
        {
            float x = i % Columns * Cell * 1000f, y = i / Columns * Cell * 1000f;
            (Used[i], Rough[i], Grain[i]) = (1f, Math.Clamp(0.5f + 1.5f * (0.65f * Noise(x / 13f, y / 13f, 1) + 0.35f * Noise(x / 5f, y / 5f, 2) - 0.5f), 0f, 1f), random.NextSingle());
        }
        Lay(points, corners, pivot);
        for (int i = 0; i < Front * Columns; i++)
        {
            float x = Left + i % Columns * Cell, y = Bottom + i / Columns * Cell;
            // The edge of the glass counts to the case, so that snow can lie in the corner between them.
            if (Screen.Covers(x, y, -0.0004f)) (Kind[i], At[i], Normal[i]) = (Ground.Glass, new Vector3(x, y, GlassAt), -Vector3.UnitZ);
            else foreach (Area busy in unit.Busy)
            {
                float beside = MathF.Max(0f, MathF.Max(MathF.Abs(x - busy.X) - busy.Width / 2f, MathF.Abs(y - busy.Y) - busy.Height / 2f));
                Used[i] = MathF.Max(Used[i], 1f + 2.6f * Math.Clamp(1f - beside / 0.007f, 0f, 1f));
            }
        }
        Sink();
        Spots = FindSpots(points, corners, pivot, unit);
    }

    /// <summary>Every triangle that faces the player, and every one that faces up, laid onto the net like onto a table.</summary>
    private void Lay(float[] points, int[] corners, Vector3 pivot)
    {
        for (int i = 0; i < Front * Columns; i++) At[i] = new Vector3(Left + i % Columns * Cell, Bottom + i / Columns * Cell, float.MaxValue);
        for (int i = Front * Columns; i < Count; i++) At[i] = new Vector3(Left + i % Columns * Cell, float.MinValue, -0.0108f + (i / Columns - Front) * 0.0021f);
        for (int c = 0; c + 2 < corners.Length; c += 3)
        {
            (Vector3 a, Vector3 na, Vector2 pa) = Point(corners[c]);
            (Vector3 b, Vector3 nb, Vector2 pb) = Point(corners[c + 1]);
            (Vector3 d, Vector3 nd, Vector2 pd) = Point(corners[c + 2]);
            Vector3 way = na + nb + nd;
            if (way.Z < -0.15f) Fill(a, b, d, na, nb, nd, pa, pb, pd, false);
            if (way.Y > 0.9f) Fill(a, b, d, na, nb, nd, pa, pb, pd, true);
        }

        (Vector3, Vector3, Vector2) Point(int i) { int k = i * 8; return (new Vector3(points[k], points[k + 1], points[k + 2]) + pivot, new Vector3(points[k + 3], points[k + 4], points[k + 5]), new Vector2(points[k + 6], points[k + 7])); }
    }

    private void Fill(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector2 pa, Vector2 pb, Vector2 pc, bool above)
    {
        // Seen from the front it is x and y, seen from above x and z.
        float V(Vector3 p) => above ? p.Z : p.Y;
        float first = above ? -0.0108f : Bottom, step = above ? 0.0021f : Cell, area = (b.X - a.X) * (V(c) - V(a)) - (c.X - a.X) * (V(b) - V(a));
        if (MathF.Abs(area) < 1e-12f) return;
        int left = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.X, MathF.Min(b.X, c.X)) - Left) / Cell)), right = Math.Min(Columns - 1, (int)MathF.Floor((MathF.Max(a.X, MathF.Max(b.X, c.X)) - Left) / Cell));
        int low = Math.Max(0, (int)MathF.Ceiling((MathF.Min(V(a), MathF.Min(V(b), V(c))) - first) / step)), high = Math.Min((above ? Top : Front) - 1, (int)MathF.Floor((MathF.Max(V(a), MathF.Max(V(b), V(c))) - first) / step));
        for (int row = low; row <= high; row++)
        for (int column = left; column <= right; column++)
        {
            float x = Left + column * Cell, y = first + row * step;
            float v = ((x - a.X) * (V(c) - V(a)) - (c.X - a.X) * (y - V(a))) / area, w = ((b.X - a.X) * (y - V(a)) - (x - a.X) * (V(b) - V(a))) / area, u = 1f - v - w;
            if (u < -0.001f || v < -0.001f || w < -0.001f) continue;
            int i = (above ? Front + row : row) * Columns + column;
            Vector3 at = a * u + b * v + c * w;
            if (above ? at.Y <= At[i].Y : at.Z >= At[i].Z) continue;
            (At[i], Normal[i], Kind[i]) = (at, Vector3.Normalize(na * u + nb * v + nc * w), Ground.Case);
            Place[i] = pa * u + pb * v + pc * w;
        }
    }

    /// <summary>Points beside the case go to its nearest edge, and all get their hidden place: under the lowest of those around them.</summary>
    private void Sink()
    {
        const float missing = 0.05f;
        bool Is(int i) => MathF.Abs(At[i].Z) < missing && MathF.Abs(At[i].Y) < 1f;
        for (int row = 0; row < Rows; row++)
        for (int column = 0; column < Columns; column++)
        {
            int i = row * Columns + column;
            if (Is(i)) continue;
            Kind[i] = Ground.Nothing;
            Normal[i] = row < Front ? -Vector3.UnitZ : Vector3.UnitY;
        }
        // Not one after the other in the same list: a point moved to an edge is no edge itself.
        var known = new bool[Count];
        for (int i = 0; i < Count; i++) known[i] = Is(i);
        for (int i = 0; i < Count; i++)
        {
            if (known[i]) continue;
            int row = i / Columns, column = i % Columns, first = row < Front ? 0 : Front, last = row < Front ? Front : Rows, best = -1;
            for (int far = 1; far < Rows && best < 0; far++)
                best = row + far < last && known[i + far * Columns] ? i + far * Columns : row - far >= first && known[i - far * Columns] ? i - far * Columns : -1;
            for (int far = 1; far < Columns && best < 0; far++)
                best = column + far < Columns && known[i + far] ? i + far : column - far >= 0 && known[i - far] ? i - far : -1;
            At[i] = best >= 0 ? At[best] : new Vector3(Math.Clamp(At[i].X, Screen.X - Screen.Width / 2f, Screen.X + Screen.Width / 2f), Screen.Y, 0f);
        }
        // Snow fills a corner first: between the glass and its frame it starts half way up.
        var fill = new float[Front * Columns];
        for (int i = 0; i < fill.Length; i++)
        {
            int row = i / Columns, column = i % Columns;
            fill[i] = At[i].Z;
            if (column > 0 && column + 1 < Columns) fill[i] = MathF.Min(fill[i], (At[i - 1].Z + At[i + 1].Z) / 2f);
            if (row > 0 && row + 1 < Front) fill[i] = MathF.Min(fill[i], (At[i - Columns].Z + At[i + Columns].Z) / 2f);
        }
        for (int i = 0; i < Count; i++)
        {
            int row = i / Columns, column = i % Columns;
            bool front = row < Front;
            float low = front ? At[i].Z : At[i].Y;
            for (int r = Math.Max(front ? 0 : Front, row - 1); r <= Math.Min(front ? Front - 1 : Rows - 1, row + 1); r++)
            for (int c = Math.Max(0, column - 1); c <= Math.Min(Columns - 1, column + 1); c++)
                low = front ? MathF.Max(low, At[r * Columns + c].Z) : MathF.Min(low, At[r * Columns + c].Y);
            Low[i] = front ? At[i] with { Z = MathF.Min(low, At[i].Z + 0.004f) + Hidden } : At[i] with { Y = MathF.Max(low, At[i].Y - 0.004f) - Hidden };
        }
        for (int i = 0; i < fill.Length; i++) if (Kind[i] != Ground.Nothing) At[i] = At[i] with { Z = MathF.Max(fill[i], At[i].Z - 0.0012f) };
    }

    /// <summary>The point of the net on the front that is nearest to a place, or -1 beside it.</summary>
    public int Nearest(float x, float y)
    {
        int column = (int)MathF.Round((x - Left) / Cell), row = (int)MathF.Round((y - Bottom) / Cell);
        return column < 0 || row < 0 || column >= Columns || row >= Front ? -1 : row * Columns + column;
    }

    /// <summary>The triangles between the points, clockwise from outside. Where there is no case there are none.</summary>
    public int[] Corners()
    {
        var corners = new List<int>((Columns - 1) * (Rows - 1) * 6);
        for (int row = 0; row < Rows - 1; row++)
        for (int column = 0; column < Columns - 1; column++)
        {
            int at = row * Columns + column, above = at + Columns;
            Add(at, above, above + 1);
            Add(at, above + 1, at + 1);
        }
        return corners.ToArray();

        void Add(int a, int b, int c)
        {
            if (Kind[a] == Ground.Nothing && Kind[b] == Ground.Nothing && Kind[c] == Ground.Nothing || Far(a, b) || Far(b, c) || Far(c, a)) return;
            corners.Add(a);
            corners.Add(b);
            corners.Add(c);
        }

        bool Far(int a, int b) => Vector3.DistanceSquared(At[a], At[b]) > 9f * Cell * Cell;
    }

    /// <summary>Spread over the front by its area. Not where the screen or the buttons are.</summary>
    private static List<CaseSpot> FindSpots(float[] points, int[] corners, Vector3 pivot, DeviceUnit unit)
    {
        var random = new Random(7);
        var front = new List<(int First, float Until)>();
        var spots = new List<CaseSpot>();
        float area = 0f;
        Vector3 At(int i) => new(points[i * 8], points[i * 8 + 1], points[i * 8 + 2]);
        Vector3 Normal(int i) => new(points[i * 8 + 3], points[i * 8 + 4], points[i * 8 + 5]);
        Vector2 Place(int i) => new(points[i * 8 + 6], points[i * 8 + 7]);
        for (int i = 0; i + 2 < corners.Length; i += 3)
        {
            Vector3 a = At(corners[i]), b = At(corners[i + 1]), c = At(corners[i + 2]);
            if ((Normal(corners[i]) + Normal(corners[i + 1]) + Normal(corners[i + 2])).Z > -2.1f) continue;
            front.Add((i, area += Vector3.Cross(b - a, c - a).Length()));
        }
        for (int tries = 0; tries < 4000 && spots.Count < MostSpots && front.Count > 0; tries++)
        {
            float pick = random.NextSingle() * area, u = random.NextSingle(), v = random.NextSingle() * (1f - u), w = 1f - u - v;
            int low = 0, high = front.Count - 1;
            while (low < high) { int middle = (low + high) / 2; if (front[middle].Until < pick) low = middle + 1; else high = middle; }
            int i = front[low].First, a = corners[i], b = corners[i + 1], c = corners[i + 2];
            Vector3 spot = At(a) * u + At(b) * v + At(c) * w + pivot;
            bool free = !unit.Screen.Covers(spot.X, spot.Y, 0.002f);
            foreach (Area busy in unit.Busy) free &= !busy.Covers(spot.X, spot.Y);
            foreach (CaseSpot s in spots) free &= (s.At - spot).LengthSquared() > 0.0000085f;
            if (free) spots.Add(new CaseSpot(spot, Vector3.Normalize(Normal(a) * u + Normal(b) * v + Normal(c) * w), Place(a) * u + Place(b) * v + Place(c) * w));
        }
        return spots;
    }

    /// <summary>Soft hills between 0 and 1.</summary>
    internal static float Noise(float x, float y, int seed)
    {
        int left = (int)MathF.Floor(x), low = (int)MathF.Floor(y);
        float u = x - left, v = y - low;
        (u, v) = (u * u * (3f - 2f * u), v * v * (3f - 2f * v));
        return (Corner(left, low) * (1f - u) + Corner(left + 1, low) * u) * (1f - v) + (Corner(left, low + 1) * (1f - u) + Corner(left + 1, low + 1) * u) * v;

        float Corner(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }
    }
}
