namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

/// <summary>
/// Reads the pictures of Satellite's map, which are WebP files. Neither Unity nor the runtimes of the game can do that, and a program from
/// elsewhere would have to be shipped along. This reads what those files hold: one still picture with losses (VP8, RFC 6386), without
/// transparency. Anything else is refused. One of them works on one thread, and keeps its memory for the next picture.
/// </summary>
public sealed unsafe class Vp8Picture
{
    // Around the planes is an edge: one line above, one column on the left, and room for the four pixels to the upper right of a block.
    private const int Edge = 16;
    private const int Dc = 0, Up = 1, Left = 2, Both = 3, Small = 4;

    private struct Quant { public int Y1Dc, Y1Ac, Y2Dc, Y2Ac, UvDc, UvAc; }

    private readonly byte[] _chances = new byte[4 * 8 * 3 * 11];
    private readonly Quant[] _quants = new Quant[4];
    private readonly int[] _segmentQuant = new int[4], _segmentLevel = new int[4], _refDelta = new int[4], _modeDelta = new int[4];
    private readonly byte[] _segmentChance = new byte[3];
    private readonly short[] _numbers = new short[25 * 16];
    private readonly byte[] _modes = new byte[16];
    private readonly byte[] _leftFull = new byte[9], _leftModes = new byte[4];
    private byte[] _topFull = [], _topModes = [], _levels = [], _inner = [];
    private byte[] _y = [], _u = [], _v = [];
    private readonly Bits _head = new();
    private readonly Bits[] _parts = [new(), new(), new(), new(), new(), new(), new(), new()];

    public int Width { get; private set; }
    public int Height { get; private set; }
    public byte[] Y => _y;
    public byte[] U => _u;
    public byte[] V => _v;
    public int YStride { get; private set; }
    public int UvStride { get; private set; }
    public int YStart => YStride + Edge;
    public int UvStart => UvStride + Edge;

    public static bool IsWebp(byte[] file, int length) => length > 20 && file[0] == 'R' && file[1] == 'I' && file[2] == 'F' && file[3] == 'F' && file[8] == 'W' && file[9] == 'E' && file[10] == 'B' && file[11] == 'P';

    /// <summary>False when it is not such a picture. A damaged one may come out wrong, but never does harm.</summary>
    public bool Read(byte[] file, int length)
    {
        if (!IsWebp(file, length)) return false;
        for (int at = 12; at + 8 <= length;)
        {
            int size = file[at + 4] | file[at + 5] << 8 | file[at + 6] << 16 | file[at + 7] << 24;
            if (size < 0 || size > length - at - 8) size = length - at - 8; // cut off or damaged
            if (file[at] == 'V' && file[at + 1] == 'P' && file[at + 2] == '8' && file[at + 3] == ' ') return Frame(file, at + 8, at + 8 + size);
            at += 8 + size + (size & 1);
        }
        return false;
    }

