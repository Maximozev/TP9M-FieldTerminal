using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;

namespace FieldTerminal.Core;

/// <summary>
/// The sticker on the back of a PDA, from tools/sticker/make_sticker.py. It is laid onto the pictures of the case before the damage, so scratches and cracks go
/// through it. As the PDA wears it fades, gets dirty and creased, and tears off from its rim, on every PDA in another way. A full repair brings a new one.
/// </summary>
public sealed class CaseSticker
{
    /// <summary>The middle and the width in mm, on the device as it is seen from the front, and how far it is turned.</summary>
    public readonly record struct Spot(float X, float Y, float Wide, float Degrees);

    /// <summary>Where the back has room for it, beside what is written there.</summary>
    public static Spot? On(PdaUnit unit) => unit switch { PdaUnit.FieldPda => new(217.5f, 104f, 45f, 7f), PdaUnit.RuggedTablet => new(229f, 94.5f, 36f, -5f), _ => null };

    private readonly int _size;
    private readonly byte[] _picture;

    public CaseSticker(Stream packed)
    {
        using var all = new MemoryStream();
        using (var unpacked = new DeflateStream(packed, CompressionMode.Decompress)) unpacked.CopyTo(all);
        byte[] data = all.ToArray();
        _size = data.Length < 4 ? 0 : BitConverter.ToInt32(data, 0);
        if (_size is < 16 or > 2048 || data.Length != 4 + _size * _size * 4) throw new InvalidDataException("the sticker is not as it should be");
        _picture = new byte[data.Length - 4];
        Buffer.BlockCopy(data, 4, _picture, 0, _picture.Length);
    }

    /// <summary>Red, green, blue, and how far inside it is, in parts of the width. Both from 0 to 1, from the upper left.</summary>
    private Vector4 At(float u, float v)
    {
        float x = Math.Clamp(u * _size - 0.5f, 0f, _size - 1.001f), y = Math.Clamp(v * _size - 0.5f, 0f, _size - 1.001f);
        int ix = (int)x, iy = (int)y;
        (x, y) = (x - ix, y - iy);
        Vector4 One(int px, int py) { int at = (py * _size + px) * 4; return new(_picture[at] / 255f, _picture[at + 1] / 255f, _picture[at + 2] / 255f, (_picture[at + 3] - 128) / 400f); }
        return Vector4.Lerp(Vector4.Lerp(One(ix, iy), One(ix + 1, iy), x), Vector4.Lerp(One(ix, iy + 1), One(ix + 1, iy + 1), x), y);
    }

    private readonly record struct Tear(Vector2 At, float Large, float Born);
    private readonly record struct Crease(Vector2 At, Vector2 Across, float Born);

    /// <summary>How one of them wears. The same PDA always has the same tears, and they only get larger.</summary>
    private sealed class Worn
    {
        public readonly List<Tear> Tears = [];
        public readonly List<Crease> Creases = [];
        public readonly uint Grain;
        public readonly float Wear;

        public Worn(CaseSticker of, float wide, int seed, float wear)
        {
            var dice = new Dice((uint)seed ^ 0x3ad8025fu);
            (Grain, Wear) = ((uint)dice.Of(int.MaxValue), wear);
            // They begin at the rim: from outside towards the middle until there is something.
            for (int i = 0, count = 5 + dice.Of(4); i < count; i++)
            {
                double way = dice.Between(0, 2 * Math.PI);
                var to = new Vector2((float)Math.Cos(way), (float)Math.Sin(way));
                float far = 0.7f;
                while (far > 0f && of.At(0.5f + to.X * far, 0.5f - to.Y * far).W < 0f) far -= 0.01f;
                // The first one comes early, and the large ones late.
                Tears.Add(new(to * far * wide, wide * (float)dice.Between(0.14, 0.34), i == 0 ? (float)dice.Between(0.12, 0.25) : (float)dice.Between(0.25, 0.9)));
            }
            for (int i = 1 + dice.Of(3); i > 0; i--)
            {
                double way = dice.Between(0, 2 * Math.PI);
                Creases.Add(new(new((float)dice.Between(-0.28, 0.28) * wide, (float)dice.Between(-0.28, 0.28) * wide), new((float)Math.Cos(way), (float)Math.Sin(way)), (float)dice.Between(0.2, 0.7)));
            }
        }
    }

    private static float Part(float v) => Math.Max(0f, Math.Min(1f, v));

