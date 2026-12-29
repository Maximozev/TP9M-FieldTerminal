using System;

namespace FieldTerminal.Core;

/// <summary>The mouse pointer on the screen, measured in units of the page from its top left corner.</summary>
public sealed class ScreenPointer(float width, float height)
{
    private const float Margin = 3f, PadsPerUnit = 1f / 55f;
    private float _speedX, _speedY;

    public float X { get; private set; } = width / 2f;
    public float Y { get; private set; } = height / 2f;
    /// <summary>How far it really went in the last step. Nothing at the edge.</summary>
    public float MovedX { get; private set; }
    public float MovedY { get; private set; }

    /// <summary>How fast the hand is moving, for the thumb: to the right and up, in pads per second.</summary>
    public float LeanX => _speedX * PadsPerUnit;
    public float LeanY => _speedY * PadsPerUnit;

    // The game turns the view by 0.125 degrees for each step of the mouse at a sensitivity of 1, and Unity's mouse axis
    // counts 0.05 for a step.
    private const float DegreesPerAxis = 0.125f / 0.05f;

    /// <summary>
    /// How far the pointer goes for one unit of the mouse axis, so that it crosses the view as fast as the player's aim
    /// would: the same hand movement, the same angle, however close the PDA is held.
    /// </summary>
    /// <param name="sensitivity">The mouse sensitivity from the game's own settings.</param>
    /// <param name="distance">From the eyes to the screen.</param>
    /// <param name="unit">How large one unit of the page is there, measured the same way.</param>
    public static float PerAxis(float sensitivity, float distance, float unit) =>
        unit <= 0f ? 0f : DegreesPerAxis * sensitivity * MathF.PI / 180f * distance / unit;

    /// <param name="right">Mouse movement in units of the page.</param>
    /// <param name="up">The same, upwards.</param>
    public void Move(float right, float up, float seconds)
    {
        float x = X, y = Y;
        X = Math.Clamp(X + right, Margin, width - Margin);
        Y = Math.Clamp(Y - up, Margin, height - Margin);
        MovedX = X - x;
        MovedY = Y - y;
        if (seconds <= 0f) return;
        // A mouse reports in bursts, so the thumb gets the speed over the last moment.
        float ease = 1f - MathF.Exp(-18f * seconds);
        _speedX += (right / seconds - _speedX) * ease;
        _speedY += (up / seconds - _speedY) * ease;
        if (MathF.Abs(_speedX) + MathF.Abs(_speedY) < 0.5f) _speedX = _speedY = 0f;
    }

    /// <summary>To a place that somebody else has chosen, such as the middle of the camera's picture.</summary>
    public void Put(float x, float y)
    {
        (X, Y) = (Math.Clamp(x, Margin, width - Margin), Math.Clamp(y, Margin, height - Margin));
        Rest();
    }

    public void Rest() => MovedX = MovedY = _speedX = _speedY = 0f;
}