    private bool Frame(byte[] file, int at, int end)
    {
        if (end - at < 10) return false;
        int tag = file[at] | file[at + 1] << 8 | file[at + 2] << 16;
        if ((tag & 1) != 0 || file[at + 3] != 0x9D || file[at + 4] != 0x01 || file[at + 5] != 0x2A) return false;
        (Width, Height) = ((file[at + 6] | file[at + 7] << 8) & 0x3FFF, (file[at + 8] | file[at + 9] << 8) & 0x3FFF);
        int first = tag >> 5, wide = Width + 15 >> 4, high = Height + 15 >> 4;
        at += 10;
        if (Width == 0 || Height == 0 || Width > 4096 || Height > 4096 || at + first > end) return false;
        Prepare(wide, high);

        Bits b = _head;
        b.Start(file, at, at + first);
        b.Flag(); // the kind of colours, there is only one
        b.Flag(); // whether values can run over; they are always kept in range here
        bool segments = b.Flag(), segmentMap = false, segmentAbsolute = false;
        Array.Clear(_segmentQuant, 0, 4);
        Array.Clear(_segmentLevel, 0, 4);
        for (int i = 0; i < 3; i++) _segmentChance[i] = 255;
        if (segments)
        {
            segmentMap = b.Flag();
            if (b.Flag())
            {
                segmentAbsolute = b.Flag();
                for (int i = 0; i < 4; i++) _segmentQuant[i] = b.Flag() ? b.Signed(7) : 0;
                for (int i = 0; i < 4; i++) _segmentLevel[i] = b.Flag() ? b.Signed(6) : 0;
            }
            if (segmentMap) for (int i = 0; i < 3; i++) _segmentChance[i] = b.Flag() ? (byte)b.Number(8) : (byte)255;
        }
        bool simple = b.Flag();
        int level = b.Number(6), sharpness = b.Number(3);
        bool deltas = b.Flag();
        Array.Clear(_refDelta, 0, 4);
        Array.Clear(_modeDelta, 0, 4);
        if (deltas && b.Flag())
        {
            for (int i = 0; i < 4; i++) if (b.Flag()) _refDelta[i] = b.Signed(6);
            for (int i = 0; i < 4; i++) if (b.Flag()) _modeDelta[i] = b.Signed(6);
        }

        int parts = 1 << b.Number(2), sizes = at + first, from = sizes + 3 * (parts - 1);
        if (from > end) return false;
        for (int i = 0; i < parts; i++)
        {
            int size = i == parts - 1 ? end - from : file[sizes + 3 * i] | file[sizes + 3 * i + 1] << 8 | file[sizes + 3 * i + 2] << 16;
            int to = Math.Min(end, from + size);
            _parts[i].Start(file, from, to);
            from = to;
        }

        int baseQuant = b.Number(7), y1Dc = Delta(b), y2Dc = Delta(b), y2Ac = Delta(b), uvDc = Delta(b), uvAc = Delta(b);
        for (int i = 0; i < 4; i++)
        {
            int q = segments ? segmentAbsolute ? _segmentQuant[i] : baseQuant + _segmentQuant[i] : baseQuant;
            _quants[i] = new Quant
            {
                Y1Dc = Vp8Tables.Dc[Place(q + y1Dc, 127)], Y1Ac = Vp8Tables.Ac[Place(q, 127)], Y2Dc = Vp8Tables.Dc[Place(q + y2Dc, 127)] * 2,
                Y2Ac = Math.Max(8, Vp8Tables.Ac[Place(q + y2Ac, 127)] * 155 / 100), UvDc = Vp8Tables.Dc[Place(q + uvDc, 117)], UvAc = Vp8Tables.Ac[Place(q + uvAc, 127)],
            };
        }
        b.Flag(); // whether the next picture goes on with these chances; there is none
        for (int i = 0; i < _chances.Length; i++) _chances[i] = b.Bit(Vp8Tables.Updates[i]) != 0 ? (byte)b.Number(8) : Vp8Tables.Coefficients[i];
        int skipChance = b.Flag() ? b.Number(8) : -1;

        fixed (byte* yPlane = _y, uPlane = _u, vPlane = _v, chances = _chances)
        fixed (short* numbers = _numbers)
        {
            for (int row = 0; row < high; row++)
            {
                Bits p = _parts[row & parts - 1];
                Array.Clear(_leftFull, 0, 9);
                Array.Clear(_leftModes, 0, 4);
                for (int column = 0; column < wide; column++)
                {
                    int segment = !segmentMap ? 0 : b.Bit(_segmentChance[0]) == 0 ? b.Bit(_segmentChance[1]) : 2 + b.Bit(_segmentChance[2]);
                    bool skip = skipChance >= 0 && b.Bit(skipChance) != 0;
                    int mode = b.Bit(145) == 0 ? Small : b.Bit(156) != 0 ? b.Bit(128) != 0 ? Both : Left : b.Bit(163) != 0 ? Up : Dc;
                    ReadModes(b, mode, column);
                    int uvMode = b.Bit(142) == 0 ? Dc : b.Bit(114) == 0 ? Up : b.Bit(183) == 0 ? Left : Both;

                    bool full = false;
                    if (!skip) full = ReadNumbers(p, chances, numbers, mode == Small, column, ref _quants[segment]);
                    else
                    {
                        for (int i = 0; i < 8; i++) _leftFull[i] = _topFull[column * 9 + i] = 0;
                        if (mode != Small) _leftFull[8] = _topFull[column * 9 + 8] = 0;
                    }

                    byte* y = yPlane + YStart + row * 16 * YStride + column * 16;
                    if (mode == Small) DrawSmall(y, numbers, full, row, column == wide - 1);
                    else
                    {
                        Predict(y, YStride, 16, mode, row > 0, column > 0);
                        if (full) for (int i = 0; i < 16; i++) Add(numbers + i * 16, y + (i >> 2) * 4 * YStride + (i & 3) * 4, YStride);
                    }
                    byte* u = uPlane + UvStart + row * 8 * UvStride + column * 8, v = vPlane + UvStart + row * 8 * UvStride + column * 8;
                    Predict(u, UvStride, 8, uvMode, row > 0, column > 0);
                    Predict(v, UvStride, 8, uvMode, row > 0, column > 0);
                    if (full)
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            Add(numbers + (16 + i) * 16, u + (i >> 1) * 4 * UvStride + (i & 1) * 4, UvStride);
                            Add(numbers + (20 + i) * 16, v + (i >> 1) * 4 * UvStride + (i & 1) * 4, UvStride);
                        }
                        Array.Clear(_numbers, 0, _numbers.Length);
                    }

                    int smooth = segments ? segmentAbsolute ? _segmentLevel[segment] : level + _segmentLevel[segment] : level;
                    if (deltas) smooth += _refDelta[0] + (mode == Small ? _modeDelta[0] : 0);
                    _levels[row * wide + column] = (byte)(level == 0 ? 0 : Math.Clamp(smooth, 0, 63));
                    _inner[row * wide + column] = (byte)(mode == Small || full ? 1 : 0);
                }
            }
            // Only now: a block is predicted from its neighbours as they were before this.
            if (level > 0) Smooth(yPlane, uPlane, vPlane, wide, high, sharpness, simple);
        }
        return true;
    }

    private static int Place(int q, int most) => q < 0 ? 0 : q > most ? most : q;
    private static int Delta(Bits b) => b.Flag() ? b.Signed(4) : 0;

    private void Prepare(int wide, int high)
    {
        (YStride, UvStride) = (wide * 16 + 2 * Edge, wide * 8 + 2 * Edge);
        int y = YStride * (high * 16 + 2), uv = UvStride * (high * 8 + 2);
        if (_y.Length < y) _y = new byte[y];
        if (_u.Length < uv) (_u, _v) = (new byte[uv], new byte[uv]);
        if (_topFull.Length < wide * 9) (_topFull, _topModes) = (new byte[wide * 9], new byte[wide * 4]);
        if (_levels.Length < wide * high) (_levels, _inner) = (new byte[wide * high], new byte[wide * high]);
        Array.Clear(_topFull, 0, _topFull.Length);
        Array.Clear(_topModes, 0, _topModes.Length);
        Array.Clear(_numbers, 0, _numbers.Length);
        // What the first blocks are predicted from: 127 above the picture, 129 on its left.
        Border(_y, YStride, high * 16);
        Border(_u, UvStride, high * 8);
        Border(_v, UvStride, high * 8);
    }

    private static void Border(byte[] plane, int stride, int high)
    {
        for (int i = 0; i < stride; i++) plane[i] = 127;
        for (int row = 1; row <= high; row++) plane[row * stride + Edge - 1] = 129;
    }

    // ---- How each block is predicted -----------------------------------------------------------------------------------------------

    // Small blocks: 0 average, 1 both, 2 from above, 3 from the left, then the slanted ones: 4 down left, 5 down right, 6 steeply right, 7 steeply left, 8 flat down, 9 flat up.
    private void ReadModes(Bits b, int mode, int column)
    {
        int top = column * 4;
        if (mode != Small)
        {
            byte same = (byte)(mode switch { Up => 2, Left => 3, Both => 1, _ => 0 });
            for (int i = 0; i < 4; i++) _topModes[top + i] = _leftModes[i] = same;
            return;
        }
        byte[] chance = Vp8Tables.SmallModes;
        for (int i = 0; i < 16; i++)
        {
            int p = (_topModes[top + (i & 3)] * 10 + _leftModes[i >> 2]) * 9, found;
            if (b.Bit(chance[p]) == 0) found = 0;
            else if (b.Bit(chance[p + 1]) == 0) found = 1;
            else if (b.Bit(chance[p + 2]) == 0) found = 2;
            else if (b.Bit(chance[p + 3]) == 0) found = b.Bit(chance[p + 4]) == 0 ? 3 : b.Bit(chance[p + 5]) == 0 ? 5 : 6;
            else found = b.Bit(chance[p + 6]) == 0 ? 4 : b.Bit(chance[p + 7]) == 0 ? 7 : b.Bit(chance[p + 8]) == 0 ? 8 : 9;
            _modes[i] = _topModes[top + (i & 3)] = _leftModes[i >> 2] = (byte)found;
        }
    }

    private static void Predict(byte* to, int stride, int size, int mode, bool hasTop, bool hasLeft)
    {
        byte* top = to - stride;
        switch (mode)
        {
            case Up:
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) to[y * stride + x] = top[x];
                return;
            case Left:
                for (int y = 0; y < size; y++) { byte* line = to + y * stride; byte from = line[-1]; for (int x = 0; x < size; x++) line[x] = from; }
                return;
            case Both:
                int corner = top[-1];
                for (int y = 0; y < size; y++) { byte* line = to + y * stride; int from = line[-1] - corner; for (int x = 0; x < size; x++) line[x] = Byte(from + top[x]); }
                return;
        }
        int sum = 0, count = 0;
        if (hasTop) { for (int i = 0; i < size; i++) sum += top[i]; count += size; }
        if (hasLeft) { for (int i = 0; i < size; i++) sum += to[i * stride - 1]; count += size; }
        byte flat = (byte)(count == 0 ? 128 : (sum + count / 2) / count);
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) to[y * stride + x] = flat;
    }

    private void DrawSmall(byte* to, short* numbers, bool full, int row, bool last)
    {
        int stride = YStride;
        // The pixels above on the right. The lower blocks on the right side use the same ones: their own neighbours are not drawn yet.
        byte* right = stackalloc byte[4];
        byte* above = to - stride;
        for (int i = 0; i < 4; i++) right[i] = row > 0 && last ? above[15] : above[16 + i];
        byte* edge = stackalloc byte[13]; // from the lower left up, the corner, then to the right
        for (int i = 0; i < 16; i++)
        {
            byte* at = to + (i >> 2) * 4 * stride + (i & 3) * 4;
            byte* e = edge + 4;
            for (int k = 0; k < 4; k++) edge[k] = at[(3 - k) * stride - 1];
            for (int k = -1; k < 4; k++) e[k + 1] = at[k - stride];
            for (int k = 0; k < 4; k++) e[5 + k] = (i & 3) == 3 ? right[k] : at[4 + k - stride];
            PredictSmall(at, stride, e, _modes[i]);
            if (full) Add(numbers + i * 16, at, stride);
        }
    }

    private static byte Three(byte* e) => (byte)(e[-1] + 2 * e[0] + e[1] + 2 >> 2);
    private static byte Two(byte* e) => (byte)(e[0] + e[1] + 1 >> 1);

    /// <param name="e">The corner. After it what lies above, before it what lies on the left, going down.</param>
    private static void PredictSmall(byte* to, int s, byte* e, int mode)
    {
        byte* a = e + 1, b = to + s, c = b + s, d = c + s;
        switch (mode)
        {
            case 0:
                int sum = 4;
                for (int i = 0; i < 4; i++) sum += a[i] + e[-1 - i];
                byte flat = (byte)(sum >> 3);
                for (int i = 0; i < 4; i++) to[i] = b[i] = c[i] = d[i] = flat;
                break;
            case 1:
                for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) to[y * s + x] = Byte(e[-1 - y] + a[x] - e[0]);
                break;
            case 2:
                for (int x = 0; x < 4; x++) to[x] = b[x] = c[x] = d[x] = Three(a + x);
                break;
            case 3:
                byte l0 = Three(e - 1), l1 = Three(e - 2), l2 = Three(e - 3), l3 = (byte)(e[-3] + 3 * e[-4] + 2 >> 2);
                for (int x = 0; x < 4; x++) (to[x], b[x], c[x], d[x]) = (l0, l1, l2, l3);
                break;
            case 4:
                to[0] = Three(a + 1);
                to[1] = b[0] = Three(a + 2);
                to[2] = b[1] = c[0] = Three(a + 3);
                to[3] = b[2] = c[1] = d[0] = Three(a + 4);
                b[3] = c[2] = d[1] = Three(a + 5);
                c[3] = d[2] = Three(a + 6);
                d[3] = (byte)(a[6] + 3 * a[7] + 2 >> 2);
                break;
            case 5:
                d[0] = Three(e - 3);
                d[1] = c[0] = Three(e - 2);
                d[2] = c[1] = b[0] = Three(e - 1);
                d[3] = c[2] = b[1] = to[0] = Three(e);
                c[3] = b[2] = to[1] = Three(e + 1);
                b[3] = to[2] = Three(e + 2);
                to[3] = Three(e + 3);
                break;
            case 6:
                d[0] = Three(e - 2);
                c[0] = Three(e - 1);
                d[1] = b[0] = Three(e);
                c[1] = to[0] = Two(e);
                d[2] = b[1] = Three(e + 1);
                c[2] = to[1] = Two(e + 1);
                d[3] = b[2] = Three(e + 2);
                c[3] = to[2] = Two(e + 2);
                b[3] = Three(e + 3);
                to[3] = Two(e + 3);
                break;
            case 7:
                to[0] = Two(a);
                b[0] = Three(a + 1);
                c[0] = to[1] = Two(a + 1);
                b[1] = d[0] = Three(a + 2);
                c[1] = to[2] = Two(a + 2);
                d[1] = b[2] = Three(a + 3);
                c[2] = to[3] = Two(a + 3);
                d[2] = b[3] = Three(a + 4);
                c[3] = Three(a + 5);
                d[3] = Three(a + 6);
                break;
            case 8:
                d[0] = Two(e - 4);
                d[1] = Three(e - 3);
                c[0] = d[2] = Two(e - 3);
                c[1] = d[3] = Three(e - 2);
                c[2] = b[0] = Two(e - 2);
                c[3] = b[1] = Three(e - 1);
                b[2] = to[0] = Two(e - 1);
                b[3] = to[1] = Three(e);
                to[2] = Three(e + 1);
                to[3] = Three(e + 2);
                break;
            default:
                to[0] = Two(e - 2);
                to[1] = Three(e - 2);
                to[2] = b[0] = Two(e - 3);
                to[3] = b[1] = Three(e - 3);
                b[2] = c[0] = Two(e - 4);
                b[3] = c[1] = (byte)(e[-3] + 3 * e[-4] + 2 >> 2);
                c[2] = c[3] = d[0] = d[1] = d[2] = d[3] = e[-4];
                break;
        }
    }

    private static byte Byte(int v) => (byte)((v & ~255) == 0 ? v : v < 0 ? 0 : 255);

    // ---- What is added to that -----------------------------------------------------------------------------------------------------

    private static readonly byte[] Way = [0, 1, 4, 8, 5, 2, 3, 6, 9, 12, 13, 10, 7, 11, 14, 15];
    private static readonly byte[] Bands = [0, 1, 2, 3, 6, 4, 5, 6, 6, 6, 6, 6, 6, 6, 6, 7, 0];
    private static readonly byte[][] Long = [[173, 148, 140], [176, 155, 140, 135], [180, 157, 141, 134, 130], [254, 254, 243, 230, 196, 177, 153, 140, 133, 130, 129]];

    private bool ReadNumbers(Bits p, byte* chances, short* to, bool small, int column, ref Quant q)
    {
        int top = column * 9, any = 0, first = 0, kind = 3;
        if (!small)
        {
            // The averages of the sixteen blocks come as a block of their own.
            short* y2 = to + 24 * 16;
            int n = Block(p, chances + 8 * 33, _topFull[top + 8] + _leftFull[8], q.Y2Dc, q.Y2Ac, 0, y2);
            _topFull[top + 8] = _leftFull[8] = (byte)(n > 0 ? 1 : 0);
            if (n > 0) { Spread(y2, to); any = 1; }
            (first, kind) = (1, 0);
        }
        for (int i = 0; i < 16; i++)
        {
            int n = Block(p, chances + kind * 8 * 33, _topFull[top + (i & 3)] + _leftFull[i >> 2], q.Y1Dc, q.Y1Ac, first, to + i * 16);
            _topFull[top + (i & 3)] = _leftFull[i >> 2] = (byte)(n > first ? 1 : 0);
            if (n > first) any = 1;
        }
        for (int plane = 0; plane < 2; plane++)
        for (int i = 0; i < 4; i++)
        {
            int up = top + 4 + plane * 2 + (i & 1), left = 4 + plane * 2 + (i >> 1);
            int n = Block(p, chances + 2 * 8 * 33, _topFull[up] + _leftFull[left], q.UvDc, q.UvAc, 0, to + (16 + plane * 4 + i) * 16);
            _topFull[up] = _leftFull[left] = (byte)(n > 0 ? 1 : 0);
            if (n > 0) any = 1;
        }
        return any != 0;
    }

    /// <summary>Returns how far the block goes: 0 for an empty one.</summary>
    private static int Block(Bits b, byte* chances, int around, int dc, int ac, int n, short* to)
    {
        byte* p = chances + Bands[n] * 33 + around * 11;
        while (n < 16)
        {
            if (b.Bit(p[0]) == 0) return n;
            while (b.Bit(p[1]) == 0)
            {
                if (++n == 16) return 16;
                p = chances + Bands[n] * 33;
            }
            int v;
            byte* next = chances + Bands[n + 1] * 33;
            if (b.Bit(p[2]) == 0) { v = 1; p = next + 11; }
            else { v = Large(b, p); p = next + 22; }
            if (b.Bit(128) != 0) v = -v;
            to[Way[n]] = (short)(v * (n > 0 ? ac : dc));
            n++;
        }
        return 16;
    }

    private static int Large(Bits b, byte* p)
    {
        if (b.Bit(p[3]) == 0) return b.Bit(p[4]) == 0 ? 2 : 3 + b.Bit(p[5]);
        if (b.Bit(p[6]) == 0)
        {
            if (b.Bit(p[7]) == 0) return 5 + b.Bit(159);
            int two = 7 + 2 * b.Bit(165);
            return two + b.Bit(145);
        }
        int high = b.Bit(p[8]), kind = 2 * high + b.Bit(p[9 + high]), v = 0;
        foreach (byte chance in Long[kind]) v += v + b.Bit(chance);
        return v + 3 + (8 << kind);
    }

    private static void Spread(short* from, short* to)
    {
        int* t = stackalloc int[16];
        for (int i = 0; i < 4; i++)
        {
            int a = from[i] + from[12 + i], b = from[4 + i] + from[8 + i], c = from[4 + i] - from[8 + i], d = from[i] - from[12 + i];
            (t[i], t[8 + i], t[4 + i], t[12 + i]) = (a + b, a - b, d + c, d - c);
        }
        for (int i = 0; i < 4; i++)
        {
            int* r = t + i * 4;
            int a = r[0] + 3 + r[3], b = r[1] + r[2], c = r[1] - r[2], d = r[0] + 3 - r[3];
            short* o = to + i * 64;
            (o[0], o[16], o[32], o[48]) = ((short)(a + b >> 3), (short)(d + c >> 3), (short)(a - b >> 3), (short)(d - c >> 3));
        }
    }

    private static int One(int a) => (a * 20091 >> 16) + a;
    private static int Half(int a) => a * 35468 >> 16;

    private static void Add(short* n, byte* to, int stride)
    {
        long* four = (long*)n;
        if ((four[1] | four[2] | four[3]) == 0 && (four[0] & ~0xFFFFL) == 0)
        {
            if (n[0] == 0) return;
            int flat = n[0] + 4 >> 3;
            for (int y = 0; y < 4; y++, to += stride) for (int x = 0; x < 4; x++) to[x] = Byte(to[x] + flat);
            return;
        }
        int* t = stackalloc int[16];
        for (int i = 0; i < 4; i++)
        {
            int a = n[i] + n[8 + i], b = n[i] - n[8 + i], c = Half(n[4 + i]) - One(n[12 + i]), d = One(n[4 + i]) + Half(n[12 + i]);
            (t[i], t[4 + i], t[8 + i], t[12 + i]) = (a + d, b + c, b - c, a - d);
        }
        for (int y = 0; y < 4; y++, to += stride)
        {
            int* r = t + y * 4;
            int dc = r[0] + 4, a = dc + r[2], b = dc - r[2], c = Half(r[1]) - One(r[3]), d = One(r[1]) + Half(r[3]);
            to[0] = Byte(to[0] + (a + d >> 3));
            to[1] = Byte(to[1] + (b + c >> 3));
            to[2] = Byte(to[2] + (b - c >> 3));
            to[3] = Byte(to[3] + (a - d >> 3));
        }
    }

    // ---- The seams between the blocks are smoothed ----------------------------------------------------------------------------------

    private void Smooth(byte* y, byte* u, byte* v, int wide, int high, int sharpness, bool simple)
    {
        int ys = YStride, us = UvStride;
        for (int row = 0; row < high; row++)
        for (int column = 0; column < wide; column++)
        {
            int level = _levels[row * wide + column];
            if (level == 0) continue;
            int inside = level;
            if (sharpness > 0) inside = Math.Min(inside >> (sharpness > 4 ? 2 : 1), 9 - sharpness);
            if (inside < 1) inside = 1;
            int uneven = level >= 40 ? 2 : level >= 15 ? 1 : 0, small = 2 * level + inside, large = small + 4;
            bool inner = _inner[row * wide + column] != 0;
            byte* a = y + YStart + row * 16 * ys + column * 16;
            if (simple)
            {
                if (column > 0) Plain(a, 1, ys, 16, large);
                if (inner) for (int i = 4; i < 16; i += 4) Plain(a + i, 1, ys, 16, small);
                if (row > 0) Plain(a, ys, 1, 16, large);
                if (inner) for (int i = 4; i < 16; i += 4) Plain(a + i * ys, ys, 1, 16, small);
                continue;
            }
            byte* b = u + UvStart + row * 8 * us + column * 8, c = v + UvStart + row * 8 * us + column * 8;
            if (column > 0) { Wide(a, 1, ys, 16, large, inside, uneven); Wide(b, 1, us, 8, large, inside, uneven); Wide(c, 1, us, 8, large, inside, uneven); }
            if (inner)
            {
                for (int i = 4; i < 16; i += 4) Narrow(a + i, 1, ys, 16, small, inside, uneven);
                Narrow(b + 4, 1, us, 8, small, inside, uneven);
                Narrow(c + 4, 1, us, 8, small, inside, uneven);
            }
            if (row > 0) { Wide(a, ys, 1, 16, large, inside, uneven); Wide(b, us, 1, 8, large, inside, uneven); Wide(c, us, 1, 8, large, inside, uneven); }
            if (inner)
            {
                for (int i = 4; i < 16; i += 4) Narrow(a + i * ys, ys, 1, 16, small, inside, uneven);
                Narrow(b + 4 * us, us, 1, 8, small, inside, uneven);
                Narrow(c + 4 * us, us, 1, 8, small, inside, uneven);
            }
        }
    }

    private static int Abs(int v) => v < 0 ? -v : v;
    private static int Signed(int v) => v < -128 ? -128 : v > 127 ? 127 : v;
    private static byte Back(int v) => (byte)(Signed(v) + 128);

    /// <summary>The two pixels at the seam, by what the four around it say. Returns by how much.</summary>
    private static int Adjust(byte* q, int s, bool outer)
    {
        int p1 = q[-2 * s] - 128, p0 = q[-s] - 128, q0 = q[0] - 128, q1 = q[s] - 128;
        int a = Signed((outer ? Signed(p1 - q1) : 0) + 3 * (q0 - p0)), down = Signed(a + 3) >> 3;
        a = Signed(a + 4) >> 3;
        q[0] = Back(q0 - a);
        q[-s] = Back(p0 + down);
        return a;
    }

    private static void Plain(byte* q, int s, int next, int count, int most)
    {
        for (; count > 0; count--, q += next)
            if (Abs(q[-s] - q[0]) * 2 + (Abs(q[-2 * s] - q[s]) >> 1) <= most) Adjust(q, s, true);
    }

    private static bool Fits(byte* q, int s, int most, int inside)
    {
        int p0 = q[-s], p1 = q[-2 * s], p2 = q[-3 * s], q0 = q[0], q1 = q[s], q2 = q[2 * s];
        return Abs(p0 - q0) * 2 + (Abs(p1 - q1) >> 1) <= most && Abs(q[-4 * s] - p2) <= inside && Abs(p2 - p1) <= inside && Abs(p1 - p0) <= inside
            && Abs(q[3 * s] - q2) <= inside && Abs(q2 - q1) <= inside && Abs(q1 - q0) <= inside;
    }

    private static bool Uneven(byte* q, int s, int most) => Abs(q[-2 * s] - q[-s]) > most || Abs(q[s] - q[0]) > most;

    private static void Narrow(byte* q, int s, int next, int count, int most, int inside, int uneven)
    {
        for (; count > 0; count--, q += next)
        {
            if (!Fits(q, s, most, inside)) continue;
            bool rough = Uneven(q, s, uneven);
            int a = Adjust(q, s, rough) + 1 >> 1;
            if (rough) continue;
            q[s] = Back(q[s] - 128 - a);
            q[-2 * s] = Back(q[-2 * s] - 128 + a);
        }
    }

    private static void Wide(byte* q, int s, int next, int count, int most, int inside, int uneven)
    {
        for (; count > 0; count--, q += next)
        {
            if (!Fits(q, s, most, inside)) continue;
            if (Uneven(q, s, uneven)) { Adjust(q, s, true); continue; }
            int p2 = q[-3 * s] - 128, p1 = q[-2 * s] - 128, p0 = q[-s] - 128, q0 = q[0] - 128, q1 = q[s] - 128, q2 = q[2 * s] - 128;
            int w = Signed(Signed(p1 - q1) + 3 * (q0 - p0)), a = 27 * w + 63 >> 7;
            (q[0], q[-s]) = (Back(q0 - a), Back(p0 + a));
            a = 18 * w + 63 >> 7;
            (q[s], q[-2 * s]) = (Back(q1 - a), Back(p1 + a));
            a = 9 * w + 63 >> 7;
            (q[2 * s], q[-3 * s]) = (Back(q2 - a), Back(p2 + a));
        }
    }

    /// <summary>Reads decisions, each of which was more or less likely.</summary>
    private sealed class Bits
    {
        private byte[] _from = [];
        private int _at, _end, _bits;
        private uint _range; // one less than it is
        private ulong _value;

        public void Start(byte[] from, int at, int end) => (_from, _at, _end, _bits, _range, _value) = (from, at, end, -8, 254, 0);

        /// <param name="chance">Of a 0, in 256.</param>
        public int Bit(int chance)
        {
            if (_bits < 0) Load();
            uint split = _range * (uint)chance >> 8, range;
            int bit = 0;
            if ((uint)(_value >> _bits) > split)
            {
                _value -= (ulong)(split + 1) << _bits;
                range = _range - split; // plus one, minus one
                bit = 1;
            }
            else range = split + 1;
            while (range < 128) { range <<= 1; _bits--; }
            _range = range - 1;
            return bit;
        }

        private void Load()
        {
            // After the end come zeros, as the format wants it.
            while (_bits <= 40) { _value = _value << 8 | (_at < _end ? _from[_at++] : 0UL); _bits += 8; }
        }

        public bool Flag() => Bit(128) != 0;
        public int Number(int bits) { int v = 0; while (bits-- > 0) v = v << 1 | Bit(128); return v; }
        public int Signed(int bits) { int v = Number(bits); return Flag() ? -v : v; }
    }
}
