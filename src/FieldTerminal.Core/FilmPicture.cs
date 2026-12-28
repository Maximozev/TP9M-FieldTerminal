using System;

namespace FieldTerminal.Core;

/// <summary>
/// Packs one picture of a film as a JPEG, straight from the numbers the graphics card draws with (11, 11 and 10 bits of a small float each).
/// One for each thread: it keeps its working memory, so that nothing is left over for the game to clean up.
/// By JoelHauser.</summary>
public sealed unsafe class FilmPicture
{
    private const int Quality = 88;
    /// <summary>What the viewfinder's picture is multiplied by. The film's own curve is made for the light without it.</summary>
    public const float Lift = 1.45f;

    private static readonly byte[] Zigzag =
    [
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
    ];
    private static readonly byte[] LightSteps =
    [
        16, 11, 10, 16, 24, 40, 51, 61, 12, 12, 14, 19, 26, 58, 60, 55, 14, 13, 16, 24, 40, 57, 69, 56, 14, 17, 22, 29, 51, 87, 80, 62,
        18, 22, 37, 56, 68, 109, 103, 77, 24, 35, 55, 64, 81, 104, 113, 92, 49, 64, 78, 87, 103, 121, 120, 101, 72, 92, 95, 98, 112, 100, 103, 99,
    ];
    private static readonly byte[] ColourSteps =
    [
        17, 18, 24, 47, 99, 99, 99, 99, 18, 21, 26, 66, 99, 99, 99, 99, 24, 26, 56, 99, 99, 99, 99, 99, 47, 66, 99, 99, 99, 99, 99, 99,
        99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99,
    ];
    // The usual codes of the standard: how many there are of each length, and what they stand for.
    private static readonly byte[] LightDcBits = [0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0], ColourDcBits = [0, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0], DcValues = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];
    private static readonly byte[] LightAcBits = [0, 2, 1, 3, 3, 2, 4, 3, 5, 5, 4, 4, 0, 0, 1, 0x7D], ColourAcBits = [0, 2, 1, 2, 4, 4, 3, 4, 7, 5, 4, 4, 0, 1, 2, 0x77];
    private static readonly byte[] LightAcValues =
    [
        0x01, 0x02, 0x03, 0x00, 0x04, 0x11, 0x05, 0x12, 0x21, 0x31, 0x41, 0x06, 0x13, 0x51, 0x61, 0x07, 0x22, 0x71, 0x14, 0x32, 0x81, 0x91, 0xA1, 0x08, 0x23, 0x42, 0xB1, 0xC1, 0x15, 0x52, 0xD1, 0xF0,
        0x24, 0x33, 0x62, 0x72, 0x82, 0x09, 0x0A, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x25, 0x26, 0x27, 0x28, 0x29, 0x2A, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3A, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49,
        0x4A, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5A, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6A, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x89,
        0x8A, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98, 0x99, 0x9A, 0xA2, 0xA3, 0xA4, 0xA5, 0xA6, 0xA7, 0xA8, 0xA9, 0xAA, 0xB2, 0xB3, 0xB4, 0xB5, 0xB6, 0xB7, 0xB8, 0xB9, 0xBA, 0xC2, 0xC3, 0xC4, 0xC5,
        0xC6, 0xC7, 0xC8, 0xC9, 0xCA, 0xD2, 0xD3, 0xD4, 0xD5, 0xD6, 0xD7, 0xD8, 0xD9, 0xDA, 0xE1, 0xE2, 0xE3, 0xE4, 0xE5, 0xE6, 0xE7, 0xE8, 0xE9, 0xEA, 0xF1, 0xF2, 0xF3, 0xF4, 0xF5, 0xF6, 0xF7, 0xF8,
        0xF9, 0xFA,
    ];
    private static readonly byte[] ColourAcValues =
    [
        0x00, 0x01, 0x02, 0x03, 0x11, 0x04, 0x05, 0x21, 0x31, 0x06, 0x12, 0x41, 0x51, 0x07, 0x61, 0x71, 0x13, 0x22, 0x32, 0x81, 0x08, 0x14, 0x42, 0x91, 0xA1, 0xB1, 0xC1, 0x09, 0x23, 0x33, 0x52, 0xF0,
        0x15, 0x62, 0x72, 0xD1, 0x0A, 0x16, 0x24, 0x34, 0xE1, 0x25, 0xF1, 0x17, 0x18, 0x19, 0x1A, 0x26, 0x27, 0x28, 0x29, 0x2A, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3A, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48,
        0x49, 0x4A, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5A, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6A, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x82, 0x83, 0x84, 0x85, 0x86, 0x87,
        0x88, 0x89, 0x8A, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98, 0x99, 0x9A, 0xA2, 0xA3, 0xA4, 0xA5, 0xA6, 0xA7, 0xA8, 0xA9, 0xAA, 0xB2, 0xB3, 0xB4, 0xB5, 0xB6, 0xB7, 0xB8, 0xB9, 0xBA, 0xC2, 0xC3,
        0xC4, 0xC5, 0xC6, 0xC7, 0xC8, 0xC9, 0xCA, 0xD2, 0xD3, 0xD4, 0xD5, 0xD6, 0xD7, 0xD8, 0xD9, 0xDA, 0xE2, 0xE3, 0xE4, 0xE5, 0xE6, 0xE7, 0xE8, 0xE9, 0xEA, 0xF2, 0xF3, 0xF4, 0xF5, 0xF6, 0xF7, 0xF8,
        0xF9, 0xFA,
    ];

    // For each value: the code in the upper bits, its length in the lowest five.
    private static readonly uint[] LightDc = Codes(LightDcBits, DcValues), ColourDc = Codes(ColourDcBits, DcValues), LightAc = Codes(LightAcBits, LightAcValues), ColourAc = Codes(ColourAcBits, ColourAcValues);
    private static readonly byte[] LightTable = Table(LightSteps), ColourTable = Table(ColourSteps);
    private static readonly float[] LightScale = Scale(LightTable), ColourScale = Scale(ColourTable);

    private readonly int _wide, _high, _across, _down;
    private readonly byte[] _head;
    private readonly FilmColours _colours;
    private readonly float[] _y, _cb, _cr, _block = new float[64];
    private readonly int[] _steps = new int[64];
    private byte[] _out;
    private int _at, _bits;
    private uint _held;

    public FilmPicture(int wide, int high, PictureLook? look = null)
    {
        _colours = new FilmColours(look);
        (_wide, _high, _across, _down) = (wide, high, (wide + 15) / 16, (high + 15) / 16);
        // A row of blocks at a time.
        _y = new float[_across * 16 * 16];
        _cb = new float[_across * 8 * 8];
        _cr = new float[_across * 8 * 8];
        _out = new byte[wide * high / 2 + 4096];
        _head = Head(wide, high);
    }

    /// <summary>The packed picture: only the first bytes of it, as many as <see cref="Pack"/> has returned.</summary>
    public byte[] Packed => _out;

    /// <param name="seen">Four bytes for each point, the lowest row first.</param>
    public int Pack(byte[] seen)
    {
        if (seen.Length < _wide * _high * 4) throw new ArgumentException($"{seen.Length} bytes are too few for {_wide} x {_high}");
        Buffer.BlockCopy(_head, 0, _out, 0, _head.Length);
        (_at, _bits, _held) = (_head.Length, 0, 0);
        int y = 0, cb = 0, cr = 0, wide = _across * 16, half = _across * 8;
        for (int row = 0; row < _down; row++)
        {
            Read(seen, row * 16);
            // More than a row of blocks can ever need.
            if (_out.Length - _at < _across * 6 * 64 * 4) Array.Resize(ref _out, _out.Length * 2 + _across * 6 * 64 * 4);
            fixed (float* light = _y, blue = _cb, red = _cr)
                for (int x = 0; x < _across; x++)
                {
                    float* at = light + x * 16;
                    Block(at, wide, LightScale, LightDc, LightAc, ref y);
                    Block(at + 8, wide, LightScale, LightDc, LightAc, ref y);
                    Block(at + 8 * wide, wide, LightScale, LightDc, LightAc, ref y);
                    Block(at + 8 * wide + 8, wide, LightScale, LightDc, LightAc, ref y);
                    Block(blue + x * 8, half, ColourScale, ColourDc, ColourAc, ref cb);
                    Block(red + x * 8, half, ColourScale, ColourDc, ColourAc, ref cr);
                }
        }
        if (_bits > 0) Put(0x7F, 7);
        _out[_at++] = 0xFF;
        _out[_at++] = 0xD9;
        return _at;
    }

    /// <summary>Sixteen rows, from the top, as light and colour. At the edges the last point goes on.</summary>
    private void Read(byte[] seen, int top)
    {
        int wide = _across * 16, half = _across * 8;
        float strong = _colours.Saturation;
        fixed (byte* all = seen, big = _colours.Tones11, small = _colours.Tones10)
        fixed (float* light = _y, blue = _cb, red = _cr)
        {
            for (int i = 0; i < _cb.Length; i++) blue[i] = red[i] = 0f;
            for (int line = 0; line < 16; line++)
            {
                uint* from = (uint*)all + (long)(_high - 1 - Math.Min(top + line, _high - 1)) * _wide;
                float* y = light + line * wide, cb = blue + line / 2 * half, cr = red + line / 2 * half;
                for (int x = 0; x < wide; x++)
                {
                    uint point = from[x < _wide ? x : _wide - 1];
                    int r = big[point & 2047], g = big[point >> 11 & 2047], b = small[point >> 22];
                    y[x] = 0.299f * r + 0.587f * g + 0.114f * b - 128f;
                    // The colour of four points together.
                    cb[x >> 1] += (-0.0421840f * r - 0.0828160f * g + 0.125f * b) * strong;
                    cr[x >> 1] += (0.125f * r - 0.1046720f * g - 0.0203280f * b) * strong;
                }
            }
        }
    }

    private void Block(float* from, int stride, float[] scale, uint[] dc, uint[] ac, ref int before)
    {
        fixed (float* b = _block)
        fixed (int* steps = _steps)
        {
            for (int y = 0; y < 8; y++)
            {
                float* a = from + y * stride, t = b + y * 8;
                Waves(a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7], t, 1);
            }
            for (int x = 0; x < 8; x++) { float* t = b + x; Waves(t[0], t[8], t[16], t[24], t[32], t[40], t[48], t[56], t, 8); }
            int last = 0;
            fixed (float* by = scale)
            fixed (byte* order = Zigzag)
                for (int i = 0; i < 64; i++)
                {
                    float v = b[order[i]] * by[i];
                    int step = (int)(v < 0f ? v - 0.5f : v + 0.5f);
                    steps[i] = step;
                    if (step != 0) last = i;
                }
            int change = steps[0] - before;
            before = steps[0];
            int size = Size(change);
            Put(dc[size]);
            if (size > 0) Put((uint)(change < 0 ? change + (1 << size) - 1 : change), size);
            int none = 0;
            for (int i = 1; i <= last; i++)
            {
                int step = steps[i];
                if (step == 0) { none++; continue; }
                for (; none > 15; none -= 16) Put(ac[0xF0]);
                size = Size(step);
                Put(ac[none << 4 | size]);
                Put((uint)(step < 0 ? step + (1 << size) - 1 : step), size);
                none = 0;
            }
            if (last < 63) Put(ac[0]);
        }
    }

    /// <summary>Eight points as waves (the quick way of Arai, Agui and Nakajima; the steps make up for its scale).</summary>
    private static void Waves(float a, float b, float c, float d, float e, float f, float g, float h, float* to, int step)
    {
        float s0 = a + h, d0 = a - h, s1 = b + g, d1 = b - g, s2 = c + f, d2 = c - f, s3 = d + e, d3 = d - e;
        float p0 = s0 + s3, p3 = s0 - s3, p1 = s1 + s2, p2 = s1 - s2, z = (p2 + p3) * 0.707106781f;
        to[0] = p0 + p1;
        to[4 * step] = p0 - p1;
        to[2 * step] = p3 + z;
        to[6 * step] = p3 - z;
        p0 = d3 + d2;
        p1 = d2 + d1;
        p2 = d1 + d0;
        float z5 = (p0 - p2) * 0.382683433f, z2 = p0 * 0.541196100f + z5, z4 = p2 * 1.306562965f + z5, z3 = p1 * 0.707106781f, z11 = d0 + z3, z13 = d0 - z3;
        to[5 * step] = z13 + z2;
        to[3 * step] = z13 - z2;
        to[step] = z11 + z4;
        to[7 * step] = z11 - z4;
    }

    private static int Size(int v)
    {
        if (v < 0) v = -v;
        int size = 0;
        while (v != 0) { size++; v >>= 1; }
        return size;
    }

    private void Put(uint code) => Put(code >> 5, (int)(code & 31));

    private void Put(uint value, int bits)
    {
        _held = _held << bits | value & (1u << bits) - 1u;
        _bits += bits;
        while (_bits >= 8)
        {
            _bits -= 8;
            byte done = (byte)(_held >> _bits);
            _out[_at++] = done;
            if (done == 0xFF) _out[_at++] = 0; // or it would be taken for a mark
        }
    }

    private static uint[] Codes(byte[] bits, byte[] values)
    {
        var codes = new uint[256];
        uint code = 0;
        for (int length = 1, at = 0; length <= 16; length++, code <<= 1)
            for (int i = 0; i < bits[length - 1]; i++) codes[values[at++]] = code++ << 5 | (uint)length;
        return codes;
    }

    /// <summary>What each of the card's small numbers looks like in the end.</summary>
    /// <param name="fine">Bits behind the point; five more say how large the number is.</param>

    private static byte[] Table(byte[] steps)
    {
        var table = new byte[64];
        for (int i = 0; i < 64; i++) table[i] = (byte)Math.Clamp((steps[Zigzag[i]] * (200 - 2 * Quality) + 50) / 100, 1, 255);
        return table;
    }

    private static float[] Scale(byte[] table)
    {
        float[] waves = [1f, 1.387039845f, 1.306562965f, 1.175875602f, 1f, 0.785694958f, 0.541196100f, 0.275899379f];
        var scale = new float[64];
        for (int i = 0; i < 64; i++) scale[i] = 1f / (table[i] * waves[Zigzag[i] >> 3] * waves[Zigzag[i] & 7] * 8f);
        return scale;
    }

    private static byte[] Head(int wide, int high)
    {
        static byte[] Codes(byte kind, byte[] bits, byte[] values) => [kind, .. bits, .. values];
        byte[] codes = [.. Codes(0x00, LightDcBits, DcValues), .. Codes(0x10, LightAcBits, LightAcValues), .. Codes(0x01, ColourDcBits, DcValues), .. Codes(0x11, ColourAcBits, ColourAcValues)];
        int length = codes.Length + 2;
        return
        [
            0xFF, 0xD8, 0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0,
            0xFF, 0xDB, 0, 132, 0, .. LightTable, 1, .. ColourTable,
            0xFF, 0xC0, 0, 17, 8, (byte)(high >> 8), (byte)high, (byte)(wide >> 8), (byte)wide, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1,
            0xFF, 0xC4, (byte)(length >> 8), (byte)length, .. codes,
            0xFF, 0xDA, 0, 12, 3, 1, 0x00, 2, 0x11, 3, 0x11, 0, 63, 0,
        ];
    }
}
