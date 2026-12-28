using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;

namespace FieldTerminal.Core;

/// <summary>A case of bare or coloured metal, in place of the paint. Rubber, buttons, screws and the lens stay what they are.</summary>
/// <param name="Tint">What it mirrors is of this colour.</param>
/// <param name="Smooth">0 to 1: how sharp lights are on it.</param>
/// <param name="Brushed">How much one sees of the fine lines from brushing it.</param>
/// <param name="Rainbow">Its colour changes with the way it is looked at.</param>
/// <param name="PaleInk">The letters on it are light.</param>
public sealed record Finish(Vector3 Tint, float Smooth = 0.80f, float Brushed = 1f, bool Rainbow = false, bool PaleInk = false)
{
    /// <summary>Null: it is painted.</summary>
    public static Finish? Of(PdaCase paint) => paint switch
    {
        PdaCase.Gold => new(new Vector3(1.00f, 0.71f, 0.29f)),
        PdaCase.Silver => new(new Vector3(0.95f, 0.94f, 0.91f)),
        PdaCase.RoseGold => new(new Vector3(0.98f, 0.62f, 0.52f)),
        PdaCase.Copper => new(new Vector3(0.95f, 0.50f, 0.30f), 0.78f, 1.2f),
        PdaCase.BlackChrome => new(new Vector3(0.27f, 0.28f, 0.31f), 0.86f, 0.5f, PaleInk: true),
        PdaCase.Cobalt => new(new Vector3(0.11f, 0.27f, 0.80f), 0.82f, 0.7f, PaleInk: true),
        PdaCase.Crimson => new(new Vector3(0.70f, 0.06f, 0.09f), 0.82f, 0.7f, PaleInk: true),
        PdaCase.Jade => new(new Vector3(0.07f, 0.53f, 0.31f), 0.82f, 0.7f, PaleInk: true),
        PdaCase.Violet => new(new Vector3(0.43f, 0.18f, 0.74f), 0.82f, 0.7f, PaleInk: true),
        PdaCase.OilSlick => new(new Vector3(0.80f, 0.80f, 0.86f), 0.86f, 0.4f, true),
        _ => null,
    };
}

/// <summary>
/// Turns the pictures of a painted case into those of a metal one, in the graphics card's own format and in all their sizes, so that the game only has
/// to hand them over. Nothing of the paint's own shades goes into the metal: what is a little dirt on paint is a blotch in a mirror. Runs away from
/// the game's thread.
/// </summary>
public static class FinishPaint
{
    /// <param name="picture">Colour and, in alpha, strength of the shine: DXT5 with all smaller sizes.</param>
    /// <param name="gloss">How sharp the shine is: DXT1 with all smaller sizes, half as large.</param>
    /// <param name="mask">A byte for each point of the picture: the upper half how much paint is there, the lower how much ink.</param>
    /// <param name="sheen">Two channels (BC5) with all smaller sizes, as large as the picture: how open a place is, and the lines of the brushing around a
    /// half. Null: even everywhere.</param>
    /// <returns>The gloss has one channel (BC4): the ordinary format has only 31 steps, and a mirror shows them.</returns>
    public static (byte[] Picture, byte[] Gloss) Make(byte[] picture, byte[] gloss, byte[] mask, byte[]? sheen, int size, int glossSize, Finish finish)
    {
        var paint = new List<(int Size, byte[] Mask)>();
        for (int s = size; s >= 1; s /= 2) paint.Add((s, s == size ? mask : Half(paint[^1].Mask, s * 2)));
        byte[] For(int s) => paint.Find(p => p.Size == s).Mask;

        var metal = new byte[picture.Length];
        for (int s = size, at = 0; s >= 1; s /= 2) at += Level(picture, metal, at, s, 16, For(s), sheen, Offset(size, s, 16), finish);
        var sharp = new byte[gloss.Length];
        for (int s = glossSize, at = 0; s >= 1; s /= 2) at += Level(gloss, sharp, at, s, 8, For(s), sheen, Offset(size, s, 16), finish);
        return (metal, sharp);
    }

    private static byte[] Half(byte[] of, int size)
    {
        int half = size / 2;
        var small = new byte[half * half];
        for (int y = 0; y < half; y++)
        for (int x = 0; x < half; x++)
        {
            int i = y * 2 * size + x * 2, a = of[i], b = of[i + 1], c = of[i + size], d = of[i + size + 1];
            int high = (a >> 4) + (b >> 4) + (c >> 4) + (d >> 4), low = (a & 15) + (b & 15) + (c & 15) + (d & 15);
            small[y * half + x] = (byte)((high + 2) / 4 << 4 | (low + 2) / 4);
        }
        return small;
    }

