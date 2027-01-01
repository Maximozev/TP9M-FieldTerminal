using System;

namespace FieldTerminal.Core;

/// <summary>
/// Sprinting with both hands on the PDA: the right hand lets go, and the left arm does what the game's own run has it do, with the PDA in
/// the hand. The game poses both arms itself then. Afterwards the arm brings the PDA back up in front of the player.
/// </summary>
public sealed class RunSwing
{
    /// <summary>In seconds: until the arm runs along, and until it has the PDA up again.</summary>
    public const float Lets = 0.35f, Brings = 0.45f;
    /// <summary>In metres from the eyes to the case. From the first on the arm keeps it away from them, at the second altogether.</summary>
    public const float Near = 0.23f, TooNear = 0.12f;

    private float _way;

    /// <summary>The player runs with it, or is about to.</summary>
    public bool IsOn { get; private set; }
    /// <summary>How much of the arm is the game's, 0 to 1.</summary>
    public float Now => Smooth(_way);
    /// <summary>The closest the case came to the eyes in this run, in metres.</summary>
    public float Closest { get; private set; } = float.MaxValue;

    /// <summary>True when a run with it begins or ends in this frame.</summary>
    public bool Update(bool runs, float seconds)
    {
        bool changed = runs != IsOn;
        if (runs && changed) Closest = float.MaxValue;
        IsOn = runs;
        _way = Math.Clamp(_way + MathF.Max(0f, seconds) / (runs ? Lets : -Brings), 0f, 1f);
        return changed;
    }

    public void Reset() => (IsOn, _way, Closest) = (false, 0f, float.MaxValue);

    /// <summary>How much of the way back to its own place the arm has to go, so that the case is not in the player's face: 0 not at all.</summary>
    /// <param name="x">The eyes as the PDA has them, from the middle of its case, in metres.</param>
    public float Keeps(float x, float y, float z, DeviceUnit unit)
    {
        float away = Away(x, y, z, unit);
        Closest = MathF.Min(Closest, away);
        return Smooth((Near - away) / (Near - TooNear)) * Now;
    }

    /// <summary>From a point to the nearest one of the case.</summary>
    public static float Away(float x, float y, float z, DeviceUnit unit)
    {
        float right = MathF.Max(0f, MathF.Abs(x) - unit.Width / 2f), up = MathF.Max(0f, MathF.Abs(y) - unit.Height / 2f), deep = MathF.Max(0f, MathF.Abs(z) - unit.Depth / 2f);
        return MathF.Sqrt(right * right + up * up + deep * deep);
    }

    private static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
}
