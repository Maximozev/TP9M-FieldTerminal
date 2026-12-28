using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>The screen's colours: one of the themes, or the background and the accent that the player picked.</summary>
internal static class Palette
{
    public static Color Ink, Case, Panel, Raised, Picked, Line, Edge, Bright, Text, Soft, Ash, Accent, Green, Rust;
    private static bool _convert;

    /// <summary>All of them, always in the same order: to change a page from one set of colours to another.</summary>
    public static Color[] All => [Ink, Case, Panel, Raised, Picked, Line, Edge, Bright, Text, Soft, Ash, Accent, Green, Rust];

    // How bright a colour has to be set to be seen as intended: the game's own picture effects lift the dark ones.
    // Measured in raid screenshots of 0.8.0 and 0.8.2.
    private static readonly (float Seen, float Set)[] Curve = [(0f, 0f), (0.105f, 0.067f), (0.24f, 0.106f), (0.34f, 0.153f), (0.60f, 0.31f), (0.80f, 0.47f), (0.92f, 0.63f), (1f, 0.80f)];

    /// <summary>
    /// The part of its light the screen keeps. The game shows light about five times brighter than it is, which turned
    /// the light half of every picture white. With this, pictures look the way they were drawn.
    /// </summary>
    public const float Dim = 0.235f;

    /// <summary>What it really keeps: a touch more than looks as drawn, because that was a little too dark in a raid.</summary>
    public const float Light = Dim * 1.12f;

    static Palette() => Use(Themes.Page(PdaTheme.Own, PdaAccent.Teal, PdaTone.Charcoal), false);

    public static void Use(in PageColours page) => Use(page, _convert);

    /// <summary>What a colour has to be set to, to be seen as 0xRRGGBB.</summary>
    public static Color Seen(int rgb) => Set(rgb, _convert);

    /// <summary>The ground of the page, for the edge around letters. The game converts that one itself.</summary>
    public static Color Outline { get; private set; }
    /// <summary>The edge of the names on a map. Half of it lies on the letters, so they are made bolder by more than that: only a hairline around them is left.</summary>
    public const float NameEdge = 0.08f, NameGrow = 0.16f;

    private static float Tame(float seen)
    {
        int i = 1;
        while (i < Curve.Length - 1 && seen > Curve[i].Seen) i++;
        return Mathf.Lerp(Curve[i - 1].Set, Curve[i].Set, Mathf.InverseLerp(Curve[i - 1].Seen, Curve[i].Seen, seen));
    }

    /// <param name="convert">See PdaScreen.MeasureColours.</param>
    public static void Use(in PageColours page, bool convert)
    {
        _convert = convert;
        Outline = Set(page.Ink, false);
        Color[] all = page.All.Select(rgb => Set(rgb, convert)).ToArray();
        (Ink, Case, Panel, Raised, Picked, Line, Edge) = (all[0], all[1], all[2], all[3], all[4], all[5], all[6]);
        (Bright, Text, Soft, Ash, Accent, Green, Rust) = (all[7], all[8], all[9], all[10], all[11], all[12], all[13]);
    }

    /// <summary>The lightest one that is used, which looks the same as pure white. That is the colour of a picture as it is, such as a trader's face: a change of theme must be able to tell the two apart.</summary>
    private const float Lightest = 0.999f;

    private static Color Set(int rgb, bool convert)
    {
        var c = new Color((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);
        float light = c.maxColorComponent;
        if (light <= 0f) return Color.black;
        float tamed = Tame(light) / light;
        c = new Color(c.r * tamed, c.g * tamed, c.b * tamed).linear;
        c = new Color(Mathf.Min(c.r / Dim, Lightest), Mathf.Min(c.g / Dim, Lightest), Mathf.Min(c.b / Dim, Lightest)).gamma; // the dimming comes on top
        return convert ? c.linear : c;
    }
}
