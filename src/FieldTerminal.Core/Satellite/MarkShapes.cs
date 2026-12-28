using System;

namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

public enum MarkShape { Solid, Arrow, Person, Hostile, Boss, Dot, Cross, Exit, ExitShut, Transit, Drop, Car, Gem, Crate, Quest, QuestItem, Lock, Lever, Mine, Scope, Burst, Edge, Up, Down, Ring }

/// <summary>
/// The signs on the map, all in one picture that is worked out from circles, boxes and corners. White, to be coloured when drawn; each a
/// second time a little wider, for the dark edge that keeps it apart from the photograph under it.
/// </summary>
public static class MarkShapes
{
    public const int Cell = 64, Across = 8, Size = Cell * Across;
    /// <summary>How much of its cell a sign fills. The rest is for the edge around it.</summary>
    public const float Fill = 0.70f;
    private const float Rim = 0.17f;

    /// <summary>The cell of a sign, from the lower left.</summary>
    public static (float U, float V, float Size) Place(MarkShape shape, bool rim)
    {
        int cell = (int)shape * 2 + (rim ? 1 : 0);
        const float one = 1f / Across;
        // Lines are drawn with the middle of a full cell, so that nothing at its border gets in.
        return shape == MarkShape.Solid ? (one * 0.5f, one * 0.5f, 0f) : (cell % Across * one, cell / Across * one, one);
    }

    /// <summary>White with transparency, four bytes a pixel, lowest line first. After it the same at half the size, and so on down to one pixel.</summary>
    public static byte[] Draw()
    {
        int whole = 0;
        for (int size = Size; size > 0; size /= 2) whole += size * size * 4;
        var all = new byte[whole];
        foreach (MarkShape shape in Enum.GetValues<MarkShape>())
            for (int rim = 0; rim < 2; rim++)
            {
                int cell = (int)shape * 2 + rim, left = cell % Across * Cell, low = cell / Across * Cell;
                for (int y = 0; y < Cell; y++)
                    for (int x = 0; x < Cell; x++)
                    {
                        const float unit = 2f / (Cell * Fill);
                        float px = (x + 0.5f - Cell / 2f) * unit, py = (y + 0.5f - Cell / 2f) * unit;
                        float away = shape == MarkShape.Solid ? -1f : Far(shape, px, py) - (rim == 1 ? Rim : 0f);
                        int o = ((low + y) * Size + left + x) * 4;
                        all[o] = all[o + 1] = all[o + 2] = 255;
                        all[o + 3] = (byte)(255f * Math.Clamp(0.5f - away / unit / 1.5f, 0f, 1f));
                    }
            }
        for (int size = Size, from = 0; size > 1; size /= 2)
        {
            int to = from + size * size * 4, half = size / 2;
            for (int y = 0; y < half; y++)
                for (int x = 0; x < half; x++)
                {
                    int a = from + (2 * y * size + 2 * x) * 4 + 3, o = to + (y * half + x) * 4;
                    all[o] = all[o + 1] = all[o + 2] = 255;
                    all[o + 3] = (byte)(all[a] + all[a + 4] + all[a + size * 4] + all[a + size * 4 + 4] + 2 >> 2);
                }
            from = to;
        }
        return all;
    }