    private static int Offset(int size, int to, int block)
    {
        int at = 0;
        for (int s = size; s > to; s /= 2) at += Math.Max(1, s / 4) * Math.Max(1, s / 4) * block;
        return at;
    }

    private static int Level(byte[] from, byte[] to, int at, int size, int block, byte[] mask, byte[]? sheen, int sheenAt, Finish finish)
    {
        int across = Math.Max(1, size / 4);
        void Row(int row)
        {
            var texel = new Vector4[16];
            float[] open = new float[16], lines = new float[16], one = new float[16];
            for (int i = 0; i < 16; i++) (open[i], lines[i]) = (1f, 0.5f);
            for (int column = 0; column < across; column++)
            {
                int start = at + (row * across + column) * block, seen = sheenAt + (row * across + column) * 16;
                Read(from, start, block, texel);
                if (sheen != null) { ReadOne(sheen, seen, open); ReadOne(sheen, seen + 8, lines); }
                for (int i = 0; i < 16; i++)
                {
                    int m = mask[Math.Min(size - 1, row * 4 + i / 4) * size + Math.Min(size - 1, column * 4 + i % 4)];
                    texel[i] = block == 16 ? Colour(texel[i], (m >> 4) / 15f, (m & 15) / 15f, open[i], lines[i] - 0.5f, finish) : Sharp(texel[i], (m >> 4) / 15f, (m & 15) / 15f, open[i], lines[i] - 0.5f, finish);
                }
                if (block == 16) Write(to, start, block, texel);
                else { for (int i = 0; i < 16; i++) one[i] = texel[i].X; WriteOne(to, start, one); }
            }
        }
        if (across < 32) for (int row = 0; row < across; row++) Row(row);
        else Parallel.For(0, across, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2)) }, Row);
        return across * across * block;
    }

    private static Vector4 Colour(Vector4 was, float paint, float ink, float open, float line, Finish finish)
    {
        // The material's shine is four times as strong as for a painted case, see DeviceModel.
        Vector4 other = was with { W = was.W * 0.25f };
        if (paint <= 0f) return other;
        // Darker in corners and gaps, and very little along the lines.
        float shade = 0.40f + 0.60f * open;
        Vector4 bare = new(finish.Tint * (0.17f * shade), Math.Clamp(0.93f * shade * (1f + 0.70f * finish.Brushed * line), 0f, 1f));
        Vector4 letter = finish.PaleInk ? new(0.90f, 0.90f, 0.87f, 0.12f) : new(0.045f, 0.040f, 0.035f, 0.12f);
        return Vector4.Lerp(other, Vector4.Lerp(bare, letter, ink), paint);
    }

    private static Vector4 Sharp(Vector4 was, float paint, float ink, float open, float line, Finish finish)
    {
        float smooth = Math.Clamp(finish.Smooth + 0.35f * finish.Brushed * line - 0.18f * (1f - open), 0.45f, 0.94f);
        smooth += (0.45f - smooth) * ink;
        return Vector4.Lerp(was, new Vector4(smooth, smooth, smooth, 1f), paint);
    }

    // ------------------------------------------------------------ four times four points, as the graphics card has them

    [ThreadStatic] private static float[]? _one;

    private static Vector4 Whole(int c) => new((c >> 11 & 31) / 31f, (c >> 5 & 63) / 63f, (c & 31) / 31f, 1f);

    public static void Read(byte[] data, int at, int block, Vector4[] texel)
    {
        int colour = at + block - 8, a = data[colour] | data[colour + 1] << 8, b = data[colour + 2] | data[colour + 3] << 8;
        uint bits = BitConverter.ToUInt32(data, colour + 4);
        Vector4 p = Whole(a), q = Whole(b), r = a > b || block == 16 ? (p * 2f + q) / 3f : (p + q) / 2f, s = a > b || block == 16 ? (p + q * 2f) / 3f : new Vector4(0f, 0f, 0f, 1f);
        for (int i = 0; i < 16; i++) texel[i] = (bits >> 2 * i & 3) switch { 0 => p, 1 => q, 2 => r, _ => s };
        if (block == 8) return;
        float[] one = _one ??= new float[16];
        ReadOne(data, at, one);
        for (int i = 0; i < 16; i++) texel[i].W = one[i];
    }

    /// <summary>One channel: two values and six steps between them.</summary>
    public static void ReadOne(byte[] data, int at, float[] one)
    {
        ulong places = BitConverter.ToUInt64(data, at) >> 16;
        int high = data[at], low = data[at + 1];
        for (int i = 0; i < 16; i++)
        {
            int k = (int)(places >> 3 * i & 7);
            float value = k == 0 ? high : k == 1 ? low : high > low ? ((8 - k) * high + (k - 1) * low) / 7f : k == 6 ? 0f : k == 7 ? 255f : ((6 - k) * high + (k - 1) * low) / 5f;
            one[i] = value / 255f;
        }
    }

    public static void Write(byte[] data, int at, int block, Vector4[] texel)
    {
        // The two ends of a line through the block's colours: along the direction in which they differ most.
        Vector3 least = new(9f), most = new(-9f), middle = Vector3.Zero;
        for (int i = 0; i < 16; i++)
        {
            Vector3 c = Xyz(texel[i]);
            (least, most, middle) = (Vector3.Min(least, c), Vector3.Max(most, c), middle + c / 16f);
        }
        Vector3 way = most - least;
        float xy = 0f, xz = 0f;
        for (int i = 0; i < 16; i++) { Vector3 d = Xyz(texel[i]) - middle; (xy, xz) = (xy + d.Y * d.X, xz + d.Y * d.Z); }
        if (xy < 0f) way.X = -way.X;
        if (xz < 0f) way.Z = -way.Z;
        float length = way.LengthSquared(), low = 9f, high = -9f;
        if (length > 1e-9f)
        {
            for (int i = 0; i < 16; i++) { float t = Vector3.Dot(Xyz(texel[i]) - middle, way) / length; (low, high) = (MathF.Min(low, t), MathF.Max(high, t)); }
            float inset = (high - low) / 24f;
            (low, high) = (low + inset, high - inset);
        }
        else (low, high) = (0f, 0f);
        int a = Pack(middle + way * high), b = Pack(middle + way * low);
        if (a < b) (a, b) = (b, a);
        Vector3 from = Xyz(Whole(a)), to = Xyz(Whole(b)), line = to - from;
        float whole = line.LengthSquared();
        uint bits = 0;
        if (a != b)
            for (int i = 0; i < 16; i++)
            {
                int k = Math.Clamp((int)(Vector3.Dot(Xyz(texel[i]) - from, line) / whole * 3f + 0.5f), 0, 3);
                bits |= (uint)(k switch { 0 => 0, 1 => 2, 2 => 3, _ => 1 }) << 2 * i;
            }
        int colour = at + block - 8;
        (data[colour], data[colour + 1], data[colour + 2], data[colour + 3]) = ((byte)a, (byte)(a >> 8), (byte)b, (byte)(b >> 8));
        for (int i = 0; i < 4; i++) data[colour + 4 + i] = (byte)(bits >> 8 * i);
        if (block == 8) return;
        float[] one = _one ??= new float[16];
        for (int i = 0; i < 16; i++) one[i] = texel[i].W;
        WriteOne(data, at, one);
    }

    public static void WriteOne(byte[] data, int at, float[] one)
    {
        int top = 0, bottom = 255;
        for (int i = 0; i < 16; i++) { int v = Byte(one[i]); (top, bottom) = (Math.Max(top, v), Math.Min(bottom, v)); }
        (data[at], data[at + 1]) = ((byte)top, (byte)bottom);
        ulong places = 0;
        if (top > bottom)
            for (int i = 0; i < 16; i++)
            {
                int k = Math.Clamp((int)((top - one[i] * 255f) / (top - bottom) * 7f + 0.5f), 0, 7);
                places |= (ulong)(k == 0 ? 0 : k == 7 ? 1 : k + 1) << 3 * i;
            }
        for (int i = 0; i < 6; i++) data[at + 2 + i] = (byte)(places >> 8 * i);
    }

    private static Vector3 Xyz(Vector4 v) => new(v.X, v.Y, v.Z);
    private static int Byte(float v) => Math.Clamp((int)(v * 255f + 0.5f), 0, 255);
    private static int Pack(Vector3 c) => Math.Clamp((int)(c.X * 31f + 0.5f), 0, 31) << 11 | Math.Clamp((int)(c.Y * 63f + 0.5f), 0, 63) << 5 | Math.Clamp((int)(c.Z * 31f + 0.5f), 0, 31);
}

