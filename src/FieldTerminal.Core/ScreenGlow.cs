using System;

namespace FieldTerminal.Core;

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

    // Goggles brighten everything, the screen too. It is seen at once, so it goes quicker than the eyes.
    private const float Goggles = 0.5f, Switch = 0.2f;

    private float _light = -1f, _night;

    /// <summary>What the light of the page is multiplied with.</summary>
    public float Now { get; private set; } = 1f;
    /// <summary>The light around the player as the screen follows it: 0 is dark, 1 is full sun.</summary>
    public float Light => Math.Max(_light, 0f);

    /// <param name="on">Follow the light around the player. Eye adaptation is evened out in any case.</param>
    /// <param name="stops">How bright it is around the player.</param>
    /// <param name="exposure">See ScreenLight.Exposure.</param>
    /// <param name="dark">How bright the screen is in the dark.</param>
    /// <param name="bright">How bright it is in full sun.</param>
    /// <param name="night">Night vision is on.</param>
    /// <returns>It changed by so much that it can be seen.</returns>
    public bool Update(bool on, float stops, float? exposure, float dark, float bright, bool night, float seconds)
    {
        float goal = Part(stops), worn = night ? 1f : 0f;
        _night = _light < 0f ? worn : _night + (worn - _night) * (1f - MathF.Exp(-seconds / Switch));
        _light = _light < 0f ? goal : _light + (goal - _light) * (1f - MathF.Exp(-seconds / (goal > _light ? Brighter : Dimmer)));
        float wanted = Math.Clamp((on ? Level(_light, dark, bright) * MathF.Pow(Goggles, _night) : 1f) * Against(exposure), 0.08f, 8f);
        if (MathF.Abs(wanted - Now) <= 0.004f * Now) return false;
        Now = wanted;
        return true;
    }

    /// <summary>It is taken out: right at once, however it was the last time.</summary>
    public void Reset() => _light = -1f;

    public static float Part(float stops) => float.IsNaN(stops) ? 0.5f : Math.Clamp((stops - Darkest) / (Brightest - Darkest), 0f, 1f);

    /// <summary>Every step of light looks like the same step of the screen.</summary>
    public static float Level(float light, float dark, float bright) => dark * MathF.Pow(bright / dark, light);

    /// <summary>
    /// With a high picked brightness on top there is little room left. What is too bright is pressed together there instead of cut off, so that full sun is still brighter
    /// than a grey day.
    /// </summary>
    /// <param name="light">What the light of the page is multiplied with.</param>
    /// <param name="picked">The brightness the player has picked.</param>
    /// <param name="most">More than this, with both together, only glares.</param>
    public static float Fit(float light, float picked, float most)
    {
        float from = most * 0.5625f, all = light * picked; // 1.8 of 3.2: with the usual brightness nothing is changed
        return all <= from ? light : (from + (most - from) * (1f - MathF.Exp((from - all) / (most - from)))) / picked;
    }

    /// <summary>For a page that is drawn again for each step: steps that look equally large, in the dark and in the sun.</summary>
    public static float Stepped(float light) => MathF.Pow(2f, MathF.Round((float)Math.Log(light, 2) * 12f) / 12f);

    private static float Against(float? exposure) => exposure is { } e ? Math.Clamp(ScreenLight.Usual / e, 0.4f, 2f) : 1f;
}
