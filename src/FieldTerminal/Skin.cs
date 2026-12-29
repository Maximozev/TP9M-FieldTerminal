using FieldTerminal.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTerminal;

/// <summary>A place on the page, from its top left corner.</summary>
internal readonly record struct Spot(float X, float Y, float Wide, float High);

/// <summary>
/// One interface: where everything is, and how its parts are drawn. The colours are the palette's, so every one of them works with
/// every interface. The pages ask the skin instead of asking which interface it is, wherever that is possible.
/// </summary>
internal sealed class Skin
{
    public required PdaStyle Kind;
    /// <summary>The window for the pages, and the bar beside it.</summary>
    public required float Left, Top, Right, Bottom, BarLeft, BarRight;
    public required Spot Place, Clock, Raid, Context, Foot, Battery;
    public TextAlignmentOptions PlaceAlign = TextAlignmentOptions.Left, ClockAlign = TextAlignmentOptions.Right;
    /// <summary>The tasks page. Face: the trader's picture, 0 without.</summary>
    public required float RowHeight, RowGap, GroupHeight, Face, TitleSize;
    /// <summary>The settings page.</summary>
    public required float LineHeight, LineGap;
    /// <summary>What is picked has the accent as its ground and dark letters.</summary>
    public bool Inverse;
    /// <summary>Lists lie on the bare page instead of each line having its own ground.</summary>
    public bool Bare;
    public float LetterSize = 1f;
    /// <summary>Where the first tab begins in the Zone, and how far apart they are on the rail.</summary>
    public float TabStart = 94f, TabStep = 45f;

    public float Wide => Right - Left;
    public float High => Bottom - Top;
    public bool IsZone => Kind == PdaStyle.Zone;
    public bool IsHandheld => Kind == PdaStyle.Handheld;
    public bool IsField => Kind == PdaStyle.Field;
    public bool IsCommand => Kind == PdaStyle.Command;
    public bool IsSlate => Kind == PdaStyle.Slate;
    public bool IsConsole => Kind == PdaStyle.Console;
    /// <summary>A task has its trader under its name.</summary>
    public bool TwoLines;
    /// <summary>The pages, the clock and the time that is left are beside the window, not above it.</summary>
    public bool HasRail => IsField;

    public Color Ground => Bare ? Palette.Ink : Palette.Raised;
    public Color PickedGround => Inverse ? Palette.Accent : Palette.Picked;
    public Color PickedText => Inverse ? Palette.Ink : IsZone ? Palette.Accent : Palette.Text;

    /// <summary>Of a page with the battery's sign: the clock and what is beside it make room.</summary>
    public static Skin Of(PdaStyle kind, bool sign)
    {
        Skin s = Of(kind);
        if (!sign) return s;
        if (s.HasRail) (s.Clock, s.TabStep) = (s.Clock with { Y = 213f }, 41.7f);
        else s.Clock = s.Clock with { Wide = s.Clock.Wide - s.Battery.Wide - BatterySign.Gap };
        if (s.IsZone) (s.Place, s.TabStart) = (s.Place with { Wide = 74f }, 82f);
        return s;
    }

