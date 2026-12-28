using System;
using System.Collections.Generic;

namespace FieldTerminal.Core;

/// <summary>A rectangle on the front of the PDA, by its middle, in metres.</summary>
public readonly record struct Area(float X, float Y, float Width, float Height)
{
    /// <param name="edge">Counts as much around it too.</param>
    public bool Covers(float x, float y, float edge = 0f) => MathF.Abs(x - X) < Width / 2f + edge && MathF.Abs(y - Y) < Height / 2f + edge;
}

/// <summary>The measures of the PDA that rain and snow go by.</summary>
public sealed record DeviceUnit(float Width, float Height, Area Screen, float Front, IReadOnlyList<Area> Busy)
{
    /// <summary>Busy is where no drop lies on the case: what the thumbs touch, and what moves.</summary>
    public static readonly DeviceUnit Pda = new(0.235f, 0.146f, new(-0.0045f, 0.0012f, 0.168f, 0.1108f), 0.0118f,
        [new(0.141f, 0.01f, 0.118f, 0.044f), new(-0.104f, 0.008f, 0.018f, 0.024f)]);
}
