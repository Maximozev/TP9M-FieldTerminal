using System;
using System.IO;
using System.IO.Compression;

namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

/// <summary>
/// A picture as brightness and two kinds of colour, which is how it is stored and also what putting it in a theme's colours needs.
/// The tiles that come with Satellite are WebP. The ones a player's own scan makes are JPEG (SPT 4.1) or PNG (5.0).
/// </summary>
public sealed class Photo
{
    public int Width, Height;
    public byte[] Y = [], U = [], V = [];
    public int YStart, UvStart, YStride, UvStride;
    /// <summary>How often a colour stands for two pixels: 1 when it does, along and down.</summary>
    public int ShiftX, ShiftY;
    /// <summary>Brightness from 0 to 255, and not from 16 to 235.</summary>
    public bool IsFull;
}

/// <summary>Opens a tile, whatever it is stored as. One per thread: it keeps its memory.</summary>
public sealed class PhotoReader
{
    private readonly Vp8Picture _webp = new();
    private readonly Photo _photo = new();
    private JpegPicture? _jpeg;

    /// <summary>Null: not a picture this can read. What it returns is only good until the next one.</summary>
    public Photo? Read(byte[] file, int length)
    {
        if (Vp8Picture.IsWebp(file, length))
        {
            if (!_webp.Read(file, length)) return null;
            Photo p = _photo;
            (p.Width, p.Height, p.Y, p.U, p.V, p.IsFull) = (_webp.Width, _webp.Height, _webp.Y, _webp.U, _webp.V, false);
            (p.YStart, p.UvStart, p.YStride, p.UvStride, p.ShiftX, p.ShiftY) = (_webp.YStart, _webp.UvStart, _webp.YStride, _webp.UvStride, 1, 1);
            return p;
        }
        if (length > 4 && file[0] == 0xFF && file[1] == 0xD8) return (_jpeg ??= new JpegPicture()).Read(file, length, _photo) ? _photo : null;
        return length > 33 && file[0] == 0x89 && file[1] == 'P' && Png(file, length, _photo) ? _photo : null;
    }

    private static bool Png(byte[] file, int length, Photo to)
    {
        int Big(int at) => file[at] << 24 | file[at + 1] << 16 | file[at + 2] << 8 | file[at + 3];
        int wide = Big(16), high = Big(20), parts = file[25] switch { 2 => 3, 6 => 4, _ => 0 };
        if (parts == 0 || file[24] != 8 || file[28] != 0 || wide is < 1 or > 4096 || high is < 1 or > 4096) return false;
        using var packed = new MemoryStream();
        for (int at = 8; at + 12 <= length;)
        {
            int size = Big(at);
            if (size < 0 || at + 12 + size > length) break;
            if (file[at + 4] == 'I' && file[at + 5] == 'D' && file[at + 6] == 'A' && file[at + 7] == 'T') packed.Write(file, at + 8, size);
            at += 12 + size;
        }
        if (packed.Length < 3) return false;
        packed.Position = 2; // the two bytes that zlib puts before it
        int stride = wide * parts;
        byte[] line = new byte[stride], last = new byte[stride], y = new byte[wide * high], u = new byte[wide * high], v = new byte[wide * high];
        using var open = new DeflateStream(packed, CompressionMode.Decompress);
        for (int row = 0; row < high; row++)
        {
            int filter = open.ReadByte();
            for (int got = 0; got < stride;)
            {
                int n = open.Read(line, got, stride - got);
                if (n <= 0) return false;
                got += n;
            }
            for (int i = 0; i < stride; i++)
            {
                int a = i >= parts ? line[i - parts] : 0, b = last[i], c = i >= parts ? last[i - parts] : 0;
                int guess = 0;
                if (filter == 1) guess = a;
                else if (filter == 2) guess = b;
                else if (filter == 3) guess = a + b >> 1;
                else if (filter == 4)
                {
                    int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                    guess = pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
                }
                line[i] = (byte)(line[i] + guess);
            }
            for (int x = 0, i = 0, o = row * wide; x < wide; x++, i += parts, o++)
            {
                int r = line[i], g = line[i + 1], b = line[i + 2];
                y[o] = (byte)(r * 77 + g * 150 + b * 29 >> 8);
                u[o] = (byte)((r * -43 + g * -85 + b * 128 >> 8) + 128);
                v[o] = (byte)((r * 128 + g * -107 + b * -21 >> 8) + 128);
            }
            (line, last) = (last, line);
        }
        (to.Width, to.Height, to.Y, to.U, to.V, to.IsFull) = (wide, high, y, u, v, true);
        (to.YStart, to.UvStart, to.YStride, to.UvStride, to.ShiftX, to.ShiftY) = (0, 0, wide, wide, 0, 0);
        return true;
    }
}

