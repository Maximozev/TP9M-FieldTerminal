namespace FieldTerminal.Core;

/// <summary>The shapes of the mouse pointer, in the order of assets/screen/pointer.png.</summary>
public enum PdaPointer { Arrow, Hand, Crosshair, Ring, Dot, Pen }
public enum PdaPointerColour { Light, Theme, White, Yellow, Orange, Red, Green, Blue }

/// <summary>What the mouse pointer on the screen looks like, and which part of it points.</summary>
public readonly record struct PagePointer(PdaPointer Shape, float Size, PdaPointerColour Paint)
{
    public const int Columns = 3, Rows = 2;
    /// <summary>How wide and high its picture is at size 1, in units of the page.</summary>
    public const float Usual = 13f;

    public float Side => Usual * Size;
    /// <summary>Its corner in the picture with all shapes. The first row is at the top.</summary>
    public (float U, float V) Cell => ((int)Shape % Columns / (float)Columns, 1f - ((int)Shape / Columns + 1f) / Rows);
    /// <summary>From its left edge to the point that counts.</summary>
    public float TipX => Side * (Shape switch { PdaPointer.Arrow or PdaPointer.Pen => 4f, PdaPointer.Hand => 24f, _ => 32f }) / 64f;
    /// <summary>From its upper edge to the point that counts.</summary>
    public float TipY => Side * (Shape switch { PdaPointer.Arrow or PdaPointer.Pen => 4f, PdaPointer.Hand => 5f, _ => 32f }) / 64f;
    /// <summary>Null: the accent of the page.</summary>
    public (float R, float G, float B)? Colour => Paint switch
    {
        PdaPointerColour.Theme => null, PdaPointerColour.White => (1f, 1f, 1f), PdaPointerColour.Yellow => (0.95f, 0.82f, 0.30f), PdaPointerColour.Orange => (0.93f, 0.55f, 0.22f),
        PdaPointerColour.Red => (0.88f, 0.30f, 0.26f), PdaPointerColour.Green => (0.48f, 0.80f, 0.42f), PdaPointerColour.Blue => (0.42f, 0.68f, 0.92f), _ => (0.89f, 0.89f, 0.86f),
    };
}
