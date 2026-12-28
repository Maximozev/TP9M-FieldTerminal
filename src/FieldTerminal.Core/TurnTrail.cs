using System;

namespace FieldTerminal.Core;

/// <summary>
/// The hand that holds the PDA beside the gun has weight: a turn takes it along a moment later, and when the turn ends it swings a little further and comes back.
/// It has a speed of its own that never jumps, however suddenly the view starts or stops. Before, a fast turn pulled the PDA along at the end of a short leash, and it stopped dead with the view. By JoelHauser.
/// </summary>
public sealed class TurnTrail
{
    /// <summary>About as far as it gets, in degrees: to the right there is the gun.</summary>
    public const float Right = 5f, Left = 7f, Upright = 4.5f;
    private const float Rate = 12f, Calm = 0.9f, Along = 0.85f, Step = 0.001f;

    private Axis _yaw, _pitch;

    /// <summary>How far it is beside the middle: degrees to the right, and down.</summary>
    public float Yaw => _yaw.Off;
    public float Pitch => _pitch.Off;

    /// <param name="turn">How fast the view turns to the right, in degrees a second.</param>
    /// <param name="down">How fast it turns down.</param>
    public void Update(float turn, float down, float seconds)
    {
        seconds = Math.Clamp(seconds, 0f, 0.1f);
        int steps = Math.Max(1, (int)MathF.Ceiling(seconds / Step));
        for (int i = 0; i < steps; i++)
        {
            _yaw.Move(turn, seconds / steps, Left, Right);
            _pitch.Move(down, seconds / steps, Upright, Upright);
        }
    }

    public void Reset() => _yaw = _pitch = default;

    private struct Axis
    {
        private float _speed; // in the world, not in the view
        public float Off;

        public void Move(float view, float dt, float less, float more)
        {
            // The further out, the stronger it is pulled back, so it slows down before it gets to the end.
            float far = Off > 0f ? more : less, part = Off / far, pull = Rate * Rate * (1f + part * part * part * part);
            _speed += (-pull * Off - 2f * Calm * MathF.Sqrt(pull) * (_speed - Along * view)) * dt;
            Off += (_speed - view) * dt;
            if (Off > more * 1.25f) (Off, _speed) = (more * 1.25f, Math.Min(_speed, view));
            else if (Off < -less * 1.25f) (Off, _speed) = (-less * 1.25f, Math.Max(_speed, view));
        }
    }
}
