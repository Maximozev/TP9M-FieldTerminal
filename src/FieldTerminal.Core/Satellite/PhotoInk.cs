using System;

namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

/// <summary>Gives the photographs the colours of a page: dark to light becomes the page's dark to light, with a little left of what they were.</summary>
public sealed unsafe class PhotoInk
{
    private readonly byte[] _r = new byte[256], _g = new byte[256], _b = new byte[256];
    private readonly int _keep; // of the picture's own colour, in 256

    /// <summary>From dark to light in so many steps.</summary>
    public const int Steps = 33;

    /// <param name="ramp">What dark to light becomes, see Ramp. It may have been changed to what the screen needs.</param>
    /// <param name="page">Null: as they were taken.</param>
    public PhotoInk(int[] ramp, PageColours? page)
    {
        // A screen of one colour stays one: phosphor has no green trees and brown fields.
        _keep = page is not { } p ? 256 : (int)(256 * (p.Light ? 0.30f : Math.Clamp(0.42f - Strong(p.Text), 0.06f, 0.34f)));
        for (int i = 0; i < 256; i++)
        {
            float at = i / 255f * (Steps - 1);
            int low = Math.Min((int)at, Steps - 2), rgb = PageColours.Mix(ramp[low], ramp[low + 1], at - low);
            (_r[i], _g[i], _b[i]) = ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }
    }

    /// <param name="light">How bright, 1 as made.</param>
    public static int[] Ramp(PageColours? page, float light)
    {
        var all = new int[Steps];
        for (int i = 0; i < Steps; i++)
        {
            float v = MathF.Pow(i / (Steps - 1f), 1f / Math.Clamp(light, 0.3f, 3f));
            if (page is not { } p) { all[i] = PageColours.Mix(0x000000, 0xFFFFFF, v); continue; }
            int dark = p.Light ? PageColours.Mix(p.Text, p.Ink, 0.12f) : PageColours.Mix(p.Case, 0x000000, 0.25f);
            int middle = p.Light ? PageColours.Mix(p.Ash, p.Ink, 0.45f) : PageColours.Mix(PageColours.Mix(p.Ink, p.Text, 0.34f), p.Accent, 0.10f);
            int pale = p.Light ? PageColours.Mix(p.Ink, 0xFFFFFF, 0.35f) : PageColours.Mix(p.Text, p.Accent, 0.10f);
            // Seen from above most of a map is fairly dark, and nearly the same. This pulls it apart, so that roads and roofs stand out.
            v = Math.Clamp((v - 0.06f) / 0.80f, 0f, 1f);
            v = v * 0.55f + v * v * (3f - 2f * v) * 0.45f;
            all[i] = v < 0.45f ? PageColours.Mix(dark, middle, v / 0.45f) : PageColours.Mix(middle, pale, (v - 0.45f) / 0.55f * 0.92f);
        }
        return all;
    }

    private static float Strong(int rgb)
    {
        int r = rgb >> 16 & 255, g = rgb >> 8 & 255, b = rgb & 255, most = Math.Max(r, Math.Max(g, b));
        return most == 0 ? 0f : (most - Math.Min(r, Math.Min(g, b))) / (float)most;
    }

    /// <summary>Draws the photograph into a sheet of pixels (red lowest), whose first line is the lowest one, as Unity has it.</summary>
    /// <param name="shrink">1: as it is. 2: half the size, and so on.</param>
    public void Draw(Photo from, uint[] to, int stride, int atX, int atY, int shrink)
    {
        int wide = from.Width / shrink, high = from.Height / shrink;
        if (atX < 0 || atY < 0 || atX + wide > stride || (atY + high) * (long)stride > to.Length) return;
        int area = shrink * shrink, keep = _keep, lift = from.IsFull ? 0 : 16, wider = from.IsFull ? 256 : 298, chroma = from.IsFull ? 256 : 291;
        fixed (byte* ys = from.Y, us = from.U, vs = from.V, lr = _r, lg = _g, lb = _b)
        fixed (uint* target = to)
            for (int y = 0; y < high; y++)
            {
                int sy = y * shrink;
                byte* line = ys + from.YStart + sy * from.YStride;
                int uv = from.UvStart + (sy + shrink / 2 >> from.ShiftY) * from.UvStride;
                uint* o = target + (atY + high - 1 - y) * stride + atX;
                for (int x = 0; x < wide; x++)
                {
                    int luma;
                    if (shrink == 1) luma = line[x];
                    else
                    {
                        int sum = 0;
                        byte* s = line + x * shrink;
                        for (int k = 0; k < shrink; k++, s += from.YStride) for (int j = 0; j < shrink; j++) sum += s[j];
                        luma = sum / area;
                    }
                    luma = (luma - lift) * wider >> 8;
                    if ((luma & ~255) != 0) luma = luma < 0 ? 0 : 255;
                    int c = uv + (x * shrink + shrink / 2 >> from.ShiftX), u = (us[c] - 128) * chroma >> 8, v = (vs[c] - 128) * chroma >> 8;
                    int r = lr[luma] + (keep * (v * 359 >> 8) >> 8), g = lg[luma] - (keep * (u * 88 + v * 183 >> 8) >> 8), b = lb[luma] + (keep * (u * 454 >> 8) >> 8);
                    if (((r | g | b) & ~255) != 0) { r = r < 0 ? 0 : r > 255 ? 255 : r; g = g < 0 ? 0 : g > 255 ? 255 : g; b = b < 0 ? 0 : b > 255 ? 255 : b; }
                    o[x] = (uint)(r | g << 8 | b << 16) | 0xFF000000u;
                }
            }
    }
}