    /// <summary>One point of it: how much is there, and how much of that still has its print. The paper below the print holds on for longer.</summary>
    /// <param name="p">In mm from the middle.</param>
    /// <param name="inside">How far from the rim, in mm.</param>
    private static (float There, float Printed, float Shape) Left(Worn worn, Vector2 p, float inside)
    {
        const float soft = 0.4f;
        float shape = Part(inside / soft + 0.5f);
        if (shape <= 0f || worn.Wear <= 0f) return (shape, shape, shape);
        float rough = CaseBreak.Hills(p.X / 3.2, p.Y / 3.2, worn.Grain), fine = CaseBreak.Hills(p.X / 0.9, p.Y / 0.9, worn.Grain + 1), gone = worn.Wear * worn.Wear * 1.6f * (0.7f + rough + 0.5f * fine) - inside;
        foreach (Tear tear in worn.Tears)
        {
            if (worn.Wear <= tear.Born) continue;
            float large = tear.Large * MathF.Sqrt((worn.Wear - tear.Born) / (1f - tear.Born + 0.02f));
            gone = Math.Max(gone, large * (1f + 0.30f * rough + 0.10f * fine) - Vector2.Distance(p, tear.At));
        }
        float paper = Math.Max(0.1f, 0.9f + 1.1f * CaseBreak.Hills(p.X / 4.5, p.Y / 4.5, worn.Grain + 2) + 0.25f * fine);
        return (shape * (1f - Part(gone / soft + 0.5f)), shape * (1f - Part((gone + paper) / soft + 0.5f)), shape);
    }

    /// <summary>What a point of the picture gets. The colour already with its strength, as smaller pictures need it.</summary>
    private struct Point
    {
        public Vector3 Colour;
        public float Much, Shine, Smooth, There, X, Y;
        public static Point operator +(Point a, Point b) => new() { Colour = a.Colour + b.Colour, Much = a.Much + b.Much, Shine = a.Shine + b.Shine, Smooth = a.Smooth + b.Smooth, There = a.There + b.There, X = a.X + b.X, Y = a.Y + b.Y };
        public Point Quarter() => new() { Colour = Colour / 4f, Much = Much / 4f, Shine = Shine / 4f, Smooth = Smooth / 4f, There = There / 4f, X = X / 4f, Y = Y / 4f };
    }

