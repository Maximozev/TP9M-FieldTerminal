using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace FieldTerminal.Core;

/// <summary>
/// Makes a photo out of what the lens saw: finds the right exposure for it, brings the bright and the dark parts together the way the
/// game's own picture does, and packs it as a PNG file. Only sums, so that it can be done beside the game.
/// </summary>
public static class Darkroom
{
    /// <summary>How bright the middle of a photo becomes, and how far the camera goes for that. A night stays a night.</summary>
    private const float Grey = 0.16f, Least = 0.12f, Most = 4f;

    /// <summary>For a thermal picture, which makes its own light: the hottest is just white.</summary>
    public const float Heat = 0.62f;

    public static float Exposure(float stops) => Math.Clamp(Grey / MathF.Pow(2f, stops), Least, Most);

    // The bright parts, the sky most of all, keep their colour: they are not made brighter than this, but for that nothing gets darker than by a good stop.
    private const float Bright = 0.85f, Darker = 0.4f, Part = 0.88f;

    /// <summary>The exposure for this picture of half numbers. Null: there is nothing in it.</summary>
    public static float? Exposure(byte[] seen, int points, int every = 1)
    {
        if (Stops(seen, points, every) is not { } stops) return null;
        float exposure = Exposure(stops);
        int count = 0, all = Math.Min(points, seen.Length / 8);
        var lights = new float[(all + every - 1) / every];
        for (int i = 0; i < all; i += every) lights[count++] = Light(seen, i * 8);
        Array.Sort(lights, 0, count);
        float bright = lights[(int)(Part * (count - 1))] * exposure;
        return bright <= Bright ? exposure : exposure * Math.Max(Darker, Bright / bright);
    }

    private static float Light(byte[] seen, int at)
    {
        float One(int i) => HalfNumber.Of((ushort)(seen[i] | seen[i + 1] << 8)) is > 0f and var v ? Math.Min(v, 64f) : 0f;
        return 0.22f * One(at) + 0.707f * One(at + 2) + 0.071f * One(at + 4);
    }

    /// <summary>Whether the flash is needed: so dark that the exposure alone cannot make up for it.</summary>
    /// <param name="stops">How bright the last picture was, null when nothing was to be seen in it.</param>
    public static bool Flashes(PdaFlash flash, float? stops) => flash == PdaFlash.On || flash == PdaFlash.Automatic && stops is null or < -3.8f;

    /// <summary>Whether the light stays on while videos are taken. Automatic: once it had to come on it stays, because with it there is light enough.</summary>
    public static bool Shines(PdaFlash flash, float? stops, bool before) => flash == PdaFlash.On || flash == PdaFlash.Automatic && (before || stops is < -3.8f);

    /// <summary>What a file has to say for this much light.</summary>
    public static float Written(float light) => light <= 0.0031308f ? 12.92f * light : 1.055f * MathF.Pow(light, 1f / 2.4f) - 0.055f;

    /// <summary>The curve of film: soft in the shadows and in the lights. What comes out is still light, as the screen takes it.</summary>
    public static float Curve(float light)
    {
        float x = Math.Max(0f, light + 0.02f), y = x * (5f * x + 0.3f) / (x * (5f * x + 0.3f) + 0.25f);
        return Math.Clamp((y * y - 0.0006f) * 1.06f, 0f, 1f);
    }

    /// <summary>How bright a picture of half numbers is, in stops. Null: there is nothing in it.</summary>
    public static float? Stops(byte[] seen, int points, int every = 1)
    {
        double sum = 0;
        float most = 0f;
        int count = 0;
        for (int i = 0; i + 5 < Math.Min(points * 8, seen.Length); i += 8 * every)
        {
            float bright = Light(seen, i);
            most = Math.Max(most, bright);
            sum += Math.Clamp(Math.Log(Math.Max(bright, 1e-6f), 2), -10, 3);
            count++;
        }
        return most < 1e-5f ? null : (float)(sum / count);
    }

    /// <summary>How much of a picture is no number at all, 0 to 1. The screen shows that as black too, but it comes from a broken sum and not from the dark.</summary>
    public static float Broken(byte[] seen, int points)
    {
        int count = Math.Min(points, seen.Length / 8), broken = 0;
        for (int i = 0; i < count; i++)
            for (int k = 0; k < 3; k++)
                if ((seen[i * 8 + 2 * k + 1] & 0x7C) == 0x7C) { broken++; break; }
        return count == 0 ? 0f : (float)broken / count;
    }

    /// <param name="seen">Red, green, blue and alpha of each point as half numbers, two bytes each, the lowest row first.</param>
    /// <param name="fixedExposure">Not what is right for this picture, but this.</param>
    /// <returns>Red, green and blue of each point, the highest row first. Null when the lens saw nothing at all.</returns>
    public static byte[]? Develop(byte[] seen, int wide, int high, PictureLook? look = null, float? fixedExposure = null)
    {
        if (seen.Length < wide * high * 8) throw new ArgumentException($"{seen.Length} bytes are too few for {wide} x {high}");
        if (Exposure(seen, wide * high, 37) is not { } exposure) return null;
        exposure = fixedExposure ?? exposure;
        look ??= PictureLook.Plain;
        var tones = new byte[65536];
        for (int i = 0; i < tones.Length; i++) tones[i] = (byte)(255f * Written(Math.Min(1f, Curve((HalfNumber.Of((ushort)i) is > 0f and var v ? Math.Min(v, 64f) : 0f) * exposure) * look.Brightness)) + 0.5f);
        var photo = new byte[wide * high * 3];
        for (int y = 0, to = 0; y < high; y++)
            for (int x = 0, from = (high - 1 - y) * wide * 8; x < wide; x++, from += 8)
            {
                photo[to++] = tones[seen[from] | seen[from + 1] << 8];
                photo[to++] = tones[seen[from + 2] | seen[from + 3] << 8];
                photo[to++] = tones[seen[from + 4] | seen[from + 5] << 8];
            }
        if (Math.Abs(look.Saturation - 1f) >= 0.005f)
            for (int i = 0; i < photo.Length; i += 3)
            {
                float grey = 0.2126f * photo[i] + 0.7152f * photo[i + 1] + 0.0722f * photo[i + 2];
                for (int k = 0; k < 3; k++) photo[i + k] = (byte)Math.Clamp(grey + (photo[i + k] - grey) * look.Saturation + 0.5f, 0f, 255f);
            }
        return photo;
    }

