using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace FieldTerminal.Core;

/// <summary>Where on the device the points of its picture lie, from the file of tools/damage/make_case_damage.py.</summary>
internal sealed class CaseMap
{
    /// <summary>The device in mm, seen from the front: x to the right and y up from the lower left corner of a field of this size.</summary>
    public const int Wide = 260, High = 200;
    public const byte Paint = 1, Rubber = 2, Back = 4;
    private const float Left = -130f, Low = -100f;

    public readonly int[] Blocks;
    private readonly short[][] _planes = new short[6][];
    private readonly byte[] _kinds;

    public CaseMap(byte[] data, ref int at)
    {
        int count = BitConverter.ToInt32(data, at);
        if (count < 0 || count > 512 * 512 || at + 4 + (long)count * 32 > data.Length) throw new InvalidDataException("the map of the case is not as it should be");
        Blocks = new int[count];
        Buffer.BlockCopy(data, at + 4, Blocks, 0, count * 4);
        at += 4 + count * 4;
        for (int i = 0; i < 6; i++, at += count * 2) Buffer.BlockCopy(data, at, _planes[i] = new short[count], 0, count * 2);
        Buffer.BlockCopy(data, at, _kinds = new byte[count * 16], 0, count * 16);
        at += count * 16;
    }

    public byte Kind(int n, int point) => _kinds[n * 16 + point];
    public (float X, float Y) Place(int n, int point) =>
        (_planes[0][n] * 0.01f - Left + (_planes[1][n] * (point % 4) + _planes[2][n] * (point / 4)) * 0.001f, _planes[3][n] * 0.01f - Low + (_planes[4][n] * (point % 4) + _planes[5][n] * (point / 4)) * 0.001f);
    /// <summary>How far one goes on the device, in mm, with one point to the right and one up in the picture.</summary>
    public (float RightX, float RightY, float UpX, float UpY) Ways(int n) => (_planes[1][n] * 0.001f, _planes[4][n] * 0.001f, _planes[2][n] * 0.001f, _planes[5][n] * 0.001f);
}

/// <summary>
/// How one case breaks: cracks, broken places, dents and scratches. Nothing of it is drawn beforehand, a seed decides the chance. Only where paint wears off and where it
/// rusts comes from the file, because the shape of the device decides that. Everything is laid on the front and the back in mm and then carried to the picture.
/// </summary>
internal sealed class CaseBreak
{
    private const int Fine = 4, Wide = CaseMap.Wide * Fine, High = CaseMap.High * Fine; // points of a sheet for each mm
    private const float Far = 9f, Texel = 0.36f;

    /// <summary>One side of the device. How far each place is from the nearest mark, in mm, below 0 inside it, and what that mark is.</summary>
    private sealed class Sheet
    {
        public readonly float[] Crack = Filled(), Chip = Filled(), Hole = Filled(), Scratch = Filled();
        public readonly byte[] CrackBorn = new byte[Wide * High], CrackWide = new byte[Wide * High], ChipBorn = new byte[Wide * High], ScratchBorn = new byte[Wide * High], Shiny = new byte[Wide * High];
        public readonly List<Dent> Dents = [];
        /// <summary>For each mm what is there: 0 nothing that can break, or else paint or rubber.</summary>
        public readonly byte[] Ground = new byte[CaseMap.Wide * CaseMap.High];
        /// <summary>Paint at the outline, paint at a hole in the case, and rubber at an end.</summary>
        public readonly List<int> Rim = [], Inner = [], Soft = [], Open = [];

        private static float[] Filled() { var all = new float[Wide * High]; for (int i = 0; i < all.Length; i++) all[i] = Far; return all; }
        public byte At(double x, double y) => x >= 0 && y >= 0 && x < CaseMap.Wide && y < CaseMap.High ? Ground[(int)y * CaseMap.Wide + (int)x] : (byte)0;
    }

    private readonly record struct Dent(double X, double Y, double Long, double Short, double Turn, double Deep, byte Born);

    private readonly CaseMap _map;
    private readonly Dice _dice;
    private readonly uint _grain;
    private readonly Sheet[] _sides = [new(), new()];

