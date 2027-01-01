using System;

namespace FieldTerminal.Core;

/// <summary>The zoom of the camera. Below 1 there is only the wide lens, as on a phone, and on the way there and back it always stops at 1.</summary>
public static class LensZoom
{
    public const float Wide = 0.5f, Most = 6f;

    /// <param name="notches">Of the wheel, or presses of a key. Above 0: closer.</param>
    public static float Turned(float zoom, float notches)
    {
        if (notches == 0f || float.IsNaN(notches)) return zoom;
        if (zoom < 1f) return notches > 0f ? 1f : Wide;
        if (zoom == 1f && notches < 0f) return Wide;
        float next = zoom * MathF.Pow(1.25f, notches);
        return next < 1.06f ? 1f : Math.Min(next, Most);
    }
}
