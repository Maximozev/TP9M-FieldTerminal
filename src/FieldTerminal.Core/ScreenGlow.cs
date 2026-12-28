using System;

namespace FieldTerminal.Core;

// By JoelHauser.

/// <summary>
/// Automatic brightness: the brighter the place around the player, the brighter the screen, as on a phone. What counts is how bright it looks in the end. When eye
/// adaptation brightens or darkens the whole view, the screen is turned the other way by as much, or it would glare in every dark room.
/// </summary>
public sealed class ScreenGlow
{
    // Eyes and phones take a moment, and longer to get used to the dark.
    private const float Brighter = 0.55f, Dimmer = 1.1f;
    /// <summary>Between these the light around the player is told apart, in stops (one more is twice as bright): a dark room or a night, and full sun.</summary>
    public const float Darkest = -5.6f, Brightest = -1.4f;

    private float _light = -1f;

    /// <summary>What the light of the page is multiplied with.</summary>
    public float Now { get; private set; } = 1f;
    /// <summary>The light around the player as the screen follows it: 0 is dark, 1 is full sun.</summary>
    public float Light => Math.Max(_light, 0f);

    /// <param name="on">Follow the light around the player. Eye adaptation is evened out in any case.</param>
    /// <param name="stops">How bright it is around the player.</param>
    /// <param name="exposure">See ScreenLight.Exposure.</param>
    /// <param name="dark">How bright the screen is in the dark.</param>
    /// <param name="bright">How bright it is in full sun.</param>
    /// <returns>It changed by so much that it can be seen.</returns>
    public bool Update(bool on, float stops, float? exposure, float dark, float bright, float seconds)
    {
        float goal = Part(stops);
        _light = _light < 0f ? goal : _light + (goal - _light) * (1f - MathF.Exp(-seconds / (goal > _light ? Brighter : Dimmer)));
        float wanted = Math.Clamp((on ? Level(_light, dark, bright) : 1f) * Against(exposure), 0.08f, 8f);
        if (MathF.Abs(wanted - Now) <= 0.004f * Now) return false;
        Now = wanted;
        return true;
    }

    /// <summary>It is taken out: right at once, however it was the last time.</summary>
    public void Reset() => _light = -1f;

    public static float Part(float stops) => float.IsNaN(stops) ? 0.5f : Math.Clamp((stops - Darkest) / (Brightest - Darkest), 0f, 1f);

    /// <summary>Every step of light looks like the same step of the screen.</summary>
    public static float Level(float light, float dark, float bright) => dark * MathF.Pow(bright / dark, light);

    private static float Against(float? exposure) => exposure is { } e ? Math.Clamp(ScreenLight.Usual / e, 0.4f, 2f) : 1f;
}
