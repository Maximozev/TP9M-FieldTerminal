using System;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Threading.Tasks;

namespace FieldTerminal.Core;

/// <summary>
/// Damages the pictures of a case: worn edges, cracks, scratches, dents and rust, in the graphics card's own format and only where something is.
/// Where they are comes from tools/damage/make_case_damage.py, which says how its file is built. Runs away from the game's thread.
/// </summary>
public sealed class CaseDamage
{
    /// <summary>It gets worse in this many steps.</summary>
    public const int Steps = 30;

    /// <summary>The step for a wear of 0 to 1. 0: nothing is to be seen.</summary>
    public static int Step(float wear) => !(wear >= 0.02f) ? 0 : Math.Min(Steps, (int)Math.Ceiling(wear * Steps));

    /// <param name="Tint">Painted: the picture is multiplied by this, so bare metal has to make up for it.</param>
    /// <param name="Metal">A case of metal. It has no paint to lose and no rust: it gets dull, dented and stained.</param>
    /// <param name="Seed">Which PDA it is: no two get the same marks.</param>
    public sealed record Look(Vector3 Tint, bool Metal, int Seed, int Step);

    private enum Kind { Edges, Cracks, Scratches, Dents, Rust }
    private const int Kinds = 5, Largest = 2048, Smallest = 64;

    private sealed record Layer(int Count, int[] Places, int At); // at: of the first of the four planes

    private readonly byte[] _data;
    private readonly Layer[][] _sizes; // the largest first

    public CaseDamage(Stream packed)
    {
        using var all = new MemoryStream();
        using (var unpacked = new DeflateStream(packed, CompressionMode.Decompress)) unpacked.CopyTo(all);
        _data = all.ToArray();
        int sizes = 0, at = 0;
        for (int s = Largest; s >= Smallest; s /= 2) sizes++;
        _sizes = new Layer[sizes][];
        for (int k = 0; k < sizes; k++)
        {
            _sizes[k] = new Layer[Kinds];
            int most = (Largest >> k) / 4 * ((Largest >> k) / 4);
            for (int layer = 0; layer < Kinds; layer++)
            {
                int count = BitConverter.ToInt32(_data, at);
                if (count < 0 || count > most) throw new InvalidDataException("the damage of the case is not as it should be");
                var places = new int[count];
                Buffer.BlockCopy(_data, at + 4, places, 0, count * 4);
                _sizes[k][layer] = new Layer(count, places, at + 4 + count * 4);
                at += 4 + count * (4 + 64);
            }
        }
        if (at != _data.Length) throw new InvalidDataException("the damage of the case is not as it should be");
    }

    /// <summary>The same number for the same PDA on every computer and in every raid.</summary>
    public static int Seed(string id)
    {
        uint hash = 2166136261;
        foreach (char c in id) hash = (hash ^ c) * 16777619;
        return (int)hash;
    }

    /// <summary>Changes the pictures, each with all its smaller sizes.</summary>
    /// <param name="picture">DXT5, 2048 points wide: colour, and strength of the shine.</param>
    /// <param name="relief">Just as large. Of paint DXT5 with x in alpha and y in green, of metal BC5.</param>
    /// <param name="gloss">Half as large. Of paint DXT1, of metal BC4.</param>
    public void Put(byte[] picture, byte[] relief, bool reliefHasTwo, byte[] gloss, Look look)
    {
        if (look.Step <= 0) return;
        for (int k = 0, at = 0, glossAt = 0; k < _sizes.Length; k++)
        {
            int size = Largest >> k, across = size / 4;
            Level(k, size, picture, relief, reliefHasTwo, at, k > 0 ? gloss : null, glossAt, look);
            at += across * across * 16;
            if (k > 0) glossAt += across * across * 8;
        }
    }