    private static Skin Of(PdaStyle kind) => kind switch
    {
        PdaStyle.Handheld => new Skin
        {
            Kind = kind, Left = 5f, Top = 41f, Right = 415f, Bottom = 243f, BarLeft = 417.5f, BarRight = 430f,
            Place = new(22f, 1f, 330f, 17f), Clock = new(368f, 1f, 61f, 17f), Raid = new(372f, 267f, 54f, 16f), Context = new(4f, 21.5f, 427f, 15.5f), Foot = new(4f, 267f, 280f, 16f), Battery = new(402f, 1f, 27f, 17f),
            RowHeight = 24f, RowGap = 0f, GroupHeight = 20f, Face = 20f, TitleSize = 14f, LineHeight = 29f, LineGap = 3f, Inverse = true, Bare = true, LetterSize = 0.90f,
        },
        PdaStyle.Field => new Skin
        {
            Kind = kind, Left = 56f, Top = 25f, Right = 420f, Bottom = 265f, BarLeft = 423f, BarRight = 430.3f,
            Place = new(330f, 268.5f, 98f, 15.5f), PlaceAlign = TextAlignmentOptions.Right, Clock = new(0f, 232f, 50f, 16f), ClockAlign = TextAlignmentOptions.Center, Raid = new(0f, 264f, 50f, 16f),
            Context = new(56f, 5f, 374.3f, 15.5f), Foot = new(56f, 268.5f, 270f, 15.5f), Battery = new(10.5f, 230.5f, 30f, 16.4f),
            RowHeight = 40f, RowGap = 4f, GroupHeight = 21f, Face = 40f, TitleSize = 15.5f, LineHeight = 34f, LineGap = 4f, TwoLines = true,
        },
        // A map sheet with its marks along the edge, under a row of wide keys.
        PdaStyle.Command => new Skin
        {
            Kind = kind, Left = 11f, Top = 65f, Right = 420f, Bottom = 265.5f, BarLeft = 423f, BarRight = 430.3f,
            Place = new(8f, 1.5f, 300f, 18f), Clock = new(368.3f, 1.5f, 60f, 18f), Raid = new(382.3f, 268.5f, 46f, 15.5f), Context = new(5f, 44f, 425.3f, 15.5f), Foot = new(5f, 268.5f, 425.3f, 15.5f), Battery = new(402.3f, 1.5f, 27f, 18f),
            RowHeight = 31f, RowGap = 3f, GroupHeight = 21f, Face = 31f, TitleSize = 15f, LineHeight = 30f, LineGap = 3f,
        },
        // Round corners and one pane of glass, with the pages in a dock.
        PdaStyle.Slate => new Skin
        {
            Kind = kind, Left = 6f, Top = 40f, Right = 420f, Bottom = 249f, BarLeft = 423f, BarRight = 430.3f,
            Place = new(9f, 3f, 200f, 17f), Clock = new(366.3f, 3f, 60f, 17f), Raid = new(292f, 3f, 46f, 17f), Context = new(6f, 21.5f, 424.3f, 16f), Foot = new(6f, 261f, 243f, 16f), Battery = new(401.3f, 3f, 27f, 17f),
            RowHeight = 40f, RowGap = 5f, GroupHeight = 21f, Face = 30f, TitleSize = 15.5f, LineHeight = 31f, LineGap = 4f, TwoLines = true,
        },
        // Plain lines of text over a status line.
        PdaStyle.Console => new Skin
        {
            Kind = kind, Left = 5f, Top = 38f, Right = 420f, Bottom = 249.5f, BarLeft = 423f, BarRight = 430.3f,
            Place = new(6f, 1.5f, 280f, 16f), Clock = new(368.3f, 270f, 60f, 16f), Raid = new(382.3f, 1.5f, 46f, 16f), Context = new(5f, 19.5f, 425.3f, 15.5f), Foot = new(5f, 251.8f, 425.3f, 15.5f), Battery = new(402.3f, 270f, 27f, 16f),
            RowHeight = 23f, RowGap = 0f, GroupHeight = 20f, Face = 0f, TitleSize = 14f, LineHeight = 25f, LineGap = 1f, Inverse = true, Bare = true,
        },
        _ => new Skin
        {
            Kind = PdaStyle.Zone, Left = 5f, Top = 45f, Right = 420f, Bottom = 266f, BarLeft = 423f, BarRight = 430.3f,
            Place = new(8f, 3f, 88f, 20f), Clock = new(368.3f, 3f, 60f, 20f), Raid = new(382.3f, 268.5f, 46f, 15.5f), Context = new(5f, 27f, 425.3f, 15.5f), Foot = new(5f, 268.5f, 425.3f, 15.5f), Battery = new(402.3f, 3.5f, 28f, 20f),
            RowHeight = 34f, RowGap = 3f, GroupHeight = 22f, Face = 34f, TitleSize = 15.5f, LineHeight = 31f, LineGap = 3f,
        },
    };

    /// <summary>Thin edges around a part, which keep to its size: raised or pressed in on the handheld, nothing elsewhere.</summary>
    public void Edge(Image on, bool pressed = false)
    {
        if (IsHandheld) Lines(on.transform, pressed ? Palette.Line : Palette.Edge, pressed ? Palette.Edge : Palette.Line, 1f);
    }

    /// <summary>Rounds the corners of a part, only where the interface is made so. They keep to it when its size changes.</summary>
    /// <param name="outside">What it lies on. Null: the page.</param>
    public void Round(Component on, Color? outside = null, float size = 5f) { if (IsSlate) Corners(on.transform, outside ?? Palette.Ink, size); }

    private static void Corners(Transform on, Color color, float size)
    {
        for (int i = 0; i < 4; i++)
        {
            float x = i % 2, y = i / 2;
            if (PdaScreen.Picture(on, PdaScreen.Corner, 0f, 0f, size, size, color) is not { } corner) return;
            corner.uvRect = new Rect(x * 0.5f, y * 0.5f, 0.5f, 0.5f);
            RectTransform rect = corner.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(x, y);
            rect.anchoredPosition = Vector2.zero;
        }
    }

    /// <param name="first">Above and on the left.</param>
    public static void Lines(Transform on, Color first, Color second, float thick)
    {
        Line(on, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, thick), first);
        Line(on, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(thick, 0f), first);
        Line(on, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, thick), second);
        Line(on, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(thick, 0f), second);
    }

    /// <summary>Held at two corners of the part, so it grows with it.</summary>
    private static void Line(Transform on, Vector2 from, Vector2 to, Vector2 size, Color color)
    {
        RectTransform rect = PdaScreen.Box(on, 0f, 0f, 1f, 1f, color).rectTransform;
        (rect.anchorMin, rect.anchorMax) = (from, to);
        rect.pivot = new Vector2(from.x == to.x ? from.x : 0.5f, from.y == to.y ? from.y : 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = Vector2.zero;
    }

    /// <summary>For parts with edges: those only go away together with the part itself.</summary>
    public static void Show(Component part, bool shown) { if (part.gameObject.activeSelf != shown) part.gameObject.SetActive(shown); }
}
