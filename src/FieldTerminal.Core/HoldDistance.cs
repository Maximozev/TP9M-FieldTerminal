using System;

namespace FieldTerminal.Core;

/// <summary>How close the PDA is held to the eyes: 0 is the usual hold, 1 as close as it goes. The arms follow the wheel without a jerk.</summary>
/// <param name="rate">How quickly it follows. At 11, nine tenths of the way are done after about a third of a second.</param>
public sealed class HoldDistance(float rate = 11f)
{
    private float _speed;

    /// <summary>So much later it goes down when it is put away from right before the eyes, in seconds: by then it is almost back at the usual hold.</summary>
    public const float Back = 0.20f;

    /// <summary>Taken out it comes closer only from here on, in seconds: by then it is up in front of the player.</summary>
    public const float Comes = 1.10f;

    public float Now { get; private set; }

    /// <summary>At once, for taking the PDA out.</summary>
    public void Set(float wanted) => (Now, _speed) = (Math.Clamp(wanted, 0f, 1f), 0f);

    public void Update(float wanted, float seconds)
    {
        if (seconds <= 0f) return;
        // A spring that never swings past its goal, and ends in the same place at any frame rate.
        float goal = Math.Clamp(wanted, 0f, 1f), off = Now - goal, change = (_speed + rate * off) * seconds, left = MathF.Exp(-rate * seconds);
        _speed = (_speed - rate * change) * left;
        Now = Math.Clamp(goal + (off + change) * left, 0f, 1f);
    }

    /// <summary>Where the wheel wants it.</summary>
    public static float Turned(float wanted, float notches, float step) => MathF.Round(Math.Clamp(wanted + notches * step, 0f, 1f), 2);

    /// <summary>The same with one place more below the furthest: lowered, out of the way of the view. The first notch up only raises it again.</summary>
    public static (float Wanted, bool Low) Turned(float wanted, bool low, float notches, float step) =>
        low ? (wanted, notches <= 0f) : notches < 0f && wanted <= 0f ? (wanted, true) : (Turned(wanted, notches, step), false);
}
