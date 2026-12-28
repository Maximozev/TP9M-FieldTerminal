using System;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>The small pictures that snow and marks are drawn with, made here and not read from a file. Four bytes for each point: red, green, blue, and how much it shines.</summary>
public static class WeatherPictures
{
    public const int Wide = 512, High = 512;

    /// <summary>Both pictures of the snow.</summary>
    /// <param name="Bumps">Which way its surface faces: x in alpha, y in green, as the game's shaders read it.</param>
    public sealed record Pair(byte[] Colour, byte[] Bumps);

    /// <summary>Snow: white, with soft grey shades between its lumps and fine grains, and the bumps of those lumps and grains. It repeats both ways.</summary>
    public static Pair Snow()
    {
        var random = new Random(3);
        var grain = new float[Wide * High];
        for (int i = 0; i < grain.Length; i++) grain[i] = random.NextSingle();
        byte[] picture = new byte[Wide * High * 4], bumps = new byte[Wide * High * 4];
        var height = new float[Wide * High];
        for (int y = 0; y < High; y++)
        for (int x = 0; x < Wide; x++)
        {
            float fine = grain[y * Wide + x], light = 0.91f + 0.06f * (Soft(x, y, 32) - 0.5f) + 0.07f * (Soft(x, y, 8) - 0.5f) + 0.10f * (Soft(x, y, 2) - 0.5f) + 0.06f * (fine - 0.5f);
            height[y * Wide + x] = 2.6f * Soft(x, y, 32) + 1.0f * Soft(x, y, 8) + 0.75f * Soft(x, y, 2);
            int i = (y * Wide + x) * 4;
            (picture[i], picture[i + 1], picture[i + 2]) = (Byte(light * 0.955f), Byte(light * 0.975f), Byte(light));
            // A crystal here and there glints.
            picture[i + 3] = Byte(fine > 0.99f ? 0.55f : 0.06f);
        }
        for (int y = 0; y < High; y++)
        for (int x = 0; x < Wide; x++)
        {
            float At(int a, int b) => height[(b + High) % High * Wide + (a + Wide) % Wide];
            float right = (At(x - 1, y) - At(x + 1, y)) * 0.5f, up = (At(x, y - 1) - At(x, y + 1)) * 0.5f, length = MathF.Sqrt(right * right + up * up + 1f);
            int i = (y * Wide + x) * 4;
            (bumps[i], bumps[i + 1], bumps[i + 2], bumps[i + 3]) = (255, Byte(0.5f + 0.5f * up / length), 255, Byte(0.5f + 0.5f * right / length));
        }
        return new(picture, bumps);

        // The grains again, stretched so many times.
        float Soft(int x, int y, int by)
        {
            int wide = Wide / by, left = x / by, low = y / by;
            float u = x % by / (float)by, v = y % by / (float)by;
            (u, v) = (u * u * (3f - 2f * u), v * v * (3f - 2f * v));
            float At(int a, int b) => grain[(b % (High / by) * wide + a % wide) * 7 % grain.Length];
            return (At(left, low) * (1f - u) + At(left + 1, low) * u) * (1f - v) + (At(left, low + 1) * (1f - u) + At(left + 1, low + 1) * u) * v;
        }
    }

    /// <summary>Two halves: dark for the edges of drops, white for the sky in them. 4 by 4 points.</summary>
    public static byte[] Marks()
    {
        var picture = new byte[4 * 4 * 4];
        for (int i = 0; i < 16; i++)
        {
            bool white = i % 4 >= 2;
            (picture[4 * i], picture[4 * i + 1], picture[4 * i + 2], picture[4 * i + 3]) = white ? ((byte)238, (byte)242, (byte)246, (byte)60) : ((byte)20, (byte)21, (byte)22, (byte)10);
        }
        return picture;
    }

    private static byte Byte(float part) => (byte)Math.Clamp(part * 255f, 0f, 255f);
}