    // How far a point is from the sign, less than zero inside of it. A sign reaches from -1 to 1, with up being up.
    private static float Far(MarkShape shape, float x, float y) => shape switch
    {
        MarkShape.Arrow => Poly(x, y, 0f, 1f, 0.72f, -0.85f, 0f, -0.45f, -0.72f, -0.85f),
        // Somebody, with the way they look.
        MarkShape.Person => MathF.Min(Round(x, y + 0.18f, 0.66f), Poly(x, y, 0f, 1f, 0.42f, 0.36f, -0.42f, 0.36f)),
        MarkShape.Hostile => Poly(x, y, 0f, 1f, 0.80f, -0.15f, 0.44f, -0.80f, -0.44f, -0.80f, -0.80f, -0.15f),
        MarkShape.Boss => MathF.Max(Poly(x, y, 0f, 1f, 0.34f, 0.42f, 0.95f, 0.42f, 0.55f, -0.10f, 0.72f, -0.80f, 0f, -0.42f, -0.72f, -0.80f, -0.55f, -0.10f, -0.95f, 0.42f, -0.34f, 0.42f) - 0.05f, -Round(x, y, 0.20f)),
        MarkShape.Dot => Round(x, y, 0.62f),
        MarkShape.Cross => MathF.Min(Line(x, y, -0.6f, -0.6f, 0.6f, 0.6f), Line(x, y, -0.6f, 0.6f, 0.6f, -0.6f)) - 0.20f,
        // A door with an arrow going out.
        MarkShape.Exit => MathF.Max(Box(x, y, 0.92f, 0.92f) - 0.08f, -MathF.Min(Line(x, y, -0.55f, 0f, 0.30f, 0f) - 0.13f, Poly(x, y, 0.66f, 0f, 0.12f, 0.50f, 0.12f, -0.50f))),
        MarkShape.ExitShut => MathF.Max(Box(x, y, 0.80f, 0.80f) - 0.08f, -Box(x, y, 0.52f, 0.52f)),
        MarkShape.Transit => MathF.Min(Angle(x, y, -0.62f), Angle(x, y, 0.12f)) - 0.15f,
        MarkShape.Drop => MathF.Min(MathF.Max(Round(x, y - 0.12f, 0.86f), 0.22f - y), MathF.Min(Box(x, y + 0.62f, 0.34f, 0.32f), MathF.Min(Line(x, y, -0.74f, 0.2f, 0f, -0.4f), Line(x, y, 0.74f, 0.2f, 0f, -0.4f)) - 0.06f)),
        MarkShape.Car => MathF.Min(Box(x, y + 0.12f, 0.92f, 0.34f) - 0.06f, MathF.Min(Box(x + 0.1f, y - 0.42f, 0.5f, 0.24f), MathF.Min(Round(x + 0.5f, y + 0.55f, 0.27f), Round(x - 0.5f, y + 0.55f, 0.27f)))),
        MarkShape.Gem => Poly(x, y, 0f, 0.80f, 0.70f, 0f, 0f, -0.80f, -0.70f, 0f),
        MarkShape.Crate => MathF.Max(Box(x, y, 0.70f, 0.58f) - 0.05f, -(Line(x, y, -0.75f, 0.14f, 0.75f, 0.14f) - 0.08f)),
        MarkShape.Quest => MathF.Min(MathF.Max(Round(x, y, 0.95f), -Round(x, y, 0.72f)), MathF.Min(Line(x, y, 0f, 0.44f, 0f, 0f) - 0.15f, Round(x, y + 0.42f, 0.16f))),
        MarkShape.QuestItem => MathF.Max(Poly(x, y, 0f, 1f, 0.92f, 0f, 0f, -1f, -0.92f, 0f), -MathF.Min(Line(x, y, 0f, 0.42f, 0f, 0f) - 0.13f, Round(x, y + 0.38f, 0.14f))),
        MarkShape.Lock => MathF.Min(Box(x, y + 0.32f, 0.62f, 0.44f) - 0.06f, MathF.Max(MathF.Abs(Round(x, y - 0.22f, 0.40f)) - 0.12f, 0.1f - y)),
        MarkShape.Lever => Poly(x, y, 0.22f, 1f, -0.58f, -0.10f, -0.08f, -0.10f, -0.22f, -1f, 0.58f, 0.14f, 0.08f, 0.14f),
        MarkShape.Mine => MathF.Max(Poly(x, y, 0f, 0.92f, 0.98f, -0.76f, -0.98f, -0.76f), -MathF.Min(Line(x, y, 0f, 0.28f, 0f, -0.18f) - 0.11f, Round(x, y + 0.50f, 0.12f))),
        MarkShape.Scope => MathF.Min(MathF.Abs(Round(x, y, 0.62f)) - 0.11f, MathF.Min(MathF.Max(MathF.Min(Line(x, y, -1f, 0f, 1f, 0f), Line(x, y, 0f, -1f, 0f, 1f)) - 0.09f, -Round(x, y, 0.36f)), Round(x, y, 0.13f))),
        MarkShape.Burst => MathF.Min(MathF.Min(Line(x, y, -0.9f, 0f, 0.9f, 0f), Line(x, y, 0f, -0.9f, 0f, 0.9f)), MathF.Min(Line(x, y, -0.6f, -0.6f, 0.6f, 0.6f), Line(x, y, -0.6f, 0.6f, 0.6f, -0.6f))) - 0.12f,
        MarkShape.Edge => Poly(x, y, 0f, 0.80f, 0.80f, -0.40f, 0f, -0.05f, -0.80f, -0.40f),
        MarkShape.Up => Poly(x, y, 0f, 0.8f, 0.9f, -0.6f, -0.9f, -0.6f),
        MarkShape.Down => Poly(x, -y, 0f, 0.8f, 0.9f, -0.6f, -0.9f, -0.6f),
        MarkShape.Ring => MathF.Abs(Round(x, y, 0.88f)) - 0.08f,
        _ => 1f,
    };

    private static float Round(float x, float y, float r) => MathF.Sqrt(x * x + y * y) - r;
    private static float Angle(float x, float y, float at) => MathF.Min(Line(x, y, at, 0.66f, at + 0.5f, 0f), Line(x, y, at, -0.66f, at + 0.5f, 0f));

    private static float Box(float x, float y, float w, float h)
    {
        float dx = MathF.Abs(x) - w, dy = MathF.Abs(y) - h, ox = MathF.Max(dx, 0f), oy = MathF.Max(dy, 0f);
        return MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(dx, dy), 0f);
    }

    private static float Line(float x, float y, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay, part = Math.Clamp(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0f, 1f);
        return Round(x - ax - dx * part, y - ay - dy * part, 0f);
    }

    private static float Poly(float x, float y, params float[] p)
    {
        float least = float.MaxValue;
        bool inside = false;
        for (int i = 0, last = p.Length - 2; i < p.Length; last = i, i += 2)
        {
            least = MathF.Min(least, Line(x, y, p[last], p[last + 1], p[i], p[i + 1]));
            if (p[i + 1] > y != p[last + 1] > y && x < (p[last] - p[i]) * (y - p[i + 1]) / (p[last + 1] - p[i + 1]) + p[i]) inside = !inside;
        }
        return inside ? -least : least;
    }
}
