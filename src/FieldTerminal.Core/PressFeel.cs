using System;

namespace FieldTerminal.Core;

/// <summary>
/// What a press does to the PDA in the hands: it gives way on the side of the button, swings back a little too far, and rests. Each press is a little
/// different, and quick ones add up without a jerk. By JoelHauser.
/// </summary>
public sealed class PressFeel(int seed = 0)
{
    // How quickly it swings, and how soon that dies away. Below 1 it goes a little too far.
    private const float Rate = 30f, Damping = 0.5f, Pushes = 0.055f;

    private readonly Random _random = seed == 0 ? new() : new(seed);
    private float _left, _goalPush, _goalPitch, _goalYaw, _push, _pitch, _yaw, _pushSpeed, _pitchSpeed, _yawSpeed;

    /// <summary>Away from the player, in metres.</summary>
    public float Push => _push;
    /// <summary>In degrees, as the PDA is turned: its upper edge goes away from the player, and its left one.</summary>
    public float Pitch => _pitch;
    public float Yaw => _yaw;

    /// <param name="x">Where on the PDA, from its left edge (-1) to its right one (1).</param>
    /// <param name="y">And on the pad: 1 is its upper arrow.</param>
    /// <param name="firm">1: a usual press.</param>
    public void Press(float x, float y, float firm = 1f)
    {
        firm *= 0.82f + 0.36f * _random.NextSingle();
        (_left, _goalPush, _goalPitch, _goalYaw) = (Pushes, 0.0022f * firm, (1.1f * y + 0.35f * (2f * _random.NextSingle() - 1f)) * firm, -1.35f * x * firm);
    }

    public void Reset() => _left = _push = _pitch = _yaw = _pushSpeed = _pitchSpeed = _yawSpeed = 0f;

    public void Update(float seconds)
    {
        for (float rest = Math.Clamp(seconds, 0f, 0.25f); rest > 0f; rest -= 0.002f)
        {
            float dt = Math.Min(rest, 0.002f), on = _left > 0f ? 1.6f : 0f;
            _left -= dt;
            Swing(ref _push, ref _pushSpeed, _goalPush * on, dt);
            Swing(ref _pitch, ref _pitchSpeed, _goalPitch * on, dt);
            Swing(ref _yaw, ref _yawSpeed, _goalYaw * on, dt);
        }
    }

    private static void Swing(ref float value, ref float speed, float goal, float dt)
    {
        speed += (Rate * Rate * (goal - value) - 2f * Damping * Rate * speed) * dt;
        value += speed * dt;
    }
}
