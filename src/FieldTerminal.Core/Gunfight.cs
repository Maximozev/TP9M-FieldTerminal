using System;

namespace FieldTerminal.Core;

/// <summary>Whether the player is in a gunfight: from a shot of their own, one close by or a hit, until it has been quiet for a while.</summary>
public sealed class Gunfight
{
    /// <summary>So far away a shot of somebody else counts, in metres.</summary>
    public const float Near = 60f;
    /// <summary>So much health lost at once is a hit. Bleeding and hunger take less.</summary>
    public const float Hit = 3f;
    private const float Lasts = 6f, Rises = 0.12f, Fades = 2.5f;

    private float _left;

    /// <summary>0: quiet. 1: in the middle of it.</summary>
    public float Level { get; private set; }

    public void Begin() => _left = Lasts;

    public float Update(float seconds)
    {
        Level = Math.Clamp(Level + (_left > 0f ? seconds / Rises : -seconds / Fades), 0f, 1f);
        _left = Math.Max(0f, _left - seconds);
        return Level;
    }
}
