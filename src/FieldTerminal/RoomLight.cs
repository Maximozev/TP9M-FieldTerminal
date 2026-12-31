using EFT.EnvironmentEffect;
using EFT.Weather;
using FieldTerminal.Compat;
using FieldTerminal.Core;
using UnityEngine;

namespace FieldTerminal;

/// <summary>
/// How bright it is around the player. The camera on the back begins with it, a case of metal mirrors as much, and with automatic brightness the screen follows it.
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

    /// <summary>In stops: one more is twice as bright.</summary>
    public static float Stops { get; private set; } = -3f;

    /// <summary>What the light of the page is multiplied with.</summary>
    public static float Now { get; private set; } = 1f;

    /// <summary>0 to 1: how much of the sun itself reaches the player. Clouds take it away before the sky is full of them.</summary>
    public float Sunshine => !_above.Sunlit || _inside && _above.Open < 0.05f ? 0f : Mathf.Clamp01((0.8f - _clouds) / 0.3f);

    /// <param name="picked">The brightness the player has picked.</param>
    public void Update(Camera camera, float picked, float dt)
    {
        if (Time.time >= _nextLook) { _nextLook = Time.time + 0.3f; Look(); }
        _above.Update(camera.transform.position, _sun);
        Stops = Surroundings.Stops(_sun.y, _clouds, _above.Open, _above.Sunlit, _inside);
        Settings set = Plugin.Settings;
        bool on = set.AutoBrightness.Value;
        float? exposure = EyeLight.Exposure(camera);
        _glow.Update(on, Stops, exposure, Dark, Sun, NightFocus.Night, dt);
        float light = on ? ScreenGlow.Fit(_glow.Now, picked, Most) : exposure != null ? Mathf.Min(_glow.Now, Mathf.Max(Most / picked, Dark)) : 1f;
        if (Mathf.Abs(light - Now) > 0.004f * Now) Now = light;
        if (!on && exposure == null || Time.time < _nextTold) return;
        _nextTold = Time.time + 30f;
        ActionLog.Did($"light around the player {Stops:F1} stops, sky {_above.Open:P0}{(_above.Sunlit ? " with sun" : "")}, {(_inside ? "inside" : "outside")}{(NightFocus.Night ? ", night vision" : "")}, exposure {exposure?.ToString("F2") ?? "unknown"}, screen {Now:P0}");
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
            if (!_told) Plugin.Logger.LogInfo($"The light outside is not known, the PDA takes it as an ordinary day: {e.Message}");
            _told = true;
        }
    }

    /// <summary>It is put away.</summary>
    public void Rest()
    {
        _above.Rest();
        _glow.Reset();
        (_nextLook, _nextTold) = (0f, 0f);
    }
}
