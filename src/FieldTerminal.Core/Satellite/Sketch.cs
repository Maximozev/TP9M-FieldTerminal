using System;
using System.Collections.Generic;

namespace FieldTerminal.Core.Satellite;

// By JoelHauser.

/// <summary>What a sign's colour says. The page decides what it looks like.</summary>
public enum MarkInk { Shade, Letters, Me, Friend, Enemy, Bot, Boss, Exit, Needs, Shut, Transit, Quest, Loot, Rich, Danger }

public static class MarkInks
{
    public static readonly int Count = Enum.GetValues<MarkInk>().Length;

    private static int Own(MarkInk ink) => ink switch
    {
        MarkInk.Shade => 0x0A0C0D, MarkInk.Letters => 0xF2F2EC, MarkInk.Me => 0xFFFFFF, MarkInk.Friend => 0x58B4F5, MarkInk.Enemy => 0xF04A38, MarkInk.Bot => 0xF0A23C,
        MarkInk.Boss => 0xE05AD0, MarkInk.Exit => 0x57D060, MarkInk.Needs => 0xF0D040, MarkInk.Shut => 0x9AA0A2, MarkInk.Transit => 0x6ADCD8, MarkInk.Quest => 0xFFD23C,
        MarkInk.Loot => 0xD8D8D0, MarkInk.Rich => 0xFFB43C, _ => 0xF05A3C,
    };

    /// <summary>As 0xRRGGBB, the way it should be seen.</summary>
    /// <param name="page">Null: the photographs have their own colours.</param>
    public static int Of(MarkInk ink, PageColours? page)
    {
        if (page is not { } p) return Own(ink);
        switch (ink)
        {
            case MarkInk.Shade: return p.Light ? PageColours.Mix(p.Ink, 0xFFFFFF, 0.55f) : PageColours.Mix(p.Case, 0x000000, 0.35f);
            case MarkInk.Letters: return p.Light ? PageColours.Mix(p.Text, 0x000000, 0.4f) : PageColours.Mix(p.Text, 0xFFFFFF, 0.35f);
            case MarkInk.Me: return p.Light ? 0x000000 : PageColours.Mix(p.Accent, 0xFFFFFF, 0.72f);
            case MarkInk.Loot: return p.Text;
            case MarkInk.Shut: return p.Light ? p.Soft : p.Ash;
        }
        int own = new MapInk(p).Marker(Own(ink));
        return p.Light ? PageColours.Mix(own, 0x000000, 0.28f) : own; // small letters on a light photograph need more than a sign does
    }
}

public readonly record struct MarkLabel(string Key, string Text, float Right, float Up, float Size, MarkInk Ink, float Alpha);

/// <summary>Everything that lies over the photographs: a list of four-cornered pieces, each with a sign and a colour, and the names.</summary>
public sealed class Sketch
{
    /// <summary>Right and up of the four corners, from the middle of the page. Lower left, upper left, upper right, lower right of the sign.</summary>
    public float[] Corners { get; private set; } = new float[8 * 256];
    public byte[] Shapes { get; private set; } = new byte[256]; // the shape times two, one more for its edge
    public byte[] Inks { get; private set; } = new byte[256];
    public byte[] Alphas { get; private set; } = new byte[256];
    public int Count { get; private set; }
    public List<MarkLabel> Labels { get; } = [];

    /// <summary>More than this is not looked at by anybody, and has to be handed over every time.</summary>
    public const int Most = 4000;

    public void Clear() { Count = 0; Labels.Clear(); }

    private int Take(MarkShape shape, bool rim, MarkInk ink, float alpha)
    {
        if (Count >= Most) return -1;
        if (Count == Shapes.Length)
        {
            int more = Count * 2;
            (float[] c, byte[] s, byte[] i, byte[] a) = (Corners, Shapes, Inks, Alphas);
            Array.Resize(ref c, more * 8); Array.Resize(ref s, more); Array.Resize(ref i, more); Array.Resize(ref a, more);
            (Corners, Shapes, Inks, Alphas) = (c, s, i, a);
        }
        (Shapes[Count], Inks[Count], Alphas[Count]) = ((byte)((int)shape * 2 + (rim ? 1 : 0)), (byte)ink, (byte)(255f * Math.Clamp(alpha, 0f, 1f)));
        return Count++ * 8;
    }

    public void Sign(MarkShape shape, float right, float up, float size, MarkInk ink, float alpha = 1f, float turn = 0f)
    {
        Piece(shape, true, right, up, size, MarkInk.Shade, alpha * 0.85f, turn);
        Piece(shape, false, right, up, size, ink, alpha, turn);
    }

    /// <param name="turn">In degrees clockwise.</param>
    public void Piece(MarkShape shape, bool rim, float right, float up, float size, MarkInk ink, float alpha, float turn = 0f)
    {
        int o = Take(shape, rim, ink, alpha);
        if (o < 0) return;
        float half = size / 2f / MarkShapes.Fill, a = turn * MathF.PI / 180f, sin = turn == 0f ? 0f : MathF.Sin(a) * half, cos = turn == 0f ? half : MathF.Cos(a) * half;
        float[] c = Corners;
        (c[o], c[o + 1]) = (right - cos - sin, up - cos + sin);
        (c[o + 2], c[o + 3]) = (right - cos + sin, up + cos + sin);
        (c[o + 4], c[o + 5]) = (right + cos + sin, up + cos - sin);
        (c[o + 6], c[o + 7]) = (right + cos - sin, up - cos - sin);
    }

    public void Line(float x0, float y0, float x1, float y1, float wide, MarkInk ink, float alpha)
    {
        float dx = x1 - x0, dy = y1 - y0, length = MathF.Sqrt(dx * dx + dy * dy);
        if (length < 0.01f) return;
        (dx, dy) = (-dy / length * wide / 2f, dx / length * wide / 2f);
        Area(x0 - dx, y0 - dy, x0 + dx, y0 + dy, x1 + dx, y1 + dy, x1 - dx, y1 - dy, ink, alpha);
    }

    public void Area(float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3, MarkInk ink, float alpha)
    {
        int o = Take(MarkShape.Solid, false, ink, alpha);
        if (o < 0) return;
        float[] c = Corners;
        (c[o], c[o + 1], c[o + 2], c[o + 3], c[o + 4], c[o + 5], c[o + 6], c[o + 7]) = (x0, y0, x1, y1, x2, y2, x3, y3);
    }
}
