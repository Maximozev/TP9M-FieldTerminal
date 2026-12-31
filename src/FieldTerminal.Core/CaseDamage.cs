using System;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Threading.Tasks;

namespace FieldTerminal.Core;

/// <summary>
/// Damages the pictures of a case: worn edges, cracks, scratches, dents and rust, in the graphics card's own format and only where something is.
/// Where paint wears off and where it rusts comes from tools/damage/make_case_damage.py, everything else is worked out for each PDA by CaseBreak.
/// Runs away from the game's thread.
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

    /// <summary>Only the blocks with something in them, and for the points of all of them the four bytes one after the other: first, second, birth, mark.</summary>
    private sealed record Layer(int[] Places, byte[] Data)
    {
        public int Count => Places.Length;
    }

    private readonly Layer _paint, _rust;
    private readonly CaseMap _map;
    // What the last PDA has, the largest size first. It is needed again for every step in which it gets worse.
    private readonly object _one = new();
    private (int Seed, Layer[][] Sizes)? _made;

    public CaseDamage(Stream packed)
    {
        using var all = new MemoryStream();
        using (var unpacked = new DeflateStream(packed, CompressionMode.Decompress)) unpacked.CopyTo(all);
        byte[] data = all.ToArray();
        int at = 0;
        Layer Next()
        {
            int count = BitConverter.ToInt32(data, at);
            if (count < 0 || count > Largest / 4 * (Largest / 4) || at + 4 + (long)count * 68 > data.Length) throw new InvalidDataException("the damage of the case is not as it should be");
            var layer = new Layer(new int[count], new byte[count * 64]);
            Buffer.BlockCopy(data, at + 4, layer.Places, 0, count * 4);
            Buffer.BlockCopy(data, at + 4 + count * 4, layer.Data, 0, count * 64);
            at += 4 + count * 68;
            return layer;
        }
        (_paint, _rust) = (Next(), Next());
        _map = new CaseMap(data, ref at);
        if (at != data.Length) throw new InvalidDataException("the damage of the case is not as it should be");
    }

    private Layer[][] Of(int seed)
    {
        lock (_one)
        {
            if (_made is { } made && made.Seed == seed) return made.Sizes;
            var broken = new CaseBreak(_map, seed);
            int count = 0;
            for (int s = Largest; s >= Smallest; s /= 2) count++;
            var sizes = new Layer[count][];
            for (int k = 0; k < count; k++) sizes[k] = new Layer[Kinds];
            byte[] full = new byte[Largest * Largest * 4], half = new byte[Largest * Largest];
            for (int kind = 0; kind < Kinds; kind++)
            {
                byte level = (Kind)kind == Kind.Dents ? (byte)128 : (byte)0;
                for (int i = 0; i < full.Length; i += 4) (full[i], full[i + 1], full[i + 2], full[i + 3]) = (level, level, 255, 0);
                switch ((Kind)kind)
                {
                    case Kind.Edges: Spread(_paint, full); broken.Chips(Largest, full); break;
                    case Kind.Cracks: broken.Cracks(Largest, full); break;
                    case Kind.Scratches: broken.Scratched(Largest, full); break;
                    case Kind.Dents: broken.Dented(Largest, full); break;
                    case Kind.Rust: Spread(_rust, full); break;
                }
                (byte[] from, byte[] to) = (full, half);
                for (int k = 0; k < count; k++)
                {
                    sizes[k][kind] = Pack(from, Largest >> k);
                    if (k + 1 == count) break;
                    Halve(from, to, Largest >> k, (Kind)kind);
                    // The smaller ones have room in either.
                    (from, to) = (to, from);
                }
            }
            _made = (seed, sizes);
            return sizes;
        }
    }

    private static void Spread(Layer layer, byte[] to)
    {
        for (int n = 0; n < layer.Count; n++)
        {
            int block = layer.Places[n], corner = block / (Largest / 4) * 4 * Largest + block % (Largest / 4) * 4;
            for (int i = 0; i < 16; i++)
            {
                int at = (corner + i / 4 * Largest + i % 4) * 4;
                for (int plane = 0; plane < 4; plane++) to[at + plane] = layer.Data[plane * layer.Count * 16 + n * 16 + i];
            }
        }
    }

    private static Layer Pack(byte[] from, int size)
    {
        int across = size / 4;
        var some = new System.Collections.Generic.List<int>();
        for (int block = 0; block < across * across; block++)
        {
            int corner = (block / across * 4 * size + block % across * 4) * 4 + 2;
            for (int i = 0; i < 16; i++) if (from[corner + (i / 4 * size + i % 4) * 4] < 255) { some.Add(block); break; }
        }
        var layer = new Layer([.. some], new byte[some.Count * 64]);
        for (int n = 0; n < some.Count; n++)
        {
            int corner = some[n] / across * 4 * size + some[n] % across * 4;
            for (int i = 0; i < 16; i++) for (int plane = 0; plane < 4; plane++) layer.Data[plane * some.Count * 16 + n * 16 + i] = from[(corner + i / 4 * size + i % 4) * 4 + plane];
        }
        return layer;
    }

    /// <summary>Half the size: four points mixed. The birth and the mark are those of the strongest, and so is what kind it is.</summary>
    private static void Halve(byte[] from, byte[] to, int size, Kind kind)
    {
        int half = size / 2, level = kind == Kind.Dents ? 128 : 0;
        Parallel.For(0, half, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2)) }, y =>
        {
            for (int x = 0; x < half; x++)
            {
                int best = -1, most = -1, first = 0, second = 0, put = (y * half + x) * 4;
                for (int i = 0; i < 4; i++)
                {
                    int at = ((y * 2 + i / 2) * size + x * 2 + i % 2) * 4;
                    if (from[at + 2] == 255) { first += level; second += level; continue; }
                    first += from[at]; second += from[at + 1];
                    int force = kind switch { Kind.Dents => Math.Abs(from[at] - 128) + Math.Abs(from[at + 1] - 128), Kind.Edges => from[at + 1], _ => from[at] };
                    if (force > most) (best, most) = (at, force);
                }
                if (best < 0) { (to[put], to[put + 1], to[put + 2], to[put + 3]) = ((byte)level, (byte)level, 255, 0); continue; }
                to[put] = kind == Kind.Edges ? from[best] : (byte)((first + 2) / 4);
                to[put + 1] = kind == Kind.Scratches ? from[best + 1] : (byte)((second + 2) / 4);
                (to[put + 2], to[put + 3]) = (from[best + 2], from[best + 3]);
            }
        });
    }

    /// <summary>The same number for the same PDA on every computer and in every raid.</summary>
    public static int Seed(string id) => (int)Dice.Seed(id);

    /// <summary>Lays a sticker onto the pictures, worn as much as the case. Before Put, which has the same pictures.</summary>
    public void Stick(CaseSticker sticker, CaseSticker.Spot spot, byte[] picture, byte[] relief, bool reliefHasTwo, byte[] gloss, Look look) =>
        sticker.Put(_map, spot, picture, relief, reliefHasTwo, gloss, look, Largest, Smallest);

    /// <summary>Changes the pictures, each with all its smaller sizes.</summary>
    /// <param name="picture">DXT5, 2048 points wide: colour, and strength of the shine.</param>
    /// <param name="relief">Just as large. Of paint DXT5 with x in alpha and y in green, of metal BC5.</param>
    /// <param name="gloss">Half as large. Of paint DXT1, of metal BC4.</param>
    public void Put(byte[] picture, byte[] relief, bool reliefHasTwo, byte[] gloss, Look look)
    {
        if (look.Step <= 0) return;
        Layer[][] sizes = Of(look.Seed);
        for (int k = 0, at = 0, glossAt = 0; k < sizes.Length; k++)
        {
            int size = Largest >> k, across = size / 4;
            Level(sizes[k], k, size, picture, relief, reliefHasTwo, at, k > 0 ? gloss : null, glossAt, look);
            at += across * across * 16;
            if (k > 0) glossAt += across * across * 8;
        }
    }

    private static void Level(Layer[] all, int k, int size, byte[] picture, byte[] relief, bool two, int at, byte[]? gloss, int glossAt, Look look)
    {
        int across = size / 4;
        var where = new int[Kinds][];
        for (int layer = 0; layer < Kinds; layer++)
        {
            int[] places = where[layer] = new int[across * across];
            Layer l = all[layer];
            for (int i = 0; i < l.Count; i++) places[l.Places[i]] = i + 1;
        }
        // How deep it is, in steps of 0.004 mm. The slopes come from it once all of it is there.
        var height = new sbyte[size * size];
        var marks = new Chance(Marks(look.Seed), Places(look.Seed, across));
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
                    Point p = At(all, where, block, i, wear, marks);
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
                    if (where[(int)Kind.Dents][block] > 0 && Of(all, where, Kind.Dents, block, i, wear, marks, 14f) is { Much: > 0f } dent)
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

    /// <summary>What this PDA has of its own: when each mark comes, and for every block of the picture whether it wears there earlier or later.</summary>
    private readonly record struct Chance((float Shift, bool Gone)[] Marks, float[] Places);

    /// <summary>Soft patches from about -1 to 1, somewhere else on every PDA and in the same places in every size of the picture.</summary>
    private static float[] Places(int seed, int across)
    {
        const int patches = 26;
        const int line = patches + 2;
        var dice = new Dice((uint)seed ^ 0x5bd1e995u);
        var knots = new float[line * line];
        for (int i = 0; i < knots.Length; i++) knots[i] = (float)dice.Between(-1.4, 1.4);
        var made = new float[across * across];
        for (int y = 0, at = 0; y < across; y++)
        {
            float v = (y + 0.5f) / across * patches;
            int ky = (int)v;
            float fy = v - ky; fy = fy * fy * (3f - 2f * fy);
            for (int x = 0; x < across; x++, at++)
            {
                float u = (x + 0.5f) / across * patches;
                int k = ky * line + (int)u;
                float fx = u - (int)u; fx = fx * fx * (3f - 2f * fx);
                float above = knots[k] + (knots[k + 1] - knots[k]) * fx, below = knots[k + line] + (knots[k + line + 1] - knots[k + line]) * fx;
                made[at] = above + (below - above) * fy;
            }
        }
        return made;
    }

    private readonly record struct Mark(int First, int Second, float Much);

    /// <summary>One kind of damage at one point: its two bytes, and how far it has come.</summary>
    private static Mark Of(Layer[] all, int[][] where, Kind kind, int block, int point, float wear, in Chance chance, float quick)
    {
        int place = where[(int)kind][block];
        if (place == 0) return default;
        Layer layer = all[(int)kind];
        byte[] data = layer.Data;
        int at = (place - 1) * 16 + point, plane = layer.Count * 16, birth = data[at + 2 * plane];
        if (birth == 255) return default;
        // The number 0 is for what CaseBreak made: that is of this PDA alone, and comes when it says.
        int number = data[at + 3 * plane];
        float shift = 0f;
        if (number > 0)
        {
            (shift, bool gone) = chance.Marks[(int)kind * 256 + number];
            if (gone && kind != Kind.Edges) return default;
            // Paint and rust come where this PDA was rubbed and got wet, not all along an edge.
            shift += (kind == Kind.Edges ? 0.26f : 0.18f) * chance.Places[block];
        }
        // None is there from the start, and none waits for longer than the PDA can wear.
        float born = Math.Clamp(birth / 255f + shift, 0.03f, Math.Max(0.97f, birth / 255f));
        return new Mark(data[at], data[at + plane], Math.Clamp((wear - born) * quick, 0f, 1f));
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

    private static Point At(Layer[] all, int[][] where, int block, int i, float wear, in Chance marks)
    {
        Mark edge = Of(all, where, Kind.Edges, block, i, wear, marks, 40f), crack = Of(all, where, Kind.Cracks, block, i, wear, marks, 40f);
        Mark scratch = Of(all, where, Kind.Scratches, block, i, wear, marks, 40f), rust = Of(all, where, Kind.Rust, block, i, wear, marks, 9f);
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
