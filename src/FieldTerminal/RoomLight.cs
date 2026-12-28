using EFT.EnvironmentEffect;
using EFT.Weather;
using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

// By JoelHauser.

/// <summary>
/// Automatic brightness of the screen: it follows the light around the player, and evens out what eye adaptation does to the view. The page is drawn
/// again for that, in steps.
/// </summary>
internal sealed class RoomLight
{
    // With the brightness the player has picked on top, more than this only glares.
    private const float Most = 3.2f;
    // How bright the screen is in the dark and in full sun, as a part of the picked brightness.
    private const float Dark = 0.5f, Sun = 1.8f;

    private readonly ScreenGlow _glow = new();
    private readonly SkySense _above = new();
    private float _nextLook, _nextTold, _clouds = 0.3f;
    private Vector3 _sun = new(0f, 0.5f, 0.87f);
    private bool _inside, _told;

    /// <summary>What the light of the page is multiplied with. The drops on the glass, which show the page, need it too.</summary>
    public static float Now { get; private set; } = 1f;

    /// <summary>How bright it is around the player, in stops. The camera goes by it as well.</summary>
    public static float Stops { get; private set; } = -3f;

    public void Update(Camera camera, float dt)
    {
        Settings set = Plugin.Settings;
        bool on = set.AutoBrightness.Value;
        if (on)
        {
            if (Time.time >= _nextLook) { _nextLook = Time.time + 0.3f; Look(); }
            _above.Update(camera.transform.position, _sun);
            Stops = Surroundings.Stops(_sun.y, _clouds, _above.Open, _above.Sunlit, _inside);
        }
        float? exposure = LightingMods.Exposure;
        _glow.Update(on, Stops, exposure, Dark, Sun, dt);
        float light = on || exposure != null ? Mathf.Min(_glow.Now, Mathf.Max(Most / set.Brightness.Value, Dark)) : 1f;
        if (Mathf.Abs(light - Now) > 0.004f * Now) Now = light;
        if (!on && exposure == null || Time.time < _nextTold) return;
        _nextTold = Time.time + 30f;
        Plugin.Logger.LogInfo($"Light around the player {Stops:F1} stops (sun {_sun.y:F2}, clouds {_clouds:P0}, {_above.Open:P0} open sky, {(_above.Sunlit ? "in the sun" : "in the shade")}, {(_inside ? "inside" : "outside")}), exposure {exposure?.ToString("F2") ?? "unknown"}, screen {Now:P0}");
    }

    /// <summary>The sun, the clouds and whether the game takes this for a building.</summary>
    private void Look()
    {
        try
        {
            _inside = EnvironmentManager.Instance is { } place && place.Environment != EnvironmentType.Outdoor;
            if (TODSkyProvider.IsAvailable && TODSkyProvider.Instance is { } sky) _sun = sky.SunDirection;
            if (WeatherController.Instance?.WeatherCurve is { } weather) _clouds = Mathf.Clamp01((weather.Cloudiness + 1f) / 2f);
        }
        catch (Exception e)
        {
            if (!_told) Plugin.Logger.LogInfo($"The light outside is not known, the screen takes it as an ordinary day: {e.Message}");
            _told = true;
        }
    }

    /// <summary>It is put away.</summary>
    public void Rest()
    {
        _glow.Reset();
        _above.Rest();
        (_nextLook, _nextTold) = (0f, 0f);
    }
}
