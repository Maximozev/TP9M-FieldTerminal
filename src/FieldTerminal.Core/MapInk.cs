using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>What a colour stands for on the maps of Dynamic Maps. They are all drawn with the same few.</summary>
public enum MapPart { Ground, Forest, Water, Rock, Road, Dirt, Rail, Pavement, Building, Floor, Closed, Wall, Fence, Stairs, Danger, Free, Other }

/// <summary>Draws the map in the colours of a page. All colours are 0xRRGGBB, the way they should be seen.</summary>
public sealed class MapInk(PageColours page)
{
    private static readonly (int Colour, MapPart Part)[] Legend =
    [
        (0x1F5054, MapPart.Ground), (0x144043, MapPart.Forest), (0x4A6B96, MapPart.Water), (0xDCD5B6, MapPart.Rock),
        (0x888888, MapPart.Road), (0x768089, MapPart.Road), (0x946D3E, MapPart.Dirt), (0x593700, MapPart.Dirt), (0x914833, MapPart.Rail),
        (0xC6C2C2, MapPart.Pavement), (0xCCCCCC, MapPart.Pavement), (0x1A2632, MapPart.Building), (0x70777F, MapPart.Floor), (0x595959, MapPart.Floor),
        (0x37414C, MapPart.Closed), (0x404040, MapPart.Closed), (0x000000, MapPart.Wall), (0xC4E3C3, MapPart.Fence),
        (0xFFD700, MapPart.Stairs), (0xFFCE00, MapPart.Stairs), (0xFF0000, MapPart.Danger), (0x0BB300, MapPart.Free),
    ];

    private readonly Dictionary<int, int> _known = [];

    public static MapPart PartOf(int rgb)
    {
        MapPart part = MapPart.Other;
        int least = 220; // about eight steps on each of the three
        foreach ((int colour, MapPart kind) in Legend)
        {
            int r = (rgb >> 16 & 255) - (colour >> 16 & 255), g = (rgb >> 8 & 255) - (colour >> 8 & 255), b = (rgb & 255) - (colour & 255), far = r * r + g * g + b * b;
            if (far < least) (least, part) = (far, kind);
        }
        if (part != MapPart.Other) return part;
        // A map somebody else drew: go by what the colour looks like.
        (float hue, float strong, float light) = Hsv(rgb);
        if (strong < 0.55f || light < 0.25f) return MapPart.Other;
        return hue switch { < 18f or > 340f => MapPart.Danger, > 40f and < 65f when light > 0.7f => MapPart.Stairs, > 90f and < 150f => MapPart.Free, > 185f and < 250f => MapPart.Water, _ => MapPart.Other };
    }

    /// <summary>A colour of the ground, a road, a building.</summary>
    public int Land(int rgb)
    {
        if (!_known.TryGetValue(rgb, out int ink)) _known[rgb] = ink = Find(rgb);
        return ink;
    }

    private int Find(int rgb)
    {
        bool pale = page.Light;
        return PartOf(rgb) switch
        {
            MapPart.Ground => Shade(pale ? 0.05f : 0.10f), MapPart.Forest => Shade(pale ? 0.15f : 0.055f),
            // On a screen of one colour the water has it too. Elsewhere it is a little blue, whatever the accent is: red lakes would look like minefields.
            MapPart.Water => pale ? PageColours.Mix(Shade(0.12f), Hsv(page.Accent).Hue is > 185f and < 260f ? page.Accent : 0x2F6690, Hsv(page.Ink).Strong > 0.15f ? 0.42f : 0.30f) : Hsv(page.Text).Strong > 0.25f ? PageColours.Mix(Shade(0.02f), page.Accent, 0.21f) : PageColours.Mix(Shade(0.06f), 0x4A7CA8, 0.36f),
            MapPart.Rock => Shade(pale ? 0.27f : 0.24f), MapPart.Road => Shade(pale ? 0.62f : 0.58f), MapPart.Dirt => Shade(pale ? 0.44f : 0.40f), MapPart.Rail => Shade(pale ? 0.50f : 0.34f),
            MapPart.Pavement => Shade(pale ? 0.22f : 0.18f), MapPart.Building => PageColours.Mix(Shade(pale ? 0.55f : 0.30f), page.Accent, 0.25f),
            MapPart.Floor => PageColours.Mix(Shade(pale ? 0.36f : 0.45f), page.Accent, 0.20f), MapPart.Closed => Shade(pale ? 0.48f : 0.27f),
            MapPart.Wall => pale ? page.Text : page.Case, MapPart.Fence => Shade(pale ? 0.40f : 0.36f),
            MapPart.Stairs => page.Bright, MapPart.Danger => page.Rust, MapPart.Free => page.Green,
            _ => Shade(pale ? 0.75f - 0.65f * Light(rgb) : 0.06f + 0.6f * Light(rgb)),
        };
    }

    /// <summary>
    /// A marker. Its colour says something (friend, enemy, open, closed) and the player may have picked it, so it keeps
    /// its hue and only comes as close to the page as that allows.
    /// </summary>
    public int Marker(int rgb)
    {
        (float hue, float strong, float light) = Hsv(rgb);
        if (strong < 0.12f) return light > 0.3f ? page.Text : Shade(0.5f);
        // Those the page has a colour for.
        int near = hue switch { < 14f or > 346f => page.Rust, > 95f and < 145f => page.Green, _ => -1 };
        int own = FromHsv(hue, strong * (page.Light ? 0.9f : 0.62f), page.Light ? 0.42f : 0.88f);
        return near >= 0 ? PageColours.Mix(own, near, 0.7f) : PageColours.Mix(own, page.Light ? page.Text : page.Accent, 0.18f);
    }

    /// <summary>Between the ground of the page (0) and its letters (1).</summary>
    private int Shade(float part) => PageColours.Mix(page.Ink, page.Text, part);

    /// <summary>How light a colour looks, 0 to 1.</summary>
    public static float Light(int rgb) => ((rgb >> 16 & 255) * 0.3f + (rgb >> 8 & 255) * 0.59f + (rgb & 255) * 0.11f) / 255f;

    private static (float Hue, float Strong, float Light) Hsv(int rgb)
    {
        float r = (rgb >> 16 & 255) / 255f, g = (rgb >> 8 & 255) / 255f, b = (rgb & 255) / 255f, most = MathF.Max(r, MathF.Max(g, b)), span = most - MathF.Min(r, MathF.Min(g, b));
        if (span <= 0f) return (0f, 0f, most);
        float hue = most == r ? (g - b) / span : most == g ? 2f + (b - r) / span : 4f + (r - g) / span;
        return ((hue * 60f + 360f) % 360f, span / most, most);
    }

    private static int FromHsv(float hue, float strong, float light)
    {
        int Byte(float n)
        {
            float k = (n + hue / 60f) % 6f;
            return (int)MathF.Round(255f * light * (1f - strong * Math.Clamp(MathF.Min(k, 4f - k), 0f, 1f)));
        }
        return Byte(5f) << 16 | Byte(3f) << 8 | Byte(1f);
    }
}