/// <summary>
/// What metal mirrors: light from above, a horizon, a dark ground and some windows, all around the player. The game's own picture for that
/// has only the sky and is off inside. How bright it is follows the light around the player.
/// </summary>
public static class Mirrored
{
    /// <summary>Points along the side of a face, and what the brightest value stands for.</summary>
    public const int Size = 128;
    public const float Most = 2.5f;

    public enum Room { Plain, Rainbow }

    /// <summary>How strong it is for a brightness in stops, see Surroundings. The game's colours are close to roots of light.</summary>
    public static float Strength(float stops) => Math.Clamp(MathF.Pow(2f, stops / 1.9f), 0.03f, 1f);

    /// <summary>The way a point of a face looks. Faces are +x, -x, +y, -y, +z, -z, rows from the top.</summary>
    public static Vector3 Way(int face, float across, float down) => Vector3.Normalize(face switch
    {
        0 => new Vector3(1f, -down, -across), 1 => new Vector3(-1f, -down, across), 2 => new Vector3(across, 1f, down),
        3 => new Vector3(across, -1f, -down), 4 => new Vector3(across, -down, 1f), _ => new Vector3(-across, -down, -1f),
    });

    /// <summary>One face, 0 to 1 for each colour.</summary>
    public static Vector3[] Face(Room room, int face)
    {
        var picture = new Vector3[Size * Size];
        for (int i = 0; i < picture.Length; i++)
        {
            Vector3 way = Way(face, (i % Size + 0.5f) / Size * 2f - 1f, (i / Size + 0.5f) / Size * 2f - 1f), light = Around(way);
            if (room == Room.Rainbow) light *= Hue(way);
            picture[i] = Vector3.Clamp(light / Most, Vector3.Zero, Vector3.One);
        }
        return picture;
    }