    /// <summary>A little crisper, without bright rims: every point goes away from its neighbours by an eighth of what it differs from them, all three colours alike.</summary>
    public static byte[] Sharpened(byte[] photo, int wide, int high)
    {
        var crisp = (byte[])photo.Clone();
        int row = wide * 3;
        int Light(int at) => 54 * photo[at] + 183 * photo[at + 1] + 19 * photo[at + 2] >> 8;
        for (int y = 1; y < high - 1; y++)
            for (int x = 1, at = y * row + 3; x < wide - 1; x++, at += 3)
            {
                int more = Math.Clamp(4 * Light(at) - Light(at - 3) - Light(at + 3) - Light(at - row) - Light(at + row) >> 3, -14, 14);
                if (more != 0) for (int k = 0; k < 3; k++) crisp[at + k] = (byte)Math.Clamp(photo[at + k] + more, 0, 255);
            }
        return crisp;
    }

    /// <summary>For example 2026-12-27_18-05-33_Customs.png.</summary>
    /// <param name="again">More than one: there is a photo of that name already.</param>
    public static string Name(DateTime when, string place, int again = 1, string kind = ".png")
    {
        var clean = new StringBuilder();
        foreach (char c in place) if (char.IsLetterOrDigit(c)) clean.Append(c); else if (clean.Length > 0 && clean[clean.Length - 1] != '-') clean.Append('-');
        string map = clean.ToString().Trim('-');
        return when.ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture) + (map.Length > 0 ? "_" + map : "") + (again > 1 ? $"_{again}" : "") + kind;
    }

    /// <summary>Saves it under a name that is still free, and returns the whole path.</summary>
    public static string Save(byte[] photo, int wide, int high, string folder, DateTime when, string place)
    {
        Directory.CreateDirectory(folder);
        for (int again = 1; ; again++)
        {
            string path = Path.Combine(folder, Name(when, place, again));
            if (File.Exists(path) && again < 1000) continue;
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            WritePng(file, photo, wide, high);
            return path;
        }
    }

    public static void WritePng(Stream to, byte[] photo, int wide, int high)
    {
        to.Write([137, 80, 78, 71, 13, 10, 26, 10], 0, 8);
        byte[] head = [.. Big((uint)wide), .. Big((uint)high), 8, 2, 0, 0, 0]; // 8 bits, red, green and blue
        Chunk(to, "IHDR", head, head.Length);
        // Each point as the difference to the one before it, or to the one above: whichever is smaller in that row.
        int row = wide * 3;
        var lines = new byte[high * (row + 1)];
        for (int y = 0; y < high; y++)
        {
            int from = y * row, there = y * (row + 1);
            long left = 0, above = 0;
            for (int x = 0; x < row; x++)
            {
                left += Math.Abs((int)(sbyte)(byte)(photo[from + x] - (x >= 3 ? photo[from + x - 3] : 0)));
                above += Math.Abs((int)(sbyte)(byte)(photo[from + x] - (y > 0 ? photo[from + x - row] : 0)));
            }
            bool up = above < left;
            lines[there] = (byte)(up ? 2 : 1);
            for (int x = 0; x < row; x++) lines[there + 1 + x] = (byte)(photo[from + x] - (up ? y > 0 ? photo[from + x - row] : 0 : x >= 3 ? photo[from + x - 3] : 0));
        }
        using var packed = new MemoryStream();
        packed.WriteByte(0x78);
        packed.WriteByte(0x5E);
        using (var deflate = new DeflateStream(packed, CompressionLevel.Fastest, true)) deflate.Write(lines, 0, lines.Length);
        uint a = 1, b = 0;
        foreach (byte v in lines) { a = (a + v) % 65521; b = (b + a) % 65521; }
        packed.Write(Big(b << 16 | a), 0, 4);
        Chunk(to, "IDAT", packed.GetBuffer(), (int)packed.Length);
        Chunk(to, "IEND", [], 0);
    }

    private static byte[] Big(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

    private static void Chunk(Stream to, string name, byte[] data, int length)
    {
        byte[] kind = Encoding.ASCII.GetBytes(name);
        to.Write(Big((uint)length), 0, 4);
        to.Write(kind, 0, 4);
        to.Write(data, 0, length);
        uint sum = 0xFFFFFFFF;
        foreach (byte v in kind) sum = Sums[(sum ^ v) & 255] ^ sum >> 8;
        for (int i = 0; i < length; i++) sum = Sums[(sum ^ data[i]) & 255] ^ sum >> 8;
        to.Write(Big(~sum), 0, 4);
    }

    private static readonly uint[] Sums = MakeSums();

    private static uint[] MakeSums()
    {
        var sums = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1;
            sums[i] = c;
        }
        return sums;
    }
}
