namespace FieldTerminal.Core;

/// <summary>When things happen while the PDA is taken out and put away, in seconds. Poses, sounds and the thumb share these.</summary>
public static class DeviceTimes
{
    /// <summary>Taking out: the hand is around it, the thumb may go for the power button, and it is in front of the eyes.</summary>
    public const float Grab = 0.23f, PowerFrom = 0.78f, Drawn = 1.36f;

    /// <summary>After the key the left hand stays on the weapon for so long, while the right one begins to lower it.</summary>
    public const float LetsGo = 0.12f;

    /// <summary>Putting away: the right hand stays until the thumb has switched it off, and the left one lets go out of view.</summary>
    public const float Lower = 0.20f, Release = 1.16f, Gone = 1.46f;
}