    private static float Soft(float from, float to, float v) { v = Math.Clamp((v - from) / (to - from), 0f, 1f); return v * v * (3f - 2f * v); }

    private static Vector3 Around(Vector3 way)
    {
        float up = way.Y, turn = MathF.Atan2(way.X, way.Z);
        Vector3 sky = Vector3.Lerp(new Vector3(0.78f, 0.80f, 0.80f), new Vector3(0.40f, 0.45f, 0.52f), Soft(0f, 0.8f, up)), ground = Vector3.Lerp(new Vector3(0.20f, 0.18f, 0.15f), new Vector3(0.09f, 0.08f, 0.07f), Soft(0f, 0.7f, -up));
        // Trees and houses stand uneven against the sky.
        float edge = 0.05f + 0.05f * MathF.Sin(turn * 3f + 1f) + 0.035f * MathF.Sin(turn * 7f + 2.4f);
        Vector3 light = Vector3.Lerp(ground, sky, Soft(edge - 0.07f, edge + 0.07f, up));
        // Soft bands: a flat face mirrors only a small part of all this, and it is their gliding over it that looks like metal.
        light *= 0.70f + 0.44f * MathF.Sin(turn * 8f + up * 9f) * MathF.Sqrt(Math.Max(0f, 1f - up * up)) + 0.10f * MathF.Sin(turn * 19f - up * 13f);
        // Bright places, wide enough to run over the case as it turns.
        for (int k = 0; k < 5; k++)
        {
            float at = -2.5f + k * 1.2566f + 0.25f * MathF.Sin(k * 2.1f), high = 0.42f + 0.16f * MathF.Sin(k * 1.7f + 0.6f), beside = (float)Math.Abs(Math.IEEERemainder(turn - at, 2.0 * Math.PI));
            float on = (1f - Soft(0.16f, 0.32f, beside)) * (1f - Soft(0.10f, 0.24f, MathF.Abs(up - high)));
            light += (k % 2 == 0 ? new Vector3(1.15f, 1.06f, 0.92f) : new Vector3(0.82f, 0.90f, 1.02f)) * on;
        }
        return light;
    }

    /// <summary>All colours, one after the other, along bands that lie askew.</summary>
    private static Vector3 Hue(Vector3 way)
    {
        float at = way.Y * 1.5f + way.X * 0.9f + way.Z * 0.7f;
        Vector3 Wave(float t) => new(0.5f + 0.5f * MathF.Cos(6.2832f * t), 0.5f + 0.5f * MathF.Cos(6.2832f * (t - 0.36f)), 0.5f + 0.5f * MathF.Cos(6.2832f * (t - 0.66f)));
        return Wave(at) * 1.15f + new Vector3(0.12f, 0.08f, 0.16f);
    }
}