/// <summary>An ordinary JPEG (baseline), as Unity writes them. Not the kind that comes in several passes.</summary>
internal sealed class JpegPicture
{
    private static readonly byte[] Way =
    [
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
    ];
    private static readonly float[] Waves = MakeWaves();

    private sealed class Codes { public readonly int[] Last = new int[18], From = new int[17]; public byte[] Values = []; }
    private sealed class Part { public int Id, H, V, Quant, Dc, Ac, Before, Stride; public byte[] Plane = []; }

    private readonly float[][] _quants = [new float[64], new float[64], new float[64], new float[64]];
    private readonly Codes[] _codes = new Codes[8];
    private readonly float[] _block = new float[64], _half = new float[64];
    private byte[] _file = [];
    private int _at, _end, _bits, _count;

    private static float[] MakeWaves()
    {
        var all = new float[64];
        for (int x = 0; x < 8; x++) for (int u = 0; u < 8; u++) all[x * 8 + u] = (u == 0 ? 0.35355339f : 0.5f) * MathF.Cos((2 * x + 1) * u * MathF.PI / 16f);
        return all;
    }

    public bool Read(byte[] file, int length, Photo to)
    {
        (_file, _end) = (file, length);
        Part[] parts = [];
        int wide = 0, high = 0, restart = 0;
        for (int at = 2; at + 4 <= length;)
        {
            if (file[at] != 0xFF) return false;
            int kind = file[at + 1], size = file[at + 2] << 8 | file[at + 3], from = at + 4, end = at + 2 + size;
            if (kind == 0xFF) { at++; continue; }
            if (size < 2 || end > length) return false;
            if (kind == 0xDB)
                while (from + 65 <= end) { if (file[from] > 3) return false; float[] q = _quants[file[from++]]; for (int i = 0; i < 64; i++) q[Way[i]] = file[from++]; }
            else if (kind == 0xC4)
                while (from + 17 <= end)
                {
                    int place = (file[from] >> 4 & 1) * 4 + (file[from] & 3), code = 0, sum = 0;
                    from++;
                    Codes c = _codes[place] = new Codes();
                    for (int bits = 1; bits <= 16; bits++)
                    {
                        int n = file[from + bits - 1];
                        c.From[bits] = sum - code;
                        code += n;
                        sum += n;
                        c.Last[bits] = n > 0 ? code - 1 : -1;
                        code <<= 1;
                    }
                    from += 16;
                    if (from + sum > end) return false;
                    c.Values = new byte[sum];
                    Array.Copy(file, from, c.Values, 0, sum);
                    from += sum;
                }
            else if (kind is 0xC0 or 0xC1)
            {
                (high, wide) = (file[from + 1] << 8 | file[from + 2], file[from + 3] << 8 | file[from + 4]);
                if (file[from] != 8 || file[from + 5] is not (1 or 3) || wide is < 1 or > 4096 || high is < 1 or > 4096 || end < from + 6 + 3 * file[from + 5]) return false;
                parts = new Part[file[from + 5]];
                for (int i = 0; i < parts.Length; i++)
                {
                    parts[i] = new Part { Id = file[from + 6 + 3 * i], H = file[from + 7 + 3 * i] >> 4, V = file[from + 7 + 3 * i] & 15, Quant = file[from + 8 + 3 * i] & 3 };
                    if (parts[i].H is < 1 or > 2 || parts[i].V is < 1 or > 2) return false;
                }
            }
            else if (kind is >= 0xC2 and <= 0xCF) return false;
            else if (kind == 0xDD) restart = file[from] << 8 | file[from + 1];
            else if (kind == 0xDA)
            {
                if (parts.Length == 0 || file[from] != parts.Length) return false;
                for (int i = 0; i < parts.Length; i++)
                    foreach (Part p in parts) if (p.Id == file[from + 1 + 2 * i]) (p.Dc, p.Ac) = (file[from + 2 + 2 * i] >> 4 & 3, 4 + (file[from + 2 + 2 * i] & 3));
                _at = end;
                return Blocks(parts, wide, high, restart, to);
            }
            at = end;
        }
        return false;
    }