    private void Level(int k, int size, byte[] picture, byte[] relief, bool two, int at, byte[]? gloss, int glossAt, Look look)
    {
        int across = size / 4;
        var where = new int[Kinds][];
        for (int layer = 0; layer < Kinds; layer++)
        {
            int[] places = where[layer] = new int[across * across];
            Layer l = _sizes[k][layer];
            for (int i = 0; i < l.Count; i++) places[l.Places[i]] = i + 1;
        }
        // How deep it is, in steps of 0.004 mm. The slopes come from it once all of it is there.
        var height = new sbyte[size * size];
        (float Shift, bool Gone)[] marks = Marks(look.Seed);
        float wear = look.Step / (float)Steps;
        var workers = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2)) };
        Parallel.For(0, across, workers, row =>
        {
            var texel = new Vector4[16];
            var shine = new Vector4[16];
            var one = new float[16];
            for (int column = 0; column < across; column++)
            {
                int block = row * across + column;
                if (!Any(where, block)) continue;
                bool read = false;
                for (int i = 0; i < 16; i++)
                {
                    Point p = At(k, where, block, i, wear, marks);
                    if (!p.Any) continue;
                    if (!read)
                    {
                        FinishPaint.Read(picture, at + block * 16, 16, texel);
                        if (gloss != null && !look.Metal) FinishPaint.Read(gloss, glossAt + block * 8, 8, shine);
                        else if (gloss != null) { FinishPaint.ReadOne(gloss, glossAt + block * 8, one); for (int n = 0; n < 16; n++) shine[n].X = one[n]; }
                        read = true;
                    }
                    float sharp = shine[i].X;
                    texel[i] = look.Metal ? OnMetal(texel[i], ref sharp, p) : OnPaint(texel[i], ref sharp, p, look.Tint);
                    shine[i] = new Vector4(sharp, sharp, sharp, 1f);
                    height[(row * 4 + i / 4) * size + column * 4 + i % 4] = (sbyte)Math.Clamp(p.Height(look.Metal) * 250f, -127f, 127f);
                }
                if (!read) continue;
                FinishPaint.Write(picture, at + block * 16, 16, texel);
                if (gloss == null) continue;
                if (!look.Metal) { FinishPaint.Write(gloss, glossAt + block * 8, 8, shine); continue; }
                for (int n = 0; n < 16; n++) one[n] = shine[n].X;
                FinishPaint.WriteOne(gloss, glossAt + block * 8, one);
            }
        });
        // A point is about 0.36 mm wide in the largest size.
        float steep = 0.004f / (2f * 0.36f * (1 << k));
        Parallel.For(0, across, workers, row =>
        {
            var texel = new Vector4[16];
            float[] x = new float[16], y = new float[16];
            for (int column = 0; column < across; column++)
            {
                int block = row * across + column;
                if (!Any(where, block)) continue;
                bool read = false;
                for (int i = 0; i < 16; i++)
                {
                    int px = column * 4 + i % 4, py = row * 4 + i / 4;
                    float dx = (height[py * size + Math.Max(0, px - 1)] - height[py * size + Math.Min(size - 1, px + 1)]) * steep;
                    float dy = (height[Math.Max(0, py - 1) * size + px] - height[Math.Min(size - 1, py + 1) * size + px]) * steep;
                    if (where[(int)Kind.Dents][block] > 0 && Of(k, where, Kind.Dents, block, i, wear, marks, 14f) is { Much: > 0f } dent)
                        (dx, dy) = (dx + (dent.First - 128) / 85f * dent.Much, dy + (dent.Second - 128) / 85f * dent.Much);
                    if (dx == 0f && dy == 0f) continue;
                    if (!read)
                    {
                        if (two) { FinishPaint.ReadOne(relief, at + block * 16, x); FinishPaint.ReadOne(relief, at + block * 16 + 8, y); }
                        else { FinishPaint.Read(relief, at + block * 16, 16, texel); for (int n = 0; n < 16; n++) (x[n], y[n]) = (texel[n].W, texel[n].Y); }
                        read = true;
                    }
                    var lean = new Vector2(x[i] * 2f - 1f + dx, y[i] * 2f - 1f + dy);
                    if (lean.Length() > 0.92f) lean *= 0.92f / lean.Length();
                    (x[i], y[i]) = (lean.X * 0.5f + 0.5f, lean.Y * 0.5f + 0.5f);
                }
                if (!read) continue;
                if (two) { FinishPaint.WriteOne(relief, at + block * 16, x); FinishPaint.WriteOne(relief, at + block * 16 + 8, y); continue; }
                for (int n = 0; n < 16; n++) (texel[n].W, texel[n].Y) = (x[n], y[n]);
                FinishPaint.Write(relief, at + block * 16, 16, texel);
            }
        });
    }

    private static bool Any(int[][] where, int block)
    {
        for (int layer = 0; layer < Kinds; layer++) if (where[layer][block] > 0) return true;
        return false;
    }

    // ------------------------------------------------------------ which marks this PDA has

    /// <summary>For each kind and number: how much earlier or later it comes, and whether this PDA never gets it.</summary>
    private static (float, bool)[] Marks(int seed)
    {
        var marks = new (float, bool)[Kinds * 256];
        for (int i = 0; i < marks.Length; i++)
        {
            uint n = (uint)seed ^ (uint)i * 2654435761u;
            n = (n ^ n >> 15) * 2246822519u; n = (n ^ n >> 13) * 3266489917u; n ^= n >> 16;
            // Edges wear on every one of them, only not all at the same time. What is broken off there differs, see Of.
            bool edge = i < 256;
            marks[i] = (((n & 0xffff) / 65535f - 0.5f) * (edge ? 0.12f : 0.24f), (n >> 16) % 100 < (edge ? 40 : 30));
        }
        return marks;
    }

    private readonly record struct Mark(int First, int Second, float Much);

    /// <summary>One kind of damage at one point: its two bytes, and how far it has come.</summary>
    private Mark Of(int k, int[][] where, Kind kind, int block, int point, float wear, (float Shift, bool Gone)[] marks, float quick, int rim = 0)
    {
        int place = where[(int)kind][block];
        if (place == 0) return default;
        Layer layer = _sizes[k][(int)kind];
        int at = layer.At + (place - 1) * 16 + point, plane = layer.Count * 16, birth = _data[at + 2 * plane];
        if (birth == 255) return default;
        int number = _data[at + 3 * plane];
        (float shift, bool gone) = marks[(int)(number == rim ? Kind.Edges : kind) * 256 + number];
        if (gone && (kind != Kind.Edges || _data[at] >= 128)) return default;
        // None is there from the start, and none waits for longer than the PDA can wear.
        float born = Math.Clamp(birth / 255f + shift, 0.03f, Math.Max(0.97f, birth / 255f));
        return new Mark(_data[at], _data[at + plane], Math.Clamp((wear - born) * quick, 0f, 1f));
    }

    /// <summary>The number of the broken place this point is in, also when this PDA does not have it. 0: it is in none.</summary>
    private int Rim(int k, int[][] where, int block, int point)
    {
        int place = where[(int)Kind.Edges][block];
        if (place == 0) return 0;
        Layer layer = _sizes[k][(int)Kind.Edges];
        int at = layer.At + (place - 1) * 16 + point, plane = layer.Count * 16;
        return _data[at] >= 128 && _data[at + 2 * plane] < 255 ? _data[at + 3 * plane] : 0;
    }

    // ------------------------------------------------------------ what a point looks like

    private struct Point
    {
        public float Bare, Primer, Broken, Grit, Crack, Lip, Scratch, Shiny, Rust, Fleck;
        public bool Rubber;
        public readonly bool Any => Bare > 0f || Primer > 0f || Broken > 0f || Crack > 0f || Lip > 0f || Scratch > 0f || Rust > 0f;

        /// <summary>In mm.</summary>
        public readonly float Height(bool metal) =>
            -0.09f * Math.Max(Primer, Bare) * (metal ? 0.2f : 1f) - (0.30f - 0.35f * Grit) * Broken - 0.35f * Crack + 0.08f * Lip - (0.05f + 0.07f * Shiny) * Scratch + 0.12f * Rust * Fleck * (metal ? 0f : 1f);
    }

    private Point At(int k, int[][] where, int block, int i, float wear, (float, bool)[] marks)
    {
        Mark edge = Of(k, where, Kind.Edges, block, i, wear, marks, 40f);
        // The hole in a broken place has the number of its rim, which is an edge, and comes with it. On its own it could be missing, and the rim was a grey ribbon.
        Mark crack = Of(k, where, Kind.Cracks, block, i, wear, marks, 40f, Rim(k, where, block, i));
        Mark scratch = Of(k, where, Kind.Scratches, block, i, wear, marks, 40f), rust = Of(k, where, Kind.Rust, block, i, wear, marks, 9f);
        var p = new Point { Grit = (edge.First & 127) / 127f, Rubber = scratch.Second >= 128, Shiny = (scratch.Second & 127) / 127f, Fleck = rust.Second / 255f };
        float much = edge.Second / 255f * edge.Much;
        if (edge.First >= 128) p.Broken = much;
        // The primer shows first, as a dark rim around the metal.
        else (p.Primer, p.Bare) = (edge.Second / 255f * Math.Min(1f, edge.Much * 2.5f), edge.Second / 255f * Math.Clamp(edge.Much * 2f - 0.8f, 0f, 1f));
        (p.Crack, p.Lip) = (crack.First / 255f * crack.Much, crack.Second / 255f * crack.Much);
        p.Scratch = scratch.First / 255f * scratch.Much;
        p.Rust = Math.Clamp(rust.First / 255f * rust.Much * 1.2f, 0f, 1f);
        return p;
    }

    private static Vector4 Grey(float v, float shine, float green = 0.99f, float blue = 0.965f) => new(v, v * green, v * blue, shine);

    private static Vector4 OnPaint(Vector4 was, ref float sharp, in Point p, Vector3 tint)
    {
        var over = new Vector4(1f / Math.Max(0.05f, tint.X), 1f / Math.Max(0.05f, tint.Y), 1f / Math.Max(0.05f, tint.Z), 1f);
        void To(ref Vector4 colour, ref float gloss, Vector4 other, float smooth, float much)
        {
            if (much <= 0f) return;
            colour = Vector4.Lerp(colour, Vector4.Clamp(other * over, Vector4.Zero, Vector4.One), much);
            gloss += (smooth - gloss) * much;
        }
        Vector4 c = was;
        To(ref c, ref sharp, Grey(0.20f, 0.06f), 0.22f, p.Primer * 0.9f);
        // Metal that lies bare for long is grey, and only where hands and pockets rub it does it shine.
        float rubbed = p.Grit * p.Grit;
        To(ref c, ref sharp, Grey(0.27f + 0.29f * rubbed, 0.34f + 0.46f * rubbed), 0.36f + 0.24f * rubbed, p.Bare);
        if (p.Rubber) To(ref c, ref sharp, Grey(0.27f - 0.21f * p.Shiny, 0.03f), 0.05f, p.Scratch * (0.45f + 0.45f * p.Shiny));
        else To(ref c, ref sharp, Grey(0.44f + 0.24f * p.Shiny, 0.20f + 0.45f * p.Shiny), 0.35f + 0.20f * p.Shiny, p.Scratch * 0.8f);
        To(ref c, ref sharp, Grey(0.12f + 0.25f * p.Fleck, 0.03f, 0.71f, 0.53f), 0.06f, p.Rust * 0.85f);
        To(ref c, ref sharp, Grey(0.22f + 0.24f * p.Grit, 0.04f), 0.08f, p.Broken);
        To(ref c, ref sharp, Grey(0.58f, 0.15f), 0.2f, p.Lip * 0.6f);
        To(ref c, ref sharp, Grey(0.03f, 0.01f), 0f, p.Crack);
        return c;
    }

    /// <summary>What shines in the metal's colour stays that: the shine's strength is all that can change.</summary>
    private static Vector4 OnMetal(Vector4 was, ref float sharp, in Point p)
    {
        void To(ref Vector4 colour, ref float gloss, Vector4 other, float smooth, float much)
        {
            if (much <= 0f) return;
            colour = Vector4.Lerp(colour, other, much);
            gloss += (smooth - gloss) * much;
        }
        Vector4 c = was;
        bool metal = was.W > 0.35f;
        if (metal)
        {
            Vector4 Same(float light, float shine) => new(Math.Min(1f, was.X * light), Math.Min(1f, was.Y * light), Math.Min(1f, was.Z * light), was.W * shine);
            // Rubbed edges are matt, scratches catch the light, stains are dark.
            To(ref c, ref sharp, Same(1.5f, 0.45f + 0.25f * p.Grit), 0.50f + 0.1f * p.Grit, Math.Max(p.Primer * 0.5f, p.Bare));
            To(ref c, ref sharp, Same(1.9f, 0.35f), 0.45f, p.Scratch * 0.8f);
            To(ref c, ref sharp, Same(0.35f + 0.4f * p.Fleck, 0.22f), 0.40f, p.Rust * 0.8f);
        }
        else if (p.Rubber) To(ref c, ref sharp, Grey(0.27f - 0.21f * p.Shiny, 0.01f), 0.05f, p.Scratch * (0.45f + 0.45f * p.Shiny));
        To(ref c, ref sharp, Grey(0.16f + 0.18f * p.Grit, 0.02f), 0.08f, p.Broken);
        if (metal) To(ref c, ref sharp, was with { W = was.W * 0.7f }, 0.6f, p.Lip * 0.5f);
        To(ref c, ref sharp, Grey(0.03f, 0.01f), 0f, p.Crack);
        return c;
    }
}