    public CaseBreak(CaseMap map, int seed)
    {
        _map = map;
        _dice = new Dice((uint)seed ^ 0x2c1b3c6du);
        _grain = (uint)_dice.Of(int.MaxValue);
        Survey();
        if (_sides.All(s => s.Open.Count == 0)) return;
        Break();
    }

    // ------------------------------------------------------------ the device

    private void Survey()
    {
        for (int n = 0; n < _map.Blocks.Length; n++)
        for (int i = 0; i < 16; i += 5)
        {
            byte kind = _map.Kind(n, i);
            if ((kind & 3) == 0) continue;
            (float x, float y) = _map.Place(n, i);
            if (x < 0 || y < 0 || x >= CaseMap.Wide || y >= CaseMap.High) continue;
            ref byte ground = ref _sides[kind >> 2 & 1].Ground[(int)y * CaseMap.Wide + (int)x];
            if (ground != CaseMap.Paint) ground = (byte)(kind & 3);
        }
        const int w = CaseMap.Wide, h = CaseMap.High;
        foreach (Sheet side in _sides)
        {
            // What can be reached from the edge of the field is beside the device. All else that is empty is the screen, a key or the slot.
            var outside = new bool[w * h];
            var next = new Stack<int>();
            next.Push(0);
            outside[0] = true;
            while (next.Count > 0)
            {
                int at = next.Pop(), x = at % w, y = at / w;
                void Go(int nx, int ny) { if (nx < 0 || ny < 0 || nx >= w || ny >= h || outside[ny * w + nx] || side.Ground[ny * w + nx] != 0) return; outside[ny * w + nx] = true; next.Push(ny * w + nx); }
                Go(x - 1, y); Go(x + 1, y); Go(x, y - 1); Go(x, y + 1);
            }
            for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int at = y * w + x;
                if (side.Ground[at] == 0) continue;
                if (side.Ground[at] == CaseMap.Paint) side.Open.Add(at);
                bool rim = false, inner = false;
                foreach (int to in new[] { at - 1, at + 1, at - w, at + w }) if (side.Ground[to] == 0) { if (outside[to]) rim = true; else inner = true; }
                if (side.Ground[at] == CaseMap.Rubber) { if (rim || inner) side.Soft.Add(at); }
                else if (rim) side.Rim.Add(at);
                else if (inner) side.Inner.Add(at);
            }
        }
    }

    private (double X, double Y) In(List<int> places) { int at = places[_dice.Of(places.Count)]; return (at % CaseMap.Wide + _dice.Next(), at / CaseMap.Wide + _dice.Next()); }

    /// <summary>The way into the material from here.</summary>
    private static double Inward(Sheet side, double x, double y)
    {
        double sx = 0, sy = 0;
        for (int dy = -5; dy <= 5; dy++) for (int dx = -5; dx <= 5; dx++) if (dx * dx + dy * dy <= 25 && side.At(x + dx, y + dy) != 0) { sx += dx; sy += dy; }
        return Math.Atan2(sy, sx);
    }

    // ------------------------------------------------------------ what happens to it

    private void Break()
    {
        // A few real cracks, and more that are only hairs. The bad ones come late.
        int bad = 2 + _dice.Of(3), fine = 6 + _dice.Of(6);
        for (int i = 0; i < bad + fine; i++)
        {
            int front = _dice.Of(2);
            Sheet side = _sides[front];
            List<int> from = side.Rim.Count > 0 && (side.Inner.Count == 0 || _dice.Chance(i < bad ? 0.85 : 0.6)) ? side.Rim : side.Inner;
            if (from.Count == 0) continue;
            (double x, double y) = In(from);
            double width = i < bad ? _dice.Between(0.8, 1.7) : _dice.Between(0.22, 0.6), length = i < bad ? _dice.Between(22, 58) : _dice.Between(9, 36), born = i < bad ? _dice.Between(0.5, 0.9) : _dice.Between(0.28, 0.92);
            Crack(side, x, y, Inward(side, x, y) + _dice.Normal() * 0.45, length, width, born, Math.Min(0.99, born + 0.10), 1 + _dice.Of(3), CaseMap.Paint);
            // It goes through the wall, and on from there on the other side.
            Sheet other = _sides[1 - front];
            if (from == side.Rim && _dice.Chance(0.6) && other.At(x, y) == CaseMap.Paint)
                Crack(other, x, y, Inward(other, x, y) + _dice.Normal() * 0.45, length * _dice.Between(0.3, 0.9), width * 0.8, Math.Min(0.95, born + 0.04), Math.Min(0.99, born + 0.14), _dice.Of(3), CaseMap.Paint);
        }
        foreach (Sheet side in _sides)
        {
            if (side.Soft.Count > 0) for (int i = 2 + _dice.Of(5); i > 0; i--)
            {
                (double x, double y) = In(side.Soft);
                double born = _dice.Between(0.35, 0.9);
                Crack(side, x, y, Inward(side, x, y) + _dice.Normal() * 0.3, _dice.Between(3, 10), _dice.Between(0.3, 0.8), born, born + 0.08, 0, CaseMap.Rubber);
            }
            if (side.Open.Count == 0) continue;
            for (int i = 6 + _dice.Of(9); i > 0; i--)
            {
                (double x, double y) = In(side.Open);
                double large = Math.Min(8, 1.8 + _dice.Long(1.1));
                side.Dents.Add(new(x, y, large, large * _dice.Between(0.45, 1), _dice.Between(0, Math.PI), large * _dice.Between(0.035, 0.085), Born(_dice.Between(0.08, 0.95))));
            }
            for (int i = 16 + _dice.Of(16); i > 0; i--) Scratches(side);
        }
        for (int i = 8 + _dice.Of(8); i > 0; i--) Chip();
    }

    private static byte Born(double wear) => (byte)Math.Max(1, Math.Min(254, wear * 255));

    private void Crack(Sheet side, double x, double y, double way, double length, double width, double from, double to, int forks, byte ground)
    {
        const double step = 0.5;
        double angle = way, straight = 0;
        for (double gone = 0; gone < length; gone += step)
        {
            // Plastic tears from one weak place to the next: short straight pieces, and sharp turns that lead back to its way.
            if ((straight -= step) <= 0) { angle = way + _dice.Normal() * 0.42; straight = _dice.Between(0.8, 4.5); if (_dice.Chance(0.2)) way += _dice.Normal() * 0.35; }
            double share = gone / length, nx = x + step * Math.Cos(angle), ny = y + step * Math.Sin(angle), half = width / 2 * Math.Pow(1 - share, 0.6) * _dice.Between(0.75, 1.25);
            Stamp(side.Crack, x, y, nx, ny, Math.Max(0.09, half), 2.6, side.CrackBorn, Born(from + (to - from) * share), side.CrackWide, (byte)Math.Min(255, half * 220));
            (x, y) = (nx, ny);
            if (gone > 1.5 && side.At(x, y) != ground) return;
            if (forks > 0 && share is > 0.12 and < 0.8 && _dice.Chance(forks * step / (length * 0.6)))
            {
                forks--;
                double lean = _dice.Side() * _dice.Between(0.45, 1.0);
                Crack(side, x, y, way + lean, (length - gone) * _dice.Between(0.3, 0.8), half * 2 * _dice.Between(0.45, 0.8), from + (to - from) * share, Math.Min(0.995, to + 0.03), Math.Max(0, forks - 1), ground);
                way -= lean * 0.25;
            }
        }
    }

    /// <summary>Several beside each other: it slid over something.</summary>
    private void Scratches(Sheet side)
    {
        (double x, double y) = In(side.Open);
        double way = _dice.Between(0, Math.PI), length = Math.Min(48, 2 + _dice.Long(5.5)), born = _dice.Between(0.04, 0.95), shiny = _dice.Between(0.1, 1);
        int lines = _dice.Chance(0.45) ? 1 : 2 + _dice.Of(5);
        for (int i = 0; i < lines; i++)
        {
            double off = (i - (lines - 1) / 2.0) * _dice.Between(0.5, 1.3), along = _dice.Normal() * length * 0.2, px = x - off * Math.Sin(way) + along * Math.Cos(way), py = y + off * Math.Cos(way) + along * Math.Sin(way);
            double a = way + _dice.Normal() * 0.05, bend = _dice.Normal() * 0.012, half = _dice.Between(0.06, 0.24), one = length * _dice.Between(0.35, 1.1);
            byte light = (byte)(Math.Min(1, shiny * _dice.Between(0.6, 1.2)) * 127);
            for (double gone = 0; gone < one; gone += 1)
            {
                double nx = px + Math.Cos(a), ny = py + Math.Sin(a);
                a += bend;
                // Pressed hardest in the middle, and now and then it jumps.
                if (!_dice.Chance(0.06)) Stamp(side.Scratch, px, py, nx, ny, half * Math.Sin(Math.PI * (gone + 0.6) / (one + 1.2)), 0.8, side.ScratchBorn, Born(born), side.Shiny, light);
                (px, py) = (nx, ny);
            }
        }
    }

    /// <summary>A piece is broken out at an edge, and the larger ones leave a hole.</summary>
    private void Chip()
    {
        int front = _dice.Of(2);
        Sheet side = _sides[front];
        List<int> from = _dice.Chance(0.75) && side.Rim.Count > 0 ? side.Rim : _dice.Chance(0.4) && side.Soft.Count > 0 ? side.Soft : side.Inner;
        if (from.Count == 0) return;
        (double x, double y) = In(from);
        double large = Math.Min(6.5, 1.1 + _dice.Long(0.9)), flat = _dice.Between(0.55, 1), turn = _dice.Between(0, Math.PI), born = _dice.Between(large > 3 ? 0.45 : 0.2, 0.93), hole = large > 2.2 && _dice.Chance(0.6) ? _dice.Between(0.4, 0.75) : 0;
        uint shape = (uint)_dice.Of(int.MaxValue);
        bool through = from == side.Rim && _dice.Chance(0.55);
        for (int k = 0; k < (through ? 2 : 1); k++)
        {
            Sheet to = _sides[k == 0 ? front : 1 - front];
            double reach = large * 1.7 + 1;
            int x0 = Math.Max(0, (int)((x - reach) * Fine)), x1 = Math.Min(Wide - 1, (int)((x + reach) * Fine)), y0 = Math.Max(0, (int)((y - reach) * Fine)), y1 = Math.Min(High - 1, (int)((y + reach) * Fine));
            for (int py = y0; py <= y1; py++)
            for (int px = x0; px <= x1; px++)
            {
                double mx = (px + 0.5) / Fine, my = (py + 0.5) / Fine, dx = mx - x, dy = my - y, u = dx * Math.Cos(turn) + dy * Math.Sin(turn), v = (dy * Math.Cos(turn) - dx * Math.Sin(turn)) / flat;
                // Broken, not cut: its rim goes in and out.
                double rough = 0.30 * Hills(mx / (large * 0.7), my / (large * 0.7), shape) + 0.12 * Hills(mx / 0.9, my / 0.9, shape + 1), d = Math.Sqrt(u * u + v * v) - large * (1 + rough);
                int at = py * Wide + px;
                if (d < to.Chip[at]) { to.Chip[at] = (float)d; to.ChipBorn[at] = Born(born); }
                if (hole > 0) to.Hole[at] = Math.Min(to.Hole[at], (float)(d + large * (1 - hole)));
            }
        }
    }

    private static void Stamp(float[] near, double ax, double ay, double bx, double by, double half, double reach, byte[] born, byte t, byte[] what, byte value)
    {
        reach += half;
        int x0 = Math.Max(0, (int)((Math.Min(ax, bx) - reach) * Fine)), x1 = Math.Min(Wide - 1, (int)((Math.Max(ax, bx) + reach) * Fine)), y0 = Math.Max(0, (int)((Math.Min(ay, by) - reach) * Fine)), y1 = Math.Min(High - 1, (int)((Math.Max(ay, by) + reach) * Fine));
        double dx = bx - ax, dy = by - ay, square = Math.Max(1e-9, dx * dx + dy * dy);
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            double px = (x + 0.5) / Fine - ax, py = (y + 0.5) / Fine - ay, f = Math.Max(0, Math.Min(1, (px * dx + py * dy) / square)), ox = px - f * dx, oy = py - f * dy;
            float d = (float)(Math.Sqrt(ox * ox + oy * oy) - half);
            int at = y * Wide + x;
            if (d >= near[at]) continue;
            (near[at], born[at], what[at]) = (d, t, value);
        }
    }

    /// <summary>Soft hills from about -1 to 1, one apart.</summary>
    internal static float Hills(double x, double y, uint seed)
    {
        int kx = (int)Math.Floor(x), ky = (int)Math.Floor(y);
        float fx = (float)(x - kx), fy = (float)(y - ky);
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        float Knot(int a, int b)
        {
            uint n = (uint)(a * 374761393 + b * 668265263) ^ seed * 2246822519u;
            n = (n ^ n >> 13) * 1274126177u; n ^= n >> 16;
            return (n & 0xffff) / 32767.5f - 1f;
        }
        float low = Knot(kx, ky), high = Knot(kx, ky + 1);
        low += (Knot(kx + 1, ky) - low) * fx; high += (Knot(kx + 1, ky + 1) - high) * fx;
        return low + (high - low) * fy;
    }

    // ------------------------------------------------------------ onto the picture

    private static float Smooth(float[] of, float x, float y, out int nearest)
    {
        float fx = Math.Max(0f, Math.Min(Wide - 1.001f, x * Fine - 0.5f)), fy = Math.Max(0f, Math.Min(High - 1.001f, y * Fine - 0.5f));
        int ix = (int)fx, iy = (int)fy, at = iy * Wide + ix;
        fx -= ix; fy -= iy;
        nearest = at + (fx > 0.5f ? 1 : 0) + (fy > 0.5f ? Wide : 0);
        float low = of[at] + (of[at + 1] - of[at]) * fx, high = of[at + Wide] + (of[at + Wide + 1] - of[at + Wide]) * fx;
        return low + (high - low) * fy;
    }

    private static byte Whole(float v) => (byte)Math.Max(0f, Math.Min(255f, v + 0.5f));

    /// <summary>Writes the four bytes of a point (first, second, birth, mark) for one kind of damage. All these marks have the number 0: they are as they are.</summary>
    /// <param name="put">The block of the map, its place in the picture, and the number of the point in it.</param>
    private void Each(int size, byte[] to, Action<int, int, Sheet, byte, float, float, byte[], int> put)
    {
        int across = size / 4;
        Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2)) }, part =>
        {
            for (int n = (int)((long)_map.Blocks.Length * part / 16), end = (int)((long)_map.Blocks.Length * (part + 1) / 16); n < end; n++)
            {
                int block = _map.Blocks[n], corner = block / across * 4 * size + block % across * 4;
                for (int i = 0; i < 16; i++)
                {
                    byte kind = _map.Kind(n, i);
                    if ((kind & 3) == 0) continue;
                    (float x, float y) = _map.Place(n, i);
                    if (x < 0f || y < 0f || x >= CaseMap.Wide || y >= CaseMap.High) continue;
                    put(n, i, _sides[kind >> 2 & 1], kind, x, y, to, (corner + i / 4 * size + i % 4) * 4);
                }
            }
        });
    }

    /// <summary>Broken places, over the paint that is there already: what comes first stays.</summary>
    public void Chips(int size, byte[] to) => Each(size, to, (_, _, side, _, x, y, all, at) =>
    {
        float d = Smooth(side.Chip, x, y, out int near);
        if (d > 0.15f || side.ChipBorn[near] == 0 || side.ChipBorn[near] >= all[at + 2]) return;
        float grit = 64f + 22f * Hills(x / 0.45, y / 0.45, _grain) + 14f * Hills(x / 0.2, y / 1.4, _grain + 1);
        (all[at], all[at + 1], all[at + 2], all[at + 3]) = ((byte)(128 + Math.Max(0, Math.Min(127, (int)grit))), Whole(255f * Math.Min(1f, 0.5f - d / Texel)), side.ChipBorn[near], 0);
    });

    public void Cracks(int size, byte[] to) => Each(size, to, (_, _, side, kind, x, y, all, at) =>
    {
        float hole = Smooth(side.Hole, x, y, out int near);
        if (hole < 0.18f && side.ChipBorn[near] != 0) { (all[at], all[at + 1], all[at + 2], all[at + 3]) = (Whole(255f * Math.Min(1f, 0.5f - hole / Texel)), 0, side.ChipBorn[near], 0); if (hole < 0f) return; }
        float d = Smooth(side.Crack, x, y, out near);
        if (d > 1.6f || side.CrackBorn[near] == 0) return;
        float crack = Math.Max(0f, Math.Min(1f, 0.5f - d / Texel)), lip = 0f;
        // Paint does not end at a crack like cut paper: small flakes are gone on both sides of it, more of them at a wide one.
        if ((kind & CaseMap.Paint) != 0 && crack < 0.5f)
        {
            float wide = Math.Min(1f, side.CrackWide[near] / 110f);
            lip = 0.9f * Math.Max(0f, Math.Min(1f, (0.10f + 0.32f * wide + (0.25f + 0.6f * wide) * Hills(x / 1.1, y / 1.1, _grain + 2) + 0.3f * Hills(x / 0.4, y / 0.4, _grain + 3) - Math.Max(0f, d)) / 0.35f));
        }
        if (crack < 0.02f && lip < 0.02f || crack * 255f < all[at] && all[at + 2] < 255) return;
        (all[at], all[at + 1], all[at + 2], all[at + 3]) = (Whole(255f * crack), Whole(255f * lip), side.CrackBorn[near], 0);
    });

    public void Scratched(int size, byte[] to) => Each(size, to, (_, _, side, kind, x, y, all, at) =>
    {
        float d = Smooth(side.Scratch, x, y, out int near), much = Math.Max(0f, Math.Min(1f, 0.55f - d / Texel));
        if (much < 0.04f || side.ScratchBorn[near] == 0) return;
        (all[at], all[at + 1], all[at + 2], all[at + 3]) = (Whole(255f * much), (byte)(side.Shiny[near] + ((kind & CaseMap.Rubber) != 0 ? 128 : 0)), side.ScratchBorn[near], 0);
    });

    public void Dented(int size, byte[] to) => Each(size, to, (n, _, side, kind, x, y, all, at) =>
    {
        if ((kind & CaseMap.Paint) == 0) return;
        float most = 0.02f;
        foreach (Dent dent in side.Dents)
        {
            double dx = x - dent.X, dy = y - dent.Y;
            if (dx * dx + dy * dy > dent.Long * dent.Long * 6) continue;
            double c = Math.Cos(dent.Turn), s = Math.Sin(dent.Turn), u = (dx * c + dy * s) / dent.Long, v = (dy * c - dx * s) / dent.Short, deep = 2 * dent.Deep * Math.Exp(-u * u - v * v);
            // How steep it goes up on the device, and then along the picture's own two ways.
            double sx = deep * (u / dent.Long * c - v / dent.Short * s), sy = deep * (u / dent.Long * s + v / dent.Short * c);
            (float rx, float ry, float ux, float uy) = _map.Ways(n);
            double right = Math.Max(Texel, Math.Sqrt(rx * rx + ry * ry)), up = Math.Max(Texel, Math.Sqrt(ux * ux + uy * uy));
            float a = (float)-(sx * rx + sy * ry) / (float)right, b = (float)-(sx * ux + sy * uy) / (float)up, steep = (float)Math.Sqrt(a * a + b * b);
            if (steep <= most) continue;
            most = steep;
            (all[at], all[at + 1], all[at + 2], all[at + 3]) = ((byte)Math.Max(1f, Whole(128f + a * 85f)), (byte)Math.Max(1f, Whole(128f + b * 85f)), dent.Born, 0);
        }
    });
}