    /// <summary>For the largest picture: the blocks that have something of it, each with its 16 points.</summary>
    private Dictionary<int, Point[]> Make(CaseMap map, Spot spot, int seed, float wear)
    {
        var worn = new Worn(this, spot.Wide, seed, wear);
        var made = new Dictionary<int, Point[]>();
        float turn = spot.Degrees * MathF.PI / 180f, cos = MathF.Cos(turn), sin = MathF.Sin(turn), reach = spot.Wide * 0.75f;
        // Seen from behind, right is where left was.
        Vector2 On(float x, float y) { float a = spot.X - x, b = y - spot.Y; return new(a * cos + b * sin, b * cos - a * sin); }
        Vector4 Look(Vector2 p) => At(0.5f + p.X / spot.Wide, 0.5f - p.Y / spot.Wide);
        float High(Vector2 p) { (float there, float printed, _) = Left(worn, p, Look(p).W * spot.Wide); return 0.07f * there + 0.05f * printed; }
        for (int n = 0; n < map.Blocks.Length; n++)
        {
            (float bx, float by) = map.Place(n, 5);
            if (Math.Abs(bx - spot.X) > reach || Math.Abs(by - spot.Y) > reach) continue;
            Point[]? block = null;
            (float rx, float ry, float ux, float uy) = map.Ways(n);
            for (int i = 0; i < 16; i++)
            {
                if ((map.Kind(n, i) & (CaseMap.Paint | CaseMap.Back)) != (CaseMap.Paint | CaseMap.Back)) continue;
                (float x, float y) = map.Place(n, i);
                Vector2 p = On(x, y);
                if (Math.Abs(p.X) > spot.Wide * 0.52f || Math.Abs(p.Y) > spot.Wide * 0.52f) continue;
                // One point of the case is wider than one of the print.
                Vector4 look = default;
                for (int k = 0; k < 9; k++) { float a = (k % 3 - 1) / 3f, b = (k / 3 - 1) / 3f; look += Look(On(x + rx * a + ux * b, y + ry * a + uy * b)) / 9f; }
                (float there, float printed, float shape) = Left(worn, p, look.W * spot.Wide);
                if (shape <= 0f) continue;
                block ??= new Point[16];
                // Turned, or the squares of the hills lie along the sticker and show.
                var q = new Vector2(p.X * 0.83f - p.Y * 0.56f, p.X * 0.56f + p.Y * 0.83f);
                float dirt = Part(0.35f + 0.55f * CaseBreak.Hills(q.X / 9, q.Y / 9, worn.Grain + 3) + 0.30f * CaseBreak.Hills(p.X / 3.7, p.Y / 3.7, worn.Grain + 9) + 0.25f * CaseBreak.Hills(q.X / 1.3, q.Y / 1.3, worn.Grain + 4)), speck = CaseBreak.Hills(p.X / 0.8, p.Y / 0.8, worn.Grain + 5) + 0.6f * CaseBreak.Hills(p.X / 4, p.Y / 4, worn.Grain + 6);
                var print = new Vector3(look.X, look.Y, look.Z);
                // The sun takes the colour out of it.
                float grey = Vector3.Dot(print, new(0.35f, 0.5f, 0.15f));
                print = Vector3.Lerp(print, new Vector3(grey * 0.75f + 0.17f, grey * 0.73f + 0.16f, grey * 0.66f + 0.14f), 0.50f * wear) * 0.90f;
                var paper = new Vector3(0.74f, 0.72f, 0.66f);
                float bare = there <= 0f ? 1f : 1f - Part(printed / there);
                // Rubbed through in small places, and along its creases.
                bare = Math.Max(bare, 0.85f * Part((speck - 1.45f + 1.15f * wear) / 0.25f) * Part(wear * 6f));
                float crease = 0f;
                foreach (Crease one in worn.Creases)
                {
                    float off = Vector2.Dot(p - one.At, one.Across) + 0.5f * CaseBreak.Hills(p.X / 5, p.Y / 5, worn.Grain + 7), age = Part((wear - one.Born) * 5f);
                    crease = Math.Max(crease, age * Part(1.1f - Math.Abs(off) / 0.45f) * Part(0.55f + 0.6f * CaseBreak.Hills(p.X / 2, p.Y / 2, worn.Grain + 8)));
                }
                bare = Math.Max(bare, 0.8f * crease);
                Vector3 colour = Vector3.Lerp(print, paper, bare) * (1f - wear * (0.10f + 0.42f * dirt));
                // Where it is gone its glue has kept the dirt.
                float glue = (shape - there) * Part(0.12f + 0.34f * dirt + 0.12f * CaseBreak.Hills(q.X / 2.3, q.Y / 2.3, worn.Grain + 10)), much = there + glue, vinyl = there * (1f - bare);
                float right = MathF.Sqrt(rx * rx + ry * ry), up = MathF.Sqrt(ux * ux + uy * uy), here = High(p);
                block[i] = new Point
                {
                    Colour = colour * there + new Vector3(0.17f, 0.155f, 0.13f) * glue, Much = much, There = there,
                    Shine = vinyl * (0.20f - 0.13f * wear) + (much - vinyl) * 0.03f, Smooth = vinyl * (0.46f - 0.24f * wear) + (much - vinyl) * 0.08f,
                    X = right > 0.01f ? (here - High(On(x + rx, y + ry))) / right : 0f, Y = up > 0.01f ? (here - High(On(x + ux, y + uy))) / up : 0f,
                };
            }
            if (block != null) made[map.Blocks[n]] = block;
        }
        return made;
    }

    private static Dictionary<int, Point[]> Halve(Dictionary<int, Point[]> from, int size)
    {
        int across = size / 4, half = across / 2;
        var made = new Dictionary<int, Point[]>();
        foreach (KeyValuePair<int, Point[]> one in from)
        {
            int column = one.Key % across, row = one.Key / across, to = row / 2 * half + column / 2;
            if (!made.TryGetValue(to, out Point[]? block)) made[to] = block = new Point[16];
            for (int i = 0; i < 16; i++) block[(row % 2 * 4 + i / 4) / 2 * 4 + (column % 2 * 4 + i % 4) / 2] += one.Value[i].Quarter();
        }
        return made;
    }

