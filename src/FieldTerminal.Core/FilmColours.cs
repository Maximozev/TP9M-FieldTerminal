using System;
using System.Threading.Tasks;

namespace FieldTerminal.Core;

/// <summary>What the player's own colour settings of the game do to a picture. 1: nothing. By JoelHauser.</summary>
public sealed record PictureLook(float Brightness, float Saturation)
{
    public static readonly PictureLook Plain = new(1f, 1f);
    public bool IsPlain => Math.Abs(Brightness - 1f) < 0.005f && Math.Abs(Saturation - 1f) < 0.005f;

    /// <summary>From the numbers of the game's colour effect. Its colourfulness is mostly for dull colours, here it is a part of the saturation.</summary>
    public static PictureLook Of(float brightness, float saturation, float colourfulness)
    {
        static float Safe(float value, float low, float high, float usual) => value >= low && value <= high ? value : usual;
        return new(Safe(brightness, 0.5f, 2f, 1f), Safe(saturation, 0f, 3f, 1f) * (1f + 0.4f * Safe(colourfulness, 0f, 1f, 0f)));
    }
}

/// <summary>From the card's small numbers to the colours of a film. Large pictures are shared between a few threads.</summary>
public sealed unsafe class FilmColours
{
    // The point as it is and an eighth of how it differs from its four neighbours, at most so much: crisp, without bright rims.
    private const int Crisp = 3, MostCrisp = 12;

    /// <summary>What each number of red and green (11 bits) and of blue (10 bits) becomes.</summary>
    internal readonly byte[] Tones11, Tones10;
    internal readonly float Saturation;
    private byte[] _light = [];

    public FilmColours(PictureLook? look = null)
    {
        look ??= PictureLook.Plain;
        (Tones11, Tones10, Saturation) = (Tones(6, look.Brightness), Tones(5, look.Brightness), look.Saturation);
    }

    private static byte[] Tones(int fine, float brightness)
    {
        var tones = new byte[32 << fine];
        for (int i = 0; i < tones.Length; i++)
        {
            int size = i >> fine;
            float part = (i & (1 << fine) - 1) / (float)(1 << fine), light = size == 0 ? part / 16384f : size == 31 ? 65024f : (1f + part) * MathF.Pow(2f, size - 15);
            tones[i] = (byte)(255f * Darkroom.Written(Math.Min(1f, Darkroom.Curve(Math.Min(light, 64f) / FilmPicture.Lift) * brightness)) + 0.5f);
        }
        return tones;
    }

    /// <summary>The picture the way H.264 wants it: the light of every point from the top, then the colours of each four, in the ranges of BT.709. A little sharpened.</summary>
    /// <param name="seen">Four bytes for each point, the lowest row first.</param>
    /// <param name="to">Room for one and a half bytes for each point.</param>
    public void ToNv12(byte[] seen, byte* to, int wide, int high)
    {
        if (seen.Length < wide * high * 4) throw new ArgumentException($"{seen.Length} bytes are too few for {wide} x {high}");
        if (_light.Length < wide * high) _light = new byte[wide * high];
        int parts = wide * high > 600_000 ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4) : 1, pairs = high / 2;
        fixed (byte* light = _light, all = seen)
        {
            IntPtr from = (IntPtr)all, between = (IntPtr)light, end = (IntPtr)to;
            if (parts == 1)
            {
                Convert((uint*)from, (byte*)between, (byte*)end + wide * high, wide, high, 0, pairs);
                Sharpen((byte*)between, (byte*)end, wide, high, 0, high);
                return;
            }
            Parallel.For(0, parts, i => Convert((uint*)from, (byte*)between, (byte*)end + wide * high, wide, high, pairs * i / parts, pairs * (i + 1) / parts));
            Parallel.For(0, parts, i => Sharpen((byte*)between, (byte*)end, wide, high, high * i / parts, high * (i + 1) / parts));
        }
    }

    private void Convert(uint* all, byte* lights, byte* colours, int wide, int high, int first, int end)
    {
        int gain = (int)(Saturation * 256f + 0.5f);
        fixed (byte* big = Tones11, small = Tones10)
            for (int pair = first; pair < end; pair++)
            {
                uint* upper = all + (high - 1 - pair * 2) * wide, lower = upper - wide;
                byte* light = lights + pair * 2 * wide, below = light + wide, colour = colours + pair * wide;
                // Four points at a time, which share their colour.
                for (int x = 0; x < wide; x += 2)
                {
                    uint point = upper[x];
                    int r = big[point & 2047], g = big[point >> 11 & 2047], b = small[point >> 22], red = r, green = g, blue = b;
                    light[x] = (byte)(11966 * r + 40254 * g + 4064 * b + 1081344 >> 16);
                    point = upper[x + 1];
                    r = big[point & 2047]; g = big[point >> 11 & 2047]; b = small[point >> 22];
                    red += r; green += g; blue += b;
                    light[x + 1] = (byte)(11966 * r + 40254 * g + 4064 * b + 1081344 >> 16);
                    point = lower[x];
                    r = big[point & 2047]; g = big[point >> 11 & 2047]; b = small[point >> 22];
                    red += r; green += g; blue += b;
                    below[x] = (byte)(11966 * r + 40254 * g + 4064 * b + 1081344 >> 16);
                    point = lower[x + 1];
                    r = big[point & 2047]; g = big[point >> 11 & 2047]; b = small[point >> 22];
                    red += r; green += g; blue += b;
                    below[x + 1] = (byte)(11966 * r + 40254 * g + 4064 * b + 1081344 >> 16);
                    int cb = (-6596 * red - 22189 * green + 28784 * blue + 128 >> 8) * gain + 33685504 >> 18, cr = (28784 * red - 26145 * green - 2639 * blue + 128 >> 8) * gain + 33685504 >> 18;
                    colour[x] = (byte)(cb < 16 ? 16 : cb > 240 ? 240 : cb);
                    colour[x + 1] = (byte)(cr < 16 ? 16 : cr > 240 ? 240 : cr);
                }
            }
    }

    private static void Sharpen(byte* from, byte* to, int wide, int high, int first, int end)
    {
        for (int y = first; y < end; y++)
        {
            byte* at = from + y * wide, up = y > 0 ? at - wide : at, down = y < high - 1 ? at + wide : at, line = to + y * wide;
            line[0] = at[0];
            line[wide - 1] = at[wide - 1];
            for (int x = 1; x < wide - 1; x++)
            {
                int light = at[x], more = 4 * light - at[x - 1] - at[x + 1] - up[x] - down[x] >> Crisp;
                light += more > MostCrisp ? MostCrisp : more < -MostCrisp ? -MostCrisp : more;
                line[x] = (byte)(light < 16 ? 16 : light > 235 ? 235 : light);
            }
        }
    }
}
