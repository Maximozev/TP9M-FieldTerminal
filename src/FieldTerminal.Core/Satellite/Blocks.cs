using System;

namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

/// <summary>
/// Packs pixels the way graphics cards read them, four by four: an eighth of the memory and of the time to hand them over (DXT1), or a
/// quarter with transparency (DXT5). Unity can only do it on the thread the game draws on.
/// </summary>
public static unsafe class Blocks
{
    public static int Size(int wide, int high, int levels, bool clear)
    {
        int all = 0;
        for (int i = 0; i < levels; i++, wide = Math.Max(1, wide / 2), high = Math.Max(1, high / 2)) all += ((wide + 3) / 4) * ((high + 3) / 4) * (clear ? 16 : 8);
        return all;
    }

    /// <summary>How often it can be halved and still be made of whole blocks.</summary>
    public static int Levels(int wide, int high, int most)
    {
        int levels = 1;
        while (levels < most && wide % 8 == 0 && high % 8 == 0) { wide /= 2; high /= 2; levels++; }
        return levels;
    }

    /// <summary>Packs all levels, each half the size of the one before. The pixels are used up on the way.</summary>
    public static void Pack(uint[] pixels, int wide, int high, int levels, bool clear, byte[] to)
    {
        if (pixels.Length < wide * high || to.Length < Size(wide, high, levels, clear)) throw new ArgumentException("too small");
        fixed (uint* p = pixels)
        fixed (byte* o = to)
        {
            byte* at = o;
            for (int level = 0; level < levels; level++)
            {
                if (level > 0) { Halve(p, wide, high); wide /= 2; high /= 2; }
                for (int y = 0; y < high; y += 4)
                    for (int x = 0; x < wide; x += 4)
                    {
                        uint* from = p + y * wide + x;
                        if (clear) { Clear(from, wide, at); at += 8; }
                        Colours(from, wide, at);
                        at += 8;
                    }
            }
        }
    }

    private static void Halve(uint* p, int wide, int high)
    {
        uint* o = p;
        for (int y = 0; y + 1 < high; y += 2)
        {
            uint* a = p + y * wide, b = a + wide;
            for (int x = 0; x + 1 < wide; x += 2, a += 2, b += 2)
            {
                // Red with blue, and green with alpha, are far enough apart to be added up together.
                uint rb = (a[0] & 0xFF00FF) + (a[1] & 0xFF00FF) + (b[0] & 0xFF00FF) + (b[1] & 0xFF00FF) + 0x20002;
                uint ga = (a[0] >> 8 & 0xFF00FF) + (a[1] >> 8 & 0xFF00FF) + (b[0] >> 8 & 0xFF00FF) + (b[1] >> 8 & 0xFF00FF) + 0x20002;
                *o++ = rb >> 2 & 0xFF00FF | (ga >> 2 & 0xFF00FF) << 8;
            }
        }
    }

    private static void Colours(uint* from, int stride, byte* to)
    {
        int lr = 255, lg = 255, lb = 255, hr = 0, hg = 0, hb = 0, sr = 0, sg = 0, sb = 0;
        int* c = stackalloc int[48];
        for (int y = 0, i = 0; y < 4; y++)
            for (int x = 0; x < 4; x++, i += 3)
            {
                uint v = from[y * stride + x];
                int r = (int)(v & 255), g = (int)(v >> 8 & 255), b = (int)(v >> 16 & 255);
                c[i] = r; c[i + 1] = g; c[i + 2] = b;
                sr += r; sg += g; sb += b;
                if (r < lr) lr = r; if (r > hr) hr = r;
                if (g < lg) lg = g; if (g > hg) hg = g;
                if (b < lb) lb = b; if (b > hb) hb = b;
            }
        // From the darkest to the lightest corner of the box around them, or across it when red or blue goes against green.
        int withR = 0, withB = 0;
        for (int i = 0; i < 48; i += 3) { int g = c[i + 1] * 16 - sg; withR += (c[i] * 16 - sr >> 4) * g; withB += (c[i + 2] * 16 - sb >> 4) * g; }
        int ir = hr - lr >> 4, ig = hg - lg >> 4, ib = hb - lb >> 4;
        hr -= ir; lr += ir; hg -= ig; lg += ig; hb -= ib; lb += ib;
        if (withR < 0) (hr, lr) = (lr, hr);
        if (withB < 0) (hb, lb) = (lb, hb);
        int one = Short(hr, hg, hb), two = Short(lr, lg, lb);
        uint picks = 0;
        if (one != two)
        {
            if (one < two) (one, two) = (two, one);
            int ar = (one >> 11) * 527 + 23 >> 6, ag = (one >> 5 & 63) * 259 + 33 >> 6, ab = (one & 31) * 527 + 23 >> 6;
            int br = (two >> 11) * 527 + 23 >> 6, bg = (two >> 5 & 63) * 259 + 33 >> 6, bb = (two & 31) * 527 + 23 >> 6;
            int dr = ar - br, dg = ag - bg, db = ab - bb, whole = dr * dr + dg * dg + db * db;
            for (int i = 0, k = 0; i < 48; i += 3, k += 2)
            {
                int along = ((c[i] - br) * dr + (c[i + 1] - bg) * dg + (c[i + 2] - bb) * db) * 6;
                // Quarters of the way: the second colour, a third, two thirds, the first.
                picks |= (along < whole ? 1u : along < 3 * whole ? 3u : along < 5 * whole ? 2u : 0u) << k;
            }
        }
        to[0] = (byte)one; to[1] = (byte)(one >> 8); to[2] = (byte)two; to[3] = (byte)(two >> 8);
        *(uint*)(to + 4) = picks;
    }

    private static int Short(int r, int g, int b) => (r * 31 + 127) / 255 << 11 | (g * 63 + 127) / 255 << 5 | (b * 31 + 127) / 255;

    private static void Clear(uint* from, int stride, byte* to)
    {
        int low = 255, high = 0;
        for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) { int a = (int)(from[y * stride + x] >> 24); if (a < low) low = a; if (a > high) high = a; }
        to[0] = (byte)high; to[1] = (byte)low;
        ulong picks = 0;
        if (high != low)
            for (int i = 0; i < 16; i++)
            {
                int a = (int)(from[(i >> 2) * stride + (i & 3)] >> 24), part = ((high - a) * 7 + (high - low) / 2) / (high - low); // 0: all of it, 7: none
                picks |= (ulong)(part == 0 ? 0 : part == 7 ? 1 : part + 1) << 3 * i;
            }
        for (int i = 0; i < 6; i++) to[2 + i] = (byte)(picks >> 8 * i);
    }
}
