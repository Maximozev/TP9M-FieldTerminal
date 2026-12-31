using System.Numerics;
using FieldTerminal.Core;

/// <summary>The player's own head between the sun and the glass.</summary>
internal static class ShadeTests
{
    private static void Near(float expected, float actual, float within = 0.001f)
    {
        if (float.IsNaN(actual) || Math.Abs(expected - actual) > within) throw new Exception($"expected {expected}, got {actual}");
    }

    private static void True(bool value, string what) { if (!value) throw new Exception($"not true: {what}"); }

    /// <summary>A glass of 11 by 7 cm that bulges by 5 degrees, as in the game. It faces back, to the player.</summary>
    private static HeadShade Glass()
    {
        List<Vector3> points = [], normals = [];
        for (int y = 0; y <= 6; y++)
        for (int x = 0; x <= 10; x++)
        {
            float right = x / 10f - 0.5f, up = y / 6f - 0.5f, turn = MathF.PI / 18f;
            points.Add(new(right * 0.11f, up * 0.07f, 0f));
            normals.Add(Vector3.Normalize(new(MathF.Sin(right * turn), MathF.Sin(up * turn), -1f)));
        }
        return new HeadShade(points, normals);
    }

    /// <summary>Held upright, straight in front of the eyes.</summary>
    private static Onlooker Player(float far = 0.35f) => new(new(0f, 0f, -far), new(0f, -0.01f, -far - 0.07f), new(0f, -0.27f, -far - 0.09f), new(0f, -0.46f, -far - 0.09f), Vector3.UnitX);

    /// <summary>The way to a sun behind the player, in degrees.</summary>
    private static Vector3 Sun(float up, float right = 0f)
    {
        (float u, float r) = (up * MathF.PI / 180f, right * MathF.PI / 180f);
        return new(MathF.Sin(r) * MathF.Cos(u), MathF.Sin(u), -MathF.Cos(r) * MathF.Cos(u));
    }

    public static void Run(Action<string, Action> test)
    {
        test("the distance of a line from a rod", () =>
        {
            Near(1f, HeadShade.Distance(Vector3.Zero, Vector3.UnitZ, new(1f, 0f, 5f), new(1f, 0f, 5f)));
            Near(0f, HeadShade.Distance(Vector3.Zero, Vector3.UnitZ, new(-1f, 0f, 5f), new(1f, 0f, 5f)));
            Near(2f, HeadShade.Distance(Vector3.Zero, Vector3.UnitZ, new(2f, 0f, 5f), new(3f, 0f, 5f)));
            Near(1f, HeadShade.Distance(Vector3.Zero, Vector3.UnitZ, new(0f, 1f, 1f), new(0f, 1f, 9f))); // beside each other
            Near(5f, HeadShade.Distance(Vector3.Zero, Vector3.UnitZ, new(0f, 0f, -5f), new(0f, 0f, -5f))); // behind the start
        });
        test("a mirror sends the look back the way it came, and to the other side", () =>
        {
            Near(0f, Vector3.Distance(-Vector3.UnitZ, HeadShade.Mirrored(Vector3.Zero, -Vector3.UnitZ, new(0f, 0f, -2f))));
            Near(0f, Vector3.Distance(Vector3.Normalize(new(-1f, 0f, -1f)), HeadShade.Mirrored(Vector3.Zero, -Vector3.UnitZ, new(3f, 0f, -3f))));
        });
        test("the sun behind the head or a shoulder is hidden, beside it it is not", () =>
        {
            HeadShade glass = Glass();
            foreach (float far in new[] { 0.25f, 0.35f, 0.5f }) Near(1f, glass.Update(Player(far), Sun(0f)), 0.01f);
            Near(0f, glass.Update(Player(), Sun(0f, 17f)), 0.1f);
            Near(0f, glass.Update(Player(), Sun(17f)), 0.1f);
            // Low, with the glass held lower than the eyes: the shoulders are in the way.
            Onlooker high = Player();
            var up = new Vector3(0f, 0.24f, 0f);
            Vector3 way = Vector3.Normalize(high.Shoulders);
            Near(1f, HeadShade.Cover(Vector3.Zero, way, high));
            Near(1f, HeadShade.Cover(Vector3.Zero, -Vector3.UnitZ, high with { Eye = high.Eye + up, Head = high.Head + up, Shoulders = high.Shoulders + up, Chest = high.Chest + up }));
        });
        test("a sun that is not on the glass changes nothing", () =>
        {
            HeadShade glass = Glass();
            foreach (Vector3 sun in new[] { Vector3.UnitZ, Vector3.UnitY, Sun(45f), Sun(5f, 60f) }) Near(0f, glass.Update(Player(), sun));
        });
        test("the sun goes behind the head softly", () =>
        {
            HeadShade glass = Glass();
            float before = glass.Update(Player(), Sun(0f, -25f)), most = 0f;
            for (float right = -25f; right <= 25f; right += 0.25f)
            {
                float now = glass.Update(Player(), Sun(2f, right));
                True(now is >= 0f and <= 1f, $"{now} at {right}");
                True(Math.Abs(now - before) < 0.12f, $"{before} to {now} at {right}");
                (before, most) = (now, Math.Max(most, now));
            }
            Near(1f, most, 0.01f);
        });
        test("the shape on the glass is dark where the sun is behind the head, and can be seen through elsewhere", () =>
        {
            HeadShade glass = Glass();
            glass.Update(Player(), Sun(0f));
            Near(1f, glass.Covers[3 * 11 + 5]);
            Near(HeadShade.Body, glass.Covers[5], 0.01f); // the chest
            Near(0f, glass.Covers[6 * 11]);
            Near(0f, glass.Covers[6 * 11 + 10]);
            foreach (float cover in glass.Covers) True(cover is >= 0f and <= 1f, $"{cover}");
        });
        test("without a sun behind him the player is no black shape on the glass, but he is there", () =>
        {
            HeadShade glass = Glass();
            foreach (Vector3 sun in new[] { Vector3.UnitY, Sun(45f), Sun(5f, 60f) })
            {
                glass.Update(Player(), sun);
                foreach (float cover in glass.Covers) True(cover <= HeadShade.Body, $"{cover}");
                Near(HeadShade.Body, glass.Covers[3 * 11 + 5]);
            }
            // Behind clouds or a wall. Our own sky is still told that he is in front of it.
            Near(1f, glass.Update(Player(), Sun(0f), 0f), 0.01f);
            foreach (float cover in glass.Covers) True(cover <= HeadShade.Body, $"{cover}");
        });
    }
}