    /// <summary>The pictures are as in CaseDamage.Put, and this comes before it.</summary>
    internal void Put(CaseMap map, Spot spot, byte[] picture, byte[] relief, bool two, byte[] gloss, CaseDamage.Look look, int largest, int smallest)
    {
        Dictionary<int, Point[]> all = Make(map, spot, look.Seed, look.Step / (float)CaseDamage.Steps);
        var over = new Vector3(1f / Math.Max(0.05f, look.Tint.X), 1f / Math.Max(0.05f, look.Tint.Y), 1f / Math.Max(0.05f, look.Tint.Z));
        var texel = new Vector4[16];
        float[] x = new float[16], y = new float[16];
        for (int size = largest, at = 0, glossAt = 0; size >= smallest; size /= 2)
        {
            foreach (KeyValuePair<int, Point[]> one in all)
            {
                int place = at + one.Key * 16;
                Point[] block = one.Value;
                FinishPaint.Read(picture, place, 16, texel);
                for (int i = 0; i < 16; i++)
                {
                    Point p = block[i];
                    Vector3 colour = Vector3.Clamp(new Vector3(texel[i].X, texel[i].Y, texel[i].Z) * (1f - p.Much) + p.Colour * over, Vector3.Zero, Vector3.One);
                    texel[i] = new Vector4(colour, texel[i].W * (1f - p.Much) + p.Shine);
                }
                FinishPaint.Write(picture, place, 16, texel);
                if (two) { FinishPaint.ReadOne(relief, place, x); FinishPaint.ReadOne(relief, place + 8, y); }
                else { FinishPaint.Read(relief, place, 16, texel); for (int i = 0; i < 16; i++) (x[i], y[i]) = (texel[i].W, texel[i].Y); }
                for (int i = 0; i < 16; i++)
                {
                    // It is smooth, whatever the paint below is like.
                    float keep = 1f - 0.8f * block[i].There;
                    var lean = new Vector2((x[i] * 2f - 1f) * keep + block[i].X, (y[i] * 2f - 1f) * keep + block[i].Y);
                    if (lean.Length() > 0.9f) lean *= 0.9f / lean.Length();
                    (x[i], y[i]) = (lean.X * 0.5f + 0.5f, lean.Y * 0.5f + 0.5f);
                }
                if (two) { FinishPaint.WriteOne(relief, place, x); FinishPaint.WriteOne(relief, place + 8, y); }
                else { for (int i = 0; i < 16; i++) (texel[i].W, texel[i].Y) = (x[i], y[i]); FinishPaint.Write(relief, place, 16, texel); }
                if (size == largest) continue;
                place = glossAt + one.Key * 8;
                if (look.Metal) FinishPaint.ReadOne(gloss, place, x);
                else { FinishPaint.Read(gloss, place, 8, texel); for (int i = 0; i < 16; i++) x[i] = texel[i].X; }
                for (int i = 0; i < 16; i++) { x[i] = x[i] * (1f - block[i].Much) + block[i].Smooth; texel[i] = new Vector4(x[i], x[i], x[i], 1f); }
                if (look.Metal) FinishPaint.WriteOne(gloss, place, x); else FinishPaint.Write(gloss, place, 8, texel);
            }
            at += size * size;
            if (size < largest) glossAt += size * size / 2;
            all = Halve(all, size);
        }
    }

    // ------------------------------------------------------------ dark paint

    /// <summary>
    /// A case has its colour because the game multiplies the whole picture by it, and a sticker on a black one would be black too. So a dark colour goes into the picture,
    /// and only what is left of it stays with the material.
    /// </summary>
    /// <returns>What the picture still has to be multiplied by.</returns>
    public static Vector3 Darken(byte[] picture, Vector3 tint)
    {
        Vector3 left = Vector3.Max(tint, new Vector3(0.85f)), by = tint / left;
        if (by == Vector3.One) return left;
        for (int at = 8; at < picture.Length; at += 16)
        {
            // The two colours of each block. With DXT5 their order says nothing, so the points stay as they are.
            for (int k = 0; k < 4; k += 2)
            {
                int c = picture[at + k] | picture[at + k + 1] << 8;
                c = (int)((c >> 11) * by.X + 0.5f) << 11 | (int)((c >> 5 & 63) * by.Y + 0.5f) << 5 | (int)((c & 31) * by.Z + 0.5f);
                (picture[at + k], picture[at + k + 1]) = ((byte)c, (byte)(c >> 8));
            }
        }
        return left;
    }
}