    private bool Blocks(Part[] parts, int wide, int high, int restart, Photo to)
    {
        int mostH = 1, mostV = 1;
        foreach (Part p in parts) (mostH, mostV) = (Math.Max(mostH, p.H), Math.Max(mostV, p.V));
        if (parts[0].H != mostH || parts[0].V != mostV) return false; // PhotoInk counts on the brightness being the finest
        int across = (wide + 8 * mostH - 1) / (8 * mostH), down = (high + 8 * mostV - 1) / (8 * mostV);
        foreach (Part p in parts)
        {
            if (_codes[p.Dc] == null || _codes[p.Ac] == null) return false;
            p.Stride = across * p.H * 8;
            p.Plane = new byte[p.Stride * down * p.V * 8];
        }
        (_bits, _count) = (0, 0);
        for (int i = 0; i < across * down; i++)
        {
            if (restart > 0 && i > 0 && i % restart == 0)
            {
                (_bits, _count) = (0, 0);
                while (_at + 1 < _end && !(_file[_at] == 0xFF && _file[_at + 1] is >= 0xD0 and <= 0xD7)) _at++;
                _at += 2;
                foreach (Part p in parts) p.Before = 0;
            }
            foreach (Part p in parts)
                for (int v = 0; v < p.V; v++)
                    for (int h = 0; h < p.H; h++) Block(p, ((i / across * p.V + v) * p.Stride + i % across * p.H + h) * 8);
        }
        Part y = parts[0];
        (to.Width, to.Height, to.Y, to.YStart, to.YStride, to.IsFull, to.UvStart) = (wide, high, y.Plane, 0, y.Stride, true, 0);
        if (parts.Length == 3)
        {
            if (parts[1].H != parts[2].H || parts[1].V != parts[2].V) return false;
            (to.U, to.V, to.UvStride, to.ShiftX, to.ShiftY) = (parts[1].Plane, parts[2].Plane, parts[1].Stride, y.H > parts[1].H ? 1 : 0, y.V > parts[1].V ? 1 : 0);
        }
        else
        {
            var grey = new byte[y.Plane.Length];
            for (int i = 0; i < grey.Length; i++) grey[i] = 128;
            (to.U, to.V, to.UvStride, to.ShiftX, to.ShiftY) = (grey, grey, y.Stride, 0, 0);
        }
        return true;
    }

    private int Bit()
    {
        if (_count == 0)
        {
            _bits = _at < _end ? _file[_at] : 0;
            if (_bits == 0xFF)
            {
                if (_at + 1 < _end && _file[_at + 1] == 0) _at += 2;
                else _bits = 0; // the end: zeros from here on
            }
            else _at++;
            _count = 8;
        }
        return _bits >> --_count & 1;
    }

    private int Code(Codes c)
    {
        int code = 0;
        for (int bits = 1; bits <= 16; bits++)
        {
            code = code << 1 | Bit();
            if (c.Last[bits] >= 0 && code <= c.Last[bits]) return c.Values[Math.Clamp(code + c.From[bits], 0, c.Values.Length - 1)];
        }
        return 0;
    }

    private int Value(int bits)
    {
        if (bits == 0) return 0;
        int v = 0;
        for (int i = 0; i < bits; i++) v = v << 1 | Bit();
        return v < 1 << bits - 1 ? v - (1 << bits) + 1 : v;
    }

    private void Block(Part p, int to)
    {
        float[] q = _quants[p.Quant], b = _block, half = _half, w = Waves;
        Array.Clear(b, 0, 64);
        p.Before += Value(Code(_codes[p.Dc]) & 15);
        b[0] = p.Before * q[0];
        int far = 0;
        for (int i = 1; i < 64; i++)
        {
            int code = Code(_codes[p.Ac]), bits = code & 15;
            i += code >> 4;
            if (bits == 0) { if (code >> 4 != 15) break; continue; }
            if (i > 63) break;
            b[Way[i]] = Value(bits) * q[Way[i]];
            far = i;
        }
        byte[] plane = p.Plane;
        if (far == 0)
        {
            byte flat = (byte)Math.Clamp((int)(b[0] / 8f + 128.5f), 0, 255);
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) plane[to + y * p.Stride + x] = flat;
            return;
        }
        for (int row = 0; row < 8; row++)
            for (int x = 0; x < 8; x++)
            {
                float sum = 0f;
                for (int u = 0; u < 8; u++) sum += b[row * 8 + u] * w[x * 8 + u];
                half[row * 8 + x] = sum;
            }
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                float sum = 128.5f;
                for (int v = 0; v < 8; v++) sum += half[v * 8 + x] * w[y * 8 + v];
                plane[to + y * p.Stride + x] = (byte)(sum <= 0f ? 0 : sum >= 255f ? 255 : (int)sum);
            }
    }
}
